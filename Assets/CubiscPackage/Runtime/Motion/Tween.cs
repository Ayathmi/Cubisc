using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Tint = UnityEngine.Color;

namespace Cubisc.Motion
{
    /// <summary>Shared UI clock. All public operations are main-thread only.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class Tween
    {
        static TweenPool pool;
        static TweenDriver driver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            pool?.KillAll();
            pool = null;
            driver = null;
        }

        /// <summary>Call before starting animations to choose the shared capacity.</summary>
        public static void Prepare(int capacity = 1024)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (pool != null && pool.Capacity < capacity && pool.Count != 0)
                throw new InvalidOperationException("Wait for active tweens to stop before resizing.");
            if (pool == null || pool.Capacity < capacity) pool = new TweenPool(capacity);
            if (!driver && Application.isPlaying)
            {
                var root = new GameObject("Cubisc Motion") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(root);
                driver = root.AddComponent<TweenDriver>();
            }
        }

        public static TweenPool Shared
        {
            get
            {
                if (pool == null || (!driver && Application.isPlaying)) Prepare(pool?.Capacity ?? 1024);
                return pool;
            }
        }

        internal static void Drive(TweenDriver caller)
        {
            if (caller == driver && pool != null && pool.Count > 0)
                pool.Tick(Time.deltaTime, Time.unscaledDeltaTime);
        }

        internal static void Detach(TweenDriver caller)
        {
            if (ReferenceEquals(caller, driver)) Reset();
        }

        public static void Kill(Object owner) => pool?.Kill(owner);
        public static void KillAll() => pool?.KillAll();
        public static TweenHandle Timer(float seconds, Action callback, Object owner = null)
            => Shared.Timer(seconds, callback, owner);
        public static TweenHandle To(float from, float to, float seconds, Action<float> write,
            Ease ease = Ease.OutCubic, Object owner = null) => Shared.To(from, to, seconds, write, ease, owner);
        public static TweenHandle To(Vector4 from, Vector4 to, float seconds, Action<Vector4> write,
            Ease ease = Ease.OutCubic, Object owner = null) => Shared.To(from, to, seconds, write, ease, owner);

        internal static TweenHandle Property(Object target, Channel property, Vector4 from, Vector4 to,
            float seconds, Ease ease, int glyph = 0)
            => Shared.Start(new TweenPool.Slot
            {
                Target = target, Channel = property, From = from, To = to,
                Duration = seconds, Ease = ease, Glyph = glyph
            });

        static TweenHandle Scalar(Object target, Channel property, float from, float to, float seconds, Ease ease)
            => Property(target, property, new Vector4(from, 0), new Vector4(to, 0), seconds, ease);

        public static TweenHandle Move(RectTransform target, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Move, target.anchoredPosition, to, seconds, ease);

        public static TweenHandle Size(RectTransform target, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Size, target.sizeDelta, to, seconds, ease);

        public static TweenHandle Pivot(RectTransform target, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Pivot, target.pivot, to, seconds, ease);

        public static TweenHandle AnchorMin(RectTransform target, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.AnchorMin, target.anchorMin, to, seconds, ease);

        public static TweenHandle AnchorMax(RectTransform target, Vector2 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.AnchorMax, target.anchorMax, to, seconds, ease);

        public static TweenHandle LocalPosition(Transform target, Vector3 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.LocalPosition, target.localPosition, to, seconds, ease);

        public static TweenHandle Position(Transform target, Vector3 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.WorldPosition, target.position, to, seconds, ease);

        public static TweenHandle Scale(Transform target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scale(target, Vector3.one * to, seconds, ease);

        public static TweenHandle Scale(Transform target, Vector3 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Scale, target.localScale, to, seconds, ease);

        public static TweenHandle Rotate(Transform target, Vector3 to, float seconds, Ease ease = Ease.OutCubic)
        {
            var from = target.localEulerAngles;
            return Property(target, Channel.Rotate, from, from + new Vector3(
                Mathf.DeltaAngle(from.x, to.x), Mathf.DeltaAngle(from.y, to.y), Mathf.DeltaAngle(from.z, to.z)), seconds, ease);
        }

        public static TweenHandle RotateBy(Transform target, Vector3 degrees, float seconds, Ease ease = Ease.Linear)
            => Property(target, Channel.Rotate, target.localEulerAngles, target.localEulerAngles + degrees, seconds, ease);

        public static TweenHandle Fade(CanvasGroup target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.GroupAlpha, target.alpha, to, seconds, ease);

        public static TweenHandle Fade(Graphic target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.Alpha, target.color.a, to, seconds, ease);

        public static TweenHandle Color(Graphic target, Tint to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Color, target.color, to, seconds, ease);

        public static TweenHandle Fill(Image target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.Fill, target.fillAmount, to, seconds, ease);

        public static TweenHandle Value(Slider target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.Slider, target.value, to, seconds, ease);

        public static TweenHandle Scroll(ScrollRect target, Vector2 normalized, float seconds, Ease ease = Ease.OutCubic)
        {
            target.StopMovement();
            return Property(target, Channel.Scroll, target.normalizedPosition, normalized, seconds, ease);
        }
    }

    public sealed partial class TweenPool
    {
        void WriteProperty(in Slot slot, float t)
        {
            var value = t == 1 ? slot.To : Vector4.LerpUnclamped(slot.From, slot.To, t);
            var target = slot.Target;
            switch (slot.Channel)
            {
                case Channel.Move: ((RectTransform)target).anchoredPosition = value; break;
                case Channel.Size: ((RectTransform)target).sizeDelta = value; break;
                case Channel.Pivot: ((RectTransform)target).pivot = value; break;
                case Channel.AnchorMin: ((RectTransform)target).anchorMin = value; break;
                case Channel.AnchorMax: ((RectTransform)target).anchorMax = value; break;
                case Channel.LocalPosition: ((Transform)target).localPosition = value; break;
                case Channel.WorldPosition: ((Transform)target).position = value; break;
                case Channel.Scale: ((Transform)target).localScale = value; break;
                case Channel.Rotate: ((Transform)target).localEulerAngles = value; break;
                case Channel.GroupAlpha: ((CanvasGroup)target).alpha = Mathf.Clamp01(value.x); break;
                case Channel.Alpha:
                    var image = (Graphic)target;
                    var color = image.color;
                    color.a = Mathf.Clamp01(value.x);
                    image.color = color;
                    break;
                case Channel.Color: ((Graphic)target).color = value; break;
                case Channel.Fill: ((Image)target).fillAmount = value.x; break;
                case Channel.Slider: ((Slider)target).value = value.x; break;
                case Channel.Scroll: ((ScrollRect)target).normalizedPosition = value; break;
                default: WriteText(in slot, value, t); break;
            }
        }
    }
}
