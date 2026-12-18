using System;
using System.Collections.Generic;

namespace Cubisc.Story
{
    // A boundary socket keeps the concrete endpoint even when multiple child nodes
    // share a destination. Reparenting or renaming never rewrites an execution edge.
    public readonly struct StoryEdge
    {
        public readonly string Source;
        public readonly string Port;
        public readonly string Target;

        public StoryEdge(string source, string port, string target)
        {
            Source = source;
            Port = port;
            Target = target;
        }
    }

    public static partial class StoryGraph
    {
        public static IEnumerable<StoryEdge> Edges(Node node)
        {
            switch (node.type)
            {
                case "Choice":
                    foreach (var item in node.options)
                        if (item != null) yield return new StoryEdge(node.id, item.id, item.target);
                    if (node.exposeFallback || !string.IsNullOrEmpty(node.fallback))
                        yield return new StoryEdge(node.id, "fallback", node.fallback);
                    break;
                case "If":
                    yield return new StoryEdge(node.id, "then", node.then);
                    yield return new StoryEdge(node.id, "else", node.@else);
                    break;
                case "Entry":
                case "Jump":
                case "Block":
                    yield return new StoryEdge(node.id, "next", node.next);
                    break;
            }
        }

        public static Node Group(StoryProject p, List<string> ids)
        {
            if (p == null || ids == null) throw new ArgumentNullException();
            var selected = new HashSet<string>(ids, StringComparer.Ordinal);
            if (selected.Count < 2) throw new ArgumentException("请选择同一层的至少两个节点");
            var members = p.nodes.FindAll(n => selected.Contains(n.id));
            if (members.Count != selected.Count) throw new ArgumentException("所选节点不存在或 ID 重复");
            var parent = members[0].parent ?? "";
            float x = members[0].x, y = members[0].y;
            foreach (var n in members)
            {
                if ((n.parent ?? "") != parent) throw new ArgumentException("只能封装同一层的节点");
                x = Math.Min(x, n.x);
                y = Math.Min(y, n.y);
            }
            var group = new Node
            {
                id = "group." + Guid.NewGuid().ToString("N"),
                type = "Subgraph", title = "子图", parent = parent, x = x, y = y
            };
            if (parent.Length != 0)
            {
                // Never split the value of a local that is also used outside the selection.
                var migrating = p.variables.FindAll(v => v.ownerId == parent && members.Exists(n => UsesVariable(n, v)));
                foreach (var v in migrating)
                    if (p.nodes.Exists(n => n.parent == parent && !selected.Contains(n.id) && UsesVariable(n, v)))
                        throw new ArgumentException("请选择所有引用局部变量「" + v.DisplayName + "」的节点再封装");
                foreach (var v in migrating) v.ownerId = group.id;
            }
            p.nodes.Add(group);
            foreach (var n in members) n.parent = group.id;
            return group;
        }

        public static void Ungroup(StoryProject p, string groupId)
        {
            var group = p.nodes.Find(n => n.id == groupId && n.type == "Subgraph");
            if (group == null || string.IsNullOrEmpty(groupId)) throw new ArgumentException("找不到子图");
            var locals = p.variables.FindAll(v => v.ownerId == groupId);
            foreach (var v in locals)
                if (!CanName(p, group.parent, v.DisplayName, v))
                    throw new ArgumentException("解包后变量「" + v.DisplayName + "」会重名，请先重命名");
            foreach (var v in locals) v.ownerId = group.parent ?? "";
            foreach (var n in p.nodes)
                if (n.parent == groupId) n.parent = group.parent ?? "";
            p.nodes.Remove(group);
        }

        // Materialize the group's entire descendant set without recursive calls.
        public static HashSet<string> Descendants(StoryProject p, string groupId)
        {
            if (string.IsNullOrEmpty(groupId) || !p.nodes.Exists(n => n.id == groupId && n.type == "Subgraph"))
                throw new ArgumentException("找不到子图");
            var children = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var n in p.nodes)
            {
                if (string.IsNullOrEmpty(n.parent)) continue;
                if (!children.TryGetValue(n.parent, out var list))
                    children.Add(n.parent, list = new List<string>());
                list.Add(n.id);
            }
            var pending = new Stack<string>();
            var result = new HashSet<string>(StringComparer.Ordinal);
            pending.Push(groupId);
            while (pending.Count > 0)
            {
                if (!children.TryGetValue(pending.Pop(), out var entries)) continue;
                foreach (string id in entries)
                    if (result.Add(id)) pending.Push(id);
            }
            return result;
        }

        public static IEnumerable<StoryEdge> Boundary(StoryProject p, string groupId, bool inputs)
        {
            var inside = Descendants(p, groupId);
            foreach (var n in p.nodes)
            {
                if (inside.Contains(n.id) == inputs) continue;
                foreach (var edge in Edges(n))
                    // Keep open output ports visible so an outer graph can reconnect a detached child.
                    if (inside.Contains(edge.Target ?? "") == inputs)
                        yield return edge;
            }
        }

        public static List<string> Validate(StoryProject p)
        {
            var errors = StoryValidation.Check(p);
            if (errors.Count == 0) CheckSubgraphAssets(p, errors);
            return errors;
        }

