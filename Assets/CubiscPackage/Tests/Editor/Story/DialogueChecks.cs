using System;
using System.IO;
using System.Linq;

namespace Cubisc.Story.Tests
{
    public static class DialogueChecks
    {
        const string Score = "aff.lin";

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Dialogue: " + message);
        }

        static void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Dialogue accepted " + message);
        }

        // Two lines in a single visit, with an effect before each. The two choices
        // converge on the same line and branch again based on the accumulated score.
        static StoryProject Fixture(string id)
        {
            var p = StoryGraph.Sample();
            p.projectId = id;
            p.revisionId = 1;
            p.contentVersion = "内部版本标签";
            p.assets.Add(new Media { id = "dock", kind = "image", path = "assets/scene.png" });
            var block = p.nodes.Single(n => n.id == "platform");
            block.steps.InsertRange(0, new[]
            {
                new Step { id = "scene", op = "SetScene", assetId = "dock" },
                new Step { id = "lineup", op = "SetCast", cast = { new Portrait { name = "林", assetId = "dock" } } },
                new Step { id = "one", op = "Add", var = Score, value = 1 }
            });
            block.steps.Add(new Step { id = "two", op = "Add", var = Score, value = 1 });
            block.steps.Add(new Step { id = "say.again", speaker = "林", text = "听到了吗？" });
            p.nodes.Single(n => n.id == "raincut").steps.Insert(0, new Step { id = "clear", op = "SetScene" });
            Check(StoryGraph.Validate(p).Count == 0, "invalid fixture");
            return p;
        }

        static void Next(DialoguePlayback book)
        {
            book.Runner.Advance();
            book.Record();
        }

        static void Select(DialoguePlayback book, string id)
        {
            var visit = book.Runner.Visit;
            Check(book.Choose(id, visit) && !book.Choose(id, visit), "exactly one choice per visit");
            book.Record();
        }

        static void ReadToChoice(DialoguePlayback book)
        {
            var run = book.Runner;
            book.Record();
            book.Record();
            Check(book.Log.Count == 1 && !book.CanRewind && run.Values[Score] == 1, "redraw duplicates");
            book.SetMode(ReadMode.Rewind);
            Check(book.Mode == ReadMode.Manual && book.Tick(10f) == ReadAction.None, "rewind before first line");
            long firstVisit = run.Visit;
            book.FastSeconds = .15f;
            book.Toggle(ReadMode.FastForward);
            Check(book.Tick(.1f) == ReadAction.None && book.Tick(.06f) == ReadAction.Advance &&
                run.Step.id == "say.ask", "fast-forward must leave advancement to host");
            Next(book);
            Check(run.Visit == firstVisit && book.Log.Count == 2 && run.Values[Score] == 2 &&
                book.Mode == ReadMode.FastForward, "same-node history and fast-forward");
            book.Toggle(ReadMode.FastForward);
            Check(book.Mode == ReadMode.Manual, "toggle off");
            book.AutoSeconds = .5f;
            book.SecondsPerCharacter = .1f;
            book.SetMode(ReadMode.Auto);
            Check(book.Tick(.8f) == ReadAction.None && book.Tick(.25f) == ReadAction.Advance, "auto reading delay");
            Next(book);
            Check(run.Options.Count == 2 && book.Log.Count == 3 && book.Log[2].IsChoice &&
                book.Mode == ReadMode.Manual, "auto stops at choice");
            book.SetMode(ReadMode.FastForward);
            Check(book.Tick(10f) == ReadAction.None && !book.Choose("share", run.Visit + 1) &&
                run.Values[Score] == 2, "fast-forward cannot choose or apply effects");
        }

        static void ChangeRoute(DialoguePlayback book)
        {
            var run = book.Runner;
            book.SetMode(ReadMode.Rewind);
            Check(book.Tick(.01f) == ReadAction.None && book.Tick(1f) == ReadAction.Restored &&
                book.Mode == ReadMode.Rewind && run.Step?.id == "say.rain" && run.Values[Score] == 4 &&
                run.SceneAssetId == "", "rewind to previous line");
            Check(book.Tick(1f) == ReadAction.Restored && book.Mode == ReadMode.Manual && run.Options.Count == 2 &&
                run.Values[Score] == 2 && run.SceneAssetId == "dock" && run.Focus == "林" &&
                book.Log.Count == 3 && book.Log[2].IsChoice, "rewind restores stage, score and choice");
            Select(book, "leave");
            Check(book.Log[2].Text == "道声抱歉，先走一步" && run.Values[Score] == 1, "alternate choice");
            Next(book);
            Check(run.Ended && run.Current.id == "alone" && book.Log.Count == 5, "new route replaces old tail");
        }

        static void TypedHistory(StorySaveStore store)
        {
            var p = new StoryProject { projectId = "typed", entry = "menu", revisionId = 1 };
            var name = new Variable { id = "who", name = "name", type = "string", stringDefault = "Lin" };
            var price = new Variable { id = "cost", name = "price", type = "float", floatDefault = 2.5f };
            p.variables.Add(name);
            p.variables.Add(price);
            var menu = new Node { id = "menu", type = "Choice", title = "{name}", options = {
                new Option { id = "yes", target = "return", text = "Buy for {price}", effects = {
                    new Effect { op = "Set", var = name.id, stringValue = "Yue" },
                    new Effect { var = price.id, floatValue = -1.25f }
                }},
                new Option { id = "no", target = "return", text = "Leave" }
            }};
            var greeting = new Step { id = "greet", speaker = "{name}", text = "Hello", variants = {
                new DialogueVariant { id = "thanks", nodeId = menu.id, optionId = "yes", text = "Thanks {name} · {price}",
                    condition = new Test { var = name.id, op = "eq", stringValue = "Yue" } }
            }};
            p.nodes.Add(menu);
            p.nodes.Add(new Node { id = "return", steps = {
                greeting, new Step { id = "set", op = "Set", var = name.id, stringValue = "Ming" },
                new Step { id = "after", text = "{name}" }
            }, next = "end" });
            p.nodes.Add(new Node { id = "end", type = "End", text = "Bye {name}" });
            var book = new DialoguePlayback(p);
            book.Record();
            Select(book, "yes");
            const string line = "Thanks Yue · 1.25";
            Check(book.Log[0].Text == "Buy for 2.5" && book.Log[1].Text == line, "effect timing");
            book.AutoSeconds = .1f;
            book.SecondsPerCharacter = .1f;
            book.SetMode(ReadMode.Auto);
            Check(book.Tick(.8f) == ReadAction.None && book.Tick(1.5f) == ReadAction.Advance, "resolved reading length");
            string slot = store.SaveDialogue(book);
            Next(book);
            Next(book);
            store.QuickSave(book);
            Check(book.Log[1].Text == line && book.Log.Last().Text == "Bye Ming", "frozen interpolation");
            StoryGraph.RenameVariable(p, name, "姓名");
            p.revisionId++;
            var resumed = new DialoguePlayback(p);
            store.QuickLoad(resumed);
            Check(resumed.Log[0].Speaker == "Lin" && resumed.Log[0].Text == "Buy for 2.5" &&
                resumed.Log[1].Speaker == "Yue" && resumed.Log[1].Text == line && resumed.Log[2].Text == "Ming",
                "typed history after rename");
            Check(store.ForProject(p.projectId, p).Single(e => e.Id == slot).Caption.Contains(line), "typed save title");
            resumed.Jump(1);
            Check(resumed.Runner.SpeechText == line && resumed.Runner.ValueText(name.id) == "Yue", "restored variant");
            resumed.Jump(0);
            Select(resumed, "no");
            Check(resumed.Runner.SpeechText == "Hello" && resumed.Runner.SpeechSpeaker == "Lin", "reselected fallback");
        }

        public static string Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "CubiscDialogue-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var store = new StorySaveStore(root);
                var book = new DialoguePlayback(Fixture("A"));
                ReadToChoice(book);
                Select(book, "share");
                Check(book.Runner.Values[Score] == 4 && book.Log[2].Text == "把伞分给林一半", "chosen option text");
                string manual = store.SaveDialogue(book);
                Next(book);
                Check(book.Runner.Current.id == "together", "first ending");
                string end = store.SaveDialogue(book);
                store.QuickSave(book);
                var slots = store.ForProject("A").ToList();
                Check(slots.Count == 3 && slots.Single(e => e.Quick).Id == StorySaveStore.QuickId("A") &&
                    slots.Single(e => e.Id == manual).StepId == "say.rain" &&
                    slots.Single(e => e.Id == end).NodeId == "together", "separate manual slots and quick slot");
                foreach (string file in Directory.GetFiles(root, "save.json", SearchOption.AllDirectories))
                {
                    string json = File.ReadAllText(file);
                    Check(json.Contains("\"dialogueLog\"") && !json.Contains("林") && !json.Contains("听到了吗") &&
                        !json.Contains("把伞") && !json.Contains("内部版本标签") && !json.Contains("scene.png"),
                        "saved dialogue must contain IDs only");
                }

                var updated = Fixture("A");
                updated.revisionId++;
                updated.nodes.Single(n => n.id == "platform").steps.Last().text = "新的台词";
                updated.nodes.Single(n => n.id == "umbrella").options[0].text = "新的选项";
                var resumed = new DialoguePlayback(updated);
                store.QuickLoad(resumed);
                Check(resumed.Log.Count == 5 && resumed.Log[1].Text == "新的台词" && resumed.Log[2].Text == "新的选项" &&
                    resumed.Log[0].Speaker == "林" && resumed.Runner.Current.id == "together", "history resolved by ID");
                ChangeRoute(resumed);
                store.QuickSave(resumed);
                store.LoadDialogue(resumed, manual);
                Check(resumed.Log.Count == 4 && resumed.Runner.Values[Score] == 4 && resumed.Runner.Step?.id == "say.rain",
                    "manual save retains first branch");
                store.QuickLoad(resumed);
                Check(resumed.Runner.Current.id == "alone" && resumed.Runner.Values[Score] == 1 &&
                    store.ForProject("A").Count() == 3, "quick save replaces only its own slot");
                resumed.Jump(0);
                Check(resumed.Runner.Values[Score] == 1 && resumed.Log.Count == 1 && !resumed.CanRewind,
                    "jump restores first line without replaying effect");
                Next(resumed);
                Check(resumed.Runner.Values[Score] == 2 && resumed.Log.Count == 2, "advance after jump applies effect once");
                Check(store.SaveDialogue(resumed, manual) == manual && store.ForProject("A").Count() == 3,
                    "manual overwrite");

                var other = new DialoguePlayback(Fixture("B"));
                other.Record();
                store.QuickSave(other);
                Expect<InvalidOperationException>(() => store.SaveDialogue(other, manual), "cross-project overwrite");
                Expect<InvalidOperationException>(() => store.SaveDialogue(other, StorySaveStore.QuickId("B")),
                    "manual overwrite of quick slot");
                Expect<InvalidOperationException>(() => store.Save(other.Runner, manual), "cross-project runner overwrite");
                Expect<InvalidOperationException>(() => store.Save(other.Runner, StorySaveStore.QuickId("B")),
                    "runner overwrite of quick slot");
                Expect<InvalidDataException>(() => store.LoadDialogue(other, end), "cross-project load");
                Check(other.Log.Count == 1 && other.Runner.Values[Score] == 1, "failed load changed current dialogue");
                store.QuickLoad(resumed);
                store.QuickLoad(other);
                Check(other.Runner.Step?.id == "say.ask" && resumed.Runner.Current.id == "alone" &&
                    store.ForProject("B").Single().Quick && store.ForProject("A").Count() == 3, "project isolation");
                TypedHistory(store);
                return "Dialogue PASS | auto, fast-forward, rewind, typed variants, log IDs, manual and quick slots, project isolation";
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Cubisc/Tests/Dialogue")]
        static void RunMenu() => UnityEngine.Debug.Log(Run());
#endif
    }
}
