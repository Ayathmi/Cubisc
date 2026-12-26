using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cubisc.Motion;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        int templateStart;
        string projectQuery="";
        static readonly string[] descriptions={
            "指定游戏启动后执行的第一段剧情。","按顺序播放对白和演出指令。","列出玩家可以点击的选项。","按变量值自动分成两条路线。",
            "直接转到另一段剧情。",
            "为当前路线设置结局并停止播放。","把同层节点收纳到一个可进入的子图。"};
        static readonly string[] usage={
            "一个项目只有一个主入口。拖动右侧出口连到第一段，按 F5 检查起点。入口不需要输入。",
            "在对白中用 {变量名} 显示当前值。可按前一节点的选项、变量或两者设置变体。按顺序取首条匹配的台词，否则使用原台词。预览选项时从上游选择节点开始。",
            "为每个选项设置显示条件和去向。只有选择后才写入效果。所有选项都可能隐藏时，请连接保底出口。",
            "选择变量、比较方式和阈值。成立时走上方出口，未成立时走下方出口。这里不会弹出选择框。",
            "连接出口到目标，不保存返回点。用于汇合路线或回到先前选择。循环中至少经过一次可等待的交互。",
            "填写结束文字，分别连接每条路线的末端。到达后停止执行，即使画布上还有后续节点。",
            "框选同层节点，按 Ctrl+G 封装。在属性中保存为资产，从资产库插入实例。双击进入，Esc 返回。"};
        static string Description(int i)=>T(descriptions[i]);
        static string Guide(int i)=>T(usage[i]);
        static string TypeName(int i)=>T(names[i]);
        static void SearchFocus(InputField f,RectTransform edge)
        {
            var motion=f.gameObject.AddComponent<SearchMotion>();
            motion.field=f;motion.edge=edge.GetComponent<Image>();
        }
        InputField SearchBox(Transform parent,string query,string placeholder,float x,float y,float width,float h)
        {
            var border=Box(parent,x,y,width,h,"565656","rounded");
            Box(border,1,1,width-2,h-2,Field,"rounded");
            Icon(border,"find",12,(h-18)*.5f,18,Muted);
            var input=Edit(border,query,32,2,width-36,h-4,null,placeholder);
            SearchFocus(input,border);
            border.gameObject.AddComponent<Button>().onClick.AddListener(input.ActivateInputField);
            border.GetComponent<Image>().raycastTarget=true;
            return input;
        }
        void Home()
        {
            Clear(page);ClearHints();Box(page,0,0,W,H,Bg);
            var side=Box(page,0,0,252,H,"1F1F1F");
            Box(side,251,0,1,H,Line);
            Icon(side,"logo",16,18,60,White);
            Label(side,"Cubisc",80,17,158,43,26,White,true);
            Label(side,"STUDIO "+StudioVersion,82,54,155,22,12,Muted,true);
            Btn(side,T("项目主页"),14,114,224,46,()=>{projectQuery="";Home();},"home","363636",White,16);
            Btn(side,T("打开项目"),14,168,224,46,()=>PickFile("project.json","打开项目",OpenFile),"folders","1F1F1F",White,16);
            Btn(side,T("导入交接包"),14,222,224,46,()=>PickFile("*.zip;*.cubisc",L("导入 ZIP 或 .cubisc","Import ZIP or .cubisc"),ImportPackage),"export","1F1F1F",White,16);
            Box(side,24,295,204,1,Line);
            Btn(side,T("工作区"),14,316,224,44,PickWorkspace,"tune",Tile,White,15);
            Label(side,new DirectoryInfo(store.Root).Name,27,367,197,34,14,Muted);
            Label(side,T("界面语言"),24,H-72,118,38,14,Muted);
            LanguageButton(side,148,H-71);
            float x=304,w=W-x-50;
            Label(page,T("教学案例"),x,31,405,48,25,White,true);
            Label(page,T("查看节点的基本教学，快速上手Cubisc"),x,78,w-245,31,15,Muted);
            int visible=Mathf.Clamp(Mathf.FloorToInt((w+16)/181),4,6);
            float gap=16,unit=Mathf.Min(230,(w+gap)/visible),tile=unit-gap;
            float right=x+visible*unit-gap;
            int limit=types.Length-visible;
            templateStart=Mathf.Clamp(templateStart,0,limit);
            var mask=Box(page,x,122,right-x,tile+14,Bg);
            mask.gameObject.AddComponent<RectMask2D>();
            var row=RectAt(mask,"Templates",-templateStart*unit,6,unit*types.Length,tile);
            void Show(int dir)
            {
                templateStart=Mathf.Clamp(templateStart+dir,0,limit);
                Tween.Move(row,new Vector2(-unit*templateStart,-6),.32f);
            }
            Btn(page,"",right-86,42,38,36,()=>Show(-1),"back");
            Btn(page,"",right-40,42,38,36,()=>Show(1),"next");
            Show(0);
            for(int i=0;i<types.Length;i++)
            {
                int k=i;
                var r=Btn(row,"",i*unit,0,tile,tile,()=>TemplateGuide(k),null,"272727");
                r.name="Template."+types[k];
                Label(r,(i+1).ToString("00"),15,9,64,26,12,Muted);
                Icon(r,"next",tile-29,14,15,Muted);
                float g=tile*.37f;
                Icon(r,"node"+types[k],(tile-g)*.5f,(tile-g)*.43f,g,colors[k]);
                Label(r,TypeName(k),8,tile-49,tile-16,34,17,White,true,TextAnchor.MiddleCenter);
                var hover=r.gameObject.AddComponent<LiftMotion>();hover.target=r;hover.origin=r.anchoredPosition;
                TweenInCard(r,i-templateStart);
            }
            float top=tile+188;
            Box(page,x,top-24,w,1,Line);
            Label(page,T("工作区项目"),x,top,310,47,23,White,true);
            var search=SearchBox(page,projectQuery,"按项目名称搜索",W-542,top,322,44);
            Btn(page,T("新建项目"),W-205,top,155,44,()=>Ask(T("新建剧情项目"),"",n=>Create(n),T("输入项目名称")),"add",Accent,White,16);
            Label(page,T("项目名称"),x+19,top+68,w-330,34,13,Muted,true);
            Label(page,T("最后修改"),W-315,top+68,208,34,13,Muted,true);
            var listing=Scroll(page,x,top+110,w,H-top-141,out _);
            var projects=store.Projects().Select(dir=>(dir,title:store.ProjectTitle(dir))).ToList();
            void ListProjects(string query)
            {
                projectQuery=query;Clear(listing);listing.anchoredPosition=Vector2.zero;int index=0;
                foreach(var (dir,title) in projects)
                {
                    if(dir.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0 && title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
                    var n=Btn(listing,"",0,index*65,w-56,58,()=>OpenProject(dir),null,Panel);
                    Icon(n,"graph",19,18,22,White);
                    Label(n,title==dir?dir:title+"    /    "+dir,60,8,w-380,42,16,White,true);
                    Label(n,File.GetLastWriteTime(Path.Combine(store.DirectoryOf(dir),"project.json")).ToString("yyyy.MM.dd   HH:mm"),w-265,9,157,40,14,Muted);
                    Icon(n,"next",w-95,20);
                    var trash=Btn(listing,"",w-48,index*65+8,42,42,()=>ConfirmProjectDeletion(dir),"bin",Panel,Muted);
                    trash.name="Project.Delete."+dir;
                    BindTip(trash,L("删除项目","Delete project"),L("一并删除项目下的已导入资产和导出文件。","Also removes imported assets and exports in the project folder."),"bin");
                    index++;
                }
                if(index==0)
                {
                    Box(listing,0,0,w,135,"1D1D1D","rounded");
                    Icon(listing,"folders",w*.5f-15,23,30,Muted);
                    Label(listing,T(query==""?"无项目":"没有匹配的项目"),0,63,w,45,15,Muted,false,TextAnchor.MiddleCenter);
                }
                SetHeight(listing,index*65+10);
            }
            search.onValueChanged.AddListener(ListProjects);ListProjects(projectQuery);
        }
        void ConfirmProjectDeletion(string dir)
        {
            var project=store.Open(dir);
            var d=Dialog(L("删除项目","Delete project"),600,270);
            Label(d,project.title,24,65,552,32,17,White,true);
            Label(d,store.DirectoryOf(dir),24,99,552,40,13,Muted,false,TextAnchor.MiddleLeft,true);
            Label(d,L("将永久删除整个项目文件夹，包括已导入资产、导出文件及其中的其他文件。此操作不可撤销。确定要删除吗？",
                "Permanently delete this folder, including imported assets, exports and all other files in it? This cannot be undone."),
                24,142,552,57,15,White,false,TextAnchor.MiddleLeft,true);
            Btn(d,T("取消"),354,210,98,38,Dismiss);
            Btn(d,T("删除"),464,210,110,38,()=>{
                Dismiss();
                store.DeleteProject(dir,project.projectId,project.revisionId);
                Home();
            },"bin",Accent);
        }
        static void TweenInCard(RectTransform card,int index)
        {
            var alpha=card.gameObject.AddComponent<CanvasGroup>();alpha.alpha=0;
            Tween.Fade(alpha,1,.23f).Delay(Mathf.Clamp(index,0,7)*.03f);
        }
        void TemplateGuide(int i)
        {
            var d=Dialog(T("教学案例")+"    /    "+TypeName(i),690,415);
            Box(d,26,77,112,112,Field,"rounded");
            Icon(d,"node"+types[i],50,101,64,colors[i]);
            Label(d,Description(i),163,65,491,63,18,White,true,TextAnchor.MiddleLeft,true);
            Label(d,Guide(i),163,132,491,118,15,Muted,false,TextAnchor.UpperLeft,true);
            var story=TemplateStory(i,out _);
            var route=Box(d,26,252,638,75,Field,"rounded");
            Label(route,T("示例路线"),14,4,610,28,13,Muted,true);
            string example=i switch{
                1=>L("要发信号吗？   →   旧灯塔（对白变体）   →   结局","Send a signal?   →   Old lighthouse (variants)   →   Ending"),
                2 or 3=>L("旧灯塔   →   点灯吗？   →   靠岸 / 等待","Old lighthouse   →   Light the lamp?   →   Arrival / Wait"),
                _=>string.Join("   →   ",story.nodes.Where(n=>n.parent=="").OrderBy(n=>n.x).Take(5).Select(Title))};
            Label(route,example,14,31,610,34,15);
            Btn(d,T("取消"),339,349,109,42,Dismiss);
            Btn(d,T("创建案例副本"),459,349,205,42,()=>OpenTemplate(i),"play",Accent);
        }
        void OpenTemplate(int i)
        {
            var project=TemplateStory(i,out string focus);
            OpenProject(store.Create(project));Locate(N(focus));
        }
        StoryProject NewStory(string title)
        {
            return new StoryProject{projectId=ID(),title=title,entry="start",nodes={
                new Node{id="start",type="Entry",title=T("故事开始"),x=60,y=200,next="scene"},
                new Node{id="scene",title=T("第一幕"),x=382,y=200,next="end",steps={new Step{id=ID(),op="Say",text=T("从这里写下第一句对白。")}}},
                new Node{id="end",title=T("结局"),type="End",x=704,y=200,text=T("完")}}};
        }
        StoryProject TemplateStory(int i,out string focus)
        {
            var story=NewStory(T("模板")+" · "+TypeName(i));
            var entry=story.nodes[0];var scene=story.nodes[1];var end=story.nodes[2];
            scene.title=L("旧灯塔","Old lighthouse");scene.steps[0].text=L("雾里传来一声汽笛。","A ship sounds its horn in the fog.");
            end.text=L("航船顺利靠岸。","The ship reaches the pier.");
            focus=types[i] switch{"End"=>"end","Entry"=>"start",_=>"scene"};
            Node Add(string type,string title,int x,int y)
            {
                var v=new Node{id=ID(),type=type,title=title,x=x,y=y};story.nodes.Add(v);return v;
            }
            if(i==1)
            {
                var pilot=new Variable{id=ID(),type="string",name="name",stringDefault=L("小雨","Rain")};
                var distance=new Variable{id=ID(),type="float",name=L("距离","distance"),floatDefault=1.5f,floatMin=0};
                story.variables.AddRange(new[]{pilot,distance});
                var signal=Add("Choice",L("要发信号吗？","Send a signal?"),382,200);
                var lamp=new Option{id=ID(),text=L("点灯","Light the lamp"),target=scene.id};
                signal.options.Add(lamp);
                signal.options.Add(new Option{id=ID(),text=L("等待","Wait"),target=scene.id});
                entry.next=signal.id;scene.x=704;end.x=1026;
                scene.steps.Add(new Step{id=ID(),speaker=L("守塔人","Keeper"),
                    text=L("再等一会儿，{name}。","Wait a little longer, {name}."),
                    variants={
                        new DialogueVariant{id=ID(),nodeId=signal.id,optionId=lamp.id,
                            text=L("{name}，你看见灯光了吗？","{name}, can you see the light?")},
                        new DialogueVariant{id=ID(),condition=new Test{var=distance.id,op="lte",floatValue=2f},
                            text=L("船离这里只有 {距离} 海里了。","The ship is just {distance} nautical miles away.")}
                    }});
            }
            if(i==2||i==3)
            {
                var v=new Variable{id=ID(),name=L("燃料","Fuel"),@default=1,min=0,max=10};story.variables.Add(v);
                var fork=Add(types[i],L("点灯吗？","Light the lamp?"),704,172);focus=scene.next=fork.id;
                var dark=Add("End",L("等待","Wait"),1026,340);dark.text=L("船只在外海抛锚。","The ship waits offshore.");
                end.x=1026;end.y=95;end.title=L("靠岸","Arrival");
                var t=new Test{var=v.id,op="gte",value=1};
                if(i==2){
                    fork.options.Add(new Option{id=ID(),text=L("点灯","Light it"),condition=t,target=end.id,effects={new Effect{var=v.id,value=-1}}});
                    fork.options.Add(new Option{id=ID(),text=L("等待","Wait"),target=dark.id});fork.fallback=dark.id;
                }else{fork.test=t;fork.then=end.id;fork.@else=dark.id;}
            }
            if(types[i]=="Jump")
            {
                var n=Add(types[i],TypeName(i),382,200);
                focus=entry.next=n.id;scene.x=704;scene.y=104;n.next=scene.id;end.x=1026;end.y=345;
            }
            if(types[i]=="Subgraph")
            {
                var next=Add("Block",L("引航","Guidance"),704,200);end.x=1026;
                next.steps.Add(new Step{id=ID(),text=L("光束掠过水面。","Light sweeps over the water.")});
                scene.next=next.id;next.next=end.id;
                var sub=StoryGraph.Group(story,new List<string>{scene.id,next.id});sub.title=L("灯塔段落","Lighthouse");focus=sub.id;
                StoryGraph.SaveSubgraph(story,sub.id,sub.title);
            }
            return story;
        }
    }
    public sealed class LiftMotion : MonoBehaviour,UnityEngine.EventSystems.IPointerEnterHandler,UnityEngine.EventSystems.IPointerExitHandler
    {
        public RectTransform target;public Vector2 origin;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e)=>Tween.Move(target,origin+Vector2.up*5,.17f);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e)=>Tween.Move(target,origin,.2f);
    }
    public sealed class SearchMotion : MonoBehaviour,UnityEngine.EventSystems.ISelectHandler,UnityEngine.EventSystems.IDeselectHandler
    {
        public InputField field;public Image edge;
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e)=>Tween.Color(edge,new Color(.7f,.7f,.7f),.14f);
        public void OnDeselect(UnityEngine.EventSystems.BaseEventData e)=>Tween.Color(edge,new Color(.34f,.34f,.34f),.15f);
    }
}
