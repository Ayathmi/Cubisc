using System;
using System.Collections.Generic;

namespace Cubisc.Story
{
    /// <summary>
    /// Executes only state transitions. Presentation reads Current, Step and Options,
    /// then acknowledges completion with Advance or Choose. One runner owns one session.
    /// </summary>
    public sealed partial class StoryRunner
    {
        const int InstructionLimit = 10000;
        readonly StoryProject project;
        readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        readonly Dictionary<string, Variable> declarations = new Dictionary<string, Variable>(StringComparer.Ordinal);
        readonly List<Selection> choices = new List<Selection>();
        int stepIndex;

        struct Selection
        {
            internal string nodeId, optionId;
            internal long visit;
        }

        public Node Current { get; private set; }
        public Step Step { get; private set; }
        public bool DialogVisible { get; private set; } = true;
        public Step LastSpeech { get; private set; }
        public bool Ended => Error.Length != 0 || Current?.type == "End";
        public string Error { get; private set; } = "";
        public List<Option> Options { get; } = new List<Option>();
        public long Visit { get; private set; }
        public CgTransition Cg { get; private set; } = new CgTransition();
        public string VisualAssetId => Cg.AssetId;
        public SceneFade Scene { get; private set; } = new SceneFade();
        public string SceneAssetId => Scene.AssetId;
        public float SceneOpacity => Scene.Opacity;
        public int SceneElapsedMs => Scene.ElapsedMs;
        public CastMotion Portraits { get; private set; } = new CastMotion();
        public void TickScene(float deltaSeconds)
        {
            Scene.Tick(deltaSeconds);
            Portraits.Tick(deltaSeconds);
            Cg.Tick(deltaSeconds);
        }
        public Step Cast { get; private set; }
        public string Focus { get; private set; } = "";
        // Presentation owns the clocks and reports natural completion. Interruption
        // clears just the named layer, without committing its held end frame.
        public Step BackgroundBoard { get; private set; }
        public Step BackgroundVideo { get; private set; }
        public int BackgroundBoardMs { get; set; }
        public int BackgroundVideoMs { get; set; }
        // The player owns the clock. Restore this value before acknowledging a timed step.
        public int ElapsedMs { get; set; }

        public StoryRunner(StoryProject project, string startNodeId = null, string startStepId = null,
                           IDictionary<string, int> initialValues = null)
        {
            this.project = project ?? throw new ArgumentNullException(nameof(project));
            if (project.nodes == null || project.variables == null)
            {
                Error = "缺少节点或变量列表";
                return;
            }
            try
            {
                foreach (var n in project.nodes)
                {
                    if (string.IsNullOrWhiteSpace(n?.id) || nodes.ContainsKey(n.id))
                        throw new InvalidOperationException("节点 ID 为空或重复");
                    nodes.Add(n.id, n);
                }
                foreach (var v in project.variables)
                {
                    if (string.IsNullOrWhiteSpace(v?.id) || declarations.ContainsKey(v.id))
                        throw new InvalidOperationException("变量 ID 为空或重复");
                    if (!StoryValidation.ValidDeclaration(v))
                        throw new InvalidOperationException("变量类型、范围或初值无效 " + v.id);
                    if (!string.IsNullOrEmpty(v.ownerId) &&
                        (!nodes.TryGetValue(v.ownerId, out var owner) || owner.type != "Subgraph"))
                        throw new InvalidOperationException("局部变量没有有效的所属子图 " + v.id);
                    if (!names.Add(v))
                        throw new InvalidOperationException("变量名称无效或重复 " + v.DisplayName);
                    declarations.Add(v.id, v);
                    live.Initialize(v);
                }
                if (initialValues != null)
                    foreach (var v in initialValues)
                    {
                        if (!live.Integers.ContainsKey(v.Key))
                            throw new InvalidOperationException("整数变量未定义 " + v.Key);
                        Apply(live, "Set", new Effect { var = v.Key, value = v.Value });
                    }

                string target = string.IsNullOrEmpty(startNodeId) ? project.entry : startNodeId;
                if (!string.IsNullOrEmpty(target) && nodes.TryGetValue(target, out var group) && group.type == "Subgraph")
                {
                    // A direct preview chooses the first boundary entry. Normal execution
                    // always retains the concrete destination of each boundary edge.
                    var members = StoryGraph.Descendants(project, target);
                    var first = project.nodes.Find(n => members.Contains(n.id) && n.type != "Subgraph");
                    string input = members.Contains(project.entry) ? project.entry : null;
                    if (input == null)
                    {
                        var inputs = StoryGraph.Inputs(project, target);
                        if (inputs.Count != 0) input = inputs[0];
                    }
                    target = input ?? first?.id;
                }
                Enter(target, startStepId);
                Pump();
            }
            catch (InvalidOperationException ex) { Error = ex.Message; }
        }

