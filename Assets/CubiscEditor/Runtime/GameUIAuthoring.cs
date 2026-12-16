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
                Label(list, label, left, y, 90, 34, 14, Muted);
                var swatch = Box(list, left + 93, y + 9, 16, 16, value);
                var field = Edit(list, "#" + value, left + 117, y, 119, 34);
                field.name = "Skin." + key;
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

        // Rehearse only the visual settings local to this block. Never run its commands.
        void StageSample(Node block, Step until = null)
        {
            string scene = "", previous = "";
            Step cast = null;
            if (block?.type == "Block")
            {
                foreach (var item in block.steps)
                {
                    if (item.op == "SetScene") { previous = scene; scene = item.assetId; }
                    if (item.op == "SetCast") cast = item;
                    if (item == until) break;
                }
            }
            var names = cast?.cast?.Where(a => a.state != "Hidden").Select(a => a.name).ToList();
            int selectedName = -1;
            var panel = Dialog(L("外观预览", "Style preview"), 1200, 798);
            var stage = Box(panel, 24, 65, 1152, 648, "111111", null, true);
            var footer = RectAt(panel, "Stage controls", 24, 732, 1152, 42);
            int mode = until == null ? 1 : 0;
            int generation = 0;
            async UniTask Animate(DialogueStage render, SceneFade fade, int stamp)
            {
                while (fade.Playing)
                {
                    await UniTask.NextFrame();
                    if (!stage || !stage.gameObject.activeInHierarchy || stamp != generation) return;
                    render.TickScene(Time.unscaledDeltaTime);
                }
            }
            void Draw(bool replay = false)
            {
                ++generation;
                Clear(stage);
                Clear(footer);
                var render = new DialogueStage(stage, P.ui, LoadImage, font);
                var focus = selectedName >= 0 ? names[selectedName] : "";
                if (replay && until?.op == "SetScene")
                {
                    var fade = new SceneFade(previous);
                    fade.Change(until, P.ui);
                    render.DrawScene(scene, cast, focus, fade);
                    Animate(render, fade, generation).Forget();
                }
                else render.DrawScene(scene, cast, focus);
                if (mode == 1)
                {
                    render.Speak(focus.Length == 0 ? L("守塔人", "Keeper") : focus,
                        L("雾里传来一声汽笛。该点灯了。", "A ship sounds its horn in the fog. Time to light the lamp."), null);
                }
                if (mode == 2)
                {
                    render.Options(L("点灯吗？", "Light the lamp?"), new[]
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
                if (until?.op == "SetScene" && previous != scene)
                    Btn(footer, L("重播过渡", "Replay fade"), 396, 0, 158, 42, () => Draw(true), "play").name = "Scene.Replay";
                if (names?.Count > 0)
                {
                    Label(footer, L("突显预览", "Focus preview"), 683, 0, 116, 42, 14, Muted);
                    Btn(footer, "", 807, 0, 42, 42,
                        () => { selectedName = selectedName < 0 ? names.Count - 1 : selectedName - 1; Draw(); }, "back");
                    Label(footer, focus.Length == 0 ? L("按立绘状态", "As configured") : focus, 857, 0, 245, 42, 15, White, true, TextAnchor.MiddleCenter);
                    Btn(footer, "", 1110, 0, 42, 42,
                        () => { selectedName = selectedName + 1 >= names.Count ? -1 : selectedName + 1; Draw(); }, "next");
                }
            }
            Draw(true);
        }
    }
}
