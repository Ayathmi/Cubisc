using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cubisc.Motion
{
    /// <summary>Value handle. A stale copy cannot affect a reused slot.</summary>
    public readonly struct TweenHandle
    {
        readonly TweenPool pool;
        readonly int index;
        readonly ulong ticket;

        internal TweenHandle(TweenPool pool, int index, ulong ticket)
        {
            this.pool = pool;
            this.index = index;
            this.ticket = ticket;
        }

        public bool IsActive => pool != null && pool.Slots[index].Ticket == ticket;
        public bool IsPaused => IsActive && pool.Slots[index].Paused;
        public float Elapsed => IsActive ? (float)pool.Slots[index].Clock : 0;

        public TweenHandle Delay(float seconds)
        {
            if (IsActive) pool.Slots[index].Delay = TweenPool.Nonnegative(seconds);
            return this;
        }

        /// <param name="count">Total passes, including the first. Use -1 for repeat forever.</param>
        /// <param name="yoyo">Play alternate passes backwards.</param>
        public TweenHandle Loops(int count, bool yoyo = false)
        {
            if (count < -1 || count == 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (IsActive)
            {
                pool.Slots[index].Passes = count;
                pool.Slots[index].Yoyo = yoyo;
            }
            return this;
        }

        public TweenHandle Scaled(bool useScaledTime = true)
        {
            if (IsActive) pool.Slots[index].Scaled = useScaledTime;
            return this;
        }

        public TweenHandle Speed(float multiplier)
        {
            if (IsActive) pool.Slots[index].Speed = TweenPool.Nonnegative(multiplier);
            return this;
        }

        public TweenHandle OnComplete(Action callback)
        {
            if (IsActive) pool.Slots[index].Completion = callback;
            return this;
        }

        public TweenHandle Pause()
        {
            if (IsActive) pool.Slots[index].Paused = true;
            return this;
        }

        public TweenHandle Resume()
        {
            if (IsActive) pool.Slots[index].Paused = false;
            return this;
        }

        /// <summary>Time includes the initial delay. Seeking never consumes the completion callback.</summary>
        public TweenHandle Seek(float seconds)
        {
            if (IsActive) pool.Seek(index, TweenPool.Nonnegative(seconds));
            return this;
        }

        public void Kill() { if (IsActive) pool.Release(index); }
        public void Complete() { if (IsActive) pool.Finish(index); }
    }

    internal enum Channel : byte
    {
        Scalar, Vector, Timer,
        Move, Size, Pivot, AnchorMin, AnchorMax, LocalPosition, WorldPosition, Scale, Rotate,
        GroupAlpha, Color, Alpha, Fill, Slider, Scroll,
        Face, Outline, OutlineWidth, Glow, FontSize, CharacterSpacing, WordSpacing,
        LineSpacing, ParagraphSpacing, Margin, Visible, Reveal, Counter, Number,
        GlyphMove, GlyphRotate, GlyphScale, GlyphTint, GlyphAlpha, GlyphShear
    }

    /// <summary>
    /// Fixed capacity, single-threaded clock. A slot is borrowed for one tween, including
    /// its delay and loops. Scheduling during a callback defers the first tick to the next frame.
    /// </summary>
    public sealed partial class TweenPool
    {
        internal struct Slot
        {
            internal ulong Ticket;
            internal Object Target;
            internal Channel Channel;
            internal Ease Ease;
            internal Vector4 From, To;
            internal Action<float> Write;
            internal Action<Vector4> WriteVector;
            internal Action Completion;
            internal string Format;
            internal double Clock;
            internal float Duration, Delay, Speed;
            internal bool Scaled, Paused, Yoyo, Writing;
            internal int Passes, Glyph;
            internal int StartNumber, EndNumber;
        }

        internal readonly Slot[] Slots;
        readonly int[] free;
        int high;
        ulong nextTicket;
        bool ticking;
        public int Count { get; private set; }
        public int Capacity => Slots.Length;
        public int Available => Capacity - Count;

        public TweenPool(int capacity = 1024)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            Slots = new Slot[capacity];
            free = new int[capacity];
            for (int i = 0; i < capacity; i++) free[i] = i;
        }

        internal static float Nonnegative(float n)
        {
            if (n < 0 || float.IsNaN(n) || float.IsInfinity(n))
                throw new ArgumentOutOfRangeException(nameof(n), "Expected a finite, non-negative number.");
            return n;
        }

        static bool Conflicts(Channel a, Channel b)
        {
            if (a == b) return true;
            if ((a == Channel.Alpha || a == Channel.Color) && (b == Channel.Alpha || b == Channel.Color)) return true;
            if (a == Channel.LocalPosition || a == Channel.WorldPosition || a == Channel.Move)
                return b == Channel.LocalPosition || b == Channel.WorldPosition || b == Channel.Move;
            if (a == Channel.Counter || a == Channel.Number || a == Channel.Reveal)
                return b == Channel.Counter || b == Channel.Number || b == Channel.Reveal || b == Channel.Visible;
            return a == Channel.Visible && b == Channel.Reveal;
        }

        internal TweenHandle Start(Slot item)
        {
            Nonnegative(item.Duration);
            if (item.Channel > Channel.Timer)
            {
                for (int i = 0; i < high; ++i)
                {
                    ref var old = ref Slots[i];
                    if (old.Ticket != 0 && ReferenceEquals(old.Target, item.Target)
                        && old.Glyph == item.Glyph && Conflicts(old.Channel, item.Channel))
                        Release(i);
                }
            }
            if (Count == Capacity)
                throw new InvalidOperationException("Tween capacity reached. Reserve more slots before playback.");
            int id = free[Count++];
            if (id >= high) high = id + 1;
            item.Ticket = ++nextTicket;
            item.Speed = 1;
            item.Passes = 1;
            Slots[id] = item;
            return new TweenHandle(this, id, item.Ticket);
        }

        public TweenHandle To(float from, float to, float seconds, Action<float> write,
            Ease ease = Ease.OutCubic, Object owner = null)
        {
            if (write == null) throw new ArgumentNullException(nameof(write));
            return Start(new Slot
            {
                Channel = Channel.Scalar, Duration = seconds, Ease = ease, Target = owner,
                Write = write, From = new Vector4(from, 0), To = new Vector4(to, 0)
            });
        }

        public TweenHandle To(Vector4 from, Vector4 to, float seconds, Action<Vector4> write,
            Ease ease = Ease.OutCubic, Object owner = null)
        {
            if (write == null) throw new ArgumentNullException(nameof(write));
            return Start(new Slot
            {
                Channel = Channel.Vector, Duration = seconds, Ease = ease, Target = owner,
                WriteVector = write, From = from, To = to
            });
        }

        public TweenHandle Timer(float seconds, Action callback, Object owner = null)
            => Start(new Slot
            {
                Channel = Channel.Timer, Duration = seconds,
                Completion = callback ?? throw new ArgumentNullException(nameof(callback)), Target = owner
            });

        internal void Release(int id)
        {
            Slots[id] = default;
            free[--Count] = id;
            while (high > 0 && Slots[high - 1].Ticket == 0) high--;
        }

        public void KillAll()
        {
            for (int i = high - 1; i >= 0; i--) if (Slots[i].Ticket != 0) Release(i);
        }

        public void Kill(Object owner)
        {
            if (ReferenceEquals(owner, null)) return;
            for (int i = high - 1; i >= 0; i--)
            {
                ref var s = ref Slots[i];
                if (s.Ticket == 0) continue;
                if (ReferenceEquals(s.Target, owner)
                    || (s.Target is TweenGlyphs g && ReferenceEquals(g.Text, owner))
                    || (owner is GameObject go && s.Target is Component c && c && ReferenceEquals(c.gameObject, go)))
                    Release(i);
            }
        }

        static bool Expired(in Slot s)
            => !ReferenceEquals(s.Target, null) && !s.Target;

        // Compute directly from elapsed time. A long frame costs one evaluation,
        // even when it crosses many loop boundaries.
        static float Progress(in Slot s, bool finish)
        {
            double phase = s.Duration > 0 ? (s.Clock - s.Delay) / s.Duration : 0;
            if (finish || s.Duration == 0 || (s.Passes >= 0 && phase >= s.Passes))
                return s.Yoyo && s.Passes > 0 && (s.Passes & 1) == 0 ? 0 : 1;
            if (phase <= 0) return 0;
            double pass = Math.Floor(phase);
            float fraction = (float)(phase - pass);
            return Easing.Sample(s.Ease, s.Yoyo && pass % 2 >= 1 ? 1 - fraction : fraction);
        }

        void Sample(int id, bool complete)
        {
            ref var slot = ref Slots[id];
            ulong ticket = slot.Ticket;
            if (slot.Writing) return;
            slot.Writing = true;
            // The setter may replace or cancel its own tween.
            try
            {
                float t = Progress(in slot, complete);
                if (slot.Channel == Channel.Scalar)
                    slot.Write(t == 1 ? slot.To.x : slot.From.x + (slot.To.x - slot.From.x) * t);
                else if (slot.Channel == Channel.Vector)
                    slot.WriteVector(t == 1 ? slot.To : Vector4.LerpUnclamped(slot.From, slot.To, t));
                else if (slot.Channel != Channel.Timer) WriteProperty(in slot, t);
            }
            catch
            {
                if (slot.Ticket == ticket) Release(id);
                throw;
            }
            if (slot.Ticket != ticket) return;
            slot.Writing = false;
            if (!complete) return;
            var callback = slot.Completion;
            Release(id);
            callback?.Invoke();
        }

        internal void Seek(int id, float seconds)
        {
            if (Expired(in Slots[id])) { Release(id); return; }
            Slots[id].Clock = seconds;
            Sample(id, false);
        }

        internal void Finish(int id)
        {
            if (Expired(in Slots[id])) { Release(id); return; }
            Sample(id, true);
        }

        public void Tick(float seconds) => Tick(seconds, seconds);

        public void Tick(float scaledDelta, float unscaledDelta)
        {
            Nonnegative(scaledDelta);
            Nonnegative(unscaledDelta);
            if (ticking) throw new InvalidOperationException("Nested tween updates are not supported.");
            ticking = true;
            try
            {
                ulong lastTicket = nextTicket;
                for (int i = 0; i < high; ++i)
                {
                    ref var s = ref Slots[i];
                    if (s.Ticket == 0 || s.Ticket > lastTicket) continue;
                    if (Expired(in s)) { Release(i); continue; }
                    if (s.Paused) continue;
                    s.Clock += (double)(s.Scaled ? scaledDelta : unscaledDelta) * s.Speed;
                    if (s.Clock < s.Delay) continue;
                    Sample(i, s.Duration == 0 || (s.Passes > 0 && s.Clock - s.Delay >= (double)s.Duration * s.Passes));
                }
            }
            finally { ticking = false; }
        }
    }
}
