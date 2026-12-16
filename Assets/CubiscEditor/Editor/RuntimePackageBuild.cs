using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Cubisc.Editor
{
    public static class RuntimePackageBuild
    {
        const string Source = "Assets/CubiscPackage";

        [Serializable]
        sealed class Manifest
        {
            public string name = "";
            public string version = "";
        }

        [MenuItem("Cubisc/Build/Export Unity Package")]
        public static void Export()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-cubiscPackageOutput");
            if (flag >= 0 && flag + 1 < args.Length)
            {
                ExportTo(args[flag + 1]);
                return;
            }
            if (Application.isBatchMode || flag >= 0)
                throw new BuildFailedException("Specify -cubiscPackageOutput <path.unitypackage>.");

            var info = JsonUtility.FromJson<Manifest>(File.ReadAllText(Source + "/package.json"));
            var output = Path.GetFullPath("../Cubisc Opts");
            var path = EditorUtility.SaveFilePanel("导出 Cubisc Unity 包",
                Directory.Exists(output) ? output : Directory.GetCurrentDirectory(),
                info.name + "-" + info.version, "unitypackage");
            if (!string.IsNullOrEmpty(path)) ExportTo(path);
        }

        public static void ExportTo(string path)
        {
            if (string.IsNullOrWhiteSpace(path) ||
                !string.Equals(Path.GetExtension(path), ".unitypackage", StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Choose a .unitypackage file.");
            var file = Path.GetFullPath(path);
            var source = Path.GetFullPath(Source) + Path.DirectorySeparatorChar;
            if (file.StartsWith(source, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Choose a destination outside " + Source + ".");
            if (!AssetDatabase.IsValidFolder(Source) || !File.Exists(Source + "/package.json"))
                throw new BuildFailedException("Missing " + Source + ".");

            Directory.CreateDirectory(Path.GetDirectoryName(file));
            // Include the package tree and its GUIDs. The host manages third-party dependencies.
            AssetDatabase.ExportPackage(Source, file, ExportPackageOptions.Recurse);
            if (!File.Exists(file) || new FileInfo(file).Length == 0)
                throw new BuildFailedException("Unity did not create " + file);
            Debug.Log("CUBISC_UNITYPACKAGE_OK " + file);
        }
    }
}
