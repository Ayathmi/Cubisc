using System;
using System.IO;
using System.Threading;
using Cubisc.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Cubisc.Studio.Audio
{
    /// <summary>Studio always auditions workspace files in Unity Audio, independent of the game's backend.</summary>
    [DisallowMultipleComponent]
    public sealed class StudioAudio : MonoBehaviour
    {
        const string PrefPrefix = "Cubisc.Studio.Sound.";
        readonly float[] volumes = new float[3];
        AudioScheduler scheduler;
        string status;
        bool english, preferencesChanged;
        public bool UseEnglish
        {
            get => english;
            set { english = value; status = null; }
        }
        string L(string zh, string en) => english ? en : zh;
        public string Status => scheduler?.LastError ?? status ?? L("Unity Audio · 等待音频预览", "Unity Audio · Ready");

        void Awake()
        {
            for (int i = 0; i < volumes.Length; ++i)
                volumes[i] = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + (AudioLane)i, 5), 0, 10);
            if (!UnityEngine.Object.FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
        }

        void OnEnable() => scheduler = new AudioScheduler(PlayVoice);
        void Update() => scheduler.Tick(Time.unscaledDeltaTime);

        public UniTask<AudioResult> Play(string fullPath, string lane = "SFX",
            string policy = "Queue", string wait = "Accepted", int fadeMs = 0,
            CancellationToken token = default, int startMs = 0, int durationMs = 0,
            int fadeInMs = 0, int fadeOutMs = 0)
        {
            if (!isActiveAndEnabled || scheduler == null) return UniTask.FromResult(AudioResult.Cancelled);
            return scheduler.PlayCue(fullPath, lane, policy, wait, fadeMs, token,
                new AudioSlice(startMs, durationMs, fadeInMs, fadeOutMs));
        }

        static AudioLane Lane(string lane) => Enum.TryParse(lane, true, out AudioLane key) && (uint)key < 3
            ? key : throw new ArgumentException("Choose SFX, Music or UI", nameof(lane));

        public void StopAll() => scheduler?.StopAll();
        public void Stop(string lane) => scheduler?.Stop(Lane(lane));
        public int Pending(string lane) => scheduler?.Pending(Lane(lane)) ?? 0;
        public float GetVolume(string lane) => volumes[(int)Lane(lane)];
        public void SetVolume(string lane, float value)
        {
            var key = Lane(lane);
            if (!float.IsFinite(value)) return;
            int level = Mathf.RoundToInt(Mathf.Clamp(value, 0, 10));
            volumes[(int)key] = level;
            PlayerPrefs.SetInt(PrefPrefix + key, level);
            preferencesChanged = true;
        }

        IAudioVoice PlayVoice(AudioLane lane, string path, AudioSlice slice)
        {
            if (!File.Exists(path)) throw new FileNotFoundException(L("找不到音频文件", "Audio file not found"));
            var type = Path.GetExtension(path).ToLowerInvariant() switch {
                ".wav" => AudioType.WAV, ".mp3" => AudioType.MPEG, ".ogg" => AudioType.OGGVORBIS,
                _ => throw new NotSupportedException(L("试听支持 WAV、MP3 和 Ogg Vorbis，请先将源文件转为 WAV。",
                    "Audition WAV, MP3 or Ogg Vorbis. Convert other formats to WAV first."))
            };
            status = "Unity Audio · " + lane + " · " + Path.GetFileName(path);
            return new FileVoice(gameObject, path, type, () => volumes[(int)lane], slice);
        }

        void OnDisable()
        {
            scheduler?.Dispose();
            scheduler = null;
            if (!preferencesChanged) return;
            PlayerPrefs.Save();
            preferencesChanged = false;
        }

        // Decode only once a request reaches the front of its lane, without
        // reordering queued cues or keeping all imported music in memory.
        sealed class FileVoice : IPlaybackVoice
        {
            readonly GameObject host;
            readonly Func<float> volume;
            readonly AudioSlice slice;
            UnityWebRequest request;
            AudioClip clip;
            UnityAudioVoice voice;
            bool stopped;
            public bool Started => voice?.Started == true;

            public FileVoice(GameObject host, string path, AudioType type, Func<float> volume, AudioSlice slice)
            {
                this.host = host;
                this.volume = volume;
                this.slice = slice;
                var uri = new Uri(Path.GetFullPath(path));
                if (!uri.IsFile) throw new ArgumentException("Expected an audio file");
                request = UnityWebRequestMultimedia.GetAudioClip(uri, type);
                try { request.SendWebRequest(); }
                catch { request.Dispose(); throw; }
            }

            public bool Poll(float deltaSeconds)
            {
                if (stopped) return true;
                if (voice != null) return voice.Poll(deltaSeconds);
                if (!request.isDone) return false;
                if (request.result != UnityWebRequest.Result.Success)
                    throw new InvalidDataException("Unity Audio · " + request.error);
                clip = DownloadHandlerAudioClip.GetContent(request);
                request.Dispose();
                request = null;
                if (!clip) throw new InvalidDataException("Unity Audio · Cannot decode clip");
                voice = new UnityAudioVoice(host, clip, volume, slice);
                return false;
            }

            public void Pause(bool value) => voice?.Pause(value);
            public void Stop(int fadeMs)
            {
                if (voice != null) voice.Stop(fadeMs);
                else { request?.Abort(); stopped = true; }
            }

            public void Dispose()
            {
                request?.Dispose();
                voice?.Dispose();
                if (clip) Destroy(clip);
            }
        }
    }
}
