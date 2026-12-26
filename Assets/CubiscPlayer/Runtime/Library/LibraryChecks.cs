using System;
using System.IO;
using System.Linq;
using System.Threading;
using Cubisc.Story;
using Cubisc.Transfer;

namespace Cubisc.Player
{
    /// <summary>Isolated, file-only checks. Never opens a user's library or saves.</summary>
    public static class LibraryChecks
    {
        public static string Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "CubiscLibrary-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            try
            {
                const string id = "../无效目录/Project", asset = "assets/图.png";
                var project = new StoryProject
                {
                    projectId = id, title = "工程", contentVersion = "预览", revisionId = 1, entry = "start",
                    release = new ReleaseInfo { title = "游戏", coverAssetId = "picture", developer = "A" },
                    assets = { new Media { id = "picture", kind = "image", path = asset } },
                    nodes =
                    {
                        new Node { id = "start", type = "Entry", title = "开始", next = "line" },
                        new Node { id = "line", title = "问候", next = "end", steps = { new Step { id = "hi", text = "你好" } } },
                        new Node { id = "end", type = "End", title = "结束" }
                    }
                };
                File.WriteAllBytes(Path.Combine(root, asset), Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
                string first = Path.Combine(root, "初版.zip"), same = Path.Combine(root, "相同.cubisc");
                StoryTransfer.Export(project, root, first);
                StoryTransfer.Export(project, root, same);
                var library = new GameLibrary(root);
                var expected = library.Inspect(first);
                Require(expected.Title == "游戏" && library.Games.Count == 0, "inspect before install");
                float progress = 0;
                var installed = library.Install(first, false, value =>
                {
                    Require(value >= progress && value <= 1, "monotonic progress");
                    progress = value;
                }, expected: expected);
                Require(installed.ProjectId == id && progress == 1 && installed.Developer == "A" &&
                    File.Exists(installed.CoverPath) && !installed.CoverPath.Contains("无效目录"), "safe installation");
                library.Verify(id);
                library.SetFavorite(id, true);
                library.RecordPlay(id, 42);
                var saves = new StorySaveStore(root);
                saves.QuickSave(new DialoguePlayback(library.Open(id)));
                File.Delete(first);
                library = new GameLibrary(root);
                installed = library.Find(id);
                Require(installed.Favorite && installed.PlayedSeconds == 42 && installed.LastPlayedUtc.Ticks > 0,
                    "persistent favorite and playtime");
                File.AppendAllText(installed.CoverPath, "corrupt");
                Reject(() => library.Verify(id));
                library.Install(same);
                library.Verify(id);
                Require(library.Games.Count == 1 && !installed.CanRollback, "identical game repairs in place");

                project.title = "修订";
                string conflict = Path.Combine(root, "冲突.zip");
                StoryTransfer.Export(project, root, conflict);
                Reject(() => library.Install(conflict, true));
                project.revisionId++;
                string update = Path.Combine(root, "新版.cubisc");
                StoryTransfer.Export(project, root, update);
                Reject(() => library.Install(update));
                Reject(() => library.Install(update, true, expected: expected));
                using var cts = new CancellationTokenSource();
                try
                {
                    library.Install(update, true, value => { if (value > 0) cts.Cancel(); }, cts.Token);
                    throw new InvalidOperationException("Cancelled installation unexpectedly succeeded");
                }
                catch (OperationCanceledException) { }
                Require(library.Open(id).title == "工程", "cancelled update keeps original");
                var stale = new GameLibrary(root);
                var oldCover = installed.CoverPath;
                library.Install(update, true);
                Reject(() => stale.Uninstall(id));
                Reject(() => library.Install(same, true));
                Require(installed.CanRollback && installed.PreviousRevisionId == 1 &&
                    installed.Favorite && library.Open(id).title == "修订", "update");
                File.AppendAllText(oldCover, "corrupt");
                Reject(() => library.Rollback(id));
                Require(library.Open(id).revisionId == 2, "corrupt rollback keeps current game");
                File.Copy(installed.CoverPath, oldCover, true);
                library.Rollback(id);
                Require(library.Open(id).revisionId == 1, "rollback");
                saves.QuickLoad(new DialoguePlayback(library.Open(id)));
                library.Rollback(id);
                Require(library.Open(id).revisionId == 2, "redo");
                string folder = library.DirectoryOf(id);
                File.AppendAllText(Path.Combine(folder, "project.json"), " ");
                Reject(() => library.Open(id));
                library.Uninstall(id);
                Require(new GameLibrary(root).Games.Count == 0 && !Directory.Exists(folder) &&
                    saves.ForProject(id).Single().Quick && library.Warnings.Count == 0, "uninstall retains saves");
                return "Cubisc library PASS | install, repair, conflicts, cancellation, update, rollback, integrity, saves";
            }
            finally { Directory.Delete(root, true); }
        }

        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Library check failed: " + name);
        }

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Library accepted an invalid operation");
        }
    }
}
