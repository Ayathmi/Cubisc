using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Cubisc.Motion;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        const float Right=370,CW=244;
        float Left=>collapsed?63:330;
        float WorkWidth=>viewW-(current!=""&&!inspectorHidden?Right+26:0);
        bool collapsed,inspectorHidden,branchView;
        void ResetGraph(){inspectorHidden=collapsed=mediaCollapsed=subgraphsCollapsed=menuTab=false;releaseList=null;CancelCable();ClearHints();}
        RectTransform viewport,board,sidebar,detail,map,tools;
        Text status,zoomText,hint;
        RawImage grid;
        Wires wires;
        Vector2 pan=Vector2.one*30,dragStart,pendingPoint;
        float zoom=1,viewW,viewH;
        RectTransform marquee;
        readonly Dictionary<string,RectTransform> cards=new Dictionary<string,RectTransform>();
        readonly Dictionary<string,List<StoryEdge>> ports=new Dictionary<string,List<StoryEdge>>();
        readonly Dictionary<string,List<string>> inputs=new Dictionary<string,List<string>>();
        readonly Dictionary<RectTransform,string> targets=new Dictionary<RectTransform,string>();
        readonly Dictionary<string,Vector2> movement=new Dictionary<string,Vector2>();
        StoryEdge? wiring;
        
        string lastClick;
        float lastClickAt;
        static readonly string[] types={"Entry","Block","Choice","If","Jump","End","Subgraph"};
        static readonly string[] names={"入口","段落","选择分支","条件分支","跳转","结局","子图"};
        static readonly string[] colors={Teal,"72BAEC",Pink,Warn,Cyan,"F28178","ACC7D5"};
        static readonly string[] icons={"play","chat","branch","tune","arrow","end","group"};
        static int TypeIdx(Node n)=>Mathf.Max(0,Array.IndexOf(types,n.type));
        static string Title(Node n)=>n==null?T("未连接"):string.IsNullOrWhiteSpace(n.title)?TypeName(TypeIdx(n)):n.title;
        static string PortName(Node n,string port)
        {
            switch(port){
                case "next":return T("继续");
                case "then":return T("条件成立");
                case "else":return T("否则");
                case "fallback":return T("保底出口");
                default:return n.options.Find(o=>o.id==port)?.text??port;
            }
        }
        void Link(Node n,string port,string id)
        {
            if(!string.IsNullOrEmpty(id)&&N(id)?.type=="Entry")
                throw new InvalidOperationException(L("故事开始节点不能作为连线目标。","The story entry cannot receive a link."));
            switch(port){
                case "next":n.next=id;break;
                case "then":n.then=id;break;case "else":n.@else=id;break;
                case "fallback":n.fallback=id;break;default:var opt=n.options.Find(o=>o.id==port);if(opt!=null)opt.target=id;break;
            }
        }
        void SelectOnly(string id)
        {
            inspectorHidden=false;current=id??"";selected.Clear();if(current!="")selected.Add(current);
        }
        void ProjectSettingsDialog()
        {
            var d=Dialog(T("项目设置"),580,290);
            Label(d,T("项目标题"),24,64,120,40,14,Muted);
            var title=Edit(d,P.title,142,64,414,40);
            Label(d,T("内容版本"),24,119,118,40,14,Muted);
            var version=Edit(d,P.contentVersion,142,119,414,40);
            Label(d,T("项目 ID"),24,174,118,40,14,Muted);
            Label(d,P.projectId,142,174,410,40,14);
            Btn(d,L("发行与主菜单","Release & main menu"),24,228,202,40,()=>Apply(true),"export");
            Btn(d,T("取消"),342,228,98,40,Dismiss);
            Btn(d,T("应用"),452,228,104,40,()=>Apply(false),null,Accent);
            void Apply(bool publish)
            {
                if(string.IsNullOrWhiteSpace(title.text))
                {Notify(T("项目名称不能为空"),true);return;}
                P.title=title.text.Trim();P.contentVersion=version.text;
                if(publish){section="release";collapsed=false;}
                Dismiss();Commit(false);EditorPage();
            }
        }
        void EditorPage()
        {
            cameraTween.Kill();sidebarTween.Kill();
            ClearHints();Clear(page);CancelCable();
            viewW=W-Left;viewH=H-102;
            Box(page,0,0,W,H,Bg);
            var bar=Box(page,0,0,W,65,Panel);
            bar.name="Studio toolbar";
            void Tool(float x,string icon,string label,Action action,string description="")
            {
                var button=Btn(bar,"",x,12,41,41,action,icon,Panel);
                button.name="Toolbar."+icon;BindTip(button,label,description,icon);
            }
            void Divider(float x)=>Box(bar,x,19,1,27,Line);
            Icon(bar,"logo",14,10,45,White);
            Divider(70);
            Tool(82,"home",T("项目主页"),ReturnHome);
            var title=Label(bar,P.title,136,9,Mathf.Min(505,W-1010),46,18,White,true);
            float after=150+Mathf.Min(title.preferredWidth,title.rectTransform.rect.width);
            Label(bar,P.contentVersion,after,17,108,31,13,Muted,false,TextAnchor.MiddleCenter).name="Project.Version";
            Tool(after+118,"tune",T("项目设置"),ProjectSettingsDialog);
            status=Label(bar,dirty?L("未保存","Unsaved"):"",after+169,10,104,46,13,Muted);
            Tool(W-592,"undo",L("撤销   Ctrl+Z","Undo   Ctrl+Z"),()=>History(false));
            Tool(W-547,"redo",L("重做   Ctrl+Y","Redo   Ctrl+Y"),()=>History(true));
            Divider(W-493);
            Tool(W-482,"language",English?"切换到中文":"Switch to English",ToggleLanguage);
            Tool(W-435,"save",T("保存")+"   Ctrl+S",()=>{Save();Notify(T("已保存到当前工作区"));});
            Tool(W-388,"check",T("校验"),Problems,L("检查剧情路线、变量、分镜和素材引用。","Check story routes, variables, sequences and media references."));
            Tool(W-341,"export",T("导出"),Export,L("导出 .cubisc、ZIP 或使用 Cubisc Player 测试。","Export .cubisc or ZIP, or test in Cubisc Player."));
            Divider(W-285);
            Btn(bar,T("从此处"),W-268,13,118,39,()=>Preview(Focused?.id),"play");
            Btn(bar,T("预览"),W-139,13,116,39,()=>Preview(),"play",Accent);
            Box(page,0,65,W,1,Line);
            var rail=Box(page,0,66,62,viewH,Panel);
            string[] sections={"graph","assets","vars","boards","audio","skin","release"}, glyph={"graph","photo","variable","movie","sound","skin","export"};
            string[] captions={T("剧情"),T("资产"),T("变量"),T("分镜"),T("声音"),L("界面","UI"),L("发行","Release")};
            for(int i=0;i<sections.Length;i++)
            {
                var s=sections[i];bool active=s==section;
                var tab=Btn(rail,"",9,16+i*75,44,40,()=>{filter="";ToggleSidebar(s);},glyph[i],active&&!collapsed?Accent:Panel,active?White:Muted);
                if(s=="release")tab.name="Release.Open";
                Label(rail,captions[i],0,55+i*75,62,24,12,active?White:Muted,false,TextAnchor.MiddleCenter);
            }
            Btn(rail,"",10,viewH-106,42,38,()=>ToggleSidebar(section),"fold");
            Btn(rail,"?",10,viewH-56,42,38,Help);
            Box(page,62,66,1,viewH,Line);
            sidebar=Box(page,63,66,267,viewH,"1D1D1D",null,true);sidebar.gameObject.SetActive(!collapsed);
            rail.SetAsLastSibling();
            viewport=Box(page,Left,66,viewW,viewH,"131313",null,true);
            viewport.gameObject.AddComponent<RectMask2D>();
            grid=RectAt(viewport,"Dot grid",0,0,viewW,viewH).gameObject.AddComponent<RawImage>();
            grid.texture=Resources.Load<Texture2D>("CubiscUI/grid");grid.texture.wrapMode=TextureWrapMode.Repeat;
            grid.color=C("525252");grid.raycastTarget=false;
            board=RectAt(viewport,"Canvas",0,0,viewW,viewH);
            tools=RectAt(viewport,"Navigation",0,0,viewW,viewH);
            var mouse=viewport.gameObject.AddComponent<Gesture>();
            BindGraphGesture(mouse);
            detail=Box(page,0,0,Right,viewH-245,Panel,"rounded",true);
            PlaceInspector();
            var foot=Box(page,0,H-36,W,36,Panel);
            Box(foot,0,0,W,1,Line);
            hint=Label(foot,"",20,1,W-412,34,13,Muted);
            Label(foot,L("Tab  添加节点      F  适应画布      F5  预览","Tab  Add node       F  Fit graph       F5  Preview"),W-367,1,344,34,13,Muted);
            RefreshGraph();
        }
        static bool Multi()=>Keyboard.current!=null&&(Keyboard.current.ctrlKey.isPressed||Keyboard.current.shiftKey.isPressed);
        static bool Space()=>Keyboard.current!=null&&Keyboard.current.spaceKey.isPressed;
        Vector2 Local(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,e.position,null,out var local);
            return new Vector2(local.x,-local.y);
        }
        TweenHandle cameraTween;
        void Wheel(PointerEventData e)=>ZoomAt(Local(e),e.scrollDelta.y>0?1.12f:.89f,false);
        void ZoomAt(Vector2 pivot,float by,bool animate=true)
        {
            var z=Mathf.Clamp(zoom*by,.24f,2f);
            MoveCamera(pivot-(pivot-pan)*(z/zoom),z,animate);
        }
        public void Fit()=>FitGraph(true);
        void FitGraph(bool animate)
        {
            if(cards.Count==0){MoveCamera(new Vector2(60,150),1,animate);return;}
            float left=cards.Keys.Min(id=>N(id).x),top=cards.Keys.Min(id=>N(id).y);
            float width=cards.Keys.Max(id=>N(id).x)+CW-left;
            float height=cards.Max(kv=>N(kv.Key).y+kv.Value.sizeDelta.y)-top;
            float z=Mathf.Clamp(Mathf.Min((WorkWidth-82)/width,(viewH-185)/height),.24f,1.1f);
            MoveCamera(new Vector2(WorkWidth*.5f,viewH*.46f)-z*new Vector2(left+width/2,top+height/2),z,animate);
        }
        void MoveCamera(Vector2 position,float scaleTo,bool animate=true)
        {
            cameraTween.Kill();
            var end=new Vector4(position.x,position.y,scaleTo,0);
            var start=new Vector4(pan.x,pan.y,zoom,0);
            if(!animate||start==end){ApplyCamera(end);return;}
            cameraTween=Tween.To(start,end,.29f,ApplyCamera,Ease.InOutCubic,viewport);
        }
        void ApplyCamera(Vector4 value)
        {
            pan=new Vector2(value.x,value.y);zoom=value.z;TransformGraph();
        }
        void TransformGraph()
        {
            board.localScale=Vector3.one*zoom;
            board.anchoredPosition=new Vector2(pan.x,-pan.y);
            float cell=24*zoom;if(cell<13)cell*=2;
            grid.uvRect=new Rect(-pan.x/cell,(pan.y-viewH)/cell,viewport.sizeDelta.x/cell,viewH/cell);
            if(zoomText)zoomText.text=Mathf.RoundToInt(zoom*100)+"%";
        }
        void RefreshGraph()
        {
            if(!viewport)return;
            ClearHints();DrawGraph();if(!collapsed)LeftPanel();Inspector();
        }
        Node Proxy(string id)
        {
            Node n=N(id);
            for(int depth=0;n!=null&&depth<=P.nodes.Count;depth++)
            {
                if((n.parent??"")==group)return n;
                if(string.IsNullOrEmpty(n.parent))break;
                n=N(n.parent);
            }
            return null;
        }
        void DrawGraph()
        {
            Clear(board);Clear(tools);cards.Clear();targets.Clear();outputSockets.Clear();ports.Clear();inputs.Clear();
            wires=RectAt(board,"Connections",0,0,viewW,viewH).gameObject.AddComponent<Wires>();wires.raycastTarget=false;
            var previews=new List<(RectTransform,Media)>();
            foreach(var n in P.nodes.Where(n=>(n.parent??"")==group))
            {
                bool sub=n.type=="Subgraph";
                var ins=inputs[n.id]=sub?StoryGraph.Inputs(P,n.id):
                    n.type=="Entry"?new List<string>():new List<string>{n.id};
                if(sub&&ins.Count==0)
                {
                    var first=P.nodes.Find(a=>a.type!="Subgraph"&&a.type!="Entry"&&Proxy(a.id)==n);
                    if(first!=null)ins.Add(first.id);
                }
                var outs=ports[n.id]=(sub?StoryGraph.Boundary(P,n.id,false):StoryGraph.Edges(n)).ToList();
                var artwork=NodeArtwork(n);
                float h=99+Mathf.Max(1,outs.Count,ins.Count)*31+(artwork!=null?134:0);
                int ix=TypeIdx(n);string tint=colors[ix];
                var card=Box(board,n.x,n.y,CW,h,selected.Contains(n.id)?Cyan:"474747","rounded",true);
                card.name=n.id;cards[n.id]=card;
                var face=Box(card,2,2,CW-4,h-4,"262626","rounded");
                Box(face,0,0,CW-4,41,"343434","rounded");
                Icon(face,icons[ix],12,11,19,tint);
                Label(face,Title(n),39,1,CW-128,39,15,White,true);
                Label(face,string.IsNullOrEmpty(n.prefabId)?TypeName(ix):L("子图实例","Instance"),CW-95,2,81,37,12,tint,false,TextAnchor.MiddleRight);
                string summary=NodeSummary(n);
                Label(face,summary,13,46,CW-30,32,14,Muted);
                Box(face,12,80,CW-28,1,Line);
                if(artwork!=null)
                {
                    var area=Box(face,12,h-137,CW-28,122,Bg,"rounded");
                    previews.Add((area,artwork));
                }
                for(int i=0;i<ins.Count;i++)
                {
                    string target=ins[i];
                    var socket=Socket(card,0,104+i*31,Teal);targets[socket]=target;
                    Label(card,sub?T("输入 ")+(i+1):T("输入"),15,89+i*31,65,30,12,Muted);
                    var g=socket.gameObject.AddComponent<Gesture>();
                    BindGraphGesture(g,n,null,target);
                }
                for(int i=0;i<outs.Count;i++)
                {
                    StoryEdge edge=outs[i];
                    Label(card,sub?T("输出 ")+(i+1):PortName(n,edge.Port),76,89+i*31,CW-92,30,13,tint,false,TextAnchor.MiddleRight);
                    var socket=Socket(card,CW,104+i*31,tint);
                    var g=socket.gameObject.AddComponent<Gesture>();g.wheel=Wheel;
                    BindGraphGesture(g,n,edge);
                }
                var gesture=card.gameObject.AddComponent<Gesture>();BindGraphGesture(gesture,n);
                gesture.hover=show=>{
                    if(!show||(!modal&&dragTool==Tool.None&&wiring==null&&reverseInput==null))HoverTip(card,ix,show);
                };
            }
            DrawLines();NavigationTools();TransformGraph();
            if(previews.Count>0)LoadThumbs(board,previews,216,122).Forget();
            hint.text=L($"{cards.Count} 个节点    /    已选择 {selected.Count}      ·      中键平移      右击添加      Ctrl + 拖动切线",$"{cards.Count} nodes    /    {selected.Count} selected      ·      Middle drag to pan      Right click to add      Ctrl + drag to cut");
        }
        RectTransform Socket(Transform p,float x,float y,string tint)
        {
            var r=Box(p,x-13,y-13,26,26,"00000000",null,true);
            Box(r,5,5,16,16,tint,"pill");Box(r,8,8,10,10,Panel,"pill");return r;
        }
        void DrawLines()
        {
            wires.lines.Clear();
            foreach(var pair in ports)
            {
                var from=N(pair.Key);
                for(int i=0;i<pair.Value.Count;i++)
                {
                    var edge=pair.Value[i];var to=Proxy(edge.Target);
                    Vector2 a=new Vector2(from.x+CW,from.y+104+i*31);
                    if(wiring.HasValue&&edge.Source==wiring.Value.Source&&edge.Port==wiring.Value.Port)
                        wires.lines.Add((a,pendingPoint,C(Cyan)));
                    if(to==null||N(edge.Target)?.type=="Entry")continue;
                    int index=inputs[to.id].IndexOf(edge.Target);
                    wires.lines.Add((a,new Vector2(to.x,to.y+104+31*Mathf.Max(index,0)),C(colors[TypeIdx(from)])));
                }
            }
            if(reverseInput!=null)wires.lines.Add((pendingPoint,reverseOrigin,C(Cyan)));
            wires.SetVerticesDirty();
            SyncMap();
        }
    }
}
