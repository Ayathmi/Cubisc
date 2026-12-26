using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Cubisc.Audio
{
    public enum AudioLane { SFX, Music, UI }
    public enum AudioPolicy { Queue, Preempt }
    public enum AudioWait { Accepted, Started, Ended }
    public enum AudioResult { Accepted, Started, Completed, Preempted, Cancelled, Superseded, Failed, Busy }

    /// <summary>Source cut and linear envelope. Zero duration plays to the end of the source.</summary>
    public readonly struct AudioSlice
    {
        public readonly int StartMs, DurationMs, FadeInMs, FadeOutMs;
        public readonly bool Loop;
        public AudioSlice(int startMs, int durationMs, int fadeInMs, int fadeOutMs, bool loop = false)
        {
            Loop = loop;
            StartMs = Math.Max(0, startMs);
            DurationMs = Math.Max(0, durationMs);
            FadeInMs = Math.Max(0, fadeInMs);
            FadeOutMs = Math.Max(0, fadeOutMs);
        }
        public bool Edited => StartMs != 0 || DurationMs != 0 || FadeInMs != 0 || FadeOutMs != 0;
        public static long Frames(int ms, int rate) => ((long)ms * rate + 500) / 1000;

        // The position counts sample frames, so stereo channels receive identical gains.
        public static float Envelope(long position, long length, long fadeIn, long fadeOut)
        {
            if (position < 0 || position >= length) return 0;
            float gain = 1;
            if (position < fadeIn) gain = position / (float)Math.Max(1, fadeIn - 1);
            if (length - position <= fadeOut)
                gain = Math.Min(gain, (length - position - 1) / (float)Math.Max(1, fadeOut - 1));
            return gain;
        }
    }

    /// <summary>One instance per playback. Poll returns true only after this instance has stopped.</summary>
    public interface IAudioVoice : IDisposable
    {
        bool Poll(float deltaSeconds);
        void Stop(int fadeMs);
    }

    // Asynchronous file decoding must not satisfy an authored "Started" wait.
    public interface IPlaybackVoice : IAudioVoice
    {
        bool Started { get; }
        void Pause(bool paused);
    }

    /// <summary>
    /// Main-thread scheduler. Each lane has one active voice, 64 pending items and a separate
    /// stop/preempt control path. A cancelled token stays effective after an Accepted reply.
    /// Call Tick every frame, including during scene changes until all voices have drained.
    /// </summary>
    public sealed class AudioScheduler : IDisposable
    {
        public const int Capacity = 64;
        public const int MaxBlockedProducers = 64;
        readonly Channel[] lanes = { new Channel(), new Channel(), new Channel() };
        readonly Func<AudioLane, string, AudioSlice, IAudioVoice> start;
        readonly Queue<Request> ready = new Queue<Request>();
        bool notifying, disposed, paused;
        public string LastError { get; private set; }

        sealed class Request
        {
            public readonly UniTaskCompletionSource<AudioResult> Reply = new UniTaskCompletionSource<AudioResult>();
            public readonly string Source;
            public readonly AudioWait Wait;
            public readonly CancellationToken Token;
            public readonly AudioSlice Slice;
            public AudioResult? ReplyValue;

            public Request(string source, AudioWait wait, CancellationToken token, AudioSlice slice)
            {
                Source = source;
                Wait = wait;
                Token = token;
                Slice = slice;
            }
        }

        sealed class Channel
        {
            public readonly Queue<Request> Pending = new Queue<Request>(Capacity);
            public readonly Queue<Request> Blocked = new Queue<Request>(MaxBlockedProducers);
            public Request Current, Urgent;
            public IAudioVoice Voice;
            public AudioResult? Stopping;
            public float Timeout;
            public bool Faulted;
        }

        public AudioScheduler(Func<AudioLane, string, IAudioVoice> start)
        {
            if (start == null) throw new ArgumentNullException(nameof(start));
            this.start = (lane, source, slice) => start(lane, source);
        }

        public AudioScheduler(Func<AudioLane, string, AudioSlice, IAudioVoice> start)
        {
            this.start = start ?? throw new ArgumentNullException(nameof(start));
        }

        public int Pending(AudioLane lane) => lanes[(int)lane].Pending.Count;
        public int Blocked(AudioLane lane) => lanes[(int)lane].Blocked.Count;
        public bool IsPlaying(AudioLane lane) => lanes[(int)lane].Current != null;

        public void Pause(bool value)
        {
            if (paused == value || disposed) return;
            paused = value;
            foreach (var c in lanes)
                if (c.Voice is IPlaybackVoice player) player.Pause(value);
        }

        public UniTask<AudioResult> PlayCue(string source, string lane, string policy, string wait,
            int fadeMs, CancellationToken token, AudioSlice slice)
        {
            if (!Enum.TryParse(string.IsNullOrEmpty(lane) ? "SFX" : lane, true, out AudioLane channel) ||
                !Enum.TryParse(string.IsNullOrEmpty(policy) ? "Queue" : policy, true, out AudioPolicy dispatch) ||
                !Enum.TryParse(string.IsNullOrEmpty(wait) ? "Accepted" : wait, true, out AudioWait milestone))
                return UniTask.FromResult(AudioResult.Failed);
            return Play(source, channel, dispatch, milestone, fadeMs, token, slice);
        }

        public UniTask<AudioResult> Play(string source, AudioLane lane = AudioLane.SFX,
            AudioPolicy policy = AudioPolicy.Queue, AudioWait wait = AudioWait.Accepted,
            int fadeMs = 0, CancellationToken token = default, AudioSlice slice = default)
        {
            if (disposed || token.IsCancellationRequested) return UniTask.FromResult(AudioResult.Cancelled);
            if (string.IsNullOrWhiteSpace(source) || (uint)lane >= lanes.Length ||
                (uint)policy > (uint)AudioPolicy.Preempt || (uint)wait > (uint)AudioWait.Ended)
                return UniTask.FromResult(AudioResult.Failed);

            var c = lanes[(int)lane];
            if (c.Faulted) return UniTask.FromResult(AudioResult.Failed);
            var r = new Request(source, wait, token, slice);
            if (policy == AudioPolicy.Preempt)
            {
                Reply(c.Urgent, AudioResult.Superseded);
                c.Urgent = r;
                BeginStop(c, AudioResult.Preempted, fadeMs);
            }
            else if (c.Pending.Count < Capacity)
                Enqueue(c, r);
            else if (c.Blocked.Count < MaxBlockedProducers)
                c.Blocked.Enqueue(r);
            else
                Reply(r, AudioResult.Busy);

            Advance(c, lane);
            Notify();
            return r.Reply.Task;
        }

        public void Tick(float deltaSeconds)
        {
            if (disposed || paused) return;
            for (int i = 0; i < lanes.Length; ++i)
            {
                var c = lanes[i];
                Prune(c.Pending);
                Prune(c.Blocked);
                if (c.Urgent != null && c.Urgent.Token.IsCancellationRequested)
                {
                    Reply(c.Urgent, AudioResult.Cancelled);
                    c.Urgent = null;
                }
                if (c.Current != null)
                {
                    if (c.Current.Token.IsCancellationRequested) BeginStop(c, AudioResult.Cancelled, 0);
                    try
                    {
                        bool finished = c.Voice.Poll(deltaSeconds);
                        if (c.Current.Wait == AudioWait.Started && !c.Stopping.HasValue &&
                            c.Voice is IPlaybackVoice playback && playback.Started)
                            Reply(c.Current, AudioResult.Started);
                        if (finished)
                            Finish(c, c.Stopping ?? AudioResult.Completed);
                        else if (c.Stopping.HasValue && !c.Faulted && (c.Timeout -= deltaSeconds) <= 0)
                            Isolate(c, "Audio stop timed out");
                    }
                    catch (Exception error) when (c.Voice is IPlaybackVoice playback && !playback.Started)
                    {
                        LastError = error.Message;
                        Finish(c, AudioResult.Failed);
                    }
                    catch (Exception error)
                    {
                        Isolate(c, error.Message);
                        BeginStop(c, AudioResult.Failed, 0);
                    }
                }
                Advance(c, (AudioLane)i);
            }
            Notify();
        }

        public void Stop(AudioLane lane, int fadeMs = 0, bool clearPending = true)
        {
            var c = lanes[(int)lane];
            if (clearPending) Clear(c, AudioResult.Cancelled);
            BeginStop(c, AudioResult.Cancelled, fadeMs);
            Notify();
        }

        public void StopAll()
        {
            foreach (var c in lanes)
            {
                Clear(c, AudioResult.Cancelled);
                BeginStop(c, AudioResult.Cancelled, 0);
            }
            Notify();
        }

        void Enqueue(Channel c, Request r)
        {
            c.Pending.Enqueue(r);
            if (r.Wait == AudioWait.Accepted && c.Current != null) Reply(r, AudioResult.Accepted);
        }

        void Advance(Channel c, AudioLane lane)
        {
            if (c.Faulted || paused) return;
            while (c.Current == null && (c.Urgent != null || c.Pending.Count != 0))
            {
                var r = c.Urgent ?? c.Pending.Dequeue();
                c.Urgent = null;
                if (r.Token.IsCancellationRequested)
                {
                    Reply(r, AudioResult.Cancelled);
                    continue;
                }
                try
                {
                    c.Voice = start(lane, r.Source, r.Slice) ?? throw new InvalidOperationException("Audio device rejected playback");
                    LastError = null;
                    c.Current = r;
                    if (r.Wait == AudioWait.Accepted) Reply(r, AudioResult.Accepted);
                    if (r.Wait == AudioWait.Started && (!(c.Voice is IPlaybackVoice player) || player.Started))
                        Reply(r, AudioResult.Started);
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    Reply(r, AudioResult.Failed);
                }
            }
            while (c.Pending.Count < Capacity && c.Blocked.Count > 0)
            {
                var writer = c.Blocked.Dequeue();
                if (c.Current == null && writer.Wait == AudioWait.Accepted) Reply(writer, AudioResult.Accepted);
                Enqueue(c, writer);
            }
        }

        void BeginStop(Channel c, AudioResult reason, int fadeMs)
        {
            if (c.Current == null || c.Stopping.HasValue) return;
            c.Stopping = reason;
            int fade = Math.Max(0, Math.Min(fadeMs, 60000));
            c.Timeout = 5f + fade / 1000f;
            try { c.Voice.Stop(fade); }
            catch (Exception error) { Isolate(c, error.Message); }
        }

        void Finish(Channel c, AudioResult result)
        {
            Reply(c.Current, result);
            try { c.Voice?.Dispose(); }
            catch (Exception error) { LastError = error.Message; }
            c.Current = null;
            c.Voice = null;
            c.Stopping = null;
            c.Faulted = false;
        }

        void Isolate(Channel c, string error)
        {
            // Do not start another instance until the driver confirms that the old one ended.
            c.Faulted = true;
            LastError = error;
            Reply(c.Current, AudioResult.Failed);
            Clear(c, AudioResult.Failed);
        }

        void Prune(Queue<Request> requests)
        {
            int n = requests.Count;
            while (n-- > 0)
            {
                var r = requests.Dequeue();
                if (r.Token.IsCancellationRequested) Reply(r, AudioResult.Cancelled);
                else requests.Enqueue(r);
            }
        }

        void Clear(Channel c, AudioResult result)
        {
            Reply(c.Urgent, result);
            c.Urgent = null;
            while (c.Pending.Count != 0) Reply(c.Pending.Dequeue(), result);
            while (c.Blocked.Count != 0) Reply(c.Blocked.Dequeue(), result);
        }

        void Reply(Request request, AudioResult value)
        {
            if (request == null || request.ReplyValue.HasValue) return;
            request.ReplyValue = value;
            ready.Enqueue(request);
        }

        void Notify()
        {
            // UniTask continuations may re-enter Play or Stop. Only invoke once lane state is consistent.
            if (notifying) return;
            notifying = true;
            try
            {
                while (ready.Count > 0)
                {
                    var r = ready.Dequeue();
                    r.Reply.TrySetResult(r.ReplyValue.Value);
                }
            }
            finally { notifying = false; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var c in lanes)
            {
                Clear(c, AudioResult.Cancelled);
                BeginStop(c, AudioResult.Cancelled, 0);
                Finish(c, AudioResult.Cancelled);
            }
            Notify();
        }
    }
}
