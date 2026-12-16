using System;
using TMPro;
using UnityEngine;

namespace Cubisc.Motion.Tests
{
    public static class MotionChecks
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Cubisc Motion: " + reason);
        }

        static void Near(float value, float expected, string reason)
            => Check(Math.Abs(value - expected) < .0001f, reason);

        public static string Run()
        {
            Clock();
            Lifetime();
            Glyphs();
            long bytes = Measure();
            Check(bytes == 0, "managed allocation detected during fixed-pool scheduling and playback: " + bytes);
            return $"Cubisc Motion PASS | 31 curves, loops, seek, callback safety, TMP geometry. 100000 schedules + 200000 ticks: {bytes} bytes.";
        }

#if UNITY_EDITOR
        // Inactive text avoids loading TMP Essentials or touching the user's font assets.
        // This checks real component setters independently of the geometry test above.
        public static string RunUi()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode for this check.");
            var root = UnityEditor.EditorUtility.CreateGameObjectWithHideFlags("Cubisc Motion check",
                HideFlags.HideAndDontSave, typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                root.SetActive(false);
                var rect = (RectTransform)root.transform;
                var group = root.GetComponent<CanvasGroup>();
                var label = root.AddComponent<TextMeshProUGUI>();
                label.fontSize = 12;
                var first = Tween.Move(rect, new Vector2(20, 40), 1, Ease.Linear).Seek(.5f);
                Near(rect.anchoredPosition.x, 10, "position");
                var second = Tween.Move(rect, new Vector2(60, 0), 1);
                Check(!first.IsActive && second.IsActive, "automatic replacement");
                first.Complete();
                Near(rect.anchoredPosition.x, 10, "replaced property");
                Tween.Fade(label, 0, 1, Ease.Linear).Seek(.5f);
                Near(label.alpha, .5f, "TMP alpha");
                Tween.FontSize(label, 18, 1, Ease.Linear).Seek(.5f);
                Near(label.fontSize, 15, "TMP font size");
                Tween.CharacterSpacing(label, 5, .1f).Complete();
                Near(label.characterSpacing, 5, "TMP spacing");
                Tween.Kill(root);
                Check(!second.IsActive, "game object cancellation");
                void Cycle(int n)
                {
                    for (int i = 0; i < n; i++)
                    {
                        float target = i % 2;
                        Tween.Move(rect, new Vector2(10 * target, 0), .5f).Complete();
                        Tween.Fade(group, target, .5f).Complete();
                        Tween.Fade(label, target, .5f).Complete();
                        Tween.FontSize(label, 12 + target, .5f).Complete();
                    }
                }
                Cycle(128);
                long before = GC.GetAllocatedBytesForCurrentThread();
                Cycle(2500);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Near(group.alpha, 1, "canvas group");
                Near(label.alpha, 1, "TMP last value");
                return $"Cubisc UI Motion PASS | replacement and release, 10000 inactive RectTransform/CanvasGroup/TMP property writes: {bytes} bytes.";
            }
            finally
            {
                Tween.Kill(root);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
#endif

        static void Clock()
        {
            for (int i = 0; i <= (int)Ease.InOutBounce; ++i)
            {
                var ease = (Ease)i;
                Near(Easing.Sample(ease, 0), 0, "start");
                Near(Easing.Sample(ease, 1), 1, "end");
                for (int j = 0; j <= 128; ++j)
                    Check(Math.Abs(Easing.Sample(ease, j / 128f)) < 2, "invalid sample");
            }

            var clock = new TweenPool(2);
            float value = -2;
            int done = 0;
            var h = clock.To(0, 100, 1, v => value = v, Ease.Linear)
                .Delay(.5f).Scaled().Loops(4, true).OnComplete(() => done++);
            clock.Tick(.25f, 1);
            Near(value, -2, "delay");
            h.Pause();
            clock.Tick(9);
            Check(h.IsPaused, "pause");
            Near(value, -2, "pause value");
            h.Resume().Speed(2);
            clock.Tick(.25f);
            Near(value, 25, "timescale");
            h.Seek(1.75f);
            Near(value, 75, "backwards seek");
            h.Seek(100);
            Check(done == 0 && h.IsActive, "seek must not complete");
            h.Seek(.5f);
            clock.Tick(10);
            Near(value, 0, "long-frame yoyo finish");
            Check(done == 1 && !h.IsActive && clock.Count == 0, "complete exactly once");

            var loop = clock.To(0, 1, .5f, n => value = n, Ease.Linear).Loops(-1, true);
            clock.Tick(0, 1000.75f);
            Near(value, .5f, "unscaled loop");
            loop.Kill();
            var zero = clock.To(1, 2, 0, n => value = n).OnComplete(() => done++);
            clock.Tick(0);
            Check(done == 2 && value == 2 && !zero.IsActive, "instant complete");
        }

        static void Lifetime()
        {
            var pool = new TweenPool(1);
            int calls = 0;
            TweenHandle fresh = default;
            var old = pool.Timer(0, () => fresh = pool.Timer(.25f, () => calls++));
            pool.Tick(1);
            Check(calls == 0 && fresh.IsActive && !old.IsActive, "callbacks cannot advance their new tween on the same tick");
            old.Kill();
            old.Complete();
            Check(fresh.IsActive, "stale handle reuse");
            fresh.Complete();
            fresh.Complete();
            Check(calls == 1 && pool.Available == 1, "release before callbacks");

            TweenHandle kill = default;
            kill = pool.To(1, 2, 1, v => kill.Kill()).OnComplete(() => calls++);
            pool.Tick(2);
            Check(calls == 1 && pool.Available == 1, "kill from setter");

            var throwing = pool.To(0, 1, 1, v => throw new FormatException());
            try { pool.Tick(1); }
            catch (FormatException) { }
            Check(!throwing.IsActive && pool.Count == 0, "throwing setter cannot leak");

            pool.Timer(1, () => calls++);
            bool full = false;
            try { pool.Timer(1, () => calls++); }
            catch (InvalidOperationException) { full = true; }
            Check(full && pool.Count == 1, "no implicit growth");
            pool.KillAll();
            Check(pool.Count == 0 && calls == 1, "pool reset");
        }

        static void Glyphs()
        {
            var info = new TMP_TextInfo { characterCount = 2, meshInfo = new TMP_MeshInfo[2] };
            info.characterInfo[1] = new TMP_CharacterInfo { materialReferenceIndex = 1, vertexIndex = 4, isVisible = true };
            var xyz = info.meshInfo[1].vertices = new Vector3[8];
            var colors = info.meshInfo[1].colors32 = new Color32[8];
            xyz[4] = new Vector3(-1, -1);
            xyz[5] = new Vector3(-1, 1);
            xyz[6] = new Vector3(1, 1);
            xyz[7] = new Vector3(1, -1);
            colors[4] = new Color32(255, 64, 96, 200);
            var pose = GlyphPose.Identity;
            pose.Alpha = .5f;
            pose.Offset = new Vector3(3, 4);
            pose.Scale = new Vector3(2, 2, 1);
            var q = new GlyphQuad();
            q.Capture(info, 1);
            q.Apply(info, in pose);
            q.Apply(info, in pose);
            Near(xyz[4].x, 1, "glyph x");
            Near(xyz[4].y, 2, "glyph y");
            Near(xyz[6].x, 5, "glyph scale");
            Check(colors[4].a == 100 && colors[4].g == 64 && colors[0].a == 0, "per material and vertex colors");
            pose.Euler.z = 90;
            q.Apply(info, in pose);
            Near(xyz[4].x, 5, "rotate from original geometry");
            Near(xyz[4].y, 2, "rotation center");
            q.Capture(info, 0);
            q.Apply(info, in pose);
            Near(xyz[4].x, 5, "skip whitespace");
        }

        sealed class Sink
        {
            internal float Value;
            internal int Calls;
            internal void Scalar(float value) => Value = value;
            internal void Vector(Vector4 value) => Value = value.x;
            internal void Done() => Calls++;
        }

        static long Measure()
        {
            var pool = new TweenPool(32);
            var sink = new Sink();
            Action<float> scalar = sink.Scalar;
            Action<Vector4> vector = sink.Vector;
            Action done = sink.Done;
            void Play(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    var ease = (Ease)(i % 31);
                    pool.To(1, 5, .5f, scalar, ease).OnComplete(done);
                    pool.To(Vector4.zero, Vector4.one, .25f, vector, ease).Loops(2, true).OnComplete(done);
                    pool.Tick(.125f);
                    pool.Tick(.125f);
                    pool.Tick(.125f);
                    pool.Tick(.125f);
                }
            }
            Play(512);
            sink.Calls = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            Play(50000);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(pool.Count == 0 && sink.Calls == 100000, "all callbacks ran");
            return bytes;
        }
    }
}
