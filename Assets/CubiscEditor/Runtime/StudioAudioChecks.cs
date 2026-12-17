#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Cubisc.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        async UniTask CheckUnityAudio()
        {
            const int rate = 24000;
            string path = Path.Combine(store.Root, "音频测试 01.wav");
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                // Silent 16-bit mono, long enough to check live playback before stopping.
                int bytes = rate * 4;
                writer.Write(0x46464952); writer.Write(36 + bytes); writer.Write(0x45564157);
                writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(0x61746164); writer.Write(bytes); writer.Write(new byte[bytes]);
            }
            foreach (var lane in new[] { "SFX", "Music", "UI" })
            {
                var result = await sound.Play(path, lane, "Queue", "Started", startMs: 50, durationMs: 1700,
                    fadeInMs: 30, fadeOutMs: 30);
                if (result != AudioResult.Started) throw new InvalidOperationException(sound.Status);
            }
            await UniTask.NextFrame();
            if (!FindAnyObjectByType<AudioListener>() || sound.GetComponents<AudioSource>().Count(s => s.isPlaying) != 3)
                throw new InvalidOperationException("Unity Audio: expected listener and three playing sources");
            sound.StopAll();
            var ended = await sound.Play(path, "SFX", "Preempt", "Ended", durationMs: 150);
            if (ended != AudioResult.Completed) throw new InvalidOperationException(sound.Status);
            Debug.Log("CUBISC_UNITY_AUDIO_PASS decoded workspace WAV, listener, three live lanes, cut, stop and completion");
        }
    }
}
#endif
