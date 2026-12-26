using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Cubisc.Audio
{
    /// <summary>Game-side audio lanes. Wwise is registered by the optional integration assembly.</summary>
    [DisallowMultipleComponent]
    public sealed class GameAudio : MonoBehaviour
    {
        [SerializeField] string[] assetIds = Array.Empty<string>();
        [SerializeField] AudioClip[] clips = Array.Empty<AudioClip>();
        readonly Dictionary<string, AudioClip> bindings = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly int[] volumes = new int[3];
        CubiscSettings settings;
        AudioScheduler scheduler;
        Func<string, string> filePath;
        public string LastError => scheduler?.LastError;
        public AudioBackend Backend => filePath != null ? AudioBackend.UnityAudio :
            settings ? settings.Backend : CubiscSettings.Current.Backend;
        public delegate IPlaybackVoice WwiseFactory(GameObject owner, string eventName,
            string rtpcName, Func<float> volume, AudioSlice slice);
        static WwiseFactory wwise;
        public static void RegisterWwise(WwiseFactory factory) => wwise = factory;
        public static bool WwiseAvailable => wwise != null;

        public void Configure(string[] ids, AudioClip[] values)
        {
            if (ids == null || values == null || values.Length != ids.Length)
                throw new ArgumentException("Audio IDs and clips must be paired");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                    throw new ArgumentException("Empty or duplicate audio ID");
            filePath = null;
            assetIds = ids;
            clips = values;
            if (scheduler != null) Rebind();
        }

        // A file-backed host always uses Unity Audio, independently of the project's
        // prebound game backend. Resolve IDs only when a request reaches its lane.
        public void ConfigureFiles(Func<string, string> resolveAudioPath)
        {
            if (resolveAudioPath == null) throw new ArgumentNullException(nameof(resolveAudioPath));
            StopAll();
            filePath = resolveAudioPath;
        }

        public void UseBoundClips()
        {
            StopAll();
            filePath = null;
        }

        public UniTask<AudioResult> PlayLoop(string id)
        {
            if (!isActiveAndEnabled || scheduler == null) return UniTask.FromResult(AudioResult.Cancelled);
            return scheduler.Play(id, AudioLane.Music, AudioPolicy.Preempt, AudioWait.Started,
                slice: new AudioSlice(0, 0, 0, 0, true));
        }

        void Rebind()
        {
            bindings.Clear();
            for (int i = 0; i < assetIds.Length; ++i) bindings.Add(assetIds[i], clips[i]);
        }

        void OnEnable()
        {
            settings = CubiscSettings.Current;
            for (int i = 0; i < volumes.Length; ++i) volumes[i] = settings.Volume((AudioLane)i);
            Rebind();
            scheduler = new AudioScheduler(StartVoice);
        }

        IAudioVoice StartVoice(AudioLane lane, string id, AudioSlice slice)
        {
            float Volume() => volumes[(int)lane];
            if (Backend == AudioBackend.Wwise)
            {
                if (wwise == null) throw new InvalidOperationException(
                    "Enable the Wwise bridge for this target in Project Settings > Cubisc.");
                return wwise(gameObject, settings.EventName(id), settings.Rtpc(lane), Volume, slice);
            }
            if (!UnityEngine.Object.FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            if (filePath != null) return new FileVoice(gameObject, filePath(id), Volume, slice);
            if (!bindings.TryGetValue(id, out var clip) || !clip)
                throw new InvalidOperationException("Missing AudioClip for " + id);
            return new UnityAudioVoice(gameObject, clip, Volume, slice);
        }

        public UniTask<AudioResult> Play(string id, string lane = "SFX", string policy = "Queue",
            string wait = "Accepted", int fadeMs = 0, CancellationToken token = default,
            int startMs = 0, int durationMs = 0, int fadeInMs = 0, int fadeOutMs = 0)
        {
            if (!isActiveAndEnabled || scheduler == null) return UniTask.FromResult(AudioResult.Cancelled);
            return scheduler.PlayCue(id, lane, policy, wait, fadeMs, token,
                new AudioSlice(startMs, durationMs, fadeInMs, fadeOutMs));
        }

        public void SetVolume(AudioLane lane, int value) => volumes[(int)lane] = Mathf.Clamp(value, 0, 10);
        public int GetVolume(AudioLane lane) => volumes[(int)lane];
        public int Pending(AudioLane lane) => scheduler?.Pending(lane) ?? 0;
        public void Pause(bool paused) => scheduler?.Pause(paused);
        public void Stop(string lane)
        {
            if (lane == "All") StopAll();
            else if (Enum.TryParse(lane, true, out AudioLane value) && (uint)value < 3) scheduler?.Stop(value);
            else throw new ArgumentException("Choose SFX, Music, UI or All", nameof(lane));
        }
        public void StopAll() => scheduler?.StopAll();
        void Update() => scheduler?.Tick(Time.unscaledDeltaTime);
        void OnDisable()
        {
            scheduler?.Dispose();
            scheduler = null;
        }
    }
}
