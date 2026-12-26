using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Cubisc.Story;
using Cubisc.Transfer.Editor;
using Newtonsoft.Json.Linq;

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
                CheckLegacy(root, samplePath);
                story.nodes.Single(n => n.id == "umbrella").choiceTitleMode = "Show";
                story.variables[0].name = "同行意愿";
                story.variables.Add(new Variable { id = "who", name = "name", type = "string", stringDefault = "林" });
                story.variables.Add(new Variable { id = "cost", type = "float", floatDefault = 2.75f });
                story.revisionId = 23;
                story.ui = new DialogueSkin
                {
                    showChoiceTitle = false,
                    dialogAssetId = "image", optionAssetId = "image", optionHoverAssetId = "image",
                    textColor = "EEDDFF", speakerColor = "CCAABB", optionColor = "FFDD99",
                    fontSize = 36, optionFontSize = 32, dialogHeight = 210, optionWidth = 920
                };
                var block = story.nodes.Find(n => n.id == "platform");
                var speech = block.steps.Single();
                speech.focus = "林";
                speech.variants.Add(new DialogueVariant { id = "discount", text = "{name}，只要 {cost} 元。",
                    condition = new Test { var = "cost", op = "lt", floatValue = 3.5f } });
                block.steps.InsertRange(0, new[]
                {
                    new Step { id = "street", op = "SetScene", assetId = "image" },
                    new Step { id = "actors", op = "SetCast", spacing = -54, followSpeaker = false,
                        cast = { new Portrait { name = "林", assetId = "image", height = 79, state = "Inactive",
                            offsetY = -115, enter = "Left", enterMs = 420, exit = "Down", exitMs = 675 } } }
                });
                block.steps.Add(new Step { id = "show.dialog", op = "DialogVisibility", value = 1 });
                string command = StoryGraph.PackCommand(block, 0, block.steps.Count, "站台对白");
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
                story.variables.Single(v => v.id == "cost").ownerId = group.id;
                story.title = "雨夜站台 · 工作区";
                story.release = new ReleaseInfo
                {
                    title = "站台 · 游戏", developer = "Studio", publisher = "Cubisc", description = "两条路线",
                    coverAssetId = "image", iconAssetId = "image", logoAssetId = "image",
                    backgroundAssetId = "image", musicAssetId = "audio", buttonAssetId = "image",
                    buttonHoverAssetId = "image", buttonX = 585, buttonGap = 10, showTitle = false
                };
                speech.text = "一起走吗？";
                var prefab=StoryGraph.SaveSubgraph(story,group.id,"出发");
                StoryTransfer.Export(story, source, output);
                using (var archive = ZipFile.OpenRead(output))
                using (var manifest = new StreamReader(archive.GetEntry("manifest.json").Open()))
                {
                    string text = manifest.ReadToEnd();
                    Require(text.Contains("\"minRuntime\":\"4.0.0\"") && text.Contains("\"schemaVersion\":4"), "updated feature level");
                    Require(archive.GetEntry("release.json") != null && text.Contains("release.json"), "indexed release metadata");
                    using var locale = new StreamReader(archive.GetEntry("locales/zh-CN.json").Open());
                    string translations = locale.ReadToEnd();
                    Require(translations.Contains("variant.say.ask.discount") && translations.Contains(speech.variants[0].text),
                        "variant localization");
                }
                Fail(() => StoryTransfer.Export(story, source, output));
                Fail(() => StoryTransfer.Import(output, source));
                var imported = StoryTransfer.Import(output, copy);
                Require(imported.title == story.title, "project title");
                var release = imported.release;
                Require(release.DisplayTitle(imported) == "站台 · 游戏" && release.developer == "Studio" &&
                    release.publisher == "Cubisc" && release.description == "两条路线" && release.coverAssetId == "image" &&
                    release.iconAssetId == "image" && release.logoAssetId == "image" && release.backgroundAssetId == "image" &&
                    release.musicAssetId == "audio" && release.buttonAssetId == "image" && release.buttonHoverAssetId == "image" &&
                    release.buttonX == 585 && release.buttonGap == 10 && !release.showTitle, "release and custom menu");
                var ui = imported.ui;
                var question = imported.nodes.Single(n => n.id == "umbrella");
                Require(!ui.showChoiceTitle && question.choiceTitleMode == "Show" && ui.ShowsTitle(question),
                    "choice title overrides survive export");
                Require(imported.subgraphs.Single().nodes.Any(n => n.type == "Choice" && n.choiceTitleMode == "Show"),
                    "choice title kept in subgraph asset");
                Require(ui.dialogAssetId == "image" && ui.optionAssetId == "image" && ui.optionHoverAssetId == "image" &&
                    ui.textColor == "EEDDFF" && ui.speakerColor == "CCAABB" && ui.optionColor == "FFDD99" &&
                    ui.fontSize == 36 && ui.optionFontSize == 32 && ui.dialogHeight == 210 && ui.optionWidth == 920,
                    "dialogue skin");
                Require(imported.variables[0].DisplayName == "同行意愿" && imported.revisionId == 23, "variable and revision");
                var restored = imported.boards[0].clips[0];
                Require(imported.boards[0].fps == 30 && restored.transitionIn == "Wipe" && restored.layer == 1 &&
                        restored.keys.Count == 2 && restored.animated==1 && restored.keys[0].outgoing.Get(0,0)==3.5f &&
                        imported.boards[0].name==board.name && imported.boards[0].id=="b1", "timeline metadata");
                Require(StoryPackageReceiver.Receive(output, Path.Combine(root, "FakeProject"), _ => true)
                    == "Assets/CubiscGenerated/rain/r00000023/project.json", "revision destination");
                var anchor = imported.nodes.Single(n => n.id == "platform");
                Require(anchor.steps[0].op=="Group" && anchor.steps[0].id==command && anchor.steps.Skip(1).All(s => s.commandId == command), "grouped command");
                Require(anchor.parent == group.id && anchor.steps.Single(s => s.id == speech.id).text == "一起走吗？", "subgraph or locale");
                var run = new StoryRunner(imported);
                Require(run.SpeechText == "林，只要 2.75 元。" && run.SpeechVariantId == "discount" &&
                    run.TrySetValue("cost", "4") && run.SpeechText == speech.text, "typed variant round trip");
                Require(run.SceneAssetId == "image" && run.Cast.spacing == -54 && !run.Cast.followSpeaker && run.Focus == "林" &&
                    run.Cast.cast.Single().height == 79 && run.Cast.cast[0].state == "Inactive" && run.Cast.cast[0].assetId == "image",
                    "scene, cast and focus");
                var portrait = run.Cast.cast.Single();
                Require(portrait.offsetY == -115 && portrait.enter == "Left" && portrait.enterMs == 420 &&
                    portrait.exit == "Down" && portrait.exitMs == 675, "portrait offset and motions");
                Require(imported.subgraphs.Single().id==prefab.id && imported.nodes.Single(n=>n.id==group.id).prefabId==prefab.id,"linked subgraph");
                Require(StoryGraph.Inputs(imported,group.id).SequenceEqual(new[]{"platform"}),"subgraph inlet");
                Require(StoryGraph.Boundary(imported, group.id, true).Count() == 1, "boundary");
                CheckRoute(imported, "share", 2, "together");
                CheckRoute(imported, "leave", -1, "alone");
                var instance = StoryGraph.InstantiateSubgraph(imported, prefab.id, "", 20, 50);
                var replay = new StoryRunner(imported, instance.id);
                var copiedCost = imported.variables.Single(v => v.ownerId == instance.id && v.DisplayName == "cost");
                Require(imported.variables.Single(v => v.id == "cost").ownerId == group.id &&
                    copiedCost.id != "cost" && !replay.TrySetValue("cost", "6") &&
                    replay.SpeechText == "林，只要 2.75 元。" && replay.TrySetValue(copiedCost.id, "6") &&
                    replay.SpeechText == speech.text, "local float and variant stay scoped after handoff");
                Require(replay.SceneAssetId == "image" && replay.Cast.id != run.Cast.id &&
                    replay.Cast.cast[0].name == "林" && replay.Focus == "林", "independent stage in imported subgraph");
                replay.Cast.cast[0].height = 115;
                Require(run.Cast.cast[0].height == 79, "editing an instance cannot mutate another cast");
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
                return "Cubisc transfer PASS | v3/v4, release metadata, menu, dialogue skins, scene, cast, revisions, templates, curves, deterministic ZIP, media integrity, traversal, cancellation and overwrite protection.";
            }
            finally { Directory.Delete(root, true); }
        }

        static void CheckLegacy(string root, string source)
        {
            var legacy = Path.Combine(root, "旧版.zip");
            File.Copy(source, legacy);
            using (var archive = ZipFile.Open(legacy, ZipArchiveMode.Update))
            {
                archive.GetEntry("release.json").Delete();
                var entry = archive.GetEntry("manifest.json");
                JObject manifest;
                using (var reader = new StreamReader(entry.Open())) manifest = JObject.Parse(reader.ReadToEnd());
                manifest["schemaVersion"] = 3;
                manifest["minRuntime"] = "3.4.0";
                manifest["files"].Single(f => (string)f["path"] == "release.json").Remove();
                entry.Delete();
                using var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open());
                writer.Write(manifest.ToString());
            }
            var game = StoryTransfer.Inspect(legacy);
            Require(game.release.DisplayTitle(game) == game.title, "v3 gets a default menu");
            string cancelled = Path.Combine(root, "cancelled");
            using var stop = new CancellationTokenSource();
            try
            {
                StoryTransfer.Import(legacy, cancelled, fraction => { if (fraction > 0) stop.Cancel(); }, stop.Token);
                throw new InvalidOperationException("Cancellation did not stop import");
            }
            catch (OperationCanceledException) { }
            Require(!Directory.Exists(cancelled), "cancelled import left a directory");
            Require(StoryTransfer.Import(legacy, cancelled).assets.Count == 2, "v3 import");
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
