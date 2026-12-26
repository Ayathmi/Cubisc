using System;
using System.Linq;
using Cubisc.Presentation;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Node = Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        void ColorField(RectTransform list, float y, string label, string key, string value, Action<string> assign)
        {
            Label(list, label, 12, y, 90, 34, 14, Muted);
            var swatch = Box(list, 105, y + 9, 16, 16, value);
            var field = Edit(list, "#" + value, 129, y, 119, 34);
            field.name = key;
            field.onEndEdit.AddListener(text =>
            {
                var hex = text.Trim().ToUpperInvariant();
                if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
                if (hex.Length != 6 || !ColorUtility.TryParseHtmlString("#" + hex, out var color))
                {
                    field.SetTextWithoutNotify("#" + value);
                    Notify(L("请输入六位十六进制颜色，例如 #6BE1DF", "Use a six-digit color such as #6BE1DF"), true);
                    return;
                }
                field.SetTextWithoutNotify("#" + hex);
                if (hex == value) return;
                swatch.GetComponent<Image>().color = color;
                assign(value = hex);
                Commit(false);
            });
        }

        void SkinPanel(RectTransform list)
        {
            var ui = P.ui;
            float y = 0;
            const int left = 12, width = 236;
            var previewButton = Btn(list, L("外观预览", "Preview style"), left, y, 190, 39, () => StageSample(Focused), "play");
            previewButton.name = "Skin.Preview";
            BindTip(previewButton, L("游戏界面", "Game UI"),
                L("对话框与选项共用全项目设置。尺寸按 1920 × 1080 换算，颜色使用六位十六进制值。",
                    "All scenes use this style. Sizes are relative to 1920 × 1080. Enter six hex digits for each color."), "skin");
            BindTip(Btn(list, "", 209, y, 39, 39, () =>
                Confirm(L("重置游戏界面", "Reset game UI"),
                    L("恢复默认图片、颜色、尺寸及背景过渡？导入的图片仍保留在资产库中。", "Reset artwork, colors, sizes and background fades? Imported images stay in your library."),
                    () => { P.ui = new DialogueSkin(); Commit(); }), "undo"), L("恢复默认", "Restore defaults"), "", "undo");
            y += 50;
            void Heading(string text)
            {
                Box(list, left, y, width, 1, Line);
                Label(list, text, left, y + 5, width, 34, 15, White, true);
                y += 41;
            }
            void ImageField(string label, string key, string id, Action<string> assign)
            {
                ImageSlot(list, left, y, width, label, id, assign, "Skin." + key, L("默认外观", "Default style"),
                    L("恢复默认", "Use default"));
                y += 74;
            }
            void Pixels(string label, string key, int value, int min, int max, Action<int> assign)
            {
                var caption = Label(list, label, left, y, 114, 34, 14, Muted);
                BindTip(caption.rectTransform, label, L($"设计基准为 1920 × 1080。可输入 {min} 至 {max}。", $"Based on 1920 × 1080. Enter {min} to {max}."), "skin");
                BoundedInput(list, "Skin." + key, value, min, max, left + 117, y, 119, assign);
                y += 42;
            }
            void Ink(string label, string key, string value, Action<string> assign)
            {
                ColorField(list, y, label, "Skin." + key, value, assign);
                y += 42;
            }
            Heading(L("对话框", "Dialogue box"));
            ImageField(L("对话框底图", "Dialogue art"), "Dialog", ui.dialogAssetId, id => ui.dialogAssetId = id);
            Pixels(L("高度   px", "Height   px"), "Height", ui.dialogHeight, 160, 540, v => ui.dialogHeight = v);
            Pixels(L("字号   px", "Font size   px"), "FontSize", ui.fontSize, 12, 72, v => ui.fontSize = v);
            Ink(L("角色名", "Speaker"), "SpeakerColor", ui.speakerColor, v => ui.speakerColor = v);
            Ink(L("台词", "Dialogue"), "TextColor", ui.textColor, v => ui.textColor = v);
            y += 8;
            Heading(L("选项", "Choices"));
            Label(list, L("选项节点标题", "Choice title"), left, y, 119, 36, 14, Muted);
            var titleToggle = Btn(list, ui.showChoiceTitle ? L("显示","Show") : L("隐藏","Hide"),
                left + 120, y, 116, 36, () => { ui.showChoiceTitle = !ui.showChoiceTitle; Commit(); },
                ui.showChoiceTitle ? "check" : null);
            titleToggle.name = "Skin.ChoiceTitle";
            BindTip(titleToggle, L("显示选项节点标题","Show choice titles"),
                L("控制选项上方的节点名称。可在单个选择分支的节点信息中覆盖。","Each choice can override this default in Node info."), "nodeChoice");
            y += 44;
            ImageField(L("选项底图", "Choice art"), "Option", ui.optionAssetId, id => ui.optionAssetId = id);
            ImageField(L("选项悬停", "Hover art"), "Hover", ui.optionHoverAssetId, id => ui.optionHoverAssetId = id);
            Pixels(L("宽度   px", "Width   px"), "OptionWidth", ui.optionWidth, 280, 1680, v => ui.optionWidth = v);
            Pixels(L("字号   px", "Font size   px"), "OptionSize", ui.optionFontSize, 12, 60, v => ui.optionFontSize = v);
            Ink(L("选项文字", "Choice text"), "OptionColor", ui.optionColor, v => ui.optionColor = v);
            y += 8;
            Heading(L("默认背景过渡", "Background fades"));
            void Duration(string label, string key, int value, Action<int> assign)
            {
                var caption = Label(list, label, left, y, 114, 34, 14, Muted);
                BindTip(caption.rectTransform, label,
                    L("新图淡入，旧图淡出。0 表示立即切换，可在「设置背景」指令中单独调整。",
                        "New images fade in as old ones fade out. Use 0 for a cut. Override these times in Set background."), "cmdSetScene");
                BoundedInput(list, "Skin." + key, value, 0, SceneFade.MaxMs, left + 117, y, 119, assign);
                y += 42;
            }
            Duration(L("淡入   ms", "Fade in   ms"), "FadeIn", ui.sceneFadeInMs, v => ui.sceneFadeInMs = v);
            Duration(L("淡出   ms", "Fade out   ms"), "FadeOut", ui.sceneFadeOutMs, v => ui.sceneFadeOutMs = v);
            SetHeight(list, y + 10);
        }

        enum SampleMotion { Still, Command, Enter, Exit }

        // Rehearse only the visual settings local to this block. Never run its commands.
        void StageSample(Node block, Step until = null)
        {
            string scene = "", previous = "";
            Step cast = null, precedingCast = null;
            string lastFocus = "";
            if (block?.type == "Block")
            {
                foreach (var item in block.steps)
                {
                    if (item.op == "SetScene") { previous = scene; scene = item.assetId; }
                    if (item.op == "SetCast")
                    {
                        precedingCast = cast;
                        cast = item;
                        if (item != until) lastFocus = "";
                    }
                    if (item.op == "Say")
                    {
                        var focus = string.IsNullOrWhiteSpace(item.focus)
                            ? (cast?.followSpeaker == true ? item.speaker : "") : item.focus;
                        lastFocus = cast?.cast?.Any(a => a.state != "Hidden" && a.name == focus) == true ? focus : "";
                    }
                    if (item == until) break;
                }
            }
            bool actionPreview = until?.op == "AnimatePortrait";
            if (actionPreview)
            {
                cast = AnimationRows(block, until).FirstOrDefault(row =>
                    row.cast.Any(a => a.state != "Hidden" && a.name == until.actorName));
                if (cast == null)
                {
                    Notify(L("找不到该角色的可见立绘。", "No visible portrait matches this character."), true);
                    return;
                }
            }
            var names = cast?.cast?.Where(a => a.state != "Hidden").Select(a => a.name).ToList();
            bool showCast = names?.Count > 0;
            bool clearing = !showCast && until?.op == "SetCast" && precedingCast?.cast?.Any(a => a.state != "Hidden") == true;
            int selectedName = actionPreview ? names.IndexOf(until.actorName) : -1;
            var panel = Dialog(actionPreview ? ActionCaption(until.animation) : L("外观预览", "Style preview"), 1200, 798);
            var stage = Box(panel, 24, 65, 1152, 648, "111111", null, true);
            var footer = RectAt(panel, "Stage controls", 24, 732, 1152, 42);
            int mode = until == null ? 1 : 0;
            int generation = 0;
            CastMotion visibleRow = null;
            async UniTask Animate(DialogueStage render, int stamp)
            {
                while (render.Playing)
                {
                    await UniTask.NextFrame();
                    if (!stage || !stage.gameObject.activeInHierarchy || stamp != generation) return;
                    render.TickScene(Time.unscaledDeltaTime);
                }
            }
            void Draw(SampleMotion replay = SampleMotion.Still)
            {
                ++generation;
                Clear(stage);
                Clear(footer);
                var render = new DialogueStage(stage, P.ui, LoadImage, font);
                var focus = selectedName >= 0 ? names[selectedName] : "";
                CastMotion motion = null;
                SceneFade fade = null;
                Step displayed = cast;
                if (replay == SampleMotion.Command && actionPreview)
                {
                    motion = new CastMotion(cast);
                    // A return preset needs a visible starting pose in the isolated demonstration.
                    if (until.animation is "Stand" or "Restore")
                        motion.Play(new Step { actorName = until.actorName, animation = until.animation == "Stand" ? "Fall" : "LeanLeft" });
                    motion.Play(until);
                }
                else if (replay == SampleMotion.Command && until?.op == "SetScene")
                {
                    fade = new SceneFade(previous);
                    fade.Change(until, P.ui);
                }
                else if (replay == SampleMotion.Command && until?.op == "SetCast")
                {
                    motion = new CastMotion(precedingCast);
                    motion.Change(cast, lastFocus);
                }
                else if (replay == SampleMotion.Enter)
                {
                    motion = new CastMotion();
                    motion.Change(cast);
                }
                else if (replay == SampleMotion.Exit)
                {
                    motion = new CastMotion(cast);
                    motion.Change(null, focus);
                    displayed = null;
                }
                else motion = visibleRow;
                motion ??= new CastMotion(displayed);
                visibleRow = displayed == null ? null : motion;
                render.DrawScene(scene, displayed, focus, fade, motion);
                if (render.Playing) Animate(render, generation).Forget();
                if (mode == 1)
                {
                    render.Speak(focus.Length == 0 ? L("守塔人", "Keeper") : focus,
                        L("雾里传来一声汽笛。该点灯了。", "A ship sounds its horn in the fog. Time to light the lamp."), null);
                }
                if (mode == 2)
                {
                    render.Options(P.ui.showChoiceTitle ? L("点灯吗？", "Light the lamp?") : "", new[]
                    {
                        new Option { id = "light", text = L("点灯", "Light it") },
                        new Option { id = "wait", text = L("等待", "Wait") }
                    }, 0, null);
                }
                var labels = new[] { L("场景", "Scene"), L("对话框", "Dialogue"), L("选项", "Choices") };
                for (int i = 0; i < labels.Length; i++)
                {
                    int index = i;
                    var button = Btn(footer, labels[i], i * 132, 0, 124, 42,
                        () => { mode = index; Draw(); }, null, mode == i ? Accent : Tile);
                    button.name = "Sample.Mode." + index;
                }
                if (actionPreview)
                    Btn(footer, L("重播动画", "Replay action"), 396, 0, 158, 42,
                        () => Draw(SampleMotion.Command), "play").name = "Action.Replay";
                else if (until?.op == "SetScene" && previous != scene)
                    Btn(footer, L("重播过渡", "Replay fade"), 396, 0, 158, 42, () => Draw(SampleMotion.Command), "play").name = "Scene.Replay";
                else if (showCast)
                {
                    Btn(footer, L("预览入场", "Play entry"), 396, 0, 127, 42,
                        () => Draw(SampleMotion.Enter), "play").name = "Cast.Enter";
                    Btn(footer, L("预览退场", "Play exit"), 531, 0, 127, 42,
                        () => Draw(SampleMotion.Exit), "play").name = "Cast.Exit";
                }
                else if (clearing)
                    Btn(footer, L("重播退场", "Replay exit"), 396, 0, 158, 42,
                        () => Draw(SampleMotion.Command), "play").name = "Cast.Exit";
                if (showCast)
                {
                    Label(footer, L("突显预览", "Focus preview"), 683, 0, 116, 42, 14, Muted);
                    Btn(footer, "", 807, 0, 42, 42,
                        () => { selectedName = selectedName < 0 ? names.Count - 1 : selectedName - 1; Draw(); }, "back");
                    Label(footer, focus.Length == 0 ? L("按立绘状态", "As configured") : focus, 857, 0, 245, 42, 15, White, true, TextAnchor.MiddleCenter);
                    Btn(footer, "", 1110, 0, 42, 42,
                        () => { selectedName = selectedName + 1 >= names.Count ? -1 : selectedName + 1; Draw(); }, "next");
                }
            }
            Draw(SampleMotion.Command);
        }
    }
}
