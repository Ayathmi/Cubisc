using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Cubisc.Story;
using Cubisc.Transfer.Editor;

namespace Cubisc.Transfer.Tests
{
    public static class TransferChecks
    {
        static string MakeFixture(string root)
        {
            var p=StoryGraph.Sample();
            var camera=p.nodes.Single(n=>n.id=="raincut");
            camera.steps.Clear();
            camera.steps.Add(new Step{id="screen",op="PlayStoryboard",boardId="b1"});
            var board=new Board{id="b1",name="开场",durationMs=2000};
            board.clips.Add(new Clip{id="still",assetId="image",durationMs=1800});
            board.clips.Add(new Clip{id="cue",assetId="audio",op="PlayAudio",startMs=900,durationMs=500});
            p.boards.Add(board);
            p.assets.Add(new Media{id="image",path="assets/frame.png",kind="image"});
            p.assets.Add(new Media{id="audio",path="assets/bell.wav",kind="audio"});
            Directory.CreateDirectory(Path.Combine(root,"assets"));
            File.WriteAllBytes(Path.Combine(root,p.assets[0].path),Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            using(var wav=new BinaryWriter(File.Create(Path.Combine(root,p.assets[1].path))))
            {
                wav.Write(0x46464952);wav.Write(8036);wav.Write(0x45564157);wav.Write(0x20746D66);
                wav.Write(16);wav.Write(0x00010001);wav.Write(8000);wav.Write(16000);wav.Write(0x00100002);
                wav.Write(0x61746164);wav.Write(8000);wav.Write(new byte[8000]);
            }
            var file=Path.Combine(root,"fixture.zip");
            StoryTransfer.Export(p,root,file);
            return file;
        }
        public static string Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "cubisc-transfer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string source = Path.Combine(root, "项目 A");
                string output = Path.Combine(root, "交接包.zip");
                string copy = Path.Combine(root, "项目 B");
                var samplePath=MakeFixture(root);
                var story = StoryTransfer.Import(samplePath, source);
                Require(story.nodes.Count == 7 && story.assets.Count == 2, "sample structure");
                Require(story.boards.Single().clips[1].startMs == 900, "board timing");
                CheckRoute(story, "share", 2, "together");
                CheckRoute(story, "leave", -1, "alone");
                CheckReceiver(root, samplePath, source, story);
                story.variables[0].name = "同行意愿";
                story.revisionId = 23;
                var block = story.nodes.Find(n => n.id == "platform");
                block.steps.Add(new Step { id = "show.dialog", op = "DialogVisibility", value = 1 });
                string command = StoryGraph.PackCommand(block, 0, 2, "站台对白");
                var board = story.boards[0];
                board.fps = 30;
                board.clips[0].layer = 1;
                board.clips[0].transitionIn = "Wipe";
                board.clips[0].fadeInFrames = 2;
                var firstKey=FilmKey.Default;firstKey.channels=1;firstKey.outgoing.Set(0,3.5f);
                FilmTime.SetKey(board.clips[0],firstKey);
                FilmTime.Write(board.clips[0],0,28,17);
                board.name="雨幕 / 改名";
                var group = StoryGraph.Group(story, new List<string> { "platform", "umbrella" });
                story.title = "雨夜站台 · 工作区";
                story.nodes.Single(n => n.id == "platform").steps[1].text = "一起走吗？";
                var prefab=StoryGraph.SaveSubgraph(story,group.id,"出发");
                StoryTransfer.Export(story, source, output);
                using (var archive = ZipFile.OpenRead(output))
                using (var manifest = new StreamReader(archive.GetEntry("manifest.json").Open()))
                    Require(manifest.ReadToEnd().Contains("\"minRuntime\":\"2.0.0\""), "updated feature level");
                Fail(() => StoryTransfer.Export(story, source, output));
                Fail(() => StoryTransfer.Import(output, source));
                var imported = StoryTransfer.Import(output, copy);
                Require(imported.title == story.title, "project title");
                Require(imported.variables[0].DisplayName == "同行意愿" && imported.revisionId == 23, "variable and revision");
                var restored = imported.boards[0].clips[0];
                Require(imported.boards[0].fps == 30 && restored.transitionIn == "Wipe" && restored.layer == 1 &&
                        restored.keys.Count == 2 && restored.animated==1 && restored.keys[0].outgoing.Get(0,0)==3.5f &&
                        imported.boards[0].name==board.name && imported.boards[0].id=="b1", "timeline metadata");
                Require(StoryPackageReceiver.Receive(output, Path.Combine(root, "FakeProject"), _ => true)
                    == "Assets/CubiscGenerated/rain/r00000023/project.json", "revision destination");
                var anchor = imported.nodes.Single(n => n.id == "platform");
                Require(anchor.steps[0].op=="Group" && anchor.steps[0].id==command && anchor.steps.Skip(1).All(s => s.commandId == command), "grouped command");
                Require(anchor.parent == group.id && anchor.steps[1].text == "一起走吗？", "subgraph or locale");
                Require(imported.subgraphs.Single().id==prefab.id && imported.nodes.Single(n=>n.id==group.id).prefabId==prefab.id,"linked subgraph");
                Require(StoryGraph.Inputs(imported,group.id).SequenceEqual(new[]{"platform"}),"subgraph inlet");
                Require(StoryGraph.Boundary(imported, group.id, true).Count() == 1, "boundary");
                CheckRoute(imported, "share", 2, "together");
                CheckRoute(imported, "leave", -1, "alone");
                foreach (var media in imported.assets)
                {
                    string first = StoryFiles.ResolveInside(source, media.path), second = StoryFiles.ResolveInside(copy, media.path);
                    Require(media.sha256.Length == 64 && File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)), "media");
                }

