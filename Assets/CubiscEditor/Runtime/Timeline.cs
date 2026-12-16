using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Media=Cubisc.Story.Media;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        sealed class EditDesk
        {
            public Board board;
            public Node node;
            public Step step;
            public Clip clip,ghost;
            public bool dragMode,curves;
            public int channel;
            public int at,fps,start,span,mode;
            public float width,height,divider,zoom=1,rulerWidth,trackScroll,binScroll;
            public double clock;
            public bool playing,redraw,dragging;
            public FilmMonitor monitor;
            public RectTransform screen,toolRow,ruler,playhead,tracks,tab,stage,bin,prop,inspector,menu,header;
            public Text fpsLabel,placeholder;
            public Text readout,display;
            public InputField search;
            public CancellationTokenSource cancel=new CancellationTokenSource();
            public string query="";
            public int Length=>FilmTime.Total(board);
            public int Local=>clip==null?0:Mathf.Clamp(at-FilmTime.In(board,clip),0,FilmTime.Length(board,clip)-1);
            public string Code(int f)=>FilmTime.Code(f,fps);
        }

        EditDesk cut;
        const int TrackHeader=132,TrackHeight=50,FilmRight=368,FilmLeft=273;
        const string FilmCyan="4FD1DF",FilmBlue="76BBEC",FilmMint="7DD0A9",FilmDark="191919";
        static string TrackLabel(Clip c)=>(c.op=="PlayAudio"?"A":"V")+(c.layer+1);

        void SetBoardName(Board b,string name)
        {
            name=name.Trim();
            if(name.Length==0||name.Length>100||name.Any(char.IsControl))
                throw new ArgumentException(L("请输入 1 至 100 个字符的分镜名","Enter a sequence name of 1 to 100 characters"));
            b.name=name;
        }

        void Boards(RectTransform list)
        {
            Btn(list,L("新建分镜","New sequence"),10,0,240,40,()=>Ask(L("分镜名称","Sequence name"),"",name=>{
                var b=new Board{id=ID(),durationMs=5000};SetBoardName(b,name);P.boards.Add(b);Commit();Timeline(b);
            }),"add",Tile);
            if(P.boards.Count==0)Label(list,L("无分镜","No sequences"),10,68,240,36,14,Muted,false,TextAnchor.MiddleCenter);
            int i=0;
            foreach(var b in P.boards)
            {
                var r=Box(list,10,55+145*i++,240,133,Tile,"rounded");
                Icon(r,"movie",12,12,18,Muted);
                Label(r,b.DisplayName,39,5,118,32,15,White,true);
                var rename=Btn(r,"",161,6,32,33,()=>Ask(L("重命名分镜","Rename sequence"),b.DisplayName,name=>{
                    SetBoardName(b,name);Commit();
                }),"pencil",Panel);
                BindTip(rename,L("重命名分镜","Rename sequence"),b.DisplayName,"pencil");
                Label(r,FilmTime.Code(FilmTime.Total(b),b.fps)+"   ·   "+b.fps+" fps   /   "+b.clips.Count+L(" 个片段"," clips"),13,41,213,30,14,Muted);
                Btn(r,"",199,6,32,33,()=>ConfirmRemoval("分镜",b.DisplayName,ReferencesFor("board",b.id),()=>{P.boards.Remove(b);Commit();}),"bin",Panel);
                Btn(r,L("时间轴","Timeline"),11,81,101,38,()=>Timeline(b));
                Btn(r,L("插入段落","Insert"),119,81,109,38,()=>{
                    if(Focused?.type!="Block"){Notify(L("请先选中段落节点","Select a block first"));return;}
                    Focused.steps.Add(new Step{id=ID(),op="PlayStoryboard",boardId=b.id,wait="true"});Commit();
                },null,Panel);
            }
            SetHeight(list,75+145*i);
        }

        void Timeline(Board b,Node node=null,Step step=null,int time=0,Clip focus=null)
        {
            Dismiss();
            if(node==null)
            {
                node=P.nodes.FirstOrDefault(n=>n.steps.Any(s=>s.boardId==b.id));
                step=node?.steps.Find(s=>s.boardId==b.id);
            }
            cut=new EditDesk{board=b,node=node,step=step,clip=focus??b.clips.FirstOrDefault(),
                at=FilmTime.Frame(time,b.fps),fps=FilmTime.Rate(b.fps)};
            modal=true;
            RenderDesk(true);
        }

        void CloseTimeline()
        {
            var d=cut;if(d==null)return;
            cut=null;
            d.cancel.Cancel();d.cancel.Dispose();d.monitor?.Dispose();
            if(sound)sound.StopAll();
        }

        void RenderDesk(bool animate=false)
        {
            var d=cut;
            d.redraw=false;
            d.width=W;d.height=H;
            d.divider=Mathf.Round(Mathf.Clamp(H*.61f,510,H-300));
            d.fps=FilmTime.Rate(d.board.fps);
            d.monitor?.Dispose();
            Clear(popup);d.menu=null;
            var main=d.screen=Box(popup,0,0,W,H,Bg,null,true);
            d.header=Box(main,0,0,W,60,Panel);
            DeskHeader(d);
            float top=65,h=d.divider-top-4,middle=W-FilmLeft-FilmRight-12;
            var browser=Box(main,3,top,FilmLeft-3,h,Panel);
            Label(browser,L("项目资产","Project media"),15,8,191,33,16,White,true);
            Label(browser,P.assets.Count.ToString(),FilmLeft-63,9,43,32,14,Muted,false,TextAnchor.MiddleRight);
            d.search=Edit(browser,d.query,12,48,FilmLeft-28,36,null,L("搜索资产","Find media"));
            d.bin=Scroll(browser,10,96,FilmLeft-24,h-108,out _);
            d.search.onValueChanged.AddListener(q=>{d.query=q;d.binScroll=0;FillMedia();});
            FillMedia();

            var center=Box(main,FilmLeft+5,top,middle,h,"121212");
            Label(center,L("节目监视器","Program monitor"),16,3,200,33,14,Muted,true);
            d.fpsLabel=Label(center,"16 : 9     /     "+d.fps+" fps",middle-210,4,192,32,13,Muted,false,TextAnchor.MiddleRight);
            float sw=Mathf.Min(middle-24,(h-96)*16/9),sh=sw*9/16;
            d.stage=Box(center,(middle-sw)*.5f,36+(h-96-sh)*.5f,sw,sh,"080808",null,true);
            d.placeholder=Label(d.stage,L("无片段","No clips"),0,sh*.5f-20,sw,40,16,Muted,false,TextAnchor.MiddleCenter);
            d.placeholder.enabled=d.board.clips.Count==0;
            BindStage(d);
            d.monitor=new FilmMonitor(this,d.board,d.stage);
            d.display=Label(center,"",16,h-48,middle/2-115,35,14,FilmCyan,true);
            d.toolRow=RectAt(center,"Transport",middle/2-99,h-51,198,44);
            Transport();
            Label(center,L("空格  播放 / 暂停","Space   Play / Pause"),middle-209,h-48,191,35,13,Muted,false,TextAnchor.MiddleRight);
            d.prop=Box(main,W-FilmRight,top,FilmRight-3,h,Panel);
            d.tab=Box(main,3,d.divider,W-6,H-d.divider-3,Panel);
            d.at=Mathf.Clamp(d.at,0,d.Length-1);
            DrawTracks();
            FilmProperties();
            ShowFrame();
            if(animate)Appear(main,6);
        }
        void DeskHeader(EditDesk d)
        {
            var header=d.header;Clear(header);
            Btn(header,"",14,11,38,38,ExitDesk,"back");
            Icon(header,"movie",70,19,22,White);
            Label(header,L("分镜","Sequence")+"    /    "+d.board.DisplayName,104,8,W-890,44,18,White,true);
            Btn(header,"",W-774,11,36,38,()=>FilmUndo(false),"undo");
            Btn(header,"",W-731,11,36,38,()=>FilmUndo(true),"redo");
            Label(header,L("总时长","Duration"),W-662,10,85,40,14,Muted);
            TimeField(header,d.Length,W-580,12,129,n=>{
                int end=1;
                foreach(var c in d.board.clips)end=Math.Max(end,FilmTime.Out(d.board,c));
                if(n<end){Notify(L("请先修剪超出时长的片段","Trim clips beyond the end first"),true);return;}
                d.board.durationMs=FilmTime.Ms(n,d.fps);
            });
            Btn(header,d.fps+" fps",W-437,12,108,36,()=>{
                var choices=new List<(string,Action)>();
                foreach(int rate in new[]{24,25,30,60})choices.Add((rate+" fps",()=>{
                    FilmTime.ChangeRate(d.board,rate);
                    d.fps=rate;DeskEdited();
                }));
                FilmMenu(L("时间基准 · 保持帧数","Timebase · keep frame counts"),choices);
            },"tune");
            BindTip(Btn(header,"",W-314,12,38,36,FilmHelp,"keys"),L("快捷键","Shortcuts"),L("查看分镜快捷键","View sequence shortcuts"),"keys");
            BindTip(Btn(header,"",W-268,12,38,36,SaveSequence,"save"),L("保存","Save"),"Ctrl + S","save");
            Btn(header,L("从此处播放","Run in story"),W-213,12,193,36,()=>{
                if(d.step==null){Notify(L("请先将分镜插入剧情段落。可按空格单独播放","Insert into a block first. Press Space to preview here."));return;}
                EditorPage();Preview(d.node.id,d.step.id,FilmTime.Ms(d.at,d.fps));
            },"play",Tile);
        }

        void ExitDesk()
        {
            Dismiss();EditorPage();
        }

        void FillMedia()
        {
            var d=cut;
            Clear(d.bin);
            int count=0;
            var thumbs=new List<(RectTransform,Media)>();
            foreach(var item in P.assets)
            {
                string name=AssetShortName(item);
                if(name.IndexOf(d.query,StringComparison.OrdinalIgnoreCase)<0)continue;
                var row=Btn(d.bin,"",1,count++*69,FilmLeft-29,63,()=>InsertClip(item,false),null,Tile);
                var thumb=Box(row,8,7,50,49,FilmDark,"rounded");
                if(item.kind=="image")thumbs.Add((thumb,item));
                else Icon(thumb,item.kind=="audio"?"sound":"movie",14,13,22,White);
                Label(row,name,69,5,140,29,14,White,true);
                var hint=item.kind=="video"?(item.frameCount>0?item.frameCount+" f  ·  "+item.sourceFps.ToString("0.##")+" fps":L("视频","Video")):
                    item.kind=="image"?L("静帧","Image"):L("声音","Audio");
                Label(row,hint,69,31,145,24,12,Muted);
                Icon(row,"add",FilmLeft-62,21,19,White);
            }
            if(count==0)Label(d.bin,P.assets.Count==0?L("无资产","No media"):L("无匹配资产","No matching media"),2,10,FilmLeft-31,48,14,Muted,false,TextAnchor.MiddleCenter,true);
            SetHeight(d.bin,Math.Max(72,count*69));
            if(d.binScroll>0)d.bin.anchoredPosition=new Vector2(0,d.binScroll);
            LoadThumbs(d.bin,thumbs,50,49).Forget();
        }

        int AudioFrameCount(Media item,int fps)
        {
            // PCM files expose the exact byte rate, so an imported clip can occupy
            // its actual length without decoding a long stream on the UI thread.
            int fallback=3*fps;
            if(!item.path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))return fallback;
            try
            {
                using var reader=new BinaryReader(File.OpenRead(AssetPath(item.id)));
                var input=reader.BaseStream;
                input.Position=12;
                uint rate=0;
                for(int i=0;i<256 && input.Position+8<=input.Length;i++)
                {
                    uint chunk=reader.ReadUInt32(),length=reader.ReadUInt32();
                    long next=input.Position+length+(length&1);
                    if(next>input.Length)return fallback;
                    if(chunk==0x20746D66 && length>=16)
                    {input.Position+=8;rate=reader.ReadUInt32();}
                    if(chunk==0x61746164 && rate>0)
                        return (int)Math.Min(86400*fps,Math.Max(1,((long)length*fps+rate-1)/rate));
                    input.Position=next;
                }
            }
            catch(IOException){}
            return fallback;
        }

        void InsertClip(Media item,bool replace)
        {
            var d=cut;var b=d.board;
            PauseDesk();
            if(item.kind=="video"&&item.frameCount<=0)
            {
                Notify(L("正在读取视频帧数…","Reading video frame count…"));
                var selected=d.clip;
                ReadFilmInfo(item,()=>{if(cut==d&&(!replace||d.clip==selected))InsertClip(item,replace);}).Forget();
                return;
            }
            bool audio=item.kind=="audio";
            string op=audio?"PlayAudio":item.kind=="image"?"ShowCG":"PlayVideo";
            int length=item.kind=="video"?item.frameCount:audio?AudioFrameCount(item,d.fps):3*d.fps;
            int first=replace?FilmTime.In(b,d.clip):d.at;
            if((long)length+first>d.fps*86400){Notify(L("片段超出支持的时间范围","Clip exceeds the available range"),true);return;}
            int layer=d.clip!=null&&(d.clip.op=="PlayAudio")==audio?d.clip.layer:0;
            if(!replace)
            {
                bool Occupied(int index)=>b.clips.Any(c=>(c.op=="PlayAudio")==audio&&c.layer==index&&FilmTime.In(b,c)<first+length&&FilmTime.Out(b,c)>first);
                while(layer<FilmTime.MaxLayers&&Occupied(layer))layer++;
                if(layer>=FilmTime.MaxLayers){Notify(L("没有空闲轨道","No available track"),true);return;}
                d.clip=new Clip{op=op,id=ID(),track=audio?"audio":op=="ShowCG"?"cg":"video",layer=layer,from=1,to=1};
                if(audio)b.audioTracks=Math.Max(b.audioTracks,layer+1);else b.visualTracks=Math.Max(b.visualTracks,layer+1);
                b.clips.Add(d.clip);
            }
            else
            {
                length=Math.Min(length,FilmTime.Length(b,d.clip));
                if(item.kind!="video")length=FilmTime.Length(b,d.clip);
                d.clip.sourceFrame=0;
                if(length<FilmTime.Length(b,d.clip))FilmTime.Trim(b,d.clip,first,first+length);
            }
            d.clip.assetId=item.id;
            d.at=first;
            FilmTime.Range(b,d.clip,first,length);
            d.mode=0;
            d.curves=false;
            d.trackScroll=Mathf.Max(0,(audio?b.visualTracks+layer:b.visualTracks-layer-1)*TrackHeight-TrackHeight);
            if(d.tracks)d.tracks.anchoredPosition=new Vector2(0,d.trackScroll);
            DeskEdited();
        }

        void Transport()
        {
            var d=cut;
            Clear(d.toolRow);
            Btn(d.toolRow,"",0,3,40,36,()=>SeekFilm(d.at-1),"back");
            Btn(d.toolRow,d.playing?L("暂停","Pause"):L("播放","Play"),47,3,104,36,ToggleDesk,d.playing?null:"play",Tile);
            Btn(d.toolRow,"",158,3,40,36,()=>SeekFilm(d.at+1),"next");
        }
        void SaveSequence()
        {
            var field=EventSystem.current?.currentSelectedGameObject;
            if(field&&field.TryGetComponent<InputField>(out var input)&&input.isFocused)input.DeactivateInputField();
            Save();Notify(L("已保存到工作区","Saved to workspace"));
        }
        void DeskEdited()
        {
            if(cut==null)return;
            PauseDesk();
            Commit(false);
            cut.redraw=true;
        }
        void FilmUndo(bool forward)
        {
            var d=cut;
            if(d.dragging)return;
            var stack=forward?redo:undo;
            if(stack.Count==0)return;
            string id=d.board.id,cid=d.clip?.id,nid=d.node?.id,sid=d.step?.id;
            // The graph can undo the creation of a board, but its own desk cannot.
            var next=Newtonsoft.Json.Linq.JObject.Parse(stack[stack.Count-1]);
            if(!next["boards"].Any(x=>(string)x["id"]==id))return;
            PauseDesk();CloseFilmMenu();
            History(forward,false);
            d.board=P.boards.Find(x=>x.id==id);
            d.clip=d.board.clips.Find(x=>x.id==cid)??d.board.clips.FirstOrDefault();
            d.node=N(nid);d.step=d.node?.steps.Find(x=>x.id==sid);
            FillMedia();
            RefreshDesk(d);
        }

        // Keep the outer panel, monitor, active decoder and viewport alive across
        // edits. Rebuild only controls closing over data restored from history.
        void RefreshDesk(EditDesk d)
        {
            d.redraw=false;
            if(d.tracks)d.trackScroll=d.tracks.anchoredPosition.y;
            d.fps=FilmTime.Rate(d.board.fps);
            d.fpsLabel.text="16 : 9     /     "+d.fps+" fps";
            d.placeholder.enabled=d.board.clips.Count==0;
            d.at=Mathf.Clamp(d.at,0,d.Length-1);
            d.monitor.SetBoard(d.board);
            if(d.clip==null||d.clip.op=="PlayAudio"){d.curves=false;d.mode=0;}
            DeskHeader(d);DrawTracks();FilmProperties();ShowFrame();
        }
        void ShowFrame()
        {
            var d=cut;
            d.monitor.Draw(d.at,d.playing,null,d.ghost);
            d.display.text=d.monitor.waiting?L("正在解码…","Decoding…"):d.Code(d.at)+"    /    "+d.Code(d.Length);
            d.readout.text=d.Code(d.at);
            float x=TrackHeader+d.rulerWidth*(d.at-d.start)/(float)d.span;
            d.playhead.gameObject.SetActive(x>=TrackHeader&&x<TrackHeader+d.rulerWidth);
            d.playhead.anchoredPosition=new Vector2(x,-52);
        }
        void SeekFilm(int f,bool finish=true)
        {
            var d=cut;if(d==null)return;
            PauseDesk();
            d.at=Mathf.Clamp(f,0,d.Length-1);
            if(d.at<d.start||d.at>=d.start+d.span){d.start=d.at-d.span/2;DrawTracks();}
            ShowFrame();
            if(finish)FilmProperties();
        }
        void PauseDesk()
        {
            if(cut==null||!cut.playing)return;
            cut.playing=false;sound.StopAll();
            Transport();ShowFrame();FilmProperties();
        }
        void ToggleDesk()
        {
            var d=cut;
            if(d.playing){PauseDesk();return;}
            if(d.at==d.Length-1)SeekFilm(0);
            d.clock=d.at;d.playing=true;
            RestartBoardAudio(d.board,FilmTime.Ms(d.at,d.fps),d.cancel.Token);
            Transport();ShowFrame();
        }
        bool UpdateTimeline()
        {
            var d=cut;if(d==null)return false;
            if(d.width!=W||d.height!=H||d.redraw)
            {
                if(d.tracks)d.trackScroll=d.tracks.anchoredPosition.y;
                if(d.bin)d.binScroll=d.bin.anchoredPosition.y;
                if(d.dragging)return true;
                // Do not destroy the clicked control between pointer-down and pointer-up.
                if(Mouse.current!=null && Mouse.current.leftButton.isPressed)return true;
                if(d.width==W && d.height==H && d.redraw)
                {
                    var selectedField=EventSystem.current?.currentSelectedGameObject;
                    if(selectedField && selectedField.TryGetComponent<InputField>(out var editField)&&editField.isFocused)
                    {
                        if(Keyboard.current!=null && Keyboard.current.ctrlKey.isPressed && Keyboard.current.sKey.wasPressedThisFrame)
                            Guard(SaveSequence);
                        return true;
                    }
                }
                if(d.width!=W||d.height!=H)RenderDesk();else RefreshDesk(d);return true;
            }
            if(d.playing&&!d.monitor.waiting)
            {
                d.clock+=Time.unscaledDeltaTime*d.fps;
                int next=Math.Min((int)d.clock,d.Length-1);
                if(next>d.at)
                {
                    foreach(var clip in d.board.clips)
                    {
                        int start=FilmTime.In(d.board,clip);
                        if(clip.op=="PlayAudio"&&d.at<start&&start<=next)
                            EmitFilmAudio(d.board,clip,0,d.cancel.Token).Forget();
                    }
                    d.at=next;
                    if(d.at>=d.start+d.span){d.start=d.at;DrawTracks();}
                }
                if(d.clock>=d.Length)PauseDesk();
            }
            if(d.playing||d.monitor.waiting)ShowFrame();
            var k=Keyboard.current;if(k==null)return true;
            if(d.menu)
            {
                if(k.escapeKey.wasPressedThisFrame)CloseFilmMenu();
                return true;
            }
            if(k.ctrlKey.isPressed&&k.sKey.wasPressedThisFrame){Guard(SaveSequence);return true;}
            var g=EventSystem.current?.currentSelectedGameObject;
            if(g&&g.TryGetComponent<InputField>(out var f)&&f.isFocused)return true;
            if(d.dragging)return true;
            Guard(()=>{
                if(k.escapeKey.wasPressedThisFrame)ExitDesk();
                else if(k.ctrlKey.isPressed&&k.zKey.wasPressedThisFrame)FilmUndo(k.shiftKey.isPressed);
                else if(k.ctrlKey.isPressed&&k.yKey.wasPressedThisFrame)FilmUndo(true);
                else if(k.spaceKey.wasPressedThisFrame)ToggleDesk();
                else if(k.leftArrowKey.wasPressedThisFrame)SeekFilm(d.at-(k.shiftKey.isPressed?d.fps:1));
                else if(k.rightArrowKey.wasPressedThisFrame)SeekFilm(d.at+(k.shiftKey.isPressed?d.fps:1));
                else if(k.homeKey.wasPressedThisFrame)SeekFilm(0);
                else if(k.endKey.wasPressedThisFrame)SeekFilm(d.Length-1);
                else if(k.sKey.wasPressedThisFrame||k.ctrlKey.isPressed&&k.kKey.wasPressedThisFrame)CutClip(0);
                else if(k.iKey.wasPressedThisFrame)CutClip(-1);
                else if(k.oKey.wasPressedThisFrame)CutClip(1);
                else if(k.deleteKey.wasPressedThisFrame){if(d.curves)RemoveCurveKey();else RemoveClip();}
                else if(k.kKey.wasPressedThisFrame)KeyHere();
                else if(k.minusKey.wasPressedThisFrame)Magnify(.5f);
                else if(k.equalsKey.wasPressedThisFrame)Magnify(2);
            });
            return true;
        }
    }
}
