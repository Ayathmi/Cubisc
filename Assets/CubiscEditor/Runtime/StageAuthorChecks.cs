#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // The opt-in Player check gets its own workspace, media and history.
        async UniTask CheckStageAuthoring(Func<string, UniTask> capture)
        {
            var original = P;
            var previousStore = store;
            var previousFolder = folder;
            var previousSection = section;
            var previousSelection = current;
            var savedUndo = undo.ToArray();
            var savedRedo = redo.ToArray();
            var snapshot = baseline;
            var pending = dirty;
            var deadline = saveTime;
            void Require(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException("Stage authoring check: " + reason);
            }
            void Tap(Transform root, string key)
            {
                var button = root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == key);
                Require(button, "button " + key);
                button.onClick.Invoke();
            }
            void Type(Transform root, string key, string value)
            {
                var field = root.GetComponentsInChildren<InputField>().First(f => f.name == key);
                field.SetTextWithoutNotify(value);
                field.onEndEdit.Invoke(value);
            }
            Media IconFixture(string id)
            {
                var icon = Resources.Load<Texture2D>("CubiscUI/" + id);
                var target = RenderTexture.GetTemporary(128, 128, 0, RenderTextureFormat.ARGB32);
                var previous = RenderTexture.active;
                var copy = new Texture2D(128, 128, TextureFormat.RGBA32, false);
                string file = Path.Combine(store.Root, id + ".png");
                try
                {
                    Graphics.Blit(icon, target);
                    RenderTexture.active = target;
                    copy.ReadPixels(new Rect(0, 0, 128, 128), 0, 0, false);
                    copy.Apply(false, false);
                    File.WriteAllBytes(file, copy.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(target);
                    Destroy(copy);
                }
                var media = store.ImportAsset(folder, file);
                P.assets.Add(media);
                return media;
            }
            try
            {
                store = new WorkspaceStore(Path.Combine(previousStore.Root, "StageCheck-" + ID()));
                Project = NewStory("界面与立绘");
                folder = store.Create(P);
                var block = N("scene");
                block.steps.Clear();
                var bg = IconFixture("cmdSetScene");
                var actor = IconFixture("cmdSetCast");
                var panel = IconFixture("skin");
                baseline = EditSnapshot(P);
                undo.Clear();
                redo.Clear();
                SelectOnly(block.id);
                section = "skin";
                EditorPage();
                void SetImage(Transform root, string key, Media item)
                {
                    Tap(root, key);
                    Tap(popup, "Image." + item.id);
                }
                AddStep(block);
                Tap(popup, "Insert.SetScene");
                SetImage(detail, "Scene.Image", bg);
                Type(sidebar, "Skin.FadeIn", "480");
                Type(sidebar, "Skin.FadeOut", "720");
                Tap(detail, "Scene.FadeIn.Mode");
                Require(block.steps[0].fadeInMs == 480, "copy project fade");
                Type(detail, "Scene.FadeIn", "1000");
                Tap(detail, "Scene.FadeOut.Mode");
                Tap(detail, "Scene.FadeOut.Mode");
                Require(block.steps[0].fadeOutMs == -1 && P.ui.sceneFadeOutMs == 720, "restore inherited fade");
                Tap(detail, "Scene.Preview");
                Tap(popup, "Scene.Replay");
                Require(popup.GetComponentsInChildren<RawImage>().Any(i => i.name == "Background" && i.color.a == 0), "replay fade");
                Dismiss();
                AddStep(block);
                Tap(popup, "Insert.SetCast");
                var cast = block.steps[1];
                Type(detail, "Cast.Spacing", "-90");
                SetImage(detail, "Cast.Add", actor);
                Type(detail, "Portrait.Name", "甲");
                Type(detail, "Portrait.Height", "71");
                Type(detail, "Portrait.OffsetY", "-60");
                Tap(detail, "Portrait.Enter");
                Tap(popup, "从左滑入");
                Type(detail, "Portrait.EnterMs", "450");
                Tap(detail, "Portrait.Exit");
                Tap(popup, "向下滑出");
                Type(detail, "Portrait.ExitMs", "650");
                SetImage(detail, "Cast.Add", actor);
                Tap(detail, "Portrait.State");
                Tap(popup, "非活动");
                Require(cast.cast.Count == 2 && cast.cast[0].height == 71 && cast.spacing == -90, "cast setup");
                Tap(inspectorContent.Find("Portrait.0"), "next");
                Require(cast.cast[1].name == "甲" && cast.cast[1].state == "Inactive", "portrait order and state");
                var edited = cast.cast[1];
                Require(edited.offsetY == -60 && edited.enter == "Left" && edited.enterMs == 450 &&
                    edited.exit == "Down" && edited.exitMs == 650, "individual portrait animation settings");
                Tap(detail, "Cast.Preview");
                RawImage Sample() => popup.GetComponentsInChildren<RawImage>().Single(i => i.name == "Portrait.甲");
                Tap(popup, "Cast.Enter");
                Require(Sample().color.a == 0, "entrance replay");
                Tap(popup, "Cast.Exit");
                Require(Sample().color.a == 1 && Mathf.Abs(Sample().rectTransform.anchoredPosition.y -
                    648 * (-60f / 1080 - .035f)) < .1f, "exit replay keeps offset and inactive drop");
                Dismiss();
                Tap(detail, "Cast.Follow");
                Require(!cast.followSpeaker, "speaker tracking");
                AddStep(block);
                Tap(popup, "Insert.Say");
                Tap(detail, "沿用立绘设置");
                Tap(popup, "甲");
                Require(block.steps[2].focus == "甲", "focus override");
                SetImage(sidebar, "Skin.Dialog", panel);
                SetImage(sidebar, "Skin.Option", panel);
                SetImage(sidebar, "Skin.Hover", panel);
                Type(sidebar, "Skin.FontSize", "32");
                Type(sidebar, "Skin.TextColor", "#c3ddee");
                Require(P.ui.fontSize == 32 && P.ui.textColor == "C3DDEE", "skin values");
                Require(ReferencesFor("asset", bg.id).Count == 1 && ReferencesFor("asset", actor.id).Count == 2 &&
                    ReferencesFor("asset", panel.id).Count == 3, "image references");
                var run = new StoryRunner(P);
                run.TickScene(.5f);
                Require(run.SceneOpacity == .5f, "custom fade");
                Require(run.Focus == "甲" && run.Cast == cast && run.SceneAssetId == bg.id, "authored runtime");
                Require(StoryGraph.Validate(P).Count == 0, "valid authored data");
                revealCommand = cast.id;
                Inspector();
                Tap(sidebar, "Skin.Preview");
                Require(popup.GetComponentsInChildren<RawImage>().Any(i => i.name == "Dialogue" && i.texture == LoadImage(panel.id)),
                    "dialogue skin sample");
                Tap(popup, "Sample.Mode.2");
                Require(popup.GetComponentsInChildren<RawImage>().Count(i => i.name.StartsWith("Option.") && i.texture == LoadImage(panel.id)) == 2,
                    "choice skin sample");
                Dismiss();
                History(false);
                Require(P.ui.textColor == "FFFFFF", "undo color");
                History(true);
                Require(P.ui.textColor == "C3DDEE", "redo color");
                if (capture != null) await capture("StageAuthoring");
                AddStep(N("scene"));
                Tap(popup, "Insert.AnimatePortrait");
                Tap(detail, "Action.Actor");
                Tap(popup, "甲");
                Tap(detail, "Action.Preset");
                Tap(popup, "翻转");
                Type(detail, "Action.Duration", "480");
                SetImage(detail, "Action.Swap", panel);
                var action = N("scene").steps.Last();
                Require(action.op == "AnimatePortrait" && action.animation == "Flip" && action.durationMs == 480 &&
                    action.actorName == "甲" && action.assetId == panel.id, "author flip and artwork");
                Require(ReferencesFor("asset", panel.id).Count == 4, "flip counted as an image reference");
                History(false);
                Require(N("scene").steps.Last().assetId == "", "undo flip swap");
                History(true);
                Require(N("scene").steps.Last().assetId == panel.id, "redo flip swap");
                revealCommand = N("scene").steps.Last().id;
                Inspector();
                if (capture != null) await capture("PortraitAction");
                Tap(detail, "Action.Preview");
                Tap(popup, "Action.Replay");
                Require(Sample().texture == LoadImage(actor.id), "flip starts with original image");
                float untilSwap = Time.realtimeSinceStartup + 3;
                while (Sample().texture != LoadImage(panel.id) && Time.realtimeSinceStartup < untilSwap)
                    await UniTask.NextFrame();
                Require(Sample().texture == LoadImage(panel.id), "flip replaces image");
                Dismiss();
                Tap(detail, "Action.Preset");
                Tap(popup, "站起");
                Require(N("scene").steps.Last().assetId == "", "release flip image on preset change");
                Tap(detail, "Action.Preview");
                Require(Mathf.Abs(Mathf.DeltaAngle(0, Sample().rectTransform.localEulerAngles.z) + 88) < .1f, "stand begins lying down");
                Dismiss();
                Debug.Log("CUBISC_PORTRAIT_ACTION_PASS authoring, undo/redo, preview, flip swap and stand");
                Debug.Log("CUBISC_STAGE_AUTHOR_PASS offsets, entry and exit settings, preview replay and skins");
            }
            finally
            {
                Dismiss();
                Project = original;
                store = previousStore;
                folder = previousFolder;
                baseline = snapshot;
                dirty = pending;
                saveTime = deadline;
                undo.Clear(); undo.AddRange(savedUndo);
                redo.Clear(); redo.AddRange(savedRedo);
                section = previousSection;
                SelectOnly(previousSelection);
                EditorPage();
            }
        }
    }
}
#endif
