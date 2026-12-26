using System;
using System.Collections.Generic;
using System.IO;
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

        static RectTransform Surface(RectTransform root, string name)
        {
            var surface = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            surface.SetParent(root, false);
            surface.sizeDelta = new Vector2(640, 360);
            return surface;
        }

        static void CheckInstalledImages(Texture2D original)
        {
            string root = Path.Combine(Path.GetTempPath(), "Cubisc-files-" + Guid.NewGuid().ToString("N"));
            string images = Path.Combine(root, "assets");
            string file = Path.Combine(images, "图片 #1.png");
            Directory.CreateDirectory(images);
            try
            {
                var png = original.EncodeToPNG();
                File.WriteAllBytes(file, png);
                var story = new StoryProject { assets = {
                    new Media { id = "a", path = "assets/图片 #1.png", kind = "image" },
                    new Media { id = "b", path = "assets/图片 #1.png", kind = "image" },
                    new Media { id = "escape", path = "assets/../outside.png", kind = "image" }
                }};
                using var installed = new FileStoryAssets(story, root);
                Texture2D first = installed.Image("a");
                Check(first && first.width == original.width && first.height == original.height &&
                    installed.Image("b") == first && !installed.Image(""), "shared installed image by relative path");
                bool rejected = false;
                try { installed.Image("escape"); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "installed image cannot escape package root");
                png[16] = 1;
                File.WriteAllBytes(file, png);
                rejected = false;
                try { FileStoryAssets.ReadImageBytes(file); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "excessive image dimensions rejected before decode");
                installed.Dispose();
                Check(!first, "file assets dispose borrowed textures");
            }
            finally
            {
                File.Delete(file);
                Directory.Delete(images);
                Directory.Delete(root);
            }
        }

        static void CheckPortraitMotion(RectTransform root, Func<string, Texture2D> resolve, Font font)
        {
            var row = new Step { id = "arrive", op = "SetCast", cast = {
                new Portrait { name = "A", assetId = "face", offsetY = 150, enter = "Left", enterMs = 500,
                               exit = "Up", exitMs = 500 },
                new Portrait { name = "B", assetId = "face", offsetY = -60, enter = "None", exitMs = 0 }
            }};
            var story = new StoryProject { projectId = "portrait", entry = "start", nodes = {
                new Node { id = "start", type = "Entry", next = "block" },
                new Node { id = "block", next = "end", steps = {
                    row, new Step { id = "one", speaker = "A", text = "Hello" },
                    new Step { id = "two", speaker = "B", text = "Bye" },
                    new Step { id = "depart", op = "SetCast" }
                }},
                new Node { id = "end", type = "End" }
            }, assets = { new Media { id = "face", kind = "image", path = "face.png" } }};
            Check(StoryGraph.Validate(story).Count == 0, "portrait motion fixture");
            var run = new StoryRunner(story);
            DialogueStage Paint(out RectTransform surface, out RawImage actor)
            {
                surface = Surface(root, "Motion");
                var view = new DialogueStage(surface, story.ui, resolve, font);
                view.DrawScene(run);
                actor = surface.Find("Scene/Portrait.A").GetComponent<RawImage>();
                return view;
            }
            var stage = Paint(out var host, out var first);
            var second = host.Find("Scene/Portrait.B").GetComponent<RawImage>();
            Near(first.color.a, 0, "portrait starts transparent");
            Near(first.rectTransform.anchoredPosition.y, 50, "scaled positive offset");
            Near(second.color.a, 1, "instant entry");
            Near(second.rectTransform.anchoredPosition.y, -20 - .035f * 360, "negative offset plus inactive drop");
            stage.TickScene(.25f);
            Near(first.color.a, .5f, "entry without backdrop");
            Near(first.rectTransform.anchoredPosition.x, -200, "left slide scales with stage width");
            run.Advance();
            stage = Paint(out host, out first);
            Near(first.color.a, .5f, "entry continues across dialogue redraw");
            Near(first.rectTransform.anchoredPosition.y, 50, "focus change begins at displayed position");
            stage.TickScene(.09f);
            Near(first.rectTransform.anchoredPosition.y, 50 - .0175f * 360, "focus midway through drop");
            Near(first.color.r, .78f, "dimming is gradual");
            Near(host.Find("Scene/Portrait.B").GetComponent<RawImage>().rectTransform.anchoredPosition.y,
                -20 - .0175f * 360, "other speaker rises concurrently");
            stage.TickScene(.16f);
            Near(first.rectTransform.anchoredPosition.y, 50 - .035f * 360, "focus change preserves offset");
            Near(first.rectTransform.anchoredPosition.x, -160, "land on row");
            Check(!stage.Playing && first.color.a == 1, "entry completes");
            run.Advance();
            stage = Paint(out host, out first);
            Check(run.Ended && stage.Playing && !host.Find("Scene/Portrait.B"), "instant and animated exits");
            stage.TickScene(.25f);
            string saved = run.Snapshot();
            run.TickScene(1);
            run.Restore(saved);
            stage = Paint(out host, out first);
            Near(first.color.a, .5f, "exit restored midway");
            Near(first.rectTransform.anchoredPosition.y, (150 + 80) / 3f - .035f * 360, "upward exit retains prior focus");
            stage.TickScene(.25f);
            Check(!stage.Playing && !first.enabled && !first.texture, "departure releases texture");

            var motion = new CastMotion(row);
            motion.Play(new Step { actorName = "A", animation = "Flip", durationMs = 500, assetId = "port" });
            motion.Play(new Step { actorName = "A", animation = "Jump", durationMs = 500 });
            motion.Play(new Step { actorName = "A", animation = "LeanLeft", durationMs = 500 });
            host = Surface(root, "Actions");
            stage = new DialogueStage(host, story.ui, resolve, font);
            stage.DrawScene("", row, "A", portraits: motion);
            first = host.Find("Scene/Portrait.A").GetComponent<RawImage>();
            stage.TickScene(.25f);
            Check(first.texture == resolve("port"), "flip changes the texture");
            var rect = first.rectTransform;
            Near(rect.localScale.x, 0, "edge on");
            Near(rect.sizeDelta.x / rect.sizeDelta.y, 48f / 18, "flip restores aspect");
            Near(rect.anchoredPosition.y, 90, "scaled jump");
            stage.TickScene(.25f);
            Near(rect.localScale.x, 1, "flip complete");
            Near(rect.localEulerAngles.z, 13, "held rotation");
            Near(rect.anchoredPosition.y, 50, "jump ended");
        }

        static void CheckBlankSpeaker(RectTransform root, Font font)
        {
            var story = new StoryProject { entry = "block", variables = {
                new Variable { id = "who", name = "role", type = "string", stringDefault = " \t\u3000" }
            }, nodes = { new Node { id = "block", steps = {
                new Step { id = "blank", text = "One" },
                new Step { id = "spaces", speaker = "{role}", text = "Two" },
                new Step { id = "named", speaker = "Mei", text = "Three" }
            }}}};
            var book = new DialoguePlayback(story);
            float top = 0;
            for (int i = 0; i < 3; ++i)
            {
                if (i > 0) book.Runner.Advance();
                book.Record();
                var host = Surface(root, "Line");
                var stage = new DialogueStage(host, null, null, font);
                stage.Speak(book.Runner.SpeechSpeaker, book.Runner.SpeechText, null);
                var box = host.Find("Dialogue");
                Check((bool)box.Find("Speaker") == (i == 2) && (bool)box.Find("Accent") == (i == 2),
                    "omit heading and accent for anonymous lines");
                var body = (RectTransform)box.Find("Lines");
                if (i == 0) top = body.anchoredPosition.y;
                if (i == 1) Near(body.anchoredPosition.y, top, "whitespace speaker reserves no space");
                if (i == 2) Check(body.anchoredPosition.y < top, "named body clears its heading");
            }
            new DialogueControls(root, font, book, true, () => { }, _ => { }, _ => { }).OpenLog();
            var list = root.Find("Dialogue menu/Panel/Viewport/List");
            Check(!list.Find("Line.0/Speaker") && !list.Find("Line.1/Speaker") &&
                list.Find("Line.2/Speaker").GetComponent<Text>().text == "Mei", "anonymous log entries");
            Check(((RectTransform)list.Find("Line.0")).rect.height < ((RectTransform)list.Find("Line.2")).rect.height,
                "anonymous log row reclaims heading space");
        }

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
                surface = Surface(root, "Fade");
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
                HideFlags.HideAndDontSave, typeof(RectTransform), typeof(Canvas));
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
                stage.TickScene(.35f);
                var scene = parent.Find("Scene");
                Check(scene && scene.childCount == 3 && !scene.Find("Portrait.Kai"), "hidden actor occupied a slot");
                var bg = scene.Find("Background").GetComponent<RawImage>();
                Check(bg.texture == images["port"] && bg.transform.GetSiblingIndex() == 0, "background layer");
                Near(bg.uvRect.width, 2f / 3, "crop width");
                Near(bg.uvRect.x, 1f / 6, "crop origin");
                var board = new Board { clips = { new Clip { id = "bg", op = "ShowCG", assetId = "port", durationMs = 1800 } } };
                var monitor = new StoryboardView(board, parent, id => images[id], null, null);
                monitor.Draw(0, false);
                var frame = parent.Find("Program/Layer bg").GetComponent<RawImage>();
                Check(frame.texture == bg.texture && frame.uvRect == bg.uvRect &&
                    frame.rectTransform.rect.size == bg.rectTransform.rect.size && frame.color == bg.color,
                    "uncropped source has identical framing on board and background");
                monitor.Dispose();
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
                var text = lines.content.GetComponent<TMPro.TextMeshProUGUI>();
                Check(stage.Typing && stage.VisibleCharacters == 0, "speech starts with no characters");
                stage.TickText(.1f, false);
                Check(stage.VisibleCharacters == 3 && stage.FinishTyping() && !stage.Typing, "typewriter and skip");
                stage.ResumeText(0);
                stage.TickText(.5f, false, 10);
                Check(stage.VisibleCharacters == 5, "player typing speed");
                stage.TickText(.01f, false, 0);
                Check(!stage.Typing, "instant print option");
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
                CheckInstalledImages(images["port"]);
                CheckFades(parent, key => images[key], font);
                CheckPortraitMotion(parent, key => images[key], font);
                CheckBlankSpeaker(parent, font);
                return "Cubisc Presentation PASS | backdrop fades, portrait offsets, entrances, exits, interruption, restore, blank speakers, crop, layer order, focus, hidden cast, signed spacing, 100 actors, skins, scrolling, hover and clicks";
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (var image in images.Values) Object.DestroyImmediate(image);
            }
        }
    }
}
