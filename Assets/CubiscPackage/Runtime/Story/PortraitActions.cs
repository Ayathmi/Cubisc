using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    public sealed partial class CastMotion
    {
        public const int FocusMs = 180;
        public static bool IsAction(string preset) =>
            preset is "Jump" or "Fall" or "Stand" or "LeanLeft" or "LeanRight" or "Restore" or "Flip";

        public static int ActionDuration(string preset) => preset switch
        {
            "Fall" => 880,
            "Stand" => 560,
            "Jump" => 480,
            "Flip" => 400,
            _ => 300
        };

        // Other routes may reach this block with a different cast. Never summon
        // a hidden character or restart its exit to run an action.
        public bool Play(Step command)
        {
            if (!IsAction(command.animation) || command.durationMs < 0 || command.durationMs > MaxMs)
                throw new InvalidOperationException("立绘动画预设无效");
            foreach (var item in items)
            {
                if (item.Exiting || item.Actor.name != command.actorName) continue;
                item.StartAction(command);
                Playing |= item.Playing;
                return true;
            }
            return false;
        }

        public void SetFocus(string name, bool immediate = false)
        {
            bool solo = false;
            if (!string.IsNullOrWhiteSpace(name))
                foreach (var item in items)
                    if (!item.Exiting && item.Actor.name == name) { solo = true; break; }

            Playing = false;
            foreach (var item in items)
            {
                if (!item.Exiting)
                    item.Light(solo ? item.Actor.name == name : item.Actor.state != "Inactive", immediate);
                Playing |= item.Playing;
            }
        }

        public sealed partial class Item
        {
            // Independent channels let a speaking character jump while turning
            // or righting a tilted pose, without interrupting the row layout.
            public float Activation { get; private set; }
            public float Angle { get; private set; }
            public float Lift { get; private set; }
            public float ScaleX { get; private set; } = 1;
            public string ImageId => replacement?.assetId ?? Actor.assetId;

            bool pending = true, active;
            double lightTime = FocusMs;
            float lightFrom;
            Step replacement;
            ActionTrack rotation, jump, flip;
            bool Performing => lightTime < FocusMs || rotation.Running || jump.Running || flip.Running;
            internal bool HasPose => Angle != 0 || ScaleX != 1 || replacement != null;

            struct ActionTrack
            {
                public Step command;
                public double time;
                public float from;
                public bool Running => command != null && time < command.durationMs;
                public ActionTrack(Step command, float from = 0, double time = 0)
                {
                    this.command = command;
                    this.from = from;
                    this.time = time;
                }
                public float Tick(float ms)
                {
                    time = Math.Min(command.durationMs, time + ms);
                    return Running ? (float)(time / command.durationMs) : 1;
                }
            }

            static float Smooth(float t) => t * t * (3 - 2 * t);
            static float Mix(float a, float b, float t) => (1 - t) * a + t * b;

            internal void Light(bool lit, bool immediate)
            {
                if (immediate || pending)
                {
                    active = lit;
                    Activation = lit ? 1 : 0;
                    lightTime = FocusMs;
                    pending = false;
                }
                else if (active != lit)
                {
                    active = lit;
                    lightFrom = Activation;
                    lightTime = lightFrom == (lit ? 1 : 0) ? FocusMs : 0;
                }
            }

            void Inherit(Item old)
            {
                pending = old.pending;
                active = old.active;
                lightTime = old.lightTime;
                lightFrom = old.lightFrom;
                Activation = old.Activation;
                rotation = old.rotation;
                jump = old.jump;
                Angle = old.Angle;
                Lift = old.Lift;
                if (Actor.assetId == old.Actor.assetId)
                {
                    flip = old.flip;
                    ScaleX = old.ScaleX;
                    replacement = old.replacement;
                }
            }

            internal void StartAction(Step command)
            {
                switch (command.animation)
                {
                    case "Jump": jump = new ActionTrack(command, Lift); break;
                    case "Flip": flip = new ActionTrack(command, ScaleX); break;
                    default: rotation = new ActionTrack(command, Angle); break;
                }
                Perform(0);
            }

            static float Rotation(string preset, float from, float t)
            {
                if (preset == "Fall")
                {
                    // Two increasingly strong sways, then accelerate towards the floor.
                    if (t < .48f)
                    {
                        float phase = t / .48f;
                        float sway = 14 * phase * (float)Math.Sin(phase * 4 * Math.PI);
                        return Mix(from, 0, Smooth(phase)) + sway;
                    }
                    float drop = (t - .48f) / .52f;
                    return t >= 1 ? -88 : -88 * drop * drop;
                }
                float target = preset == "LeanLeft" ? 13 : preset == "LeanRight" ? -13 : 0;
                return Mix(from, target, Smooth(t));
            }

            void Perform(float ms)
            {
                if (lightTime < FocusMs)
                {
                    lightTime = Math.Min(FocusMs, lightTime + ms);
                    Activation = Mix(lightFrom, active ? 1 : 0, Smooth((float)(lightTime / FocusMs)));
                }
                if (rotation.command != null)
                {
                    float t = rotation.Tick(ms);
                    Angle = Rotation(rotation.command.animation, rotation.from, t);
                    if (!rotation.Running && Angle == 0) rotation = default;
                }
                if (jump.command != null)
                {
                    float t = jump.Tick(ms);
                    // Ballistic arc, including an interrupted jump's actual starting height.
                    float phase = 2 * t - 1;
                    Lift = 120 - (t < .5f ? 120 - jump.from : 120) * phase * phase;
                    if (!jump.Running) jump = default;
                }
                if (flip.command != null)
                {
                    float t = flip.Tick(ms);
                    bool swap = !string.IsNullOrEmpty(flip.command.assetId);
                    if (t >= .5f && swap) replacement = flip.command;
                    float target = swap || flip.from < 0 ? 1 : -1;
                    float side = t < .5f ? flip.from : target;
                    ScaleX = t == .5f ? 0 : side * (float)Math.Abs(Math.Cos(Math.PI * t));
                    if (!flip.Running && target == 1) flip = default;
                }
            }

            internal void WritePose(JObject data)
            {
                if (lightTime < FocusMs)
                {
                    data["focusFrom"] = lightFrom;
                    data["focusOn"] = active;
                    data["focusTime"] = lightTime;
                }
                if (replacement != null) data["swap"] = replacement.id;
                void Write(string key, ActionTrack track)
                {
                    if (track.command == null) return;
                    data[key] = new JObject { ["id"] = track.command.id, ["from"] = track.from, ["time"] = track.time };
                }
                Write("turn", rotation);
                Write("jump", jump);
                Write("flip", flip);
            }

            internal void ReadPose(JObject data, Dictionary<string, Step> actions, HashSet<string> images)
            {
                InvalidDataException Invalid() => new InvalidDataException("存档立绘动效无效");
                double Number(JToken token, double min, double max)
                {
                    if (token?.Type != JTokenType.Integer && token?.Type != JTokenType.Float) throw Invalid();
                    double v = (double)token;
                    if (!(v >= min && v <= max)) throw Invalid();
                    return v;
                }
                Step Command(JToken id, string channel)
                {
                    if (id?.Type != JTokenType.String || !actions.TryGetValue((string)id, out var step)
                        || step.actorName != Actor.name || !IsAction(step.animation)) throw Invalid();
                    var actual = step.animation switch { "Jump" => "jump", "Flip" => "flip", _ => "turn" };
                    if (channel != actual) throw Invalid();
                    if (!string.IsNullOrEmpty(step.assetId)) images.Add(step.assetId);
                    return step;
                }
                ActionTrack Read(string key, float min, float max)
                {
                    if (data[key] == null) return default;
                    if (!(data[key] is JObject t)) throw Invalid();
                    var step = Command(t["id"], key);
                    return new ActionTrack(step, (float)Number(t["from"], min, max), Number(t["time"], 0, step.durationMs));
                }
                if (data["focusTime"] != null)
                {
                    pending = false;
                    lightTime = Number(data["focusTime"], 0, FocusMs);
                    if (lightTime >= FocusMs || data["focusOn"]?.Type != JTokenType.Boolean) throw Invalid();
                    lightFrom = (float)Number(data["focusFrom"], 0, 1);
                    active = (bool)data["focusOn"];
                }
                if (data["swap"] != null)
                {
                    replacement = Command(data["swap"], "flip");
                    if (string.IsNullOrEmpty(replacement.assetId)) throw Invalid();
                }
                rotation = Read("turn", -90, 90);
                jump = Read("jump", 0, 120);
                flip = Read("flip", -1, 1);
                Perform(0);
            }
        }
    }
}
