using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    /// <summary>Soft edges for top-anchored lists. Only covers an edge if more rows lie beyond it.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ScrollFeather : MaskableGraphic
    {
        ScrollRect scroll;
        public bool Top { get; private set; }
        public bool Bottom { get; private set; }

        public static ScrollFeather Attach(ScrollRect scroll, Color background)
        {
            var viewport = scroll.viewport;
            var rect = new GameObject("Scroll feather", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = viewport.gameObject.layer;
            rect.SetParent(viewport, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var graphic = rect.gameObject.AddComponent<ScrollFeather>();
            graphic.raycastTarget = false;
            graphic.color = background;
            graphic.scroll = scroll;
            return graphic;
        }

        void LateUpdate()
        {
            if (!scroll || !scroll.content) return;
            float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
            float offset = scroll.content.anchoredPosition.y;
            bool top = overflow > .5f && offset > .5f;
            bool bottom = overflow > .5f && overflow - offset > .5f;
            if (top == Top && bottom == Bottom) return;
            Top = top;
            Bottom = bottom;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float depth = Mathf.Min(22, rect.height * .1f);
            var clear = color;
            clear.a = 0;
            if (Top) Strip(mesh, rect, rect.yMax - depth, rect.yMax, clear, color);
            if (Bottom) Strip(mesh, rect, rect.yMin, rect.yMin + depth, color, clear);
        }

        static void Strip(VertexHelper mesh, Rect rect, float low, float high, Color32 a, Color32 b)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector2(rect.xMin, low), a, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, high), b, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, high), b, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, low), a, Vector2.zero);
            mesh.AddTriangle(i, i+1, i+2);
            mesh.AddTriangle(i, i+2, i+3);
        }
    }
}
