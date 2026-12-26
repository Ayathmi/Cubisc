using System;
using System.Collections.Generic;
using System.IO;
using Cubisc.Story;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Cubisc.Presentation
{
    // Fast-forward stops on a previously unseen dialogue variant. Store IDs only,
    // without interpolated variables or text. Loading a past slot preserves progress.
    sealed class ReadHistory
    {
        readonly StorySaveStore saves;
        readonly string projectId;
        readonly HashSet<string> seen;
        const int MaxBytes = 16 << 20;
        int pending;

        public ReadHistory(StorySaveStore saves, string projectId)
        {
            this.saves = saves;
            this.projectId = projectId;
            seen = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var path = saves.ReadHistoryPath(projectId);
                if (File.Exists(path))
                {
                    // Avoid reflection-based collection wrappers that can be stripped on IL2CPP.
                    using var text = new StringReader(StoryFiles.ReadUtf8(path, MaxBytes));
                    using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 2 };
                    foreach (var item in JArray.Load(reader))
                        if (item.Type == JTokenType.String) seen.Add((string)item);
                }
            }
            catch (Exception e) when (Recoverable(e)) { Debug.LogWarning(e.Message); }
        }

        static bool Recoverable(Exception error) => error is IOException or UnauthorizedAccessException
            or InvalidDataException or JsonException;

        static string Key(StoryRunner run) => run.Step.id.Length + ":" + run.Step.id + run.SpeechVariantId;
        public bool Contains(StoryRunner run) => seen.Contains(Key(run));

        public void Mark(StoryRunner run)
        {
            if (seen.Add(Key(run)) && ++pending >= 64) Flush();
        }

        public void Flush()
        {
            if (pending == 0) return;
            pending = 0;
            try { StoryFiles.WriteUtf8(saves.ReadHistoryPath(projectId), new JArray(seen).ToString(Formatting.None), MaxBytes); }
            catch (Exception e) when (Recoverable(e)) { Debug.LogWarning(e.Message); }
        }
    }
}
