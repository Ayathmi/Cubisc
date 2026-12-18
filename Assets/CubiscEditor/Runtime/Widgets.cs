using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cubisc.Motion;
using UnityEngine.EventSystems;

namespace Cubisc.Studio
{
    public sealed class Gesture : MonoBehaviour, IPointerClickHandler, IPointerDownHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, IScrollHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<PointerEventData> click, down, begin, drag, end, wheel;
        public Action<bool> hover;
        public void OnPointerClick(PointerEventData e) { if (!e.dragging) click?.Invoke(e); }
        public void OnPointerDown(PointerEventData e) => down?.Invoke(e);
        public void OnBeginDrag(PointerEventData e) => begin?.Invoke(e);
        public void OnDrag(PointerEventData e) => drag?.Invoke(e);
        public void OnEndDrag(PointerEventData e) => end?.Invoke(e);
        public void OnScroll(PointerEventData e) => wheel?.Invoke(e);
        public void OnPointerEnter(PointerEventData e) => hover?.Invoke(true);
        public void OnPointerExit(PointerEventData e) => hover?.Invoke(false);
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class Wires : MaskableGraphic
    {
        public bool vertical,straight,mini;
        public readonly List<(Vector2 a,Vector2 b,Color color)> lines = new List<(Vector2, Vector2, Color)>();
        // Port coordinates may extend beyond this graphic while the canvas is panned.
        public override void Cull(Rect clipRect,bool validRect) => canvasRenderer.cull=!validRect;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var line in lines)
            {
                Vector2 a = line.a, b = line.b;
                float handle = straight?0:Mathf.Clamp(Mathf.Abs(vertical?b.y-a.y:b.x-a.x)*.48f,mini?3:22,mini?26:220);
                var tangent=vertical?Vector2.up:Vector2.right;
                Vector2 p=straight?Vector2.Lerp(a,b,.33f):a+tangent*handle, q=straight?Vector2.Lerp(a,b,.67f):b-tangent*handle;
                int steps=Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(a,b)/10),12,60);
                if (vh.currentVertCount + (steps+1)*4 > 64000) break;
                for(int i=0; i<=steps; ++i)
                {
                    float t=(float)i/steps,u=1-t;
                    var c=u*u*u*a+3*t*u*u*p+3*t*t*u*q+t*t*t*b;
                    var d=(u*u*(p-a)+2*t*u*(q-p)+t*t*(b-q)).normalized;
                    var n=new Vector2(-d.y,-d.x)*(mini?.58f:1);
                    c.y=-c.y;
                    int j=vh.currentVertCount;
                    Color col=line.color, clear=col; clear.a=0;
                    vh.AddVert(c-2*n,clear,Vector2.zero); vh.AddVert(c-n,col,Vector2.zero);
                    vh.AddVert(c+n,col,Vector2.zero); vh.AddVert(c+2*n,clear,Vector2.zero);
                    if(i==0) continue;
                    for(int k=j;k<j+3;++k)
                    {
                        vh.AddTriangle(k-4,k,k+1);
                        vh.AddTriangle(k-4,k+1,k-3);
                    }
                }
            }
        }
    }

    public sealed class ControlMotion : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler,IPointerUpHandler
    {
        public Image image;
        public Color rest;
        bool over;
        public void OnPointerEnter(PointerEventData e){over=true;Hover();}
        public void OnPointerExit(PointerEventData e){over=false;Hover();}
        void Hover()=>Tween.Color(image,over?Color.Lerp(rest,new Color(1,1,1,rest.a),.12f):rest,.13f);
        public void OnPointerDown(PointerEventData e)=>Tween.Color(image,Color.Lerp(rest,new Color(.76f,.76f,.76f,1),.35f),.06f);
        public void OnPointerUp(PointerEventData e)=>Hover();
        void OnDisable(){if(image){Tween.Kill(image);image.color=rest;}over=false;}
    }

    public sealed partial class StudioApp
    {
        const string Bg="161616", Panel="232323", Field="161616", Tile="333333", Line="424242",
            White="F4F4F4", Muted="B2B2B2", Cyan="69D9E9", Accent="494949", Teal="65DBAF", Warn="F5B35B", Pink="EF907A";
        Font font;
        readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        static Color C(string hex) => ColorUtility.TryParseHtmlString("#"+hex,out var c)?c:Color.clear;
        Sprite SpriteOf(string id)
        {
            if(sprites.TryGetValue(id,out var s)) return s;
            var t=Resources.Load<Texture2D>("CubiscUI/"+id);
            if(!t) throw new Exception("缺少位图 "+id);
            var border=id=="rounded"?new Vector4(15,15,15,15):Vector4.zero;
            return sprites[id]=Sprite.Create(t,new Rect(0,0,t.width,t.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,border);
        }
        static RectTransform RectAt(Transform parent,string id,float x,float y,float w,float h)
        {
            var r=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();
            r.gameObject.layer=5;
            r.SetParent(parent,false);
            r.pivot=r.anchorMin=r.anchorMax=Vector2.up;
            r.anchoredPosition=new Vector2(x,-y); r.sizeDelta=new Vector2(w,h);
            return r;
        }
        static void Clear(Transform p)
        {
            if(!p) return;
            for(int i=p.childCount-1;i>=0;--i)
            {
                var g=p.GetChild(i).gameObject;
                g.SetActive(false); Destroy(g);
            }
        }
        RectTransform Box(Transform p,float x,float y,float w,float h,string color,string shape=null,bool hit=false)
        {
            var r=RectAt(p,shape??"Panel",x,y,w,h);
            var im=r.gameObject.AddComponent<Image>();
            im.color=C(color);im.raycastTarget=hit;
            if(shape!=null)
            {
                im.sprite=SpriteOf(shape);
                if(shape=="rounded"){im.type=Image.Type.Sliced;im.pixelsPerUnitMultiplier=1.6f;}
            }
            return r;
        }
        void Icon(Transform p,string name,float x,float y,float size=18,string color=Muted)
            =>Box(p,x,y,size,size,color,name);
        Text Label(Transform p,string text,float x,float y,float w,float h,int size=15,string color=White,
            bool bold=false,TextAnchor align=TextAnchor.MiddleLeft,bool wrap=false)
        {
            var r=RectAt(p,"Label",x,y,w,h);
            var t=r.gameObject.AddComponent<Text>();
            t.raycastTarget=false;t.font=font;t.supportRichText=false;
            t.text=text??"";t.color=C(color);t.fontSize=size;t.alignment=align;
            t.horizontalOverflow=wrap?HorizontalWrapMode.Wrap:HorizontalWrapMode.Overflow;
            t.verticalOverflow=VerticalWrapMode.Truncate;
            if(bold)t.fontStyle=FontStyle.Bold;
            if(English&&!wrap && t.preferredWidth>w && size>12)t.fontSize=Mathf.Max(12,Mathf.FloorToInt(size*w/t.preferredWidth));
            if(!wrap && (t.preferredWidth>w || t.text.Contains("\n")))
            {
                var str=t.text.Replace("\r"," ").Replace("\n"," ");
                int lo=0,hi=str.Length;
                while(lo<hi)
                {
                    int mid=(lo+hi+1)/2;t.text=str.Substring(0,mid)+"…";
                    if(t.preferredWidth<=w)lo=mid;else hi=mid-1;
                }
                t.text=str.Substring(0,lo)+"…";
            }
            return t;
        }
        RectTransform Btn(Transform p,string label,float x,float y,float w,float h,Action action,
            string icon=null,string bg=Tile,string fg=White,int size=14)
        {
            var r=Box(p,x,y,w,h,bg,"rounded",true);
            r.name=label!=""?label:icon??"Action";
            var b=r.gameObject.AddComponent<Button>();
            b.targetGraphic=r.GetComponent<Image>();
            var colors=b.colors;
            colors.colorMultiplier=1.3f;colors.normalColor=colors.selectedColor=new Color(.77f,.77f,.77f,1);
            colors.highlightedColor=Color.white;colors.pressedColor=new Color(.62f,.62f,.62f);
            colors.fadeDuration=.08f;b.colors=colors;
            b.navigation=new Navigation {mode=Navigation.Mode.None};
            b.onClick.AddListener(()=>Guard(action));
            b.transition=Selectable.Transition.None;
            var fx=r.gameObject.AddComponent<ControlMotion>();
            fx.image=r.GetComponent<Image>();fx.rest=fx.image.color;
            if(icon!=null) Icon(r,icon,label==""?(w-18)/2:11,(h-18)/2,18,fg);
            if(label!="") Label(r,label,icon==null?5:36,0,w-(icon==null?10:42),h,size,fg,false,icon==null?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft);
            return r;
        }
        InputField Edit(Transform p,string value,float x,float y,float w,float h,Action<string> set=null,string hint="",bool multi=false)
        {
            var r=Box(p,x,y,w,h,Field,"rounded",true);
            r.name="Edit "+hint;
            var t=Label(r,"",10,5,w-20,h-10,15,White,false,multi?TextAnchor.UpperLeft:TextAnchor.MiddleLeft,multi);
            var holder=Label(r,T(hint),10,5,w-20,h-10,14,"989898",false,multi?TextAnchor.UpperLeft:TextAnchor.MiddleLeft,multi);
            var f=r.gameObject.AddComponent<InputField>();f.textComponent=t;f.placeholder=holder;
            f.targetGraphic=r.GetComponent<Image>(); f.customCaretColor=true;f.caretColor=C(White);
            f.selectionColor=C("838383AF"); f.lineType=multi?InputField.LineType.MultiLineNewline:InputField.LineType.SingleLine;
            f.text=value??"";
            if(set!=null)f.onEndEdit.AddListener(v=>{if(v!=value)Guard(()=>{set(v);value=v;});});
            return f;
        }
        // Author in seconds while retaining exact millisecond resolution in the interchange format.
        void Seconds(Transform parent, int milliseconds, float x, float y, float width, Action<int> apply, int maximum = int.MaxValue)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string Display(int ms) => (ms / 1000m).ToString("0.###", culture);
            var field = Edit(parent, Display(milliseconds), x, y, width, 36);
            field.name = "Duration.Seconds";
            field.onEndEdit.AddListener(raw => Guard(() =>
            {
                if (!decimal.TryParse(raw.Trim().Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
                    culture, out decimal seconds) || seconds > maximum / 1000m)
                {
                    field.SetTextWithoutNotify(Display(milliseconds));
                    Notify(L($"请填写 0 至 {Display(maximum)} 秒。", $"Enter a duration between 0 and {Display(maximum)} seconds."), true);
                    return;
                }
                int next = (int)decimal.Round(seconds * 1000, 0, MidpointRounding.AwayFromZero);
                field.SetTextWithoutNotify(Display(next));
                if (milliseconds == next) return;
                apply(next);
                milliseconds = next;
                Commit(false);
                DrawGraph();
            }));
        }
        RectTransform Scroll(Transform p,float x,float y,float w,float h,out ScrollRect scroll)
        {
            var r=Box(p,x,y,w,h,"00000000",null,true);
            r.gameObject.AddComponent<RectMask2D>();
            var holder=RectAt(r,"List",0,0,w,h);
            scroll=r.gameObject.AddComponent<ScrollRect>();scroll.content=holder;scroll.viewport=r;
            scroll.horizontal=false;scroll.vertical=true;scroll.scrollSensitivity=38;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            var background=C(Bg);
            for(Transform parent=p;parent;parent=parent.parent)
                if(parent.TryGetComponent<Image>(out var image)&&image.color.a>.95f)
                {background=image.color;break;}
            Cubisc.Presentation.ScrollFeather.Attach(scroll,background);
            return holder;
        }
        static void SetHeight(RectTransform r,float size) => r.sizeDelta=new Vector2(r.sizeDelta.x,Mathf.Max(size,r.parent.GetComponent<RectTransform>().rect.height));
        static void Appear(RectTransform r,float offset=8)
        {
            var cg=r.GetComponent<CanvasGroup>()??r.gameObject.AddComponent<CanvasGroup>();
            cg.alpha=.12f;Tween.Fade(cg,1,.14f);
            var end=r.anchoredPosition;
            r.anchoredPosition=end+Vector2.down*offset;
            Tween.Move(r,end,.22f);
        }
        void Guard(Action op)
        {
            try{op?.Invoke();}
            catch(Exception ex){Debug.LogWarning(ex);Notify(ex.Message,true);}
        }
    }
}
