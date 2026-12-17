using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Cubisc.Audio.Tests
{
    public static class AudioChecks
    {
        sealed class Voice : IAudioVoice
        {
            public bool Stopped, Done, Disposed;
            public int Fade;
            public bool Poll(float deltaSeconds) => Done;
            public void Stop(int fadeMs) { Stopped = true; Fade = fadeMs; }
            public void Dispose() => Disposed = true;
        }

        sealed class LoadingVoice : IPlaybackVoice
        {
            public bool Started { get; private set; }
            public bool Paused, Stopped, Disposed, Fail;
            public int Polls;
            public bool Poll(float deltaSeconds)
            {
                if (Stopped) return true;
                if (Fail) throw new InvalidOperationException("decode error");
                Started = ++Polls >= 2;
                return false;
            }
            public void Pause(bool paused) => Paused = paused;
            public void Stop(int fadeMs) => Stopped = true;
            public void Dispose() => Disposed = true;
        }

        static void Require(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Audio scheduler: " + label);
        }

        static void Expect(UniTask<AudioResult> task, AudioResult result)
        {
            Require(task.GetAwaiter().IsCompleted && task.GetAwaiter().GetResult() == result, "expected " + result);
        }

        public static string Run()
        {
            CheckCuts();
            CheckAsyncStart();
            var started = new List<string>();
            var voices = new Dictionary<string, Voice>();
            using var queue = new AudioScheduler((lane, id) =>
            {
                if (id == "bad") throw new InvalidOperationException("Missing event");
                started.Add(id);
                return voices[id] = new Voice();
            });
            var a = queue.Play("A", wait: AudioWait.Ended);
            var b = queue.Play("B", wait: AudioWait.Started);
            var c = queue.Play("C", wait: AudioWait.Ended);
            var x = queue.Play("X", policy: AudioPolicy.Preempt, fadeMs: 125);
            Require(!x.GetAwaiter().IsCompleted && voices["A"].Stopped && voices["A"].Fade == 125,
                "preempt waits for active stop");
            var y = queue.Play("Y", policy: AudioPolicy.Preempt);
            Expect(x, AudioResult.Superseded);
            voices["A"].Done = true;
            queue.Tick(0);
            Expect(a, AudioResult.Preempted);
            Expect(y, AudioResult.Accepted);
            Require(voices["A"].Disposed && !b.GetAwaiter().IsCompleted, "single active voice");
            voices["Y"].Done = true;
            queue.Tick(0);
            Expect(b, AudioResult.Started);
            voices["B"].Done = true;
            queue.Tick(0);
            voices["C"].Done = true;
            queue.Tick(0);
            Expect(c, AudioResult.Completed);
            Require(string.Join(",", started) == "A,Y,B,C", "FIFO preserved after preemption");

            var overflow = new UniTask<AudioResult>[3];
            foreach (var lane in new[] { AudioLane.SFX, AudioLane.Music, AudioLane.UI })
            {
                Expect(queue.Play("active" + lane, lane), AudioResult.Accepted);
                for (int i = 0; i < 64; i++)
                    Expect(queue.Play(lane.ToString() + i, lane), AudioResult.Accepted);
                overflow[(int)lane] = queue.Play("overflow" + lane, lane);
                Require(queue.Pending(lane) == 64 && queue.Blocked(lane) == 1 &&
                    !overflow[(int)lane].GetAwaiter().IsCompleted, "capacity " + lane);
            }
            voices["activeSFX"].Done = true;
            queue.Tick(0);
            Expect(overflow[0], AudioResult.Accepted);
            Require(queue.Pending(AudioLane.SFX) == 64 && queue.Blocked(AudioLane.Music) == 1, "independent backpressure");
            var urgent = queue.Play("priority", AudioLane.UI, AudioPolicy.Preempt, AudioWait.Ended);
            voices["activeUI"].Done = true;
            queue.Tick(0);
            Require(voices.ContainsKey("priority") && queue.Pending(AudioLane.UI) == 64, "urgent at capacity");
            queue.StopAll();
            Expect(overflow[1], AudioResult.Cancelled);
            Expect(overflow[2], AudioResult.Cancelled);
            foreach (var voice in voices.Values) voice.Done = true;
            queue.Tick(0);
            Expect(urgent, AudioResult.Cancelled);
            Require(!queue.IsPlaying(AudioLane.SFX) && !queue.IsPlaying(AudioLane.UI) &&
                !queue.IsPlaying(AudioLane.Music), "stop freed all lanes");

            using var token = new CancellationTokenSource();
            var running = queue.Play("running", wait: AudioWait.Ended, token: token.Token);
            var pending = queue.Play("pending", wait: AudioWait.Started, token: token.Token);
            token.Cancel();
            queue.Tick(0);
            Expect(pending, AudioResult.Cancelled);
            Require(voices["running"].Stopped && !voices.ContainsKey("pending"), "token cancelled");
            voices["running"].Done = true;
            queue.Tick(0);
            Expect(running, AudioResult.Cancelled);
            Expect(queue.Play("bad"), AudioResult.Failed);

            var stalled = queue.Play("stalled", wait: AudioWait.Ended);
            var blocked = queue.Play("blocked", policy: AudioPolicy.Preempt);
            queue.Tick(6);
            Expect(stalled, AudioResult.Failed);
            Expect(blocked, AudioResult.Failed);
            Require(!voices["stalled"].Disposed && !voices.ContainsKey("blocked"), "retain stalled driver");
            voices["stalled"].Done = true;
            queue.Tick(0);
            Require(voices["stalled"].Disposed, "late cleanup");
            Expect(queue.Play("next"), AudioResult.Accepted);
            return "Audio OK: 3 x 64, cuts and envelope, async start, pause, decode recovery, FIFO, backpressure, preempt, supersede, cancel, error, timeout";
        }

        static void CheckAsyncStart()
        {
            LoadingVoice current = null;
            using var queue = new AudioScheduler((lane, source, slice) =>
                current = new LoadingVoice { Fail = source == "bad" });
            var task = queue.PlayCue("music", "Music", "Queue", "Started", 0, default, default);
            Require(!task.GetAwaiter().IsCompleted, "decoder must signal start");
            queue.Tick(0);
            queue.Pause(true);
            queue.Tick(1);
            Require(current.Paused && current.Polls == 1 && !task.GetAwaiter().IsCompleted, "paused during decode");
            queue.Pause(false);
            queue.Tick(0);
            Expect(task, AudioResult.Started);
            var first = current;
            var loading = queue.Play("loading", AudioLane.Music, AudioPolicy.Preempt, AudioWait.Started);
            queue.Tick(0);
            Require(first.Stopped && first.Disposed && !loading.GetAwaiter().IsCompleted, "replace once stopped");
            queue.StopAll();
            queue.Tick(0);
            Expect(loading, AudioResult.Cancelled);
            var broken = queue.Play("bad", AudioLane.Music, wait: AudioWait.Ended);
            queue.Tick(0);
            Expect(broken, AudioResult.Failed);
            Require(current.Disposed && queue.LastError == "decode error", "failed load releases lane");
            Expect(queue.Play("next", AudioLane.Music), AudioResult.Accepted);
            Require(!current.Disposed && queue.LastError == null, "reuse failed decode lane");
            Expect(queue.PlayCue("bad lane", "All", "Queue", "Accepted", 0, default, default), AudioResult.Failed);
        }

        static void CheckCuts()
        {
            var slices = new List<AudioSlice>();
            var voice = new Voice();
            using var scheduler = new AudioScheduler((lane, source, slice) =>
            {
                slices.Add(slice);
                return voice = new Voice();
            });
            Expect(scheduler.Play("same", slice: new AudioSlice(100, 500, 60, 0)), AudioResult.Accepted);
            Expect(scheduler.Play("same", slice: new AudioSlice(600, 800, 0, 200)), AudioResult.Accepted);
            voice.Done = true;
            scheduler.Tick(0.05f);
            Require(slices.Count == 2 && slices[0].FadeInMs == 60 && slices[1].StartMs == 600 &&
                slices[1].DurationMs == 800 && slices[1].FadeOutMs == 200, "queued slices are independent");
            Require(AudioSlice.Frames(500, 44100) == 22050, "sample conversion");
            Require(AudioSlice.Envelope(0, 1000, 101, 101) == 0 && AudioSlice.Envelope(50, 1000, 101, 101) == .5f &&
                AudioSlice.Envelope(500, 1000, 101, 101) == 1 && AudioSlice.Envelope(949, 1000, 101, 101) == .5f &&
                AudioSlice.Envelope(999, 1000, 101, 101) == 0, "both envelope endpoints");
        }
    }
}
