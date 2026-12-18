using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        static readonly string[] Ops={"Say","DialogVisibility","SetScene","SetCast","AnimatePortrait","ShowCG","HideCG","PlayStoryboard","StopStoryboard",
            "PlayVideo","StopVideo","PlayAudio","StopAudio","Set","Add","Wait"};
        static string StepName(string op)=>op switch {
            "Group"=>L("指令组","Group"),"ShowCG"=>L("展示CG","Show CG"),"HideCG"=>L("隐藏CG","Hide CG"),
            "SetScene"=>L("设置背景","Set background"),"SetCast"=>L("排列立绘","Arrange portraits"),
            "AnimatePortrait"=>L("立绘动画","Animate portrait"),
            "StopStoryboard"=>L("中断分镜","Stop sequence"),"StopVideo"=>L("中断视频","Stop video"),
            "StopAudio"=>L("中断声音","Stop audio"),
            _=>T(op switch{"Say"=>"对白 / 旁白","Add"=>"变量增减","Set"=>"设置变量",
                "PlayStoryboard"=>"播放分镜","PlayAudio"=>"播放声音","PlayVideo"=>"播放视频",
                "Wait"=>"等待","DialogVisibility"=>"对话框显隐",_=>op})};
        static string StepIcon(string op)=>op=="AnimatePortrait"?"curve":Array.IndexOf(Ops,op)>=0?"cmd"+op:"folderOpen";
        static string StepHelp(string op)=>op switch {
            "AnimatePortrait"=>L("按角色名播放动作。蹦跳自动落地，倾斜和倒地会保留，翻转可在中途换图。与后续对白同时播放，若需等待可添加等待指令。",
                "Animate a visible portrait by name. Jumps land automatically. Leans and falls hold their pose. Flips can swap images. Insert a Wait to delay the next line."),
            "Say"=>L("说话人留空时只显示正文。可用 {变量名}、按选项或变量匹配变体，也可单独指定突显角色。","Leave the speaker blank to show only the dialogue text. Use {name} to show a variable. Match variants by choice or variable, and override portrait focus per line."),
            "SetScene"=>L("选择场景底图，显示在立绘和 CG 后方。直到下一条设置背景指令才会更换。选择清除可移除底图。","Set the backdrop behind portraits and CG. It persists until another background command changes or clears it."),
            "SetCast"=>L("角色从左到右排列，可调整间距与各自的 Y 偏移。新角色入场，同名角色留在场上，隐藏或移除时按原设置退场。空列表会让全员退场。","Arrange portraits from left to right and set individual Y offsets. New names enter, matching names stay, and hidden or removed names use their previous exits. An empty list dismisses everyone."),
            "Add"=>L("整数和浮点数可加减，结果限制在变量上下限内。字符串会在末尾追加文字。","Add or subtract numbers within their limits, or append text to a string."),
            "Set"=>L("设置整数、浮点数或字符串的当前值。后续分支和对白使用新值。","Set an integer, float or string. Later dialogue and branches use the new value."),
            "ShowCG"=>L("从缩略图选择画面，设置入场动效与时长。CG 覆盖背景和立绘，与后续对白同时播放。要等动效结束再说话，可插入等长的等待。","Choose an image and entrance. The CG appears over the scene and cast while dialogue continues. Insert a Wait to delay the next line."),
            "HideCG"=>L("为当前 CG 设置退场动效，结束后露出背景和立绘。对白、分镜和视频继续播放。","Choose an exit for the current CG to reveal the scene and cast. Dialogue, sequences and movies continue."),
            "PlayStoryboard"=>L("播放多轨分镜。后台模式会立即继续下一条指令，可在对白结束后插入中断分镜。","Play a sequence. Background mode continues the script immediately. Insert Stop sequence after a line of dialogue."),
            "StopStoryboard"=>L("停止后台分镜及其音轨，移除画面层，不保留结束帧。独立视频继续播放。","Stop the background sequence and its audio without keeping its final image. Independent videos continue."),
            "PlayVideo"=>L("选择一段视频。等待模式播完再继续，后台模式允许后续指令随时中断视频。","Play a video to completion, or start it in the background and use Stop video later."),
            "StopVideo"=>L("停止独立的后台视频并释放播放器。分镜中的视频由中断分镜控制。","Stop the standalone background video. Use Stop sequence for movies inside a sequence."),
            "PlayAudio"=>L("选择声音、通道和调度方式。选择入队后继续，即可用后续指令中断该声音。","Choose an audio lane and scheduling policy. Continue when queued to interrupt playback in a later step."),
            "StopAudio"=>L("停止所选通道的当前声音并清空等待队列。选择全部通道可同时停止三路。","Stop playback and clear pending sounds in one lane, or choose all lanes to silence all three."),
            "Wait"=>L("暂停指定秒数，支持小数。后台分镜、视频和声音继续播放。","Pause for the specified seconds, including fractions. Background sequences, videos and audio continue."),
            "DialogVisibility"=>L("切换对话框可见性。播放全屏分镜时可先隐藏，结束后再显示。","Show or hide the dialogue box. Hide it before a cinematic and show it again afterwards."),
            _=>L("点击折叠或展开。拖动标题移动整组，拖到组名上加入该组，拖到组外移出。","Click to fold. Drag a header to move it, drop on a folder to nest it, or drag outside to ungroup.")};
        readonly HashSet<string> foldedSteps=new HashSet<string>();
        string revealCommand;

        void AddStep(Node node,Step parent=null)
        {
            var d=Dialog(L("添加指令","Add command"),548,82+((Ops.Length+1)/2)*51);
            int i=0;
            foreach(string op in Ops)
            {
                var btn=Btn(d,StepName(op),22+i%2*257,65+i/2*51,246,43,()=>{
                    Dismiss();
                    var s=new Step{id=ID(),op=op,durationMs=op=="Wait"?1000:0};
                    if(op=="Set"||op=="Add")s.var=NewVar;
                    if(op=="Say")s.text=T("新对白");
                    if(op=="AnimatePortrait")
                    {
                        s.animation="Jump";
                        s.durationMs=CastMotion.ActionDuration(s.animation);
                        s.actorName=AnimationTargets(node,s).FirstOrDefault()??"";
                    }
                    if(op=="PlayStoryboard")s.boardId=P.boards.FirstOrDefault()?.id??"";
                    if(op=="PlayAudio"||op=="ShowCG"||op=="PlayVideo")
                        s.assetId=P.assets.FirstOrDefault(a=>a.kind==Kind(op))?.id??"";
                    if(parent==null)node.steps.Add(s);
                    else
                    {
                        int end=new StoryGraph.CommandLayout(node).End[node.steps.IndexOf(parent)];
                        s.commandId=parent.id;
                        foldedSteps.Remove(parent.id);
                        node.steps.Insert(end,s);
                    }
                    revealCommand=s.id;Commit();
                },StepIcon(op));
                btn.name="Insert."+op;
                BindTip(btn,StepName(op),StepHelp(op),StepIcon(op));
                ++i;
            }
        }

        void FolderMenu(Node n,Step folder)
        {
            string id=folder.id;
            Menu(folder.commandName,new List<(string,Action)> {
                (T("重命名"),()=>Ask(T("重命名"),folder.commandName,title=>{
                    if(string.IsNullOrWhiteSpace(title))throw new ArgumentException(L("名称不能为空","Enter a name"));
                    folder.commandName=title.Trim();Commit();
                })),
                (L("在组内添加指令","Add command here"),()=>AddStep(n,folder)),
                (L("新建子组","New subgroup"),()=>{
                    var group=new Step{id=ID(),op="Group",commandId=id,commandName=L("新建组","New group")};
                    n.steps.Insert(n.steps.IndexOf(folder)+1,group);
                    foldedSteps.Remove(id);revealCommand=group.id;Commit();
                }),
                (L("取消编组","Ungroup"),()=>{StoryGraph.UnpackCommand(n,id);foldedSteps.Remove(id);Commit();}),
                (L("删除组及其内容","Delete group and contents"),()=>Confirm(
                    L("删除指令组","Delete command group"),L("删除该组及其所有指令？","Delete this group and all its commands?"),()=>{
                        int index=n.steps.IndexOf(folder),end=new StoryGraph.CommandLayout(n).End[index];
                        n.steps.RemoveRange(index,end-index);Commit();
                    }))
            });
        }

        sealed class CommandRow
        {
            internal int index;
            internal float top, bottom;
        }
        static float Indent(int depth)=>Mathf.Min(5,depth)*13;
        float CommandList(Node n,RectTransform list,float y)
        {
            var layout=new StoryGraph.CommandLayout(n);
            var rows=new List<CommandRow>();
            var button=Btn(list,L("新建组","New group"),10,y,327,35,()=>{
                revealCommand=StoryGraph.PackCommand(n,0,0,L("新建组","New group"));Commit();
            },"folderClosed");
            BindTip(button,StepName("Group"),StepHelp("Group"),"folderOpen");
            y+=43;
            if(n.steps.Count==0){Label(list,T("暂无指令"),11,y,320,40,14,Muted,false,TextAnchor.MiddleCenter);y+=46;}
            for(int index=0;index<n.steps.Count;index++)
            {
                var step=n.steps[index];
                bool folder=step.op=="Group",folded=foldedSteps.Contains(step.id);
                float x=10+Indent(layout.Depth[index]);
                string title=folder?step.commandName:step.op=="Add"&&VarType(step.var)=="string"?L("追加字符串","Append text"):StepName(step.op);
                string symbol=folder?(folded?"folderClosed":"folderOpen"):StepIcon(step.op);
                var row=new CommandRow{index=index,top=y};rows.Add(row);
                var header=Box(list,x,y,326-x-66,37,folder?"424242":Tile,"rounded",true);
                header.name="Command."+step.id;
                Icon(header,"grip",5,10,17,Muted);
                Icon(header,symbol,27,9,18,White);
                Label(header,title,53,1,header.sizeDelta.x-80,35,14,White,true);
                var chevron=Box(header,header.sizeDelta.x-21,12,13,13,Muted,"next");
                if(!folded){chevron.pivot=Vector2.one*.5f;chevron.anchoredPosition+=new Vector2(6.5f,-6.5f);chevron.localRotation=Quaternion.Euler(0,0,-90);}
                BindTip(header,title,StepHelp(step.op),symbol);
                BindCommandDrag(header,n,list,layout,rows,row);
                var play=Btn(list,"",265,y,33,37,()=>Preview(n.id,step.id),"play");
                BindTip(play,L("从此处预览","Preview from here"),title,"play");
                if(folder)Btn(list,"",303,y,33,37,()=>FolderMenu(n,step),"menu");
                else Btn(list,"",303,y,33,37,()=>{n.steps.Remove(step);Commit();},"bin");
                y+=43;
                if(folded) index=layout.End[index]-1;
                else if(!folder)y=CommandProperties(n,step,list,x,y);
                row.bottom=y;
                if(x>10)Box(list,x-8,row.top,1,y-row.top,Line);
                if(revealCommand==step.id){commandOffset=Mathf.Max(0,row.top-48);revealCommand=null;}
            }
            return y+5;
        }
        float commandOffset=-1;
        float CommandProperties(Node n,Step step,RectTransform list,float x,float y)
        {
            float w=326-x+10;
            void Value(string label,string caption,Action action)
            {
                Label(list,label,x,y,85,36,14,Muted);
                Btn(list,caption,x+87,y,w-87,36,action);y+=42;
            }
            void Playback()
            {
                Value(L("播放方式","Playback"),step.background?L("后台播放","Background"):L("等待结束","Wait until end"),
                    ()=>{step.background=!step.background;Commit();});
            }
            string Lane(string lane)=>lane=="All"?L("全部通道","All lanes"):lane;
            string WaitName(string wait)=>wait=="Ended"?L("等待结束","Until finished"):wait=="Started"?L("等待开始","Until started"):L("入队后继续","Once queued");
            string BoardName(string id)=>P.boards.Find(a=>a.id==id)?.DisplayName??T("选择分镜");
            switch(step.op)
            {
                case "Say":
                    StoryField(list,step.speaker,T("角色名，留空为旁白"),x,y,w,36,v=>step.speaker=v);y+=42;
                    StoryField(list,step.text,T("输入台词"),x,y,w,82,v=>{step.text=v;step.textId="";},true);y+=88;
                    Value(L("突显角色","Focus"),string.IsNullOrEmpty(step.focus)?L("沿用立绘设置","Use cast settings"):step.focus,
                        ()=>PickPortraitFocus(n,step));
                    y=DialogueVariants(n,step,list,x,y,w);
                    break;
                case "SetScene":
                    y=SceneSettings(n,step,list,x,y,w);
                    break;
                case "SetCast":
                    y=CastSettings(n,step,list,x,y,w);
                    break;
                case "AnimatePortrait":
                    y=AnimationSettings(n,step,list,x,y,w);
                    break;
                case "Set":case "Add":
                    Value(T("变量"),VariableLabel(step.var),()=>PickVariable(T("变量"),step.var,k=>SetOperand(step,k)));
                    OperandField(list,step,x,y,w);y+=42;break;
                case "DialogVisibility":
                    Value(T("对话框"),T(step.value==0?"隐藏":"显示"),()=>{step.value=1-step.value;Commit();});break;
                case "Wait":
                    Label(list,L("等待（秒）","Seconds"),x,y,80,36,14,Muted);
                    Seconds(list,step.durationMs,x+87,y,w-87,v=>step.durationMs=v);y+=42;break;
                case "PlayStoryboard":
                    Value(T("分镜"),BoardName(step.boardId),()=>Pick(T("选择分镜"),P.boards.Select(b=>b.id),k=>step.boardId=k,BoardName));
                    Playback();
                    var b=P.boards.Find(a=>a.id==step.boardId);
                    if(b!=null){Btn(list,T("编辑时间轴"),x,y,w,37,()=>Timeline(b,n,step),"movie");y+=43;}
                    break;
                case "StopAudio":
                    Value(T("通道"),Lane(step.lane),()=>Pick(T("声音通道"),Lanes.Append("All"),s=>step.lane=s,Lane));break;
                case "ShowCG":case "HideCG":
                    bool entering=step.op=="ShowCG";
                    if(entering)
                    {
                        ImageSlot(list,x,y,w,L("选择 CG","Choose CG"),step.assetId,id=>step.assetId=id,
                            "CG.Image",L("选择图片","Select image"),null);
                        y+=72;
                    }
                    string phase=entering?L("入场动效","Entrance"):L("退场动效","Exit");
                    Label(list,phase,x,y,85,36,14,Muted);
                    var preset=Btn(list,CgPresetName(step.cgTransition),x+87,y,w-87,36,()=>
                        Pick(phase,new[]{"None","Checker","Brush","Black","White","Radial","Horizontal","Vertical"},id=>{
                            if(step.cgTransition=="None" && id!="None" && step.durationMs==0)step.durationMs=500;
                            step.cgTransition=id;
                        },CgPresetName));
                    preset.name="CG.Preset."+step.id;
                    BindTip(preset,phase,StepHelp(step.op),StepIcon(step.op));
                    y+=42;
                    if(step.cgTransition!="None")
                    {
                        Label(list,L("时长（秒）","Seconds"),x,y,85,36,14,Muted);
                        Seconds(list,step.durationMs,x+87,y,w-87,v=>step.durationMs=v,CgTransition.MaxMs);
                        y+=42;
                    }
                    break;
                case "PlayAudio":case "PlayVideo":
                    Value(T("资产"),MediaName(step.assetId),()=>PickMedia(Kind(step.op),k=>step.assetId=k));
                    if(step.op=="PlayVideo")Playback();
                    if(step.op=="PlayAudio")
                    {
                        Value(T("通道"),step.lane,()=>Pick(T("声音通道"),Lanes,s=>step.lane=s));
                        Value(T("调度"),step.policy=="Queue"?T("排队"):T("抢占"),()=>{step.policy=step.policy=="Queue"?"Preempt":"Queue";Commit();});
                        Value(T("等待"),WaitName(step.wait),()=>Pick(T("等待方式"),Waits,s=>step.wait=s,WaitName));
                    }
                    break;
            }
            return y+5;
        }

        static string CgPresetName(string key)=>key switch
        {
            "Brush"=>L("画笔擦除","Brush wipe"),
            "Black"=>L("黑场淡入淡出","Fade through black"),
            "White"=>L("白场淡入淡出","Fade through white"),
            "Horizontal"=>L("线性擦除 · 水平","Horizontal wipe"),
            "Vertical"=>L("线性擦除 · 垂直","Vertical wipe"),
            _=>EffectName(key)
        };

        // The visual drop slot is computed in the scrolling content's coordinates.
        // A folder's middle accepts children. Its top and bottom move whole siblings.
        void BindCommandDrag(RectTransform header,Node node,RectTransform list,StoryGraph.CommandLayout layout,List<CommandRow> rows,CommandRow source)
        {
            var scroll=list.parent.GetComponent<ScrollRect>();
            var viewport=scroll.viewport;
            var gesture=header.gameObject.AddComponent<Gesture>();
            var steps=node.steps;
            var step=steps[source.index];
            RectTransform marker=null,ghost=null;
            Vector2 screen=default;
            int gap=-1;
            string parent="";
            Dictionary<string,int> indexes=null;
            gesture.wheel=scroll.OnScroll;
            gesture.click=e=>{
                if(e.button!=PointerEventData.InputButton.Left)return;
                ClearHints();
                if(!foldedSteps.Add(step.id))foldedSteps.Remove(step.id);
                Inspector();
            };
            void Position()
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(list,screen,null,out var point);
                float x=point.x,y=-point.y;
                ghost.anchoredPosition=point+new Vector2(8,24);
                bool valid=x>=-40 && x<=viewport.rect.width+32 &&
                    y>=list.anchoredPosition.y-32 && y<=list.anchoredPosition.y+viewport.rect.height+32;
                gap=steps.Count;parent="";
                float bar=rows[rows.Count-1].bottom;
                bool into=false;
                foreach(var row in rows)
                {
                    if(y>=row.bottom)continue;
                    var target=steps[row.index];
                    bool folder=target.op=="Group";
                    into=folder&&y>=row.top+8&&y<row.top+34;
                    bool before=y<row.top+(folder?8:Mathf.Min(40,(row.bottom-row.top)*.5f));
                    gap=before?row.index:layout.End[row.index];
                    parent=into?target.id:target.commandId;
                    bar=before?row.top:row.bottom;
                    if(folder&&!before)
                    {
                        int end=layout.End[row.index];
                        foreach(var child in rows)
                            if(child.index>row.index&&child.index<end)bar=child.bottom;
                        if(into && foldedSteps.Contains(target.id))bar=row.top+38;
                    }
                    // Dropping on the left gutter moves the row up one or more levels.
                    while(!into&&!string.IsNullOrEmpty(parent))
                    {
                        int owner=indexes[parent];
                        if(x>=10+Indent(layout.Depth[owner]+1))break;
                        gap=before?owner:layout.End[owner];
                        foreach(var r in rows)
                            if(r.index>=owner&&r.index<layout.End[owner]&&(!before||r.index==owner))
                                bar=before?r.top:r.bottom;
                        parent=steps[owner].commandId;
                    }
                    break;
                }
                int depth=0;
                if(!string.IsNullOrEmpty(parent))
                {
                    int owner=indexes[parent];depth=layout.Depth[owner]+1;
                    if(owner>=source.index && owner<layout.End[source.index])valid=false;
                }
                if(gap>source.index&&gap<layout.End[source.index])valid=false;
                if(!valid)gap=-1;
                marker.gameObject.SetActive(valid);
                float left=10+Indent(depth);
                marker.anchoredPosition=new Vector2(left,-bar+3);
                marker.sizeDelta=new Vector2(326-left,into?4:2);
            }
            async UniTask ScrollAtEdges()
            {
                while(marker && marker.parent && marker.parent.gameObject.activeInHierarchy)
                {
                    await UniTask.NextFrame();
                    if(!marker || !viewport || !header || !header.gameObject.activeInHierarchy)return;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,screen,null,out var p);
                    float motion=Mathf.Clamp01((-p.y-viewport.rect.height+40)/40)-Mathf.Clamp01((40+p.y)/40);
                    if(motion==0||Mathf.Abs(p.x-175)>220)continue;
                    float target=list.anchoredPosition.y+motion*Time.unscaledDeltaTime*410;
                    list.anchoredPosition=new Vector2(0,Mathf.Clamp(target,0,list.rect.height-viewport.rect.height));
                    Position();
                }
            }
            gesture.begin=e=>{
                if(e.button!=PointerEventData.InputButton.Left)return;
                indexes=new Dictionary<string,int>();
                for(int i=0;i<steps.Count;i++)if(steps[i].op=="Group")indexes.Add(steps[i].id,i);
                ClearHints();scroll.StopMovement();screen=e.position;
                marker=Box(list,0,0,0,2,White);
                ghost=Box(list,0,0,158,34,"555555F5","rounded");
                Icon(ghost,StepIcon(step.op),8,9,16,White);
                Label(ghost,step.op=="Group"?step.commandName:StepName(step.op),31,0,120,34,14,White);
                Position();ScrollAtEdges().Forget();
            };
            gesture.drag=e=>{if(marker){screen=e.position;Position();}};
            gesture.end=e=>{
                if(!marker)return;
                screen=e.position;Position();
                Destroy(marker.gameObject);Destroy(ghost.gameObject);marker=ghost=null;
                if(gap<0 || Focused!=node || !header || !header.gameObject.activeInHierarchy)return;
                Guard(()=>{
                    if(!StoryGraph.MoveCommand(node,source.index,gap,parent))return;
                    foldedSteps.Remove(parent);
                    Commit();
                });
            };
        }
    }
}
