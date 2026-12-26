using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Cubisc.Audio
{
    // Decode only once a request reaches the front of its lane, without
    // reordering queued cues or keeping all imported music in memory.
    public sealed class FileVoice : IPlaybackVoice
    {
        readonly GameObject host;
        readonly Func<float> volume;
        readonly AudioSlice slice;
        UnityWebRequest request;
        AudioClip clip;
        UnityAudioVoice voice;
        bool stopped;
        public bool Started => voice?.Started == true;

        public FileVoice(GameObject host, string path, Func<float> volume, AudioSlice slice)
            : this(host, path, TypeFor(path), volume, slice) { }

        public static AudioType TypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".wav" => AudioType.WAV, ".mp3" => AudioType.MPEG, ".ogg" => AudioType.OGGVORBIS,
            _ => throw new NotSupportedException("Unsupported audio file. Use WAV, MP3 or Ogg Vorbis: " + Path.GetFileName(path))
        };

        public FileVoice(GameObject host, string path, AudioType type, Func<float> volume, AudioSlice slice)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Audio unavailable " + path);
            this.host = host;
            this.volume = volume;
            this.slice = slice;
            var uri = new Uri(Path.GetFullPath(path));
            if (!uri.IsFile) throw new ArgumentException("Expected an audio file");
            request = UnityWebRequestMultimedia.GetAudioClip(uri, type);
            request.timeout = 30;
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
            if (clip) UnityEngine.Object.Destroy(clip);
        }
    }
}
