using System;
using System.IO;
using Cubisc.Story;
using Cubisc.Transfer;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        const string PlayerKey = "Cubisc.Studio.PlayerExe";
        const string PlayerExe = "Cubisc Player.exe";

        void Export()
        {
            FlushEdits();
            var d = Dialog(T("导出"), 640, 448);
            void Option(float y, string name, string title, string description, string icon, Action action)
            {
                var b = Btn(d, "", 23, y, 594, 81, action);
                b.name = "Export." + name;
                Icon(b, icon, 19, 26, 28, White);
                Label(b, title, 66, 9, 494, 34, 17, White, true);
                Label(b, description, 66, 42, 500, 29, 14, Muted);
                Icon(b, "next", 556, 32);
            }
            Option(64, "Game", L("游戏包   .cubisc", "Game package   .cubisc"),
                L("供 Cubisc Player 直接打开。", "Open directly in Cubisc Player."), "export",
                () => PublishPackage(true).Forget());
            Option(155, "Zip", L("交接包   .zip", "Handoff package   .zip"),
                L("交给 Unity 游戏工程或导入其他工作区。", "Import into a Unity project or another workspace."), "folders",
                () => PublishPackage(false).Forget());
            Option(246, "Test", L("在 Cubisc Player 中测试", "Test in Cubisc Player"),
                L("导出并打开游戏，使用独立的测试存档。", "Export and play using separate test saves."), "play", TestInPlayer);
            Btn(d, L("发行设置", "Release settings"), 23, 344, 174, 40, () =>
            {
                Dismiss();
                section = "release";
                collapsed = false;
                EditorPage();
            }, "tune");
            Btn(d, L("选择 Player 程序", "Locate Player"), 409, 344, 208, 40, () => PickPlayer(_ => Export()), "folderOpen");
            Label(d, L("导出前会保存项目，成品位于项目的 exports 文件夹。",
                "Export saves your project and writes to its exports folder."), 25, 392, 589, 37, 14, Muted);
        }

        static string FindPlayer()
        {
            string remembered = PlayerPrefs.GetString(PlayerKey, "");
            if (ValidPlayer(remembered)) return remembered;
            string studio = Directory.GetParent(Application.dataPath).FullName;
            foreach (string candidate in new[]
            {
                Path.Combine(studio, PlayerExe),
                Path.Combine(studio, "Player", PlayerExe),
                Path.GetFullPath(Path.Combine(studio, "..", "CubiscPlayer-" + StudioVersion + "-win64", PlayerExe))
            })
                if (ValidPlayer(candidate)) return candidate;
            return null;
        }

        static bool ValidPlayer(string file) => File.Exists(file) && Path.IsPathRooted(file) &&
            string.Equals(Path.GetFileName(file), PlayerExe, StringComparison.OrdinalIgnoreCase);

        void PickPlayer(Action<string> chosen)
        {
            PickFile(PlayerExe, L("选择 Cubisc Player.exe", "Locate Cubisc Player.exe"), file =>
            {
                if (!ValidPlayer(file)) throw new IOException(L("请选择 Cubisc Player.exe", "Choose Cubisc Player.exe"));
                PlayerPrefs.SetString(PlayerKey, file);
                PlayerPrefs.Save();
                chosen(file);
            });
        }

        void TestInPlayer()
        {
            string playerPath = FindPlayer();
            void Launch(string path) => PublishPackage(true, path).Forget();
            if (playerPath == null) PickPlayer(Launch);
            else Launch(playerPath);
        }

        async UniTask PublishPackage(bool game, string playerPath = null)
        {
            if (busy || P == null) return;
            try
            {
                FlushEdits();
                Dismiss();
                Save();
                if (StoryGraph.Validate(P).Count != 0) { Problems(); return; }
                var project = P;
                string rootPath = store.DirectoryOf(folder);
                string output = store.Resolve(folder, "exports/Cubisc-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff")
                    + (game ? ".cubisc" : ".zip"));
                busy = modal = true;
                var overlay = Box(popup, 0, 0, W, H, "000000AD", null, true);
                var progress = Box(overlay, (W - 452) / 2, (H - 124) / 2, 452, 124, Panel, "rounded", true);
                Label(progress, L("正在校验并打包", "Checking and packaging"), 24, 18, 404, 40, 18, White, true);
                Label(progress, Path.GetFileName(output), 24, 61, 404, 38, 14, Muted);
                // No authoring control is available until this read-only export has completed.
                await UniTask.RunOnThreadPool(() => StoryTransfer.Export(project, rootPath, output));
                if (!this || project != P) return;
                if (playerPath == null)
                {
                    Notify(T("已导出 ") + Path.GetFileName(output));
                    Reveal(output);
                }
                else
                {
                    Explorer.LaunchPlayer(playerPath, output);
                    Notify(L("已启动 Cubisc Player", "Cubisc Player started"));
                }
            }
            catch (Exception error)
            {
                if (this) Notify(error.Message, true);
            }
            finally
            {
                if (this && busy) { busy = false; Dismiss(); }
            }
        }
    }
}
