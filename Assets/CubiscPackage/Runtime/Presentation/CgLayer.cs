using System;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    /// <summary>The CG sits above the cast and below sequences, video and dialogue.</summary>
    [AddComponentMenu("")]
    public sealed class CgLayer : MonoBehaviour
    {
        CgTransition state;
        Func<string, Texture2D> load;
        RawImage image;
        Material transition;
        string current;
        Vector4 effects;
        bool covered;
        public bool Playing => state.Playing;

        internal void Bind(RawImage surface, CgTransition cg, Func<string, Texture2D> resolve)
        {
            image = surface;
            state = cg;
            load = resolve;
            if (cg.Playing)
            {
                var shader = Resources.Load<Shader>("FilmWipe");
                if (shader && shader.isSupported)
                {
                    transition = new Material(shader);
                    transition.EnableKeyword("CUBISC_CG");
                    var from = load(cg.PreviousId);
                    var to = load(cg.AssetId);
                    image.texture = to ? to : from;
                    image.material = transition;
                    transition.SetTexture("_PreviousTex", from);
                    transition.SetVector("_FromCrop", Crop(from));
                    transition.SetVector("_ToCrop", Crop(to));
                    int mode = cg.Preset switch {
                        "Horizontal" => 2, "Vertical" => 6, "Black" => 7, "White" => 8,
                        _ => FilmTime.Effect(cg.Preset)
                    };
                    effects = new Vector4(mode, cg.Progress, from ? 1 : 0, to ? 1 : 0);
                    transition.SetVector("_Effects", effects);
                }
            }
            Sync(false);
        }

        Vector4 Crop(Texture2D texture)
        {
            var r = StageFraming.Crop(texture, image.rectTransform.rect.size);
            return new Vector4(r.x, r.y, r.width, r.height);
        }

        // While a sequence is showing this same image, keep the CG clock but hide its duplicate.
        internal void Sync(bool hidden)
        {
            covered = hidden;
            if (!state.Playing && transition)
            {
                image.material = null;
                Release();
            }
            if (!transition && current != state.AssetId)
            {
                current = state.AssetId;
                image.texture = load(current);
                if (image.texture) StageFraming.Extent(image, image.texture, image.rectTransform.rect.size, true);
            }
            image.enabled = !covered && image.texture;
        }

        internal void Tick(float seconds)
        {
            if (!state.Playing && !transition) return;
            state.Tick(seconds);
            if (!state.Playing) Sync(covered);
            else if (transition)
            {
                effects.y = state.Progress;
                transition.SetVector("_Effects", effects);
            }
        }

        void Release()
        {
            if (!transition) return;
            if (Application.isPlaying) Destroy(transition);
            else DestroyImmediate(transition);
            transition = null;
        }

        void OnDestroy() => Release();
    }
}
