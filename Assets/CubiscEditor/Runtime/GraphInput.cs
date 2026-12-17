using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Cubisc.Story;
using Node=Cubisc.Story.Node;
using ButtonId=UnityEngine.EventSystems.PointerEventData.InputButton;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        enum Tool { None, Pan, Move, Box, Cut, Cable }
        Tool dragTool;
        string reverseInput;
        Vector2 reverseOrigin;
        readonly Dictionary<RectTransform,StoryEdge> outputSockets=new Dictionary<RectTransform,StoryEdge>();
        readonly List<Vector2> blade=new List<Vector2>();
        Wires bladeStroke;
        void CancelCable(){wiring=null;reverseInput=null;}
        static bool CtrlHeld()=>Keyboard.current!=null&&Keyboard.current.ctrlKey.isPressed;
        void BindGraphGesture(Gesture g,Node node=null,StoryEdge? output=null,string input=null)
        {
            if(output.HasValue)outputSockets[(RectTransform)g.transform]=output.Value;
            var rect=(RectTransform)g.transform;
            g.wheel=Wheel;
            g.down=e=>{cameraTween.Kill();dragStart=Local(e);dragTool=Tool.None;ClearHints();};
            g.click=e=>Guard(()=>{
                if(e.button==ButtonId.Middle||dragTool!=Tool.None||modal)return;
                var pt=Local(e);
                if(e.button==ButtonId.Right||node==null&&e.clickCount==2)
                {
                    if(Vector2.Distance(e.position,e.pressPosition)>8*scale)return;
                    CancelCable();DrawLines();AddMenu((pt-pan)/zoom);return;
                }
                if(output.HasValue)
                {
                    if(reverseInput!=null){FinishWire(output.Value,reverseInput);return;}
                    wiring=output;pendingPoint=(pt-pan)/zoom;DrawLines();return;
                }
                if(input!=null)
                {
                    if(wiring.HasValue){FinishWire(wiring.Value,input);return;}
                    reverseInput=input;reverseOrigin=pendingPoint=(pt-pan)/zoom;return;
                }
                if(node==null){CancelCable();SelectOnly("");RefreshGraph();return;}
                if(wiring.HasValue&&inputs[node.id].Count==1){FinishWire(wiring.Value,inputs[node.id][0]);return;}
                if(node.type=="Subgraph"&&lastClick==node.id&&Time.unscaledTime-lastClickAt<.38f)
                {lastClick="";EnterGroup(node.id);return;}
                lastClick=node.id;lastClickAt=Time.unscaledTime;
                if(Multi())
                {
                    if(!selected.Add(node.id))selected.Remove(node.id);
                    current=selected.LastOrDefault()??"";inspectorHidden=false;
                }
                else SelectOnly(node.id);
                RefreshGraph();
            });
            g.begin=e=>{
                ClearHints();CancelCable();
                if(e.button==ButtonId.Middle||e.button==ButtonId.Left&&Space())dragTool=Tool.Pan;
                else if(e.button==ButtonId.Right||CtrlHeld())
                {
                    dragTool=Tool.Cut;blade.Clear();blade.Add(dragStart);
                    bladeStroke=NewLines(viewport,"Cut",viewW,viewH);bladeStroke.straight=true;
                }
                else if(input!=null||output.HasValue)
                {
                    dragTool=Tool.Cable;wiring=output;reverseInput=input;
                    reverseOrigin=pendingPoint=(dragStart-pan)/zoom;
                    hint.text=L("拖到另一个端口连接，松开在空白处新建节点","Drop on a socket to connect or on the canvas to create a node");
                }
                else if(node==null)
                {
                    dragTool=Tool.Box;marquee=Box(viewport,0,0,0,0,"58BDDA42");
                }
                else
                {
                    dragTool=Tool.Move;
                    if(!selected.Contains(node.id)){if(!Multi())SelectOnly(node.id);else selected.Add(node.id);}
                    current=node.id;movement.Clear();
                    foreach(var x in P.nodes)
                    {
                        var proxy=Proxy(x.id);
                        if(proxy!=null&&selected.Contains(proxy.id))movement[x.id]=new Vector2(x.x,x.y);
                    }
                }
            };
            g.drag=e=>{
                var pos=Local(e);
                switch(dragTool)
                {
                    case Tool.Pan:pan+=new Vector2(e.delta.x,-e.delta.y)/scale;TransformGraph();break;
                    case Tool.Cut:
                        if((pos-blade[blade.Count-1]).sqrMagnitude>1){
                            bladeStroke.lines.Add((blade[blade.Count-1],pos,C("FF806B")));
                            blade.Add(pos);bladeStroke.SetVerticesDirty();}
                        break;
                    case Tool.Box:
                        var min=Vector2.Min(dragStart,pos);
                        marquee.anchoredPosition=new Vector2(min.x,-min.y);
                        marquee.sizeDelta=Vector2.Max(dragStart,pos)-min;break;
                    case Tool.Cable:pendingPoint=(pos-pan)/zoom;DrawLines();break;
                    case Tool.Move:
                        var shift=(pos-dragStart)/zoom;
                        foreach(var pair in movement)
                        {
                            var x=N(pair.Key);x.x=pair.Value.x+shift.x;x.y=pair.Value.y+shift.y;
                            if(cards.TryGetValue(x.id,out var t))t.anchoredPosition=new Vector2(x.x,-x.y);
                        }
                        DrawLines();break;
                }
            };
            g.end=e=>Guard(()=>{
                var tool=dragTool;dragTool=Tool.None;
                switch(tool)
                {
                    case Tool.Cable:DropCable(e);break;
                    case Tool.Move:Commit(false);RefreshGraph();break;
                    case Tool.Box:
                        var r=new Rect(new Vector2(marquee.anchoredPosition.x,-marquee.anchoredPosition.y),marquee.sizeDelta);
                        Destroy(marquee.gameObject);marquee=null;
                        if(!Multi())SelectOnly("");
                        foreach(var pair in cards)
                        {
                            var n=N(pair.Key);
                            if(r.Overlaps(new Rect(pan+new Vector2(n.x,n.y)*zoom,pair.Value.sizeDelta*zoom)))selected.Add(n.id);
                        }
                        current=selected.LastOrDefault()??"";RefreshGraph();break;
                    case Tool.Cut:
                        Destroy(bladeStroke.gameObject);bladeStroke=null;
                        if(blade.Count>1&&blade.Any(p=>(p-dragStart).sqrMagnitude>=64))CutConnections();
                        break;
                }
            });
        }
        void FinishWire(StoryEdge edge,string target)
        {
            CancelCable();Link(N(edge.Source),edge.Port,target);Commit(false);RefreshGraph();
        }
        void DropCable(PointerEventData e)
        {
            var source=wiring;string target=reverseInput;
            CancelCable();DrawLines();
            if(source==null&&target==null)return;
            if(source.HasValue)
            {
                foreach(var pair in targets)
                    if(RectTransformUtility.RectangleContainsScreenPoint(pair.Key,e.position,null))
                    { FinishWire(source.Value,pair.Value);return; }
            }
            else foreach(var pair in outputSockets)
                if(RectTransformUtility.RectangleContainsScreenPoint(pair.Key,e.position,null))
                { FinishWire(pair.Value,target);return; }
            Vector2 p=Local(e);
            if(p.x<0||p.x>viewW||p.y<0||p.y>viewH)return;
            if(cards.Values.Any(t=>RectTransformUtility.RectangleContainsScreenPoint(t,e.position,null)))return;
            AddMenu((p-pan)/zoom,source,target);
        }
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static bool HitCable(Vector2 a,Vector2 b,IReadOnlyList<Vector2> stroke)
        {
            // Match the displayed cubic. Test the whole swept blade, not just pointer samples.
            var handle=Vector2.right*Mathf.Clamp(Mathf.Abs(b.x-a.x)*.48f,22,220);
            var prev=a;
            for(int i=1;i<=48;i++)
            {
                float t=i/48f,u=1-t;
                var p=u*u*u*a+3*t*u*u*(a+handle)+3*t*t*u*(b-handle)+t*t*t*b;
                var seg=p-prev;
                for(int j=1;j<stroke.Count;j++)
                {
                    var knife=stroke[j]-stroke[j-1];
                    float det=Cross(seg,knife);if(Mathf.Abs(det)<.00001f)continue;
                    float m=Cross(stroke[j-1]-prev,knife)/det,n=Cross(stroke[j-1]-prev,seg)/det;
                    if(m>=0&&m<=1&&n>=0&&n<=1)return true;
                }
                prev=p;
            }
            return false;
        }
        void CutConnections()
        {
            int cuts=0;
            var points=blade.Select(v=>(v-pan)/zoom).ToArray();
            foreach(var port in ports)
            {
                var from=N(port.Key);
                for(int i=0;i<port.Value.Count;i++)
                {
                    var edge=port.Value[i];var to=Proxy(edge.Target);if(to==null)continue;
                    int ix=inputs[to.id].IndexOf(edge.Target);
                    if(!HitCable(new Vector2(from.x+CW,from.y+104+i*31),new Vector2(to.x,to.y+104+31*Mathf.Max(0,ix)),points))continue;
                    Link(N(edge.Source),edge.Port,"");cuts++;
                }
            }
            if(cuts>0){Commit();Notify(L($"已切断 {cuts} 条连线，Ctrl+Z 撤销",$"Disconnected {cuts} links. Ctrl+Z to undo."));}
        }
    }
}