                string repeated = Path.Combine(root, "same.zip");
                StoryTransfer.Export(story, source, repeated);
                Require(File.ReadAllBytes(output).SequenceEqual(File.ReadAllBytes(repeated)), "reproducible archive");
                using (var changed = ZipFile.Open(repeated, ZipArchiveMode.Update))
                {
                    using var entry = changed.GetEntry("assets/bell.wav").Open();
                    entry.Position = entry.Length - 1;
                    int previous = entry.ReadByte();
                    entry.Position--;
                    entry.WriteByte((byte)(previous ^ 1));
                }
                string rejected = Path.Combine(root, "rejected");
                Fail(() => StoryTransfer.Import(repeated, rejected));
                Require(!Directory.Exists(rejected), "failed import leaked workspace");
                using (var attack = ZipFile.Open(output, ZipArchiveMode.Update))
                using (var item = attack.CreateEntry("../escape").Open()) item.WriteByte(1);
                Fail(() => StoryTransfer.Import(output, rejected));
                Require(!File.Exists(Path.Combine(root, "escape")) && !Directory.Exists(rejected), "escaped archive");
                Require(!Directory.EnumerateDirectories(root, ".cubisc-import-*").Any(), "staging cleanup");
                return "Cubisc transfer PASS | v2, revisions, variables, folders, templates, curves, deterministic ZIP, media integrity, traversal, cancellation and overwrite protection.";
            }
            finally { Directory.Delete(root, true); }
        }

        private static void CheckReceiver(string root, string sample, string source, StoryProject story)
        {
            string unity = Path.Combine(root, "FakeProject");
            string assets = Path.Combine(unity, "Assets");
            Directory.CreateDirectory(assets);
            Require(StoryPackageReceiver.Receive(sample, unity, _ => false) == null &&
                !Directory.EnumerateFileSystemEntries(assets).Any(), "cancelled import touched Assets");
            string path = StoryPackageReceiver.Receive(sample, unity, _ => true);
            Require(path == "Assets/CubiscGenerated/rain/1.0.0/project.json", "Unity receiver destination");
            string generated = File.ReadAllText(Path.Combine(unity, path));
            Require(generated.Contains("assets/" + story.assets[0].sha256) && !generated.Contains(root), "asset mapping");
            Fail(() => StoryPackageReceiver.Receive(sample, unity, _ => true));
            Require(generated == File.ReadAllText(Path.Combine(unity, path)), "overwrite changed contents");

            string special = Path.Combine(root, "special.zip");
            story.projectId = "Editor";
            story.contentVersion = "../Resources";
            StoryTransfer.Export(story, source, special);
            string safe = StoryPackageReceiver.Receive(special, unity, _ => true);
            Require(safe.StartsWith("Assets/CubiscGenerated/id-", StringComparison.Ordinal) &&
                safe.Split('/')[3].StartsWith("id-", StringComparison.Ordinal), "Unity reserved folder");
            story.projectId = "rain";
            story.contentVersion = "1.0.0";
        }

        private static void CheckRoute(StoryProject project, string choice, int score, string expected)
        {
            var run = new StoryRunner(project);
            Require(run.Step?.speaker == "林" && !string.IsNullOrEmpty(run.Step.text), "first line");
            run.Advance();
            run.Choose(choice);
            Require(run.Step?.op == "PlayStoryboard" && run.Values["aff.lin"] == score, choice);
            run.Advance();
            Require(run.Ended && run.Error.Length == 0 && run.Current.id == expected, expected);
        }

        private static void Fail(Action invalidInput)
        {
            try { invalidInput(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Unsafe archive or overwrite accepted.");
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Transfer test failed: " + detail);
        }
    }
}
