using System;
using System.Linq;
using System.Collections.Generic;

namespace Cubisc.Story.Tests
{
    public static class SubgraphChecks
    {
        static void Check(bool value, string label)
        {
            if (!value) throw new InvalidOperationException("Subgraph: " + label);
        }

        public static string Run()
        {
            var p = new StoryProject { projectId = "assets", entry = "entry" };
            var block = new Node { id = "scene", x = 140, y = 75, next = "choice",
                steps = { new Step { id = "line", text = "original", textId = "localized" } } };
            StoryGraph.PackCommand(block, 0, 1, "Dialogue");
            StoryGraph.PackCommand(block, 0, 2, "Scene");
            var choice = new Node { id = "choice", x = 430, y = 85, type = "Choice", fallback = "end",
                options = { new Option { id = "ok", text = "Go", target = "end" } } };
            var entry = new Node { id = "entry", type = "Entry", next = "scene" };
            p.nodes.AddRange(new[] { entry, new Node { id = "other", type = "Jump", next = "choice" },
                block, choice, new Node { id = "end", type = "End" } });
            var original = StoryGraph.Group(p, new List<string> { "scene", "choice" });
            var asset = StoryGraph.SaveSubgraph(p, original.id, "Route");
            var clone = StoryGraph.InstantiateSubgraph(p, asset.id, "", 900, 225);
            var inputs = StoryGraph.Inputs(p, clone.id);
            Check(inputs.Count == 2, "open input order");
            var a = p.nodes.Single(n => n.id == inputs[0]);
            var b = p.nodes.Single(n => n.id == inputs[1]);
            Check(a.parent == clone.id && a.x == 900 && a.y == 225 && b.x == 1190 && a.next == b.id, "position and links");
            Check(a.steps[2].id != "line" && a.steps[2].textId == "" && a.steps[2].commandId == a.steps[1].id &&
                a.steps[1].commandId == a.steps[0].id && a.steps[0].id != block.steps[0].id, "nested command IDs");
            var outs = StoryGraph.Boundary(p, clone.id, false).ToList();
            Check(outs.Count == 2 && outs.All(e => e.Target == ""), "external sockets including fallback");
            b.options[0].target = "end"; b.fallback = "end";
            choice.options[0].target = a.id;
            choice.fallback = b.id;
            Check(StoryGraph.Inputs(p, clone.id).SequenceEqual(inputs), "inputs retained after wiring");
            var first = new StoryRunner(p);
            first.Advance(); first.Choose("ok");
            Check(first.Current?.id == a.id, "runtime enters concrete instance");
            first.Advance(); first.Choose("ok");
            Check(first.Ended && first.Error == "", "runtime exits instance");
            var lineId = a.steps[2].id;
            a.steps[2].text = "local";
            Check(block.steps[2].text == "original", "no aliases");
            StoryGraph.RevertSubgraph(p, clone.id);
            Node Current() => p.nodes.Single(n => n.id == inputs[0]);
            Check(Current().steps[2].text == "original" && Current().steps[2].id == lineId, "revert keeps stable IDs");
            block.steps[2].text = "revision";
            StoryGraph.ApplySubgraph(p, original.id);
            Check(Current().steps[2].text == "revision" && Current().steps[2].id == lineId, "apply");
            Check(StoryGraph.Boundary(p, clone.id, false).All(e => e.Target == "end") &&
                choice.options[0].target == inputs[0], "per-instance external wires");
            Check(StoryGraph.Validate(p).Count == 0, "valid materialized route");

            // Removing an output with a live consumer must not partially replace a peer.
            choice.options[0].target = block.id;
            bool blocked = false;
            try { StoryGraph.ApplySubgraph(p, original.id); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked && StoryGraph.Boundary(p, clone.id, false).Count() == 2, "transactional port guard");
            choice.options[0].target = a.id;
            bool cycle = false;
            try { StoryGraph.InstantiateSubgraph(p, asset.id, clone.id, 0, 0); }
            catch (ArgumentException) { cycle = true; }
            Check(cycle, "no recursive assets");
            var tail = new Node { id = "tail", type = "End" };
            p.nodes.Add(tail);
            var outer = StoryGraph.Group(p, new List<string>{clone.id,tail.id});
            var wrapper = StoryGraph.SaveSubgraph(p, outer.id, "Nested");
            var nested = StoryGraph.InstantiateSubgraph(p, wrapper.id, "", 1250, 375);
            var inner = p.nodes.Single(n => n.parent == nested.id && n.type == "Subgraph");
            Check(inner.prefabId == asset.id && StoryGraph.Inputs(p, inner.id).Count == 2, "nested linked group");
            var nestedChoice = p.nodes.Single(n => n.parent == inner.id && n.type == "Choice");
            nestedChoice.options[0].target = "end"; nestedChoice.fallback = "end";
            block.steps[2].text = "nested edit";
            StoryGraph.ApplySubgraph(p, original.id);
            Check(p.nodes.Single(n => n.parent == inner.id && n.type == "Block").steps[2].text == "nested edit" &&
                wrapper.nodes.Single(n => n.type == "Block").steps[2].text == "nested edit", "nested propagation");
            Check(StoryGraph.Validate(p).Count == 0, "valid nested asset");
            StoryGraph.RenameSubgraph(p, asset.id, "New name");
            Check(inner.title == "New name" && inner.prefabId == asset.id, "rename");
            StoryGraph.DetachSubgraph(original);
            StoryGraph.RemoveSubgraphAsset(p, asset.id);
            Check(inner.prefabId == "" && clone.prefabId == "" && p.nodes.Contains(block) && p.subgraphs.Count == 1 &&
                StoryGraph.Validate(p).Count == 0, "remove detaches without destroying content");
            wrapper.inputs.Add("missing");
            Check(StoryGraph.Validate(p).Count > 0, "invalid asset");
            CheckLocalVariables();
            return "Subgraph PASS | asset sockets, local scope, stable IDs, command folders, execution, apply, revert, nested instances, cycle and deletion guards";
        }

