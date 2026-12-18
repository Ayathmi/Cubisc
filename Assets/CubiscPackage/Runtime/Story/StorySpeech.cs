using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    public sealed partial class StoryRunner
    {
        // A later Set, choice or wait must not rewrite a line that is already on screen.
        // Keep only the ID and the input values used by that line, never its localized text.
        public string SpeechText { get; private set; } = "";
        public string SpeechSpeaker { get; private set; } = "";
        public string SpeechVariantId { get; private set; } = "";
        JObject speechVars = new JObject();

        public string FormatText(string text) => StoryText.Expand(text, name =>
            names.TryGet(Current?.parent, name, out var v) ? live.Display(v) : null) ?? "";

        DialogueVariant SelectVariant(Step step)
        {
            var previous = choices.Count == 0 ? default : choices[choices.Count - 1];
            foreach (var rule in step.variants)
            {
                bool byOption = !string.IsNullOrEmpty(rule.nodeId) || !string.IsNullOrEmpty(rule.optionId);
                bool byValue = !string.IsNullOrEmpty(rule.condition?.var);
                if (byOption && (previous.visit != Visit - 1 || previous.nodeId != rule.nodeId ||
                                 previous.optionId != rule.optionId)) continue;
                if (byValue && !Evaluate(rule.condition, live, Current)) continue;
                if (byOption || byValue) return rule;
            }
            return null;
        }

        void Speak(Step step)
        {
            var rule = SelectVariant(step);
            var inputs = new JObject();
            string Read(string name)
            {
                if (!names.TryGet(Current.parent, name, out var v)) return null;
                inputs[v.id] = live.Capture(v);
                return live.Display(v);
            }
            LastSpeech = step;
            SpeechVariantId = rule?.id ?? "";
            SpeechSpeaker = StoryText.Expand(step.speaker, Read) ?? "";
            SpeechText = StoryText.Expand(rule?.text ?? step.text, Read) ?? "";
            speechVars = inputs;
            Focus = ResolveFocus(Cast, step, SpeechSpeaker);
        }

        public static string SavedText(StoryProject project, JObject state, string text, Node owner = null)
        {
            owner ??= project.nodes.Find(n => n.id == (string)state?["cursor"]?["nodeId"]);
            return RenderSaved(project, state, text, null, owner?.parent);
        }

        static string RenderSaved(StoryProject project, JObject state, string text, JObject bindings, string ownerId)
        {
            if (!(state?["vars"] is JObject vars)) throw new InvalidDataException("存档变量无效");
            return StoryText.Expand(text, name =>
            {
                var v = project.variables.Find(item => StoryGraph.Visible(item, ownerId) && item.DisplayName == name);
                return v == null ? null : VariableSet.Read(v, bindings?[v.id] ?? vars[v.id]);
            }) ?? "";
        }

        public static string SavedSpeechText(StoryProject project, JObject state, bool speaker = false,
            Step step = null, Node owner = null)
        {
            string speechId = Text(state["speechId"]);
            if (speechId.Length == 0) return "";
            // A later wait or storyboard may be in another graph. Resolve the sentence
            // with the graph that produced it, not the current save cursor's graph.
            if (owner == null)
                foreach (var node in project.nodes)
                {
                    if (node.type != "Block") continue;
                    var found = node.steps.Find(item => item.id == speechId);
                    if (found != null) { owner = node; step ??= found; break; }
                }
            if (step?.op != "Say" || step.id != speechId || owner == null)
                throw new InvalidDataException("存档对白已失效");
            string variantId = Text(state["variantId"]);
            var rule = variantId.Length == 0 ? null : step.variants.Find(item => item.id == variantId);
            if (variantId.Length != 0 && rule == null) throw new InvalidDataException("存档对白变体已失效");
            if (!(state["speechVars"] is JObject inputs)) throw new InvalidDataException("存档对白变量无效");
            return RenderSaved(project, state, speaker ? step.speaker : rule?.text ?? step.text, inputs, owner.parent);
        }
    }
}
