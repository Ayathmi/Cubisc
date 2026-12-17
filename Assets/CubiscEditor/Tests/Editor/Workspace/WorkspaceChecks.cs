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
                bool stale = false;
                try { relocated.DeleteProject(first, loaded.projectId, loaded.revisionId - 1); }
                catch (IOException) { stale = true; }
                Check(stale && Directory.Exists(relocated.DirectoryOf(first)), "refuse stale deletion");
                bool escaped = false;
                try { relocated.DeleteProject("../" + first, loaded.projectId, loaded.revisionId); }
                catch (InvalidDataException) { escaped = true; }
                Check(escaped, "refuse deletion outside workspace");
                relocated.DeleteProject(first, loaded.projectId, loaded.revisionId);
                Check(!Directory.Exists(relocated.DirectoryOf(first)) && relocated.Projects().Single() == second &&
                      File.Exists(file), "delete one project, including imported media, without deleting originals");
                CheckClipboard();
                return "Cubisc Workspace checks passed · revisions, portable assets, relocation, deletion and graph clipboard";
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        static void CheckClipboard()
        {
            var story = StoryGraph.Sample();
            var dialogue = story.nodes.Single(n => n.id == "raincut");
            var say = dialogue.steps[0];
            dialogue.steps.Insert(0, new Step { id = "group", op = "Group", commandName = "前景" });
            say.commandId = "group";
            say.variants.Add(new DialogueVariant { id = "branch", nodeId = "umbrella", optionId = "share", text = "谢谢" });
            var data = new StoryGraph.GraphClipboard(story, new[] { "umbrella", "raincut" });
            var pasted = data.Paste(story, "", 50, 60);
            var fork = pasted.Single(n => n.type == "Choice");
            var scene = pasted.Single(n => n.type == "Block");
            Check(fork.options[0].target == scene.id && scene.next == "check" && fork.x == 50 &&
                  scene.x - fork.x == 320 && scene.steps[1].commandId == scene.steps[0].id &&
                  scene.steps[0].id != "group" && scene.steps[1].variants[0].nodeId == fork.id,
                  "preserve internal and external links, local option IDs, layout and command nesting");
            scene.steps[1].text = "独立内容";
            var repeated = data.Paste(story, "", 50, 400);
            Check(repeated.Single(n => n.type == "Block").steps[1].text == say.text, "repeated paste uses snapshot");

            var group = StoryGraph.Group(story, pasted.Select(n => n.id).ToList());
            var prefab = StoryGraph.SaveSubgraph(story, group.id, "选择模板");
            var linked = new StoryGraph.GraphClipboard(story, new[] { group.id });
            var instance = linked.Paste(story, "", 80, 90).Single();
            Check(instance.prefabId == prefab.id && StoryGraph.Descendants(story, instance.id).Count == 2 &&
                  StoryGraph.Inputs(story, instance.id).All(id => story.nodes.Single(n => n.id == id).parent == instance.id),
                  "linked subgraph remaps input sockets");
            bool cyclic = false;
            try { linked.Paste(story, instance.id, 50, 50); }
            catch (ArgumentException) { cyclic = true; }
            Check(cyclic, "cannot paste a linked asset into itself");
            var move = new StoryGraph.GraphClipboard(story, new[] { "platform" }, true);
            Check(story.nodes.Single(n => n.id == "start").next == "", "cut disconnects input");
            var moved = move.Paste(story, group.id, 124, 177).Single();
            Check(moved.id == "platform" && moved.parent == group.id &&
                  story.nodes.Single(n => n.id == "start").next == moved.id &&
                  move.Paste(story, "", 210, 310).Single().id != moved.id, "cut across subgraphs, paste again as copy");
            bool blocked = false;
            try { _ = new StoryGraph.GraphClipboard(story, new[] { story.entry }, true); }
            catch (ArgumentException) { blocked = true; }
            Check(blocked && story.nodes.Any(n => n.id == story.entry), "never cut the main entry");
            var errors = StoryGraph.Validate(story);
            Check(errors.Count == 0, "clipboard result: " + string.Join(", ", errors));
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Cubisc/Tests/Workspace")]
        static void RunMenu() => UnityEngine.Debug.Log(Run());
#endif
    }
}
