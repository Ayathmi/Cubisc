using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Node = Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        static string ActionCaption(string key) => key switch
        {
            "Fall" => L("摇晃倒地", "Stagger and fall"),
            "Stand" => L("站起", "Stand up"),
            "Jump" => L("蹦跳", "Jump"),
            "LeanLeft" => L("向左倾斜", "Lean left"),
            "LeanRight" => L("向右倾斜", "Lean right"),
            "Restore" => L("恢复直立", "Straighten"),
            "Flip" => L("翻转", "Flip"),
            _ => L("选择动画", "Choose action")
        };

        IEnumerable<Step> AnimationRows(Node block, Step command)
        {
            // List local matches first, then cast settings from other routes.
            var local = block.steps.TakeWhile(s => s != command).LastOrDefault(s => s.op == "SetCast");
            if (local != null) yield return local;
            foreach (var node in P.nodes)
                foreach (var row in node.steps)
                    if (row.op == "SetCast" && row != local) yield return row;
        }

        IEnumerable<string> AnimationTargets(Node block, Step command) =>
            AnimationRows(block, command).SelectMany(s => s.cast)
                .Where(p => p.state != "Hidden" && !string.IsNullOrWhiteSpace(p.name))
                .Select(p => p.name).Distinct(StringComparer.Ordinal);

        float AnimationSettings(Node block, Step s, RectTransform list, float x, float y, float w)
        {
            Label(list, L("角色", "Actor"), x, y, 80, 36, 14, Muted);
            var target = Btn(list, string.IsNullOrWhiteSpace(s.actorName) ? L("选择角色", "Select actor") : s.actorName,
                x + 86, y, w - 86, 36, () =>
                {
                    var names = AnimationTargets(block, s).ToArray();
                    if (names.Length == 0)
                    {
                        Notify(L("请先在「排列立绘」中添加角色。", "Add a character under Arrange portraits first."));
                        return;
                    }
                    Pick(L("动画角色", "Target portrait"), names, key => s.actorName = key);
                });
            target.name = "Action.Actor";
            BindTip(target, L("动画角色", "Target portrait"), L("按角色名匹配。当前路线中不在场或隐藏的角色会跳过此动作。",
                "Matched by name. Hidden or absent portraits skip the action on this route."), "cmdSetCast");
            y += 42;
            Label(list, L("动作预设", "Preset"), x, y, 80, 36, 14, Muted);
            var preset = Btn(list, ActionCaption(s.animation), x + 86, y, w - 86, 36, () =>
                Pick(L("动作预设", "Preset"), new[] { "Jump", "Fall", "Stand", "LeanLeft", "LeanRight", "Restore", "Flip" },
                    key =>
                    {
                        if (s.durationMs == CastMotion.ActionDuration(s.animation)) s.durationMs = CastMotion.ActionDuration(key);
                        s.animation = key;
                        if (key != "Flip") s.assetId = "";
                    }, ActionCaption));
            preset.name = "Action.Preset";
            BindTip(preset, StepName(s.op), StepHelp(s.op), StepIcon(s.op));
            y += 42;
            Label(list, L("时长   ms", "Time   ms"), x, y, 80, 34, 14, Muted);
            BoundedInput(list, "Action.Duration", s.durationMs, 0, CastMotion.MaxMs, x + 86, y, w - 86, ms => s.durationMs = ms);
            y += 40;
            if (s.animation == "Flip")
            {
                ImageSlot(list, x, y, w, L("翻转后立绘", "Image after flip"), s.assetId, id => s.assetId = id,
                    "Action.Swap", L("镜像当前立绘", "Mirror current portrait"), L("仅镜像", "Mirror only"));
                y += 72;
            }
            var preview = Btn(list, L("预览动画", "Preview action"), x, y, w, 36, () => StageSample(block, s), "play");
            preview.name = "Action.Preview";
            BindTip(preview, L("预览动画", "Preview action"), L("展示单个动作。若当前段落没有该角色，借用其他段落里的同名立绘。实际路线以剧情预览为准。",
                "Preview one action using matching artwork from this or another block. Use story preview to check the actual route."), "play");
            return y + 43;
        }

        void PickPortraitFocus(Node node, Step line)
        {
            // Other routes may enter this block with a different cast.
            var list = new List<(string, Action)>
            {
                (L("沿用立绘设置", "Use cast settings"), () => { line.focus = ""; Commit(); }),
                (L("输入角色名…", "Enter a name…"), () => Ask(L("突显角色","Focus portrait"), line.focus, text =>
                    { line.focus = text.Trim(); Commit(); }))
            };
            var local = node.steps.TakeWhile(s => s != line).LastOrDefault(s => s.op == "SetCast");
            var names = (local?.cast ?? new List<Portrait>())
                .Concat(P.nodes.SelectMany(n => n.steps).Where(s => s.op == "SetCast" && s.cast != null).SelectMany(s => s.cast))
                .Select(a => a.name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal);
            foreach (var name in names) list.Add((name, () => { line.focus = name; Commit(); }));
            Menu(L("突显角色", "Focus portrait"), list);
        }

        float SceneSettings(Node node, Step s, RectTransform list, float x, float y, float w)
        {
            ImageSlot(list, x, y, w, L("场景背景", "Backdrop"), s.assetId, id => s.assetId = id,
                "Scene.Image", L("不显示背景", "No background"), L("清除背景", "Clear backdrop"));
            y += 72;
            void Duration(string label, string key, int value, Func<int> fallback, Action<int> set)
            {
                bool inherit = value < 0;
                Label(list, label, x, y, w - 175, 34, 14, Muted);
                var mode = Btn(list, inherit ? L("项目默认", "Project default") : L("自定义", "Custom"),
                    x + w - 169, y, inherit ? 169 : 80, 34, () =>
                    {
                        set(inherit ? fallback() : -1);
                        Commit();
                    });
                mode.name = key + ".Mode";
                BindTip(mode, label, L("点击切换自定义与项目默认。默认值在「游戏界面」设置，输入 0 立即切换。",
                    "Click to override the Game UI default or use it again. Enter 0 for an instant cut."), "cmdSetScene");
                if (!inherit) BoundedInput(list, key, value, 0, SceneFade.MaxMs, x + w - 83, y, 83, set);
                y += 40;
            }
            if (!string.IsNullOrEmpty(s.assetId))
                Duration(L("淡入   ms", "Fade in   ms"), "Scene.FadeIn", s.fadeInMs, () => P.ui.sceneFadeInMs, v => s.fadeInMs = v);
            Duration(L("淡出   ms", "Fade out   ms"), "Scene.FadeOut", s.fadeOutMs, () => P.ui.sceneFadeOutMs, v => s.fadeOutMs = v);
            Btn(list, L("预览场景", "Preview scene"), x, y, w, 34, () => StageSample(node, s), "play").name = "Scene.Preview";
            return y + 42;
        }

        static string PortraitState(string state) => state switch
        {
            "Active" => L("激活", "Active"),
            "Inactive" => L("非活动", "Inactive"),
            _ => L("不显示", "Hidden")
        };

        static string NextPortraitName(Step step, string source)
        {
            var name = string.IsNullOrWhiteSpace(source) ? L("角色", "Actor") : source.Trim();
            string next = name;
            for (int i = 2; step.cast.Exists(a => a.name == next); i++) next = name + " " + i;
            return next;
        }

        static string MotionName(string key, bool entering) => key switch
        {
            "None" => L("无动画", "None"),
            "Fade" => entering ? L("淡入", "Fade in") : L("淡出", "Fade out"),
            "Left" => entering ? L("从左滑入", "From left") : L("向左滑出", "To left"),
            "Right" => entering ? L("从右滑入", "From right") : L("向右滑出", "To right"),
            "Up" => entering ? L("从上滑入", "From top") : L("向上滑出", "To top"),
            "Down" => entering ? L("从下滑入", "From bottom") : L("向下滑出", "To bottom"),
            _ => L("未知动效", "Unknown")
        };

        void PortraitAnimation(RectTransform row, Portrait actor, bool entering, float y, float width)
        {
            string key = entering ? "Portrait.Enter" : "Portrait.Exit";
            string mode = entering ? actor.enter : actor.exit;
            string label = entering ? L("入场", "Enter") : L("退场", "Exit");
            string hint = entering
                ? L("首次出现或重新显示时播放。相同角色名可更换表情，不会再次入场。",
                    "Played when a name first appears or returns. Keep the name to change expressions without replaying.")
                : L("下次移除、隐藏或清空该角色时，沿用此处的退场设置。",
                    "Used when this portrait is later removed, hidden or cleared.");
            Label(row, label, 10, y, 48, 34, 14, Muted);
            string Caption(string value) => MotionName(value, entering);
            var select = Btn(row, Caption(mode), 60, y, mode == "None" ? width - 66 : width - 172, 34,
                () => Pick(entering ? L("入场动画", "Entrance") : L("退场动画", "Exit animation"),
                    new[] { "None", "Fade", "Left", "Right", "Up", "Down" },
                    v => { if (entering) actor.enter = v; else actor.exit = v; }, Caption), size:13);
            select.name = key;
            BindTip(select, label, hint, "cmdSetCast");
            if (mode == "None") return;
            var duration = BoundedInput(row, key + "Ms", entering ? actor.enterMs : actor.exitMs,
                0, CastMotion.MaxMs, width - 106, y, 72, v => { if (entering) actor.enterMs = v; else actor.exitMs = v; });
            Label(row, "ms", width - 29, y, 27, 34, 13, Muted);
            BindTip(duration.GetComponent<RectTransform>(), label,
                L("时长为 0 到 60000 毫秒。0 表示立即完成。", "Duration in milliseconds, 0 to 60000. Use 0 for an instant change."), "play");
        }

        float CastSettings(Node n, Step s, RectTransform list, float x, float y, float w)
        {
            const float rowHeight = 258;
            var cast = s.cast;
            Label(list, L("跟随说话人", "Follow speaker"), x, y, w - 102, 34, 14, Muted);
            var follow = Btn(list, s.followSpeaker ? L("开启", "On") : L("关闭", "Off"), x + w - 96, y, 96, 34,
                () => { s.followSpeaker = !s.followSpeaker; Commit(); }, s.followSpeaker ? "check" : null);
            follow.name = "Cast.Follow";
            BindTip(follow, L("跟随说话人", "Follow speaker"),
                L("对白与角色同名时，自动突显说话人。不显示的立绘不会参与排布。",
                    "Match character names to dialogue speakers to focus them. Hidden portraits take no space."), "cmdSetCast");
            y += 40;
            var space = Label(list, L("附加间距   px", "Extra spacing   px"), x, y, w - 102, 34, 14, Muted);
            BindTip(space.rectTransform, L("自动排列", "Auto layout"),
                L("以 1920 宽度为基准。0 表示自动均分，负值拉近角色，正值拉开。",
                    "On a 1920-wide stage, 0 distributes evenly. Use negative spacing to bring characters closer."), "cmdSetCast");
            BoundedInput(list, "Cast.Spacing", s.spacing, -1920, 1920, x + w - 96, y, 96, v => s.spacing = v);
            y += 42;
            float castTop = y + 43;
            var add = Btn(list, L("添加角色", "Add portrait"), x, y, (w - 6) / 2, 35, () =>
                PickStageImage(L("添加立绘", "Add portrait"), "", id =>
                {
                    var media = ImageAsset(id);
                    cast.Add(new Portrait { name = NextPortraitName(s, AssetShortName(media)), assetId = id });
                    // Keep the newest character near the bottom of the inspector.
                    float offset = castTop + 14 + cast.Count * rowHeight - inspectorContent.parent.GetComponent<RectTransform>().rect.height;
                    commandOffset = Mathf.Max(0, offset);
                }), "add");
            add.name = "Cast.Add";
            var test = Btn(list, L("排列预览", "Preview cast"), x + (w + 6) / 2, y, (w - 6) / 2, 35,
                () => StageSample(n, s), "play");
            test.name = "Cast.Preview";
            y += 43;
            if (cast.Count == 0)
            {
                Label(list, L("空列表会清除所有立绘", "An empty list clears all portraits"), x, y, w, 30, 13, Muted);
                y += 36;
                var earlier = n.steps.TakeWhile(step => step != s).LastOrDefault(step => step.op == "SetCast");
                if (earlier?.cast?.Count > 0)
                {
                    Btn(list, L("复制上一组立绘", "Copy previous cast"), x, y, w, 35, () =>
                    {
                        s.spacing = earlier.spacing;
                        s.followSpeaker = earlier.followSpeaker;
                        foreach (var a in earlier.cast)
                            cast.Add(new Portrait {
                                name = a.name, assetId = a.assetId, state = a.state, height = a.height,
                                offsetY = a.offsetY, enter = a.enter, enterMs = a.enterMs, exit = a.exit, exitMs = a.exitMs
                            });
                        Commit();
                    }, "copy");
                    y += 41;
                }
                return y;
            }

            var queue = new List<(RectTransform, Media)>();
            for (int i = 0; i < cast.Count; ++i)
            {
                int index = i;
                var actor = cast[i];
                var r = Box(list, x, y, w, rowHeight - 8, "2B2B2B", "rounded");
                r.name = "Portrait." + i;
                y += rowHeight;
                var name = Edit(r, actor.name, 6, 6, w - 122, 34, null, L("角色名", "Name"));
                name.name = "Portrait.Name";
                name.onEndEdit.AddListener(text =>
                {
                    string next = text.Trim();
                    if (string.IsNullOrEmpty(next) || cast.Exists(a => a != actor && a.name == next))
                    {
                        name.SetTextWithoutNotify(actor.name);
                        Notify(L("同组角色名不能为空或重复", "Enter a unique name for this cast"), true);
                        return;
                    }
                    name.SetTextWithoutNotify(next);
                    if (actor.name == next) return;
                    actor.name = next;
                    Commit(false);
                    DrawGraph();
                });
                void Move(int delta)
                {
                    int to = index + delta;
                    cast.RemoveAt(index);
                    cast.Insert(to, actor);
                    commandOffset = Mathf.Max(0, inspectorContent.anchoredPosition.y + delta * rowHeight);
                    Commit();
                }
                if (index > 0)
                    BindTip(Btn(r, "", w - 110, 6, 32, 34, () => Move(-1), "back"), L("向左移", "Move left"), "", "back");
                if (index + 1 < cast.Count)
                    BindTip(Btn(r, "", w - 74, 6, 32, 34, () => Move(1), "next"), L("向右移", "Move right"), "", "next");
                BindTip(Btn(r, "", w - 38, 6, 32, 34, () => { cast.RemoveAt(index); Commit(); }, "bin"),
                    L("移除角色", "Remove portrait"), actor.name, "bin");

                var image = Btn(r, "", 6, 46, 79, 79, () => PickStageImage(L("更换立绘", "Replace portrait"),
                    actor.assetId, id => actor.assetId = id), null, Field);
                image.name = "Portrait.Image";
                var item = ImageAsset(actor.assetId);
                if (item == null) Icon(image, "photo", 27, 27, 25, Warn);
                else queue.Add((image, item));
                BindTip(image, L("更换立绘", "Replace portrait"), ImageCaption(actor.assetId, T("选择资产")), "photo");
                var state = Btn(r, PortraitState(actor.state), 92, 46, w - 98, 35, () =>
                    Pick(L("立绘状态", "Portrait state"), new[] { "Active", "Inactive", "Hidden" },
                        key => actor.state = key, PortraitState), null, Tile, actor.state == "Active" ? White : Muted);
                state.name = "Portrait.State";
                BindTip(state, L("立绘状态", "Portrait state"), L("激活时正常显示，非活动时变暗并略微下降，不显示时不占位置。",
                    "Active is full brightness. Inactive dims and lowers the portrait. Hidden removes it from the row."), "cmdSetCast");
                Label(r, L("高度  %", "Height  %"), 94, 90, w - 183, 34, 13, Muted);
                BoundedInput(r, "Portrait.Height", actor.height, 10, 150, w - 83, 90, 77, value => actor.height = value);
                var yLabel = Label(r, L("Y 偏移   px", "Y offset   px"), 10, 130, w - 108, 34, 14, Muted);
                var yInput = BoundedInput(r, "Portrait.OffsetY", actor.offsetY, -1080, 1080, w - 83, 130, 77,
                    value => actor.offsetY = value);
                string offsetHint = L("以 1080 高度为基准，正值上移，负值下移。非活动状态的下沉会叠加在偏移上。",
                    "Relative to a 1080-high stage. Positive moves up and negative moves down. The inactive drop is applied afterwards.");
                BindTip(yLabel.rectTransform, yLabel.text, offsetHint, "cmdSetCast");
                BindTip(yInput.GetComponent<RectTransform>(), yLabel.text, offsetHint, "cmdSetCast");
                PortraitAnimation(r, actor, true, 170, w);
                PortraitAnimation(r, actor, false, 210, w);
            }
            LoadThumbs(list, queue, 79, 79).Forget();
            return y + 3;
        }
    }
}
