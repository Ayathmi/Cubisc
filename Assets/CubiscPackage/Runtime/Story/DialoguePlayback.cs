using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    public enum ReadMode { Manual, Auto, FastForward, Rewind }
    public enum ReadAction { None, Advance, Restored }

    /// <summary>Call Record after presenting an interaction. Hosts retain ownership of media clocks.</summary>
    public sealed class DialoguePlayback
    {
        public sealed class Line
        {
            internal JObject state;
            internal Node node;
            internal Step step;
            internal long visit;
            public string Speaker { get; internal set; }
            public string Text { get; internal set; }
            public bool IsChoice => node.type == "Choice";
        }

        readonly StoryProject project;
        readonly List<Line> lines = new List<Line>();
        float elapsed;
        public StoryRunner Runner { get; }
        public IReadOnlyList<Line> Log => lines;
        public ReadMode Mode { get; private set; }
        public float AutoSeconds { get; set; } = 1.5f;
        public float SecondsPerCharacter { get; set; } = .065f;
        public float FastSeconds { get; set; } = .14f;
        public string ProjectId => project.projectId;

        public DialoguePlayback(StoryProject story, string node = null, string step = null)
        {
            project = story ?? throw new ArgumentNullException(nameof(story));
            Runner = new StoryRunner(story, node, step);
        }

        bool At(Line line) => line.visit == Runner.Visit && line.step == Runner.Step && line.node == Runner.Current;
        int Previous => lines.Count > 0 && At(lines[lines.Count-1]) ? lines.Count - 2 : lines.Count - 1;
        public bool CanRewind => Previous >= 0;

        public void SetMode(ReadMode mode)
        {
            elapsed = 0;
            if (mode == ReadMode.Rewind ? !CanRewind : Runner.Ended || Runner.Options.Count != 0)
                mode = ReadMode.Manual;
            Mode = mode;
        }

        public void Toggle(ReadMode mode) => SetMode(Mode == mode ? ReadMode.Manual : mode);

        public void Record()
        {
            elapsed = 0;
            if (!string.IsNullOrEmpty(Runner.Error)) { SetMode(ReadMode.Manual); return; }
            if (Runner.Step?.op != "Say" && Runner.Options.Count == 0 && !Runner.Ended) return;
            if (Runner.Options.Count != 0 || Runner.Ended) SetMode(ReadMode.Manual);
            var item = new Line { node = Runner.Current, step = Runner.Step, visit = Runner.Visit,
                Speaker = Runner.Step == null ? Runner.FormatText(Runner.Current.title) : Runner.SpeechSpeaker,
                Text = Runner.Step != null ? Runner.SpeechText :
                    Runner.Current.type == "Choice" ? "…" : Runner.FormatText(Runner.Current.text),
                state = Runner.CaptureState(false) };
            // All prior decisions form a prefix of the current route. Store them only once.
            if (lines.Count > 0 && At(lines[lines.Count-1])) lines[lines.Count-1] = item;
            else lines.Add(item);
        }

        public bool Choose(string id, long visit)
        {
            var option = Runner.Options.Find(o => o.id == id);
            if (option == null) return false;
            // The option may change variables that appear in its own caption.
            string caption = Runner.FormatText(option.text);
            if (!Runner.TryChoose(id, visit)) return false;
            if (lines.Count > 0 && lines[lines.Count-1].visit == visit) lines[lines.Count-1].Text = caption;
            SetMode(ReadMode.Manual);
            return true;
        }

        public ReadAction Tick(float delta, int renderedCharacters = -1)
        {
            if (Mode == ReadMode.Manual) return ReadAction.None;
            elapsed += Math.Max(0f, delta);
            if (Mode == ReadMode.Rewind)
            {
                if (elapsed < Math.Max(.12f, FastSeconds)) return ReadAction.None;
                if (!CanRewind) { SetMode(ReadMode.Manual); return ReadAction.None; }
                Jump(Previous, true);
                return ReadAction.Restored;
            }
            if (Runner.Options.Count > 0 || Runner.Ended) { SetMode(ReadMode.Manual); return ReadAction.None; }
            if (Mode == ReadMode.Auto && Runner.Step?.op != "Say") return ReadAction.None;
            float delay = Mode == ReadMode.Auto
                ? Math.Max(.1f, AutoSeconds + (renderedCharacters >= 0 ? renderedCharacters : Runner.SpeechText?.Length ?? 0) * SecondsPerCharacter)
                : Math.Max(.04f, FastSeconds);
            if (elapsed < delay) return ReadAction.None;
            elapsed = 0;
            return ReadAction.Advance;
        }

        public void Jump(int index) => Jump(index, false);

        void Jump(int index, bool continuous)
        {
            var item = lines[index];
            var saved = (JObject)item.state.DeepClone();
            saved["choices"] = Runner.CaptureChoices(item.visit);
            Runner.Restore(saved.ToString(Formatting.None));
            lines.RemoveRange(index+1, lines.Count-index-1);
            if (item.IsChoice) item.Text = "…";
            SetMode(continuous && Runner.Options.Count == 0 ? ReadMode.Rewind : ReadMode.Manual);
        }

        public void RestoreCheckpoint(string snapshot)
        {
            Runner.Restore(snapshot);
            lines.Clear();
            SetMode(ReadMode.Manual);
            Record();
        }

        internal JObject SaveState()
        {
            var state = Runner.CaptureState(true);
            var log = new JArray();
            foreach (var line in lines) log.Add(line.state.DeepClone());
            state["dialogueLog"] = log;
            return state;
        }

        internal void LoadState(JObject state)
        {
            // Resolve all presentation text from the installed story, never from save data.
            var restored = new List<Line>();
            var decisions = new Dictionary<long, string>();
            if (state["choices"] is JArray choices)
                foreach (var item in choices) decisions[(long)item["visit"]] = (string)item["optionId"];
            if (state["dialogueLog"] is JArray log)
            {
                var nodes = new Dictionary<string,Node>(StringComparer.Ordinal);
                foreach (var n in project.nodes) nodes.Add(n.id,n);
                long last = 0;
                foreach (var raw in log)
                {
                    if (!(raw is JObject data) || !(data["cursor"] is JObject cursor) ||
                        data["choices"] != null || data["dialogueLog"] != null ||
                        !nodes.TryGetValue((string)cursor["nodeId"] ?? "", out var n) ||
                        (string)data["projectId"] != project.projectId)
                        throw new InvalidDataException("Invalid dialogue history");
                    long visit = (long)cursor["visit"];
                    var step = n.type == "Block" ? n.steps.Find(s=>s.id==(string)cursor["stepId"] && s.op=="Say") : null;
                    if (visit < last || visit < 1 || visit > (long)state["cursor"]["visit"] ||
                        (step == null && n.type != "Choice" && n.type != "End"))
                        throw new InvalidDataException("Invalid history cursor");
                    var line = new Line { state=data, node=n, step=step, visit=visit };
                    if (step != null)
                    {
                        line.Speaker = StoryRunner.SavedSpeechText(project, data, true, step, n);
                        line.Text = StoryRunner.SavedSpeechText(project, data, false, step, n);
                    }
                    else
                    {
                        line.Speaker = StoryRunner.SavedText(project, data, n.title, n);
                        string text = n.text;
                        if (line.IsChoice)
                            text = decisions.TryGetValue(visit, out string id)
                                ? n.options.Find(o => o.id == id)?.text ?? "…" : "…";
                        line.Text = StoryRunner.SavedText(project, data, text, n);
                    }
                    restored.Add(line);
                    last = visit;
                }
            }
            state.Remove("dialogueLog");
            Runner.Restore(state.ToString(Formatting.None));
            lines.Clear();
            lines.AddRange(restored);
            SetMode(ReadMode.Manual);
            Record();
        }
    }
}
