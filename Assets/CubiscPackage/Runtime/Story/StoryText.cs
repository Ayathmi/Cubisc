using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Cubisc.Story
{
    /// <summary>One parser for authoring, validation and playback. Replacement values are never parsed.</summary>
    public static class StoryText
    {
        internal static bool ValidName(string name)
            => !string.IsNullOrWhiteSpace(name) && name.IndexOf('{') < 0 && name.IndexOf('}') < 0;

        public static bool Contains(string text, string displayName)
        {
            bool found = false;
            Expand(text, name => { found |= name == displayName; return null; }, true);
            return found;
        }

        // Null replacements preserve the original token. Authoring operations
        // preserve doubled braces, presentation renders them as literal braces.
        internal static string Expand(string text, Func<string, string> read, bool editing = false)
        {
            if (string.IsNullOrEmpty(text) || (!text.Contains("{") && !text.Contains("}"))) return text;
            StringBuilder output = null;
            int start = 0;
            for (int i = 0; i + 1 < text.Length; ++i)
            {
                char c = text[i];
                if (c != '{' && c != '}') continue;
                if (text[i+1] == c)
                {
                    if (!editing)
                    {
                        output ??= new StringBuilder(text.Length);
                        output.Append(text, start, i + 1 - start);
                        start = i + 2;
                    }
                    ++i;
                    continue;
                }
                if (c != '{') continue;
                int end = i + 1;
                while (end < text.Length && text[end] != '{' && text[end] != '}') ++end;
                if (end == text.Length) break;
                if (text[end] == '{') { i = end - 1; continue; }
                string value = read(text.Substring(i + 1, end - i - 1));
                if (value != null)
                {
                    output ??= new StringBuilder(text.Length);
                    output.Append(text, start, i - start).Append(value);
                    start = end + 1;
                }
                i = end;
            }
            return output == null ? text : output.Append(text, start, text.Length - start).ToString();
        }
    }

    // An authored token is resolved by name within the current graph. The resulting
    // variable ID, never its display name, identifies a value in memory and in saves.
    internal sealed class VariableNames
    {
        readonly Dictionary<(string owner, string name), Variable> entries =
            new Dictionary<(string, string), Variable>();
        readonly Dictionary<string, HashSet<string>> owners =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        internal bool Add(Variable v)
        {
            var name = v.DisplayName;
            if (!StoryText.ValidName(name)) return false;
            if (!owners.TryGetValue(name, out var groups))
                owners.Add(name, groups = new HashSet<string>(StringComparer.Ordinal));
            var owner = v.ownerId ?? "";
            if ((owner.Length == 0 && groups.Count > 0) || groups.Contains("") || !groups.Add(owner))
                return false;
            entries.Add((owner, name), v);
            return true;
        }

        internal bool TryGet(string owner, string name, out Variable value) =>
            entries.TryGetValue(("", name), out value) ||
            (!string.IsNullOrEmpty(owner) && entries.TryGetValue((owner, name), out value));
    }

    public static partial class StoryGraph
    {
        public static bool Visible(Variable v, string groupId)
            => v != null && (string.IsNullOrEmpty(v.ownerId) || v.ownerId == groupId);

        public static bool CanName(StoryProject p, string ownerId, string name, Variable except = null)
        {
            name = name?.Trim();
            if (!StoryText.ValidName(name)) return false;
            bool matches(Variable v) => v != except &&
                string.Equals(v.DisplayName, name, StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(ownerId))
                return !p.variables.Exists(v => matches(v)) && !p.subgraphs.Any(a => a.variables.Exists(v => matches(v)));
            return p.nodes.Exists(n => n.id == ownerId && n.type == "Subgraph") &&
                !p.variables.Exists(v => Visible(v, ownerId) && matches(v));
        }

        // Every direct reference that would change scope if a node were reparented.
        static bool UsesVariable(Node n, Variable v)
        {
            bool Token(string value) => StoryText.Contains(value, v.DisplayName);
            if (n.type == "If" && n.test?.var == v.id) return true;
            if ((n.type == "Choice" || n.type == "End") && Token(n.title) || Token(n.text)) return true;
            foreach (var o in n.options)
                if (o.condition?.var == v.id || o.effects.Exists(e => e.var == v.id) || Token(o.text)) return true;
            foreach (var step in n.steps)
            {
                if (step.var == v.id) return true;
                if (step.op != "Say") continue;
                if (Token(step.text) || Token(step.speaker) ||
                    step.variants.Exists(r => r.condition?.var == v.id || Token(r.text))) return true;
            }
            return false;
        }

        public static void RenameVariable(StoryProject p, Variable variable, string name)
        {
            name = name?.Trim();
            if (!p.variables.Contains(variable) || !CanName(p, variable.ownerId, name, variable))
                throw new ArgumentException("变量名称无效或重复");
            string old = variable.DisplayName;
            if (old == name) return;
            string Rename(string text) => StoryText.Expand(text, token => token == old ? "{" + name + "}" : null, true);
            var nodes = string.IsNullOrEmpty(variable.ownerId) ? AllNodes(p) : p.nodes.Where(n => n.parent == variable.ownerId);
            foreach (var node in nodes)
            {
                if (node.type == "Choice" || node.type == "End") node.title = Rename(node.title);
                node.text = Rename(node.text);
                foreach (var option in node.options) option.text = Rename(option.text);
                foreach (var step in node.steps)
                {
                    if (step.op != "Say") continue;
                    step.speaker = Rename(step.speaker);
                    step.text = Rename(step.text);
                    foreach (var variant in step.variants) variant.text = Rename(variant.text);
                }
            }
            variable.name = name;
        }
    }
}
