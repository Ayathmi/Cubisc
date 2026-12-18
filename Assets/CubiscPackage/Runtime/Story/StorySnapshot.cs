using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    public sealed partial class StoryRunner
    {
        public string Snapshot() => CaptureState(true).ToString(Formatting.Indented);

        internal JArray CaptureChoices(long before = long.MaxValue)
        {
            var history = new JArray();
            foreach (var selection in choices)
            {
                if (selection.visit >= before) break;
                history.Add(new JObject
                {
                    ["nodeId"] = selection.nodeId,
                    ["optionId"] = selection.optionId,
                    ["visit"] = selection.visit
                });
            }
            return history;
        }

        internal JObject CaptureState(bool withChoices)
        {
            if (Current == null || !string.IsNullOrEmpty(Error))
                throw new InvalidOperationException("当前没有可保存的剧情位置");
            // Whitelisted runtime state only. Never serialize authoring data, absolute
            // paths, localized text or native audio handles. String variables
            // contain the player's actual in-game values, in plain text.
            var vars = new JObject();
            foreach (var v in declarations.Values) vars[v.id] = live.Capture(v);
            var state = new JObject
            {
                ["saveVersion"] = 4,
                ["projectId"] = project.projectId,
                ["revisionId"] = project.revisionId,
                // Unsaved test projects have no numeric revision.
                ["contentVersion"] = project.revisionId == 0 ? project.contentVersion : "",
                ["cursor"] = new JObject
                {
                    ["nodeId"] = Current.id,
                    ["stepId"] = Step?.id ?? "",
                    ["phase"] = "running",
                    ["visit"] = Visit
                },
                ["vars"] = vars,
                ["visualAssetId"] = VisualAssetId,
                ["sceneAssetId"] = SceneAssetId,
                ["castId"] = Cast?.id ?? "",
                // Re-resolve the name from the dialogue and cast. A SetCast
                // after that dialogue intentionally has no active focus yet.
                ["focusActive"] = Focus.Length != 0,
                ["backgroundBoard"] = BackgroundBoard?.id ?? "",
                ["backgroundBoardMs"] = BackgroundBoardMs,
                ["backgroundVideo"] = BackgroundVideo?.id ?? "",
                ["backgroundVideoMs"] = BackgroundVideoMs,
                ["dialogVisible"] = DialogVisible,
                ["speechId"] = LastSpeech?.id ?? "",
                ["variantId"] = SpeechVariantId,
                ["speechVars"] = speechVars.DeepClone(),
                ["elapsedMs"] = ElapsedMs
            };
            if (Scene.Playing) state["sceneFade"] = Scene.Save();
            if (Cg.Playing) state["cgTransition"] = Cg.Save();
            if (Portraits.Save() is JArray tracks) state["portraitClips"] = tracks;
            if (withChoices) state["choices"] = CaptureChoices();
            return state;
        }

        static string Text(JToken value)
        {
            if (value?.Type != JTokenType.String) throw new InvalidDataException("存档字符串无效");
            return (string)value;
        }

        static long Number(JToken token)
        {
            if (token?.Type != JTokenType.Integer || !long.TryParse(token.ToString(), out long result))
                throw new InvalidDataException("存档数字无效");
            return result;
        }

        public void Restore(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > StorySaveStore.MaxBytes)
                throw new InvalidDataException("存档为空或过大");
            JObject state;
            using (var stream = new StringReader(json))
            using (var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 })
            {
                state = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException("存档含多余内容");
            }
            long revision = state["revisionId"] == null ? 0 : Number(state["revisionId"]);
            // A later revision can restore an earlier slot only if every stable reference
            // below is still valid. A display-only edit should never invalidate a slot.
            if (Number(state["saveVersion"]) != 4 || Text(state["projectId"]) != project.projectId ||
                revision < 0 || revision > project.revisionId ||
                (revision == 0 && Text(state["contentVersion"]) != project.contentVersion))
                throw new InvalidDataException("存档项目或内容版本不匹配，请先迁移存档");

            var cursor = state["cursor"] as JObject;
            var vars = state["vars"] as JObject;
            var history = state["choices"] as JArray;
            if (cursor == null || vars == null || history == null ||
                vars.Count != declarations.Count || Text(cursor["phase"]) != "running")
                throw new InvalidDataException("存档结构无效");

            // Verify the entire snapshot before modifying even a single live value.
            var loadedValues = new VariableSet();
            foreach (var v in declarations.Values) VariableSet.Read(v, vars[v.id], loadedValues);
            long visit = Number(cursor["visit"]);
            if (visit <= 0 || visit > long.MaxValue - InstructionLimit)
                throw new InvalidDataException("存档访问序号无效");
            var loadedChoices = new List<Selection>();
            long previous = 0;
            foreach (var value in history)
            {
                if (!(value is JObject item)) throw new InvalidDataException("存档选项内容无效");
                var owner = Resolve(Text(item["nodeId"]));
                string option = Text(item["optionId"]);
                long index = Number(item["visit"]);
                if (index <= previous || index >= visit || owner.type != "Choice" || !owner.options.Exists(o => o.id == option))
                    throw new InvalidDataException("存档选择历史无效");
                loadedChoices.Add(new Selection { nodeId = owner.id, optionId = option, visit = index });
                previous = index;
            }

            var loadedNode = Resolve(Text(cursor["nodeId"]));
            string stepId = Text(cursor["stepId"]);
            int indexInBlock = 0;
            Step loadedStep = null;
            var visible = new List<Option>();
            if (loadedNode.type == "Block")
            {
                indexInBlock = loadedNode.steps.FindIndex(s => s.id == stepId);
                if (indexInBlock < 0 || !StoryValidation.Presents(loadedNode.steps[indexInBlock].op))
                    throw new InvalidDataException("存档步骤已失效");
                loadedStep = loadedNode.steps[indexInBlock];
            }
            else if (stepId.Length != 0 || (loadedNode.type != "Choice" && loadedNode.type != "End"))
                throw new InvalidDataException("存档位置不是可恢复的步骤");
            if (loadedNode.type == "Choice")
            {
                foreach (var option in loadedNode.options)
                    if (Available(option, loadedValues, loadedNode)) visible.Add(option);
                if (visible.Count == 0) throw new InvalidDataException("存档位置没有可用选项");
            }

            string visual = Text(state["visualAssetId"]);
            string scene = Text(state["sceneAssetId"]);
            string castId = Text(state["castId"]);
            Step cast = null;
            if (castId.Length != 0)
            {
                foreach (var n in nodes.Values)
                {
                    if (n.type != "Block") continue;
                    cast = n.steps.Find(s => s.id == castId && s.op == "SetCast");
                    if (cast != null) break;
                }
                if (cast?.cast == null) throw new InvalidDataException("存档立绘指令已失效");
            }
            var images = new HashSet<string>(StringComparer.Ordinal);
            if (visual.Length != 0) images.Add(visual);
            if (scene.Length != 0) images.Add(scene);
            var fade = SceneFade.Read(scene, state["sceneFade"], images);
            var cg = CgTransition.Read(visual, state["cgTransition"], images);
            var portraits = CastMotion.Read(cast, state["portraitClips"], nodes.Values, images);
            if (cast != null)
                foreach (var actor in cast.cast)
                {
                    if (string.IsNullOrEmpty(actor?.assetId)) throw new InvalidDataException("存档立绘已失效");
                    images.Add(actor.assetId);
                }
            if (images.Count != 0)
            {
                foreach (var media in project.assets)
                    if (string.Equals(media.kind, "image", StringComparison.OrdinalIgnoreCase)) images.Remove(media.id);
                if (images.Count != 0) throw new InvalidDataException("存档图片已失效");
            }
            if (state["dialogVisible"] != null && state["dialogVisible"].Type != JTokenType.Boolean)
                throw new InvalidDataException("存档对话框状态无效");
            bool showDialog = state.Value<bool?>("dialogVisible") ?? true;
            string speechId = Text(state["speechId"]);
            Step speech = loadedStep?.op == "Say" ? loadedStep : null;
            Node speechOwner = null;
            if (speechId.Length != 0)
            {
                foreach (var n in nodes.Values)
                {
                    if (n.type != "Block") continue;
                    var line = n.steps.Find(s => s.op == "Say" && s.id == speechId);
                    if (line != null) { speech = line; speechOwner = n; break; }
                }
                if (speech?.id != speechId || (loadedStep?.op == "Say" && speech != loadedStep))
                    throw new InvalidDataException("存档对白已失效");
            }
            string variant = Text(state["variantId"]);
            if (!(state["speechVars"] is JObject inputs) ||
                (speechId.Length == 0 && (speech != null || variant.Length != 0 || inputs.Count != 0)))
                throw new InvalidDataException("存档对白变量无效");
            foreach (var item in inputs)
            {
                if (!declarations.TryGetValue(item.Key, out var declaration) ||
                    !StoryGraph.Visible(declaration, speechOwner?.parent))
                    throw new InvalidDataException("存档对白变量已失效");
                VariableSet.Read(declaration, item.Value);
            }
            string speaker = SavedSpeechText(project, state, true, speech, speechOwner);
            string lineText = SavedSpeechText(project, state, false, speech, speechOwner);
            if (state["focusActive"]?.Type != JTokenType.Boolean)
                throw new InvalidDataException("存档立绘聚焦状态无效");
            bool focused = (bool)state["focusActive"];
            string focus = focused ? ResolveFocus(cast, speech, speaker) : "";
            if (focused && focus.Length == 0) throw new InvalidDataException("存档立绘聚焦角色已失效");
            portraits.SetFocus(focus);
            var board = state["board"] as JObject;
            var time = state["elapsedMs"] ?? board?["timeMs"];
            long elapsed = time == null ? 0 : Number(time);
            if (elapsed < 0 || elapsed > int.MaxValue) throw new InvalidDataException("存档时间超出范围");
            if (loadedStep?.op == "PlayStoryboard")
            {
                var storyboard = project.boards.Find(b => b.id == loadedStep.boardId);
                if (storyboard == null || elapsed > storyboard.durationMs ||
                    (board != null && Text(board["id"]) != loadedStep.boardId))
                    throw new InvalidDataException("分镜位置无效");
            }

            Step Background(string key, string operation, out int ms)
            {
                string id = Text(state[key]);
                long timeMs = Number(state[key + "Ms"]);
                if (timeMs < 0 || timeMs > int.MaxValue || (id.Length == 0 && timeMs != 0))
                    throw new InvalidDataException("后台播放位置无效");
                ms = (int)timeMs;
                if (id.Length == 0) return null;
                if (loadedStep?.op == operation) throw new InvalidDataException("重复的播放层");
                foreach (var n in nodes.Values)
                {
                    if (n.type != "Block") continue;
                    var s = n.steps.Find(item => item.id == id && item.op == operation && item.background);
                    if (s == null) continue;
                    if (operation == "PlayStoryboard" && project.boards.Exists(b => b.id == s.boardId && timeMs <= b.durationMs))
                        return s;
                    if (operation == "PlayVideo" && project.assets.Exists(a => a.id == s.assetId && a.kind == "video"))
                        return s;
                }
                throw new InvalidDataException("后台播放指令已失效");
            }
            var sequence = Background("backgroundBoard", "PlayStoryboard", out int sequenceMs);
            var video = Background("backgroundVideo", "PlayVideo", out int videoMs);
            Current = loadedNode;
            Step = loadedStep;
            stepIndex = indexInBlock;
            Options.Clear();
            Options.AddRange(visible);
            live.CopyFrom(loadedValues);
            choices.Clear();
            choices.AddRange(loadedChoices);
            Cg = cg;
            Scene = fade;
            Portraits = portraits;
            Cast = cast;
            Focus = focus;
            BackgroundBoard = sequence;
            BackgroundBoardMs = sequenceMs;
            BackgroundVideo = video;
            BackgroundVideoMs = videoMs;
            DialogVisible = showDialog;
            LastSpeech = speech;
            SpeechVariantId = variant;
            speechVars = inputs;
            SpeechText = lineText;
            SpeechSpeaker = speaker;
            ElapsedMs = (int)elapsed;
            Visit = visit;
            Error = "";
        }
    }
}
