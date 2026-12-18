using System;
using System.Collections.Generic;
using System.Linq;

namespace Cubisc.Story
{
    public static partial class StoryGraph
    {
        // Project-scoped because media, variables, boards and prefab definitions are shared references.
        // Keep an immutable snapshot, so editing a source or the first paste cannot alter later pastes.
        public sealed class GraphClipboard
        {
            readonly string projectId;
            readonly List<Node> snapshot;
            readonly List<Variable> locals;
            readonly List<Variable> requiredLocals;
            readonly List<StoryEdge> incoming = new List<StoryEdge>();
            bool cut;

            public float X { get; }
            public float Y { get; }
            public int Count { get; }

            public GraphClipboard(StoryProject p, IEnumerable<string> selection, bool cut = false)
            {
                var roots = new HashSet<string>(selection);
                var nodes = p.nodes.FindAll(n => roots.Contains(n.id));
                if (nodes.Count == 0 || nodes.Count != roots.Count || nodes.Any(n => n.parent != nodes[0].parent))
                    throw new ArgumentException("请选择同一层的剧情节点");
                var members = new HashSet<string>(roots);
                foreach (var n in nodes)
                    if (n.type == "Subgraph") members.UnionWith(Descendants(p, n.id));
                if (cut && members.Contains(p.entry)) throw new ArgumentException("请保留主入口节点");

                projectId = p.projectId;
                Count = nodes.Count;
                // Anchor to an actual card. The corner of a diagonal selection can be empty,
                // which would make repeated pastes at the same pointer position overlap.
                var anchor = nodes.OrderBy(n => n.x).ThenBy(n => n.y).First();
                X = anchor.x;
                Y = anchor.y;
                snapshot = CopyNodes(p.nodes.Where(n => members.Contains(n.id)));
                locals = CopyVariables(p.variables.Where(v => members.Contains(v.ownerId)));
                requiredLocals = CopyVariables(p.variables.Where(v => !string.IsNullOrEmpty(v.ownerId) &&
                    v.ownerId == anchor.parent && nodes.Exists(n => UsesVariable(n, v))));
                foreach (var n in snapshot)
                    if (roots.Contains(n.id)) n.parent = "";

                this.cut = cut;
                if (!cut) return;
                p.nodes.RemoveAll(n => members.Contains(n.id));
                p.variables.RemoveAll(v => members.Contains(v.ownerId));
                foreach (var n in p.nodes)
                    foreach (var edge in Edges(n).ToList())
                        if (members.Contains(edge.Target))
                        {
                            incoming.Add(edge);
                            SetOutput(n, edge.Port, "");
                        }
            }

            public List<Node> Paste(StoryProject p, string parent, float x, float y)
            {
                if (p.projectId != projectId) throw new InvalidOperationException("只能在同一项目内粘贴剧情节点");
                foreach (var v in requiredLocals)
                    if (v.ownerId != parent || !p.variables.Exists(item => item.id == v.id &&
                        item.ownerId == parent && item.DisplayName == v.DisplayName))
                        throw new ArgumentException("局部变量「" + v.DisplayName + "」仅在原子图可用，请连同子图复制");
                foreach (var v in locals)
                    if (p.variables.Exists(item => string.IsNullOrEmpty(item.ownerId) &&
                        string.Equals(item.DisplayName, v.DisplayName, StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("局部变量「" + v.DisplayName + "」与全局变量重名");
                var nodes = CopyNodes(snapshot);
                var variables = CopyVariables(locals);
                var roots = nodes.FindAll(n => string.IsNullOrEmpty(n.parent));
                var linked = new HashSet<string>();
                foreach (var node in nodes)
                    if (!string.IsNullOrEmpty(node.prefabId))
                    {
                        if (p.subgraphs.Exists(a => a.id == node.prefabId)) linked.Add(node.prefabId);
                        else DetachSubgraph(node);
                    }
                var visited = new HashSet<string>();
                for (var cursor = parent; !string.IsNullOrEmpty(cursor);)
                {
                    var host = GroupRoot(p, cursor);
                    if (!visited.Add(cursor) || !string.IsNullOrEmpty(host.prefabId) &&
                        linked.Any(id => Includes(p, id, host.prefabId)))
                        throw new ArgumentException("子图资产不能循环引用");
                    cursor = host.parent;
                }

                // Ctrl+Z after cutting can have restored the originals. In that case paste a copy.
                var existing = new HashSet<string>(Keys(p.nodes, p.variables).Select(k => k.kind + k.id));
                bool move = cut && !Keys(nodes, variables).Any(k => existing.Contains(k.kind + k.id));
                if (move)
                {
                    foreach (var node in nodes)
                    {
                        node.x += x - X;
                        node.y += y - Y;
                        if (string.IsNullOrEmpty(node.parent)) node.parent = parent ?? "";
                    }
                    var valid = new HashSet<string>(p.nodes.Concat(nodes).Select(n => n.id));
                    foreach (var node in nodes)
                        foreach (var edge in Edges(node).ToList())
                            if (!string.IsNullOrEmpty(edge.Target) && !valid.Contains(edge.Target))
                                SetOutput(node, edge.Port, "");
                    // Do not overwrite a port the author has since rewired.
                    foreach (var edge in incoming)
                    {
                        var source = p.nodes.Find(n => n.id == edge.Source);
                        if (source == null) continue;
                        if (Edges(source).Any(e => e.Port == edge.Port && string.IsNullOrEmpty(e.Target)) ||
                            edge.Port == "fallback" && source.type == "Choice" && string.IsNullOrEmpty(source.fallback))
                            SetOutput(source, edge.Port, edge.Target);
                    }
                }
                else
                {
                    // Keep external output/variant references. Internal edges and prefab sockets
                    // follow the new node and command IDs, using the same mapping as prefab instances.
                    var bindings = p.nodes.ToDictionary(n => "N" + n.id, n => n.id);
                    foreach (var (kind, key) in Keys(nodes, variables)) bindings[kind + key] = Fresh();
                    Remap(nodes, variables, bindings, parent ?? "", x - X, y - Y);
                }
                p.nodes.AddRange(nodes);
                p.variables.AddRange(variables);
                cut = false;
                return roots;
            }
        }
    }
}
