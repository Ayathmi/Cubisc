using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    /// <summary>Nonblocking portrait tracks in 1920 × 1080 stage coordinates, relative to bottom centre.</summary>
    public sealed partial class CastMotion
    {
        public const int MaxMs = 60000;
        internal static bool IsPreset(string value) =>
            value is "None" or "Fade" or "Left" or "Right" or "Up" or "Down";

        static (float x, float y) Travel(string direction) => direction switch
        {
            "Left" => (-240, 0),
            "Right" => (240, 0),
            "Up" => (0, 160),
            "Down" => (0, -160),
            _ => (0, 0)
        };

        public sealed partial class Item
        {
            internal readonly Step source;
            internal readonly int slot;
            public Portrait Actor => source.cast[slot];
            public bool Exiting { get; private set; }
            public bool ExitLit { get; private set; }
            public float X { get; private set; }
            public float Y { get; private set; }
            public float Opacity { get; private set; } = 1;
            internal bool Moving => elapsed < duration;
            public bool Playing => Moving || (!Exiting && Performing);

            internal float startX, startY, startAlpha;
            internal int duration;
            internal double elapsed;
            float targetX, targetY;

            internal Item(Step cast, int index, float x)
            {
                source = cast;
                slot = index;
                X = targetX = x;
                Y = targetY = Actor.offsetY;
                Activation = Actor.state == "Inactive" ? 0 : 1;
            }

            internal void Animate(float x, float y, float alpha, int ms, double time = 0)
            {
                startX = x;
                startY = y;
                startAlpha = alpha;
                duration = ms;
                elapsed = time;
                Tick(0);
            }

            internal void Enter(Item interrupted)
            {
                if (interrupted != null) Inherit(interrupted);
                if (Actor.enter == "None" || Actor.enterMs <= 0) return;
                var (dx, dy) = Travel(Actor.enter);
                Animate(interrupted?.X ?? X + dx, interrupted?.Y ?? Y + dy, interrupted?.Opacity ?? 0, Actor.enterMs);
            }

            internal void Exit(bool lit)
            {
                Light(lit, false);
                ExitLit = lit;
                Exiting = true;
                var (dx, dy) = Travel(Actor.exit);
                // Use the authored anchor, so repeatedly reversing direction cannot accumulate drift.
                targetX += dx;
                targetY += dy;
                Animate(X, Y, Opacity, Actor.exit == "None" ? 0 : Actor.exitMs);
            }

            internal void Continue(Item old, int reflow)
            {
                Inherit(old);
                if (Actor.state != old.Actor.state)
                {
                    // A row-to-row preview may not have drawn the previous row yet.
                    if (pending) Light(old.Actor.state != "Inactive", true);
                    Light(Actor.state != "Inactive", false);
                }
                // An expression swap or identical row preserves the original curve and clock.
                if (targetX == old.targetX && targetY == old.targetY)
                {
                    if (old.Moving) Animate(old.startX, old.startY, old.startAlpha, old.duration, old.elapsed);
                }
                else if (old.Moving || reflow > 0)
                {
                    int remaining = (int)Math.Ceiling(old.duration - old.elapsed);
                    Animate(old.X, old.Y, old.Opacity, Math.Max(remaining, reflow));
                }
            }

            internal void Tick(float ms)
            {
                Perform(ms);
                if (duration == 0 && !Exiting) return;
                elapsed = Math.Min(duration, elapsed + ms);
                float t = Moving ? (float)(elapsed / duration) : 1;
                t = t * t * (3 - 2 * t);
                X = (1 - t) * startX + t * targetX;
                Y = (1 - t) * startY + t * targetY;
                Opacity = (1 - t) * startAlpha + (Exiting ? 0 : t);
            }
        }

        readonly List<Item> items;
        public IReadOnlyList<Item> Items => items;
        public bool Playing { get; private set; }

        // A supplied row starts settled, for static previews and direct entry into the middle of a block.
        public CastMotion(Step settled = null) => items = Layout(settled);

        public static float Center(int index, int visibleCount, int spacing)
        {
            if (visibleCount <= 1) return 0;
            float pitch = Math.Max(96f / visibleCount, Math.Min(1920f / visibleCount + spacing,
                (1920f * .94f) / (visibleCount - 1)));
            return (index - (visibleCount - 1) * .5f) * pitch;
        }

        static List<Item> Layout(Step step)
        {
            var cast = step?.cast;
            if (cast == null) return new List<Item>();
            int count = 0;
            foreach (var actor in cast) if (actor != null && actor.state != "Hidden") ++count;
            var row = new List<Item>(count);
            for (int i = 0; i < cast.Count; ++i)
                if (cast[i] != null && cast[i].state != "Hidden")
                    row.Add(new Item(step, i, Center(row.Count, count, step.spacing)));
            return row;
        }

        /// <summary>Replace the row, matching actors by name. Removed actors leave using their last visible settings.</summary>
        public void Change(Step cast, string previousFocus = "")
        {
            var row = Layout(cast);
            var old = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (var item in items) old[item.Actor.name ?? ""] = item;
            var next = new HashSet<string>(StringComparer.Ordinal);
            int reflow = 0;
            foreach (var item in row)
            {
                string key = item.Actor.name ?? "";
                next.Add(key);
                if (!old.TryGetValue(key, out var prior) || prior.Exiting)
                {
                    item.Enter(prior);
                    reflow = Math.Max(reflow, item.duration);
                }
            }

            int keep = 0;
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                var actor = item.Actor;
                if (next.Contains(actor.name ?? "")) continue;
                if (!item.Exiting)
                {
                    if (item.Opacity <= 0) continue;
                    item.Exit(string.IsNullOrEmpty(previousFocus) ? actor.state != "Inactive" : previousFocus == actor.name);
                    reflow = Math.Max(reflow, item.duration);
                }
                if (item.Playing) items[keep++] = item;
            }
            items.RemoveRange(keep, items.Count - keep);
            Playing = keep > 0;
            foreach (var item in row)
            {
                if (old.TryGetValue(item.Actor.name ?? "", out var prior) && !prior.Exiting)
                    item.Continue(prior, Math.Min(300, reflow));
                items.Add(item);
                Playing |= item.Playing;
            }
        }

        public void Tick(float deltaSeconds)
        {
            if (!Playing || !(deltaSeconds > 0)) return;
            Playing = false;
            int keep = 0;
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                if (item.Playing) item.Tick(deltaSeconds * 1000f);
                if (item.Exiting && !item.Playing) continue;
                Playing |= item.Playing;
                if (keep != i) items[keep] = item;
                ++keep;
            }
            items.RemoveRange(keep, items.Count - keep);
        }

        // A track refers to a row by step ID, position and image ID. Never store actor names or asset paths.
        internal JArray Save()
        {
            JArray tracks = null;
            foreach (var item in items)
            {
                if (!item.Playing && !item.HasPose) continue;
                var track = new JObject {
                    ["castId"] = item.source.id, ["slot"] = item.slot, ["assetId"] = item.Actor.assetId,
                    ["out"] = item.Exiting, ["lit"] = item.ExitLit
                };
                if (item.Moving)
                {
                    track["ms"] = item.duration;
                    track["elapsed"] = item.elapsed;
                    track["x"] = item.startX;
                    track["y"] = item.startY;
                    track["alpha"] = item.startAlpha;
                }
                item.WritePose(track);
                (tracks ??= new JArray()).Add(track);
            }
            return tracks;
        }

        internal static CastMotion Read(Step cast, JToken data, IEnumerable<Node> nodes, HashSet<string> images)
        {
            var result = new CastMotion(cast);
            if (data == null) return result;
            InvalidDataException Invalid() => new InvalidDataException("存档立绘动效无效");
            double Number(JToken token, double min, double max, bool integer = false)
            {
                if (token?.Type != JTokenType.Integer && (integer || token?.Type != JTokenType.Float)) throw Invalid();
                double value = (double)token;
                if (!(value >= min && value <= max)) throw Invalid();
                return value;
            }
            if (cast == null || !(data is JArray tracks) || tracks.Count == 0) throw Invalid();
            var sources = new Dictionary<string, Step>(StringComparer.Ordinal);
            var actions = new Dictionary<string, Step>(StringComparer.Ordinal);
            foreach (var node in nodes)
                if (node.type == "Block")
                    foreach (var step in node.steps)
                        if (step.op == "SetCast") sources[step.id] = step;
                        else if (step.op == "AnimatePortrait") actions[step.id] = step;
            var byRow = new Dictionary<Step, Dictionary<int, Item>>();
            var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in result.items) active.Add(item.Actor.name);
            var restored = new HashSet<string>(StringComparer.Ordinal);
            var outgoing = new List<Item>();
            foreach (var entry in tracks)
            {
                if (!(entry is JObject t) || t["castId"]?.Type != JTokenType.String ||
                    !sources.TryGetValue((string)t["castId"], out var source) ||
                    t["out"]?.Type != JTokenType.Boolean || t["lit"]?.Type != JTokenType.Boolean ||
                    t["assetId"]?.Type != JTokenType.String) throw Invalid();
                if (!byRow.TryGetValue(source, out var slots))
                {
                    byRow.Add(source, slots = new Dictionary<int, Item>());
                    foreach (var actor in source == cast ? result.items : Layout(source)) slots.Add(actor.slot, actor);
                }
                int slot = (int)Number(t["slot"], 0, int.MaxValue, true);
                if (!slots.TryGetValue(slot, out var item) || (string)t["assetId"] != item.Actor.assetId ||
                    !restored.Add(item.Actor.name)) throw Invalid();
                if ((bool)t["out"])
                {
                    if (active.Contains(item.Actor.name) || item.Actor.exit == "None" || item.Actor.exitMs == 0) throw Invalid();
                    item.Exit((bool)t["lit"]);
                    outgoing.Add(item);
                }
                else if (source != cast || (bool)t["lit"]) throw Invalid();
                images.Add(item.Actor.assetId);
                if (t["ms"] != null || item.Exiting)
                {
                    int ms = (int)Number(t["ms"], 1, MaxMs, true);
                    double time = Number(t["elapsed"], 0, ms);
                    if (time >= ms) throw Invalid();
                    item.Animate((float)Number(t["x"], -1200, 1200), (float)Number(t["y"], -1240, 1240),
                        (float)Number(t["alpha"], 0, 1), ms, time);
                }
                item.ReadPose(t, actions, images);
                if (!item.Playing && !item.HasPose) throw Invalid();
                result.Playing |= item.Playing;
            }
            result.items.InsertRange(0, outgoing);
            return result;
        }
    }
}
