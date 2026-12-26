using System;
using System.Collections.Generic;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    /// <summary>
    /// Shared UGUI presentation for the game and Studio. Each call appends a layer
    /// to the host's stage. The host clears those children on redraw and retains
    /// ownership of its font and textures. Render again when the stage changes size.
    /// </summary>
    public sealed class DialogueStage
    {
        readonly RectTransform parent;
        readonly DialogueSkin skin;
        readonly Func<string, Texture2D> load;
        readonly Font font;
        SceneFade fade;
        RawImage incoming;
        RawImage[] outgoing;
        CastMotion portraits;
        List<(CastMotion.Item item, RawImage image, string asset)> moving;
        CgLayer cg;
        public RawImage CgImage { get; private set; }
        public bool Playing => fade != null || portraits != null || (cg && cg.Playing);
        float Width => Mathf.Max(1, parent.rect.width);
        float Height => Mathf.Max(1, parent.rect.height);
        float Unit => Mathf.Min(Width / 1920f, Height / 1080f);

        public DialogueStage(RectTransform parent, DialogueSkin skin, Func<string, Texture2D> load, Font font)
        {
            if (!parent) throw new ArgumentNullException(nameof(parent));
            if (!font) throw new ArgumentNullException(nameof(font));
            this.parent = parent;
            this.skin = skin ?? new DialogueSkin();
            this.load = load;
            this.font = font;
        }

        Texture2D TextureFor(string id) => string.IsNullOrEmpty(id) ? null : load?.Invoke(id);

        static Color Ink(string hex) =>
            ColorUtility.TryParseHtmlString("#" + hex, out var color) ? color : Color.white;

        static RectTransform RectAt(RectTransform host, string name, float x, float y, float w, float h)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = host.gameObject.layer;
            rect.SetParent(host, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.sizeDelta = new Vector2(Mathf.Max(1, w), Mathf.Max(1, h));
            rect.anchoredPosition = new Vector2(x, -y);
            return rect;
        }

        static RawImage Paint(RectTransform rect, Texture2D texture, Color fallback, bool input = false)
        {
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = texture ? Color.white : fallback;
            image.raycastTarget = input;
            return image;
        }

        Text Label(RectTransform rect, string value, int size, Color color, TextAnchor alignment)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.font = font;
            text.fontSize = size;
            text.supportRichText = false;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.color = color;
            text.text = value ?? "";
            return text;
        }

        static void FitHeading(Text text)
        {
            text.fontStyle = FontStyle.Bold;
            text.resizeTextMinSize = Mathf.Max(6, text.fontSize / 2);
            text.resizeTextMaxSize = text.fontSize;
            text.resizeTextForBestFit = true;
        }

        static void Scroll(RectTransform viewport, RectTransform content, float sensitivity)
        {
            Paint(viewport, null, Color.clear, true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroller = viewport.gameObject.AddComponent<ScrollRect>();
            scroller.viewport = viewport;
            scroller.content = content;
            scroller.horizontal = false;
            scroller.vertical = true;
            scroller.scrollSensitivity = sensitivity;
            scroller.movementType = ScrollRect.MovementType.Clamped;
        }

        public void DrawScene(StoryRunner run)
        {
            DrawScene(run.SceneAssetId, run.Cast, run.Focus, run.Scene, run.Portraits);
            CgImage = Paint(RectAt(parent, "CG", 0, 0, Width, Height), null, Color.white);
            cg = CgImage.gameObject.AddComponent<CgLayer>();
            cg.Bind(CgImage, run.Cg, TextureFor);
        }

        public void SyncCg(bool hidden)
        {
            if (cg) cg.Sync(hidden);
        }

        /// <summary>Advance background, CG and portrait transitions without rebuilding any UI.</summary>
        public void TickScene(float deltaSeconds)
        {
            if (cg) cg.Tick(deltaSeconds);
            if (fade != null)
            {
                fade.Tick(deltaSeconds);
                ApplyFade();
            }
            if (portraits == null) return;
            portraits.Tick(deltaSeconds);
            float w = Width, h = Height;
            // A completed departure can have left Items already. Keep its original
            // binding until we paint the last frame, even when several actors leave.
            for (int i = (moving?.Count ?? 0) - 1; i >= 0; --i)
            {
                var (item, image, asset) = moving[i];
                if (image)
                {
                    if (item.ImageId != asset)
                    {
                        var texture = TextureFor(item.ImageId);
                        if (texture)
                        {
                            image.texture = texture;
                            float height = image.rectTransform.sizeDelta.y;
                            image.rectTransform.sizeDelta = new Vector2(height * texture.width / texture.height, height);
                        }
                        moving[i] = (item, image, item.ImageId);
                    }
                    ApplyPose(item, image, w, h);
                }
                if (!item.Playing) moving.RemoveAt(i);
            }
            if (!portraits.Playing) portraits = null;
        }

        static void ApplyPose(CastMotion.Item item, RawImage image, float w, float h)
        {
            if (item.Exiting && !item.Playing)
            {
                image.enabled = false;
                image.texture = null;
                return;
            }
            var rect = image.rectTransform;
            float drop = (1 - item.Activation) * .035f * h;
            // As the artwork falls around the feet, raise the pivot so the body
            // stays on the stage rather than rotating through the floor.
            float fallen = Mathf.InverseLerp(13, 88, Mathf.Abs(item.Angle));
            float floor = Mathf.Min(rect.sizeDelta.x * .5f, .32f * h) * fallen;
            rect.anchoredPosition = new Vector2(item.X * w / 1920, (item.Y + item.Lift) * h / 1080 - drop + floor);
            rect.localRotation = Quaternion.Euler(0, 0, item.Angle);
            rect.localScale = new Vector3(item.ScaleX, 1, 1);
            float tint = Mathf.Lerp(.56f, 1, item.Activation);
            image.color = new Color(tint, tint, tint, item.Opacity);
        }

        void ApplyFade()
        {
            if (fade == null) return;
            float remaining = 1 - fade.Opacity;
            if (incoming) incoming.color = new Color(1, 1, 1, fade.Opacity);
            // RawImage blends source-over. Compensate for the layers above so an
            // equal-duration dissolve does not dip to black at the midpoint.
            for (int i = (outgoing?.Length ?? 0) - 1; i >= 0; --i)
            {
                var image = outgoing[i];
                if (!image) continue;
                float weight = i < fade.SourceCount ? fade.SourceWeight(i) : 0;
                image.enabled = weight > 0 && remaining > 0;
                if (image.enabled) image.color = new Color(1, 1, 1, Mathf.Clamp01(weight / remaining));
                else image.texture = null;
                remaining -= weight;
            }
            if (fade.SourceCount == 0) outgoing = null;
            if (!fade.Playing) fade = null;
        }

        public void DrawScene(string sceneAssetId, Step cast, string focus, SceneFade transition = null,
                              CastMotion portraits = null)
        {
            fade = transition?.Playing == true ? transition : null;
            moving?.Clear();
            incoming = null;
            outgoing = null;
            var background = TextureFor(sceneAssetId);
            portraits ??= new CastMotion(cast);
            portraits.SetFocus(focus);
            this.portraits = portraits.Playing ? portraits : null;
            var actors = portraits.Items;
            if (!background && fade == null && actors.Count == 0) return;
            float w = Width, h = Height;
            var scene = RectAt(parent, "Scene", 0, 0, w, h);
            scene.gameObject.AddComponent<RectMask2D>();
            RawImage Cover(Texture2D texture, string name)
            {
                if (!texture) return null;
                // Crop the longer dimension about the centre; never squash a backdrop.
                var image = Paint(RectAt(scene, name, 0, 0, w, h), texture, Color.black);
                StageFraming.Extent(image, texture, new Vector2(w,h), true);
                return image;
            }
            if (fade?.SourceCount > 0)
            {
                outgoing = new RawImage[fade.SourceCount];
                for (int i = 0; i < outgoing.Length; ++i)
                    outgoing[i] = Cover(TextureFor(fade.SourceId(i)), "Previous." + i);
            }
            incoming = Cover(background, "Background");
            ApplyFade();
            if (actors.Count == 0) return;
            bool solo = false;
            if (!string.IsNullOrWhiteSpace(focus))
                for (int i = 0; i < actors.Count; ++i)
                    if (!actors[i].Exiting && actors[i].Actor.name == focus) { solo = true; break; }

            // Departures retain the previous row's focus. New dialogue only
            // changes the tint and baseline of the current cast.
            for (int layer = 0; layer < 2; ++layer)
            {
                for (int i = 0; i < actors.Count; ++i)
                {
                    var item = actors[i];
                    var actor = item.Actor;
                    bool lit = item.Exiting ? item.ExitLit : solo ? actor.name == focus : actor.state != "Inactive";
                    if (lit != (layer == 1)) continue;
                    var texture = TextureFor(item.ImageId);
                    if (!texture) continue;
                    float height = h * actor.height / 100f;
                    float width = height * texture.width / texture.height;
                    var rect = RectAt(scene, "Portrait." + actor.name, 0, 0, width, height);
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
                    var image = Paint(rect, texture, Color.white);
                    ApplyPose(item, image, w, h);
                    if (item.Playing)
                    {
                        moving ??= new List<(CastMotion.Item, RawImage, string)>();
                        moving.Add((item, image, item.ImageId));
                    }
                }
            }
        }

        TMPro.TextMeshProUGUI speech;
        float printed;
        public int CharacterCount { get; private set; }
        public bool Typing => speech && speech.maxVisibleCharacters < CharacterCount;
        public int VisibleCharacters => speech ? speech.maxVisibleCharacters : 0;
        public void ResumeText(int visible)
        {
            if (!speech) return;
            printed = Mathf.Clamp(visible, 0, CharacterCount);
            speech.maxVisibleCharacters = (int)printed;
        }
        public void TickText(float seconds, bool skip, float charactersPerSecond = 36)
        {
            if (!Typing) return;
            if (skip || charactersPerSecond <= 0) { FinishTyping(); return; }
            printed += Mathf.Max(0, seconds) * charactersPerSecond;
            speech.maxVisibleCharacters = Mathf.Min((int)printed, CharacterCount);
        }

        public bool FinishTyping()
        {
            if (!Typing) return false;
            speech.maxVisibleCharacters = CharacterCount;
            return true;
        }

        public void Speak(string speaker, string text, Action advance, int visible = 0)
        {
            float w = Width, h = Height, u = Unit;
            int size = Mathf.Max(11, Mathf.RoundToInt(skin.fontSize * u));
            float margin = .045f * w, width = w - 2 * margin;
            float height = Mathf.Min(.7f * h, Mathf.Max(skin.dialogHeight * u, 3.2f * size));
            float side = Mathf.Min(46 * u, .06f * width);
            float pad = Mathf.Min(26 * u, .12f * height);
            var box = RectAt(parent, "Dialogue", margin, h - height - .04f * h, width, height);
            var texture = TextureFor(skin.dialogAssetId);
            var image = Paint(box, texture, new Color32(19, 20, 23, 237), true);
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => advance?.Invoke());

            float y = pad;
            Color accent = Ink(skin.speakerColor);
            if (!string.IsNullOrWhiteSpace(speaker))
            {
                int nameSize = Mathf.Max(10, Mathf.RoundToInt(size * .88f));
                float heading = Mathf.Min(nameSize * 1.6f, height * .39f);
                float indent = texture ? 0 : 18 * u;
                if (!texture)
                    Paint(RectAt(box, "Accent", side, y + .22f * heading, 4 * u, .56f * heading), null, accent);
                var name = Label(RectAt(box, "Speaker", side + indent, y, width - 2 * side - indent, heading),
                    speaker, nameSize, accent, TextAnchor.MiddleLeft);
                FitHeading(name);
                y += heading + .35f * pad;
            }

            float bodyWidth = width - 2 * side, bodyHeight = height - y - pad;
            var lines = RectAt(box, "Lines", side, y, bodyWidth, bodyHeight);
            var content = RectAt(lines, "Speech", 0, 0, bodyWidth, bodyHeight);
            speech = DialogueTypeface.Body(content, font, text, size, Ink(skin.textColor));
            content.sizeDelta = new Vector2(bodyWidth, Mathf.Max(bodyHeight, speech.preferredHeight + 4));
            // TMP resolves rich tags and Unicode code points before the visibility limit.
            // Layout is fixed to the whole sentence to prevent wrapping as it prints.
            speech.ForceMeshUpdate(true);
            CharacterCount = speech.textInfo.characterCount;
            printed = advance == null ? CharacterCount : Mathf.Clamp(visible, 0, CharacterCount);
            speech.maxVisibleCharacters = (int)printed;
            Scroll(lines, content, size * 2);
            if (!texture && advance != null)
            {
                var next = RectAt(box, "Continue", width - side * .65f, height - pad - 10 * u, 9 * u, 9 * u);
                next.localRotation = Quaternion.Euler(0, 0, 45);
                Paint(next, null, accent);
            }
        }

        public void Options(StoryRunner run, Action<string, long> choose) =>
            Options(skin.ShowsTitle(run.Current) ? run.FormatText(run.Current.title) : "",
                run.Options, run.Visit, choose, run.FormatText);

        public void Options(string title, IReadOnlyList<Option> items, long visit, Action<string, long> choose,
                            Func<string, string> format = null)
        {
            if (items == null || items.Count == 0) return;
            float w = Width, h = Height, u = Unit;
            float width = Mathf.Min(.91f * w, Mathf.Max(160, skin.optionWidth * u));
            int size = Mathf.Max(11, Mathf.RoundToInt(skin.optionFontSize * u));
            float gap = Mathf.Max(4, 16 * u);
            var normal = TextureFor(skin.optionAssetId);
            var hover = TextureFor(skin.optionHoverAssetId);
            var choices = RectAt(parent, "Choices", 0, 0, w, h);
            Paint(choices, null, new Color32(9, 11, 15, 108), true);
            float heading = string.IsNullOrWhiteSpace(title) ? 0 : Mathf.Min(.18f * h, 2.6f * size);
            var viewport = RectAt(choices, "Options", 0, 0, width, h);
            var list = RectAt(viewport, "List", 0, 0, width, h);
            float total = 0;
            var color = Ink(skin.optionColor);
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                if (i != 0) total += gap;
                var row = RectAt(list, "Option." + item.id, 0, total, width, 1);
                float inset = Mathf.Min(width * .13f, 1.8f * size);
                var label = RectAt(row, "Caption", inset, 0, width - 2 * inset, 1);
                var caption = Label(label, format == null ? item.text : format(item.text), size, color, TextAnchor.MiddleCenter);
                float height = Mathf.Max(86 * u, caption.preferredHeight + 1.25f * size);
                row.sizeDelta = new Vector2(width, height);
                label.sizeDelta = new Vector2(width - 2 * inset, height);
                total += height;
                var face = Paint(row, normal, ChoiceButton.Rest, true);
                var button = row.gameObject.AddComponent<ChoiceButton>();
                button.Setup(face, normal, hover);
                button.onClick.AddListener(() => choose?.Invoke(item.id, visit));
            }
            float shown = Mathf.Min(total, .86f * h - heading);
            float top = (h - heading - shown) * .5f;
            if (heading > 0)
            {
                var plate = RectAt(choices, "Question background", (w-width)*.5f, top-gap*.5f, width, heading);
                Paint(plate, null, new Color32(22,22,22,227));
                var question = RectAt(choices, "Question", (w-width)*.5f+size, top-gap*.5f, width-2*size, heading);
                FitHeading(Label(question, title, Mathf.RoundToInt(size * 1.1f), Color.white, TextAnchor.MiddleCenter));
            }
            viewport.anchoredPosition = new Vector2((w - width) * .5f, -top - heading);
            viewport.sizeDelta = new Vector2(width, shown);
            list.sizeDelta = new Vector2(width, total);
            Scroll(viewport, list, size * 3);
        }
    }

    // RawImage can display the host's cached textures directly. Intercept the
    // button state change without wrapping the textures in runtime Sprites.
    sealed class ChoiceButton : Button
    {
        internal static readonly Color32 Rest = new Color32(33, 35, 39, 243);
        RawImage face;
        Texture2D normal, hover;

        internal void Setup(RawImage image, Texture2D up, Texture2D over)
        {
            face = image;
            normal = up;
            hover = over;
            targetGraphic = image;
            navigation = new Navigation { mode = Navigation.Mode.None };
            DoStateTransition(currentSelectionState, true);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (!face) return;
            bool active = state == SelectionState.Highlighted || state == SelectionState.Selected ||
                          state == SelectionState.Pressed;
            face.texture = active && hover ? hover : normal;
            if (face.texture)
                face.color = active && !hover ? new Color(.82f, .91f, 1) : Color.white;
            else
                face.color = active ? new Color32(64, 68, 74, 255) : Rest;
        }
    }
}
