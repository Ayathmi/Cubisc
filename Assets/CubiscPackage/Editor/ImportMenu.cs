using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Cubisc.Transfer.Editor
{
    internal static class ImportMenu
    {
        [MenuItem("Cubisc/Import Story Package")]
        private static void Import()
        {
            string zip = EditorUtility.OpenFilePanelWithFilters("导入 Cubisc 剧情包", "",
                new[] { "Cubisc", "cubisc,zip" });
            if (string.IsNullOrEmpty(zip)) return;
            try
            {
                EditorUtility.DisplayProgressBar("Cubisc", "正在校验清单、剧情和媒体…", 0.15f);
                string root = Directory.GetParent(Application.dataPath).FullName;
                string path = StoryPackageReceiver.Receive(zip, root, summary =>
                {
                    EditorUtility.ClearProgressBar();
                    if (!EditorUtility.DisplayDialog("确认导入剧情", summary, "导入", "取消")) return false;
                    EditorUtility.DisplayProgressBar("Cubisc", "正在生成项目与媒体映射…", 0.65f);
                    return true;
                });
                if (path == null) return;
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (asset)
                {
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                }
                Debug.Log("Cubisc 已接收剧情包 " + path, asset);
            }
            catch (Exception error)
            {
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog("剧情导入失败", error.Message, "关闭");
                Debug.LogException(error);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }
    }
}
