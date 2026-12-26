using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Cubisc.Presentation
{
    // One dynamic atlas per source font on a Canvas. Rebuilding the dialogue
    // does not evict previously seen glyphs or leave a font per visited line.
    [AddComponentMenu("")]
    public sealed class DialogueTypeface : MonoBehaviour
    {
        Font source;
        TMP_FontAsset face;

        static TMP_FontAsset Resolve(RectTransform rect, Font font)
        {
            var canvas = rect.GetComponentInParent<Canvas>();
            // Library clients keep the canvas between games, while each DialoguePlayer
            // may own a distinct dynamic source font. Dispose the matching atlas with it.
            var session = rect.GetComponentInParent<DialoguePlayer>();
            GameObject owner = session ? session.gameObject : canvas ? canvas.gameObject : rect.root.gameObject;
            foreach (var item in owner.GetComponents<DialogueTypeface>())
                if (item.source == font && item.face) return item.face;

            if (!TMP_Settings.LoadDefaultSettings())
                throw new System.InvalidOperationException("请先导入 TMP Essential Resources (Window > TextMeshPro)。");
            var created = TMP_FontAsset.CreateFontAsset(font, 64, 7, GlyphRenderMode.SDFAA, 2048, 2048);
            if (!created) return TMP_Settings.defaultFontAsset;
            var cache = owner.AddComponent<DialogueTypeface>();
            cache.hideFlags = HideFlags.HideAndDontSave;
            cache.source = font;
            cache.face = created;
            created.name = font.name + " Cubisc SDF";
            created.hideFlags = HideFlags.DontSave;
            created.material.hideFlags = HideFlags.DontSave;
            return created;
        }

        public static TextMeshProUGUI Body(RectTransform rect, Font font, string value, float size, Color color)
        {
            var asset = Resolve(rect, font);
            var line = rect.gameObject.AddComponent<TextMeshProUGUI>();
            line.raycastTarget = false;
            line.font = asset;
            line.fontSize = size;
            line.enableAutoSizing = false;
            line.richText = true;
            line.parseCtrlCharacters = false;
            line.textWrappingMode = TextWrappingModes.Normal;
            line.overflowMode = TextOverflowModes.Overflow;
            line.alignment = TextAlignmentOptions.TopLeft;
            line.color = color;
            line.text = value ?? "";
            return line;
        }

        static void Release(Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void OnDestroy()
        {
            if (!face) return;
            foreach (var texture in face.atlasTextures) Release(texture);
            Release(face.material);
            Release(face);
        }
    }
}
