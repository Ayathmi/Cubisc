using System;
using System.IO;
using System.Linq;
using Cubisc.Audio;
using Cubisc.Story;
using Cubisc.Transfer;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Cubisc.Player
{
    // Opt-in Windows regression checks use the dedicated, fresh profile selected in Awake.
    // --play points to the untouched Studio dialogue demo. All generated files stay in root.
    public sealed partial class PlayerApp
    {
        static void Expect(bool pass, string label)
        {
            if (!pass) throw new InvalidOperationException("Player check failed: " + label);
        }

        static string CheckOption(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null;
        }

        static void Tap(Component parent, string key)
        {
            var buttons = parent.GetComponentsInChildren<Button>();
            var button = buttons.FirstOrDefault(b => b.name == key && b.interactable);
            Expect(button, "missing " + key + " among " + string.Join(", ", buttons.Select(b => b.name)));
            button.onClick.Invoke();
        }

        async UniTask WaitFor(Func<bool> condition, string description, float timeout = 25)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end)
                    throw new TimeoutException(description + " at " + Current + " " +
                        string.Join(" | ", popup.GetComponentsInChildren<Text>().Select(x => x.text)));
                await UniTask.NextFrame();
            }
        }

        UniTask WaitTitle() => WaitFor(() => Current == Page.Title && !busy && story != null &&
            menuButtons?.Length == 5, "opening title");

        async UniTask FromTitle(int index = 0)
        {
            Expect(menuButtons[index].interactable, "title action " + index);
            menuButtons[index].onClick.Invoke();
            await WaitFor(() => !busy && Current == Page.Game && player && player.Runner != null, "starting session");
            Expect(player.Runner.Error.Length == 0 && audioLane.Backend == AudioBackend.UnityAudio, "file session");
        }

        // A hidden Windows swap chain can skip automatic rendering. Render the real UGUI
        // tree into a temporary camera target, then restore the overlay before continuing.
        async UniTask Shot(string name)
        {
            Clear(toast);
            await UniTask.Delay(350, ignoreTimeScale:true);
            var camera = new GameObject("Capture").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var target = RenderTexture.GetTemporary(w, h, 24);
            var copy = new Texture2D(w, h, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                screen.renderMode = RenderMode.ScreenSpaceCamera;
                screen.worldCamera = camera;
                screen.planeDistance = 2;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                copy.Apply(false);
                Expect(copy.GetPixel(w / 2, h / 2).maxColorComponent > .005f, "blank frame " + name);
                File.WriteAllBytes(Path.Combine(root, name + ".png"), copy.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                screen.worldCamera = null;
                screen.renderMode = RenderMode.ScreenSpaceOverlay;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Destroy(camera.gameObject);
                Destroy(copy);
            }
        }

        void NextLine()
        {
            if (player.Typing) player.Advance();
            player.Advance();
        }

        async UniTask PlayerCheck(string file)
        {
            try
            {
                Debug.Log("CUBISC_PLAYER_CHECK_ROOT " + root);
                Expect(checking && test && Path.GetDirectoryName(Path.GetFullPath(root)) ==
                    Path.GetFullPath(Path.Combine(Application.temporaryCachePath, "Checks")), "isolated test profile");
                Expect(File.Exists(file), "--play <Studio Dialogue.cubisc>");
                await WaitTitle();
                string id = story.projectId;
                var game = library.Find(id);
                Expect(game != null && game.Title == story.release.DisplayTitle(story) && !menuButtons[1].interactable,
                    "first installation");
                if (!string.IsNullOrEmpty(story.release.buttonAssetId))
                    Expect(menuButtons[0].transform.Find("Art").GetComponent<RawImage>().texture ==
                        assets.Image(story.release.buttonAssetId), "custom menu texture");
                await Shot("PlayerTitle");
                await FromTitle();
                await WaitFor(() => player.Runner.SceneOpacity >= 1 && !player.Runner.Portraits.Playing &&
                    !player.Typing, "arrival and typewriter");
                Expect(player.Runner.Step?.id == "tea" && player.GetComponentsInChildren<RawImage>()
                    .Any(i => i.name == "Background" && i.texture == assets.Image(player.Runner.SceneAssetId)),
                    "opening from disk");
                await Shot("PlayerGame");
                Tap(content, "Pause");
                long visit = player.Runner.Visit;
                player.Advance();
                Expect(player.Runner.Visit == visit && player.Runner.Step?.id == "tea", "paused advance");
                await Shot("PlayerPause");
                Tap(popup, L("设置","Settings"));
                Tap(popup, "add");
                Expect(Preferences.Open(root).music == 6 && audioLane.GetVolume(AudioLane.Music) == 6,
                    "setting applied and persisted");
                await Shot("PlayerSettings");
                Close();
                Tap(player, "Save");
                Tap(player, "New save");
                var manual = saves.ForProject(id).Single(e => !e.Quick);
                Expect(manual.StepId == "tea", "manual slot");
                await UniTask.NextFrame();
                NextLine();
                Expect(player.Runner.Step?.id == "reply", "second sentence");
                QuickSave();
                var quick = saves.ForProject(id).Single(e => e.Quick);
                Expect(quick.StepId == "reply" && quick.SavedUtc > manual.SavedUtc, "quick slot");
                NextLine();
                Expect(player.Runner.Options.Count == 2, "options");
                await Shot("PlayerChoices");
                Tap(player, "Option." + player.Runner.Options[1].id);
                Expect(player.Runner.SpeechText.Contains("0.5") && player.Runner.SpeechText.Contains("阿夏"),
                    "choice and variable variant");
                Tap(player, "QuickLoad");
                Expect(player.Runner.Step?.id == "reply" && player.Playback.Log.Count == 2, "quick restore");
                Tap(player, "Load");
                Tap(player, "Slot." + manual.Id);
                Expect(player.Runner.Step?.id == "tea" && player.Playback.Log.Count == 1, "manual restore");
                Tap(content, "Pause");
                Tap(popup, L("返回主菜单","Title screen"));
                Tap(popup, L("离开","Leave"));
                await WaitTitle();
                await FromTitle(1);
                Expect(player.Runner.Step?.id == "reply", "continue from latest save");
                player.SetReading(true, 0, .2f, .1f, false);
                Expect(!player.Typing && player.Playback.SecondsPerCharacter == 0, "instant text");
                NextLine();
                Tap(player, "Option." + player.Runner.Options[0].id);
                Tap(player, "FastForward");
                await WaitFor(() => player.Playback.Mode == ReadMode.Manual, "stop on unread variant");
                Expect(player.Runner.Step?.id == "response" && player.Runner.SpeechVariantId == "stay",
                    "unread line retained");
                for (int i = 0; i < 8 && !player.Runner.Ended; ++i) NextLine();
                Expect(player.Runner.Ended && player.Runner.Error.Length == 0, "ending");
                NextLine();
                await WaitTitle();
                menuButtons[4].onClick.Invoke();
                Expect(Current == Page.Library && !player && story == null && assets == null, "release session");
                Tap(shelf, "Favorite");
                var persisted = new GameLibrary(root).Find(id);
                Expect(persisted.Favorite && persisted.LastPlayedUtc.Ticks > 0 && persisted.PlayedSeconds > 0,
                    "favorite and playtime persist");
                Tap(content, Filter(2));
                await Shot("PlayerLibrary");
                Tap(shelf, L("管理存档","Saves"));
                await WaitFor(() => !busy && popup.GetComponentsInChildren<Button>().Count(b => b.name == "bin") == 2,
                    "slot management");
                await Shot("PlayerSaves");
                Tap(popup, "bin");
                Tap(popup, L("删除","Delete"));
                Expect(saves.ForProject(id).Single().Id == manual.Id, "delete quick slot only");
                Close();
                Tap(shelf, L("管理","Manage"));
                await Shot("PlayerManage");
                Tap(popup, L("校验已安装的内容","Verify installed files"));
                await WaitFor(() => !busy, "verify");
                Expect(back == null, "verify success");
                string installed = library.DirectoryOf(id);
                Tap(shelf, L("管理","Manage"));
                Tap(popup, L("卸载游戏","Uninstall game"));
                Tap(popup, L("卸载","Uninstall"));
                await WaitFor(() => !busy && library.Find(id) == null, "uninstall");
                Expect(!Directory.Exists(installed) && saves.ForProject(id).Single().Id == manual.Id, "keep saves");
                Tap(content, Filter(0));
                string zip = CheckOption("-cubiscZip");
                if (zip == null)
                {
                    zip = Path.Combine(root, "Reinstall.zip");
                    File.Copy(file, zip);
                }
                Import(zip);
                await WaitTitle();
                Expect(story.projectId == id, "same project after reinstall");
                await FromTitle(1);
                Expect(player.Runner.Step?.id == "tea", "reinstall continues manual save");
                ReturnLibrary();
                Debug.Log("CUBISC_PLAYER_GAME_PASS menu, stage, settings, variants, fast-forward, slots, time, favorite, verify, uninstall, reinstall");

                string legacy = CheckOption("-cubiscLegacy");
                if (legacy != null)
                {
                    var prior = library.Inspect(legacy);
                    if (prior.ProjectId == id) library.Uninstall(id);
                    Import(legacy);
                    await WaitTitle();
                    Expect(string.IsNullOrEmpty(story.release.buttonAssetId), "legacy default skin");
                    await FromTitle();
                    Expect(player.Runner.Step?.id == "tea" && player.Runner.SceneAssetId.Length > 0, "legacy ZIP");
                    NextLine(); NextLine();
                    Expect(player.Runner.Options.Count == 2, "legacy choices");
                    ReturnLibrary();
                    Debug.Log("CUBISC_PLAYER_LEGACY_PASS unmodified Studio ZIP and default title");
                }

                string movie = CheckOption("-cubiscMovie");
                if (movie != null) await CheckLocalMedia(movie);
                Debug.Log("CUBISC_PLAYER_CHECK_PASS");
                Application.Quit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(2);
            }
        }

        async UniTask CheckLocalMedia(string movie)
        {
            string package = BuildMediaCheck(movie);
            Import(package);
            await WaitTitle();
            Expect(!menuButtons[1].interactable && !saves.ForProject(story.projectId).Any(), "isolated save profile");
            await WaitFor(() => audioLane && audioLane.GetComponents<AudioSource>().Any(s =>
                s.loop && s.isPlaying && s.timeSamples > 0), "looped title WAV", 8);
            await FromTitle();
            int samples = 0, layeredSamples = 0, direct = 0, board = 0;
            long lastDirect = -1, lastBoard = -1;
            float deadline = Time.realtimeSinceStartup + 45;
            while (player.Runner.Step?.id != "done")
            {
                string step = player.Runner.Step?.id;
                Expect(!player.Runner.Ended && Time.realtimeSinceStartup < deadline, "media timeout " + step);
                foreach (var source in player.GetComponentsInChildren<AudioSource>())
                    if (source.isPlaying && source.clip && !source.loop)
                    {
                        if (step == "sound") samples = Math.Max(samples, source.timeSamples);
                        if (step == "sequence") layeredSamples = Math.Max(layeredSamples, source.timeSamples);
                    }
                foreach (var video in player.GetComponentsInChildren<VideoPlayer>())
                {
                    if (!video.isPrepared || video.frame < 0 || !video.texture) continue;
                    var image = video.GetComponent<RawImage>();
                    if (!image || !image.enabled || image.texture != video.texture || image.rectTransform.rect.width <= 0) continue;
                    Expect(video.source == VideoSource.Url && new Uri(video.url).IsFile, "video loaded from disk");
                    if (step == "movie" && video.frame > lastDirect) { lastDirect = video.frame; direct++; }
                    if (step == "sequence" && video.frame > lastBoard && player.GetComponentsInChildren<RawImage>()
                        .Any(r => r.name == "Layer backdrop" && r.enabled && r.texture))
                    { lastBoard = video.frame; board++; }
                }
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
            }
            string evidence = $"WAV samples={samples}/{layeredSamples}, visible frames={direct}/{board}";
            Expect(samples > 0 && layeredSamples > 0 && direct > 1 && board > 1, evidence);
            ReturnLibrary();
            Debug.Log("CUBISC_PLAYER_MEDIA_PASS looped music, foreground and layered " + evidence);
        }

        string BuildMediaCheck(string movie)
        {
            string fixture = Path.Combine(root, "MediaCheck");
            string assetsRoot = Path.Combine(fixture, "assets");
            Directory.CreateDirectory(assetsRoot);
            File.Copy(movie, Path.Combine(assetsRoot, "电影.mp4"));
            File.WriteAllBytes(Path.Combine(assetsRoot, "still.png"), Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            using (var wav = new BinaryWriter(File.Create(Path.Combine(assetsRoot, "silent.wav"))))
            {
                const int rate = 48000, bytes = 72000;
                wav.Write("RIFF".ToCharArray()); wav.Write(36 + bytes); wav.Write("WAVEfmt ".ToCharArray());
                wav.Write(16); wav.Write((short)1); wav.Write((short)1); wav.Write(rate);
                wav.Write(2 * rate); wav.Write((short)2); wav.Write((short)16);
                wav.Write("data".ToCharArray()); wav.Write(bytes); wav.Write(new byte[bytes]);
            }
            var fixtureStory = new StoryProject
            {
                projectId = "media-" + Guid.NewGuid().ToString("N"), title = "媒体测试", entry = "start", revisionId = 1,
                release = new ReleaseInfo { musicAssetId = "wav" },
                assets = {
                    new Media { id = "movie", kind = "video", path = "assets/电影.mp4", frameCount = 48, sourceFps = 24 },
                    new Media { id = "wav", kind = "audio", path = "assets/silent.wav" },
                    new Media { id = "image", kind = "image", path = "assets/still.png" }
                },
                boards = { new Board { id = "board", fps = 24, durationMs = 1500, clips = {
                    new Clip { id = "backdrop", assetId = "image", durationMs = 1500 },
                    new Clip { id = "film", op = "PlayVideo", assetId = "movie", track = "video", layer = 1, durationMs = 1500 },
                    new Clip { id = "score", op = "PlayAudio", assetId = "wav", track = "audio", durationMs = 750 }
                }}},
                nodes = {
                    new Node { id = "start", type = "Entry", next = "sample" },
                    new Node { id = "sample", next = "end", steps = {
                        new Step { id = "sound", op = "PlayAudio", assetId = "wav", wait = "Ended" },
                        new Step { id = "movie", op = "PlayVideo", assetId = "movie" },
                        new Step { id = "sequence", op = "PlayStoryboard", boardId = "board" },
                        new Step { id = "done", text = "完毕" }
                    }},
                    new Node { id = "end", type = "End", title = "完成" }
                }
            };
            string package = Path.Combine(root, "MediaCheck.zip");
            StoryTransfer.Export(fixtureStory, fixture, package);
            return package;
        }
    }
}
