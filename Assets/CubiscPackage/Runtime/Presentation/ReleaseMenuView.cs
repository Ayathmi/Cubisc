using System;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Cubisc.Presentation.DialogueControls;

namespace Cubisc.Presentation
{
    /// <summary>Player's main menu and its Studio preview share a single 1920 x 1080 layout.</summary>
    public static class ReleaseMenuView
    {
        static Color Ink(string rgb) => ColorUtility.TryParseHtmlString("#" + rgb, out var c) ? c : Color.white;
        static Sprite rounded;

        /// <param name="parent">A 1920 x 1080 design surface. The caller scales and positions it.</param>
        /// <param name="captions">Start, continue, load, settings and library in that order.</param>
        public static Button[] Draw(RectTransform parent, StoryProject project, Func<string, Texture2D> loadImage,
            Font font, string[] captions, Action<int> onClick, bool canContinue = true)
        {
            if (captions == null || captions.Length != ReleaseInfo.ButtonCount)
                throw new ArgumentException("Expected five menu captions", nameof(captions));
            ReleaseInfo menu = project.release;
            Texture2D Texture(string id) => string.IsNullOrEmpty(id) ? null : loadImage(id);
            var backdrop = Rect(parent, "ReleaseMenu.Backdrop", 0, 0, 1920, 1080);
            Fill(backdrop, new Color32(23, 25, 29, 255)).raycastTarget = false;
            var background = Texture(menu.backgroundAssetId);
            if (background)
            {
                var photo = Rect(backdrop, "Background", 0, 0, 1920, 1080).gameObject.AddComponent<RawImage>();
                photo.texture = background;
                photo.raycastTarget = false;
                StageFraming.Extent(photo, background, backdrop.sizeDelta, true);
            }
            var logo = Texture(menu.logoAssetId);
            if (logo)
            {
                var art = Rect(parent, "ReleaseMenu.Logo", 0, 0, 1, 1).gameObject.AddComponent<RawImage>();
                art.texture = logo;
                art.raycastTarget = false;
                var size = StageFraming.Extent(art, logo, new Vector2(menu.logoWidth, menu.logoHeight), false);
                art.rectTransform.sizeDelta = size;
                art.rectTransform.anchoredPosition = new Vector2(menu.logoX - size.x * .5f, -menu.logoY + size.y * .5f);
            }
            void Caption(RectTransform rect, string value, int size, string color)
            {
                var text = Label(rect, font, value, size, Ink(color));
                text.fontStyle = FontStyle.Bold;
                text.resizeTextMaxSize = size;
                text.resizeTextMinSize = 12;
                text.resizeTextForBestFit = true;
            }
            if (menu.showTitle)
            {
                float y = menu.logoY + (logo ? menu.logoHeight * .5f + 56 : 0);
                Caption(Rect(parent, "ReleaseMenu.Title", menu.logoX - menu.logoWidth * .5f, y - 48,
                    menu.logoWidth, 96), menu.DisplayTitle(project), 64, menu.titleColor);
            }

            if (!rounded)
            {
                var mask = Resources.Load<Texture2D>("CubiscRounded");
                if (mask) rounded = Sprite.Create(mask, new Rect(0, 0, mask.width, mask.height), Vector2.one * .5f,
                    100, 0, SpriteMeshType.FullRect, Vector4.one * 15);
            }
            var idle = Texture(menu.buttonAssetId);
            var hover = Texture(menu.buttonHoverAssetId);
            var buttons = new Button[captions.Length];
            float w = menu.buttonWidth, h = menu.buttonHeight;
            for (int i = 0; i < buttons.Length; ++i)
            {
                int key = i;
                var slot = Rect(parent, "ReleaseMenu." + i, menu.buttonX - w * .5f,
                    menu.buttonY + i * (h + menu.buttonGap) - h * .5f, w, h);
                var face = Fill(slot, idle ? Color.clear : Ink(menu.buttonColor));
                face.sprite = rounded;
                face.type = Image.Type.Sliced;
                var button = buttons[i] = slot.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.transition = Selectable.Transition.None;
                button.interactable = i != 1 || canContinue;
                if (!button.interactable) slot.gameObject.AddComponent<CanvasGroup>().alpha = .44f;
                button.onClick.AddListener(() => onClick?.Invoke(key));
                RawImage picture = null;
                if (idle || hover)
                {
                    picture = Rect(slot, "Art", 0, 0, w, h).gameObject.AddComponent<RawImage>();
                    picture.texture = idle;
                    picture.raycastTarget = false;
                    picture.enabled = idle;
                }
                if (button.interactable)
                {
                    var triggers = slot.gameObject.AddComponent<EventTrigger>();
                    void Bind(EventTriggerType type, bool over)
                    {
                        var entry = new EventTrigger.Entry { eventID = type };
                        entry.callback.AddListener(_ =>
                        {
                            var art = over && hover ? hover : idle;
                            if (picture)
                            {
                                picture.texture = art;
                                picture.enabled = art;
                                picture.color = over && !hover ? new Color(.86f, .86f, .86f) : Color.white;
                            }
                            face.color = art ? Color.clear : Ink(over ? menu.hoverColor : menu.buttonColor);
                        });
                        triggers.triggers.Add(entry);
                    }
                    Bind(EventTriggerType.PointerEnter, true);
                    Bind(EventTriggerType.PointerExit, false);
                }
                Caption(Rect(slot, "Caption", 8, 0, w - 16, h), captions[i], 30, menu.textColor);
            }
            return buttons;
        }
    }
}
