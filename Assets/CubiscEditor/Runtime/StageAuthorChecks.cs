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
                SetImage(detail, "Cast.Add", actor);
                Tap(detail, "Portrait.State");
                Tap(popup, "非活动");
                Require(cast.cast.Count == 2 && cast.cast[0].height == 71 && cast.spacing == -90, "cast setup");
                Tap(inspectorContent.Find("Portrait.0"), "next");
                Require(cast.cast[1].name == "甲" && cast.cast[1].state == "Inactive", "portrait order and state");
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
                Debug.Log("CUBISC_STAGE_AUTHOR_PASS");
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
