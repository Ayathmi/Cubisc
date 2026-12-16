using System;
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

    public static partial class StoryGraph
    {
        public static void RenameVariable(StoryProject p, Variable variable, string name)
        {
            name = name?.Trim();
            if (!StoryText.ValidName(name) || !p.variables.Contains(variable) ||
                p.variables.Exists(v => v != variable && string.Equals(v.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("变量名称无效或重复");
            string old = variable.DisplayName;
            if (old == name) return;
            string Rename(string text) => StoryText.Expand(text, token => token == old ? "{" + name + "}" : null, true);
            foreach (var node in AllNodes(p))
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