        // The exclusive end of every row's subtree and its indentation, in one pass.
        // A closed folder may never reopen later in the same flat sequence.
        public sealed class CommandLayout
        {
            public readonly int[] End, Depth;
            public CommandLayout(Node node)
            {
                if (node?.type != "Block" || node.steps == null)
                    throw new ArgumentException("请选择段落");
                int count = node.steps.Count;
                End = new int[count];
                Depth = new int[count];
                var stack = new Stack<int>();
                var known = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < count; ++i)
                {
                    var s = node.steps[i];
                    if (s == null || string.IsNullOrWhiteSpace(s.id) || !known.Add(s.id))
                        throw new ArgumentException("步骤 ID 为空或重复");
                    while (stack.Count > 0 && node.steps[stack.Peek()].id != s.commandId)
                        End[stack.Pop()] = i;
                    if (stack.Count == 0 && !string.IsNullOrEmpty(s.commandId))
                        throw new ArgumentException("步骤没有位于所属指令组中 " + s.id);
                    End[i] = i + 1;
                    Depth[i] = stack.Count;
                    if (s.op != "Group") continue;
                    if (string.IsNullOrWhiteSpace(s.commandName))
                        throw new ArgumentException("指令组名称不能为空");
                    stack.Push(i);
                }
                while (stack.Count > 0) End[stack.Pop()] = count;
            }
        }

        /// <summary>Wrap contiguous siblings, including subtrees, or insert an empty folder.</summary>
        public static string PackCommand(Node node, int first, int count, string name)
        {
            var layout = new CommandLayout(node);
            if (first < 0 || count < 0 || first > node.steps.Count - count || string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("请指定有效的指令组名称和范围");
            int last = first + count;
            string parent = first == node.steps.Count ? "" : node.steps[first].commandId;
            for (int i = first; i < last; i = layout.End[i])
                if (node.steps[i].commandId != parent || layout.End[i] > last)
                    throw new ArgumentException("请选择同一层的完整指令或指令组");
            var group = new Step { id = "cmd." + Guid.NewGuid().ToString("N"), op = "Group",
                                    commandId = parent, commandName = name.Trim() };
            for (int i = first; i < last; i = layout.End[i]) node.steps[i].commandId = group.id;
            node.steps.Insert(first, group);
            return group.id;
        }

        public static void UnpackCommand(Node node, string commandId)
        {
            var header = node?.steps?.Find(s => s.id == commandId && s.op == "Group");
            if (header == null) return;
            foreach (var step in node.steps)
                if (step.commandId == commandId) step.commandId = header.commandId;
            node.steps.Remove(header);
        }

        /// <summary>Move one row or subtree. The insertion gap is measured before removal.</summary>
        public static bool MoveCommand(Node node, int source, int gap, string parent)
        {
            var layout = new CommandLayout(node);
            var steps = node.steps;
            if ((uint)source >= steps.Count || gap < 0 || gap > steps.Count) return false;
            int end = layout.End[source];
            if (source < gap && gap < end) return false;
            int first = 0, limit = steps.Count;
            if (!string.IsNullOrEmpty(parent))
            {
                int folder = steps.FindIndex(s => s.id == parent && s.op == "Group");
                if (folder < 0 || (folder >= source && folder < end)) return false;
                first = folder + 1;
                limit = layout.End[folder];
            }
            int slot = first;
            while (slot < gap && slot < limit) slot = layout.End[slot];
            if (slot != gap) return false;
            if (gap >= end) gap -= end - source;
            if (gap == source && steps[source].commandId == parent) return false;
            var moved = steps.GetRange(source, end - source);
            steps.RemoveRange(source, moved.Count);
            moved[0].commandId = parent ?? "";
            steps.InsertRange(gap, moved);
            return true;
        }

#if UNITY_EDITOR
        // Legacy v1 transfer/runner fixture. Excluded from all Players.
        public static StoryProject Sample()
        {
            return new StoryProject
            {
                projectId = "rain", title = "雨夜站台", entry = "start",
                variables = { new Variable { id = "aff.lin", min = -10, max = 10 } },
                nodes =
                {
                    new Node { id = "start", type = "Entry", title = "故事开始", x = 50, y = 250, next = "platform" },
                    new Node
                    {
                        id = "platform", title = "雨夜站台", x = 370, y = 250, next = "umbrella",
                        steps = { new Step { id = "say.ask", speaker = "林", textId = "line.ask", text = "雨这么大，能和你一起走到路口吗？" } }
                    },
                    new Node
                    {
                        id = "umbrella", type = "Choice", title = "要分给她一半伞吗？", x = 690, y = 230,
                        options =
                        {
                            new Option
                            {
                                id = "share", textId = "choice.share", text = "把伞分给林一半", target = "raincut",
                                effects = { new Effect { var = "aff.lin", value = 2 } }
                            },
                            new Option
                            {
                                id = "leave", textId = "choice.leave", text = "道声抱歉，先走一步", target = "raincut",
                                effects = { new Effect { var = "aff.lin", value = -1 } }
                            }
                        },
                        fallback = "alone"
                    },
                    new Node
                    {
                        id = "raincut", title = "雨幕", x = 1010, y = 250, next = "check",
                        steps = { new Step { id = "say.rain", text = "雨水沿着伞骨滴落，远处传来末班车的铃声。" } }
                    },
                    new Node
                    {
                        id = "check", type = "If", title = "同行条件", x = 1330, y = 250,
                        test = new Test { var = "aff.lin", op = "gte", value = 2 }, then = "together", @else = "alone"
                    },
                    new Node
                    {
                        id = "together", type = "End", title = "同行", textId = "end.together",
                        x = 1650, y = 90, text = "到了路口，我们谁也没停下。"
                    },
                    new Node
                    {
                        id = "alone", type = "End", title = "独行", textId = "end.alone",
                        x = 1650, y = 430, text = "到了路口，我回头看了一眼。林还在站台上。"
                    }
                }
            };
        }
#endif
    }
}
