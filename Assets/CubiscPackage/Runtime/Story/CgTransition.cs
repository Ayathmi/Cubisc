using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    /// <summary>Non-blocking CG layer. The story owns both image IDs and the clock, never the textures.</summary>
    public sealed class CgTransition
    {
        public const int MaxMs = 60000;
        public static bool ValidPreset(string value) =>
            value is "None" or "Checker" or "Brush" or "Black" or "White" or "Radial" or "Horizontal" or "Vertical";

        double elapsed;
        public string AssetId { get; private set; } = "";
        public string PreviousId { get; private set; } = "";
        public string Preset { get; private set; } = "None";
        public int DurationMs { get; private set; }
        public int ElapsedMs => (int)elapsed;
        public bool Playing => elapsed < DurationMs;
        public float Progress => Playing ? (float)(elapsed / DurationMs) : 1;
        public string VisibleId => AssetId.Length == 0 ? PreviousId : AssetId;

        internal void Set(string assetId)
        {
            AssetId = assetId ?? "";
            PreviousId = "";
            Preset = "None";
            DurationMs = 0;
            elapsed = 0;
        }

        internal void Change(Step step)
        {
            string next = step.op == "ShowCG" ? step.assetId ?? "" : "";
            if (step.durationMs <= 0 || step.cgTransition == "None")
            {
                Set(next);
                return;
            }
            if (next == AssetId) return;
            // A rapid advance can reverse a reveal while it is still on-screen.
            // Complement its progress to start with exactly the same mask.
            bool reverse = Playing && next == PreviousId && step.cgTransition == Preset &&
                (next.Length == 0 || AssetId.Length == 0);
            double start = reverse ? (1 - elapsed / DurationMs) * step.durationMs : 0;
            PreviousId = AssetId;
            AssetId = next;
            Preset = step.cgTransition;
            DurationMs = step.durationMs;
            elapsed = start;
            if (!Playing) Set(next);
        }

        public void Tick(float deltaSeconds)
        {
            if (!Playing || !(deltaSeconds > 0)) return;
            elapsed += deltaSeconds * 1000f;
            if (!Playing) Set(AssetId);
        }

        internal JObject Save() => new JObject
        {
            ["previousId"] = PreviousId, ["preset"] = Preset,
            ["durationMs"] = DurationMs, ["elapsedMs"] = ElapsedMs
        };

        internal static CgTransition Read(string visual, JToken data, HashSet<string> images)
        {
            var state = new CgTransition { AssetId = visual };
            if (data == null) return state;
            InvalidDataException Invalid() => new InvalidDataException("存档 CG 动效无效");
            if (data is not JObject || data["previousId"]?.Type != JTokenType.String ||
                data["preset"]?.Type != JTokenType.String || data["durationMs"]?.Type != JTokenType.Integer ||
                data["elapsedMs"]?.Type != JTokenType.Integer ||
                !int.TryParse(data["durationMs"].ToString(), out int duration) ||
                !int.TryParse(data["elapsedMs"].ToString(), out int ms) ||
                duration < 1 || duration > MaxMs || ms < 0 || ms >= duration) throw Invalid();
            state.Preset = (string)data["preset"];
            state.PreviousId = (string)data["previousId"];
            if (!ValidPreset(state.Preset) || state.Preset == "None" || state.PreviousId == visual) throw Invalid();
            if (state.PreviousId.Length > 0) images.Add(state.PreviousId);
            state.DurationMs = duration;
            state.elapsed = ms;
            return state;
        }
    }
}