        static void CheckLocalVariables()
        {
            var p = new StoryProject { projectId = "scoped", entry = "start" };
            var start = new Node { id = "start", type = "Entry", next = "line" };
            var line = new Node { id = "line", next = "menu", steps = {
                new Step { id = "pause", op = "Wait", durationMs = 500 },
                new Step { id = "raise", op = "Add", var = "count", value = 1 },
                new Step { id = "speech", speaker = "{who}", text = "{count}", variants = {
                    new DialogueVariant { id = "first", text = "{who} / {count} / {world}",
                        condition = new Test { var = "count", op = "eq", value = 1 } }
                } }
            } };
            var menu = new Node { id = "menu", type = "Choice", title = "{who}", fallback = "gate", options = {
                new Option { id = "take", text = "OK {count}", target = "gate",
                    condition = new Test { var = "count", value = 1 },
                    effects = { new Effect { var = "count", value = 1 } } }
            } };
            var gate = new Node { id = "gate", type = "If", then = "end", @else = "line",
                test = new Test { var = "count", value = 2 } };
            var end = new Node { id = "end", type = "End", text = "{world}" };
            p.nodes.AddRange(new[] { start, line, menu, gate, end });
            var a = StoryGraph.Group(p, new List<string> { line.id, menu.id, gate.id });
            var count = new Variable { id = "count", ownerId = a.id };
            var who = new Variable { id = "user", name = "who", ownerId = a.id, type = "string", stringDefault = "A" };
            var world = new Variable { id = "world", @default = 3 };
            p.variables.AddRange(new[] { world, count, who });
            var asset = StoryGraph.SaveSubgraph(p, a.id, "Route");
            var b = StoryGraph.InstantiateSubgraph(p, asset.id, "", 300, 120);
            var second = p.nodes.Single(n => n.parent == b.id && n.type == "Block");
            var secondGate = p.nodes.Single(n => n.parent == b.id && n.type == "If");
            var secondCount = p.variables.Single(v => v.ownerId == b.id && v.type == "int");
            var secondName = p.variables.Single(v => v.ownerId == b.id && v.type == "string");
            secondName.stringDefault = "B";
            gate.then = second.id;
            secondGate.then = end.id;
            Check(StoryGraph.Validate(p).Count == 0, "duplicate local names in sibling instances");
            Check(!StoryGraph.CanName(p, b.id, "WORLD") && !StoryGraph.CanName(p, "", "who") &&
                !StoryGraph.CanName(p, line.id, "bad") && asset.variables.Count == 2, "local name collision rules");
            var run = new StoryRunner(p);
            run.Advance();
            Check(run.SpeechText == "A / 1 / 3" && run.SpeechSpeaker == "A" &&
                !run.TrySetValue(secondCount.id, "9") && run.ValueText(secondCount.id) == "", "scope lookup");
            run.Advance();
            var saved = run.Snapshot();
            run.Choose("take");
            var waiting = run.Snapshot();
            Check(run.Current == second && run.ValueText(secondCount.id) == "0", "new instance default");
            run.Advance();
            Check(run.SpeechText == "B / 1 / 3", "remapped add, condition and variant");
            run.Restore(waiting);
            Check(run.SpeechText == "A / 1 / 3" && run.FormatText("{who}") == "B", "frozen sentence owner");
            run.Restore(saved);
            Check(run.Options.Count == 1 && run.FormatText(run.Options[0].text) == "OK 1", "restore prior menu scope");
            run.Choose("take"); run.Advance(); run.Advance(); run.Choose("take");
            Check(run.Current == end && run.FormatText("{who} {world}") == "{who} 3", "main has no local access");
            var direct = new StoryRunner(p, b.id);
            direct.Advance();
            Check(direct.SpeechText == "B / 1 / 3", "direct subgraph preview");

            end.text = "{who}";
            Check(StoryGraph.Validate(p).Count != 0, "scope escape via placeholder");
            end.text = "{world}";
            secondGate.test.var = count.id;
            Check(StoryGraph.Validate(p).Count != 0 && new StoryRunner(p, secondGate.id).Error != "", "foreign test rejected");
            secondGate.test.var = secondCount.id;
            StoryGraph.RenameVariable(p, who, "actor");
            Check(line.steps[2].speaker == "{actor}" && menu.title == "{actor}" &&
                second.steps[2].speaker == "{who}" && StoryGraph.Validate(p).Count == 0, "rename stays inside instance");
            StoryGraph.ApplySubgraph(p, a.id);
            Check(p.variables.Any(v => v.id == secondName.id && v.DisplayName == "actor") &&
                StoryGraph.Validate(p).Count == 0, "apply stable variable IDs to peer");
            StoryGraph.RevertSubgraph(p, b.id);
            Check(p.variables.Any(v => v.id == secondCount.id && v.ownerId == b.id), "revert retains ID");
            var copy = new StoryGraph.GraphClipboard(p, new[] { b.id });
            var c = copy.Paste(p, "", 20, 50).Single();
            var cid = p.variables.Single(v => v.ownerId == c.id && v.type == "int").id;
            Check(cid != secondCount.id && StoryGraph.Validate(p).Count == 0, "copy remaps local declarations");
            var cut = new StoryGraph.GraphClipboard(p, new[] { c.id }, true);
            Check(!p.variables.Any(v => v.ownerId == c.id), "cut takes owned locals");
            cut.Paste(p, "", 100, 90);
            Check(p.variables.Any(v => v.ownerId == c.id && v.id == cid) &&
                StoryGraph.Validate(p).Count == 0, "paste move retains IDs");
            var loose = new StoryGraph.GraphClipboard(p, new[] { line.id });
            bool blocked = false;
            try { loose.Paste(p, b.id, 20, 90); } catch (ArgumentException) { blocked = true; }
            Check(blocked, "copying a single node cannot leak its local references");
            blocked = false;
            try { StoryGraph.Group(p, new List<string>{ line.id, menu.id }); }
            catch (ArgumentException) { blocked = true; }
            Check(blocked && line.parent == a.id, "shared local blocks partial regroup atomically");
            var packed = StoryGraph.Group(p, new List<string>{ line.id, menu.id, gate.id });
            Check(count.ownerId == packed.id && StoryGraph.Validate(p).Count == 0, "regroup migrates locals");
            StoryGraph.Ungroup(p, packed.id);
            Check(count.ownerId == a.id && StoryGraph.Validate(p).Count == 0, "ungroup migrates locals");
            blocked = false;
            try { StoryGraph.Ungroup(p, a.id); } catch (ArgumentException) { blocked = true; }
            Check(blocked && who.ownerId == a.id, "ungroup cannot overwrite sibling or template locals");
            StoryGraph.RenameVariable(p, world, "shared");
            Check(StoryGraph.Validate(p).Count == 0, "global rename reaches template and all instances");
        }
    }
}
