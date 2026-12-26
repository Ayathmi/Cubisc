using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Cubisc.Editor
{
    // The Wwise tools can add these components when a scene is opened.
    // Operate solely on the temporary build scene, never a game scene or its bank settings.
    sealed class StudioSceneAudio : IProcessSceneWithReport
    {
        public int callbackOrder => 10000;
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report)
        {
            if (report == null || (scene.path != StudioBuild.Scene && scene.path != StudioBuild.PlayerScene)) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour && behaviour.GetType().Name is "AkInitializer" or "AkAudioListener")
                        UnityEngine.Object.DestroyImmediate(behaviour);
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour && behaviour.GetType().Name == "AkGameObj")
                        UnityEngine.Object.DestroyImmediate(behaviour);
            }
        }
    }

    public static class StudioBuild
    {
        internal const string Scene = "Assets/CubiscEditor/Scenes/Main.unity";
        internal const string PlayerScene = "Assets/CubiscPlayer/Scenes/Player.unity";
        [MenuItem("Cubisc/Build/Windows Studio")]
        public static void Windows() => Build(Scene, "Cubisc Studio", "STUDIO");

        [MenuItem("Cubisc/Build/Windows Player")]
        public static void WindowsPlayer() => Build(PlayerScene, "Cubisc Player", "PLAYER");

        static void Build(string scene, string name, string label)
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-cubiscOutput");
            if ((Application.isBatchMode || i >= 0) && (i < 0 || i+1 >= args.Length))
                throw new BuildFailedException("Specify -cubiscOutput <directory>.");
            var directory=i>=0?args[i+1]:EditorUtility.OpenFolderPanel("选择空的 "+name+" 输出目录","","");
            if(string.IsNullOrWhiteSpace(directory))return;
            directory=Path.GetFullPath(directory);
            if(Directory.Exists(directory)&&Directory.EnumerateFileSystemEntries(directory).Any())
                throw new BuildFailedException("请选择空目录，保留既有构建。");
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.StandaloneWindows64||
               PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone)!=ScriptingImplementation.IL2CPP)
                throw new BuildFailedException("激活 Windows x64 / IL2CPP 后重试。");
            if(!File.Exists(scene))throw new BuildFailedException("缺少 "+scene);
            var audioManager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset").FirstOrDefault();
            using var audio = audioManager ? new SerializedObject(audioManager) : null;
            var disable = audio?.FindProperty("m_DisableAudio");
            bool restoreAudio = disable?.boolValue == true;
            // Studio does not execute downloaded managed modules. Keep game build settings separate.
            if(HybridCLR.SettingsUtil.Enable && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("构建 "+name,"本次使用普通 IL2CPP。请先归档对应游戏母包的裁剪程序集，HybridCLR 构建处理器会重建该目录。","已归档，继续","返回"))return;
            bool wasEnabled=HybridCLR.SettingsUtil.Enable;
            var icon=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/CubiscEditor/Runtime/Resources/CubiscUI/logo.png");
            if(!icon)throw new BuildFailedException("Missing Studio icon");
            var gameIcons=PlayerSettings.GetIcons(NamedBuildTarget.Standalone,IconKind.Any);
            int iconCount=PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone,IconKind.Any).Length;
            string product=PlayerSettings.productName,gameVersion=PlayerSettings.bundleVersion;
            var mode=PlayerSettings.fullScreenMode;bool resizable=PlayerSettings.resizableWindow;
            int width=PlayerSettings.defaultScreenWidth,height=PlayerSettings.defaultScreenHeight;
            try
            {
                if (restoreAudio) { disable.boolValue = false; audio.ApplyModifiedPropertiesWithoutUndo(); }
                HybridCLR.SettingsUtil.Enable=false;
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone,Enumerable.Repeat(icon,iconCount).ToArray(),IconKind.Any);
                PlayerSettings.bundleVersion=Studio.StudioApp.StudioVersion;
                PlayerSettings.productName=name;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
                PlayerSettings.resizableWindow=true;PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                    target=BuildTarget.StandaloneWindows64,scenes=new[]{scene},
                    locationPathName=Path.Combine(directory,name+".exe"),options=BuildOptions.None});
                if(report.summary.result!=BuildResult.Succeeded)throw new BuildFailedException(name+" 构建失败 "+report.summary.result);
                Debug.Log("CUBISC_"+label+"_OK "+report.summary.totalSize+" bytes / "+report.summary.totalWarnings+" warnings");
            }
            finally
            {
                if (restoreAudio) { audio.Update(); disable.boolValue = true; audio.ApplyModifiedPropertiesWithoutUndo(); }
                PlayerSettings.defaultScreenWidth=width;PlayerSettings.defaultScreenHeight=height;
                PlayerSettings.bundleVersion=gameVersion;
                PlayerSettings.productName=product;PlayerSettings.resizableWindow=resizable;PlayerSettings.fullScreenMode=mode;
                HybridCLR.SettingsUtil.Enable=wasEnabled;
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone,gameIcons,IconKind.Any);
            }
        }
    }
}
