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

        float CastSettings(Node n, Step s, RectTransform list, float x, float y, float w)
        {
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
                    float offset = castTop + 14 + cast.Count * 139 - inspectorContent.parent.GetComponent<RectTransform>().rect.height;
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
                            cast.Add(new Portrait { name = a.name, assetId = a.assetId, state = a.state, height = a.height });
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
                var r = Box(list, x, y, w, 132, "2B2B2B", "rounded");
                r.name = "Portrait." + i;
                y += 139;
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
                    commandOffset = Mathf.Max(0, inspectorContent.anchoredPosition.y + delta * 139);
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
            }
            LoadThumbs(list, queue, 79, 79).Forget();
            return y + 3;
        }
    }
}
