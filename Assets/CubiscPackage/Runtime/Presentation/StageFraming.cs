using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    public static class StageFraming
    {
        // A still fills the stage, centred without distortion. Movies retain the whole frame.
        public static Vector2 Extent(RawImage image, Texture texture, Vector2 stage, bool cover)
        {
            if (!texture || stage.x <= 0 || stage.y <= 0) return Vector2.zero;
            if (!cover)
            {
                image.uvRect = new Rect(0, 0, 1, 1);
                return new Vector2(texture.width, texture.height) *
                    Mathf.Min(stage.x / texture.width, stage.y / texture.height);
            }
            image.uvRect = Crop(texture, stage);
            return stage;
        }

        internal static Rect Crop(Texture texture, Vector2 stage)
        {
            if (!texture || stage.x <= 0 || stage.y <= 0) return new Rect(0, 0, 1, 1);
            float ratio = (stage.x / stage.y) / ((float)texture.width / texture.height);
            float u = Mathf.Min(1, ratio), v = Mathf.Min(1, 1 / ratio);
            return new Rect((1 - u) * .5f, (1 - v) * .5f, u, v);
        }
    }
}
