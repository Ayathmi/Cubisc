// Kept outside Cubisc.Audio so a .unitypackage imported without Wwise has no SDK references.
#if CUBISC_WWISE && !UNITY_SERVER
using System;
using Cubisc.Audio;
using UnityEngine;

namespace Cubisc.Integration
{
    sealed class WwiseBridge : IPlaybackVoice
    {
        readonly GameObject emitter;
        readonly string rtpc;
        readonly Func<float> volume;
        readonly AudioSlice slice;
        readonly uint id;
        volatile bool ended;
        bool registered, stopping;
        float positionMs, checkTime, lastLevel = -1;
        public bool Started => id != AkUnitySoundEngine.AK_INVALID_PLAYING_ID;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameAudio.RegisterWwise((owner, name, rtpc, volume, slice) =>
            new WwiseBridge(owner, name, rtpc, volume, slice));

        WwiseBridge(GameObject owner, string eventName, string rtpc, Func<float> volume, AudioSlice slice)
        {
            if (!AkUnitySoundEngine.IsInitialized()) throw new InvalidOperationException("Wwise is not initialized");
            this.rtpc = rtpc;
            this.volume = volume;
            this.slice = slice;
            emitter = new GameObject("Cubisc Audio " + eventName);
            emitter.transform.SetParent(owner.transform, false);
            try
            {
                Check(AkUnitySoundEngine.RegisterGameObj(emitter), "RegisterGameObj");
                registered = true;
                ApplyVolume();
                id = AkUnitySoundEngine.PostEvent(eventName, emitter, (uint)AkCallbackType.AK_EndOfEvent, Ended, this);
                if (!Started) throw new InvalidOperationException("Wwise PostEvent failed: " + eventName);
                if (slice.StartMs > 0)
                    Check(AkUnitySoundEngine.SeekOnEvent(eventName, emitter, slice.StartMs, false, id), "SeekOnEvent");
            }
            catch { Dispose(); throw; }
        }

        static void Check(AKRESULT result, string operation)
        {
            if (result != AKRESULT.AK_Success) throw new InvalidOperationException("Wwise " + operation + ": " + result);
        }

        static void Ended(object cookie, AkCallbackType type, AkCallbackInfo info)
        {
            if (type == AkCallbackType.AK_EndOfEvent && cookie is WwiseBridge voice &&
                info is AkEventCallbackInfo evt && evt.playingID == voice.id)
                voice.ended = true;
        }

        void ApplyVolume()
        {
            if (string.IsNullOrWhiteSpace(rtpc)) return;
            long length = slice.DurationMs > 0 ? slice.DurationMs : long.MaxValue;
            float level = volume() * AudioSlice.Envelope((long)positionMs, length, slice.FadeInMs, slice.FadeOutMs);
            if (level == lastLevel) return;
            // The project's three bus RTPCs are global, one per independent lane.
            Check(AkUnitySoundEngine.SetRTPCValue(rtpc, level), rtpc);
            lastLevel = level;
        }

        public bool Poll(float deltaSeconds)
        {
            if (ended || !AkUnitySoundEngine.IsInitialized()) return true;
            if ((checkTime += deltaSeconds) >= 1f)
            {
                checkTime = 0;
                // Also drain if the engine stopped this ID without delivering the callback.
                if (AkUnitySoundEngine.GetEventIDFromPlayingID(id) == AkUnitySoundEngine.AK_INVALID_UNIQUE_ID)
                    return ended = true;
            }
            if (!stopping)
            {
                positionMs += deltaSeconds * 1000;
                if (slice.DurationMs > 0 && positionMs >= slice.DurationMs) Stop(0);
                else ApplyVolume();
            }
            return false;
        }

        public void Pause(bool paused)
        {
            if (ended || !Started || stopping || !AkUnitySoundEngine.IsInitialized()) return;
            AkUnitySoundEngine.ExecuteActionOnPlayingID(paused ? AkActionOnEventType.AkActionOnEventType_Pause
                : AkActionOnEventType.AkActionOnEventType_Resume, id);
        }

        public void Stop(int fadeMs)
        {
            if (ended || !Started || !AkUnitySoundEngine.IsInitialized()) return;
            stopping = true;
            AkUnitySoundEngine.ExecuteActionOnPlayingID(AkActionOnEventType.AkActionOnEventType_Stop, id, fadeMs);
        }

        public void Dispose()
        {
            if (!emitter) return;
            if (registered && AkUnitySoundEngine.IsInitialized())
            {
                Stop(0);
                if (lastLevel >= 0 && lastLevel != volume())
                    AkUnitySoundEngine.SetRTPCValue(rtpc, volume());
                AkUnitySoundEngine.UnregisterGameObj(emitter);
                registered = false;
            }
            UnityEngine.Object.Destroy(emitter);
        }
    }
}
#endif
