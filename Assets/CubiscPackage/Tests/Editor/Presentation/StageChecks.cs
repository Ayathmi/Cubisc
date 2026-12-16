using System;
using System.Collections.Generic;
using Cubisc.Story;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cubisc.Presentation.Tests
{
    public static class StageChecks
    {
        [MenuItem("Cubisc/Tests/Presentation")]
        static void CheckFromMenu() => Debug.Log(Run());

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Cubisc Presentation: " + message);
        }

        static void Near(float actual, float expected, string name) =>
            Check(Math.Abs(actual - expected) < .002f, name + ": " + actual + " vs " + expected);

        static void CheckFades(RectTransform root, Func<string, Texture2D> resolve, Font font)
        {
            var block = new Node { id = "room", next = "end", steps =
            {
                new Step { id = "in", op = "SetScene", assetId = "port" },
                new Step { id = "a", text = "One" },
                new Step { id = "same", op = "SetScene", assetId = "port" },
                new Step { id = "b", text = "Two" },
                new Step { id = "change", op = "SetScene", assetId = "face", fadeInMs = 500, fadeOutMs = 500 },
                new Step { id = "c", text = "Three" },
                new Step { id = "clear", op = "SetScene" },
                new Step { id = "d", text = "Four" },
                new Step { id = "cut", op = "SetScene", assetId = "port", fadeInMs = 0 },
                new Step { id = "e", text = "Five" },
                new Step { id = "off", op = "SetScene", fadeOutMs = 0 }
            } };
            var story = new StoryProject
            {
                projectId = "fade", entry = "start",
                nodes = { new Node { id = "start", type = "Entry", next = "room" }, block, new Node { id = "end", type = "End" } },
                assets = { new Media { id = "port", kind = "image", path = "port.png" },
                           new Media { id = "face", kind = "image", path = "face.png" } }
            };
            story.ui.sceneFadeInMs = 1000;
            story.ui.sceneFadeOutMs = 250;
            Check(StoryGraph.Validate(story).Count == 0, "valid scene transitions");
            var run = new StoryRunner(story);
            DialogueStage Paint(out RectTransform surface)
            {
                surface = (RectTransform)new GameObject("Fade", typeof(RectTransform)).transform;
                surface.SetParent(root, false);
                surface.sizeDelta = new Vector2(640, 360);
                var stage = new DialogueStage(surface, story.ui, resolve, font);
                stage.DrawScene(run);
                return stage;
            }
            var display = Paint(out var viewport);
            var image = viewport.Find("Scene/Background").GetComponent<RawImage>();
            Near(image.color.a, 0, "scene starts transparent");
            display.TickScene(.5f);
            Near(image.color.a, .5f, "project fade in");
            run.Advance();
            display = Paint(out viewport);
            Near(viewport.Find("Scene/Background").GetComponent<RawImage>().color.a, .5f, "redraw and same image keep time");
            display.TickScene(.5f);
            Check(run.SceneOpacity == 1 && !run.Scene.Playing, "fade completes");
            run.Advance();
            display = Paint(out viewport);
            display.TickScene(.25f);
            Near(viewport.Find("Scene/Background").GetComponent<RawImage>().color.a, .5f, "override fade in");
            Near(viewport.Find("Scene/Previous.0").GetComponent<RawImage>().color.a, 1, "no black dip during dissolve");
            run.Advance();
            run.TickScene(.125f);
            var saved = run.Snapshot();
            run.TickScene(1);
            run.Restore(saved);
            display = Paint(out viewport);
            Check(run.SceneAssetId == "" && run.Scene.SourceCount == 2 && run.SceneElapsedMs == 125, "restore interrupted dissolve");
            var front = viewport.Find("Scene/Previous.1").GetComponent<RawImage>();
            var back = viewport.Find("Scene/Previous.0").GetComponent<RawImage>();
            Near(front.color.a, .25f, "project fade out");
            Near(back.color.a * (1 - front.color.a), .25f, "old image contribution");
            display.TickScene(.125f);
            Check(!front.enabled && !back.enabled && !run.Scene.Playing, "finished fade releases layers");
            run.Advance();
            Check(run.SceneOpacity == 1 && !run.Scene.Playing, "instant in");
            run.Advance();
            Check(!run.Scene.Playing && run.SceneOpacity == 0 && run.Ended, "instant out");
            var direct = new StoryRunner(story, "room", "change");
            Check(direct.Scene.SourceId(0) == "port" && direct.SceneOpacity == 0, "rehearsal settles prior scenes");
            block.steps[0].fadeInMs = -2;
            story.ui.sceneFadeOutMs = SceneFade.MaxMs + 1;
            Check(StoryGraph.Validate(story).Count == 2, "validate override and project default");
        }

        public static string Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode for this check.");
            var root = EditorUtility.CreateGameObjectWithHideFlags("Cubisc presentation check",
                HideFlags.HideAndDontSave, typeof(RectTransform));
            var images = new Dictionary<string, Texture2D>();
            try
            {
                var parent = (RectTransform)root.transform;
                parent.sizeDelta = new Vector2(1920, 1080);
                parent.pivot = new Vector2(.16f, .73f);
                images["port"] = new Texture2D(48, 18);
                images["face"] = new Texture2D(6, 12);
                foreach (var key in new[] { "panel", "option", "hover" })
                    images[key] = new Texture2D(8, 2);
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                var row = new Step
                {
                    id = "cast", op = "SetCast", spacing = -120,
                    cast =
                    {
                        new Portrait { name = "Mei", state = "Inactive", assetId = "face", height = 70 },
                        new Portrait { name = "Kai", state = "Hidden", assetId = "never-request" },
                        new Portrait { name = "Lou", assetId = "face" }
                    }
                };
                var script = new StoryProject
                {
                    entry = "block",
                    ui = new DialogueSkin {
                        dialogAssetId = "panel", optionAssetId = "option", optionHoverAssetId = "hover",
                        textColor = "F3A121", speakerColor = "FF0011", optionColor = "ACE2ED",
                        fontSize = 36, optionFontSize = 24, dialogHeight = 286, optionWidth = 644
                    },
                    nodes =
                    {
                        new Node { id = "block", next = "fork", steps = {
                            new Step { id = "scene", op = "SetScene", assetId = "port" }, row,
                            new Step { id = "line", speaker = "Mei", text = new string('A', 64) + new string('\n', 40) + "End" }
                        } },
                        new Node { id = "fork", type = "Choice", title = "Next?" },
                        new Node { id = "finish", type = "End" }
                    }
                };
                for (int i = 0; i < 22; ++i)
                    script.nodes[1].options.Add(new Option { id = "o" + i, text = "Choice " + i, target = "finish" });

                var run = new StoryRunner(script);
                var stage = new DialogueStage(parent, script.ui, key => images[key], font);
                stage.DrawScene(run);
                var scene = parent.Find("Scene");
                Check(scene && scene.childCount == 3 && !scene.Find("Portrait.Kai"), "hidden actor occupied a slot");
                var bg = scene.Find("Background").GetComponent<RawImage>();
                Check(bg.texture == images["port"] && bg.transform.GetSiblingIndex() == 0, "background layer");
                Near(bg.uvRect.width, 2f / 3, "crop width");
                Near(bg.uvRect.x, 1f / 6, "crop origin");
                var mei = scene.Find("Portrait.Mei").GetComponent<RawImage>();
                var lou = scene.Find("Portrait.Lou").GetComponent<RawImage>();
                Check(mei.texture == images["face"] && mei.color == Color.white && lou.color.r < .7f, "focus intensity");
                Check(mei.transform.GetSiblingIndex() > lou.transform.GetSiblingIndex(), "focused actor is in front");
                Near(mei.rectTransform.anchoredPosition.y, 0, "active baseline");
                Check(lou.rectTransform.anchoredPosition.y < 0, "inactive actor lowered");
                Near(mei.rectTransform.rect.height, 756, "height percent");
                Near(mei.rectTransform.rect.width, 378, "aspect ratio");
                Near(mei.rectTransform.anchoredPosition.x, -420, "negative spacing on left");
                Near(lou.rectTransform.anchoredPosition.x, 420, "negative spacing on right");

                stage.Speak(run.Step.speaker, run.Step.text, run.Advance);
                var dialog = parent.Find("Dialogue").GetComponent<RawImage>();
                Check(dialog.texture == images["panel"] && dialog.raycastTarget, "dialogue image");
                Near(dialog.rectTransform.rect.height, 286, "skin height");
                var lines = dialog.transform.Find("Lines").GetComponent<ScrollRect>();
                var text = lines.content.GetComponent<Text>();
                Check(text.fontSize == 36 && text.text == run.Step.text && lines.content.rect.height > lines.viewport.rect.height,
                    "long speech should scroll");
                Check(((Color32)text.color).g == 161 && dialog.transform.Find("Speaker").GetComponent<Text>().text == "Mei",
                    "text color and speaker");
                var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.ExecuteHierarchy(text.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Check(run.Options.Count == 22, "click through the scroll region advances dialogue");
                long visit = run.Visit, receivedVisit = 0;
                string choice = "";
                stage.Options(run, (id, stamp) => {
                    choice = id;
                    receivedVisit = stamp;
                    run.TryChoose(id, stamp);
                });
                var options = parent.Find("Choices/Options").GetComponent<ScrollRect>();
                Check(options.content.rect.height > options.viewport.rect.height, "long choice list should scroll");
                Near(options.viewport.rect.width, 644, "option width");
                var target = options.content.Find("Option.o2").gameObject;
                var face = target.GetComponent<RawImage>();
                Check(face && face.texture == images["option"] && target.GetComponent<Button>(), "normal option skin");
                Check(target.transform.Find("Caption").GetComponent<Text>().fontSize == 24, "choice font");
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerEnterHandler);
                Check(face.texture == images["hover"], "hover texture");
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerExitHandler);
                Check(face.texture == images["option"], "restored texture");
                pointer.button = PointerEventData.InputButton.Right;
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                Check(!run.Ended, "right button selected an option");
                pointer.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                Check(choice == "o2" && receivedVisit == visit && run.Current.id == "finish", "option click, ID and visit");

                var narrow = (RectTransform)new GameObject("Narrow", typeof(RectTransform)).transform;
                narrow.SetParent(parent, false);
                narrow.sizeDelta = new Vector2(640, 360);
                var compact = new DialogueStage(narrow, null, key => images[key], font);
                var crowd = new Step { op = "SetCast", spacing = -1920 };
                for (int i = 0; i < 100; ++i)
                    crowd.cast.Add(new Portrait { name = "p" + i, assetId = "face" });
                compact.DrawScene("", crowd, "");
                var actors = narrow.Find("Scene");
                Check(actors.childCount == 100, "no fixed cast limit");
                float previous = -320;
                for (int i = 0; i < actors.childCount; ++i)
                {
                    float center = ((RectTransform)actors.GetChild(i)).anchoredPosition.x;
                    Check(center > previous && center < 320, "crowded row order");
                    previous = center;
                }
                CheckFades(parent, key => images[key], font);
                return "Cubisc Presentation PASS | backdrop fades, interruption, restore, crop, layer order, focus, hidden cast, signed spacing, 100 actors, skins, scrolling, hover and clicks";
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (var image in images.Values) Object.DestroyImmediate(image);
            }
        }
    }
}
