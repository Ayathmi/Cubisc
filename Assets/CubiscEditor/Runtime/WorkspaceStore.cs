using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Cubisc.Story;
using Newtonsoft.Json;

namespace Cubisc.Studio
{
    /// <summary>A workspace's root belongs to the user's preferences, never to the project JSON.</summary>
    public sealed class WorkspaceStore
    {
        const int MaxProjectBytes = 64 * 1024 * 1024;
        static readonly object Commit = new object();
        public string Root { get; }

        public WorkspaceStore(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("请选择工作区目录");
            Root = Path.GetFullPath(root);
            Directory.CreateDirectory(Root);
        }

        public static string Id() => "c" + Guid.NewGuid().ToString("N").Substring(0, 16);

        public IEnumerable<string> Projects()
        {
            var folders = new List<KeyValuePair<string, DateTime>>();
            foreach (var directory in Directory.EnumerateDirectories(Root))
            {
                try
                {
                    string name = Path.GetFileName(directory);
                    string path = Resolve(name, "project.json");
                    if (File.Exists(path))
                        folders.Add(new KeyValuePair<string, DateTime>(name, File.GetLastWriteTimeUtc(path)));
                }
                catch (InvalidDataException) { }   // Do not display linked or non-portable folders.
                catch (UnauthorizedAccessException) { }
                catch (DirectoryNotFoundException) { }
            }
            return folders.OrderByDescending(item => item.Value).ThenBy(item => item.Key, StringComparer.Ordinal)
                          .Select(item => item.Key).ToArray();
        }

        // Only inspect the short JSON header when listing large projects on Home.
        public string ProjectTitle(string folder)
        {
            try
            {
                using var file = File.OpenRead(Resolve(folder,"project.json"));
                var header = new byte[4096];
                int count = file.Read(header, 0, header.Length);
                using var text = new StringReader(Encoding.UTF8.GetString(header,0,count));
                using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
                while (reader.Read() && reader.Depth <= 1)
                    if (reader.TokenType == JsonToken.PropertyName && (string)reader.Value == "title")
                    {
                        string title = reader.ReadAsString();
                        if (!string.IsNullOrWhiteSpace(title)) return title;
                    }
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException) { }
            return folder;
        }

        public string DirectoryOf(string folder)
        {
            if (!StoryFiles.ValidSegment(folder)) throw new InvalidDataException("项目必须位于工作区的直接子目录");
            return StoryFiles.ResolveInside(Root, folder);
        }

        public string Resolve(string folder, string relativePath)
            => StoryFiles.ResolveInside(DirectoryOf(folder), relativePath);

        static string PortableName(string name, string fallback)
        {
            var text = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
            {
                if (text.Length >= 64 && !char.IsLowSurrogate(c)) break;
                text.Append(c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c);
            }
            string result = text.ToString().TrimEnd('.', ' ');
            return StoryFiles.ValidSegment(result) ? result : fallback;
        }

