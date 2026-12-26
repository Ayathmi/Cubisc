using System;
using UnityEngine;

namespace Cubisc.Audio
{
    /// <summary>A 2D voice. Its owner retains the clip. Only whole clips may loop.</summary>
    public sealed class UnityAudioVoice : IPlaybackVoice
    {
        readonly AudioClip clip;
        readonly AudioSource source;
        readonly Func<float> volume;
        readonly AudioSlice slice;
        long first, length, fadeIn, fadeOut;
        float stopDuration, stopRemaining;
        bool stopped, paused;
        public bool Started { get; private set; }

        public UnityAudioVoice(GameObject host, AudioClip clip, Func<float> volume, AudioSlice slice)
        {
            if (!clip) throw new ArgumentException("Missing AudioClip");
            if (!host) throw new ArgumentNullException(nameof(host));
            this.volume = volume ?? throw new ArgumentNullException(nameof(volume));
            this.clip = clip;
            this.slice = slice;
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = slice.Loop && !slice.Edited;
            source.spatialBlend = 0;
            source.clip = clip;
            try
            {
                if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
                    throw new InvalidOperationException("Cannot load " + clip.name);
                StartIfReady();
            }
            catch { Dispose(); throw; }
        }

        void StartIfReady()
        {
            if (clip.loadState == AudioDataLoadState.Failed)
                throw new InvalidOperationException("Cannot decode " + clip.name);
            if (clip.loadState != AudioDataLoadState.Loaded) return;
            first = AudioSlice.Frames(slice.StartMs, clip.frequency);
            if (first >= clip.samples) throw new ArgumentOutOfRangeException(nameof(slice), "Audio in point exceeds clip length");
            length = clip.samples - first;
            if (slice.DurationMs > 0) length = Math.Min(length, AudioSlice.Frames(slice.DurationMs, clip.frequency));
            fadeIn = AudioSlice.Frames(slice.FadeInMs, clip.frequency);
            fadeOut = AudioSlice.Frames(slice.FadeOutMs, clip.frequency);
            source.volume = Gain(0);
            source.timeSamples = (int)first;
            source.Play();
            Started = true;
        }

        float Gain(long frame) => Mathf.Clamp01(volume() / 10f) * AudioSlice.Envelope(frame, length, fadeIn, fadeOut);

        public bool Poll(float deltaSeconds)
        {
            if (stopped || !source) return true;
            if (paused) return false;
            if (!Started) { StartIfReady(); return false; }
            if (!source.isPlaying) return true;
            long elapsed = Math.Max(0, source.timeSamples - first);
            if (elapsed >= length) return true;
            float gain = Gain(elapsed);
            if (stopDuration > 0)
            {
                stopRemaining -= deltaSeconds;
                if (stopRemaining <= 0) return true;
                gain *= stopRemaining / stopDuration;
            }
            source.volume = gain;
            return false;
        }

        public void Pause(bool value)
        {
            if (paused == value || stopped) return;
            paused = value;
            if (!source || !Started) return;
            if (paused) source.Pause(); else source.UnPause();
        }

        public void Stop(int fadeMs)
        {
            if (stopped || !source) return;
            if (fadeMs > 0 && Started && !paused)
            {
                stopDuration = stopRemaining = fadeMs * .001f;
                return;
            }
            source.Stop();
            stopped = true;
        }

        public void Dispose()
        {
            if (!source) return;
            Stop(0);
            source.clip = null;
            UnityEngine.Object.Destroy(source);
        }
    }
}
