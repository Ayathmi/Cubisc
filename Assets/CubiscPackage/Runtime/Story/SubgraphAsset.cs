using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Cubisc.Story
{
    // The asset has no parent scene coordinates or references to external nodes.
    // Its instantiated descendants are normal, executable story nodes.
    [Serializable]
    public sealed class SubgraphAsset
    {
        public string id = "", name = "";
        public List<Node> nodes = new List<Node>();
        // Only local declarations. An empty owner here denotes the root of the template.
        public List<Variable> variables = new List<Variable>();
        public List<string> inputs = new List<string>();
    }

    public static partial class StoryGraph
    {
        static string Fresh() => "p" + Guid.NewGuid().ToString("N");
        static List<Node> CopyNodes(IEnumerable<Node> nodes)
            => JsonConvert.DeserializeObject<List<Node>>(JsonConvert.SerializeObject(nodes));
        static List<Variable> CopyVariables(IEnumerable<Variable> variables)
            => JsonConvert.DeserializeObject<List<Variable>>(JsonConvert.SerializeObject(variables));

        public static List<string> Inputs(StoryProject project, string groupId)
        {
            var root = project.nodes.Find(n => n.id == groupId);
            var children = Descendants(project, groupId);
            foreach (var n in project.nodes)
                if (n.type == "Entry") children.Remove(n.id);
            var result = new List<string>();
            var seen = new HashSet<string>();
            void Add(string id)
            {
                if (!string.IsNullOrEmpty(id) && children.Contains(id) && seen.Add(id)) result.Add(id);
            }
            // A disconnected instance must keep *all* original sockets, in asset order.
            if (root.prefabBindings != null)
            {
                var asset = project.subgraphs.Find(a => a.id == root.prefabId);
                if (asset != null)
                    foreach (var key in asset.inputs)
                        if (root.prefabBindings.TryGetValue("N" + key, out var id)) Add(id);
            }
            var internalTargets = new HashSet<string>();
            foreach (var n in project.nodes)
                foreach (var edge in Edges(n))
                    if (children.Contains(n.id)) internalTargets.Add(edge.Target);
                    else Add(edge.Target);
            var leaves = project.nodes.Where(n => children.Contains(n.id) && n.type != "Subgraph");
            if (result.Count == 0)
                foreach (var n in leaves)
                    if (!internalTargets.Contains(n.id)) Add(n.id);
            if (result.Count == 0) Add(leaves.FirstOrDefault()?.id);
            return result;
        }

        // Option IDs are scoped to their owning choice. Keeping them local also
        // preserves the identity of an outlet when options have been reordered.
        static void Remap(List<Node> nodes, List<Variable> locals, Dictionary<string, string> bindings,
            string parent, float dx, float dy)
        {
            string Find(string kind, string key)
                => !string.IsNullOrEmpty(key) && bindings.TryGetValue(kind + key, out var mapped) ? mapped : "";
            void Rebind(Operand operand)
            {
                if (!string.IsNullOrEmpty(operand?.var) && bindings.TryGetValue("V" + operand.var, out var id))
                    operand.var = id;
            }
            foreach (var v in locals)
            {
                v.name = v.DisplayName;
                v.id = bindings["V" + v.id];
                v.ownerId = string.IsNullOrEmpty(v.ownerId) ? parent : bindings["N" + v.ownerId];
            }
            foreach (var node in nodes)
            {
                node.x += dx; node.y += dy;
                node.id = Find("N", node.id);
                node.parent = string.IsNullOrEmpty(node.parent) ? parent : Find("N", node.parent);
                node.next = Find("N", node.next);
                node.then = Find("N", node.then);
                node.@else = Find("N", node.@else);
                node.exposeFallback |= !string.IsNullOrEmpty(node.fallback) && Find("N", node.fallback) == "";
                node.fallback = Find("N", node.fallback);
                node.textId = "";
                Rebind(node.test);
                foreach (var option in node.options)
                {
                    option.target = Find("N", option.target);
                    option.textId = "";
                    Rebind(option.condition);
                    foreach (var effect in option.effects) Rebind(effect);
                }
                foreach (var step in node.steps)
                {
                    Rebind(step);
                    step.id = Find("S", step.id);
                    step.commandId = Find("S", step.commandId);
                    step.textId = "";
                    // Variant IDs are scoped to their step. The source belongs
                    // to this instance, just like an ordinary internal edge.
                    foreach (var rule in step.variants)
                    {
                        Rebind(rule.condition);
                        if (!string.IsNullOrEmpty(rule.nodeId))
                        {
                            rule.nodeId = Find("N", rule.nodeId);
                            if (rule.nodeId.Length == 0)
                                throw new ArgumentException("子图资产必须包含变体引用的选择节点");
                        }
                        rule.textId = "";
                    }
                }
                // A nested linked group has its own source namespace.
                if (node.prefabBindings != null)
                    foreach (string key in node.prefabBindings.Keys.ToList())
                    {
                        var value = Find(key.Substring(0, 1), node.prefabBindings[key]);
                        if (value.Length == 0) node.prefabBindings.Remove(key);
                        else node.prefabBindings[key] = value;
                    }
            }
        }

        static IEnumerable<(string kind, string id)> Keys(IEnumerable<Node> nodes, IEnumerable<Variable> locals)
        {
            foreach (var v in locals) yield return ("V", v.id);
            foreach (var n in nodes)
            {
                yield return ("N", n.id);
                foreach (var s in n.steps) yield return ("S", s.id);
            }
        }

        static Node GroupRoot(StoryProject p, string id)
            => p.nodes.Find(n => n.type == "Subgraph" && n.id == id)
                ?? throw new ArgumentException("找不到子图");

        static SubgraphAsset Asset(StoryProject p, string id)
            => p.subgraphs.Find(a => a.id == id) ?? throw new ArgumentException("找不到子图资产");

        static string AssetName(StoryProject p, string name, string except = null)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || p.subgraphs.Any(a => a.id != except &&
                string.Equals(a.name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("子图资产名称为空或重复");
            return name;
        }

        // A dependency is invalid if inserting it would put a definition inside itself.
        static bool Includes(StoryProject p, string outer, string inner)
        {
            var visited = new HashSet<string>();
            var pending = new Stack<string>();
            pending.Push(outer);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (id == inner) return true;
                if (visited.Add(id))
                    foreach (var child in Asset(p, id).nodes)
                        if (!string.IsNullOrEmpty(child.prefabId)) pending.Push(child.prefabId);
            }
            return false;
        }

        static SubgraphAsset Capture(StoryProject p, Node group, string assetId, string name,
            out Dictionary<string, string> instanceMap)
        {
            var members = Descendants(p, group.id);
            var nodes = CopyNodes(p.nodes.Where(n => members.Contains(n.id)));
            var locals = CopyVariables(p.variables.Where(v => v.ownerId == group.id || members.Contains(v.ownerId)));
            foreach (var v in locals)
                if (v.ownerId == group.id) v.ownerId = "";
            if (!nodes.Any(n => n.type != "Subgraph")) throw new ArgumentException("请选择含有剧情节点的子图");
            if (nodes.Any(n => n.type == "Entry")) throw new ArgumentException("主入口不能保存为子图资产");
            foreach (var node in nodes)
            {
                if (node.parent == group.id) node.parent = "";
                if (!string.IsNullOrEmpty(node.prefabId) && Includes(p, node.prefabId, assetId))
                    throw new ArgumentException("子图资产不能循环引用");
            }
            var reverse = new Dictionary<string, string>();
            if (group.prefabBindings != null)
                foreach (var pair in group.prefabBindings)
                    reverse.Add(pair.Key.Substring(0, 1) + pair.Value, pair.Key.Substring(1));
            var local = new Dictionary<string, string>();
            instanceMap = new Dictionary<string, string>();
            foreach (var (kind, id) in Keys(nodes, locals))
            {
                var key = reverse.TryGetValue(kind + id, out var existing) ? existing : Fresh();
                local.Add(kind + id, key);
                instanceMap.Add(kind + key, id);
            }
            var inputs = Inputs(p, group.id).Select(id => local["N" + id]).ToList();
            Remap(nodes, locals, local, "", -group.x, -group.y);
            return new SubgraphAsset { id = assetId, name = name, nodes = nodes, variables = locals, inputs = inputs };
        }

        public static SubgraphAsset SaveSubgraph(StoryProject p, string groupId, string name)
        {
            var root = GroupRoot(p, groupId);
            var asset = Capture(p, root, Fresh(), AssetName(p, name), out var bindings);
            p.subgraphs.Add(asset);
            root.prefabId = asset.id;
            root.prefabBindings = bindings;
            root.title = asset.name;
            return asset;
        }

        public static void RenameSubgraph(StoryProject p, string assetId, string name)
        {
            var asset = Asset(p, assetId);
            name = AssetName(p, name, assetId);
            foreach (var n in AllNodes(p))
                if (n.prefabId == assetId && n.title == asset.name) n.title = name;
            asset.name = name;
        }

        static IEnumerable<Node> AllNodes(StoryProject p)
            => p.nodes.Concat(p.subgraphs.SelectMany(a => a.nodes));

        public static void DetachSubgraph(Node group)
        {
            group.prefabId = "";
            group.prefabBindings = null;
        }

        public static void RemoveSubgraphAsset(StoryProject p, string assetId)
        {
            var asset = Asset(p, assetId);
            foreach (var n in AllNodes(p))
                if (n.prefabId == assetId) DetachSubgraph(n);
            p.subgraphs.Remove(asset);
        }

        static List<Node> Materialize(SubgraphAsset asset, Node root, IEnumerable<Node> old,
            IEnumerable<Variable> previousLocals, out List<Variable> locals, out Dictionary<string, string> bindings)
        {
            var available = new HashSet<string>(Keys(old, previousLocals).Select(t => t.kind + t.id));
            bindings = new Dictionary<string, string>();
            foreach (var (kind, key) in Keys(asset.nodes, asset.variables))
            {
                string id = root.prefabBindings != null &&
                            root.prefabBindings.TryGetValue(kind + key, out var existing) &&
                            available.Remove(kind + existing) ? existing : Fresh();
                bindings.Add(kind + key, id);
            }
            var nodes = CopyNodes(asset.nodes);
            locals = CopyVariables(asset.variables);
            Remap(nodes, locals, bindings, root.id, root.x, root.y);
            return nodes;
        }

        public static Node InstantiateSubgraph(StoryProject p, string assetId, string parent, float x, float y)
        {
            var asset = Asset(p, assetId);
            var visited = new HashSet<string>();
            for (var cursor = parent; !string.IsNullOrEmpty(cursor);)
            {
                var host = GroupRoot(p, cursor);
                if (!visited.Add(cursor) || !string.IsNullOrEmpty(host.prefabId) && Includes(p, assetId, host.prefabId))
                    throw new ArgumentException("子图资产不能循环引用");
                cursor = host.parent;
            }
            var root = new Node { id = Fresh(), type = "Subgraph", title = asset.name, parent = parent ?? "",
                x = x, y = y, prefabId = asset.id };
            var nodes = Materialize(asset, root, Array.Empty<Node>(), Array.Empty<Variable>(), out var locals, out var bindings);
            root.prefabBindings = bindings;
            p.nodes.Add(root);
            p.nodes.AddRange(nodes);
            p.variables.AddRange(locals);
            return root;
        }

        static void SetOutput(Node n, string port, string target)
        {
            switch (port)
            {
                case "next": n.next = target; break;
                case "then": n.then = target; break;
                case "else": n.@else = target; break;
                case "fallback": n.fallback = target; break;
                default: n.options.Find(o => o.id == port).target = target; break;
            }
        }

        // Validate every replacement before applying any of them. Updating an asset
        // must never silently destroy another instance's connected input or output.
        static Action PlanUpdate(StoryProject p, SubgraphAsset asset, Node root)
        {
            var previous = Descendants(p, root.id);
            bool Owned(Variable v) => v.ownerId == root.id || previous.Contains(v.ownerId);
            var nodes = Materialize(asset, root, p.nodes.Where(n => previous.Contains(n.id)),
                p.variables.Where(Owned), out var locals, out var bindings);
            var byId = nodes.ToDictionary(n => n.id);
            const string disconnected = "更新会移除其他实例的已连接端口，请先断开连线或解除关联";
            foreach (var input in Boundary(p, root.id, true))
                if (!byId.ContainsKey(input.Target)) throw new InvalidOperationException(disconnected);
            foreach (var output in Boundary(p, root.id, false))
            {
                if (string.IsNullOrEmpty(output.Target)) continue;
                if (!byId.TryGetValue(output.Source, out var owner) ||
                    !Edges(owner).Any(e => e.Port == output.Port && string.IsNullOrEmpty(e.Target)))
                    throw new InvalidOperationException(disconnected);
                SetOutput(owner, output.Port, output.Target);
            }
            return () =>
            {
                p.nodes.RemoveAll(n => previous.Contains(n.id));
                p.nodes.AddRange(nodes);
                p.variables.RemoveAll(Owned);
                p.variables.AddRange(locals);
                root.prefabBindings = bindings;
            };
        }

        public static void RevertSubgraph(StoryProject p, string groupId)
        {
            var root = GroupRoot(p, groupId);
            PlanUpdate(p, Asset(p, root.prefabId), root)();
        }

        public static int ApplySubgraph(StoryProject p, string groupId)
        {
            var source = GroupRoot(p, groupId);
            var asset = Asset(p, source.prefabId);
            var next = Capture(p, source, asset.id, asset.name, out var bindings);
            var plans = new List<Action>();
            // Linked instances can also live inside another asset's definition.
            foreach (var scene in new[] { p }.Concat(p.subgraphs.Select(a =>
                new StoryProject { nodes = a.nodes, variables = a.variables })))
                foreach (var target in scene.nodes)
                    if (target != source && target.prefabId == asset.id)
                        plans.Add(PlanUpdate(scene, next, target));
            source.prefabBindings = bindings;
            foreach (var plan in plans) plan();
            asset.nodes = next.nodes;
            asset.variables = next.variables;
            asset.inputs = next.inputs;
            return plans.Count;
        }

        static void CheckSubgraphAssets(StoryProject p, List<string> errors)
        {
            if (p.subgraphs == null) { errors.Add("缺少子图资产列表"); return; }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in p.subgraphs)
            {
                if (string.IsNullOrWhiteSpace(asset?.id) || !ids.Add(asset.id) ||
                    string.IsNullOrWhiteSpace(asset.name) || !names.Add(asset.name) ||
                    asset.nodes == null || asset.variables == null || asset.variables.Contains(null) ||
                    asset.inputs == null || asset.inputs.Count == 0 ||
                    asset.nodes.Any(n => n == null || n.type == "Entry" || n.steps == null ||
                        n.options == null || n.options.Contains(null)))
                {
                    errors.Add("子图资产缺少有效的名称、标识、节点或入口 " + asset?.id);
                    return;
                }
            }
            foreach (var node in AllNodes(p))
            {
                if (string.IsNullOrEmpty(node.prefabId)) continue;
                if (node.type != "Subgraph" || !ids.Contains(node.prefabId) || node.prefabBindings == null ||
                    node.prefabBindings.Any(pair => pair.Key.Length < 2 ||
                        pair.Key[0] != 'N' && pair.Key[0] != 'S' && pair.Key[0] != 'V' ||
                        string.IsNullOrEmpty(pair.Value)))
                {
                    errors.Add(node.id + " 子图实例未正确关联到资产");
                    return;
                }
            }
            foreach (var asset in p.subgraphs)
            {
                var title = "子图资产 " + asset.name + " / ";
                var leaves = new HashSet<string>(asset.nodes.Where(n => n.type != "Subgraph").Select(n => n.id));
                if (asset.inputs.Distinct().Count() != asset.inputs.Count || asset.inputs.Any(id => !leaves.Contains(id)))
                {
                    errors.Add(title + "输入端口无效");
                    continue;
                }
                if (asset.nodes.Any(n => !string.IsNullOrEmpty(n.prefabId) && Includes(p, n.prefabId, asset.id)))
                {
                    errors.Add(title + "子图资产不能循环引用");
                    continue;
                }
                // Templates have open output sockets by design. Supply a synthetic
                // terminal only on the validation copy, never on the stored definition.
                var graph = new StoryProject { projectId = p.projectId,
                    variables = p.variables.FindAll(v => string.IsNullOrEmpty(v.ownerId)),
                    assets = p.assets, boards = p.boards, nodes = CopyNodes(asset.nodes), entry = Fresh() };
                // Resolve template-root locals under a synthetic subgraph. They must
                // never become global when validating a nested instance.
                var root = Fresh();
                var locals = CopyVariables(asset.variables);
                foreach (var v in locals)
                    if (string.IsNullOrEmpty(v.ownerId)) v.ownerId = root;
                graph.variables.AddRange(locals);
                var end = Fresh();
                foreach (var n in graph.nodes)
                {
                    if (string.IsNullOrEmpty(n.parent)) n.parent = root;
                    foreach (var e in Edges(n))
                        if (string.IsNullOrEmpty(e.Target)) SetOutput(n, e.Port, end);
                }
                graph.nodes.Add(new Node { id = root, type = "Subgraph" });
                graph.nodes.Add(new Node { id = graph.entry, type = "Entry", next = asset.inputs[0] });
                graph.nodes.Add(new Node { id = end, type = "End" });
                foreach (var issue in StoryValidation.Check(graph)) errors.Add(title + issue);
            }
        }
    }
}
