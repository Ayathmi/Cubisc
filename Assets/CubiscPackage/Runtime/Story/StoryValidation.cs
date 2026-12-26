using System;
using System.Collections.Generic;

namespace Cubisc.Story
{
    internal static class StoryValidation
    {
        static bool Empty(string id) => string.IsNullOrWhiteSpace(id);
        internal static bool Finite(float value) => !(float.IsNaN(value) || float.IsInfinity(value));

        internal static bool ValidDeclaration(Variable v)
        {
            if (v.scope != "run") return false;
            switch (v.type)
            {
                case "int": return v.min <= v.@default && v.@default <= v.max;
                case "float": return Finite(v.floatMin) && Finite(v.floatDefault) && Finite(v.floatMax) &&
                    v.floatMin <= v.floatDefault && v.floatDefault <= v.floatMax;
                case "string": return v.stringDefault != null;
                default: return false;
            }
        }
        static bool Rgb(string value)
        {
            if (value == null || value.Length != 6) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9' || digit >= 'a' && digit <= 'f' ||
                      digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        // No expressions are compiled or evaluated from source text.
        internal static bool Compare(double lhs, string op, double rhs)
        {
            switch (op)
            {
                case "gt": case ">": return lhs > rhs;
                case "gte": case "ge": case ">=": case "≥": return lhs >= rhs;
                case "lt": case "<": return lhs < rhs;
                case "lte": case "le": case "<=": case "≤": return lhs <= rhs;
                case "eq": case "=": case "==": return lhs == rhs;
                case "ne": case "neq": case "!=": case "≠": return lhs != rhs;
                default: throw new InvalidOperationException("未知比较符 " + op);
            }
        }

        internal static bool Compare(string lhs, string op, string rhs)
        {
            switch (op)
            {
                case "eq": case "=": case "==": return lhs == rhs;
                case "ne": case "neq": case "!=": case "≠": return lhs != rhs;
                default: throw new InvalidOperationException("字符串只支持等于和不等于");
            }
        }

        internal static bool Presents(string op)
        {
            switch (op)
            {
                case "Say": case "ShowCG": case "PlayAudio": case "PlayStoryboard": case "Wait": case "PlayVideo":
                case "HideCG": case "StopAudio": case "StopStoryboard": case "StopVideo":
                    return true;
                default: return false;
            }
        }

        internal static List<string> Check(StoryProject p)
        {
            var errors = new List<string>();
            if (p?.nodes == null || p.variables == null || p.assets == null || p.boards == null)
            {
                errors.Add("缺少项目、节点、变量、资产或分镜列表");
                return errors;
            }
            var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
            var media = new Dictionary<string, Media>(StringComparer.Ordinal);
            var variables = new HashSet<string>(StringComparer.Ordinal);
            var declarations = new Dictionary<string, Variable>(StringComparer.Ordinal);
            var names = new VariableNames();
            string ownerId = "";
            var boards = new HashSet<string>(StringComparer.Ordinal);
            var steps = new HashSet<string>(StringComparer.Ordinal);
            bool Unique(string id, string label, HashSet<string> ids)
            {
                if (!Empty(id) && ids.Add(id)) return true;
                errors.Add(label + " ID 为空或重复 " + id);
                return false;
            }
            void CheckAsset(string label, string assetId, string kind)
            {
                if (Empty(assetId) || !media.TryGetValue(assetId, out var asset))
                    errors.Add(label + " 缺少资产 " + assetId);
                else if (!string.Equals(asset.kind, kind, StringComparison.OrdinalIgnoreCase))
                    errors.Add(label + " 资产类型应为 " + kind);
            }
            void OptionalImage(string label, string id)
            {
                if (!string.IsNullOrEmpty(id)) CheckAsset(label, id, "image");
            }
            void CheckCast(string label, Step step)
            {
                if (step.spacing < -1920 || step.spacing > 1920)
                    errors.Add(label + " 立绘间距应在 -1920 到 1920 之间");
                if (step.cast == null) { errors.Add(label + " 缺少立绘列表"); return; }
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var actor in step.cast)
                {
                    if (actor == null) { errors.Add(label + " 立绘不能为空"); continue; }
                    string item = label + " / 立绘 " + actor.name;
                    if (Empty(actor.name) || !names.Add(actor.name)) errors.Add(item + " 角色名为空或重复");
                    CheckAsset(item, actor.assetId, "image");
                    if (actor.height < 10 || actor.height > 150) errors.Add(item + " 高度应为 10% 到 150%");
                    if (actor.offsetY < -1080 || actor.offsetY > 1080)
                        errors.Add(item + " 立绘 Y 偏移应在 -1080 到 1080 之间");
                    if (!CastMotion.IsPreset(actor.enter) || !CastMotion.IsPreset(actor.exit))
                        errors.Add(item + " 立绘动效无效");
                    if (actor.enterMs < 0 || actor.enterMs > CastMotion.MaxMs ||
                        actor.exitMs < 0 || actor.exitMs > CastMotion.MaxMs)
                        errors.Add(item + " 立绘动效时长应在 0 到 60000 毫秒之间");
                    if (actor.state != "Active" && actor.state != "Inactive" && actor.state != "Hidden")
                        errors.Add(item + " 状态无效");
                }
            }
            void CheckAudio(string label, string lane, string policy, string wait)
            {
                if (lane != "SFX" && lane != "Music" && lane != "UI")
                    errors.Add(label + " 声音通道无效 " + lane);
                if (policy != "Queue" && policy != "Preempt")
                    errors.Add(label + " 播放策略无效 " + policy);
                if (wait != "Accepted" && wait != "Started" && wait != "Ended")
                    errors.Add(label + " 等待方式无效 " + wait);
            }
            void CheckText(string label, string text)
            {
                StoryText.Expand(text, name =>
                {
                    if (!names.TryGet(ownerId, name, out _)) errors.Add(label + " 未定义的占位符 {" + name + "}");
                    return null;
                }, true);
            }
            Variable CheckVar(string label, Operand input)
            {
                if (Empty(input?.var) || !declarations.TryGetValue(input.var, out var declaration))
                {
                    errors.Add(label + " 缺少变量 " + input?.var);
                    return null;
                }
                if (!StoryGraph.Visible(declaration, ownerId))
                    errors.Add(label + " 无法使用其他子图的局部变量 " + declaration.DisplayName);
                if (declaration.type == "float" && !Finite(input.floatValue)) errors.Add(label + " 浮点值必须为有限数");
                if (declaration.type == "string" && input.stringValue == null) errors.Add(label + " 字符串不能为 null");
                return declaration;
            }
            void CheckCondition(string label, Test test)
            {
                var declaration = CheckVar(label, test);
                if (declaration == null) return;
                try
                {
                    if (declaration.type == "string") Compare("", test.op, "");
                    else Compare(0, test.op, 0);
                }
                catch (InvalidOperationException e) { errors.Add(label + " " + e.Message); }
            }
            void CheckSpeech(string label, Node owner, Step line)
            {
                if (Empty(line.text) && Empty(line.textId)) errors.Add(label + " 台词为空");
                CheckText(label, line.speaker);
                CheckText(label, line.text);
                if (line.variants == null) { errors.Add(label + " 缺少变体列表"); return; }
                var variantIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var rule in line.variants)
                {
                    if (!Unique(rule?.id, label + " 变体", variantIds)) continue;
                    string item = label + " / " + rule.id;
                    if (Empty(rule.text) && Empty(rule.textId)) errors.Add(item + " 变体台词为空");
                    CheckText(item, rule.text);
                    bool byOption = !Empty(rule.nodeId) || !Empty(rule.optionId);
                    bool byValue = !Empty(rule.condition?.var);
                    if (!byOption && !byValue) errors.Add(item + " 变体缺少触发条件");
                    if (byValue) CheckCondition(item, rule.condition);
                    if (byOption && (Empty(rule.nodeId) || Empty(rule.optionId) ||
                        !nodes.TryGetValue(rule.nodeId, out var source) || source.type != "Choice" ||
                        source.options?.Exists(o => o?.id == rule.optionId && o.target == owner.id) != true))
                        errors.Add(item + " 变体未关联直接连入的选项");
                }
            }

