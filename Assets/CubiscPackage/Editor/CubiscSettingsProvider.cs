using System;
using System.Linq;
using Cubisc.Audio;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Cubisc.Transfer.Editor
{
    public static class CubiscSettingsProvider
    {
        const string Folder = "Assets/CubiscSettings";
        const string AssetPath = Folder + "/Resources/" + CubiscSettings.ResourceName + ".asset";
        const string Symbol = "CUBISC_WWISE";
        static CubiscSettings draft;

        [SettingsProvider]
        public static SettingsProvider Create() => new SettingsProvider("Project/Cubisc", SettingsScope.Project)
        {
            label = "Cubisc",
            guiHandler = Draw,
            keywords = new[] { "Cubisc", "Unity Audio", "Wwise", "RTPC", "Music", "SFX", "UI", "音频", "声音" }
        };

        static void Draw(string search)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Game audio", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Studio previews always use Unity Audio. Game settings are saved in " + AssetPath, MessageType.Info);
            var saved = AssetDatabase.LoadAssetAtPath<CubiscSettings>(AssetPath);
            if (!saved && !draft)
            {
                draft = ScriptableObject.CreateInstance<CubiscSettings>();
                draft.hideFlags = HideFlags.HideAndDontSave;
            }
            using var fields = new SerializedObject(saved ? saved : draft);
            var backend = fields.FindProperty("backend");
            EditorGUILayout.PropertyField(backend, new GUIContent("Audio backend"));
            EditorGUILayout.LabelField("Initial volume", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(fields.FindProperty("sfxVolume"), new GUIContent("SFX"));
            EditorGUILayout.PropertyField(fields.FindProperty("musicVolume"), new GUIContent("Music"));
            EditorGUILayout.PropertyField(fields.FindProperty("uiVolume"), new GUIContent("UI"));

            bool wwise = backend.enumValueIndex == (int)AudioBackend.Wwise;
            if (wwise)
            {
                EditorGUILayout.LabelField("Wwise bus parameters", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(fields.FindProperty("sfxRtpc"), new GUIContent("SFX RTPC"));
                EditorGUILayout.PropertyField(fields.FindProperty("musicRtpc"), new GUIContent("Music RTPC"));
                EditorGUILayout.PropertyField(fields.FindProperty("uiRtpc"), new GUIContent("UI RTPC"));
                EditorGUILayout.HelpBox("Map Studio asset IDs to Wwise event names. Unmapped IDs are event names. " +
                    "Initialize Wwise and load the required SoundBanks before playback.", MessageType.Info);
                EditorGUILayout.PropertyField(fields.FindProperty("wwiseEvents"), new GUIContent("Event bindings"), true);
            }
            if (fields.ApplyModifiedProperties())
            {
                if (!saved)
                {
                    if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "CubiscSettings");
                    if (!AssetDatabase.IsValidFolder(Folder + "/Resources")) AssetDatabase.CreateFolder(Folder, "Resources");
                    saved = draft;
                    draft = null;
                    saved.hideFlags = HideFlags.None;
                    AssetDatabase.CreateAsset(saved, AssetPath);
                }
                AssetDatabase.SaveAssetIfDirty(saved);
            }
            DrawBridge(wwise);
            if (!wwise) DrawUnityAudio();
        }

        static void DrawBridge(bool wwise)
        {
            var group = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            var target = NamedBuildTarget.FromBuildTargetGroup(group);
            var symbols = PlayerSettings.GetScriptingDefineSymbols(target)
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            bool enabled = symbols.Contains(Symbol);
            if (!wwise && !enabled) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Wwise bridge · " + target.TargetName, EditorStyles.boldLabel);
            bool installed = Type.GetType("AkUnitySoundEngine, AK.Wwise.Unity.API") != null;
            if (wwise && !installed)
                EditorGUILayout.HelpBox("Install the Wwise 2026 Unity integration first.", MessageType.Warning);
            if (wwise && !enabled)
                EditorGUILayout.HelpBox("Enable the bridge for each build target. This adds the scripting define " +
                    Symbol + " and recompiles scripts.", MessageType.Warning);
            using var disabled = new EditorGUI.DisabledScope(!enabled && !installed);
            if (!GUILayout.Button(enabled ? "Remove Wwise bridge" : "Enable Wwise bridge")) return;
            if (enabled) symbols.RemoveAll(symbol => symbol == Symbol);
            else symbols.Add(Symbol);
            PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", symbols));
        }

        static void DrawUnityAudio()
        {
            var manager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset").FirstOrDefault();
            if (!manager) return;
            using var fields = new SerializedObject(manager);
            var disabled = fields.FindProperty("m_DisableAudio");
            if (disabled?.boolValue != true) return;
            EditorGUILayout.HelpBox("Unity Audio is disabled for this project.", MessageType.Warning);
            if (!GUILayout.Button("Enable Unity Audio")) return;
            disabled.boolValue = false;
            fields.ApplyModifiedProperties();
        }
    }
}
