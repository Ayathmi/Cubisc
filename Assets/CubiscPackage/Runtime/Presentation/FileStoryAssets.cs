using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cubisc.Audio;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    /// <summary>
    /// Owns file-backed textures for a single installed game. Keep alive while the player
    /// or title screen uses them. Audio and video read their files only during playback.
    /// </summary>
    public sealed class FileStoryAssets : IDisposable
    {
        readonly string directory;
        readonly Dictionary<string, Media> index = new Dictionary<string, Media>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly HashSet<Texture2D> visible = new HashSet<Texture2D>();
        readonly List<RawImage> layers = new List<RawImage>();
        readonly List<string> unused = new List<string>();
        const long Budget = 192L << 20;
        long allocated;
        bool disposed, added;
        public StoryProject Story { get; }

        public FileStoryAssets(StoryProject story, string installedDirectory)
        {
            Story = story ?? throw new ArgumentNullException(nameof(story));
            directory = Path.GetFullPath(installedDirectory);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
            foreach (var item in Story.assets)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.id) || item.path == null ||
                    !item.path.StartsWith("assets/", StringComparison.Ordinal) ||
                    StoryFiles.MediaKind(Path.GetExtension(item.path).ToLowerInvariant()) != item.kind)
                    throw new InvalidDataException("Invalid file asset " + item?.id);
                // Keep the validated ID -> path binding independent of subsequent changes to the model.
                index.Add(item.id, new Media { id = item.id, path = item.path, kind = item.kind });
            }
        }

        Media Lookup(string id, string kind)
        {
            if (disposed) throw new ObjectDisposedException(nameof(FileStoryAssets));
            if (string.IsNullOrEmpty(id) || !index.TryGetValue(id, out var item) || item.kind != kind)
                throw new InvalidDataException("Missing " + kind + " asset " + id);
            return item;
        }

        string LocalFile(Media item)
        {
            string path = StoryFiles.ResolveInside(directory, item.path);
            if (!File.Exists(path)) throw new FileNotFoundException("Missing asset " + item.path);
            return path;
        }

        public void Bind(GameAudio sound) => sound.ConfigureFiles(id => LocalFile(Lookup(id, "audio")));

        internal string VideoUrl(string id)
        {
            var uri = new Uri(LocalFile(Lookup(id, "video")));
            if (!uri.IsFile) throw new InvalidDataException("Expected local media " + id);
            return uri.AbsoluteUri;
        }

        static long Size(Texture2D image) => 4L * image.width * image.height;

        Texture2D Remember(string path, byte[] bytes)
        {
            var image = DecodeMedia(bytes);
            images.Add(path, image);
            added = true;
            allocated += Size(image);
            return image;
        }

        // The caller borrows the image; it must not dispose or modify it.
        public Texture2D Image(string assetId)
        {
            if (string.IsNullOrEmpty(assetId)) return null;
            var item = Lookup(assetId, "image");
            if (images.TryGetValue(item.path, out var image)) return image;
            return Remember(item.path, ReadImageBytes(LocalFile(item)));
        }

        IEnumerable<string> FirstImages()
        {
            yield return Story.ui.dialogAssetId;
            var node = Story.nodes.Find(n => n.id == Story.entry);
            // Follow only unambiguous edges. Never execute a branch to predict a preload.
            for (int hops = 0; node != null && hops < 4; ++hops)
            {
                foreach (var step in node.steps)
                {
                    if (step.op is "SetScene" or "AnimatePortrait" or "ShowCG") yield return step.assetId;
                    if (step.op == "SetCast")
                        foreach (var actor in step.cast) if (actor.state != "Hidden") yield return actor.assetId;
                    if (step.op == "PlayStoryboard")
                    {
                        var board = Story.boards.Find(b => b.id == step.boardId);
                        if (board != null)
                            foreach (var clip in board.clips)
                                if (clip.op == "ShowCG" && clip.startMs < 2000) yield return clip.assetId;
                    }
                }
                if (string.IsNullOrEmpty(node.next)) break;
                node = Story.nodes.Find(n => n.id == node.next);
            }
            yield return Story.ui.optionAssetId;
            yield return Story.ui.optionHoverAssetId;
        }

        public async UniTask PrewarmAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (disposed) throw new ObjectDisposedException(nameof(FileStoryAssets));
            foreach (string id in FirstImages())
            {
                if (images.Count >= 12 || allocated >= Budget / 3) break;
                if (string.IsNullOrEmpty(id)) continue;
                var item = Lookup(id, "image");
                if (images.ContainsKey(item.path)) continue;
                var bytes = await UniTask.RunOnThreadPool(() => ReadImageBytes(LocalFile(item)), cancellationToken: token);
                token.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException(nameof(FileStoryAssets));
                if (!images.ContainsKey(item.path)) Remember(item.path, bytes);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }

        // Evict only inactive images, never a visible layer, a hover skin, or a texture
        // still sampled by the transition shader. Scan only on cache growth/redraw.
        internal void Trim(RectTransform root, CgTransition cg, bool redraw = false)
        {
            if (allocated <= Budget || (!added && !redraw)) return;
            added = false;
            void Pin(string id)
            {
                if (!string.IsNullOrEmpty(id) && index.TryGetValue(id, out var item) &&
                    images.TryGetValue(item.path, out var texture)) visible.Add(texture);
            }
            Pin(Story.ui.optionAssetId);
            Pin(Story.ui.optionHoverAssetId);
            Pin(cg.AssetId);
            Pin(cg.PreviousId);
            root.GetComponentsInChildren(false, layers);
            foreach (var layer in layers)
                if (layer.texture is Texture2D texture) visible.Add(texture);
            foreach (var pair in images)
                if (!visible.Contains(pair.Value)) unused.Add(pair.Key);
            foreach (string key in unused)
            {
                allocated -= Size(images[key]);
                Release(images[key]);
                images.Remove(key);
            }
            visible.Clear();
            layers.Clear();
            unused.Clear();
        }

        static void Release(Texture2D texture)
        {
            if (!texture) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var texture in images.Values) Release(texture);
            images.Clear();
        }

        public static Texture2D LoadImageFile(string path) => DecodeMedia(ReadImageBytes(path));

        // Reject oversized PNG/JPEG dimensions before asking the native decoder to allocate.
        public static byte[] ReadImageBytes(string file, bool english = true)
        {
            using var stream = File.OpenRead(file);
            if (stream.Length > 64L * 1024 * 1024) throw new InvalidDataException(english ? "Image exceeds 64 MiB. Use a proxy." : "图片超过 64 MiB，请先制作代理图");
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
                throw new InvalidDataException(english ? "Invalid image size or over 32 MP" : "无法读取图片尺寸或像素数超过 32 MP");
            stream.Position = 0;
            return reader.ReadBytes((int)stream.Length);
        }

        public static Texture2D DecodeMedia(byte[] bytes, bool english = true)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, bytes, true)) throw new InvalidDataException(english ? "Unable to decode image" : "图片数据无法解码");
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch
            {
                Release(texture);
                throw;
            }
        }
    }
}
