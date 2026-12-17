using System;
using UnityEngine;

namespace Cubisc.Audio
{
    public enum AudioBackend { UnityAudio, Wwise }

    /// <summary>Saved by Project Settings / Cubisc. Studio never consults these game settings.</summary>
    public sealed class CubiscSettings : ScriptableObject
    {
        public const string ResourceName = "CubiscProjectSettings";
        static CubiscSettings defaults;
        public static CubiscSettings Current
        {
            get
            {
                var saved = Resources.Load<CubiscSettings>(ResourceName);
                if (saved) return saved;
                if (!defaults)
                {
                    defaults = CreateInstance<CubiscSettings>();
                    defaults.hideFlags = HideFlags.HideAndDontSave;
                }
                return defaults;
            }
        }

        [Serializable]
        public sealed class EventBinding
        {
            public string assetId = "";
            public string eventName = "";
        }

        [SerializeField] AudioBackend backend = AudioBackend.UnityAudio;
        [SerializeField, Range(0, 10)] int sfxVolume = 5, musicVolume = 5, uiVolume = 5;
        [SerializeField] string sfxRtpc = "SFXVolume", musicRtpc = "MusicVolume", uiRtpc = "UIVolume";
        [SerializeField] EventBinding[] wwiseEvents = Array.Empty<EventBinding>();

        public AudioBackend Backend => backend;
        public int Volume(AudioLane lane) => lane switch
        {
            AudioLane.SFX => sfxVolume,
            AudioLane.Music => musicVolume,
            AudioLane.UI => uiVolume,
            _ => throw new ArgumentOutOfRangeException(nameof(lane))
        };
        public string Rtpc(AudioLane lane) => lane switch
        {
            AudioLane.SFX => sfxRtpc,
            AudioLane.Music => musicRtpc,
            AudioLane.UI => uiRtpc,
            _ => throw new ArgumentOutOfRangeException(nameof(lane))
        };
        public string EventName(string assetId)
        {
            foreach (var entry in wwiseEvents)
                if (entry != null && entry.assetId == assetId && !string.IsNullOrWhiteSpace(entry.eventName))
                    return entry.eventName;
            // A game may use stable event names directly as media IDs.
            return assetId;
        }
    }
}
