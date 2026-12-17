using System;
using System.Collections.Generic;
using System.IO;
using Cubisc.Audio;
using UnityEngine.Video;
using Cubisc.Presentation;
using Cubisc.Story;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cubisc.Transfer.Editor
{
    /// <summary>Bind one received revision to a new, undoable UGUI player in the active scene.</summary>
    public static class DialogueSetup
    {
        const string ActionName = "Create Dialogue Player";

        [MenuItem("Cubisc/" + ActionName)]
        static void CreateFromSelection()
        {
            try
            {
                var player = Create(Selection.activeObject as TextAsset);
                Selection.activeGameObject = player.gameObject;
                EditorGUIUtility.PingObject(player);
            }
            catch (Exception error)
            {
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("无法创建对话播放器", error.Message, "关闭");
                Debug.LogError("Cubisc · " + error.Message);
            }
        }

        public static DialoguePlayer Create(TextAsset json)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请先退出播放模式，再创建对话播放器。");
            string path = json ? AssetDatabase.GetAssetPath(json) : "";
            if (!path.StartsWith("Assets/CubiscGenerated/", StringComparison.Ordinal) ||
                !path.EndsWith("/project.json", StringComparison.Ordinal))
                throw new InvalidDataException("请先用 Cubisc → Import Story Package 导入剧情，再选中生成的 project.json。");

            // Resolve the selected revision and all bindings before touching the scene.
            // Check the entire path from Assets, including any intermediate junctions.
            string jsonFile = StoryFiles.ResolveInside(Application.dataPath, path.Substring("Assets/".Length));
            if (!File.Exists(jsonFile)) throw new FileNotFoundException("找不到剧情文件 " + path);
            var project = JsonConvert.DeserializeObject<StoryProject>(json.text, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
                DateParseHandling = DateParseHandling.None, MaxDepth = 64
            });
            var errors = StoryGraph.Validate(project);
            if (errors.Count != 0) throw new InvalidDataException("剧情校验失败\n" + string.Join("\n", errors));

            string directory = Path.GetDirectoryName(jsonFile);
            string assetFolder = path.Substring(0, path.LastIndexOf('/') + 1);
            var ids = new List<string>();
            var images = new List<Texture2D>();
            var audioIds = new List<string>();
            var audio = new List<AudioClip>();
            var videoIds = new List<string>();
            var video = new List<VideoClip>();
            foreach (var media in project.assets)
            {
                string assetPath = assetFolder + media.path;
                string file = StoryFiles.ResolveInside(directory, media.path);
                if (!File.Exists(file)) throw new FileNotFoundException($"缺少素材 {media.id}\n{assetPath}");
                if (media.kind == "audio")
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (!clip && CubiscSettings.Current.Backend == AudioBackend.UnityAudio)
                        throw new InvalidDataException($"音频 {media.id} 无法解码，请转换为 WAV 或 Ogg Vorbis。\n{assetPath}");
                    audioIds.Add(media.id);
                    audio.Add(clip);
                    continue;
                }
                if (media.kind == "video")
                {
                    var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(assetPath);
                    if (!clip) throw new InvalidDataException($"视频 {media.id} 未被导入为 VideoClip，请检查容器和编码。\n{assetPath}");
                    videoIds.Add(media.id);
                    video.Add(clip);
                    continue;
                }
                if (media.kind != "image") continue;
                var image = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                if (!image) throw new InvalidDataException($"图片 {media.id} 未被导入为 Texture2D，请检查导入设置。\n{assetPath}");
                // Two distinct IDs may deliberately share one physical texture.
                ids.Add(media.id);
                images.Add(image);
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(ActionName);
            try
            {
                var root = new GameObject("Cubisc Canvas", typeof(RectTransform));
                Undo.RegisterCreatedObjectUndo(root, ActionName);
                root.layer = 5;
                var canvas = Undo.AddComponent<Canvas>(root);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = Undo.AddComponent<CanvasScaler>(root);
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = .5f;
                Undo.AddComponent<GraphicRaycaster>(root);

                var view = new GameObject("Cubisc Dialogue Player", typeof(RectTransform));
                Undo.RegisterCreatedObjectUndo(view, ActionName);
                view.layer = root.layer;
                var rect = (RectTransform)view.transform;
                Undo.SetTransformParent(rect, root.transform, ActionName);
                rect.localScale = Vector3.one;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var player = Undo.AddComponent<DialoguePlayer>(view);
                player.Configure(json, ids.ToArray(), images.ToArray());
                if (audio.Count > 0 || video.Count > 0 || project.boards.Count > 0)
                {
                    if (audio.Count > 0)
                        Undo.AddComponent<GameAudio>(view).Configure(audioIds.ToArray(), audio.ToArray());
                    var adapter = Undo.AddComponent<UnityDialogueMedia>(view);
                    adapter.Configure(videoIds.ToArray(), video.ToArray());
                    player.SetMedia(adapter);
                }
                EnsureEventSystem();
                Undo.CollapseUndoOperations(group);
                return player;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        static void EnsureEventSystem()
        {
            var existing = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            if (existing)
            {
                if (!existing.enabled || !Array.Exists(existing.GetComponents<BaseInputModule>(), module => module.enabled))
                    Debug.LogWarning("请在现有的 EventSystem 上启用事件系统和 UI 输入模块。", existing);
                return;
            }
            var host = new GameObject("EventSystem");
            Undo.RegisterCreatedObjectUndo(host, ActionName);
            Undo.AddComponent<EventSystem>(host);
#if ENABLE_INPUT_SYSTEM
            // Resolve the optional package only in the Editor. The saved scene
            // holds the real component reference and uses its default UI actions.
            foreach (var module in TypeCache.GetTypesDerivedFrom<BaseInputModule>())
            {
                if (module.FullName != "UnityEngine.InputSystem.UI.InputSystemUIInputModule") continue;
                Undo.AddComponent(host, module);
                return;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            Undo.AddComponent<StandaloneInputModule>(host);
#else
            throw new InvalidOperationException("未找到可用的 UI 输入模块。请安装 Input System 或启用旧版 Input Manager。");
#endif
        }
    }
}
