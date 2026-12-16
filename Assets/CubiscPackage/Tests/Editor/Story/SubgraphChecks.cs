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
            return "Subgraph PASS | asset sockets, stable IDs, command folders, execution, apply, revert, nested instances, cycle and deletion guards";
        }
    }
}