        public void FinishBackgroundBoard(bool completed)
        {
            if (completed && BackgroundBoard != null) HoldBackdrop(BackgroundBoard);
            BackgroundBoard = null;
            BackgroundBoardMs = 0;
        }

        public void FinishBackgroundVideo()
        {
            BackgroundVideo = null;
            BackgroundVideoMs = 0;
        }

        void HoldBackdrop(Step source)
        {
            var board = project.boards?.Find(b => b?.id == source.boardId);
            if (board?.clips == null) return;
            int last = -1, topLayer = -1;
            foreach (var clip in board.clips)
                if (clip != null && clip.op == "ShowCG" && clip.hold &&
                    (clip.layer > topLayer || (clip.layer == topLayer && clip.startMs >= last)))
                {
                    topLayer = clip.layer;
                    last = clip.startMs;
                    Cg.Set(clip.assetId);
                }
        }

        public void Advance()
        {
            if (Ended || Step == null) return;
            switch (Step.op)
            {
                case "ShowCG": case "HideCG": Cg.Change(Step); break;
                case "StopStoryboard": FinishBackgroundBoard(false); break;
                case "StopVideo": FinishBackgroundVideo(); break;
                case "PlayStoryboard":
                    if (Step.background) { BackgroundBoard = Step; BackgroundBoardMs = ElapsedMs; }
                    else HoldBackdrop(Step);
                    break;
                case "PlayVideo":
                    if (Step.background) { BackgroundVideo = Step; BackgroundVideoMs = ElapsedMs; }
                    break;
            }
            ++stepIndex;
            ElapsedMs = 0;
            try { Pump(); }
            catch (InvalidOperationException ex) { Error = ex.Message; }
        }

        public void Choose(string optionId) => TryChoose(optionId, Visit);

        /// <summary>Re-evaluate a pending menu after changing a rehearsal variable.</summary>
        public void RefreshOptions()
        {
            if (Ended || Current.type != "Choice") return;
            try { Pump(); }
            catch (InvalidOperationException ex) { Error = ex.Message; }
        }

        // Capturing Visit when rendering the menu protects self-loops from stale click callbacks.
        public bool TryChoose(string optionId, long expectedVisit)
        {
            if (Ended || Current?.type != "Choice" || expectedVisit != Visit || string.IsNullOrEmpty(optionId)) return false;
            var option = Options.Find(item => item.id == optionId);
            if (option == null) return false;
            try
            {
                if (!Available(option, live, Current)) return false;
                Resolve(option.target);
                if (option.effects == null) throw new InvalidOperationException("选项缺少效果列表");
                // Failure in a later effect must not commit any earlier changes.
                if (option.effects.Count > 0)
                {
                    var changed = new VariableSet();
                    changed.CopyFrom(live);
                    foreach (var effect in option.effects)
                    {
                        if (effect == null) throw new InvalidOperationException("选项效果为空");
                        Apply(changed, effect.op, effect);
                    }
                    live.CopyFrom(changed);
                }
                choices.Add(new Selection { nodeId = Current.id, optionId = option.id, visit = Visit });
                Enter(option.target);
                Pump();
                return true;
            }
            catch (InvalidOperationException ex)
            {
                Error = ex.Message;
                return false;
            }
        }

        Node Resolve(string id)
        {
            if (string.IsNullOrEmpty(id) || !nodes.TryGetValue(id, out var node) || node.type == "Subgraph")
                throw new InvalidOperationException((Current?.id ?? "入口") + " 未连接到有效节点 " + id);
            return node;
        }

