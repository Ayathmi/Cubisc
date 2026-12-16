using System;
using TMPro;
using UnityEngine;
using Tint = UnityEngine.Color;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Cubisc.Motion.Tests")]

namespace Cubisc.Motion
{
    public struct GlyphPose
    {
        public Vector3 Offset, Euler, Scale;
        public Vector2 Shear;
        public Tint Tint;
        public float Alpha;

        public static GlyphPose Identity => new GlyphPose { Scale = Vector3.one, Tint = UnityEngine.Color.white, Alpha = 1 };
    }

    // The source is captured after TMP's color-space and fallback-material decisions.
    // Transforms never accumulate, even after repeated seeks and font atlas rebuilds.
    internal struct GlyphQuad
    {
        Vector3 a, b, c, d;
        Color32 ca, cb, cc, cd;
        int material, index;
        bool visible;

        public void Capture(TMP_TextInfo info, int i)
        {
            ref var ch = ref info.characterInfo[i];
            visible = ch.isVisible;
            if (!visible) return;
            material = ch.materialReferenceIndex;
            index = ch.vertexIndex;
            var mesh = info.meshInfo[material];
            var xyz = mesh.vertices;
            var rgba = mesh.colors32;
            a = xyz[index]; b = xyz[index + 1]; c = xyz[index + 2]; d = xyz[index + 3];
            ca = rgba[index]; cb = rgba[index + 1]; cc = rgba[index + 2]; cd = rgba[index + 3];
        }

        public void Apply(TMP_TextInfo info, in GlyphPose pose)
        {
            if (!visible) return;
            if ((uint)material >= info.meshInfo.Length) return;
            var mesh = info.meshInfo[material];
            var xyz = mesh.vertices;
            var rgba = mesh.colors32;
            if (xyz == null || rgba == null || index + 3 >= xyz.Length || index + 3 >= rgba.Length) return;
            var center = (a + c) * .5f;
            var target = center + pose.Offset;
            var rotation = pose.Euler.sqrMagnitude == 0 ? Quaternion.identity : ZxyRotation(pose.Euler);
            var xAxis = rotation * new Vector3(pose.Scale.x, pose.Shear.y * pose.Scale.x, 0);
            var yAxis = rotation * new Vector3(pose.Shear.x * pose.Scale.y, pose.Scale.y, 0);
            var zAxis = rotation * new Vector3(0, 0, pose.Scale.z);
            var tint = pose.Tint;
            tint.a *= Mathf.Clamp01(pose.Alpha);
            xyz[index] = Transform(a);
            xyz[index + 1] = Transform(b);
            xyz[index + 2] = Transform(c);
            xyz[index + 3] = Transform(d);
            rgba[index] = (Tint)ca * tint;
            rgba[index + 1] = (Tint)cb * tint;
            rgba[index + 2] = (Tint)cc * tint;
            rgba[index + 3] = (Tint)cd * tint;

            Vector3 Transform(Vector3 vertex)
            {
                var relative = vertex - center;
                return target + xAxis * relative.x + yAxis * relative.y + zAxis * relative.z;
            }
        }

        // Keep glyph evaluation independent of the native renderer. Unity's Euler convention is Z, X, Y.
        static Quaternion ZxyRotation(Vector3 degrees)
        {
            const double halfRadians = Math.PI / 360;
            double x = degrees.x * halfRadians, y = degrees.y * halfRadians, z = degrees.z * halfRadians;
            return new Quaternion(0, (float)Math.Sin(y), 0, (float)Math.Cos(y))
                * new Quaternion((float)Math.Sin(x), 0, 0, (float)Math.Cos(x))
                * new Quaternion(0, 0, (float)Math.Sin(z), (float)Math.Cos(z));
        }
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class TweenGlyphs : MonoBehaviour
    {
        GlyphPose[] poses;
        GlyphQuad[] quads;
        int captured;
        bool dirty;
        public TMP_Text Text { get; private set; }
        public int Capacity => poses?.Length ?? 0;
        public int CharacterCount => Text ? Text.textInfo.characterCount : 0;

        internal void Prepare(TMP_Text target, int size)
        {
            if (Text == target && size <= Capacity) return;
            if (Text != target)
            {
                if (Text) Text.OnPreRenderText -= Capture;
                Text = target;
                target.OnPreRenderText += Capture;
            }
            int previous = Capacity;
            if (size > previous)
            {
                Array.Resize(ref poses, size);
                Array.Resize(ref quads, size);
                for (int i = previous; i < size; ++i) poses[i] = GlyphPose.Identity;
            }
            target.ForceMeshUpdate(true);
        }

        void Capture(TMP_TextInfo info)
        {
            if (!isActiveAndEnabled) return;
            captured = Math.Min(Capacity, info.characterCount);
            for (int i = 0; i < captured; ++i)
            {
                quads[i].Capture(info, i);
                quads[i].Apply(info, in poses[i]);
            }
            dirty = false;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            if (!Text) { Tween.Kill(this); enabled = false; return; }
            if (!Text.isActiveAndEnabled || Text.havePropertiesChanged) return;
            if (Text.geometrySortingOrder != VertexSortingOrder.Normal || captured != Math.Min(Capacity, CharacterCount))
            {
                // TMP reverses the vertex order after OnPreRenderText. Re-apply before that step.
                Text.ForceMeshUpdate();
                return;
            }
            for (int i = 0; i < captured; i++) quads[i].Apply(Text.textInfo, in poses[i]);
            Text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
            dirty = false;
        }

        void OnEnable() { if (Text) Text.havePropertiesChanged = true; }
        void OnDisable() { if (Text) Text.havePropertiesChanged = true; }
        void OnDestroy()
        {
            Tween.Kill(this);
            if (Text) Text.OnPreRenderText -= Capture;
        }

        public GlyphPose this[int index]
        {
            get => poses[index];
            set { poses[index] = value; dirty = true; }
        }

        public void ResetAll()
        {
            Tween.Kill(this);
            for (int i = 0; i < Capacity; ++i) poses[i] = GlyphPose.Identity;
            dirty = true;
        }

        internal void Write(int index, Channel channel, Vector4 value)
        {
            ref var p = ref poses[index];
            switch (channel)
            {
                case Channel.GlyphMove: p.Offset = value; break;
                case Channel.GlyphRotate: p.Euler = value; break;
                case Channel.GlyphScale: p.Scale = value; break;
                case Channel.GlyphTint: p.Tint = value; break;
                case Channel.GlyphAlpha: p.Alpha = Mathf.Clamp01(value.x); break;
                case Channel.GlyphShear: p.Shear = value; break;
            }
            dirty = true;
        }

        public TweenHandle Move(int i, Vector3 offset, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphMove, poses[i].Offset, offset, seconds, ease, i);
        public TweenHandle Rotate(int i, Vector3 degrees, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphRotate, poses[i].Euler, degrees, seconds, ease, i);
        public TweenHandle Scale(int i, Vector3 to, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphScale, poses[i].Scale, to, seconds, ease, i);
        public TweenHandle Color(int i, Tint to, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphTint, poses[i].Tint, to, seconds, ease, i);
        public TweenHandle Fade(int i, float to, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphAlpha, new Vector4(poses[i].Alpha, 0), new Vector4(to, 0), seconds, ease, i);
        public TweenHandle Shear(int i, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Tween.Property(this, Channel.GlyphShear, poses[i].Shear, to, seconds, ease, i);
    }
}
