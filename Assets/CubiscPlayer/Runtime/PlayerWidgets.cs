using System;
using System.Collections.Generic;
using Cubisc.Motion;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Player
{
    public sealed partial class PlayerApp
    {
        const string Bg="161718", Panel="212224", Tile="2B2D2F", Line="3A3C3E", White="F5F5F5",
            Muted="A9AEB2", Mint="79E1BF", Dark="10251E", Danger="FF958B";
        readonly Dictionary<string,Sprite> sprites = new Dictionary<string,Sprite>();
        static Color C(string hex) => ColorUtility.TryParseHtmlString("#"+hex,out var c) ? c : Color.clear;

        static RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.gameObject.layer = 5;
            t.anchorMin = t.anchorMax = t.pivot = Vector2.up;
            t.anchoredPosition = new Vector2(x,-y);
            t.sizeDelta = new Vector2(width,height);
            return t;
        }

        static void Clear(Transform root)
        {
            if (!root) return;
            for (int i = root.childCount - 1; i >= 0; --i)
            {
                var obj = root.GetChild(i).gameObject;
                obj.SetActive(false);
                Destroy(obj);
            }
        }

        Sprite SpriteOf(string name)
        {
            if (sprites.TryGetValue(name,out var sprite)) return sprite;
            var texture = Resources.Load<Texture2D>("CubiscUI/"+name);
            if (!texture) return null;
            return sprites[name] = Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),
                Vector2.one*.5f,100,0,SpriteMeshType.FullRect,name=="rounded"?Vector4.one*15:Vector4.zero);
        }
        RectTransform Box(Transform p,float x,float y,float width,float height,string color,bool rounded=true,bool hit=false)
        {
            var t = Rect(p,"Panel",x,y,width,height);
            var image = t.gameObject.AddComponent<Image>();
            image.raycastTarget = hit;
            if (rounded) { image.sprite = SpriteOf("rounded"); image.type = Image.Type.Sliced; }
            image.color = C(color);
            return t;
        }
        void Icon(Transform p,string name,float x,float y,float size,string color=White)
        {
            if (name=="favorite" || name=="unfavorite")
            {
                Label(p,name=="favorite"?"★":"☆",x-3,y-4,size+6,size+8,Mathf.RoundToInt(size),color,false,TextAnchor.MiddleCenter);
                return;
            }
            var img = Rect(p,name,x,y,size,size).gameObject.AddComponent<Image>();
            img.sprite = SpriteOf(name);
            img.raycastTarget = false;
            img.color = C(color);
            img.preserveAspect = true;
        }
        Text Label(Transform p,string value,float x,float y,float width,float height,int size=20,string color=White,
            bool bold=false,TextAnchor align=TextAnchor.MiddleLeft, bool wrap=false)
        {
            var t = Rect(p,"Text",x,y,width,height).gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size;
            t.supportRichText = t.raycastTarget = false;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = align; t.color = C(color);
            t.text = value ?? "";
            if (!wrap)
            {
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.Min(size,14); t.resizeTextMaxSize = size;
            }
            return t;
        }
        Button Button(RectTransform r, Action click)
        {
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = r.GetComponent<Image>();
            button.targetGraphic.raycastTarget = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = new Color(.9f,.9f,.9f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(.72f,.72f,.72f);
            colors.fadeDuration = .1f;
            button.colors = colors;
            if (click == null) button.interactable = false;
            else button.onClick.AddListener(() => Guard(click));
            return button;
        }
        Button Btn(Transform p,string caption,float x,float y,float width,float height,Action click,
            string color=Tile,string ink=White,string icon=null,bool left=false)
        {
            var t = Box(p,x,y,width,height,color);
            t.name = string.IsNullOrEmpty(caption) ? icon ?? "Button" : caption;
            var b = Button(t,click);
            if (icon != null) Icon(t,icon,caption==""?(width-22)/2:16,(height-22)/2,22,ink);
            float offset = icon!=null?50: left?17:8;
            if (caption!="") Label(t,caption,offset,0,width-offset-8,height,19,click==null?Muted:ink,
                color==Mint,left||icon!=null?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter);
            return b;
        }
        static void Fade(RectTransform r)
        {
            var group = r.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            Tween.Fade(group,1,.16f,Ease.OutCubic);
        }
        RectTransform Dialog(string title,float width,float height,Action onBack=null,bool cross=true)
        {
            Clear(popup);
            back = onBack ?? Close;
            if (player) player.Pause(true);
            Box(popup,-5000,-5000,11536,10864,"000000A6",false,true);
            var body = Box(popup,(Width-width)/2,(Height-height)/2,width,height,Panel,true,true);
            Label(body,title,32,19,width-100,46,26,White,true);
            if (cross) Btn(body,"",width-68,20,42,42,back,Tile,White,"close");
            Fade(body);
            return body;
        }
        void Close()
        {
            Clear(popup);
            back = null;
            if (player) player.Pause(false);
        }
        void Confirm(string title,string details,string action,Action yes,Action cancel=null,bool destructive=false)
        {
            var box = Dialog(title,680,310,cancel);
            Label(box,details,32,76,616,132,21,White,false,TextAnchor.MiddleLeft,true);
            Btn(box,L("取消","Cancel"),340,234,140,48,cancel??Close);
            Btn(box,action,494,234,154,48,() => {Close(); yes();},destructive?Danger:Mint,Dark);
        }
        void Message(string text)
        {
            var body = Dialog(L("提示","Notice"),720,308);
            Label(body,text,32,80,656,131,20,White,false,TextAnchor.MiddleLeft,true);
            Btn(body,L("确定","OK"),526,232,162,48,Close,Mint,Dark);
        }
        void Notice(string text)
        {
            Clear(toast);
            var bar = Box(toast,438,28,660,56,"404244");
            Label(bar,text,15,0,630,56,19,White,false,TextAnchor.MiddleCenter);
            Fade(bar);
            toastTime = Time.unscaledTime+2.8f;
        }
        void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) { ShowError(ex); }
        }
        void ShowError(Exception ex)
        {
            Debug.LogWarning("Cubisc Player · " + ex);
            Message(ex.Message);
        }
        void Pager(Transform p,float x,float y,int page,int total,Action<int> select)
        {
            if (total <= 1) return;
            Btn(p,"",x,y,44,40,page>0 ? () => select(page-1) : null,Tile,page>0?White:Muted,"back");
            Label(p,(page+1)+" / "+total,x+48,y,78,40,17,Muted,false,TextAnchor.MiddleCenter);
            Btn(p,"",x+130,y,44,40,page+1<total ? () => select(page+1) : null,Tile,page+1<total?White:Muted,"next");
        }
    }
}
