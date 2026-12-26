using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Cubisc.Story;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Transfer
{
    /// <summary>Reads v3 and v4 packages and writes v4. Never replaces an existing destination.</summary>
    public static class StoryTransfer
    {
        private const string Manifest = "manifest.json";
        private const string Story = "story.json";
        private const string Locale = "locales/zh-CN.json";
        private const string Release = "release.json";
        // Protocol feature level, separate from the Unity package version.
        private static readonly Version Runtime = new Version(4, 0, 0);
        private static readonly Version LegacyRuntime = new Version(3, 4, 0);
        private const int Schema = 4;
        private const long MaxJson = 32L << 20, MaxTotal = 8L << 30;
        private const int MaxEntries = 10000;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly DateTimeOffset Timestamp = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public static void Export(StoryProject project, string directory, string zipPath)
        {
            Validate(project);
            var package = Path.GetFullPath(zipPath);
            Require(!File.Exists(package) && !Directory.Exists(package), "目标已存在，请更换文件名");
            Require(Directory.Exists(directory), "工作区目录不存在");
            Directory.CreateDirectory(Path.GetDirectoryName(package));
            var temp = package + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, false, Utf8))
                    Write(zip, Path.GetFullPath(directory), project);
                File.Move(temp, package);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        /// <summary>Reads the model and validates JSON and the index. Media bytes are checked only on Import.</summary>
        public static StoryProject Inspect(string zipPath, CancellationToken token = default)
        {
            using var file = File.OpenRead(zipPath);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read, false, Utf8);
            return Read(zip, null, null, token);
        }

        public static StoryProject Import(string zipPath, string newDirectory) =>
            Import(zipPath, newDirectory, null, default);

        /// <summary>Returns a hydrated model. The caller persists project.json after selecting a workspace.
        /// Progress is reported synchronously on the calling thread.</summary>
        public static StoryProject Import(string zipPath, string newDirectory, Action<float> progress,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            string target = Path.GetFullPath(newDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Require(!string.IsNullOrWhiteSpace(target) && !Directory.Exists(target) && !File.Exists(target),
                "请导入到尚未创建的新目录");
            var parent = Path.GetDirectoryName(target);
            Require(!string.IsNullOrEmpty(parent), "导入目录无效");
            string staging = Path.Combine(parent, ".cubisc-import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                StoryProject result;
                using (var file = File.OpenRead(zipPath))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read, false, Utf8))
                    result = Read(zip, staging, progress, token);
                token.ThrowIfCancellationRequested();
                Directory.Move(staging, target);
                return result;
            }
            finally
            {
                // Only the newly minted sibling staging directory may be removed.
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private static void Write(ZipArchive package, string root, StoryProject project)
        {
            var files = new JArray();
            var assets = new JArray();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var budget = new Budget();
            var scratch = new byte[81920];
            string Add(string path, Stream source, long length)
            {
                CheckPath(path);
                Require(paths.Add(path.Normalize()), "包内路径重复 " + path);
                budget.Count(path, length);
                bool json = !path.StartsWith("assets/", StringComparison.Ordinal);
                var entry = package.CreateEntry(path, json ? CompressionLevel.Fastest : CompressionLevel.NoCompression);
                entry.LastWriteTime = Timestamp;
                using var stream = entry.Open();
                string digest = Copy(source, stream, length, scratch);
                if (path != Manifest)
                    files.Add(new JObject { ["path"] = path, ["bytes"] = length, ["sha256"] = digest });
                return digest;
            }
            void AddJson(string path, JToken data)
            {
                using var bytes = new MemoryStream(Utf8.GetBytes(data.ToString(Formatting.None)));
                Add(path, bytes, bytes.Length);
            }
            var locale = new JObject();
            var serializer = Serializer();
            var story = new JObject
            {
                ["title"] = project.title,
                ["ui"] = JObject.FromObject(project.ui, serializer),
                ["variables"] = JArray.FromObject(project.variables, serializer),
                // Templates retain their editable source. Localized playback uses instantiated nodes.
                ["subgraphs"] = JArray.FromObject(project.subgraphs, serializer),
                ["nodes"] = JArray.FromObject(project.nodes, serializer)
            };
            ProcessText((JArray)story["nodes"], locale, true);
            AddJson(Story, story);
            AddJson(Locale, locale);
            if (project.release != null) AddJson(Release, JObject.FromObject(project.release, serializer));
            foreach (var board in project.boards.OrderBy(b => b.id, StringComparer.Ordinal))
                AddJson(BoardPath(board.id), JObject.FromObject(board, serializer));

            // Multiple logical IDs may share the same physical file.
            var blobs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in project.assets.OrderBy(m => m.id, StringComparer.Ordinal))
            {
                CheckMedia(item);
                if (!blobs.TryGetValue(item.path, out string digest))
                {
                    string physical = StoryFiles.ResolveInside(root, item.path);
                    using var stream = File.OpenRead(physical);
                    CheckSignature(stream, item.path);
                    digest = Add(item.path, stream, stream.Length);
                    blobs.Add(item.path, digest);
                }
                Require(string.IsNullOrEmpty(item.sha256) || item.sha256 == digest, "素材已在工作区外被修改 " + item.path);
                assets.Add(new JObject
                {
                    ["id"] = item.id, ["kind"] = item.kind, ["path"] = item.path,
                    ["frameCount"] = item.frameCount, ["sourceFps"] = item.sourceFps
                });
            }
            AddJson(Manifest, new JObject
            {
                ["schemaVersion"] = Schema, ["projectId"] = project.projectId,
                ["revisionId"] = project.revisionId,
                ["contentVersion"] = project.contentVersion, ["minRuntime"] = Runtime.ToString(),
                ["entry"] = project.entry, ["files"] = files, ["assets"] = assets
            });
        }

        private static StoryProject Read(ZipArchive zip, string staging, Action<float> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            progress?.Invoke(0);
            var budget = new Budget();
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                string path = entry.FullName;
                CheckPath(path);
                Require(names.Add(path.Normalize()), "包内路径冲突 " + path);
                int kind = (entry.ExternalAttributes >> 16) & 0xF000;
                Require((kind == 0 || kind == 0x8000) && (entry.ExternalAttributes & 0x410) == 0, "不允许链接或目录条目");
                budget.Count(path, entry.Length);
                Require(entry.Length <= Math.Max(1L << 20, entry.CompressedLength * 500), "压缩比异常 " + path);
                entries.Add(path, entry);
            }
            Require(entries.TryGetValue(Manifest, out var manifestEntry), "缺少 " + Manifest);
            var scratch = new byte[81920];
            var manifest = ReadJson(manifestEntry, null, scratch, token);
            int schema = manifest["schemaVersion"]?.Type == JTokenType.Integer ? manifest.Value<int>("schemaVersion") : 0;
            Require(schema == 3 || schema == Schema, "不支持此协议版本");
            Require(Version.TryParse(manifest.Value<string>("minRuntime"), out var runtime) &&
                runtime <= (schema == 3 ? LegacyRuntime : Runtime), "请升级 Cubisc 运行时");
            Require(manifest["assets"] is JArray && manifest["files"] is JArray, "清单缺少资产或文件列表");
            Require(manifest["revisionId"] == null || manifest["revisionId"].Type == JTokenType.Integer,
                "清单内部版本无效");

            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var record in (JArray)manifest["files"])
            {
                string path = record.Value<string>("path");
                Require(path != null && path != Manifest && entries.ContainsKey(path) && !hashes.ContainsKey(path),
                    "清单路径无效或重复 " + path);
                Require(record["bytes"]?.Type == JTokenType.Integer && record.Value<long?>("bytes") == entries[path].Length,
                    "文件大小不符 " + path);
                var digest = record.Value<string>("sha256");
                Require(digest != null && digest.Length == 64, "文件摘要缺失 " + path);
                hashes.Add(path, digest);
            }
            Require(hashes.Count + 1 == entries.Count, "ZIP 含未声明的文件");
            Require(hashes.ContainsKey(Story) && hashes.ContainsKey(Locale), "缺少剧情或中文语言表");
            var json = ReadJson(entries[Story], hashes[Story], scratch, token);
            Require(json["nodes"] is JArray && json["variables"] is JArray && json["subgraphs"] is JArray &&
                json["ui"] is JObject, "剧情数据不完整");
            ProcessText((JArray)json["nodes"], ReadJson(entries[Locale], hashes[Locale], scratch, token), false);
            var serializer = Serializer();
            var result = new StoryProject
            {
                projectId = manifest.Value<string>("projectId"),
                revisionId = manifest.Value<long?>("revisionId") ?? 0,
                title = json.Value<string>("title") ?? manifest.Value<string>("projectId"),
                contentVersion = manifest.Value<string>("contentVersion"),
                entry = manifest.Value<string>("entry"),
                ui = json["ui"].ToObject<DialogueSkin>(serializer),
                nodes = json["nodes"].ToObject<List<Node>>(serializer),
                subgraphs = json["subgraphs"].ToObject<List<SubgraphAsset>>(serializer),
                variables = json["variables"].ToObject<List<Variable>>(serializer),
                assets = manifest["assets"].ToObject<List<Media>>(serializer)
            };
            var media = new HashSet<string>(StringComparer.Ordinal);
            long total = 0, done = 0;
            foreach (var item in result.assets)
            {
                CheckMedia(item);
                Require(hashes.TryGetValue(item.path, out string digest), "缺少媒体 " + item.path);
                item.sha256 = digest;
                if (media.Add(item.path)) total += entries[item.path].Length;
            }

            void Copied(int bytes)
            {
                done += bytes;
                progress?.Invoke(.05f + .9f * done / total);
            }
            foreach (var pair in hashes)
            {
                token.ThrowIfCancellationRequested();
                string path = pair.Key;
                if (path == Story || path == Locale) continue;
                var entry = entries[path];
                if (path == Release && schema == Schema)
                {
                    result.release = ReadJson(entry, pair.Value, scratch, token).ToObject<ReleaseInfo>(serializer);
                    continue;
                }
                if (path.StartsWith("boards/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.Ordinal))
                {
                    var board = ReadJson(entry, pair.Value, scratch, token).ToObject<Board>(serializer);
                    Require(path == BoardPath(board.id), "分镜文件名与 ID 不匹配 " + path);
                    result.boards.Add(board);
                    continue;
                }
                Require(media.Contains(path), "无法识别的交接文件 " + path);
                if (staging == null) continue;
                string destination = StoryFiles.ResolveInside(staging, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                using var source = entry.Open();
                Require(Copy(source, target, entry.Length, scratch, Copied, token) == pair.Value, "媒体摘要不符 " + path);
                target.Position = 0;
                CheckSignature(target, path);
            }
            Validate(result);
            progress?.Invoke(1);
            return result;
        }

        private static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            DateParseHandling = DateParseHandling.None, MaxDepth = 32
        });

        private static JObject ReadJson(ZipArchiveEntry entry, string expected, byte[] scratch, CancellationToken token)
        {
            using var source = entry.Open();
            using var data = new MemoryStream((int)entry.Length);
            var hash = Copy(source, data, entry.Length, scratch, token: token);
            Require(expected == null || hash == expected, "JSON 摘要不符 " + entry.FullName);
            data.Position = 0;
            using var text = new StreamReader(data, Utf8, false);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
            var value = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            Require(!reader.Read(), "JSON 尾部包含多余内容 " + entry.FullName);
            return value;
        }

        private static void ProcessText(JArray nodes, JObject locale, bool writing)
        {
            // A short text ID may be reused by many lines. Count the expanded text too.
            long expanded = 0;
            void Text(JToken item, string fallback)
            {
                var value = item.Value<string>("text");
                var key = item.Value<string>("textId");
                if (string.IsNullOrEmpty(value) && string.IsNullOrEmpty(key)) return;
                if (writing)
                {
                    if (string.IsNullOrEmpty(key)) key = fallback;
                    Require(!string.IsNullOrWhiteSpace(value), "缺少中文文本 " + key);
                    Require(locale[key] == null || (string)locale[key] == value, "同一文本 ID 有多个译文 " + key);
                    expanded += Utf8.GetByteCount(value);
                    item["textId"] = key;
                    locale[key] = value;
                    ((JObject)item).Remove("text");
                }
                else if (!string.IsNullOrEmpty(key))
                {
                    Require(locale[key]?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)locale[key]),
                        "语言表缺少 " + key);
                    string translation = (string)locale[key];
                    expanded += Utf8.GetByteCount(translation);
                    item["text"] = translation;
                }
                Require(expanded <= MaxJson, "剧情展开后的文本超过 32 MiB");
            }
            int i = 0;
            foreach (var node in nodes)
            {
                string id = node.Value<string>("id");
                if (!writing && node["x"] == null && node["y"] == null)
                {
                    node["x"] = 50 + i % 6 * 320;
                    node["y"] = 180 + i / 6 * 350;
                }
                if (!writing && string.IsNullOrEmpty(node.Value<string>("title"))) node["title"] = id;
                i++;
                Text(node, "node." + id);
                if (node["options"] is JArray options)
                    foreach (var option in options) Text(option, "choice." + id + "." + option.Value<string>("id"));
                if (!(node["steps"] is JArray steps)) continue;
                foreach (var step in steps)
                {
                    string line = step.Value<string>("id");
                    Text(step, "line." + line);
                    if (step["variants"] is JArray variants)
                        foreach (var variant in variants)
                            Text(variant, "variant." + line + "." + variant.Value<string>("id"));
                }
            }
        }

        private static string BoardPath(string id)
        {
            Require(!string.IsNullOrEmpty(id) && !id.Contains("/"), "分镜 ID 无效");
            return "boards/" + id + ".json";
        }

        private static void CheckPath(string path)
        {
            Require(!string.IsNullOrEmpty(path) && path.Length <= 512, "包内路径无效");
            foreach (string part in path.Split('/'))
                Require(StoryFiles.ValidSegment(part), "包内路径无效 " + path);
        }

        private static void CheckMedia(Media media)
        {
            Require(media?.path != null && media.path.StartsWith("assets/", StringComparison.Ordinal),
                "媒体必须在 assets 目录中");
            CheckPath(media.path);
            string ext = Path.GetExtension(media.path).ToLowerInvariant();
            Require(StoryFiles.MediaKind(ext) == media.kind, "媒体类型与扩展名不匹配 " + media.path);
        }

        private static void CheckSignature(Stream stream, string path)
        {
            var header = new byte[16];
            int count = stream.Read(header, 0, header.Length);
            Require(StoryFiles.MatchesMedia(Path.GetExtension(path).ToLowerInvariant(), header, count),
                "媒体头与扩展名不匹配 " + path);
            stream.Position = 0;
        }

        private static void Validate(StoryProject project)
        {
            var issues = StoryGraph.Validate(project);
            Require(issues.Count == 0, string.Join("\n", issues.Take(8)));
            Require(project.revisionId > 0 || !string.IsNullOrWhiteSpace(project.contentVersion), "缺少内容版本");
        }

        private static string Copy(Stream input, Stream output, long length, byte[] scratch,
            Action<int> copied = null, CancellationToken token = default)
        {
            using var sha = SHA256.Create();
            int n;
            while ((n = input.Read(scratch, 0, scratch.Length)) != 0)
            {
                token.ThrowIfCancellationRequested();
                length -= n;
                Require(length >= 0, "文件超出声明字节数");
                sha.TransformBlock(scratch, 0, n, scratch, 0);
                output.Write(scratch, 0, n);
                copied?.Invoke(n);
            }
            Require(length == 0, "文件不完整");
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }

        private sealed class Budget
        {
            private int _entries;
            private long _total, _json;
            public void Count(string path, long bytes)
            {
                Require(++_entries <= MaxEntries && bytes > 0 && bytes <= MaxTotal - _total, "包内文件数量或大小超限");
                _total += bytes;
                if (!path.StartsWith("assets/", StringComparison.Ordinal))
                {
                    _json += bytes;
                    Require(_json <= MaxJson, "JSON 总量超过 32 MiB");
                }
            }
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
    }
}
