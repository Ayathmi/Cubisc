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

        public void DrawScene(StoryRunner run) => DrawScene(run.SceneAssetId, run.Cast, run.Focus, run.Scene);

        /// <summary>Advance only the background images, without rebuilding dialogue or portraits.</summary>
        public void TickScene(float deltaSeconds)
        {
            if (fade == null) return;
            fade.Tick(deltaSeconds);
            ApplyFade();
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

        public void DrawScene(string sceneAssetId, Step cast, string focus, SceneFade transition = null)
        {
            fade = transition?.Playing == true ? transition : null;
            incoming = null;
            outgoing = null;
            var background = TextureFor(sceneAssetId);
            if (!background && fade == null && (cast?.cast == null || cast.cast.Count == 0)) return;
            float w = Width, h = Height;
            var scene = RectAt(parent, "Scene", 0, 0, w, h);
            scene.gameObject.AddComponent<RectMask2D>();
            RawImage Cover(Texture2D texture, string name)
            {
                if (!texture) return null;
                // Crop the longer dimension about the centre; never squash a backdrop.
                var image = Paint(RectAt(scene, name, 0, 0, w, h), texture, Color.black);
                float ratio = (w / h) / ((float)texture.width / texture.height);
                float u = Mathf.Min(1, ratio), v = Mathf.Min(1, 1 / ratio);
                image.uvRect = new Rect((1 - u) * .5f, (1 - v) * .5f, u, v);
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
            if (cast?.cast == null || cast.cast.Count == 0) return;

            var visible = new List<(Portrait actor, Texture2D image)>(cast.cast.Count);
            bool solo = false;
            foreach (var actor in cast.cast)
            {
                if (actor == null || actor.state == "Hidden") continue;
                var texture = TextureFor(actor.assetId);
                if (!texture) continue;
                visible.Add((actor, texture));
                if (!string.IsNullOrEmpty(focus) && actor.name == focus) solo = true;
            }
            int n = visible.Count;
            if (n == 0) return;

            // Visible actors share the available width. Negative spacing increases
            // overlap. Keep the centre points in order even for very crowded rows.
            float pitch = n == 1 ? 0 : Mathf.Clamp(w / n + cast.spacing * (w / 1920f),
                .05f * w / n, .94f * w / (n - 1));
            for (int layer = 0; layer < 2; ++layer)
            {
                for (int i = 0; i < n; ++i)
                {
                    var (actor, texture) = visible[i];
                    bool lit = solo ? actor.name == focus : actor.state != "Inactive";
                    if (lit != (layer == 1)) continue;
                    float height = h * actor.height / 100f;
                    float width = height * texture.width / texture.height;
                    var rect = RectAt(scene, "Portrait." + actor.name, 0, 0, width, height);
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
                    rect.anchoredPosition = new Vector2((i - (n - 1) * .5f) * pitch, lit ? 0 : -.035f * h);
                    var image = Paint(rect, texture, Color.white);
                    if (!lit) image.color = new Color(.56f, .56f, .56f, 1);
                }
            }
        }

        public void Speak(string speaker, string text, Action advance)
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
            if (!string.IsNullOrEmpty(speaker))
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
            var line = Label(content, text, size, Ink(skin.textColor), TextAnchor.UpperLeft);
            line.lineSpacing = 1.15f;
            content.sizeDelta = new Vector2(bodyWidth, Mathf.Max(bodyHeight, line.preferredHeight + 4));
            Scroll(lines, content, size * 2);
            if (!texture && advance != null)
            {
                var next = RectAt(box, "Continue", width - side * .65f, height - pad - 10 * u, 9 * u, 9 * u);
                next.localRotation = Quaternion.Euler(0, 0, 45);
                Paint(next, null, accent);
            }
        }

        public void Options(StoryRunner run, Action<string, long> choose) =>
            Options(run.FormatText(run.Current.title), run.Options, run.Visit, choose, run.FormatText);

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
            float heading = string.IsNullOrEmpty(title) ? 0 : Mathf.Min(.18f * h, 2.6f * size);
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
