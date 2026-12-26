using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Audio;
using Cubisc.Presentation;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        RectTransform releaseList;
        bool menuTab, menuMusicPreview;

        void ReleasePanel()
        {
            float oldY = releaseList ? releaseList.anchoredPosition.y : 0;
            void Tab(bool menu)
            {
                if (menuTab == menu) return;
                menuTab = menu;
                releaseList = null;
                LeftPanel();
            }
            Btn(sidebar, L("发行信息", "Game details"), 16, 62, 114, 36, () => Tab(false), null,
                menuTab ? Tile : Accent).name = "Release.DetailsTab";
            Btn(sidebar, L("主菜单", "Main menu"), 138, 62, 114, 36, () => Tab(true), null,
                menuTab ? Accent : Tile).name = "Release.MenuTab";
            var list = releaseList = Scroll(sidebar, 4, 111, 260, viewH - 180, out _);
            var r = P.release;
            float y = 0;
            const int x = 12, w = 236;
            void Title(string caption)
            {
                if (y > 0) { y += 8; Box(list, x, y, w, 1, Line); y += 9; }
                Label(list, caption, x, y, w, 34, 15, White, true);
                y += 39;
            }
            void FieldOf(string label, string key, string text, Action<string> set, string hint = "", bool multi = false)
            {
                Label(list, label, x, y, w, 26, 14, Muted);
                float height = multi ? 95 : 38;
                var field = Edit(list, text, x, y + 28, w, height, v =>
                {
                    set(v.Trim());
                    Commit(false);
                }, hint, multi);
                field.name = "Release." + key;
                field.characterLimit = multi ? 4096 : 192;
                y += height + 38;
            }
            void Art(string label, string key, string id, Action<string> assign)
            {
                ImageSlot(list, x, y, w, label, id, assign, "Release." + key,
                    L("默认外观", "Default"), L("恢复默认", "Use default"));
                y += 74;
            }

            if (!menuTab)
            {
                FieldOf(L("游戏名称", "Game title"), "Title", r.title, v => r.title = v, P.title);
                FieldOf(L("开发者", "Developer"), "Developer", r.developer, v => r.developer = v);
                FieldOf(L("发行商", "Publisher"), "Publisher", r.publisher, v => r.publisher = v);
                FieldOf(L("游戏简介", "Description"), "Description", r.description, v => r.description = v, "", true);
                Art(L("游戏封面", "Library cover"), "Cover", r.coverAssetId, id => r.coverAssetId = id);
                Art(L("游戏图标", "Game icon"), "Icon", r.iconAssetId, id => r.iconAssetId = id);
            }
            else
            {
                var fields = new List<(InputField field, Func<int> get)>();
                // Keep all five buttons on screen, including after editing the first row or gap.
                void FitMenu()
                {
                    int edge = (r.buttonWidth + 1) / 2;
                    r.buttonX = Mathf.Clamp(r.buttonX, edge, 1920 - edge);
                    r.buttonGap = Mathf.Min(r.buttonGap, (1080 - ReleaseInfo.ButtonCount * r.buttonHeight - r.buttonHeight % 2)
                        / (ReleaseInfo.ButtonCount - 1));
                    r.buttonY = Mathf.Clamp(r.buttonY, (r.buttonHeight + 1) / 2, r.MaxButtonY());
                    edge = (r.logoWidth + 1) / 2;
                    r.logoX = Mathf.Clamp(r.logoX, edge, 1920 - edge);
                    edge = (r.logoHeight + 1) / 2;
                    r.logoY = Mathf.Clamp(r.logoY, edge, 1080 - edge - r.TitleExtra());
                    foreach (var item in fields) item.field.SetTextWithoutNotify(item.get().ToString());
                }
                void NumberField(string label, string key, Func<int> get, int min, int max, Action<int> set)
                {
                    Label(list, label, x, y, 112, 34, 14, Muted);
                    var f = Edit(list, get().ToString(), 129, y, 119, 34);
                    f.name = "Release." + key;
                    f.contentType = InputField.ContentType.IntegerNumber;
                    fields.Add((f, get));
                    f.onEndEdit.AddListener(v =>
                    {
                        if (!int.TryParse(v, out int value) || value < min || value > max)
                        {
                            f.SetTextWithoutNotify(get().ToString());
                            Notify(L($"请输入 {min} 到 {max} 之间的整数", $"Enter a whole number from {min} to {max}"), true);
                            return;
                        }
                        set(value);
                        FitMenu();
                        Commit(false);
                    });
                    y += 42;
                }
                Art(L("主菜单背景", "Background"), "Background", r.backgroundAssetId, id => r.backgroundAssetId = id);
                Art(L("标志", "Logo"), "Logo", r.logoAssetId, id => { r.logoAssetId = id; FitMenu(); });
                var music = P.assets.Find(a => a.id == r.musicAssetId && a.kind == "audio");
                string caption = music != null ? AssetShortName(music) :
                    string.IsNullOrEmpty(r.musicAssetId) ? L("无", "None") : L("音乐已移除", "Missing music");
                Label(list, L("主菜单音乐", "Menu music"), x, y, w, 28, 14, Muted);
                Btn(list, caption, x, y + 29, w, 38, PickMenuMusic, "sound").name = "Release.Music";
                y += 75;
                Label(list, L("显示名称", "Show title"), x, y, 113, 36, 14, Muted);
                Btn(list, r.showTitle ? L("显示", "Show") : L("隐藏", "Hide"), 129, y, 119, 36, () =>
                {
                    r.showTitle = !r.showTitle;
                    FitMenu();
                    Commit();
                }, r.showTitle ? "check" : null).name = "Release.ShowTitle";
                y += 45;
                Title(L("标志与名称", "Logo and title"));
                NumberField(L("中心 X", "Center X"), "LogoX", () => r.logoX, 0, 1920, v => r.logoX = v);
                NumberField(L("中心 Y", "Center Y"), "LogoY", () => r.logoY, 0, 1080, v => r.logoY = v);
                NumberField(L("宽度", "Width"), "LogoWidth", () => r.logoWidth, 120, 1920, v => r.logoWidth = v);
                NumberField(L("高度", "Height"), "LogoHeight", () => r.logoHeight, 64, 800, v => r.logoHeight = v);
                Title(L("按钮布局", "Menu buttons"));
                Art(L("按钮底图", "Button art"), "Button", r.buttonAssetId, id => r.buttonAssetId = id);
                Art(L("悬停底图", "Hover art"), "ButtonHover", r.buttonHoverAssetId, id => r.buttonHoverAssetId = id);
                NumberField(L("中心 X", "Center X"), "ButtonX", () => r.buttonX, 0, 1920, v => r.buttonX = v);
                NumberField(L("首行中心 Y", "First center Y"), "ButtonY", () => r.buttonY, 0, 1080, v => r.buttonY = v);
                NumberField(L("宽度", "Width"), "ButtonWidth", () => r.buttonWidth, 160, 1600, v => r.buttonWidth = v);
                NumberField(L("高度", "Height"), "ButtonHeight", () => r.buttonHeight, 42, 144, v => r.buttonHeight = v);
                NumberField(L("行间距", "Gap"), "Gap", () => r.buttonGap, 0, 96, v => r.buttonGap = v);
                Title(L("颜色", "Colors"));
                ColorField(list, y, L("标题", "Title"), "Release.TitleColor", r.titleColor, v => r.titleColor = v); y += 42;
                ColorField(list, y, L("按钮文字", "Button text"), "Release.TextColor", r.textColor, v => r.textColor = v); y += 42;
                ColorField(list, y, L("按钮", "Button"), "Release.ButtonColor", r.buttonColor, v => r.buttonColor = v); y += 42;
                ColorField(list, y, L("悬停", "Hover"), "Release.HoverColor", r.hoverColor, v => r.hoverColor = v); y += 42;
                Label(list, L("布局基于 1920 × 1080，按钮底色仅在未指定底图时生效。",
                    "Layout uses 1920 × 1080. Button colors apply when no artwork is set."), x, y, w, 62, 13,
                    Muted, false, TextAnchor.MiddleLeft, true);
                y += 68;
                Btn(list, L("重置主菜单", "Reset main menu"), x, y, w, 38, () =>
                    Confirm(L("重置主菜单", "Reset main menu"), L("恢复默认菜单，保留游戏信息和已导入素材？",
                        "Restore the default menu and keep game details and imported files?"), () =>
                    {
                        P.release = new ReleaseInfo { title = r.title, developer = r.developer, publisher = r.publisher,
                            description = r.description, coverAssetId = r.coverAssetId, iconAssetId = r.iconAssetId };
                        Commit();
                    }), "undo");
                y += 45;
            }
            SetHeight(list, y + 4);
            list.anchoredPosition = new Vector2(0, Mathf.Clamp(oldY, 0, list.sizeDelta.y - (viewH - 180)));
            Box(sidebar, 16, viewH - 63, 236, 1, Line);
            Btn(sidebar, L("预览菜单", "Preview"), 16, viewH - 51, 114, 38, PreviewReleaseMenu, "play").name = "Release.Preview";
            Btn(sidebar, T("导出"), 138, viewH - 51, 114, 38, Export, "export", Accent).name = "Release.Export";
        }

        void PickMenuMusic()
        {
            void Set(string id) { P.release.musicAssetId = id; Commit(); }
            var choices = new List<(string, Action)>
            {
                (L("导入音乐", "Import music"), () => PickFile("*.ogg;*.wav;*.mp3", L("导入音乐", "Import music"),
                    path => ImportMedia(path, onSelected: item => P.release.musicAssetId = item.id).Forget())),
                (L("无音乐", "No music"), () => Set(""))
            };
            foreach (var item in P.assets.Where(m => m.kind == "audio"))
                choices.Add((AssetShortName(item), () => Set(item.id)));
            Menu(L("主菜单音乐", "Menu music"), choices);
        }

        void PreviewReleaseMenu()
        {
            FlushEdits();
            var d = Dialog(L("主菜单预览", "Main menu preview"), 1248, 793);
            var stage = RectAt(d, "Release.PreviewCanvas", 24, 63, 1920, 1080);
            stage.localScale = Vector3.one * (1200f / 1920f);
            ReleaseMenuView.Draw(stage, P, LoadImage, font, new[]
            {
                L("开始游戏", "New game"), L("继续游戏", "Continue"), L("读取存档", "Load game"),
                L("设置", "Settings"), L("返回游戏库", "Library")
            }, key =>
            {
                if (key == 0) Guard(() => Preview());
                else if (key == 4) Dismiss();
                else Notify(L("可在 Cubisc Player 中测试此功能。", "Test this action in Cubisc Player."));
            });
            Label(d, L("1920 × 1080   ·   按 Esc 返回", "1920 × 1080   ·   Esc to return"), 24, 745, 430, 38, 14, Muted);
            Btn(d, L("在 Player 中测试", "Test in Player"), 1022, 745, 202, 37, TestInPlayer, "play", Accent);
            if (!string.IsNullOrEmpty(P.release.musicAssetId)) PlayMenuMusic().Forget();
        }

        async UniTask PlayMenuMusic()
        {
            try
            {
                menuMusicPreview = true;
                var result = await sound.Play(AssetPath(P.release.musicAssetId), "Music", "Preempt", "Started");
                if (menuMusicPreview && (result == AudioResult.Failed || result == AudioResult.Busy))
                    Notify(sound.Status, true);
            }
            catch (Exception error) { if (this && menuMusicPreview) Notify(error.Message, true); }
        }
    }
}
