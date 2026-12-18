using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cubisc.Story.Tests
{
    public static class StoryChecks
    {
        static void Check(bool result, string name)
        {
            if (!result) throw new InvalidOperationException("Story check failed: " + name);
        }

        public static string Run()
        {
            var p = StoryGraph.Sample();
            Check(StoryGraph.Validate(p).Count == 0, "sample");
            var direct = new StoryRunner(p, "platform", "say.ask");
            Check(direct.Step?.speaker == "林" && direct.Step.id == "say.ask", "line address");
            string before = direct.Snapshot();
            Check(!before.Contains("林") && !before.Contains("雨这么大"), "no authored text in saves");
            direct.Advance();
            Check(direct.Options.Count == 2, "options");
            string menu = direct.Snapshot();
            long visit = direct.Visit;
            Check(direct.TryChoose("share", visit), "share");
            Check(!direct.TryChoose("share", visit), "duplicate selection");
            string atRain = direct.Snapshot();
            direct.Advance();
            Check(direct.Current.id == "together" && direct.Ended && direct.Values["aff.lin"] == 2, "positive route");
            direct.Restore(menu);
            direct.Choose("leave");
            direct.Advance();
            Check(direct.Current.id == "alone" && direct.Values["aff.lin"] == -1, "negative route");
            direct.Restore(atRain);
            direct.Advance();
            Check(direct.Current.id == "together" && direct.Values["aff.lin"] == 2, "restore exactly once");
            var after = direct.Snapshot();
            bool rejected = false;
            try { direct.Restore(atRain.Replace("raincut", "missing")); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && after == direct.Snapshot(), "invalid restore is atomic");

            var group = StoryGraph.Group(p, new List<string> { "raincut", "check" });
            Check(StoryGraph.Boundary(p, group.id, true).Count() == 2, "two option edges to same inner target");
            Check(StoryGraph.Boundary(p, group.id, false).Count() == 2, "two group exits");
            var outer = StoryGraph.Group(p, new List<string> { "umbrella", group.id });
            Check(StoryGraph.Boundary(p, outer.id, true).Single().Target == "umbrella" &&
                  StoryGraph.Boundary(p, outer.id, false).Count() == 3, "nested boundary");
            Check(StoryGraph.Validate(p).Count == 0, "nested graph");
            var walk = new StoryRunner(p, outer.id);
            walk.Choose("share");
            walk.Advance();
            Check(walk.Current.id == "together", "direct subgraph rehearsal");
            StoryGraph.Ungroup(p, group.id);
            Check(p.nodes.Find(n => n.id == "raincut").parent == outer.id, "unpack inner");
            StoryGraph.Ungroup(p, outer.id);
            Check(p.nodes.Count == 7 && p.nodes.All(n => n.parent == ""), "unpack all");

            var condition = p.nodes.Find(n => n.id == "umbrella");
            p.variables[0].name = "同行意愿";
            condition.options[0].condition = new Test { var = "aff.lin", op = "gte", value = 2 };
            var gated = new StoryRunner(p, condition.id);
            Check(gated.Options.Single().id == "leave" && !gated.TryChoose("share", gated.Visit), "hidden choice cannot execute");
            p.variables[0].name = "友好";
            gated.Values["aff.lin"] = 2;
            gated.RefreshOptions();
            Check(gated.Options.Count == 2 && gated.TryChoose("share", gated.Visit) && gated.Values["aff.lin"] == 4,
                "variable rename keeps condition and effect references");
            foreach (var option in condition.options)
                option.condition = new Test { var = "aff.lin", op = "gt", value = 0 };
            Check(new StoryRunner(p, "umbrella").Current.id == "alone", "fallback");
            var limited = new StoryRunner(p, "umbrella", null, new Dictionary<string, int> { ["aff.lin"] = int.MaxValue });
            limited.Choose("share");
            Check(limited.Values["aff.lin"] == 10, "clamp");
            condition.options[0].effects.Add(new Effect { var = "missing", value = -9 });
            var rollback = new StoryRunner(p, "umbrella", null, new Dictionary<string, int> { ["aff.lin"] = 2 });
            rollback.Choose("share");
            Check(rollback.Error.Length > 0 && rollback.Values["aff.lin"] == 2, "invalid effect rolls back");

            p = StoryGraph.Sample();
            var rain = p.nodes.Find(n => n.id == "raincut");
            rain.steps.Clear();
            rain.steps.Add(new Step { id = "bump", op = "Add", var = "aff.lin", value = 1 });
            rain.steps.Add(new Step { id = "play", op = "PlayStoryboard", boardId = "rain" });
            p.boards.Add(new Board { id = "rain", durationMs = 1800 });
            var board = new StoryRunner(p, rain.id) { ElapsedMs = 1200 };
            string snap = board.Snapshot();
            board.Advance();
            board.Restore(snap);
            Check(board.ElapsedMs == 1200 && board.Values["aff.lin"] == 1, "board seek with no replay");
            CheckCommand();
            CheckLayers();
            CheckDialogueStage();
            CheckCgTransitions();
            CheckCastMotion();
            CheckPortraitActions();
            CheckVariants();
            p.nodes.Add(new Node { id = "obsolete", type = "Call", next = "raincut" });
            Check(StoryGraph.Validate(p).Count>0,"obsolete reuse nodes are not valid");
            p.nodes.RemoveAt(p.nodes.Count-1);
            p.nodes.Add(new Node { id = "loop", type = "Jump", next = "loop" });
            Check(StoryGraph.Validate(p).Count > 0 && new StoryRunner(p, "loop").Error.Length > 0, "immediate loop");

            string root = Path.Combine(Path.GetTempPath(), "CubiscStoryCheck-" + Guid.NewGuid().ToString("N"));
            try
            {
                var storage = new StorySaveStore(root);
                string slot = storage.Save(board);
                board.Advance();
                storage.Save(board, slot);
                for (int i = 1; i < 8; ++i) storage.Save(board);
                Check(storage.Slots().Distinct().Count() == 8, "independent slots");
                storage.LoadBackup(board, slot);
                Check(board.Current.id == "raincut" && board.ElapsedMs == 1200, "last valid backup");
                storage.Load(board, slot);
                Check(board.Current.id == "alone", "latest valid save");
                rejected = false;
                try { storage.Load(board, "../escape"); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "slot validation");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

            return "Cubisc Story checks passed · typed variables, interpolation, ordered variants, scenes, portrait motion, focus, skins, nested folders, interruption, choices, groups, rollback, restore and backup";
        }

        static void CheckPortraitActions()
        {
            var p = StoryGraph.Sample();
            foreach (string image in new[] { "normal", "smile" })
                p.assets.Add(new Media { id = image, kind = "image", path = "assets/" + image + ".png" });
            var steps = p.nodes.Find(n => n.id == "platform").steps;
            steps.Clear();
            const string name = "测试演员";
            Step Act(string id, string preset, string swap = "")
            {
                var step = new Step { id = id, op = "AnimatePortrait", actorName = name,
                    animation = preset, durationMs = 500, assetId = swap };
                steps.Add(step);
                return step;
            }
            void Say(string id, string speaker = "") => steps.Add(new Step { id = id, speaker = speaker, text = "Hello" });
            steps.Add(new Step { id = "actors", op = "SetCast", cast = {
                new Portrait { name = name, assetId = "normal", enter = "None" },
                new Portrait { name = "乙", assetId = "normal", enter = "None" }
            }});
            Act("actor.jump", "Jump");
            Act("left", "LeanLeft");
            Say("animated", name);
            Act("mirror", "Flip");
            Say("reverse", "乙");
            var swap = Act("swap", "Flip", "smile");
            Say("changed");
            Act("fall", "Fall");
            Say("fallen");
            Act("rise", "Stand");
            Say("up");
            Act("right", "LeanRight");
            Say("tilt");
            Act("reset", "Restore");
            Say("ready");
            Check(StoryGraph.Validate(p).Count == 0, "portrait actions fixture");
            var row = new CastMotion(steps[0]);
            row.Change(new Step { op = "SetCast", cast = {
                new Portrait { name = name, assetId = "normal", state = "Inactive", enter = "None" },
                new Portrait { name = "乙", assetId = "normal", enter = "None" }
            }});
            row.Tick(.09f);
            Check(Math.Abs(row.Items[0].Activation - .5f) < .001f, "authored inactive transition");
            row.SetFocus(name);
            row.Tick(.09f);
            Check(Math.Abs(row.Items[0].Activation - .75f) < .001f, "reverse focus from displayed intensity");
            var run = new StoryRunner(p);
            CastMotion.Item First() => run.Portraits.Items[0];
            run.TickScene(.25f);
            Check(run.Step.id == "animated" && First().Lift == 120 && First().Angle == 6.5f, "nonblocking independent actions");
            var saved = run.Snapshot();
            Check(!saved.Contains(name), "action tracks contain no character names");
            bool rejected = false;
            try { run.Restore(saved.Replace("actor.jump", "mirror")); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && run.Snapshot() == saved, "mismatched action track rejected atomically");
            run.Restore(saved);
            run.TickScene(.25f);
            Check(First().Lift == 0 && First().Angle == 13 && !run.Portraits.Playing, "jump restores height and retains lean");
            run.Advance();
            run.TickScene(.09f);
            run.Restore(run.Snapshot());
            Check(Math.Abs(First().Activation - .5f) < .001f, "restore during focus change");
            run.TickScene(.41f);
            Check(First().ScaleX == -1 && First().Activation == 0, "mirror, dim and hold");
            run.Advance();
            run.TickScene(.2f);
            Check(First().ImageId == "normal", "flip retains original image until edge-on");
            run.Restore(run.Snapshot());
            run.TickScene(.05f);
            Check(First().ScaleX == 0 && First().ImageId == "smile", "flip replaces artwork at midpoint");
            run.TickScene(.25f);
            run.Restore(run.Snapshot());
            Check(First().ScaleX == 1 && First().ImageId == "smile", "swapped art persists");
            run.Advance();
            run.TickScene(.5f);
            Check(First().Angle == -88, "fallen");
            var direct = new StoryRunner(p, "platform", "fallen");
            Check(direct.Portraits.Items[0].Angle == -88 && direct.Portraits.Items[0].ImageId == "smile",
                "direct rehearsal settles prior actions");
            foreach (var angle in new[] { 0, -13, 0 })
            {
                run.Advance();
                run.TickScene(.5f);
                Check(First().Angle == angle, "stand, lean right and restore");
            }
            swap.assetId = "missing";
            Check(StoryGraph.Validate(p).Count != 0, "flip image must exist");
            swap.assetId = "";
            swap.actorName = "";
            Check(StoryGraph.Validate(p).Count != 0, "portrait action requires target");
            swap.actorName = name;
            swap.animation = "undefined";
            Check(StoryGraph.Validate(p).Count != 0, "portrait action requires known preset");
        }

        static void CheckCastMotion()
        {
            var p = StoryGraph.Sample();
            foreach (string image in new[] { "normal", "smile", "guest" })
                p.assets.Add(new Media { id = image, kind = "image", path = "assets/" + image + ".png" });
            var first = new Step { id = "actors", op = "SetCast", cast = {
                new Portrait { name = "客人", assetId = "normal", enter = "Left", enterMs = 500, offsetY = 130 }
            }};
            var second = new Step { id = "smiling", op = "SetCast", cast = {
                new Portrait { name = "客人", assetId = "smile", enter = "None", exit = "Down", exitMs = 400, offsetY = 130 }
            }};
            var hidden = new Step { id = "switch", op = "SetCast", cast = {
                new Portrait { name = "客人", assetId = "normal", state = "Hidden" },
                new Portrait { name = "新客", assetId = "guest", enter = "Up", enterMs = 200, exit = "None", offsetY = -80 }
            }};
            var node = p.nodes.Single(n => n.id == "platform");
            node.steps.Clear();
            node.steps.AddRange(new[] { first, new Step { id = "hello", text = "好久不见" },
                second, new Step { id = "smile", text = "请进", speaker = "客人" },
                hidden, new Step { id = "switching", text = "欢迎光临" },
                new Step { id = "clear.row", op = "SetCast" }, new Step { id = "empty", text = "再会" }
            });
            Check(StoryGraph.Validate(p).Count == 0, "valid portrait transitions");
            var run = new StoryRunner(p);
            CastMotion.Item Solo() => run.Portraits.Items.Single();
            Check(Solo().X == -240 && Solo().Y == 130 && Solo().Opacity == 0, "offset with lateral entry");
            run.TickScene(.25f);
            run.Advance();
            Check(Solo().Actor.assetId == "smile" && Solo().X == -120 && Solo().Opacity == .5f, "expression keeps entrance");
            var halfway = run.Snapshot();
            run.TickScene(.25f);
            Check(Solo().Opacity == 1 && Solo().X == 0 && !run.Portraits.Playing, "settled entrance");
            run.Advance();
            run.TickScene(.1f);
            var pair = run.Portraits.Items;
            Check(pair.Count == 2 && pair[0].Exiting && pair[0].ExitLit && pair[0].Y == 105 &&
                  pair[1].Y == 0 && pair[1].Opacity == .5f, "old exits while new enters");
            string moving = run.Snapshot();
            Check(!moving.Contains("客人") && !moving.Contains("新客"), "cast snapshot omits names");
            run.TickScene(.3f);
            Check(!run.Portraits.Playing && Solo().Y == -80 && Solo().Actor.assetId == "guest", "negative offset and exit removal");
            run.Advance();
            Check(run.Portraits.Items.Count == 0 && !run.Portraits.Playing, "instant clear");
            run.Restore(moving);
            Check(run.Portraits.Items[0].Y == 105 && run.Portraits.Items[1].Opacity == .5f, "simultaneous tracks restored");
            foreach (var invalid in new[] { moving.Replace("\"smiling\"", "\"missing\""), moving.Replace("\"slot\": 0", "\"slot\": -1") })
            {
                bool rejected = false;
                try { run.Restore(invalid); } catch (InvalidDataException) { rejected = true; }
                Check(rejected && run.Snapshot() == moving, "reject stale transition atomically");
            }
            run.Restore(halfway);
            run.Advance();
            Check(run.Portraits.Items[0].Opacity == .5f && run.Portraits.Items[0].X == -120, "exit starts at current position");
            var direct = new StoryRunner(p, node.id, "smile");
            Check(!direct.Portraits.Playing && direct.Portraits.Items.Single().Y == 130, "settled direct entry");
            var track = new CastMotion(second);
            track.Change(null);
            track.Tick(.2f);
            track.Change(first);
            Check(track.Items.Single().Y == 50 && track.Items[0].Opacity == .5f, "uninterrupted return during exit");
            track.Tick(.5f);
            Check(track.Items.Single().Y == 130 && !track.Playing, "return completes");
            first.cast[0].offsetY = -1081;
            first.cast[0].enterMs = 60001;
            first.cast[0].exit = "missing";
            Check(StoryGraph.Validate(p).Count >= 3, "validate offset, duration and preset");
        }

        static void CheckVariants()
        {
            var p = StoryGraph.Sample();
            var name = new Variable { id = "person", name = "name", type = "string", stringDefault = "林" };
            p.variables.Add(name);
            p.variables.Add(new Variable { id = "cost", name = "xyz", type = "float", floatDefault = .25f,
                floatMin = 0, floatMax = 2.5f });
            var menu = p.nodes.Single(n => n.id == "umbrella");
            var reply = p.nodes.Single(n => n.id == "raincut");
            menu.options[0].condition = new Test { var = "person", op = "ne", stringValue = "锁" };
            menu.options[0].effects.Add(new Effect { var = "cost", floatValue = .5f });
            menu.options[0].effects.Add(new Effect { var = "person", stringValue = "先生" });
            var line = reply.steps[0];
            line.text = "默认 {name}";
            line.speaker = "{name}";
            line.variants.AddRange(new[] {
                new DialogueVariant { id = "both", nodeId = menu.id, optionId = "share",
                    text = "{{name}} {name} {xyz} {aff.lin}", condition = new Test { var = "cost", op = "gt", floatValue = .5f } },
                new DialogueVariant { id = "first", nodeId = menu.id, optionId = "share", text = "分支一" },
                new DialogueVariant { id = "other", nodeId = menu.id, optionId = "leave", text = "分支二" },
                new DialogueVariant { id = "value", text = "只看变量", condition = new Test { var = "person", op = "eq", stringValue = "林" } }
            });
            reply.steps.Add(new Step { id = "clear.name", op = "Set", var = "person", stringValue = "" });
            reply.steps.Add(new Step { id = "pause", op = "Wait", durationMs = 250 });
            reply.steps.Add(new Step { id = "next", text = "默认", variants = {
                new DialogueVariant { id = "later", nodeId = menu.id, optionId = "share", text = "仍在同一节点" }
            }});
            var branch = p.nodes.Single(n => n.id == "check");
            branch.test = new Test { var = "cost", op = "gte", floatValue = .75f };
            Check(StoryGraph.Validate(p).Count == 0, "typed project");
            var run = new StoryRunner(p, menu.id);
            Check(run.TrySetValue("person", "锁") && run.Options.Count == 1, "string option condition");
            run.TrySetValue("person", "林");
            string start = run.Snapshot();
            run.Choose("share");
            const string expected = "{name} 林先生 0.75 2";
            Check(run.SpeechText == expected && run.SpeechSpeaker == "林先生" && run.SpeechVariantId == "both",
                "both filters after effects and first match");
            run.Advance();
            string wait = run.Snapshot();
            Check(run.ValueText("person") == "" && !wait.Contains("同一节点") && !wait.Contains("{name}"),
                "no authored template in snapshot");
            run.Restore(wait);
            Check(run.SpeechText == expected && run.SpeechSpeaker == "林先生", "held line keeps original bindings");
            run.Advance();
            Check(run.SpeechText == "仍在同一节点", "option is available to each Say in the next node");
            run.Advance();
            Check(run.Current.id == "together", "float branch");
            run.Restore(start);
            run.Choose("leave");
            Check(run.SpeechText == "分支二", "same destination, different option");
            run.Restore(start);
            run.TrySetValue("cost", "-1");
            run.Choose("share");
            Check(run.SpeechText == "分支一" && run.FloatValues["cost"] == .5f, "failed AND and clamp");
            var direct = new StoryRunner(p, reply.id);
            Check(direct.SpeechText == "只看变量", "value only");
            Check(!direct.TrySetValue("cost", "NaN") && !direct.TrySetValue("cost", "3,5") &&
                direct.TrySetValue("person", "{xyz}") && direct.SpeechText == "默认 {xyz}", "literal substitution and fallback");
            string original = direct.Snapshot();
            bool rejected = false;
            try { direct.Restore(original.Replace("0.25", "3.25")); } catch (InvalidDataException) { rejected = true; }
            Check(rejected && direct.Snapshot() == original, "typed restore is atomic");

            var group = StoryGraph.Group(p, new List<string> { menu.id, reply.id });
            var asset = StoryGraph.SaveSubgraph(p, group.id, "合流");
            StoryGraph.RenameVariable(p, name, "姓名");
            Check(line.variants[0].text == "{{name}} {姓名} {xyz} {aff.lin}" &&
                !StoryText.Contains(line.variants[0].text, "name"), "rename respects escaped tokens");
            var instance = StoryGraph.InstantiateSubgraph(p, asset.id, "", 200, 300);
            var copy = new StoryRunner(p, instance.id);
            copy.Choose("share");
            Check(copy.SpeechText == expected && copy.Step.variants[0].nodeId != menu.id, "instance remapping");
            menu.options[0].effects.Add(new Effect { var = "bad" });
            run.Restore(start);
            run.Choose("share");
            Check(run.Error != "" && run.ValueText("person") == "林" && run.ValueText("cost") == "0.25", "typed effect rollback");
            menu.options[0].effects.RemoveAt(menu.options[0].effects.Count - 1);
            line.variants[0].optionId = "removed";
            line.variants[1].text = "{missing}";
            line.variants[3].condition.op = "lt";
            var invalid = StoryGraph.Validate(p);
            foreach (string marker in new[] { "未关联直接连入的选项", "未定义的占位符", "字符串只支持" })
                Check(invalid.Exists(item => item.Contains(marker)), "reject " + marker);
        }

        static void CheckCgTransitions()
        {
            var p = StoryGraph.Sample();
            p.assets.Add(new Media { id = "sky", kind = "image", path = "assets/sky.png" });
            p.assets.Add(new Media { id = "sea", kind = "image", path = "assets/sea.png" });
            var block = p.nodes.Find(n => n.id == "platform");
            var show = new Step { id = "cg.show", op = "ShowCG", assetId = "sky", durationMs = 800 };
            var hide = new Step { id = "cg.hide", op = "HideCG", durationMs = 400 };
            block.steps.InsertRange(0, new[] {
                show, new Step { id = "cg.sky", text = "Clouds" }, hide, new Step { id = "cg.gone", text = "Silence" }
            });
            foreach (var mode in new[] { "Checker", "Brush", "Black", "White", "Radial", "Horizontal", "Vertical" })
            {
                show.cgTransition = hide.cgTransition = mode;
                Check(StoryGraph.Validate(p).Count == 0, "CG transition " + mode);
                var run = new StoryRunner(p, block.id, show.id);
                run.Advance();
                run.TickScene(.2f);
                Check(run.Step.id == "cg.sky" && run.Cg.Progress == .25f && run.Cg.Preset == mode, "CG show");
                string entering = run.Snapshot();
                run.Advance();
                run.Advance();
                Check(run.Step.id == "cg.gone" && run.Cg.Progress == .75f && run.Cg.VisibleId == "sky", "CG reverse");
                run.TickScene(.1f);
                Check(!run.Cg.Playing && run.Cg.VisibleId == "", "CG exit completes");
                run.Restore(entering);
                Check(run.Cg.Progress == .25f && run.Cg.Preset == mode, "CG reveal restore");
                run.TickScene(.6f);
                run.Advance();
                run.Advance();
                run.TickScene(.2f);
                string leaving = run.Snapshot();
                run.TickScene(1f);
                run.Restore(leaving);
                Check(run.VisualAssetId == "" && run.Cg.PreviousId == "sky" && run.Cg.Progress == .5f, "CG exit restore");
                foreach (string bad in new[] { leaving.Replace("\"sky\"", "\"missing\""),
                    leaving.Replace("\"" + mode + "\"", "\"missing\""), leaving.Replace("\"durationMs\": 400", "\"durationMs\": 1") })
                {
                    bool rejected = false;
                    try { run.Restore(bad); } catch (InvalidDataException) { rejected = true; }
                    Check(rejected && run.Snapshot() == leaving, "corrupt CG saves fail atomically");
                }
                var direct = new StoryRunner(p, block.id, hide.id);
                Check(!direct.Cg.Playing && direct.VisualAssetId == "sky", "direct rehearsal settles earlier CG");
                direct.Advance();
                Check(direct.Cg.Playing && direct.Cg.Progress == 0, "direct rehearsal starts selected CG");
            }
            hide.op = "ShowCG";
            hide.assetId = "sea";
            var swap = new StoryRunner(p, block.id, hide.id);
            swap.Advance();
            Check(swap.Cg.PreviousId == "sky" && swap.VisualAssetId == "sea", "CG replaces a previous image");
            hide.durationMs = 0;
            var cut = new StoryRunner(p, block.id, hide.id);
            cut.Advance();
            Check(!cut.Cg.Playing && cut.VisualAssetId == "sea", "zero-duration cut");
            hide.cgTransition = "unknown";
            Check(StoryGraph.Validate(p).Count != 0, "reject invalid CG preset");
            hide.cgTransition = "Radial";
            hide.durationMs = CgTransition.MaxMs + 1;
            Check(StoryGraph.Validate(p).Count != 0, "reject invalid CG time");
        }

        static void CheckDialogueStage()
        {
            var p = StoryGraph.Sample();
            foreach (string id in new[] { "port", "face", "card", "panel" })
                p.assets.Add(new Media { id = id, kind = "image", path = "assets/" + id + ".png" });
            p.assets.Add(new Media { id = "song", kind = "audio", path = "assets/theme.wav" });
            p.ui.dialogAssetId = "panel";
            p.ui.optionAssetId = "panel";
            p.ui.optionHoverAssetId = "card";
            p.ui.textColor = "fFeEaA";
            var cast = new Step
            {
                id = "lineup", op = "SetCast", spacing = -96,
                cast =
                {
                    new Portrait { name = "渔夫", assetId = "face" },
                    new Portrait { name = "领航员", assetId = "face", state = "Inactive", height = 72 },
                    new Portrait { name = "旅客", assetId = "face", state = "Hidden" }
                }
            };
            for (int i = 0; i < 128; ++i)
                cast.cast.Add(new Portrait { name = "extra" + i, assetId = "face" });
            var manual = new Step { id = "manual", op = "SetCast", followSpeaker = false,
                cast = { new Portrait { name = "渔夫", assetId = "face" } } };
            var n = p.nodes.Find(item => item.id == "platform");
            n.steps.Clear();
            n.steps.AddRange(new[]
            {
                new Step { id = "setPort", op = "SetScene", assetId = "port" },
                cast,
                new Step { id = "arrival", speaker = "领航员", text = "入港了。" },
                new Step { id = "cg", op = "ShowCG", assetId = "card" },
                new Step { id = "reply", speaker = "渔夫", focus = "领航员", text = "小心暗礁。" },
                new Step { id = "hide", op = "HideCG" },
                new Step { id = "aside", speaker = "旅客", text = "咦？" },
                new Step { id = "look", speaker = "渔夫", text = "快看。" },
                manual,
                new Step { id = "pause", op = "Wait", durationMs = 200 },
                new Step { id = "no.auto", speaker = "渔夫", text = "靠岸。" },
                new Step { id = "manual.focus", focus = "渔夫", text = "船停了。" },
                new Step { id = "reset", op = "SetCast" },
                new Step { id = "outside", text = "上岸了。" },
                new Step { id = "clearScene", op = "SetScene" }
            });
            Check(StoryGraph.Validate(p).Count == 0, "unbounded row and skin");
            var run = new StoryRunner(p);
            Check(run.SceneAssetId == "port" && run.Cast == cast && run.Focus == "领航员" &&
                  cast.cast.Count == 131 && cast.cast[1].state == "Inactive", "speaker does not mutate authored state");
            string first = run.Snapshot();
            Check(!first.Contains("领航员") && !first.Contains("入港") && !first.Contains("panel.png"), "stage saves by ID");
            run.Advance(); run.Advance();
            Check(run.Focus == "领航员" && run.SceneAssetId == "port" && run.VisualAssetId == "card",
                "manual override and independent CG");
            var direct = new StoryRunner(p, n.id, "reply");
            Check(direct.Cast == cast && direct.SceneAssetId == "port" && direct.VisualAssetId == "card" &&
                  direct.Focus == "领航员", "direct entry replays local layers");
            run.Advance(); run.Advance();
            Check(run.Step.id == "aside" && run.Focus == "" && run.VisualAssetId == "" &&
                  run.SceneAssetId == "port" && run.Cast == cast, "hidden speakers stay hidden when CG closes");
            run.Advance();
            Check(run.Focus == "渔夫", "speaker change");
            run.Advance();
            Check(run.Cast == manual && run.Focus == "" && run.LastSpeech.id == "look", "new lineup resets focus");
            string pause = run.Snapshot();
            run.Advance();
            Check(run.Focus == "", "automatic focus disabled");
            run.Advance();
            Check(run.Focus == "渔夫", "explicit override without auto");
            run.Advance();
            Check(run.Cast.cast.Count == 0 && run.SceneAssetId == "port" && run.Focus == "", "clear row");
            run.Advance();
            Check(run.Options.Count == 2 && run.SceneAssetId == "", "clear background");
            run.Restore(first);
            Check(run.Cast == cast && run.Focus == "领航员" && run.SceneAssetId == "port", "restore stage state");
            run.Restore(pause);
            Check(run.Cast == manual && run.Focus == "" && run.Step.id == "pause", "restore after cast replacement");
            foreach (var bad in new[] { first.Replace("lineup", "missing"), first.Replace("\"port\"", "\"song\""),
                         first.Replace("\"saveVersion\": 4", "\"saveVersion\": 3") })
            {
                bool rejected = false;
                try { run.Restore(bad); } catch (InvalidDataException) { rejected = true; }
                Check(rejected && run.Snapshot() == pause, "atomic rejection of stale stage data");
            }
            p.ui.optionHoverAssetId = "song";
            Check(StoryGraph.Validate(p).Count > 0, "skin requires images");
            p.ui.optionHoverAssetId = "";
            p.ui.speakerColor = "#abc";
            Check(StoryGraph.Validate(p).Count > 0, "skin color");
            p.ui.speakerColor = "eeeeee";
            cast.cast[1].name = cast.cast[0].name;
            Check(StoryGraph.Validate(p).Count > 0, "duplicate actor");
            cast.cast[1].name = "领航员";
            cast.cast[0].state = "invalid";
            Check(StoryGraph.Validate(p).Count > 0, "invalid portrait state");
            cast.cast[0].state = "Active";
            cast.cast[2].assetId = "missing";
            Check(StoryGraph.Validate(p).Count > 0, "portrait reference required even when hidden");
        }

        static void CheckLayers()
        {
            var project = StoryGraph.Sample();
            var n = project.nodes.Find(node => node.id == "platform");
            n.steps.Clear();
            project.assets.Add(new Media { id="cover", kind="image", path="assets/cover.png" });
            project.assets.Add(new Media { id="movie", kind="video", path="assets/movie.mp4" });
            project.boards.Add(new Board { id="sequence", clips={
                new Clip { id="hold", assetId="cover", durationMs=800, hold=true }
            }});
            n.steps.AddRange(new[]{
                new Step {id="paint",op="ShowCG",assetId="cover"},
                new Step {id="cine",op="PlayStoryboard",boardId="sequence",background=true},
                new Step {id="vid",op="PlayVideo",assetId="movie",background=true},
                new Step {id="line",op="Say",text="演出中"},
                new Step {id="clear",op="HideCG"},
                new Step {id="kill",op="StopStoryboard"},
                new Step {id="mute",op="StopAudio",lane="All"},
                new Step {id="close",op="StopVideo"}
            });
            string first=StoryGraph.PackCommand(n,0,3,"片头");
            string empty=StoryGraph.PackCommand(n,n.steps.Count,0,"片尾");
            Check(StoryGraph.MoveCommand(n,5,n.steps.Count,empty),"drag into empty group");
            Check(StoryGraph.MoveCommand(n,5,n.steps.Count,empty),"drag second member");
            Check(StoryGraph.MoveCommand(n,9,8,empty) && n.steps[8].id=="kill","reorder within folder");
            Check(StoryGraph.MoveCommand(n,8,10,empty) && n.steps[8].id=="clear","move to last");
            Check(StoryGraph.MoveCommand(n,7,4,first),"nest folder in another");
            Check(!StoryGraph.MoveCommand(n,0,6,empty),"cannot drag into descendant");
            Check(StoryGraph.MoveCommand(n,4,n.steps.Count,""),"drag nested folder to root");
            Check(StoryGraph.MoveCommand(n,8,5,""),"extract first item");
            Check(StoryGraph.MoveCommand(n,9,6,""),"extract last item");
            Check(n.steps[5].id=="clear" && n.steps[6].id=="kill" && n.steps[9].id==empty,"empty group preserved");
            Check(StoryGraph.Validate(project).Count==0,"valid groups and interrupt steps");
            var run = new StoryRunner(project);
            run.Advance();run.Advance();run.Advance();
            Check(run.Step.id=="line" && run.BackgroundBoard?.id=="cine" && run.BackgroundVideo?.id=="vid" &&
                run.VisualAssetId=="cover","nonblocking layers");
            run.BackgroundBoardMs=400;run.BackgroundVideoMs=310;
            var snapshot=run.Snapshot();
            run.Advance();run.Advance();
            Check(run.VisualAssetId=="" && run.Step.id=="kill","hide backdrop");
            run.Advance();
            Check(run.VisualAssetId=="" && run.BackgroundBoard==null && run.BackgroundVideo!=null &&
                run.Step.op=="StopAudio" && run.Step.lane=="All","board cancellation skips final CG");
            run.Advance();run.Advance();
            Check(run.BackgroundVideo==null && run.Options.Count>0,"video stop");
            run.Restore(snapshot);
            Check(run.BackgroundBoardMs==400 && run.BackgroundVideoMs==310 && run.BackgroundVideo.id=="vid" &&
                run.BackgroundBoard.id=="cine","background restore");
            run.Advance();run.Advance();run.FinishBackgroundBoard(true);
            Check(run.VisualAssetId=="cover","normal completion holds still");
            n.steps[5].commandId=first;
            Check(StoryGraph.Validate(project).Count>0,"discontinuous folder rejected");
        }

        static void CheckCommand()
        {
            var project = StoryGraph.Sample();
            project.revisionId = 4;
            project.contentVersion = "私有试稿";
            project.assets.Add(new Media { id = "front", kind = "image", path = "assets/front.png" });
            project.assets.Add(new Media { id = "back", kind = "image", path = "assets/back.png" });
            project.boards.Add(new Board
            {
                id = "cut",
                clips =
                {
                    new Clip { id = "fg", assetId = "front", layer = 1, durationMs = 400, hold = true },
                    new Clip { id = "bg", assetId = "back", layer = 0, startMs = 300, durationMs = 400, hold = true }
                }
            });
            var node = project.nodes.Find(n => n.id == "platform");
            node.steps.Add(new Step { id = "hide", op = "DialogVisibility" });
            node.steps.Add(new Step { id = "cut", op = "PlayStoryboard", boardId = "cut" });
            node.steps.Add(new Step { id = "show", op = "DialogVisibility", value = 1 });
            string id = StoryGraph.PackCommand(node, 1, 3, "无对白演出");
            Check(StoryGraph.Validate(project).Count == 0 && node.steps.Count(s => s.commandId == id) == 3,
                "command metadata");
            var run = new StoryRunner(project);
            run.Advance();
            Check(run.Step?.id == "cut" && !run.DialogVisible && run.LastSpeech == node.steps[0], "hide in command");
            string snapshot = run.Snapshot();
            Check(!snapshot.Contains("私有试稿") && !snapshot.Contains("雨这么大"), "authoring metadata omitted");
            run.Advance();
            Check(run.DialogVisible && run.Options.Count == 2 && run.VisualAssetId == "front", "show after command and hold top layer");
            project.contentVersion = "label change";
            run.Restore(snapshot);
            Check(!run.DialogVisible && run.LastSpeech == node.steps[0], "restore mid command");
            var direct = new StoryRunner(project, node.id, "cut");
            Check(!direct.DialogVisible && direct.LastSpeech == node.steps[0], "direct rehearsal at command member");
            StoryGraph.UnpackCommand(node, id);
            Check(node.steps.All(s => s.commandId == "") && node.steps[2].id == "cut", "unpack keeps step addresses");
            project.revisionId++;
            project.variables[0].name = "改名后的好感度";
            run.Restore(snapshot);
            Check(run.Values["aff.lin"] == 0 && run.Step?.id == "cut", "compatible rename and revision");
            project.revisionId = 3;
            try { run.Restore(snapshot); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("A future revision should not load");
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Cubisc/Tests/Story")]
        static void RunMenu() => UnityEngine.Debug.Log(Run());
#endif
    }
}
