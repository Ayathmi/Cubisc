using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Cubisc.Motion;
using Cubisc.Story;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        Wires mapLines;
        readonly Dictionary<string,RectTransform> mapItems=new Dictionary<string,RectTransform>();
        Vector2 mapCenter;
        float mapScale;
        static Wires NewLines(Transform parent,string name,float w,float h)
        {
            var lines=RectAt(parent,name,0,0,w,h).gameObject.AddComponent<Wires>();
            lines.raycastTarget=false;return lines;
        }
        string Breadcrumb()
        {
            var path=new List<string>();
            for(Node n=N(group);n!=null&&path.Count<P.nodes.Count;n=N(n.parent))path.Add(Title(n));
            path.Add(T("主图"));path.Add(P.title);
            path.Reverse();return string.Join("/",path);
        }
        void NavigationTools()
        {
            void PinRight(RectTransform button)
            {
                button.anchorMin=button.anchorMax=Vector2.one;
                button.anchoredPosition-=new Vector2(viewW,0);
            }
            var r=Box(tools,16,15,Mathf.Min(515,viewW-324),40,"282828FA","rounded",true);
            bool root=string.IsNullOrEmpty(group);
            var back=Btn(r,"",3,3,34,34,()=>{if(!root)EnterGroup(N(group)?.parent??"");},"back",root?"2D2D2D":Tile,root?"646464":White);
            back.GetComponent<Button>().interactable=!root;
            back.GetComponent<ControlMotion>().enabled=!root;
            if(root)Label(r,Breadcrumb(),47,3,r.sizeDelta.x-56,34,14,White,false,TextAnchor.MiddleCenter);
            else Btn(r,Breadcrumb(),42,3,r.sizeDelta.x-46,34,()=>EnterGroup(""),null,"282828");
            PinRight(Btn(tools,T("添加节点"),viewW-147,15,131,40,()=>AddMenu(),"add",Accent));
            if(inspectorHidden&&Focused!=null)
                PinRight(Btn(tools,T("属性"),viewW-269,15,110,40,()=>{inspectorHidden=false;RefreshGraph();},"tune"));
            if(selected.Count>1)Btn(tools,T("封装为子图"),WorkWidth/2-85,66,170,38,Pack,"group",Accent);
            var z=Box(tools,17,viewH-61,199,43,Panel,"rounded",true);
            Btn(z,"",4,4,34,34,()=>ZoomAt(new Vector2(WorkWidth,viewH)/2,.85f),"minus");
            zoomText=Label(z,"",39,0,65,43,14,White,false,TextAnchor.MiddleCenter);
            Btn(z,"",105,4,34,34,()=>ZoomAt(new Vector2(WorkWidth,viewH)/2,1.18f),"add");
            Btn(z,"",158,4,36,34,Fit,"fit");
            mapItems.Clear();mapLines=null;
            if(cards.Count==0)return;
            map=Box(tools,viewW-238,viewH-150,222,134,"252525F4","rounded",true);
            PinRight(map);
            map.name="Minimap";
            mapLines=NewLines(map,"Links",222,134);mapLines.mini=true;
            foreach(string id in cards.Keys)
            {
                var n=N(id);
                mapItems[id]=Box(map,0,0,1,1,selected.Contains(id)?Cyan:colors[TypeIdx(n)]+"BB");
            }
            SyncMap();
            var g=map.gameObject.AddComponent<Gesture>();
            g.down=g.drag=e=>{
                cameraTween.Kill();
                RectTransformUtility.ScreenPointToLocalPointInRectangle(map,e.position,null,out var pos);
                var pt=mapCenter+new Vector2(pos.x-111,-pos.y-67)/mapScale;
                pan=new Vector2(WorkWidth,viewH)/2-pt*zoom;TransformGraph();
            };
        }
        void SyncMap()
        {
            if(!mapLines||!mapLines.gameObject.activeInHierarchy||cards.Count==0)return;
            var min=new Vector2(float.MaxValue,float.MaxValue);var max=-min;
            foreach(var item in cards)
            {
                var a=new Vector2(item.Value.anchoredPosition.x,-item.Value.anchoredPosition.y);
                min=Vector2.Min(a,min);max=Vector2.Max(a+item.Value.sizeDelta,max);
            }
            var span=max-min;mapScale=Mathf.Min(199/span.x,112/span.y);mapCenter=(min+max)*.5f;
            Vector2 Convert(Vector2 p)=>new Vector2(111,67)+(p-mapCenter)*mapScale;
            foreach(var item in cards)
            {
                var a=item.Value.anchoredPosition;var pos=Convert(new Vector2(a.x,-a.y));
                var block=mapItems[item.Key];block.anchoredPosition=new Vector2(pos.x,-pos.y);
                block.sizeDelta=Vector2.Max(new Vector2(3,3),item.Value.sizeDelta*mapScale);
            }
            mapLines.lines.Clear();
            foreach(var line in wires.lines)mapLines.lines.Add((Convert(line.a),Convert(line.b),line.color));
            mapLines.SetVerticesDirty();
        }
        void PlaceInspector()
        {
            detail.anchoredPosition=new Vector2(W-Right-16,-137);
        }
        TweenHandle sidebarTween;
        void ToggleSidebar(string next)
        {
            float start=viewport.anchoredPosition.x;
            collapsed=next==section&&!collapsed;
            section=next;EditorPage();
            if(Mathf.Approximately(start,Left))return;
            if(collapsed){sidebar.gameObject.SetActive(true);LeftPanel();}
            PositionSidebar(start);
            sidebarTween=Tween.To(start,Left,.23f,PositionSidebar,Ease.InOutCubic,sidebar)
                .OnComplete(()=>sidebar.gameObject.SetActive(!collapsed));
        }
        void PositionSidebar(float left)
        {
            sidebar.anchoredPosition=new Vector2(left-267,-66);
            viewport.anchoredPosition=new Vector2(left,-66);
            grid.rectTransform.sizeDelta=board.sizeDelta=tools.sizeDelta=viewport.sizeDelta=new Vector2(W-left,viewH);
            TransformGraph();
        }
        void InspectorHeader(Node n)
        {
            PlaceInspector();
            var header=Box(detail,1,1,368,51,"323232","rounded",true);
            header.name="Inspector header";
            Icon(header,"node"+n.type,11,17,17,Muted);
            Label(header,T("属性")+"   /   "+TypeName(TypeIdx(n)),37,5,220,40,16,White,true);
            Btn(header,"",279,8,36,35,()=>NodeMenu(n),"tune");
            Btn(header,"",321,8,36,35,()=>{inspectorHidden=true;RefreshGraph();},"close");
        }

        RectTransform helpCard,palette,pendingAnchor;
        int pendingTip=-1;
        float showTip;
        void ClearHints()
        {
            if(helpCard){helpCard.gameObject.SetActive(false);Destroy(helpCard.gameObject);}
            pendingTip=-1;helpCard=pendingAnchor=null;hintTitle=hintBody=hintSymbol=null;
        }
        void HoverTip(RectTransform r,int index,bool show)
        {
            if(!show&&pendingAnchor!=r)return;
            ClearHints();
            if(!show)return;
            pendingAnchor=r;pendingTip=index;showTip=Time.unscaledTime+.3f;
        }
        void UpdateGraphHints()
        {
            if(pendingTip<0&&hintTitle==null)return;
            if(!pendingAnchor||!pendingAnchor.gameObject.activeInHierarchy ||
                (UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed??false)){ClearHints();return;}
            if(helpCard)return;
            if(showTip>Time.unscaledTime)return;
            if(pendingTip<0){DrawControlTip();return;}
            var pos=canvas.transform.InverseTransformPoint(pendingAnchor.position);
            float x=pos.x+W*.5f,y=H*.5f-pos.y;
            float width=395,height=226;
            x=x+pendingAnchor.sizeDelta.x+width+26>W?x-width-13:x+pendingAnchor.sizeDelta.x+13;
            helpCard=Box(popup,Mathf.Clamp(x,8,W-width-8),Mathf.Clamp(y,8,H-height-8),width,height,"383838","rounded");
            helpCard.gameObject.AddComponent<CanvasGroup>().blocksRaycasts=false;
            GuideCard(helpCard,pendingTip,width);Appear(helpCard,5);
        }
        void GuideCard(Transform host,int i,float width)
        {
            Icon(host,"node"+types[i],17,17,47,colors[i]);
            Label(host,TypeName(i),78,16,width-93,45,20,White,true);
            Label(host,Description(i),19,76,width-38,49,15,White,true,TextAnchor.UpperLeft,true);
            Label(host,Guide(i),19,123,width-38,100,14,Muted,false,TextAnchor.UpperLeft,true);
        }
        void AddMenu(Vector2? at=null,StoryEdge? output=null,string input=null)
        {
            Dismiss();modal=true;
            var outside=Box(popup,0,0,W,H,"00000000",null,true);
            outside.gameObject.AddComponent<Gesture>().down=_=>Dismiss();
            float w=at.HasValue?256:644,h=at.HasValue?61+(types.Length-2-(input!=null?1:0))*46:393;
            Vector2 pos=at.HasValue?new Vector2(Left,66)+pan+at.Value*zoom:new Vector2(W-w-16,124);
            palette=Box(popup,Mathf.Clamp(pos.x,6,W-w-6),Mathf.Clamp(pos.y,6,H-h-6),w,h,"2D2D2D","rounded",true);
            palette.name="NodePalette";
            Label(palette,T("添加节点"),17,8,w-63,39,16,White,true);
            Btn(palette,"",w-41,9,31,31,Dismiss,"close");
            RectTransform guide=null;
            if(!at.HasValue)
            {
                guide=Box(palette,253,56,375,320,Field,"rounded",true);
                GuideCard(guide,1,375);
            }
            int row=0;
            for(int i=1;i<types.Length-1;i++)
            {
                if(input!=null&&types[i]=="End")continue;
                int index=i;
                var r=Btn(palette,"",10,54+row++*46,233,41,()=>{Dismiss();AddNode(index,at,output,input);},null,"2D2D2D");
                r.name="Create."+types[i];
                Icon(r,"node"+types[i],10,8,25,colors[i]);
                Label(r,TypeName(i),50,0,162,41,15,White);
                Icon(r,"next",207,14,14,Muted);
                var over=r.gameObject.AddComponent<TipTarget>();
                over.show=on=>{
                    if(!guide)HoverTip(r,index,on);
                    else if(on){Clear(guide);GuideCard(guide,index,375);Appear(guide,4);}
                };
            }
            if(input!=null)palette.sizeDelta=new Vector2(w,61+row*46);
            Appear(palette);
        }
    }
    public sealed class TipTarget : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler
    {
        public Action<bool> show;
        public void OnPointerEnter(PointerEventData e)=>show?.Invoke(true);
        public void OnPointerExit(PointerEventData e)=>show?.Invoke(false);
    }
}
