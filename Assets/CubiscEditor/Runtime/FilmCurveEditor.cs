using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // Dragging a visual leaves the live project unchanged until pointer-up.
        // The preview uses the same pose evaluator as playback, including rotation.
        void BindStage(EditDesk d)
        {
            var gesture=d.stage.gameObject.AddComponent<Gesture>();
            Vector2 origin=default;
            FilmKey original=default;
            int local=0;
            gesture.click=e=>{
                if(!d.dragMode)return;
                var hit=d.monitor.Pick(e.position,e.pressEventCamera,d.clip);
                if(hit==null)return;
                d.clip=hit;d.mode=1;
                DrawTracks();ShowFrame();FilmProperties();
            };
            gesture.begin=e=>{
                if(!d.dragMode||e.button!=PointerEventData.InputButton.Left)return;
                PauseDesk();
                var clip=d.monitor.Pick(e.pressPosition,e.pressEventCamera,d.clip);
                if(clip==null)return;
                d.clip=clip;d.ghost=clip.CopyForEdit();d.mode=1;d.dragging=true;
                origin=FilmPoint(d.stage,e.pressPosition,e.pressEventCamera);
                local=d.Local;
                original=FilmTime.Pose(clip,local,FilmTime.Length(d.board,clip));
            };
            gesture.drag=e=>{
                if(!d.dragging||!d.dragMode||d.ghost==null)return;
                Vector2 diff=FilmPoint(d.stage,e.position,e.pressEventCamera)-origin;
                var draft=d.ghost;
                FilmTime.Write(draft,0,local,original.x+diff.x*1920/d.stage.sizeDelta.x);
                FilmTime.Write(draft,1,local,original.y+diff.y*1080/d.stage.sizeDelta.y);
                ShowFrame();
                d.display.text="X  "+ChannelText(0,FilmTime.Value(draft,0,local))+
                    "     Y  "+ChannelText(1,FilmTime.Value(draft,1,local))+"  px";
            };
            gesture.end=e=>{
                if(!d.dragging||d.ghost==null)return;
                d.clip.pose=d.ghost.pose;d.clip.keys=d.ghost.keys;
                d.ghost=null;d.dragging=false;
                DeskEdited();
            };
        }

        void ToggleCurves()
        {
            var d=cut;
            if(!d.curves&&(d.clip==null||d.clip.op=="PlayAudio"))
            {Notify(L("请先选中画面片段","Select a visual clip first"));return;}
            PauseDesk();
            d.curves=!d.curves;
            if(d.curves)d.mode=1;
            DrawTracks();ShowFrame();FilmProperties();
        }
        void RemoveCurveKey()
        {
            var d=cut;
            if(!d.curves||d.clip==null||!FilmTime.Enabled(d.clip,d.channel))return;
            int frame=d.at-FilmTime.In(d.board,d.clip);
            if(!d.clip.keys.Exists(k=>k.frame==frame&&FilmTime.Has(k,d.channel)))return;
            FilmTime.RemoveKey(d.clip,d.channel,frame);DeskEdited();
        }
        void CurveTools(EditDesk d,RectTransform bar)
        {
            var c=d.clip;
            var enabled=Enumerable.Range(0,FilmTime.ChannelCount).Where(i=>FilmTime.Enabled(c,i)).ToList();
            if(enabled.Count==0)
            {
                Label(bar,L("无动画属性","No animated properties"),510,9,221,34,14,Muted);
                return;
            }
            if(!enabled.Contains(d.channel))d.channel=enabled[0];
            int i=d.channel;
            var pick=Btn(bar,ChannelName(i)+"   "+ChannelUnit(i),509,9,164,34,()=>{
                var choices=enabled.Select(p=>(ChannelName(p),(Action)(()=>{
                    d.channel=p;DrawTracks();ShowFrame();FilmProperties();
                }))).ToList();
                FilmMenu(L("动画属性","Animated properties"),choices);
            },"tune");
            BindTip(pick,ChannelName(i),L("可切换已开启码表的属性。双击曲线区域添加关键帧，拖动圆形手柄调整切线。","Switch animated properties. Double-click to insert a key or drag a round handle to edit the slope."),"curve");
            void SetTangent(float? slope)
            {
                int frame=d.at-FilmTime.In(d.board,c);
                int n=c.keys.FindIndex(k=>k.frame==frame&&FilmTime.Has(k,i));
                if(n<0){Notify(L("先选择一个关键帧","Select a key first"));return;}
                var k=c.keys[n];
                k.incoming.Set(i,slope);k.outgoing.Set(i,slope);
                c.keys[n]=k;DeskEdited();
            }
            BindTip(Btn(bar,L("线性","Linear"),681,9,90,34,()=>SetTangent(null)),L("线性切线","Linear tangents"),
                L("清除当前点两侧的自定义切线，沿相邻点连线变化。","Reset both handles to the neighboring secants."),"curve");
            BindTip(Btn(bar,L("缓入缓出","Ease"),778,9,108,34,()=>SetTangent(0)),L("缓入缓出","Ease in / out"),
                L("将当前点两侧的速度设为零，平滑地进入和离开。","Set the slopes on both sides to zero."),"curve");
            Label(bar,FilmName(c.assetId),905,9,Mathf.Max(60,bar.sizeDelta.x-1300),34,13,Muted);
        }

        // The graph and strips share rulerWidth/start/span. Its vertical scale
        // remains locked while a key or tangent is dragged, avoiding feedback.
        void DrawCurves(EditDesk d,float h)
        {
            var c=d.clip;
            var area=Box(d.tab,TrackHeader,92,d.rulerWidth,h,FilmDark,null,true);
            area.name="Curve editor";
            area.gameObject.AddComponent<RectMask2D>();
            if(c.animated==0)
            {
                Label(area,L("在右侧开启属性码表以编辑曲线","Enable a property stopwatch to edit its curve"),0,h/2-19,d.rulerWidth,38,15,Muted,false,TextAnchor.MiddleCenter);
                return;
            }
            int channel=d.channel;
            int start=FilmTime.In(d.board,c),length=FilmTime.Length(d.board,c);
            float dx=d.rulerWidth/d.span;
            float X(int f)=>(start+f-d.start)*dx;
            int FrameAt(float x)=>Mathf.Clamp(d.start-start+Mathf.RoundToInt(x/dx),0,length-1);
            var points=c.keys.Where(k=>FilmTime.Has(k,channel)).ToList();
            float min=FilmTime.Value(c,channel,d.Local),max=min;
            for(int j=0;j<points.Count;j++)
            {
                var a=points[j];
                min=Mathf.Min(min,a.Get(channel));max=Mathf.Max(max,a.Get(channel));
                if(j==0)continue;
                var prev=points[j-1];float gap=(a.frame-prev.frame)/3f;
                float slope=(a.Get(channel)-prev.Get(channel))/(3*gap);
                float right=prev.Get(channel)+gap*prev.outgoing.Get(channel,slope);
                float left=a.Get(channel)-gap*a.incoming.Get(channel,slope);
                min=Mathf.Min(min,Mathf.Min(left,right));max=Mathf.Max(max,Mathf.Max(left,right));
            }
            if(channel==6){min=Mathf.Min(min,0);max=Mathf.Max(max,1);}
            float padding=Mathf.Max((max-min)*.18f,channel<2?24:channel==6?.03f:5);
            min-=padding;max+=padding;
            float dy=h/(max-min);
            float Y(float v)=>(max-v)*dy;
            float ValueAt(float y)=>Mathf.Clamp(max-y/dy,FilmTime.Min(channel),FilmTime.Max(channel));
            for(int n=0;n<=4;n++)
            {
                float value=Mathf.Lerp(min+padding,max-padding,n/4f);
                if(max-min<=padding*2+.0001f)value=Mathf.Lerp(min+padding*.25f,max-padding*.25f,n/4f);
                float y=Y(value);
                Box(area,0,y,d.rulerWidth,1,"393939");
                Label(d.tab,ChannelText(channel,value)+" "+ChannelUnit(channel),3,92+y-12,TrackHeader-13,24,12,Muted,false,TextAnchor.MiddleRight);
            }
            float leftClip=Mathf.Clamp(X(0),0,d.rulerWidth);
            float rightClip=Mathf.Clamp(X(length),0,d.rulerWidth);
            Box(area,0,0,leftClip,h,"00000069");
            Box(area,rightClip,0,d.rulerWidth-rightClip,h,"00000069");
            var path=NewLines(area,"Curve",d.rulerWidth,h);
            path.straight=true;
            var dots=new List<RectTransform>();
            foreach(var k in points)
            {
                var diamond=Box(area,0,0,9,9,White);
                diamond.name="Curve key";diamond.localRotation=Quaternion.Euler(0,0,45);
                dots.Add(diamond);
            }
            var handles=new[]{Box(area,0,0,12,12,White,"pill"),Box(area,0,0,12,12,White,"pill")};
            var centers=new Vector2[2];
            int active=points.FindIndex(k=>k.frame==d.at-start);
            Vector2 Point(FilmKey key)=>new Vector2(X(key.frame),Y(key.Get(channel)));
            void Plot()
            {
                path.lines.Clear();Color stroke=C(FilmCyan);
                void LineTo(Vector2 a,Vector2 b)
                {
                    if(a.x>d.rulerWidth||b.x<0||a==b)return;
                    path.lines.Add((a,b,stroke));
                }
                if(points.Count==0)
                {
                    float y=Y(c.pose.Get(channel));
                    LineTo(new Vector2(leftClip,y),new Vector2(rightClip,y));
                }
                for(int j=0;j<points.Count;j++)
                {
                    var current=points[j];
                    var p=Point(current);
                    dots[j].anchoredPosition=new Vector2(p.x-6.36f,-p.y);
                    dots[j].GetComponent<Image>().color=C(j==active?FilmCyan:White);
                    if(j==0)LineTo(new Vector2(leftClip,p.y),p);
                    if(j==points.Count-1)LineTo(p,new Vector2(rightClip,p.y));
                    if(j==0||p.x<0)continue;
                    var prev=points[j-1];
                    var last=Point(prev);
                    if(last.x>d.rulerWidth)continue;
                    float from=Mathf.Max(0,last.x),to=Mathf.Min(d.rulerWidth,p.x);
                    int steps=Mathf.Clamp(Mathf.CeilToInt((to-from)/5),1,512);
                    for(int n=0;n<=steps;n++)
                    {
                        float x=Mathf.Lerp(from,to,n/(float)steps);
                        float frame=Mathf.Clamp(x/dx+d.start-start,prev.frame,current.frame);
                        var sample=new Vector2(x,Y(FilmTime.Evaluate(prev,current,channel,frame,out _)));
                        if(n>0)LineTo(last,sample);
                        last=sample;
                    }
                }
                for(int side=0;side<2;side++)
                {
                    int neighbour=active+(side==0?-1:1);
                    var handle=handles[side];
                    if(active<0||neighbour<0||neighbour>=points.Count)
                    {handle.gameObject.SetActive(false);continue;}
                    var p=points[active];var q=points[neighbour];
                    int gap=q.frame-p.frame;
                    float slope=(side==0?p.incoming:p.outgoing).Get(channel,(q.Get(channel)-p.Get(channel))/gap);
                    // Keep handles near the active point at high timeline zoom.
                    float run=Mathf.Sign(gap)*Mathf.Min(Mathf.Abs(gap)*dx/3,124);
                    var center=Point(p);
                    var end=centers[side]=center+new Vector2(run,-run/dx*slope*dy);
                    path.lines.Add((center,end,C("CECECE")));
                    handle.gameObject.SetActive(true);
                    handle.anchoredPosition=new Vector2(end.x-6,6-end.y);
                }
                path.SetVerticesDirty();
            }
            Plot();
            int hit=-1,handleHit=-1;
            Vector2 press=default;FilmKey anchor=default;
            var gesture=area.gameObject.AddComponent<Gesture>();
            gesture.wheel=e=>Magnify(e.scrollDelta.y>0?2:.5f);
            gesture.down=e=>{
                if(e.button!=PointerEventData.InputButton.Left)return;
                PauseDesk();
                press=FilmPoint(area,e.position,e.pressEventCamera);
                hit=-1;handleHit=-1;
                float radius=11*11;
                for(int n=0;n<points.Count;n++)
                {
                    float dist=(Point(points[n])-press).sqrMagnitude;
                    if(dist>radius)continue;
                    hit=n;radius=dist;
                }
                for(int n=0;n<2;n++)if(handles[n].gameObject.activeSelf&&(centers[n]-press).sqrMagnitude<radius)
                {hit=active;handleHit=n;}
                active=hit;
                if(hit>=0){anchor=points[hit];d.at=start+anchor.frame;Plot();ShowFrame();FilmProperties();}
            };
            gesture.click=e=>{
                if(hit>=0||e.button!=PointerEventData.InputButton.Left)return;
                int local=FrameAt(press.x);
                d.at=start+local;
                if(e.clickCount>=2&&press.x>=leftClip&&press.x<=rightClip)
                {
                    FilmTime.Write(c,channel,local,ValueAt(press.y));
                    DeskEdited();
                }
                else{Plot();ShowFrame();FilmProperties();}
            };
            gesture.begin=e=>{
                if(hit<0||e.button!=PointerEventData.InputButton.Left)return;
                d.dragging=true;d.ghost=c.CopyForEdit();
            };
            gesture.drag=e=>{
                if(!d.dragging||d.ghost==null||hit<0)return;
                Vector2 delta=FilmPoint(area,e.position,e.pressEventCamera)-press;
                var key=anchor;
                if(handleHit<0)
                {
                    int first=hit==0?0:points[hit-1].frame+1;
                    int end=hit==points.Count-1?length-1:points[hit+1].frame-1;
                    key.frame=Mathf.Clamp(anchor.frame+Mathf.RoundToInt(delta.x/dx),first,end);
                    key.Put(channel,ValueAt(Point(anchor).y+delta.y));
                }
                else
                {
                    float run=(centers[handleHit].x-X(anchor.frame))/dx;
                    if(Mathf.Abs(run)<.00001f)return;
                    float tangent=Mathf.Clamp((max-(press.y+delta.y)/dy-key.Get(channel))/run,-1000000,1000000);
                    if(handleHit==0)key.incoming.Set(channel,tangent);else key.outgoing.Set(channel,tangent);
                }
                // Moving one channel never moves coincident keys on other channels.
                FilmTime.RemoveKey(d.ghost,channel,points[hit].frame);
                int bit=1<<channel;
                key.channels=bit;key.incoming.mask&=bit;key.outgoing.mask&=bit;
                FilmTime.SetKey(d.ghost,key);
                points[hit]=key;
                d.at=start+key.frame;
                Plot();ShowFrame();
            };
            gesture.end=e=>{
                if(!d.dragging||d.ghost==null||hit<0)return;
                c.keys=d.ghost.keys;
                d.ghost=null;d.dragging=false;DeskEdited();
            };
        }
    }
}
