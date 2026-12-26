using System;
using System.IO;
using System.Linq;
using System.Threading;
using Cubisc.Framework;
using Cubisc.Story;
using Cubisc.Motion;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Cubisc.Player
{
    [DisallowMultipleComponent]
    public sealed partial class PlayerApp : MonoBehaviour
    {
        const float Width = 1536, Height = 864;
        enum Page { Library, Title, Game }
        sealed class Shell { public Page Current; }
        readonly struct Navigate
        {
            public readonly Page Target;
            public Navigate(Page target) => Target = target;
        }

        Scope app, session;
        Controller<Shell> nav;
        Page Current => nav.Model.Current;
        string root;
        GameLibrary library;
        StorySaveStore saves;
        Preferences prefs;
        bool test, checking;
        bool busy;
        CancellationTokenSource operation;
        Canvas screen;
        RectTransform surface, content, popup, toast;
        Action back;
        float toastTime;
        Font font;
        int w, h;
        string L(string cn, string en) => prefs.english ? en : cn;

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            checking = args.Contains("-cubiscPlayerCheck");
            test = args.Contains("--test") || checking;
            root = checking ? Path.Combine(Application.temporaryCachePath, "Checks", Guid.NewGuid().ToString("N"))
                : test ? Path.Combine(Application.persistentDataPath, "StudioTest") : Application.persistentDataPath;
            Directory.CreateDirectory(root);
            app = CubiscApp.Create();
            prefs = Preferences.Open(root);
            app.RegisterInstance(prefs).RegisterInstance(new Shell());
            font = Font.CreateDynamicFontFromOSFont(new[] {"Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC","Arial"}, 20);
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("Cubisc Player", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            screen = go.GetComponent<Canvas>();
            screen.renderMode = RenderMode.ScreenSpaceOverlay;
            if (!EventSystem.current)
                new GameObject("Player input", typeof(EventSystem), typeof(InputSystemUIInputModule)).transform.SetParent(transform, false);
            surface = Rect(go.transform,"Player",0,0,Width,Height);
            surface.anchorMin = surface.anchorMax = surface.pivot = Vector2.one * .5f;
            Box(surface,-5000,-5000,11536,10864,Bg,false);
            content = Rect(surface,"Page",0,0,Width,Height);
            popup = Rect(surface,"Overlay",0,0,Width,Height);
            toast = Rect(surface,"Notification",0,0,Width,Height);
            Resize();
            if (!checking) prefs.Display();
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            DesktopFiles.Listen();
        }

        void Start()
        {
            try
            {
                saves = new StorySaveStore(root);
                library = new GameLibrary(root);
                app.RegisterInstance(library).RegisterInstance(saves);
                nav = app.Bind<Shell>(s => { if (nav != null) nav.UI.Show(s.Current.ToString()); });
                nav.UI.Register(nameof(Page.Library), visible => { if (visible) DrawLibrary(); });
                nav.UI.Register(nameof(Page.Title), visible => { if (visible) DrawTitle(); });
                nav.UI.Register(nameof(Page.Game), visible => { if (visible) DrawGame(); });
                nav.OnCommand<Navigate>(n => nav.Model.Current = n.Target);
                Go(Page.Library);
                var file = DesktopFiles.StartupFile(Environment.GetCommandLineArgs());
                if (file != null) Import(file);
                else if (library.Warnings.Count > 0) Message(string.Join("\n", library.Warnings.Take(4)));
                if (checking) PlayerCheck(file).Forget();
            }
            catch (Exception e) { ShowError(e); if (checking) Application.Quit(2); }
        }

        void Resize()
        {
            w = Screen.width; h = Screen.height;
            screen.scaleFactor = Mathf.Max(.05f, Mathf.Min(w/Width,h/Height));
        }
        void Go(Page page)
        {
            Close();
            if (nav.UI.Active == page.ToString())
            {
                nav.Model.Current = page;
                if (page == Page.Library) DrawLibrary();
                else if (page == Page.Title) DrawTitle();
                return;
            }
            nav.Commands.Execute(new Navigate(page));
        }

        void Update()
        {
            if (w != Screen.width || h != Screen.height) Resize();
            if (toastTime > 0 && Time.unscaledTime > toastTime) { Clear(toast); toastTime = 0; }
            if (nav == null) return;
            if (DesktopFiles.Pending != null)
            {
                string file = DesktopFiles.Pending;
                DesktopFiles.Pending = null;
                if (Current != Page.Library || busy || back != null)
                    Notice(L("请先返回游戏库再导入", "Return to the library before importing"));
                else Guard(() => Import(file));
            }
            var k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame)
            {
                if (back != null) Guard(back);
                else if (busy) return;
                else if (Current == Page.Title) Guard(ReturnLibrary);
                else if (player && player.MenuOpen) player.CloseMenu();
                else if (player) PauseMenu();
                else if (search && search.isFocused) search.DeactivateInputField();
                else if (query.Length > 0) { query = ""; DrawLibrary(); }
                return;
            }
            if (busy || back != null || (search && search.isFocused)) return;
            if (k.f11Key.wasPressedThisFrame) Guard(ToggleFullScreen);
            if (Current == Page.Library && k.ctrlKey.isPressed && k.oKey.wasPressedThisFrame) Guard(Browse);
            if (player && !player.MenuOpen)
            {
                if (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame) Guard(player.Advance);
                if (k.f5Key.wasPressedThisFrame) Guard(QuickSave);
                if (k.f9Key.wasPressedThisFrame) Guard(() => StartStory(StorySaveStore.QuickId(story.projectId)));
            }
        }

        void OnApplicationFocus(bool focused) { if (focused) DesktopFiles.Listen(); }
        void OnApplicationQuit() { AccountTime(); DesktopFiles.Close(); }
        void OnDestroy()
        {
            DesktopFiles.Close();
            operation?.Cancel();
            StopSession();
            ReleaseCovers();
            app?.Dispose();
            foreach (var s in sprites.Values) if (s) Destroy(s);
            if (font && font != Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")) Destroy(font);
        }

        void Browse()
        {
            var file = DesktopFiles.Pick();
            if (!string.IsNullOrWhiteSpace(file)) Import(file);
        }

        void Import(string file)
        {
            if (!DesktopFiles.Supported(file)) throw new InvalidDataException(L("请选择 .cubisc 或 .zip 故事包", "Choose a .cubisc or .zip story package"));
            Work(L("正在检查游戏包", "Checking game package"), (_,ct) => library.Inspect(file,ct), incoming =>
            {
                var prior = library.Find(incoming.ProjectId);
                void Install() => Work(L("正在安装", "Installing") + "  ·  " + incoming.Title,
                    (report, ct) => library.Install(file, prior != null, report, ct, incoming), installed => OpenGame(installed.ProjectId));
                if (prior != null && incoming.RevisionId > prior.RevisionId && !test)
                {
                    string Version(LibraryGame item) => item.ContentVersion + "  ·  #" + item.RevisionId;
                    Confirm(L("更新游戏", "Update game"), incoming.Title + "\n" + Version(prior) + "   →   " + Version(incoming)
                        + "\n" + L("保留存档与上一个版本。", "Your saves and the previous version will be kept."),
                        L("更新","Update"), Install);
                }
                else Install();
            });
        }

        void Work<T>(string label, Func<Action<float>,CancellationToken,T> fn, Action<T> done)
        {
            if (!busy) RunJob(label, fn, done).Forget();
        }

        async UniTask RunJob<T>(string label, Func<Action<float>,CancellationToken,T> fn, Action<T> done)
        {
            busy = true;
            using var job = CancellationTokenSource.CreateLinkedTokenSource(app.LifetimeToken);
            operation = job;
            var box = Dialog(label,640,202,job.Cancel,false);
            var track = Box(box,32,89,576,7,Line);
            var fill = Box(track,0,0,1,7,Mint);
            Btn(box,L("取消","Cancel"),464,130,144,44,job.Cancel);
            float value = 0;
            var task = System.Threading.Tasks.Task.Run(() => fn(v => Volatile.Write(ref value, v), job.Token));
            try
            {
                while (!task.IsCompleted)
                {
                    if (fill) fill.sizeDelta = new Vector2(Mathf.Clamp01(Volatile.Read(ref value))*576,7);
                    await UniTask.Yield();
                }
                var result = task.GetAwaiter().GetResult();
                if (!this) return;
                EndJob(job);
                done(result);
            }
            catch (OperationCanceledException) { if (this) EndJob(job); }
            catch (Exception e) { if (this) { EndJob(job); ShowError(e); } }
        }

        void EndJob(CancellationTokenSource job)
        {
            if (operation != job) return;
            busy = false;
            operation = null;
            Close();
        }
    }
}
