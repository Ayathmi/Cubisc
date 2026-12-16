using System;
using System.IO;
using System.Threading;
using Cubisc.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Cubisc.Studio.Audio
{
    /// <summary>Studio-only source audition. The existing WwiseGlobal owns engine startup and Init.bnk.</summary>
    [DisallowMultipleComponent]
    public sealed class StudioAudio : MonoBehaviour
    {
        [SerializeField] string editorBank = "Editor";
        [SerializeField] string[] templateEvents =
            { "Play_External_SFX", "Play_External_Music", "Play_External_UI" };
        [SerializeField] string[] externalSources =
            { "External_SFX", "External_Music", "External_UI" };
        static readonly string[] VolumeKeys = { "SFXVolume", "MusicVolume", "UIVolume" };
        const string PrefPrefix = "Cubisc.Studio.Sound.";
        const string RtpcPrefix = PrefPrefix + "Rtpc.";
        readonly float[] volumes = new float[3];
        AudioScheduler scheduler;
        GameObject emitter;
        bool rtpcActive, registered, bankLoaded, ownsBank, preferencesChanged;
        uint bankId;
        string status;
        bool english;
        public bool UseEnglish
        {
            get => english;
            set { english = value; status = null; }
        }
        string L(string zh, string en) => english ? en : zh;
        public bool WwiseReady => AkUnitySoundEngine.IsInitialized();
        public string Status => scheduler?.LastError ?? status ?? L("等待音频预览", "Ready to audition audio");

        void Awake()
        {
            for (int i = 0; i < volumes.Length; i++)
            {
                // The first prototype kept UI percentages. Reading the old key as a
                // fallback preserves preferences without re-scaling a new RTPC value.
                float previous = PlayerPrefs.GetFloat(PrefPrefix + VolumeKeys[i], 50) / 10f;
                volumes[i] = Mathf.Round(Mathf.Clamp(PlayerPrefs.GetFloat(RtpcPrefix + VolumeKeys[i], previous), 0, 10));
            }
        }

        void OnEnable() => scheduler = new AudioScheduler(PlayVoice);

        void Update()
        {
            if (!rtpcActive && AkUnitySoundEngine.IsInitialized())
            {
                for (int i = 0; i < volumes.Length; i++) SetRtpc(i);
                rtpcActive = true;
            }
            scheduler.Tick(Time.unscaledDeltaTime);
        }

        public UniTask<AudioResult> Play(string fullPath, string lane = "SFX",
            string policy = "Queue", string wait = "Accepted", int fadeMs = 0,
            CancellationToken token = default, int startMs = 0, int durationMs = 0,
            int fadeInMs = 0, int fadeOutMs = 0)
        {
            if (!isActiveAndEnabled || scheduler == null) return UniTask.FromResult(AudioResult.Cancelled);
            if (string.IsNullOrEmpty(lane)) lane = "SFX";
            if (string.IsNullOrEmpty(policy)) policy = "Queue";
            if (string.IsNullOrEmpty(wait)) wait = "Accepted";
            if (!Enum.TryParse(lane, true, out AudioLane channel) ||
                !Enum.TryParse(policy, true, out AudioPolicy dispatch) ||
                !Enum.TryParse(wait, true, out AudioWait milestone))
            {
                status = L("无效的音频队列参数", "Invalid audio queue options");
                return UniTask.FromResult(AudioResult.Failed);
            }
            return scheduler.Play(fullPath, channel, dispatch, milestone, fadeMs, token,
                new AudioSlice(startMs, durationMs, fadeInMs, fadeOutMs));
        }

        int Index(string lane) => Enum.TryParse(lane, true, out AudioLane key) && (uint)key < 3
            ? (int)key : throw new ArgumentException(L("音频通道必须为 SFX、Music 或 UI", "Choose SFX, Music or UI"), nameof(lane));

        public void StopAll() => scheduler?.StopAll();
        public void Stop(string lane) => scheduler?.Stop((AudioLane)Index(lane));
        public int Pending(string lane) => scheduler?.Pending((AudioLane)Index(lane)) ?? 0;
        public float GetVolume(string lane) => volumes[Index(lane)];
        public void SetVolume(string lane, float value)
        {
            int index = Index(lane);
            if (float.IsNaN(value)) return;
            volumes[index] = Mathf.Round(Mathf.Clamp(value, 0, 10));
            PlayerPrefs.SetFloat(RtpcPrefix + VolumeKeys[index], volumes[index]);
            preferencesChanged = true;
            if (AkUnitySoundEngine.IsInitialized()) SetRtpc(index);
        }

        void SetRtpc(int index)
        {
            // The authored Game Parameters share the range 0..10 and default to 5.
            var result = AkUnitySoundEngine.SetRTPCValue(VolumeKeys[index], volumes[index]);
            if (result != AKRESULT.AK_Success) status = VolumeKeys[index] + " · " + result;
        }

        IAudioVoice PlayVoice(AudioLane lane, string path, AudioSlice slice)
        {
            if (!File.Exists(path)) throw new FileNotFoundException(L("找不到音频文件", "Audio file not found"));
            if (!string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException(L("源音预览需要 PCM16 WAV，请转换后导入", "Convert audio to PCM16 WAV for audition"));
            int index = (int)lane;
            // The raw Wwise templates play entire files. Audition cuts sample-accurately
            // without changing a shared Wwise bus or affecting another queued clip.
            if (slice.Edited) status = L("分镜剪辑与包络", "Timeline clip and fades");
            else if (PrepareBank())
            {
                var voice = WwiseVoice.Post(emitter, templateEvents[index], externalSources[index], path);
                if (voice != null)
                {
                    status = "Wwise · " + templateEvents[index];
                    return voice;
                }
                status = L("Wwise 未接受模板事件", "Wwise template event was rejected");
            }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            var preview = new WinPcmVoice(path, () => volumes[index] / 10f, slice, english);
            status = L("Windows PCM 源音试听 · ", "Windows PCM preview · ") + status;
            return preview;
#else
            throw new InvalidOperationException(status);
#endif
        }

        bool PrepareBank()
        {
            if (!AkUnitySoundEngine.IsInitialized())
            {
                status = L("Wwise 尚未就绪", "Wwise is not ready");
                return false;
            }
            if (!bankLoaded)
            {
                string name = editorBank + ".bnk";
                if (!File.Exists(Path.Combine(AkBasePathGetter.GetPlatformBasePath(), name)))
                {
                    status = L("缺少 ", "Missing ") + name;
                    return false;
                }
                var result = AkUnitySoundEngine.LoadBank(name, out bankId);
                ownsBank = result == AKRESULT.AK_Success;
                bankLoaded = ownsBank || result == AKRESULT.AK_BankAlreadyLoaded;
                if (!bankLoaded)
                {
                    status = name + " · " + result;
                    return false;
                }
            }
            if (!registered)
            {
                if (!emitter)
                {
                    emitter = new GameObject("Cubisc Wwise Preview");
                    emitter.transform.SetParent(transform, false);
                }
                registered = AkUnitySoundEngine.RegisterGameObj(emitter) == AKRESULT.AK_Success;
                if (!registered) status = L("Wwise 无法注册预览发声对象", "Unable to register Wwise preview emitter");
            }
            return registered;
        }

        void OnDisable()
        {
            scheduler?.Dispose();
            scheduler = null;
            if (preferencesChanged)
            {
                PlayerPrefs.Save();
                preferencesChanged = false;
            }
        }

        void OnDestroy()
        {
            if (AkUnitySoundEngine.IsInitialized())
            {
                if (registered && emitter) AkUnitySoundEngine.UnregisterGameObj(emitter);
                if (ownsBank) AkUnitySoundEngine.UnloadBank(bankId, IntPtr.Zero);
            }
            if (emitter) Destroy(emitter);
        }

        sealed class WwiseVoice : IAudioVoice
        {
            uint id;
            bool ended;
            float queryDelay = 1;

            public static WwiseVoice Post(GameObject obj, string eventName, string sourceName, string path)
            {
                var voice = new WwiseVoice();
                using (var sources = new AkExternalSourceInfoArray(1))
                {
                    var source = sources[0];
                    source.iExternalSrcCookie = AkUnitySoundEngine.GetIDFromString(sourceName);
                    source.idCodec = AkUnitySoundEngine.AKCODECID_PCM_WAV;
                    source.szFile = path;
                    voice.id = AkUnitySoundEngine.PostEvent(eventName, obj,
                        (uint)AkCallbackType.AK_EndOfEvent, Ended, voice, 1, sources);
                }
                return voice.id == AkUnitySoundEngine.AK_INVALID_PLAYING_ID ? null : voice;
            }

            static void Ended(object cookie, AkCallbackType type, AkCallbackInfo info)
            {
                // A late callback can only mark its own voice. Never retain the reused info instance.
                if (type == AkCallbackType.AK_EndOfEvent && cookie is WwiseVoice voice &&
                    info is AkEventCallbackInfo evt && evt.playingID == voice.id)
                    voice.ended = true;
            }

            public bool Poll(float deltaSeconds)
            {
                if (ended || !AkUnitySoundEngine.IsInitialized()) return true;
                queryDelay -= deltaSeconds;
                if (queryDelay > 0) return false;
                queryDelay = 1;
                return ended = AkUnitySoundEngine.GetEventIDFromPlayingID(id) == AkUnitySoundEngine.AK_INVALID_UNIQUE_ID;
            }

            public void Stop(int fadeMs)
            {
                if (!ended && AkUnitySoundEngine.IsInitialized())
                    AkUnitySoundEngine.ExecuteActionOnPlayingID(AkActionOnEventType.AkActionOnEventType_Stop, id, fadeMs);
            }

            public void Dispose() { if (!ended) Stop(0); }
        }
    }
}