        public string Create(StoryProject project)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(project.projectId)) project.projectId = Id();
            string stem = PortableName(project.title, "未命名项目");
            lock (Commit)
            {
                string name = stem;
                for (int i = 2; Directory.Exists(DirectoryOf(name)) || File.Exists(DirectoryOf(name)); i++)
                    name = stem + " (" + i + ")";
                Directory.CreateDirectory(DirectoryOf(name));
                Save(name, project);
                return name;
            }
        }

        static JsonSerializerSettings Settings() => new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 48,
            CheckAdditionalContent = true
        };

        void CheckWorkspace(string folder, StoryProject p)
        {
            // Drafts may have unfinished edges or incomplete dialogue. Only reject
            // structural corruption and assets that would escape this workspace.
            if (p?.assets == null || p.nodes == null || p.variables == null || p.boards == null || p.subgraphs == null || p.release == null ||
                string.IsNullOrWhiteSpace(p.projectId))
                throw new InvalidDataException("项目缺少必需字段");
            if(p.subgraphs.Exists(a=>a==null||string.IsNullOrWhiteSpace(a.id)||string.IsNullOrWhiteSpace(a.name)||
                a.nodes==null||a.inputs==null||a.variables==null||a.variables.Contains(null)||
                a.nodes.Exists(n=>n?.steps==null||n.options==null)))
                throw new InvalidDataException("项目包含无效的子图资产");
            foreach (var asset in p.assets)
            {
                if (asset == null || string.IsNullOrWhiteSpace(asset.id))
                    throw new InvalidDataException("项目包含无效的资产记录");
                Resolve(folder, asset.path);
            }
            foreach (var node in p.nodes)
            {
                if (node?.options == null || node.steps == null || string.IsNullOrWhiteSpace(node.id) ||
                    node.options.Exists(o => o?.effects == null || o.effects.Exists(e => e == null)) ||
                    node.steps.Exists(step => step == null))
                    throw new InvalidDataException("项目包含不完整的节点");
            }
            if (p.variables.Exists(v => v == null) || p.boards.Exists(b => b?.clips == null || b.clips.Exists(c => c == null)))
                throw new InvalidDataException("项目包含无效的分镜或变量");
        }

        public void Save(string folder, StoryProject p)
        {
            lock (Commit)
            {
                CheckWorkspace(folder, p);
                string path = Resolve(folder, "project.json");
                // Keep the read/increment/replace together across Studio processes. Holding
                // project.json itself open would block the atomic replace on Windows.
                using var guard = new FileStream(Resolve(folder, ".cubisc-save-lock"), FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                long before = p.revisionId;
                long previous = File.Exists(path) ? SavedRevision(path) : 0;
                if (p.revisionId < 0 || previous < 0) throw new InvalidDataException("内部版本无效");
                try
                {
                    // An Undo snapshot can predate several saves. Never reuse an on-disk number.
                    p.revisionId = checked(Math.Max(previous, before) + 1);
                    string content = JsonConvert.SerializeObject(p, Formatting.Indented, Settings());
                    StoryFiles.WriteUtf8(path, content, MaxProjectBytes);
                }
                catch
                {
                    p.revisionId = before;
                    throw;
                }
            }
        }

        static long SavedRevision(string path)
        {
            using var input = new StreamReader(path, Encoding.UTF8);
            if (input.BaseStream.Length > MaxProjectBytes) throw new InvalidDataException("项目超过文件大小限制");
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
            if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                throw new InvalidDataException("项目文件头损坏，无法保存");
            while (reader.Read() && reader.TokenType != JsonToken.EndObject)
            {
                if (reader.TokenType != JsonToken.PropertyName) throw new InvalidDataException("项目字段无效");
                if ((string)reader.Value == nameof(StoryProject.revisionId))
                {
                    if (reader.Read() && reader.TokenType == JsonToken.Integer && reader.Value is long id) return id;
                    throw new InvalidDataException("项目内部版本无效");
                }
                reader.Skip();
            }
            return 0;
        }

        public StoryProject Open(string folder)
        {
            string path = Resolve(folder, "project.json");
            var p = JsonConvert.DeserializeObject<StoryProject>(StoryFiles.ReadUtf8(path, MaxProjectBytes), Settings());
            CheckWorkspace(folder, p);
            return p;
        }

        public void DeleteProject(string folder, string projectId, long revision)
        {
            lock (Commit)
            {
                // The Home list may be stale. Only remove the direct child confirmed by the user.
                string directory = DirectoryOf(folder);
                var project = Open(folder);
                if (project.projectId != projectId || project.revisionId != revision ||
                    File.Exists(Resolve(folder, ".cubisc-save-lock")))
                    throw new IOException("项目已更改或正在保存，请刷新后重试");

                // Preflight before deleting anything. Never descend into a junction or symlink.
                var pending = new Stack<string>();
                pending.Push(directory);
                while (pending.Count > 0)
                {
                    foreach (string path in Directory.EnumerateFileSystemEntries(pending.Pop()))
                    {
                        var attributes = File.GetAttributes(path);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                            throw new InvalidDataException("项目包含链接，请先移除链接再删除项目");
                        if ((attributes & FileAttributes.Directory) != 0) pending.Push(path);
                    }
                }
                Directory.Delete(directory, true);
            }
        }

        static string Hash(Stream stream)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        // This is synchronous IO. Studio performs it on a worker thread; Unity objects
        // and the project's observable asset list are modified only by the caller.
        public Media ImportAsset(string folder, string sourceFile)
        {
            string ext = Path.GetExtension(sourceFile).ToLowerInvariant();
            string kind = StoryFiles.MediaKind(ext);
            string dir = Resolve(folder, "assets");
            if (!Directory.Exists(DirectoryOf(folder))) throw new DirectoryNotFoundException("找不到项目目录");
            Directory.CreateDirectory(dir);
            string temp = Resolve(folder, "assets/." + Guid.NewGuid().ToString("N") + ".part");
            try
            {
                string hash;
                using (var source = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] header = new byte[16];
                    if (!StoryFiles.MatchesMedia(ext, header, source.Read(header, 0, header.Length)))
                        throw new InvalidDataException("文件头与扩展名不匹配 " + ext);
                    source.Position = 0;
                    using (var copy = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                    {
                        source.CopyTo(copy);
                        copy.Flush(true);
                        copy.Position = 0;
                        hash = Hash(copy);
                    }
                }

                string suffix = "-" + hash.Substring(0, 12);
                string name = PortableName(Path.GetFileNameWithoutExtension(sourceFile), "media");
                var media = new Media { id = "a" + hash.Substring(0, 24), kind = kind, sha256 = hash };
                lock (Commit)
                {
                    // Reuse identical media already imported from a handoff package.
                    if (File.Exists(Resolve(folder, "project.json")))
                    {
                        foreach (var old in Open(folder).assets)
                        {
                            if (old.sha256 != hash) continue;
                            string file = Resolve(folder, old.path);
                            if (!File.Exists(file)) continue;
                            using (var stream = File.OpenRead(file))
                                if (Hash(stream) == hash) return old;
                        }
                    }
                    foreach (string path in Directory.EnumerateFiles(dir, "*" + suffix + ".*"))
                    {
                        string candidate = "assets/" + Path.GetFileName(path);
                        using (var stream = File.OpenRead(Resolve(folder, candidate)))
                            if (Hash(stream) == hash)
                            {
                                media.path = candidate;
                                return media;
                            }
                    }
                    media.path = "assets/" + name + suffix + ext;
                    File.Move(temp, Resolve(folder, media.path));
                    return media;
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