            if (Empty(p.projectId)) errors.Add("缺少项目 ID");
            if (p.revisionId < 0) errors.Add("内部版本 ID 应为非负整数");
            var mediaIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var a in p.assets)
            {
                if (!Unique(a?.id, "资产", mediaIds)) continue;
                media.Add(a.id, a);
                if (a.frameCount < 0 || a.sourceFps < 0 || !Finite(a.sourceFps))
                    errors.Add(a.id + " 视频帧数或帧率无效");
                if (Empty(a.path) || a.path.Contains(":") || a.path.Contains("\\") ||
                    Array.Exists(a.path.Split('/'), part => part == "." || part == ".." || Empty(part)))
                    errors.Add(a.id + " 应使用工作区内的相对路径");
            }
            var release = p.release;
            if (release == null) errors.Add("缺少发行配置");
            else
            {
                OptionalImage("游戏封面", release.coverAssetId);
                OptionalImage("游戏图标", release.iconAssetId);
                OptionalImage("主菜单背景", release.backgroundAssetId);
                OptionalImage("主菜单标志", release.logoAssetId);
                OptionalImage("主菜单按钮", release.buttonAssetId);
                OptionalImage("主菜单按钮悬停", release.buttonHoverAssetId);
                if (!string.IsNullOrEmpty(release.musicAssetId)) CheckAsset("主菜单音乐", release.musicAssetId, "audio");
                if (!Rgb(release.titleColor) || !Rgb(release.textColor) || !Rgb(release.buttonColor) || !Rgb(release.hoverColor))
                    errors.Add("主菜单颜色应为六位十六进制 RRGGBB");
                if (!release.ValidLayout()) errors.Add("主菜单尺寸或位置超出 1920 × 1080 画布");
                if (release.title == null || release.title.Length > 192 ||
                    release.developer == null || release.developer.Length > 192 ||
                    release.publisher == null || release.publisher.Length > 192 ||
                    release.description == null || release.description.Length > 4096)
                    errors.Add("发行信息无效，标题与署名最多 192 字符，简介最多 4096 字符");
            }
            var ui = p.ui;
            if (ui == null) errors.Add("缺少对话界面配置");
            else
            {
                OptionalImage("对话框", ui.dialogAssetId);
                OptionalImage("选项", ui.optionAssetId);
                OptionalImage("选项悬停", ui.optionHoverAssetId);
                if (!Rgb(ui.textColor) || !Rgb(ui.speakerColor) || !Rgb(ui.optionColor))
                    errors.Add("对话界面颜色应为六位十六进制 RRGGBB");
                if (ui.fontSize < 12 || ui.fontSize > 72) errors.Add("对白字号应在 12 到 72 之间");
                if (ui.optionFontSize < 12 || ui.optionFontSize > 60) errors.Add("选项字号应在 12 到 60 之间");
                if (ui.dialogHeight < 160 || ui.dialogHeight > 540) errors.Add("对话框高度应在 160 到 540 之间");
                if (ui.optionWidth < 280 || ui.optionWidth > 1680) errors.Add("选项宽度应在 280 到 1680 之间");
                if (ui.sceneFadeInMs < 0 || ui.sceneFadeInMs > SceneFade.MaxMs ||
                    ui.sceneFadeOutMs < 0 || ui.sceneFadeOutMs > SceneFade.MaxMs)
                    errors.Add($"默认背景淡入淡出时长应在 0 到 {SceneFade.MaxMs} 毫秒之间");
            }
            foreach (var v in p.variables)
            {
                if (!Unique(v?.id, "变量", variables)) continue;
                declarations.Add(v.id, v);
                if (!names.Add(v))
                    errors.Add(v.id + " 变量名称无效或重复");
                if (!ValidDeclaration(v)) errors.Add(v.id + " 变量类型、范围或初值无效");
            }
            foreach (var b in p.boards)
            {
                if (!Unique(b?.id, "分镜", boards)) continue;
                if (b.durationMs <= 0) errors.Add(b.id + " 分镜时长应大于零");
                if (b.clips == null) { errors.Add(b.id + " 缺少片段列表"); continue; }
                FilmTime.Validate(b, errors);
                var clipIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var clip in b.clips)
                {
                    if (!Unique(clip?.id, b.id + " 片段", clipIds)) continue;
                    string label = b.id + " / " + clip.id;
                    if (clip.startMs < 0 || clip.durationMs < 0 || (long)clip.startMs + clip.durationMs > b.durationMs)
                        errors.Add(label + " 时间超出分镜范围");
                    switch (clip.op)
                    {
                        case "ShowCG":
                            CheckAsset(label, clip.assetId, "image");
                            if (!Finite(clip.from) || !Finite(clip.to) || clip.from < 0 || clip.from > 1 || clip.to < 0 || clip.to > 1)
                                errors.Add(label + " 透明度应在 0 到 1 之间");
                            break;
                        case "PlayAudio":
                            CheckAsset(label, clip.assetId, "audio");
                            CheckAudio(label, clip.lane, clip.policy, clip.wait);
                            break;
                        case "PlayVideo": CheckAsset(label, clip.assetId, "video"); break;
                        default: errors.Add(label + " 未知片段 " + clip.op); break;
                    }
                }
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in p.nodes)
            {
                if (!Unique(n?.id, "节点", ids)) continue;
                nodes.Add(n.id, n);
                if (!Finite(n.x) || !Finite(n.y)) errors.Add(n.id + " 节点坐标无效");
            }
            if (Empty(p.entry) || !nodes.TryGetValue(p.entry, out var entry) || entry.type != "Entry")
                errors.Add("请指定有效的入口节点");
            CheckParents(nodes, errors);
            foreach (var v in declarations.Values)
                if (!string.IsNullOrEmpty(v.ownerId) &&
                    (!nodes.TryGetValue(v.ownerId, out var groupOwner) || groupOwner.type != "Subgraph"))
                    errors.Add(v.id + " 局部变量没有有效的所属子图");

            foreach (var n in nodes.Values)
            {
                ownerId = n.parent;
                if (n.options == null || n.steps == null) { errors.Add(n.id + " 缺少步骤或选项列表"); continue; }
                if (n.type == "Choice" || n.type == "End") CheckText(n.id, n.title);
                CheckText(n.id, n.text);
                foreach (var edge in StoryGraph.Edges(n))
                    if (Empty(edge.Target) || !nodes.TryGetValue(edge.Target, out var target) || target.type is "Subgraph" or "Entry")
                        errors.Add(n.id + " / " + edge.Port + " 未连接到有效的剧情节点");
                switch (n.type)
                {
                    case "Entry": case "End": case "Jump": case "Subgraph": break;
                    case "If": CheckCondition(n.id, n.test); break;
                    case "Choice":
                    {
                        var optionIds = new HashSet<string>(StringComparer.Ordinal);
                        if (n.choiceTitleMode is not ("Inherit" or "Show" or "Hide"))
                            errors.Add(n.id + " 选项标题显示方式无效");
                        bool alwaysAvailable = false;
                        if (n.options.Count == 0) errors.Add(n.id + " 缺少选项");
                        foreach (var item in n.options)
                        {
                            if (!Unique(item?.id, n.id + " 选项", optionIds)) continue;
                            string label = n.id + " / " + item.id;
                            if (Empty(item.text) && Empty(item.textId)) errors.Add(label + " 选项文本为空");
                            CheckText(label, item.text);
                            if (Empty(item.condition?.var)) alwaysAvailable = true;
                            else CheckCondition(label, item.condition);
                            if (item.effects == null) { errors.Add(label + " 缺少效果列表"); continue; }
                            foreach (var effect in item.effects)
                            {
                                if (effect == null || (effect.op != "Add" && effect.op != "Set"))
                                    errors.Add(label + " 未知变量操作");
                                else CheckVar(label, effect);
                            }
                        }
                        if (!alwaysAvailable && Empty(n.fallback)) errors.Add(n.id + " 所有选项均有条件，需连接保底出口");
                        break;
                    }
                    case "Block":
                        try { _ = new StoryGraph.CommandLayout(n); }
                        catch (ArgumentException ex) { errors.Add(n.id + " " + ex.Message); }
                        foreach (var step in n.steps)
                        {
                            if (!Unique(step?.id, n.id + " 步骤", steps)) continue;
                            string label = n.id + " / " + step.id;
                            if (step.background && step.op != "PlayStoryboard" && step.op != "PlayVideo")
                                errors.Add(label + " 此指令不支持后台播放");
                            if (step.op != "Say" && step.variants?.Count > 0)
                                errors.Add(label + " 只有对白可以设置变体");
                            switch (step.op)
                            {
                                case "Group": case "StopStoryboard": case "StopVideo": break;
                                case "StopAudio":
                                    if (step.lane != "All" && step.lane != "SFX" && step.lane != "Music" && step.lane != "UI")
                                        errors.Add(label + " 声音通道无效 " + step.lane);
                                    break;
                                case "Say": CheckSpeech(label, n, step); break;
                                case "Add": case "Set": CheckVar(label, step); break;
                                case "DialogVisibility":
                                    if (step.value != 0 && step.value != 1) errors.Add(label + " 对话框可见性应为 0 或 1");
                                    break;
                                case "Wait": if (step.durationMs < 0) errors.Add(label + " 等待时长不能为负"); break;
                                case "SetScene":
                                    OptionalImage(label, step.assetId);
                                    if (step.fadeInMs < -1 || step.fadeInMs > SceneFade.MaxMs ||
                                        step.fadeOutMs < -1 || step.fadeOutMs > SceneFade.MaxMs)
                                        errors.Add(label + $" 背景淡入淡出时长应为默认或 0 到 {SceneFade.MaxMs} 毫秒");
                                    break;
                                case "SetCast": CheckCast(label, step); break;
                                case "AnimatePortrait":
                                    if (Empty(step.actorName)) errors.Add(label + " 缺少动画目标角色");
                                    if (!CastMotion.IsAction(step.animation)) errors.Add(label + " 立绘动画预设无效");
                                    if (step.durationMs < 0 || step.durationMs > CastMotion.MaxMs)
                                        errors.Add(label + " 立绘动效时长应在 0 到 60000 毫秒之间");
                                    if (step.animation == "Flip") OptionalImage(label, step.assetId);
                                    else if (!Empty(step.assetId)) errors.Add(label + " 只有翻转支持更换立绘");
                                    break;
                                case "ShowCG": case "HideCG":
                                    if (step.op == "ShowCG") CheckAsset(label, step.assetId, "image");
                                    else if (!Empty(step.assetId)) errors.Add(label + " 隐藏 CG 无需指定图片");
                                    if (!CgTransition.ValidPreset(step.cgTransition)) errors.Add(label + " CG 动效无效");
                                    if (step.durationMs < 0 || step.durationMs > CgTransition.MaxMs)
                                        errors.Add(label + " CG 动效时长应在 0 到 60 秒之间");
                                    break;
                                case "PlayVideo": CheckAsset(label, step.assetId, "video"); break;
                                case "PlayAudio":
                                    CheckAsset(label, step.assetId, "audio");
                                    CheckAudio(label, step.lane, step.policy, step.wait);
                                    break;
                                case "PlayStoryboard":
                                    if (!boards.Contains(step.boardId)) errors.Add(label + " 找不到分镜 " + step.boardId);
                                    break;
                                default: errors.Add(label + " 未知步骤 " + step.op); break;
                            }
                        }
                        break;
                    default: errors.Add(n.id + " 未知节点 " + n.type); break;
                }
            }
            if (errors.Count == 0) CheckProgress(nodes, errors);
            return errors;
        }

        static void CheckParents(Dictionary<string, Node> nodes, List<string> errors)
        {
            var done = new HashSet<string>();
            var path = new HashSet<string>();
            foreach (var n in nodes.Values)
            {
                var cursor = n;
                path.Clear();
                while (!Empty(cursor.parent) && !done.Contains(cursor.id))
                {
                    if (!path.Add(cursor.id))
                    {
                        errors.Add(n.id + " 子图包含自身");
                        break;
                    }
                    if (!nodes.TryGetValue(cursor.parent, out cursor) || cursor.type != "Subgraph")
                    {
                        errors.Add(n.id + " 父节点必须是有效子图");
                        break;
                    }
                }
                done.UnionWith(path);
            }
        }

        // Propagating from all pausing and terminal instructions detects closed
        // instantaneous loops without recursive DFS on thousands of author nodes.
        static void CheckProgress(Dictionary<string, Node> nodes, List<string> errors)
        {
            var incoming = new Dictionary<string, List<string>>();
            var reachable = new HashSet<string>();
            var pending = new Queue<string>();
            foreach (var n in nodes.Values)
            {
                bool pauses = n.type == "Choice" || n.type == "End" ||
                              (n.type == "Block" && n.steps.Exists(s => s.op == "Say" ||
                                 (s.op == "Wait" && s.durationMs > 0) ||
                                 (s.op == "PlayAudio" && s.wait == "Ended") ||
                                 (!s.background && (s.op == "PlayStoryboard" || s.op == "PlayVideo"))));
                if (pauses && reachable.Add(n.id)) pending.Enqueue(n.id);
                foreach (var edge in StoryGraph.Edges(n))
                {
                    if (!incoming.TryGetValue(edge.Target, out var prev))
                        incoming.Add(edge.Target, prev = new List<string>());
                    prev.Add(n.id);
                }
            }
            while (pending.Count > 0)
            {
                if (!incoming.TryGetValue(pending.Dequeue(), out var prev)) continue;
                foreach (var from in prev)
                    if (reachable.Add(from)) pending.Enqueue(from);
            }
            foreach (var n in nodes.Values)
                if (n.type != "Subgraph" && !reachable.Contains(n.id))
                    errors.Add(n.id + " 无法到达可展示步骤或结局，请检查即时循环");
        }
    }
}
