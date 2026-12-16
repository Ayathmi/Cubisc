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
        void AddTrack(bool soundTrack)
        {
            var b=cut.board;
            int count=soundTrack?b.audioTracks:b.visualTracks;
            if(count>=FilmTime.MaxLayers){Notify(L("已达到轨道上限","Track limit reached"));return;}
            if(soundTrack)b.audioTracks++;else b.visualTracks++;
            cut.curves=false;
            cut.trackScroll=soundTrack?TrackHeight*(b.visualTracks+b.audioTracks):0;
            if(cut.tracks)cut.tracks.anchoredPosition=new Vector2(0,cut.trackScroll);
            DeskEdited();
        }
        void DropTrack(bool audio,int layer)
        {
            var b=cut.board;
            if((audio?b.audioTracks:b.visualTracks)<=1){Notify(L("至少保留一条同类轨道","Keep one track of each kind"));return;}
            if(b.clips.Any(c=>(c.op=="PlayAudio")==audio&&c.layer==layer))
            {Notify(L("请先清空这条轨道","Clear this track first"));return;}
            foreach(var c in b.clips)
                if((c.op=="PlayAudio")==audio&&c.layer>layer)c.layer--;
            if(audio)b.audioTracks--;else b.visualTracks--;
            DeskEdited();
        }
        void RemoveClip()
        {
            if(cut.clip==null)return;
            cut.board.clips.Remove(cut.clip);cut.clip=null;
            DeskEdited();
        }
        void CutClip(int side)
        {
            var d=cut;var b=d.board;var c=d.clip;
            if(c==null){Notify(L("请先选中一个片段","Select a clip first"));return;}
            int first=FilmTime.In(b,c),end=FilmTime.Out(b,c);
            if(d.at<first||d.at>=end||side==0&&d.at==first)
            {Notify(L("将播放头放在片段内部","Move the playhead inside this clip"));return;}
            if(side==0)d.clip=FilmTime.Split(b,c,d.at,ID());
            else FilmTime.Trim(b,c,side<0?d.at:first,side>0?d.at+1:end);
            DeskEdited();
        }
        void Magnify(float factor)
        {
            var d=cut;
            d.zoom=Mathf.Clamp(d.zoom*factor,1,Mathf.Max(1,d.Length/12f));
            d.start=Mathf.Max(0,d.at-Mathf.CeilToInt(d.Length/d.zoom)/2);
            DrawTracks();ShowFrame();
        }
        void DrawTracks()
        {
            var d=cut;var b=d.board;
            if(d.tracks)d.trackScroll=d.tracks.anchoredPosition.y;
            d.tracks=null;Clear(d.tab);
            float w=d.tab.sizeDelta.x,h=d.tab.sizeDelta.y;
            d.span=Math.Max(1,Mathf.CeilToInt(d.Length/d.zoom));
            d.start=Mathf.Clamp(d.start,0,d.Length-d.span);
            d.rulerWidth=w-TrackHeader-10;
            var bar=Box(d.tab,0,0,w,51,Panel);
            d.readout=Label(bar,d.Code(d.at),16,5,107,41,18,FilmCyan,true);
            void ToolButton(string icon,int left,string title,string body,Action action,bool on=false)
            {
                var button=Btn(bar,"",left,8,39,35,action,icon,on?"474747":Tile,on?FilmCyan:White);
                BindTip(button,title,body,icon);
            }
            ToolButton("trimIn",134,L("设置入点   I","Mark in   I"),L("修掉播放头之前的部分，保留当前帧。","Trim the clip before the playhead, keeping this frame."),()=>CutClip(-1));
            ToolButton("trimOut",180,L("设置出点   O","Mark out   O"),L("修掉播放头之后的部分，保留当前帧。","Trim the clip after the playhead, keeping this frame."),()=>CutClip(1));
            ToolButton("split",226,L("拆分   S  /  Ctrl + K","Split   S  /  Ctrl + K"),L("从当前帧开始新的片段，保留源素材偏移。","Split at this frame, preserving the source offset."),()=>CutClip(0));
            ToolButton("bin",272,L("删除   Delete","Delete"),d.curves?L("删除当前属性在此帧的关键帧。","Remove the current property key."):L("删除所选片段。","Remove the selected clip."),()=>{if(d.curves)RemoveCurveKey();else RemoveClip();});
            ToolButton("keyframe",318,L("关键帧   K","Keyframe   K"),d.curves?
                L("记录当前曲线的值。","Key the current curve."):L("为已开启码表的属性记录当前值。","Set keys for enabled properties."),KeyHere);
            Box(bar,374,12,1,28,Line);
            ToolButton("drag",390,L("拖拽模式","Drag mode"),L("在监视器中拖动画面。已开启码表的位移会记录关键帧，其余位移对整段生效。","Drag in the monitor. Enabled axes get keys. Other axes move the entire clip."),()=>{
                d.dragMode=!d.dragMode;
                if(d.dragMode){PauseDesk();if(d.clip!=null&&d.clip.op!="PlayAudio")d.mode=1;}
                DrawTracks();FilmProperties();ShowFrame();
            },d.dragMode);
            ToolButton("curve",436,L("曲线编辑器","Graph editor"),L("在时间轴和曲线之间切换。拖动关键帧调整时间与数值，拖动手柄调整切线。","Switch views. Drag keys to edit time and values. Drag handles to adjust tangents."),ToggleCurves,d.curves);
            Box(bar,492,12,1,28,Line);
            if(!d.curves)
            {
                Btn(bar,L("画面轨","Video track"),509,9,130,34,()=>AddTrack(false),"add");
                Btn(bar,L("音频轨","Audio track"),646,9,130,34,()=>AddTrack(true),"add");
            }
            else CurveTools(d,bar);
            Btn(bar,"",w-376,9,36,34,()=>{d.start-=Math.Max(1,d.span/2);DrawTracks();ShowFrame();},"back");
            Btn(bar,"",w-334,9,36,34,()=>{d.start+=Math.Max(1,d.span/2);DrawTracks();ShowFrame();},"next");
            Btn(bar,"",w-281,9,36,34,()=>Magnify(.5f),"minus");
            Label(bar,d.zoom.ToString("0.#")+"x",w-244,7,61,39,13,Muted,false,TextAnchor.MiddleCenter);
            Btn(bar,"",w-182,9,36,34,()=>Magnify(2),"add");
            Btn(bar,L("适应","Fit"),w-134,9,116,34,()=>Magnify(0),"fit");
            Box(d.tab,0,51,w,1,Line);
            Label(d.tab,d.curves?L("数值","Value"):L("轨道","Tracks"),17,52,100,38,13,Muted,true);
            d.ruler=Box(d.tab,TrackHeader,52,d.rulerWidth,38,FilmDark,null,true);
            float unit=d.rulerWidth/d.span;
            int step=1;
            int[] intervals={1,2,5,10,12,15,20,24,25,30,d.fps,2*d.fps,5*d.fps,10*d.fps,15*d.fps,30*d.fps,60*d.fps,120*d.fps,300*d.fps,600*d.fps,900*d.fps,1800*d.fps,3600*d.fps,7200*d.fps,14400*d.fps};
            foreach(int candidate in intervals)if(candidate*unit>=102){step=candidate;break;}
            int minor=step%5==0?step/5:step%4==0?step/4:step;
            for(int i=(d.start+minor-1)/minor*minor;i<=d.start+d.span;i+=minor)
            {
                float x=(i-d.start)*unit;
                bool major=i%step==0;
                Box(d.ruler,x,major?24:31,1,major?14:7,major?"74818A":"4D555B");
                if(major&&x<d.rulerWidth-69)Label(d.ruler,d.Code(i),x+5,1,94,26,12,Muted);
            }
            void Scrub(PointerEventData e,bool done)
            {
                if(!d.ruler)return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(d.ruler,e.position,e.pressEventCamera,out var hit);
                SeekFilm(d.start+Mathf.Clamp(Mathf.RoundToInt(hit.x/unit),0,d.span-1),done);
            }
            var head=d.ruler.gameObject.AddComponent<Gesture>();
            head.down=head.drag=e=>Scrub(e,false);
            head.click=head.end=e=>Scrub(e,true);
            head.wheel=e=>Magnify(e.scrollDelta.y>0?2:.5f);
            d.playhead=RectAt(d.tab,"Playhead",0,52,2,h-52);
            Box(d.playhead,0,0,2,h-52,FilmCyan);
            Box(d.playhead,-5,0,12,10,FilmCyan,"rounded");
            if(d.curves){DrawCurves(d,h-95);d.playhead.SetAsLastSibling();return;}
            d.tracks=Scroll(d.tab,0,92,w,h-95,out var scroll);
            int visuals=Mathf.Clamp(b.visualTracks,1,FilmTime.MaxLayers),audio=Mathf.Clamp(b.audioTracks,1,FilmTime.MaxLayers);
            int total=visuals+audio;
            SetHeight(d.tracks,total*TrackHeight+6);
            d.tracks.anchoredPosition=new Vector2(0,Mathf.Clamp(d.trackScroll,0,d.tracks.sizeDelta.y-h+95));
            for(int row=0;row<total;row++)
            {
                bool isAudio=row>=visuals;
                int layer=isAudio?row-visuals:visuals-row-1;
                string color=isAudio?FilmMint:FilmBlue;
                float y=row*TrackHeight;
                var track=Box(d.tracks,TrackHeader,y,d.rulerWidth,TrackHeight-2,isAudio?"1E1E1E":"191919",null,true);
                var hit=track.gameObject.AddComponent<Gesture>();
                hit.click=e=>Scrub(e,true);
                hit.wheel=scroll.OnScroll;
                Icon(d.tracks,isAudio?"sound":"movie",13,y+15,17,color);
                Label(d.tracks,(isAudio?"A":"V")+(layer+1),41,y+3,52,41,14,color,true);
                Btn(d.tracks,"",88,y+8,31,30,()=>DropTrack(isAudio,layer),"minus",Panel,Muted);
                Box(d.tracks,0,y+TrackHeight-2,w,1,Line);
            }
            foreach(var clip in b.clips)DrawStrip(d,clip,visuals,unit,scroll);
            d.playhead.SetAsLastSibling();
        }

        static Vector2 FilmPoint(RectTransform panel,Vector2 screen,Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,screen,camera,out var pos);
            return new Vector2(pos.x,-pos.y);
        }

        void DrawStrip(EditDesk d,Clip clip,int visuals,float unit,ScrollRect scroll)
        {
            var b=d.board;
            bool audio=clip.op=="PlayAudio";
            int start=FilmTime.In(b,clip),end=FilmTime.Out(b,clip);
            if(end<=d.start||start>=d.start+d.span)return;
            string tint=audio?"424242":clip.op=="PlayVideo"?"505050":"464646";
            var strip=Box(d.tracks,0,0,1,44,clip==d.clip?FilmCyan:tint,"rounded",true);
            strip.name="Strip."+clip.id;
            strip.gameObject.AddComponent<RectMask2D>();
            var face=Box(strip,1,1,1,42,tint,"rounded");
            var glyph=IconForStrip();
            RectTransform IconForStrip()
            {
                var g=RectAt(strip,"Kind",8,6,16,16);
                Icon(g,audio?"sound":clip.op=="PlayVideo"?"movie":"photo",0,0,16,White);
                return g;
            }
            float wide=Math.Min((end-start)*unit,d.rulerWidth);
            var name=Label(strip,FilmName(clip.assetId),29,2,Mathf.Max(55,wide-40),26,13,White);
            var time=Label(strip,"",9,23,104,18,11,"DFDFDF");
            var fadeIn=Box(strip,0,39,1,3,"DDDDDD");
            var fadeOut=Box(strip,0,39,1,3,"DDDDDD");
            var dots=new List<RectTransform>();
            foreach(var key in clip.keys)
            {
                var mark=Box(strip,0,28,7,7,"FFFFFF");
                mark.localRotation=Quaternion.Euler(0,0,45);
                dots.Add(mark);
            }
            // Compute every preview from the uncut timeline bounds, including strips
            // partially outside the zoomed viewport. Never accumulate mouse deltas.
            void Place(int first,int last,int layer)
            {
                int row=audio?visuals+layer:visuals-1-layer;
                float left=Mathf.Clamp((first-d.start)*unit,0,d.rulerWidth);
                float right=Mathf.Clamp((last-d.start)*unit,0,d.rulerWidth);
                float width=Mathf.Min(d.rulerWidth-left,Mathf.Max(4,right-left-1));
                strip.anchoredPosition=new Vector2(TrackHeader+left,-(row*TrackHeight+2));
                strip.sizeDelta=new Vector2(width,44);face.sizeDelta=new Vector2(Math.Max(0,width-2),42);
                glyph.gameObject.SetActive(width>=25);name.enabled=width>60;time.enabled=width>124;
                time.text=d.Code(last-first);
                float a=Mathf.Clamp((first+clip.fadeInFrames-d.start)*unit-left-2,0,Mathf.Max(0,width-4));
                float z=Mathf.Clamp((last-clip.fadeOutFrames-d.start)*unit-left,2,Mathf.Max(2,width-2));
                fadeIn.anchoredPosition=new Vector2(2,-39);fadeIn.sizeDelta=new Vector2(a,3);
                fadeOut.anchoredPosition=new Vector2(z,-39);fadeOut.sizeDelta=new Vector2(Mathf.Max(0,width-2-z),3);
                for(int i=0;i<dots.Count;i++)
                {
                    float x=(clip.keys[i].frame+(last-first==end-start?first:start)-d.start)*unit-left;
                    dots[i].gameObject.SetActive(x>=0&&x<=width+1&&width>=14);
                    dots[i].anchoredPosition=new Vector2(Mathf.Clamp(x,6,width-6),-28);
                }
            }
            Place(start,end,clip.layer);
            int first=start,last=end,depth=clip.layer,mode=0,grab=0;
            Vector2 press=default;
            var gesture=strip.gameObject.AddComponent<Gesture>();
            gesture.wheel=scroll.OnScroll;
            gesture.click=e=>{
                if(d.dragging)return;
                d.clip=clip;if(audio)d.mode=0;
                var pt=FilmPoint(d.ruler,e.position,e.pressEventCamera);
                d.at=Mathf.Clamp(d.start+Mathf.FloorToInt(pt.x/unit),start,end-1);
                DrawTracks();SeekFilm(d.at);
            };
            gesture.begin=e=>{
                if(e.button!=PointerEventData.InputButton.Left)return;
                PauseDesk();d.clip=clip;d.dragging=true;d.ghost=clip.CopyForEdit();
                scroll.StopMovement();strip.SetAsLastSibling();strip.GetComponent<Image>().color=C(FilmCyan);
                press=FilmPoint(d.tracks,e.pressPosition,e.pressEventCamera);
                float px=press.x-strip.anchoredPosition.x;
                float width=strip.sizeDelta.x;
                grab=Mathf.Clamp(d.start+Mathf.FloorToInt((press.x-TrackHeader)/unit)-start,0,end-start-1);
                mode=width>=42&&px<8&&start>=d.start?-1:width>=42&&px>width-8&&end<=d.start+d.span?1:0;
            };
            gesture.drag=e=>{
                if(!d.dragging||d.ghost==null)return;
                var diff=FilmPoint(d.tracks,e.position,e.pressEventCamera)-press;
                int change=Mathf.RoundToInt(diff.x/unit);
                if(mode==0)
                {
                    first=Mathf.Clamp(start+change,0,Mathf.Min(d.start+d.span-1,86400*d.fps-(end-start)));
                    last=first+end-start;
                    int delta=Mathf.RoundToInt(diff.y/TrackHeight);
                    depth=Mathf.Clamp(clip.layer+(audio?delta:-delta),0,(audio?b.audioTracks:visuals)-1);
                    d.ghost.layer=depth;
                    d.ghost.startMs=FilmTime.Ms(first,d.fps);d.ghost.durationMs=FilmTime.Ms(last,d.fps)-d.ghost.startMs;
                }
                else
                {
                    first=mode<0?Mathf.Clamp(start+change,start,end-1):start;
                    last=mode>0?Mathf.Clamp(end+change,start+1,end):end;
                    d.ghost=clip.CopyForEdit();FilmTime.Trim(b,d.ghost,first,last);
                }
                Place(first,last,depth);
                d.at=Mathf.Clamp(mode>0?last-1:mode<0?first:first+grab,0,d.Length-1);
                ShowFrame();d.readout.text=d.Code(mode>0?last:first);
            };
            gesture.end=e=>{
                if(!d.dragging)return;
                d.dragging=false;d.ghost=null;
                if(audio)d.mode=0;
                Guard(()=>{
                    if(mode==0){clip.layer=depth;FilmTime.Range(b,clip,first,last-first);}
                    else FilmTime.Trim(b,clip,first,last);
                    d.at=mode>0?last-1:mode<0?first:first+grab;
                    DeskEdited();
                });
            };
        }
    }
}