        // Resolve against the current row at playback time. The same line can
        // be reached through branches with different actors on stage.
        static string ResolveFocus(Step cast, Step line, string speaker)
        {
            if (cast?.cast == null || line == null) return "";
            string name = line.focus;
            if (string.IsNullOrWhiteSpace(name) && cast.followSpeaker) name = speaker;
            if (string.IsNullOrWhiteSpace(name)) return "";
            foreach (var actor in cast.cast)
                if (actor != null && actor.name == name && actor.state != "Hidden") return name;
            return "";
        }

        // Direct rehearsal and normal playback apply identical stage changes.
        // Say prepares the visible line but still awaits Advance.
        bool StageInstruction(Step step)
        {
            switch (step.op)
            {
                case "SetScene":
                    Scene.Change(step, project.ui);
                    return true;
                case "SetCast":
                    Portraits.Change(step, Focus);
                    Cast = step;
                    Focus = "";
                    return true;
                case "AnimatePortrait":
                    Portraits.Play(step);
                    return true;
                case "DialogVisibility":
                    DialogVisible = step.value != 0;
                    return true;
                case "Say":
                    Speak(step);
                    return false;
                default:
                    return false;
            }
        }

        void Enter(string id, string step = null)
        {
            Current = Resolve(id);
            ++Visit;
            stepIndex = 0;
            if (string.IsNullOrEmpty(step)) return;
            if (Current.type != "Block" || Current.steps == null || (stepIndex = Current.steps.FindIndex(s => s?.id == step)) < 0)
                throw new InvalidOperationException("找不到步骤 " + step);
            // Direct rehearsal at a sub-step rebuilds local presentation only. Never replay
            // commands that mutate variables, start a voice or enter another graph.
            for (int i = 0; i < stepIndex; i++)
            {
                var earlier = Current.steps[i];
                // Only the selected command can start an animation on direct rehearsal.
                if (earlier?.op == "SetScene") { Scene = new SceneFade(earlier.assetId); continue; }
                if (earlier?.op == "SetCast" || earlier?.op == "AnimatePortrait")
                {
                    StageInstruction(earlier);
                    Portraits.Tick(61f);
                    continue;
                }
                if (earlier == null || StageInstruction(earlier)) continue;
                switch (earlier.op)
                {
                    case "ShowCG": Cg.Set(earlier.assetId); break;
                    case "HideCG": Cg.Set(""); break;
                }
            }
            Portraits.SetFocus(Focus, true);
        }

        bool Available(Option option, VariableSet values, Node owner)
            => option != null && (string.IsNullOrEmpty(option.condition?.var) || Evaluate(option.condition, values, owner));

        void Pump()
        {
            PumpUntilPause();
            Portraits.SetFocus(Focus);
        }

        void PumpUntilPause()
        {
            Options.Clear();
            Step = null;
            ElapsedMs = 0;
            for (int count = 0; count < InstructionLimit; ++count)
            {
                switch (Current.type)
                {
                    case "End": return;
                    case "Entry":
                    case "Jump":
                        Enter(Current.next);
                        break;
                    case "If":
                        Enter(Evaluate(Current.test, live, Current) ? Current.then : Current.@else);
                        break;
                    case "Choice":
                        if (Current.options == null) throw new InvalidOperationException("缺少选项列表");
                        foreach (var item in Current.options)
                            if (Available(item, live, Current)) Options.Add(item);
                        if (Options.Count > 0) return;
                        Enter(Current.fallback);
                        break;
                    case "Block":
                        if (Current.steps == null) throw new InvalidOperationException("缺少步骤列表");
                        if (stepIndex >= Current.steps.Count) { Enter(Current.next); break; }
                        var step = Current.steps[stepIndex];
                        if (step == null) throw new InvalidOperationException("遇到空步骤");
                        if (step.op == "Group") { ++stepIndex; break; }
                        if (step.op == "PlayStoryboard") FinishBackgroundBoard(false);
                        if (step.op == "PlayVideo") FinishBackgroundVideo();
                        if (StageInstruction(step)) { ++stepIndex; break; }
                        if (StoryValidation.Presents(step.op)) { Step = step; return; }
                        Apply(live, step.op, step);
                        ++stepIndex;
                        break;
                    default: throw new InvalidOperationException("未知节点类型 " + Current.type);
                }
            }
            throw new InvalidOperationException("连续执行超出限制，请检查节点循环");
        }
    }
}
