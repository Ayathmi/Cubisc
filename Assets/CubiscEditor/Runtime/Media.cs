using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cubisc.Audio;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        const string MediaPattern = "*.png;*.jpg;*.jpeg;*.wav;*.mp3;*.ogg;*.flac;*.mp4;*.webm;*.mov";
        const int AssetPageSize = 12;
        readonly Dictionary<string, Texture2D> imageCache = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Texture2D> thumbnails = new Dictionary<string, Texture2D>();
        int mediaPage;
        bool mediaCollapsed,subgraphsCollapsed;
        string mediaQuery = "";

        string AssetPath(string assetId)
        {
            var asset = P?.assets.Find(a => a.id == assetId);
            if (asset == null) throw new FileNotFoundException(L("没有匹配的资产 ", "Missing asset ") + assetId);
            var path = store.Resolve(folder, asset.path);
            return path;
        }

        Texture2D LoadImage(string assetId)
        {
            var item = P?.assets.Find(a => a.id == assetId && a.kind == "image");
            if (item == null) return null;
            if (imageCache.TryGetValue(item.path, out var cached) && cached) return cached;
            try
            {
                var image = DecodeMedia(ReadImageBytes(AssetPath(assetId)));
                imageCache[item.path] = image;
                return image;
            }
            catch (Exception ex)
            {
                Notify(L("图片打开失败 · ", "Image unavailable · ") + ex.Message, true);
                return null;
            }
        }

        void ReleaseImages()
        {
            foreach (var image in imageCache.Values) if (image) Destroy(image);
            foreach (var image in thumbnails.Values) if (image) Destroy(image);
            imageCache.Clear();
            thumbnails.Clear();
            mediaPage = 0;
        }

        // Reject oversized PNG/JPEG dimensions before asking the native decoder to allocate.
        static byte[] ReadImageBytes(string file)
        {
            using var stream = File.OpenRead(file);
            if (stream.Length > 64L * 1024 * 1024) throw new InvalidDataException(L("图片超过 64 MiB，请先制作代理图", "Image exceeds 64 MiB. Use a proxy."));
            using var reader = new BinaryReader(stream);
            int Big16() => reader.ReadByte() << 8 | reader.ReadByte();
            int Big32() => Big16() << 16 | Big16();
            int w = 0, h = 0;
            int magic = Big16();
            if (magic == 0x8950)
            {
                stream.Position = 16;
                w = Big32();
                h = Big32();
            }
            else if (magic == 0xffd8)
            {
                while (stream.Position < stream.Length && reader.ReadByte() == 0xff)
                {
                    int marker;
                    do marker = reader.ReadByte(); while (marker == 0xff);
                    if (marker == 0xda || marker == 0xd9) break;
                    if (marker == 1 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                    int length = Big16();
                    if (length < 2) break;
                    if (marker >= 0xc0 && marker <= 0xcf && marker != 0xc4 && marker != 0xc8 && marker != 0xcc)
                    {
                        reader.ReadByte();
                        h = Big16();
                        w = Big16();
                        break;
                    }
                    stream.Position += length - 2;
                }
            }
            if (w < 1 || h < 1 || w > 16384 || h > 16384 || (long)w * h > 33554432)
                throw new InvalidDataException(L("无法读取图片尺寸或像素数超过 32 MP", "Invalid image size or over 32 MP"));
            stream.Position = 0;
            return reader.ReadBytes((int)stream.Length);
        }

        static Texture2D DecodeMedia(byte[] bytes)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, bytes, true)) throw new InvalidDataException(L("图片数据无法解码", "Unable to decode image"));
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch
            {
                Destroy(texture);
                throw;
            }
        }

        static Texture2D CreateThumb(byte[] bytes)
        {
            var source = DecodeMedia(bytes);
            float ratio = Mathf.Min(1, 256f / Mathf.Max(source.width, source.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(source.width * ratio));
            int h = Mathf.Max(1, Mathf.RoundToInt(source.height * ratio));
            var prev = RenderTexture.active;
            var temp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var result = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(source, temp);
                RenderTexture.active = temp;
                result.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                result.Apply(false, true);
                return result;
            }
            catch
            {
                Destroy(result);
                throw;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(temp);
                Destroy(source);
            }
        }

        static void FitImage(Transform panel, Texture2D image, float w, float h)
        {
            float factor = Mathf.Min(w / image.width, h / image.height);
            float iw = image.width * factor, ih = image.height * factor;
            var view = RectAt(panel, "Artwork", (w - iw) / 2, (h - ih) / 2, iw, ih).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            view.texture = image;
        }

        // Decode at most one new thumbnail per frame, cancel as soon as its panel disappears.
        async UniTask LoadThumbs(RectTransform list, List<(RectTransform row, Media item)> items, int w=54, int h=54)
        {
            foreach (var pair in items)
            {
                if (!list || !list.gameObject.activeInHierarchy || !pair.row || !pair.row.gameObject.activeInHierarchy) return;
                var item = pair.item;
                try
                {
                    if (!thumbnails.TryGetValue(item.path, out var thumb) || !thumb)
                    {
                        string path = AssetPath(item.id);
                        byte[] bytes = await UniTask.RunOnThreadPool(() => ReadImageBytes(path));
                        if (!list || !list.gameObject.activeInHierarchy || !pair.row || !pair.row.gameObject.activeInHierarchy) return;
                        thumb = CreateThumb(bytes);
                        thumbnails[item.path] = thumb;
                    }
                    FitImage(pair.row, thumb, w, h);
                }
                catch (Exception)
                {
                    if (pair.row) Icon(pair.row, "photo", 15, 15, 24, Warn);
                }
                await UniTask.Yield();
            }
        }

        async UniTask ImportMedia(string source, Media replace = null, Action<Media> onSelected = null)
        {
            if (busy || P == null) return;
            var workspace = store;
            string directory = folder;
            var project = P;
            var cover = Box(popup, 0, 0, W, H, "000000CA", null, true);
            var progress = Box(cover, (W - 448) / 2, (H - 122) / 2, 448, 122, Panel, "rounded", true);
            Label(progress, L("正在复制并校验素材", "Copying and checking media"), 24, 16, 400, 42, 18, White, true);
            Label(progress, Path.GetFileName(source), 24, 60, 400, 34, 14, Muted);
            busy = true;
            try
            {
                string kind = StoryFiles.MediaKind(Path.GetExtension(source).ToLowerInvariant());
                if (replace != null && replace.kind != kind) throw new InvalidDataException(L("替换素材必须与原资产类型相同", "Choose a replacement of the same media type"));
                var item = await UniTask.RunOnThreadPool(() => workspace.ImportAsset(directory, source));
                if (!this || P != project || store != workspace || folder != directory) return;
                var duplicate = project.assets.Find(a => a.id == item.id || a.sha256 == item.sha256);
                if (duplicate != null && duplicate != replace)
                {
                    if (replace != null) throw new InvalidOperationException(L("此文件已在资产库中，请直接引用已有资产", "This file is already in the library. Use its existing reference."));
                    if (File.Exists(store.Resolve(folder, duplicate.path)))
                    {
                        if (onSelected != null) { onSelected(duplicate); Commit(); return; }
                        if (duplicate.kind == "video" && duplicate.frameCount == 0) ProbeImportedVideo(duplicate);
                        Notify(L("已在资产库，无需重复导入", "File already exists in the library"));
                        return;
                    }
                    replace = duplicate;
                }
                if (replace == null) project.assets.Insert(0, item);
                else
                {
                    replace.sha256 = item.sha256;
                    replace.path = item.path;
                    replace.frameCount = item.frameCount;
                    replace.sourceFps = item.sourceFps;
                    ReleaseImages();
                }
                filter = "";
                mediaCollapsed = false;
                mediaPage = 0;
                onSelected?.Invoke(replace ?? item);
                Commit();
                ProbeImportedVideo(replace ?? item);
                Notify(replace == null ? L("已复制到工作区", "Copied to workspace") : L("已替换文件，保留全部剧情引用", "Replaced file and kept existing references"));
            }
            catch (Exception ex)
            {
                if (this) Notify(L("导入失败 · ", "Import failed · ") + ex.Message, true);
            }
            finally
            {
                busy = false;
                if (cover) Destroy(cover.gameObject);
            }
        }

        static string AssetShortName(Media item)
        {
            string stem = Path.GetFileNameWithoutExtension(item.path);
            if (item.sha256?.Length >= 12 && stem.EndsWith("-" + item.sha256.Substring(0, 12), StringComparison.Ordinal))
                stem = stem.Substring(0, stem.Length - 13);
            return stem;
        }

        void MediaMenu(Media item)
        {
            var references = ReferencesFor("asset", item.id);
            var options = new List<(string, Action)>
            {
                (L("复制项目内路径", "Copy project path"), () => { GUIUtility.systemCopyBuffer = item.path; Notify(L("已复制 ", "Copied ") + item.path); }),
                (L("复制资产 ID", "Copy asset ID"), () => { GUIUtility.systemCopyBuffer = item.id; Notify(L("已复制 ", "Copied ") + item.id); }),
                (L("在文件夹中查看", "Show in Explorer"), () => Reveal(AssetPath(item.id))),
                (L("替换文件，保留引用", "Replace file and keep references"), () => PickFile(MediaPattern, L("替换同类型资产", "Replace with same media type"), path => ImportMedia(path, item).Forget())),
                (L("从库中移除", "Remove from library"), () => ConfirmRemoval("资产", AssetShortName(item), references, () =>
                {
                    P.assets.Remove(item);
                    ReleaseImages();
                    Commit();
                }))
            };
            Menu(L("资产详情  ·  ", "Asset  ·  ") + references.Count + L(" 处引用", " references"), options);
        }

        void InsertMedia(Media item)
        {
            var node = Focused;
            if (node == null || node.type != "Block")
            {
                Notify(L("请先在画布中选择一个段落，再添加素材", "Select a block on the canvas first"));
                return;
            }
            string op = item.kind == "image" ? "ShowCG" : item.kind == "video" ? "PlayVideo" : "PlayAudio";
            node.steps.Add(new Step { id = ID(), op = op, assetId = item.id });
            Commit();
            Notify(L("已添加至「", "Added to “") + Title(node) + L("」", "”"));
        }

        async UniTask Audition(Media item)
        {
            try
            {
                var result = await sound.Play(AssetPath(item.id), "SFX", "Preempt", "Started");
                if (!this || result == AudioResult.Cancelled || result == AudioResult.Superseded) return;
                Notify(sound.Status, result != AudioResult.Started);
            }
            catch (Exception ex) { if (this) Notify(ex.Message, true); }
        }

        void AssetLibrary(RectTransform list)
        {
            float width = list.sizeDelta.x - 24;
            Btn(list, L("导入资产", "Import asset"), 12, 4, width - 46, 38,
                () => PickFile(MediaPattern, L("选择图片、声音或视频", "Select image, audio or video"), path => ImportMedia(path).Forget()), "add", Accent);
            Btn(list, "", width - 26, 4, 38, 38, () =>
            {
                var dir = store.Resolve(folder, "assets");
                Directory.CreateDirectory(dir);
                Reveal(dir);
            }, "folders");
            var search = Edit(list, filter, 12, 50, width, 36, null, L("搜索名称或资产 ID", "Search by name or asset ID"));
            var rows = RectAt(list, "Asset rows", 0, 94, width + 24, 10);
            search.onValueChanged.AddListener(query =>
            {
                filter = query;
                Clear(rows);
                DrawAssetRows(rows, list, width);
            });
            DrawAssetRows(rows, list, width);
        }

        void DrawAssetRows(RectTransform list, RectTransform scrollContent, float width)
        {
            if (mediaQuery != filter) { mediaPage = 0; mediaQuery = filter; }
            var media = P.assets.Where(a => a.path.IndexOf(filter ?? "", StringComparison.OrdinalIgnoreCase) >= 0 ||
                a.id.IndexOf(filter ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            int pages = Math.Max(1, (media.Count + AssetPageSize - 1) / AssetPageSize);
            mediaPage = Mathf.Clamp(mediaPage, 0, pages - 1);
            float y=0;
            void Header(string id,string title,int count,int total,bool folded,Action toggle)
            {
                var header=Btn(list,"",12,y,width,32,()=>{
                    toggle();Clear(list);DrawAssetRows(list,scrollContent,width);
                },null,Panel);
                header.name="Assets."+id;
                var arrow=Box(header,9,9,14,14,Muted,"next");
                arrow.pivot=new Vector2(.5f,.5f);
                arrow.anchoredPosition=new Vector2(16,-16);
                if(!folded)arrow.localEulerAngles=new Vector3(0,0,-90);
                Label(header,title,32,0,width-114,32,13,White,true);
                Label(header,count==total?count.ToString():count+" / "+total,width-87,0,77,32,13,Muted,false,TextAnchor.MiddleRight);
                y+=39;
            }
            var subgraphs=P.subgraphs.Where(a=>string.IsNullOrEmpty(filter)||
                a.name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0||
                a.id.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            Header("Subgraphs",L("子图资产","Subgraphs"),subgraphs.Count,P.subgraphs.Count,subgraphsCollapsed,()=>subgraphsCollapsed=!subgraphsCollapsed);
            if(!subgraphsCollapsed)y=DrawSubgraphAssets(list,width,y,subgraphs);
            Header("Media",L("媒体","Media"),media.Count,P.assets.Count,mediaCollapsed,()=>mediaCollapsed=!mediaCollapsed);
            if(!mediaCollapsed&&media.Count==0&&subgraphs.Count==0)
            {
                EmptyPanel(list,y+20,"photo",string.IsNullOrWhiteSpace(filter)?L("无资产","No assets"):L("没有匹配的资产","No matching assets"));
                y+=156;
            }
            var queue = new List<(RectTransform, Media)>();
            foreach (var item in media.Skip(mediaPage * AssetPageSize).Take(mediaCollapsed?0:AssetPageSize))
            {
                var card = Box(list, 12, y, width, 110, Tile, "rounded");
                bool exists = File.Exists(store.Resolve(folder, item.path));
                var cover = Btn(card, "", 9, 8, 54, 54, () =>
                {
                    if (item.kind == "audio") { Audition(item).Forget(); return; }
                    if (item.kind == "video") { InsertMedia(item); return; }
                    var image = LoadImage(item.id);
                    if (!image) return;
                    var d = Dialog(AssetShortName(item), 892, 578);
                    FitImage(RectAt(d, "Image viewer", 24, 62, 844, 492), image, 844, 492);
                }, null, Field);
                if (item.kind == "image" && exists) queue.Add((cover, item));
                else Icon(cover, item.kind == "audio" ? "sound" : item.kind == "video" ? "movie" : "photo",
                    15, 15, 24, exists ? White : Warn);
                Label(card, AssetShortName(item), 73, 8, width - 82, 26, 14, White, true);
                Label(card, exists ? Path.GetExtension(item.path).TrimStart('.').ToUpperInvariant() : L("文件缺失", "File missing"),
                    73, 33, width - 80, 23, 12, exists ? Muted : Warn);
                Btn(card, L("添加至段落", "Add to block"), 8, 69, width - 55, 32, () => InsertMedia(item), "add", Field, White, 13);
                Btn(card, "", width - 40, 69, 32, 32, () => MediaMenu(item), "menu", Field);
                if (item.kind == "audio" && exists)
                    Btn(card, L("试听", "Play"), width - 64, 30, 56, 26, () => Audition(item).Forget(), null, Panel, White, 12);
                y += 118;
            }
            if (!mediaCollapsed && pages > 1)
            {
                Btn(list, "", 12, y, 38, 32, () => { mediaPage = Mathf.Max(0, mediaPage - 1); LeftPanel(); }, "back");
                Label(list, (mediaPage + 1) + " / " + pages, 60, y, width - 96, 32, 14, Muted, false, TextAnchor.MiddleCenter);
                Btn(list, "", width - 26, y, 38, 32, () => { mediaPage = Mathf.Min(pages - 1, mediaPage + 1); LeftPanel(); }, "next");
                y += 42;
            }
            list.sizeDelta = new Vector2(list.sizeDelta.x, y);
            SetHeight(scrollContent, y + 104);
            LoadThumbs(list, queue).Forget();
        }

        void VolumePanel(RectTransform list)
        {
            float width = list.sizeDelta.x - 24;
            Label(list, L("混音", "Mix"), 14, 2, width, 33, 15, White, true);
            string[] lanes = { "SFX", "Music", "UI" };
            string[] labels = { L("音效", "Effects"), L("音乐", "Music"), L("界面", "Interface") };
            var counters = new Text[3];
            float y = 45;
            for (int i = 0; i < lanes.Length; i++)
            {
                string lane = lanes[i];
                var card = Box(list, 12, y, width, 130, Tile, "rounded");
                Label(card, labels[i] == lane ? lane : labels[i] + "  ·  " + lane, 13, 6, width - 88, 36, 15, White, true);
                var level = Label(card, "", width - 75, 6, 62, 36, 14, White, true, TextAnchor.MiddleRight);
                var sliderRect = Box(card, 14, 42, width - 28, 25, "00000000", null, true);
                Box(sliderRect, 0, 10, width - 28, 5, Field);
                var bar = RectAt(sliderRect, "Gain", 0, 10, width - 28, 5);
                var fill = Box(bar, 0, 0, 0, 0, White);
                for (int tick = 0; tick <= 10; tick++)
                {
                    float at = (width - 28) * tick / 10f;
                    bool major = tick % 5 == 0;
                    Box(sliderRect, at, 20, 1, major ? 7 : 4, major ? Muted : Line);
                }
                var grip = Box(bar, 0, 0, 16, 11, White, "pill", true);
                grip.pivot = new Vector2(.5f, .5f);
                var slider = sliderRect.gameObject.AddComponent<Slider>();
                slider.navigation = new Navigation { mode = Navigation.Mode.None };
                slider.minValue = 0;
                slider.maxValue = 10;
                slider.wholeNumbers = true;
                slider.fillRect = fill;
                slider.handleRect = grip;
                slider.targetGraphic = grip.GetComponent<Image>();
                slider.value = sound.GetVolume(lane);
                level.text = slider.value + " / 10";
                slider.onValueChanged.AddListener(v =>
                {
                    level.text = v + " / 10";
                    sound.SetVolume(lane, v);
                });
                counters[i] = Label(card, "", 13, 79, width - 93, 34, 12, Muted);
                Btn(card, L("停止", "Stop"), width - 73, 80, 60, 32, () => sound.Stop(lane), null, Panel, White, 13);
                y += 142;
            }
            Btn(list, L("停止全部", "Stop all"), 12, y, width, 37, sound.StopAll, "sound");
            var state = Label(list, "", 15, y + 46, width - 6, 72, 13, Muted, false, TextAnchor.UpperLeft, true);
            SetHeight(list, y + 120);
            UpdateAudioPanel(list, lanes, counters, state).Forget();
        }

        async UniTask UpdateAudioPanel(RectTransform list, string[] lanes, Text[] counters, Text state)
        {
            int[] previous = { -1, -1, -1 };
            while (this && list && list.gameObject.activeInHierarchy)
            {
                for (int i = 0; i < lanes.Length; i++)
                {
                    int count = sound.Pending(lanes[i]);
                    if (count == previous[i]) continue;
                    previous[i] = count;
                    counters[i].text = L("队列中  ", "Queued  ") + count + " / 64";
                }
                if (state.text != sound.Status) state.text = sound.Status;
                await UniTask.Delay(200, ignoreTimeScale: true);
            }
        }
    }
}
