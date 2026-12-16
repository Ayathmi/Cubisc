using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        Media NodeArtwork(Node n)
        {
            foreach (var step in n.steps)
            {
                var id = step.op switch
                {
                    "ShowCG" or "SetScene" => step.assetId,
                    "SetCast" => step.cast?.FirstOrDefault(a => a.state != "Hidden")?.assetId,
                    "PlayStoryboard" => P.boards.Find(b => b.id == step.boardId)?.clips.FirstOrDefault(c => c.op == "ShowCG")?.assetId,
                    _ => null
                };
                if (string.IsNullOrEmpty(id)) continue;
                var art = ImageAsset(id);
                if (art != null) return art;
            }
            return null;
        }

        Media ImageAsset(string id) => P.assets.Find(m => m.kind == "image" && m.id == id);

        string ImageCaption(string id, string empty)
        {
            if (string.IsNullOrEmpty(id)) return empty;
            var item = ImageAsset(id);
            return item == null ? L("图片已移除", "Missing image") : AssetShortName(item);
        }

        // Changing the image and importing it from disk are a single undo operation.
        void PickStageImage(string title, string selectedId, Action<string> set, string clear = null)
        {
            var d = Dialog(title, 856, 652);
            var search = Edit(d, "", 22, 66, 507, 38, null, L("搜索图片名称或资产 ID", "Search by name or asset ID"));
            Btn(d, L("导入图片", "Import image"), 540, 66, 139, 38, () =>
                PickFile("*.png;*.jpg;*.jpeg", L("导入图片", "Import image"),
                    file => ImportMedia(file, onSelected: item => { Dismiss(); set(item.id); }).Forget()), "add");
            if (clear != null)
                Btn(d, clear, 689, 66, 145, 38, () => { Dismiss(); set(""); Commit(); }, "close");
            var grid = RectAt(d, "Image picker", 22, 120, 812, 469);
            var footer = RectAt(d, "Image pages", 22, 600, 812, 34);
            int pageIndex = 0;
            void Draw()
            {
                Clear(grid);
                Clear(footer);
                string term = search.text.Trim();
                var images = P.assets.Where(m => m.kind == "image" &&
                    (term.Length == 0 || m.path.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        m.id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                if (images.Count == 0)
                {
                    EmptyPanel(grid, 155, "photo", term.Length == 0 ?
                        L("无图片", "No images") : L("无匹配图片", "No matching images"));
                    return;
                }
                const int size = 12;
                int pages = (images.Count + size - 1) / size;
                pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
                var queue = new List<(RectTransform, Media)>();
                int index = 0;
                foreach (var item in images.Skip(pageIndex * size).Take(size))
                {
                    bool selected = selectedId == item.id;
                    var b = Btn(grid, "", index % 4 * 205, index / 4 * 158, 196, 149,
                        () => { Dismiss(); set(item.id); Commit(); }, null, selected ? Accent : Tile);
                    b.name = "Image." + item.id;
                    var art = Box(b, 6, 6, 184, 108, Field, "rounded");
                    queue.Add((art, item));
                    Label(b, AssetShortName(item), 9, 115, selected ? 152 : 178, 33, 14);
                    if (selected) Icon(b, "check", 166, 122, 18, Teal);
                    BindTip(b, AssetShortName(item), item.path, "photo");
                    ++index;
                }
                LoadThumbs(grid, queue, 184, 108).Forget();
                Label(footer, L("图片  ", "Images  ") + images.Count, 2, 0, 170, 34, 14, Muted);
                if (pages > 1)
                {
                    Btn(footer, "", 627, 0, 38, 34, () => { if (pageIndex > 0) { --pageIndex; Draw(); } }, "back");
                    Label(footer, (pageIndex + 1) + " / " + pages, 666, 0, 107, 34, 14, White, false, TextAnchor.MiddleCenter);
                    Btn(footer, "", 774, 0, 38, 34, () => { if (pageIndex + 1 < pages) { ++pageIndex; Draw(); } }, "next");
                }
            }
            Draw();
            search.onValueChanged.AddListener(_ => { pageIndex = 0; Draw(); });
        }

        void ImageSlot(RectTransform list, float x, float y, float w, string label, string id,
            Action<string> set, string control, string empty, string clear)
        {
            var item = ImageAsset(id);
            var b = Btn(list, "", x, y, w, 66, () => PickStageImage(label, id, set, clear));
            b.name = control;
            var art = Box(b, 6, 6, 54, 54, Field, "rounded");
            if (item == null) Icon(art, "photo", 15, 15, 24);
            else LoadThumbs(b, new List<(RectTransform, Media)> { (art, item) }).Forget();
            Label(b, label, 70, 7, w - 103, 25, 14, White, true);
            Label(b, ImageCaption(id, empty), 70, 32, w - 103, 25, 13, item == null && !string.IsNullOrEmpty(id) ? Warn : Muted);
            Icon(b, "next", w - 25, 24, 16);
        }

        InputField BoundedInput(Transform p, string key, int value, int min, int max,
            float x, float y, float width, Action<int> set)
        {
            var field = Edit(p, value.ToString(), x, y, width, 34);
            field.name = key;
            field.contentType = InputField.ContentType.IntegerNumber;
            field.onEndEdit.AddListener(text =>
            {
                if (!int.TryParse(text, out int v) || v < min || v > max)
                {
                    field.SetTextWithoutNotify(value.ToString());
                    Notify(L($"请输入 {min} 到 {max} 之间的整数", $"Enter a whole number from {min} to {max}"), true);
                    return;
                }
                field.SetTextWithoutNotify(v.ToString());
                if (value == v) return;
                value = v;
                set(v);
                Commit(false);
            });
            return field;
        }
    }
}
