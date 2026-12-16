using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        string FilmName(string id)
        {
            var item=P.assets.Find(a=>a.id==id);
            return item!=null?AssetShortName(item):L("缺少素材","Missing media");
        }
        void CloseFilmMenu()
        {
            if(cut==null||!cut.menu)return;
            ClearHints();
            cut.menu.gameObject.SetActive(false);Destroy(cut.menu.gameObject);cut.menu=null;
        }
        void FilmMenu(string title,List<(string,Action)> options,Action<RectTransform,int> decorate=null)
        {
            if(options.Count==0){Notify(L("列表为空","No items"));return;}
            PauseDesk();
            CloseFilmMenu();
            var overlay=cut.menu=Box(cut.screen,0,0,W,H,"0000009A",null,true);
            overlay.gameObject.AddComponent<Gesture>().click=e=>CloseFilmMenu();
            float h=Mathf.Min(H-140,88+options.Count*46),w=516;
            var panel=Box(overlay,(W-w)/2,(H-h)/2,w,h,Panel,"rounded",true);
            Appear(panel);
            Label(panel,title,21,15,w-92,33,17,White,true);
            Btn(panel,"",w-53,13,35,34,CloseFilmMenu,"close");
            var list=Scroll(panel,16,63,w-32,h-80,out _);
            int i=0;
            foreach(var pair in options)
            {
                var action=pair.Item2;
                var row=Btn(list,pair.Item1,0,i*46,w-32,41,()=>{CloseFilmMenu();action();});
                decorate?.Invoke(row,i);
                i++;
            }
            SetHeight(list,options.Count*46);
        }
        void FilmHelp()
        {
            KeyGuide(L("分镜快捷键","Sequence shortcuts"),new (string,string)[]{
                ("Space",L("播放 / 暂停","Play or pause")),
                ("←/→",L("前后单帧","Step one frame")),
                ("Shift+←/Shift+→",L("前后一秒","Step one second")),
                ("Home/End",L("开始 / 最后一帧","First / last frame")),
                ("I/O",L("修剪入点 / 出点，保留当前帧","Trim in / out, including this frame")),
                ("S/Ctrl+K",L("在播放头拆分片段","Split at playhead")),
                ("K",L("为已开码表的属性打帧","Set keys for enabled properties")),
                ("−/+",L("缩放时间轴与曲线","Zoom the timeline or curves")),
                ("Delete",L("移除片段或当前属性关键帧","Remove the clip or current curve key")),
                ("Ctrl+Z/Ctrl+Y",L("撤销 / 重做","Undo / redo")),
                ("Ctrl+S",L("保存分镜","Save sequence")),
                ("Esc",L("关闭菜单或返回剧情","Close menu or return to story"))
            });
        }
        void TimeField(RectTransform parent,int value,float x,float y,float w,Action<int> set)
        {
            var d=cut;
            var f=Edit(parent,d.Code(value),x,y,w,36,s=>{
                if(cut!=d)return;
                if(!FilmTime.Parse(s,d.fps,out int frame)||frame>d.fps*86400)
                    Notify(L("请输入 分:秒:帧 或整数帧数","Use MM:SS:FF or a whole frame count"),true);
                else set(frame);
                DeskEdited();
            });
            f.textComponent.alignment=TextAnchor.MiddleCenter;
        }
        void FilmProperties()
        {
            var d=cut;
            var b=d.board;var c=d.clip;
            float inspectorScroll=d.inspector?d.inspector.anchoredPosition.y:0;
            Clear(d.prop);
            float w=d.prop.sizeDelta.x;
            var p=d.prop;
            if(c==null)
            {
                Label(p,L("片段属性","Clip properties"),17,12,250,42,17,White,true);
                Label(p,L("未选中片段","No clip selected"),17,65,w-34,64,14,Muted,false,TextAnchor.UpperLeft,true);
                if(b.clips.Count>0)Btn(p,L("片段列表","All clips"),17,148,w-34,38,ClipMenu,"movie");
                return;
            }
            bool audio=c.op=="PlayAudio",motion=d.mode==1&&!audio;
            Btn(p,TrackLabel(c)+"    /    "+FilmName(c.assetId),13,12,w-76,37,ClipMenu,
                audio?"sound":c.op=="PlayVideo"?"movie":"photo",Tile,White,14);
            BindTip(Btn(p,"",w-53,12,39,37,RemoveClip,"bin"),L("删除片段","Delete clip"),
                L("从当前分镜移除片段，资产库中的原文件会保留。","Remove the selected clip from this sequence. Keep its media in the library."),"bin");
            Btn(p,L("片段与过渡","Clip & transitions"),13,57,audio?w-27:166,35,()=>{d.mode=0;if(d.curves){d.curves=false;DrawTracks();ShowFrame();}FilmProperties();},null,motion?Panel:Tile,motion?Muted:White);
            if(!audio)Btn(p,L("动画关键帧","Motion keys"),184,57,w-198,35,()=>{PauseDesk();d.mode=1;FilmProperties();},null,motion?Tile:Panel,motion?White:Muted);
            Box(p,13,98,w-27,1,Line);
            var r=d.inspector=Scroll(p,13,104,w-26,p.sizeDelta.y-110,out _);
            if(motion){MotionInspector(r,c);return;}
            int first=FilmTime.In(b,c),length=FilmTime.Length(b,c);
            Label(r,L("开始","Start"),3,3,158,22,13,Muted);
            Label(r,L("时长","Duration"),176,3,158,22,13,Muted);
            TimeField(r,first,0,29,161,n=>{
                if((long)n+length>86400*d.fps){Notify(L("超过时间范围","Time limit exceeded"),true);return;}
                d.at=n;FilmTime.Range(b,c,n,length);
            });
            TimeField(r,length,174,29,161,n=>{
                if(n<=0||n+(long)first>86400*d.fps)return;
                var src=P.assets.Find(m=>m.id==c.assetId);
                if(c.op=="PlayVideo"&&src!=null&&src.frameCount>0)n=Math.Min(n,Math.Max(1,src.frameCount-c.sourceFrame));
                if(n<length)FilmTime.Trim(b,c,first,first+n);
                else FilmTime.Range(b,c,first,n);
            });
            Btn(r,L("替换素材","Replace media"),0,76,335,35,()=>{
                var items=P.assets.Where(m=>m.kind==Kind(c.op)).Select(m=>(AssetShortName(m),(Action)(()=>InsertClip(m,true)))).ToList();
                FilmMenu(L("替换素材","Replace media"),items);
            });
            if(c.op=="ShowCG")
            {
                Btn(r,c.hold?L("结束后保留画面","Hold after end"):L("结束后移除画面","Clear after end"),
                    0,121,335,35,()=>{c.hold=!c.hold;DeskEdited();},null,Tile,c.hold?FilmCyan:White);
            }
            else
            {
                Label(r,L("素材起始帧","Source in"),3,121,160,35,14,Muted);
                TimeField(r,c.sourceFrame,174,121,161,n=>{
                    var source=P.assets.Find(a=>a.id==c.assetId);
                    c.sourceFrame=c.op=="PlayVideo"&&source!=null&&source.frameCount>0?Mathf.Clamp(n,0,Mathf.Max(0,source.frameCount-length)):n;
                });
            }
            void Transition(bool incoming,int top)
            {
                string effect=incoming?c.transitionIn:c.transitionOut;
                int count=incoming?c.fadeInFrames:c.fadeOutFrames;
                string phase=incoming?L("入场","In"):L("出场","Out");
                var control=Btn(r,phase+"   /   "+EffectName(effect),0,top,196,36,()=>{
                    var items=new List<(string,Action)>();
                    var types=new List<string>();
                    foreach(var id in new[]{"None","Fade","Wipe","Radial","Checker","Brush"})
                    {
                        if(audio&&id!="None"&&id!="Fade")continue;
                        types.Add(id);
                        items.Add((EffectName(id),()=>{
                            int frames=id=="None"?0:Math.Min(length,count>0?count:Math.Max(2,d.fps/3));
                            if(incoming){c.transitionIn=id;c.fadeInFrames=frames;}
                            else {c.transitionOut=id;c.fadeOutFrames=frames;}
                            d.at=first+(incoming?frames/2:Mathf.Max(0,length-1-frames/2));
                            DeskEdited();
                        }));
                    }
                    FilmMenu(phase+"    /    "+L("过渡预设","Transition"),items,(row,index)=>EffectHelp(row,types[index],incoming,audio));
                });
                EffectHelp(control,effect,incoming,audio);
                TimeField(r,count,205,top,130,n=>{
                    n=Math.Min(length,n);
                    string id=n==0?"None":effect=="None"?"Fade":effect;
                    if(incoming){c.transitionIn=id;c.fadeInFrames=n;}
                    else {c.transitionOut=id;c.fadeOutFrames=n;}
                });
            }
            Box(r,0,170,334,1,Line);
            Label(r,L("过渡预设","Transition"),3,177,166,26,13,Muted);
            Label(r,L("过渡时长","Length"),208,177,124,26,13,Muted);
            Transition(true,208);Transition(false,253);
            if(audio)
            {
                Btn(r,c.lane,0,306,161,35,()=>{c.lane=Lanes[(Array.IndexOf(Lanes,c.lane)+1)%3];DeskEdited();});
                Btn(r,c.policy=="Queue"?L("排队","Queue"):L("抢占","Preempt"),174,306,161,35,()=>{
                    c.policy=c.policy=="Queue"?"Preempt":"Queue";DeskEdited();
                });
            }
            else if(c.op=="PlayVideo")
                Label(r,L("每帧对应一个源帧，声音使用独立音轨","One source frame per frame. Use a separate audio track."),1,300,330,46,13,Muted,false,TextAnchor.MiddleLeft,true);
            SetHeight(r,350);
            r.anchoredPosition=new Vector2(0,Mathf.Clamp(inspectorScroll,0,r.sizeDelta.y-((RectTransform)r.parent).rect.height));
        }

        void EffectHelp(RectTransform row,string id,bool incoming,bool audio)
        {
            string action=incoming?L("入场","In"):L("出场","Out");
            string body=id switch
            {
                "Fade"=>audio?(incoming?L("从静音逐渐提高到原音量。","Raise the gain from silence to its original level."):L("从原音量逐渐降低到静音。","Reduce the gain to silence.")):
                    (incoming?L("由透明淡入到当前不透明度。","Fade up from transparent to the current opacity."):L("从当前不透明度淡出至透明。","Fade out to transparent.")),
                "Wipe"=>incoming?L("从左向右逐渐显现画面。","Reveal the image from left to right."):L("从右向左擦去画面。","Erase the image from right to left."),
                "Radial"=>incoming?L("从画面中心向四角展开。","Expand outwards from the center."):L("由四角向画面中心收拢。","Contract towards the center."),
                "Checker"=>L("奇偶方格依次溶解，分两轮完成切换。","Alternate tiles dissolve in two passes."),
                "Brush"=>L("沿横向折返的笔触逐行擦除，保留不规则的笔锋。","Trace alternating strokes with feathered brush edges."),
                _=>L("直接开始或结束，不附加过渡。","Start or end immediately without a transition.")
            };
            BindTip(row,action+"    /    "+EffectName(id),body+(id=="None"?"":L(" 在右侧设置过渡时长，单位为分:秒:帧。"," Set the length on the right in MM:SS:FF.")),audio?"sound":"movie");
        }

        static string EffectName(string id)=>id switch
        {
            "Fade"=>L("淡化","Fade"),"Wipe"=>L("线性擦除","Linear wipe"),
            "Radial"=>L("径向擦除","Radial wipe"),"Checker"=>L("棋盘溶解","Checker"),
            "Brush"=>L("手绘擦除","Brush wipe"),_=>L("无","None")
        };

        void ClipMenu()
        {
            var d=cut;
            var list=d.board.clips.OrderBy(c=>c.startMs).ThenBy(c=>c.layer)
                .Select(c=>(TrackLabel(c)+"    "+d.Code(FilmTime.In(d.board,c))+"    "+FilmName(c.assetId),(Action)(()=>{
                    d.clip=c;d.mode=0;d.at=FilmTime.In(d.board,c);d.start=d.at;d.redraw=true;
                }))).ToList();
            FilmMenu(L("所有片段","All clips"),list);
        }
        void KeyHere()
        {
            var d=cut;var c=d.clip;
            if(c==null||c.op=="PlayAudio"){Notify(L("请选择画面片段","Select a visual clip"));return;}
            PauseDesk();d.mode=1;
            if(c.animated==0)
            {
                FilmProperties();Notify(L("先打开要动画化的属性码表","Enable a property stopwatch first"));return;
            }
            d.at=FilmTime.In(d.board,c)+d.Local;
            if(d.curves)
            {
                if(!FilmTime.Enabled(c,d.channel))return;
                FilmTime.Write(c,d.channel,d.Local,FilmTime.Value(c,d.channel,d.Local));
            }
            else FilmTime.SetKey(c,FilmTime.Pose(c,d.Local,FilmTime.Length(d.board,c)));
            DeskEdited();
        }
        static string ChannelName(int i)=>i switch{
            0=>L("水平位移","Position X"),1=>L("垂直位移","Position Y"),2=>L("宽度","Width"),3=>L("高度","Height"),
            4=>L("等比缩放","Scale"),5=>L("旋转","Rotation"),_=>L("不透明度","Opacity")
        };
        static string ChannelUnit(int i)=>i<2?"px":i==5?"°":"%";
        static string ChannelText(int i,float v)=>(i==6?v*100:v).ToString("0.###",CultureInfo.InvariantCulture);
        void MotionInspector(RectTransform r,Clip c)
        {
            var d=cut;var b=d.board;
            int local=d.Local,length=FilmTime.Length(b,c);
            var pose=FilmTime.Pose(c,local,length);
            void Visit(bool next)
            {
                var frames=c.keys.Where(k=>!d.curves||FilmTime.Has(k,d.channel)).Select(k=>k.frame).ToList();
                if(frames.Count==0)return;
                int key=next?frames.FindIndex(i=>i>local):frames.FindLastIndex(i=>i<local);
                if(key<0)key=next?0:frames.Count-1;
                SeekFilm(FilmTime.In(b,c)+frames[key]);
            }
            BindTip(Btn(r,"",0,2,32,29,()=>Visit(false),"back"),L("上一关键帧","Previous key"),"");
            Label(r,d.Code(local)+"  /  "+d.Code(length),36,0,258,31,13,Muted,true,TextAnchor.MiddleCenter);
            BindTip(Btn(r,"",301,2,32,29,()=>Visit(true),"next"),L("下一关键帧","Next key"),"");
            for(int j=0;j<FilmTime.ChannelCount;j++)
            {
                int i=j;
                bool enabled=FilmTime.Enabled(c,i),selected=d.channel==i&&d.curves;
                bool keyed=c.keys.Exists(k=>FilmTime.Has(k,i)&&k.frame==local);
                string title=ChannelName(i);
                float y=38+i*37;
                var watch=Btn(r,"",0,y,31,31,()=>{
                    PauseDesk();d.channel=i;d.at=FilmTime.In(b,c)+local;
                    FilmTime.Animate(c,i,local,!enabled);DeskEdited();
                },"watch",enabled?Accent:Panel,enabled?White:Muted);
                watch.name="Watch."+i;
                BindTip(watch,title,enabled?
                    L("关闭码表会删除该属性的全部关键帧，固定为当前值。可撤销。","Turn off to remove all keys from this property and hold its current value. Undo is available."):
                    L("开启码表并记录当前值。以后修改时自动创建关键帧。","Turn on to key this property now. Further edits will create keys."),"watch");
                Btn(r,title,35,y,108,31,()=>{
                    if(!enabled){Notify(L("请先开启该属性的码表","Enable this property first"));return;}
                    d.channel=i;d.curves=true;DrawTracks();ShowFrame();FilmProperties();
                },null,selected?Accent:Panel,White,14);
                var field=Edit(r,ChannelText(i,pose.Get(i)),148,y,114,31,s=>{
                    if(cut!=d)return;
                    if(float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out float v)&&float.IsFinite(v))
                    {
                        if(enabled){d.at=FilmTime.In(b,c)+local;d.channel=i;}
                        FilmTime.Write(c,i,local,i==6?v*.01f:v);
                    }
                    else Notify(L("请输入有效数字","Enter a number"),true);
                    DeskEdited();
                });
                field.contentType=InputField.ContentType.DecimalNumber;
                Label(r,ChannelUnit(i),269,y,29,31,13,Muted);
                if(!enabled)continue;
                string label=keyed?L("移除关键帧","Remove key"):L("记录关键帧","Set key");
                var diamond=Btn(r,"",302,y,31,31,()=>{
                    d.channel=i;d.at=FilmTime.In(b,c)+local;
                    if(keyed)FilmTime.RemoveKey(c,i,local);else FilmTime.Write(c,i,local,pose.Get(i));
                    DeskEdited();
                },"keyframe",keyed?Accent:Panel,keyed?White:Muted);
                BindTip(diamond,label,title+"    /    "+d.Code(local),"keyframe");
            }
            SetHeight(r,299);
        }
    }
}
