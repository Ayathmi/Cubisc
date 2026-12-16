using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Cubisc.Story;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Transfer.Editor
{
    /// <summary>
    /// Validate outside the Unity project. A confirmed import publishes a new version
    /// directory in one same-volume rename, without exposing partial files to Unity.
    /// </summary>
    public static class StoryPackageReceiver
    {
        private static readonly HashSet<string> Special = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Editor", "Editor Default Resources", "Resources", "Plugins", "Standard Assets", "StreamingAssets",
            "Gizmos", "WebGLTemplates", "Android", "iOS", "x86", "x86_64", "Tests", "CVS"
        };

        /// <returns>Project-relative path to project.json. A cancelled import returns null.</returns>
        public static string Receive(string zipPath, string projectRoot, Func<string, bool> confirm)
        {
            if (confirm == null) throw new ArgumentNullException(nameof(confirm));
            string root = Path.GetFullPath(projectRoot);
            if (!Directory.Exists(Path.Combine(root, "Assets"))) throw new InvalidDataException("请选择 Unity 工程目录");
            string scratch = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "Cubisc-verify-" + Guid.NewGuid().ToString("N"));
            if (scratch.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("系统临时目录必须位于 Unity 工程之外");

            StoryProject project = StoryTransfer.Import(zipPath, scratch);
            try
            {
                string parent = "Assets/CubiscGenerated/" + SafeId(project.projectId);
                string version = project.revisionId > 0 ? "r" + project.revisionId.ToString("D8") : SafeId(project.contentVersion);
                string relative = parent + "/" + version;
                string destination = StoryFiles.ResolveInside(root, relative);
                EnsureDestinationFree(root, relative);
                string summary = $"{project.title}\n{project.nodes.Count} 个节点，{project.boards.Count} 段分镜，{project.assets.Count} 份媒体\n\n" +
                    $"新建目录\n{relative}\n\n生成 project.json，媒体使用相对路径。已有版本会保留。";
                if (!confirm(summary)) return null;

                string staged = StoryFiles.ResolveInside(root, "Temp/Cubisc-stage-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staged);
                try
                {
                    // Never copy an author's directory structure into Assets. In particular, a source
                    // folder named Editor or Resources must not affect how Unity imports the project.
                    foreach (var asset in project.assets)
                    {
                        string from = StoryFiles.ResolveInside(scratch, asset.path);
                        string ext = Path.GetExtension(asset.path).ToLowerInvariant();
                        asset.path = "assets/" + asset.sha256 + ext;
                        string to = StoryFiles.ResolveInside(staged, asset.path);
                        if (File.Exists(to)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(from, to);
                        using var file = File.OpenRead(to);
                        if (Digest(file) != asset.sha256) throw new InvalidDataException("暂存媒体已更改，请重新导入");
                    }
                    string json = JObject.FromObject(project, JsonSerializer.Create()).ToString(Formatting.Indented);
                    StoryFiles.WriteUtf8(Path.Combine(staged, "project.json"), json, 64 * 1024 * 1024);
                    EnsureDestinationFree(root, relative);
                    Directory.CreateDirectory(StoryFiles.ResolveInside(root, parent));
                    Directory.Move(staged, destination);
                    return relative + "/project.json";
                }
                finally { if (Directory.Exists(staged)) Directory.Delete(staged, true); }
            }
            finally { if (Directory.Exists(scratch)) Directory.Delete(scratch, true); }
        }

        private static void EnsureDestinationFree(string root, string relative)
        {
            string current = root;
            string[] parts = relative.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                current = StoryFiles.ResolveInside(current, parts[i]);
                bool folder = Directory.Exists(current);
                if (File.Exists(current) || (folder && i == parts.Length - 1) || (!folder && File.Exists(current + ".meta")))
                    throw new InvalidDataException("目标版本或同名资产已存在。请在 Studio 中重新保存并导出新的修订。");
            }
        }

        private static string SafeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("项目 ID 或内容版本缺失");
            if (id.Length <= 72 && id[0] != '.' && StoryFiles.ValidSegment(id) && !Special.Contains(id))
            {
                bool portable = true;
                foreach (char c in id)
                    if (c != '.' && c != '-' && c != '_' && !(c >= '0' && c <= '9') &&
                        !(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z')) portable = false;
                if (portable) return id;
            }
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(id));
            return "id-" + Digest(bytes).Substring(0, 24);
        }

        private static string Digest(Stream stream)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
