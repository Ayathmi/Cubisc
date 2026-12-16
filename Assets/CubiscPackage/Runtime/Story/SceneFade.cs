using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    /// <summary>Non-blocking backdrop clock. Presentation ticks it while the stage is playing.</summary>
    public sealed class SceneFade
    {
        public const int MaxMs = 60000;
        int fadeInMs, fadeOutMs;
        double elapsed;
        // Usually one image. An interrupted dissolve retains the exact visible mix
        // instead of flashing the unfinished destination at full brightness.
        readonly List<(string id, float weight)> sources = new List<(string, float)>();
        public string AssetId { get; private set; }
        public int ElapsedMs => (int)elapsed;
        public bool Playing => elapsed < fadeInMs || sources.Count != 0;
        public float Opacity => AssetId.Length == 0 ? 0 : elapsed >= fadeInMs ? 1 : (float)(elapsed / fadeInMs);
        public int SourceCount => sources.Count;
        public string SourceId(int index) => sources[index].id;
        public float SourceWeight(int index) => sources[index].weight * Remaining;
        float Remaining => elapsed >= fadeOutMs ? 0 : Math.Min(1 - Opacity, 1 - (float)(elapsed / fadeOutMs));

        public SceneFade(string assetId = "") => AssetId = assetId ?? "";

        public void Change(Step command, DialogueSkin defaults)
        {
            string next = command.assetId ?? "";
            if (next == AssetId) return;
            float previous = Opacity;
            for (int i = sources.Count - 1; i >= 0; --i)
            {
                var (id, _) = sources[i];
                float weight = SourceWeight(i);
                if (id == AssetId) { previous += weight; sources.RemoveAt(i); }
                else if (weight < .00001f) sources.RemoveAt(i);
                else sources[i] = (id, weight);
            }
            if (previous > 0) sources.Add((AssetId, previous));
            AssetId = next;
            elapsed = 0;
            fadeInMs = next.Length == 0 ? 0 : command.fadeInMs >= 0 ? command.fadeInMs : defaults?.sceneFadeInMs ?? 0;
            fadeOutMs = command.fadeOutMs >= 0 ? command.fadeOutMs : defaults?.sceneFadeOutMs ?? 0;
            if (Remaining <= 0) sources.Clear();
        }

        public void Tick(float deltaSeconds)
        {
            if (!Playing || !(deltaSeconds > 0)) return;
            elapsed = Math.Min(Math.Max(fadeInMs, sources.Count == 0 ? 0 : fadeOutMs), elapsed + deltaSeconds * 1000f);
            if (Remaining <= 0) sources.Clear();
        }

        internal JObject Save()
        {
            var previous = new JArray();
            foreach (var (id, weight) in sources)
                previous.Add(new JObject { ["assetId"] = id, ["weight"] = weight });
            return new JObject
            {
                ["inMs"] = fadeInMs, ["outMs"] = fadeOutMs, ["elapsedMs"] = ElapsedMs, ["previous"] = previous
            };
        }

        internal static SceneFade Read(string scene, JToken data, HashSet<string> images)
        {
            var fade = new SceneFade(scene);
            if (data == null) return fade;
            InvalidDataException Invalid() => new InvalidDataException("存档背景过渡无效");
            int Milliseconds(string key)
            {
                var token = data[key];
                if (token?.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out int ms) || ms < 0 || ms > MaxMs)
                    throw Invalid();
                return ms;
            }
            if (!(data is JObject) || !(data["previous"] is JArray previous)) throw Invalid();
            fade.fadeInMs = Milliseconds("inMs");
            fade.fadeOutMs = Milliseconds("outMs");
            fade.elapsed = Milliseconds("elapsedMs");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            double total = 0;
            foreach (var item in previous)
            {
                if (!(item is JObject) || item["assetId"]?.Type != JTokenType.String ||
                    item["weight"]?.Type != JTokenType.Float && item["weight"]?.Type != JTokenType.Integer) throw Invalid();
                string id = (string)item["assetId"];
                float weight = (float)item["weight"];
                if (string.IsNullOrEmpty(id) || !seen.Add(id) || !(weight > 0 && weight <= 1)) throw Invalid();
                images.Add(id);
                total += weight;
                fade.sources.Add((id, weight));
            }
            if (total > 1.0001 || !fade.Playing || scene.Length == 0 && fade.fadeInMs != 0 ||
                fade.sources.Count != 0 && fade.Remaining <= 0) throw Invalid();
            return fade;
        }
    }
}
