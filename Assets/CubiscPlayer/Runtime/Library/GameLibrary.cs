using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Cubisc.Story;
using Cubisc.Transfer;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Player
{
    /// <summary>
    /// File-only library. Call serially, on a worker for installation or verification.
    /// Each immutable revision becomes live only after atomically publishing current.json.
    /// </summary>
    public sealed class GameLibrary
    {
        const int MaxIndex = 4 << 20, MaxProject = 64 << 20;
        readonly string root;
        readonly List<LibraryGame> games = new List<LibraryGame>();
        readonly List<string> warnings = new List<string>();
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            TypeNameHandling = TypeNameHandling.None, MaxDepth = 48, CheckAdditionalContent = true
        };

        public IReadOnlyList<LibraryGame> Games => games;
        public IReadOnlyList<string> Warnings => warnings;
        public LibraryGame Find(string projectId) => games.Find(g => g.ProjectId == projectId);
        LibraryGame Require(string id) => Find(id) ?? throw new InvalidDataException("游戏未安装");
        public string DirectoryOf(string projectId)
        {
            var game = Require(projectId);
            return game.DirectoryFor(game.Current);
        }

        public GameLibrary(string persistentDataPath)
        {
            root = StoryFiles.ResolveInside(persistentDataPath, "Library");
            var projects = StoryFiles.ResolveInside(root, "projects");
            Directory.CreateDirectory(projects);
            foreach (var path in Directory.EnumerateDirectories(projects))
            {
                try
                {
                    var folder = StoryFiles.ResolveInside(projects, Path.GetFileName(path));
                    var index = IndexPath(folder);
                    if (!File.Exists(index)) continue;
                    var game = new LibraryGame(folder, ReadIndex(index));
                    long ticks = game.Index.Value<long>("lastPlayed");
                    if (string.IsNullOrWhiteSpace(game.ProjectId) || Folder(game.ProjectId) != folder ||
                        game.Current == null || game.RevisionId < 0 || game.PreviousRevisionId < 0 ||
                        game.PlayedSeconds < 0 || game.PlayedSeconds > TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerSecond ||
                        ticks < 0 || ticks > DateTime.MaxValue.Ticks)
                        throw new InvalidDataException("游戏索引无效");
                    game.DirectoryFor(game.Current);
                    if (game.CanRollback) game.DirectoryFor(game.Previous);
                    games.Add(game);
                }
                catch (Exception error) { warnings.Add(Path.GetFileName(path) + " · " + error.Message); }
            }
        }

        public LibraryGame Inspect(string packagePath, CancellationToken token = default)
        {
            var project = StoryTransfer.Inspect(packagePath, token);
            var version = LibraryGame.Describe(project);
            version["sha256"] = Hash(JsonConvert.SerializeObject(project, Settings));
            return new LibraryGame(null, new JObject
            {
                ["projectId"] = project.projectId, ["current"] = version
            });
        }

        public LibraryGame Install(string packagePath, bool allowUpdate = false, Action<float> progress = null,
            CancellationToken token = default, LibraryGame expected = null)
        {
            string key = Guid.NewGuid().ToString("N");
            string staged = StoryFiles.ResolveInside(root, ".install-" + key);
            try
            {
                var project = StoryTransfer.Import(packagePath, staged, value => progress?.Invoke(value * .95f), token);
                var game = Find(project.projectId);
                if (game != null && project.revisionId < game.RevisionId)
                    throw new InvalidDataException("已安装更高修订的游戏。可在游戏详情中回退。");
                if (game != null && project.revisionId > game.RevisionId && !allowUpdate)
                    throw new InvalidDataException("更新已安装的游戏需要确认");

                // Compare hydrated content, including the media hashes. ZIP timestamps and extension are immaterial.
                string body = JsonConvert.SerializeObject(project, Settings);
                string digest = Hash(body);
                if (expected != null && (string)expected.Current["sha256"] != digest)
                    throw new InvalidDataException("导入期间游戏包已更改，请重新选择。");
                bool duplicate = game != null && project.revisionId == game.RevisionId;
                if ((duplicate && (string)game.Current["sha256"] != digest) ||
                    (game?.CanRollback == true && game.PreviousRevisionId == project.revisionId &&
                    (string)game.Previous["sha256"] != digest))
                    throw new InvalidDataException("同一修订号对应不同内容，请在 Studio 保存为新修订后重试。");

                var version = LibraryGame.Describe(project);
                version["directory"] = key;
                version["sha256"] = digest;
                var next = game != null ? (JObject)game.Index.DeepClone() : new JObject { ["projectId"] = project.projectId };
                // Re-importing identical content also repairs missing or damaged installed files.
                if (game != null && !duplicate) next["previous"] = game.Current.DeepClone();
                next["current"] = version;
                var candidate = new LibraryGame(Folder(project.projectId), next);
                string destination = candidate.DirectoryFor(version);
                StoryFiles.WriteUtf8(StoryFiles.ResolveInside(staged, "project.json"), body, MaxProject);
                token.ThrowIfCancellationRequested();
                using (WriteLock())
                {
                    EnsureCurrent(candidate.Root, game);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    Directory.Move(staged, destination);
                    staged = destination;
                    token.ThrowIfCancellationRequested();
                    var obsolete = duplicate ? game.Current : game?.Previous;
                    string retired = obsolete == null ? null : candidate.DirectoryFor(obsolete);
                    Publish(candidate, game);
                    staged = null;
                    if (retired != null) Clean(retired);
                }
                progress?.Invoke(1);
                return game ?? candidate;
            }
            finally { if (staged != null) Clean(staged); }
        }

        public StoryProject Open(string projectId)
        {
            var game = Require(projectId);
            return Open(game, game.Current);
        }

        static StoryProject Open(LibraryGame game, JObject version)
        {
            string folder = game.DirectoryFor(version);
            string body = StoryFiles.ReadUtf8(StoryFiles.ResolveInside(folder, "project.json"), MaxProject);
            if (Hash(body) != (string)version["sha256"]) throw new InvalidDataException("剧情文件已损坏，请重新导入");
            var project = JsonConvert.DeserializeObject<StoryProject>(body, Settings);
            if (project == null || project.projectId != game.ProjectId || project.revisionId != (long)version["revision"])
                throw new InvalidDataException("游戏与索引不匹配，请重新导入");
            var errors = StoryGraph.Validate(project);
            if (errors.Count != 0) throw new InvalidDataException(string.Join("\n", errors.Take(8)));
            return project;
        }

        public void Verify(string projectId, Action<float> progress = null, CancellationToken token = default)
        {
            var game = Require(projectId);
            Verify(game, game.Current, progress, token);
        }

        static void Verify(LibraryGame game, JObject version, Action<float> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            progress?.Invoke(0);
            var project = Open(game, version);
            string folder = game.DirectoryFor(version);
            var files = project.assets.GroupBy(m => m.path).Select(g => g.First()).ToList();
            long total = files.Sum(m => new FileInfo(StoryFiles.ResolveInside(folder, m.path)).Length), done = 0;
            var buffer = new byte[81920];
            foreach (var media in files)
            {
                using var file = File.OpenRead(StoryFiles.ResolveInside(folder, media.path));
                using var sha = SHA256.Create();
                int count;
                while ((count = file.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    done += count;
                    progress?.Invoke(.99f * done / Math.Max(1, total));
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                if (Hex(sha.Hash) != media.sha256) throw new InvalidDataException("媒体摘要不符 " + media.path);
            }
            token.ThrowIfCancellationRequested();
            progress?.Invoke(1);
        }

        public LibraryGame Rollback(string projectId, Action<float> progress = null, CancellationToken token = default)
        {
            var game = Require(projectId);
            if (!game.CanRollback) throw new InvalidDataException("没有其他已安装修订");
            Verify(game, game.Previous, progress, token);
            token.ThrowIfCancellationRequested();
            Update(game, next =>
            {
                next["current"] = game.Previous.DeepClone();
                next["previous"] = game.Current.DeepClone();
            });
            return game;
        }

        public void SetFavorite(string projectId, bool value) =>
            Update(Require(projectId), next => next["favorite"] = value);

        public void RecordPlay(string projectId, long seconds)
        {
            var game = Require(projectId);
            if (seconds < 0 || seconds > TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerSecond - game.PlayedSeconds)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            Update(game, next =>
            {
                next["playedSeconds"] = checked(game.PlayedSeconds + seconds);
                next["lastPlayed"] = DateTime.UtcNow.Ticks;
            });
        }

        public void Uninstall(string projectId)
        {
            var game = Require(projectId);
            using var guard = WriteLock();
            var folder = Folder(projectId);
            EnsureCurrent(folder, game);
            string retired = StoryFiles.ResolveInside(root, ".remove-" + Guid.NewGuid().ToString("N"));
            Directory.Move(folder, retired);
            games.Remove(game);
            Clean(retired);
        }

        void Update(LibraryGame game, Action<JObject> edit)
        {
            using var guard = WriteLock();
            EnsureCurrent(Folder(game.ProjectId), game);
            var next = (JObject)game.Index.DeepClone();
            edit(next);
            Publish(new LibraryGame(game.Root, next), game);
        }

        void Publish(LibraryGame next, LibraryGame previous)
        {
            StoryFiles.WriteUtf8(IndexPath(next.Root), next.Index.ToString(Formatting.None), MaxIndex);
            if (previous == null) games.Add(next);
            else previous.Index = next.Index;
        }

        string Folder(string id) => StoryFiles.ResolveInside(root, "projects/" + Hash(id));
        static string IndexPath(string folder) => StoryFiles.ResolveInside(folder, "current.json");
        static JObject ReadIndex(string path) => JsonConvert.DeserializeObject<JObject>(StoryFiles.ReadUtf8(path, MaxIndex), Settings);
        FileStream WriteLock() => new FileStream(StoryFiles.ResolveInside(root, "library.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);

        // A second window must not replace a newer installation using a stale in-memory list.
        static void EnsureCurrent(string folder, LibraryGame expected)
        {
            var path = IndexPath(folder);
            if (!JToken.DeepEquals(File.Exists(path) ? ReadIndex(path) : null, expected?.Index))
                throw new InvalidDataException("游戏库已更改，请重新打开 Player 后再试。");
        }

        static string Hash(string value)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }

        static string Hex(byte[] value) => BitConverter.ToString(value).Replace("-", "").ToLowerInvariant();

        void Clean(string path)
        {
            try
            {
                if (Directory.Exists(path)) RemoveTree(path);
            }
            catch (Exception error) { warnings.Add("无法清理 " + path + " · " + error.Message); }
        }

        // Never follow links, including ones created after installation.
        static void RemoveTree(string path)
        {
            var info = File.GetAttributes(path);
            if ((info & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("无法清理链接");
            if ((info & FileAttributes.Directory) == 0) { File.Delete(path); return; }
            foreach (var child in Directory.EnumerateFileSystemEntries(path)) RemoveTree(child);
            Directory.Delete(path);
        }
    }
}
