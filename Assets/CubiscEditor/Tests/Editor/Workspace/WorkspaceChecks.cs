using System;
using System.IO;
using System.Linq;
using Cubisc.Story;

namespace Cubisc.Studio.Tests
{
    public static class WorkspaceChecks
    {
        static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("Workspace check failed: " + label);
        }

        public static string Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "CubiscWorkspaceCheck-" + Guid.NewGuid().ToString("N"));
            string workspace = Path.Combine(root, "workspace");
            try
            {
                var store = new WorkspaceStore(workspace);
                var p = StoryGraph.Sample();
                string first = store.Create(p), second = store.Create(p);
                Check(store.Projects().Count() == 2 && first != second, "unique project names");
                var old = store.Open(first);
                Check(old.revisionId == 1 && store.ProjectTitle(first) == old.title, "first revision and home metadata");
                string label = old.contentVersion;
                store.Save(first, old);
                old.revisionId = 1; // simulate Undo to the earlier snapshot
                store.Save(first, old);
                Check(old.revisionId == 3 && store.Open(first).contentVersion == label, "monotonic revision after undo");
                old.revisionId = long.MaxValue;
                bool full = false;
                try { store.Save(first, old); } catch (OverflowException) { full = true; }
                Check(full && store.Open(first).revisionId == 3, "failed save did not consume revision");
                string file = Path.Combine(root, "样例 图.png");
                byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                File.WriteAllBytes(file, png);
                var media = store.ImportAsset(first, file);
                p.assets.Add(media);
                store.Save(first, p);
                var duplicate = store.ImportAsset(first, file);
                Check(duplicate.id == media.id && duplicate.path == media.path, "duplicate metadata");
                Check(Directory.GetFiles(store.Resolve(first, "assets")).Length == 1, "single blob");
                File.Delete(file);
                Check(File.ReadAllBytes(store.Resolve(first, media.path)).SequenceEqual(png), "source is copied");
                string manifest = File.ReadAllText(store.Resolve(first, "project.json"));
                Check(!Path.IsPathRooted(media.path) && !manifest.Contains(root), "portable media path");
                foreach (string path in new[] { "../secret", @"C:\outside.png", "assets/..", "/etc/passwd", "assets/name:stream" })
                {
                    bool blocked = false;
                    try { store.Resolve(first, path); } catch (InvalidDataException) { blocked = true; }
                    Check(blocked, "unsafe relative path " + path);
                }
                File.WriteAllBytes(file, new byte[20]);
                bool invalid = false;
                try { store.ImportAsset(first, file); } catch (InvalidDataException) { invalid = true; }
                Check(invalid && Directory.GetFiles(store.Resolve(first, "assets")).Length == 1, "reject invalid magic");
                string moved = Path.Combine(root, "moved");
                Directory.Move(workspace, moved);
                var relocated = new WorkspaceStore(moved);
                var loaded = relocated.Open(first);
                Check(loaded.nodes.Count == p.nodes.Count && loaded.assets.Count == 1, "JSON persistence");
                Check(File.Exists(relocated.Resolve(first, loaded.assets[0].path)), "relocated project");
                Check(StoryGraph.Validate(loaded).Count == 0, "reload validation");
                return "Cubisc Workspace checks passed · revisions, duplicate, portable paths, relocation and signature";
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Cubisc/Tests/Workspace")]
        static void RunMenu() => UnityEngine.Debug.Log(Run());
#endif
    }
}
