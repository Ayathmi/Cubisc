using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cubisc.Story;
using UnityEngine.InputSystem;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        RectTransform inspectorContent;
        string inspecting;
        string NewVar=>P.variables.FirstOrDefault(v=>StoryGraph.Visible(v,group))?.id??"";
        void Help()
        {
            KeyGuide(T("画布操作"),new (string,string)[]{
                ("Tab",T("添加节点")),
                (L("左键","LMB"),L("选择或移动节点，拖动空白处框选","Select or move nodes, drag the canvas to marquee select")),
                (L("中键","MMB"),L("拖动平移画布","Drag to pan the graph")),
                (L("右键","RMB"),L("单击添加节点，拖动切断连线","Click to add a node, drag to cut links")),
                (L("Ctrl+左键","Ctrl+LMB"),L("拖动切断连线","Drag to cut links")),
                ("Ctrl+G",T("封装为子图")),("Ctrl+Shift+G",T("解包")),
                ("Ctrl+C",L("复制选中节点及子图","Copy selected nodes and subgraphs")),
                ("Ctrl+V",L("粘贴到当前画布","Paste on the current canvas")),
                ("Ctrl+X",L("剪切选中节点及子图","Cut selected nodes and subgraphs")),
                ("Ctrl+D",L("复制选中并创建副本","Duplicate selection")),
                ("Delete",T("删除节点")),
                ("Ctrl+Z",L("撤销","Undo")),("Ctrl+Y",L("重做","Redo")),("Ctrl+S",T("保存")),
                ("F",L("适应画布","Fit graph")),("F5",T("预览")),("Esc",L("返回上层或关闭预览","Leave subgraph or close preview"))
            });
        }
        void Problems()
        {
            var errors=StoryGraph.Validate(P);
            foreach(var a in P.assets)if(!File.Exists(AssetPath(a.id)))errors.Add(T("缺失文件 ")+a.path);
            if(errors.Count==0){Notify(T("校验通过    ·    ")+P.nodes.Count+T(" 个节点，")+P.assets.Count+T(" 份素材"));return;}
            var d=Dialog(L($"校验发现 {errors.Count} 个问题",$"Validation found {errors.Count} issues"),780,530);
            var list=Scroll(d,22,64,736,436,out _);
            int i=0;
            foreach(var err in errors){
                var n=P.nodes.FirstOrDefault(x=>err.StartsWith(x.id+" ",StringComparison.Ordinal));
                var btn=Btn(list,"",0,57*i++,732,52,()=>{Dismiss();if(n!=null)Locate(n);});
                Label(btn,n==null?Diagnostic(err):Title(n)+"   ·   "+Diagnostic(err),12,0,705,51,14,Warn,false,TextAnchor.MiddleLeft,true);
            }
            SetHeight(list,i*57);
        }
        void EnterGroup(string id){group=id??"";CancelCable();SelectOnly("");RefreshGraph();Fit();}
        void Locate(Node n)
        {
            group=n.parent??"";SelectOnly(n.id);CancelCable();RefreshGraph();
            float z=Mathf.Clamp((WorkWidth-60)/890f,.78f,1f);
            MoveCamera(new Vector2((WorkWidth-CW*z)*.5f-n.x*z,viewH*.4f-n.y*z),z);
        }
        void Pack()
        {
            if(selected.Count<2){Notify(T("请在同一画布上选择两个或更多节点"));return;}
            var n=StoryGraph.Group(P,selected.ToList());SelectOnly(n.id);Commit();Fit();
        }
        void Ungroup()
        {
            var n=Focused;if(n?.type!="Subgraph")return;
            void Apply(){StoryGraph.Ungroup(P,n.id);SelectOnly("");Commit();Fit();}
            int locals=P.variables.Count(v=>v.ownerId==n.id);
            if(locals==0){Apply();return;}
            string scope=string.IsNullOrEmpty(n.parent)?L("全局变量","global variables"):L("上层子图的局部变量","variables in the parent subgraph");
            Confirm(T("解包"),L($"解包后，{locals} 个局部变量会转为{scope}。确定继续吗？",
                $"Ungrouping moves {locals} local variables to {scope}. Continue?"),Apply);
        }
        StoryGraph.GraphClipboard graphClipboard;
        void CopySelection()
        {
            if(selected.Count==0)return;
            graphClipboard=new StoryGraph.GraphClipboard(P,selected);
            Notify(L($"已复制 {selected.Count} 个节点",$"Copied {selected.Count} nodes"));
        }
        void CutSelection()
        {
            if(selected.Count==0)return;
            graphClipboard=new StoryGraph.GraphClipboard(P,selected,true);
            CancelCable();SelectOnly("");Commit();
            Notify(L($"已剪切 {graphClipboard.Count} 个节点",$"Cut {graphClipboard.Count} nodes"));
        }
        void PasteSelection()
        {
            if(graphClipboard==null){Notify(L("节点剪贴板为空","The node clipboard is empty"));return;}
            var center=new Vector2(WorkWidth,viewH)*.5f;
            if(Mouse.current!=null&&RectTransformUtility.ScreenPointToLocalPointInRectangle(
                viewport,Mouse.current.position.ReadValue(),null,out var mouse)
                &&mouse.x>=0&&mouse.x<WorkWidth&&-mouse.y>=48&&-mouse.y<viewH-60)
                center=new Vector2(mouse.x,-mouse.y);
            PasteAt(graphClipboard,(center-pan)/zoom-new Vector2(CW/2,65));
        }
        void Duplicate()
        {
            if(selected.Count==0)return;
            var copy=new StoryGraph.GraphClipboard(P,selected);
            PasteAt(copy,new Vector2(copy.X+40,copy.Y+170));
        }
        void PasteAt(StoryGraph.GraphClipboard copy,Vector2 point)
        {
            while(P.nodes.Any(n=>(n.parent??"")==group&&Math.Abs(n.x-point.x)<20&&Math.Abs(n.y-point.y)<20))
                point+=new Vector2(40,36);
            var roots=copy.Paste(P,group,point.x,point.y);
            CancelCable();SelectOnly(roots[0].id);
            foreach(var rootNode in roots)selected.Add(rootNode.id);
            Commit();
            int index=0;
            foreach(var node in roots)if(cards.TryGetValue(node.id,out var card))TweenInCard(card,index++);
            var corner=pan+point*zoom;
            if(corner.x<0||corner.x+CW*zoom>WorkWidth||corner.y<50||corner.y>viewH-140)
            {
                MoveCamera(new Vector2(WorkWidth*.5f-CW*zoom/2,viewH*.4f)-point*zoom,zoom);
            }
        }
        void DeleteSelection()
        {
            if(selected.Count==0)return;
            var removing=new HashSet<string>(selected);
            foreach(var n in P.nodes)
                if(Proxy(n.id) is Node outer&&selected.Contains(outer.id))removing.Add(n.id);
            if(removing.Contains(P.entry)){Notify(L("请保留主入口节点","Keep the main entry node"));return;}
            int locals=P.variables.Count(v=>removing.Contains(v.ownerId));
            string detail=locals==0?"":L($"包括 {locals} 个局部变量。",$" Includes {locals} local variables.");
            Confirm(T("移除所选节点"),L($"将移除 {removing.Count} 个节点以及相关的连线。{detail}可以使用撤销恢复。",$"Remove {removing.Count} nodes and their connections?{detail} This can be undone."),()=>{
                P.nodes.RemoveAll(n=>removing.Contains(n.id));
                P.variables.RemoveAll(v=>removing.Contains(v.ownerId));
                foreach(var n in P.nodes)foreach(var e in StoryGraph.Edges(n).ToList())if(removing.Contains(e.Target))Link(n,e.Port,"");
                SelectOnly("");Commit();
            });
        }
        void NodeMenu(Node n)
        {
            var cmds=new List<(string,Action)>{(T("从此节点预览"),()=>Preview(n.id)),(T("重命名"),()=>Ask(T("节点名称"),n.title,v=>{n.title=v;Commit();}))};
            if(n.type=="Subgraph")
            {
                cmds.Add((T("进入子图"),()=>EnterGroup(n.id)));
                cmds.Add((L("存为子图资产","Save as subgraph asset"),()=>SaveAsSubgraphAsset(n)));
                if(!string.IsNullOrEmpty(n.prefabId))cmds.Add((L("新建实例","New instance"),()=>NewInstance(n)));
                cmds.Add((T("解包"),Ungroup));
            }
            cmds.Add((L("复制    Ctrl+C","Copy    Ctrl+C"),CopySelection));
            if(graphClipboard!=null)cmds.Add((L("粘贴    Ctrl+V","Paste    Ctrl+V"),PasteSelection));
            cmds.Add((L("创建副本    Ctrl+D","Duplicate    Ctrl+D"),Duplicate));
            if(!selected.Contains(P.entry))
            {
                cmds.Add((L("剪切    Ctrl+X","Cut    Ctrl+X"),CutSelection));
                cmds.Add((T("删除节点"),DeleteSelection));
            }
            Menu(Title(n),cmds);
        }
        void AddNode(int index,Vector2? where,StoryEdge? source=null,string input=null)
        {
            Vector2 position=where??((new Vector2(WorkWidth,viewH)/2-pan)/zoom-new Vector2(118,70));
            if(input!=null)position.x-=CW;
            while(P.nodes.Any(a=>a.parent==group&&Math.Abs(a.x-position.x)<20&&Math.Abs(a.y-position.y)<20))position+=new Vector2(42,36);
            var n=new Node{id=ID(),parent=group,type=types[index],title=TypeName(index),x=position.x,y=position.y};
            if(n.type=="Block")n.steps.Add(new Step{id=ID(),text=T("新对白")});
            if(n.type=="If")SetOperand(n.test,NewVar);
            if(n.type=="End")n.text=T("完");
            if(n.type=="Choice")for(int j=1;j<=2;j++)n.options.Add(new Option{id=ID(),text=T("选项 ")+j});
            P.nodes.Add(n);
            if(source.HasValue)Link(N(source.Value.Source),source.Value.Port,n.id);
            if(input!=null){var first=StoryGraph.Edges(n).First();Link(n,first.Port,input);}
            SelectOnly(n.id);Commit();
            var pt=pan+new Vector2(n.x,n.y)*zoom;
            if(pt.x<0||pt.x+CW*zoom>WorkWidth||pt.y<55||pt.y>viewH-160)Locate(n);
            if(cards.TryGetValue(n.id,out var card))TweenInCard(card,0);
        }
        void LeftPanel()
        {
            Clear(sidebar);
            string heading=section switch{"assets"=>T("资产库"),"vars"=>T("剧情变量"),"boards"=>T("分镜库"),"audio"=>T("声音设置"),"skin"=>L("游戏界面","Game UI"),"release"=>L("发行设置","Release"),_=>T("剧情大纲")};
            Label(sidebar,T(heading),16,12,198,42,19,White,true);
            if(section=="graph")
            {
                Btn(sidebar,"",218,14,34,34,()=>AddMenu(),"add");
                Outline();return;
            }
            if(section=="release"){ReleasePanel();return;}
            releaseList=null;
            var p=Scroll(sidebar,4,64,260,viewH-73,out _);
            if(section=="assets")AssetLibrary(p);
            else if(section=="vars")Variables(p);
            else if(section=="boards")Boards(p);
            else if(section=="skin")SkinPanel(p);
            else VolumePanel(p);
        }
        void Number(Transform p,int number,float x,float y,float width,Action<int> set)
        {
            var f=Edit(p,number.ToString(),x,y,width,36,s=>{if(!int.TryParse(s,out int v))throw new Exception(T("需要整数"));set(v);Commit(false);DrawGraph();});
            f.contentType=InputField.ContentType.IntegerNumber;
        }
        void Pick(string title,IEnumerable<string> keys,Action<string> apply,Func<string,string> caption=null)
        {
            var entries=keys.Select(k=>(caption?.Invoke(k)??k,(Action)(()=>{apply(k);Commit();}))).ToList();
            if(entries.Count==0){Notify(T("列表为空，请先在左侧创建对应内容"));return;}
            Menu(title,entries);
        }
        void Target(Node n,string port,string target)
        {
            var entries=new List<(string,Action)>{(T("断开连接"),()=>{Link(n,port,"");Commit();})};
            foreach(var dst in P.nodes.Where(a=>a.type!="Subgraph"&&a.type!="Entry"))
            {
                string prefix=dst.parent==""?"":Title(N(dst.parent))+" / ";
                entries.Add((prefix+Title(dst)+"   ·   "+dst.id,()=>{Link(n,port,dst.id);Commit();}));
            }
            Menu(T("目标节点"),entries);
        }
        void Inspector()
        {
            bool same=inspecting==current;
            float offset=inspectorContent&&same?inspectorContent.anchoredPosition.y:0;
            Clear(detail);inspecting=current;
            Node n=Focused;
            detail.gameObject.SetActive(n!=null&&!inspectorHidden);
            if(n==null||inspectorHidden)return;
            InspectorHeader(n);
            if(!same)Appear(detail,9);
            float body=detail.sizeDelta.y-68;
            var list=inspectorContent=Scroll(detail,11,58,350,body,out _);
            float y=0;
            void Cap(string text){Label(list,text,10,y,324,32,13,Muted,true);y+=37;}
            void Val(string key,string value,Action act){
                Label(list,T(key),10,y,96,36,14,Muted);
                Btn(list,value,108,y,228,36,act);y+=43;
            }
            void Txt(string val,string label,Action<string> action,bool multi=false)
            {
                float h=multi?88:38;
                Edit(list,val,9,y,329,h,s=>{action(s);Commit(false);DrawGraph();},label,multi);y+=h+8;
            }
            void SectionRow(string title,Action remove,Action up=null,Action run=null)
            {
                y+=10;Box(list,10,y,325,1,Line);y+=9;
                Label(list,title,10,y,194,35,15,White,true);
                if(run!=null)Btn(list,"",208,y,36,33,run,"play");
                if(up!=null)Btn(list,T("上移"),248,y,51,33,up);
                Btn(list,"",303,y,34,33,remove,"bin");y+=42;
            }
            Cap(T("节点信息"));
            if(n.type=="End"||n.type=="Choice"){StoryField(list,n.title,T("节点名称"),9,y,329,38,s=>n.title=s);y+=46;}
            else Txt(n.title,T("节点名称"),s=>n.title=s);
            if(selected.Count>1){Btn(list,T("封装选择    Ctrl + G"),10,y,325,40,Pack,"group",Accent);y+=48;}
            var incoming=ports.SelectMany(pair=>pair.Value.Where(e=>Proxy(e.Target)==n).Select(edge=>N(pair.Key))).Distinct().ToList();
            if(n.type=="Choice")
            {
                Label(list,L("选项标题","Choice title"),10,y,94,36,14,Muted);
                void Mode(string key,string caption,int index,int width)
                {
                    bool on=n.choiceTitleMode==key;
                    var b=Btn(list,caption,index,y,width,36,()=>{n.choiceTitleMode=key;Commit();},
                        null,on?"464646":Tile,on?Teal:White,13);
                    b.name="ChoiceTitle."+key;
                }
                Mode("Inherit",L("跟随全局","Default"),106,92);
                Mode("Show",L("显示","Show"),203,64);
                Mode("Hide",L("隐藏","Hide"),272,64);
                y+=43;
            }
            if(n.type!="Entry")
            {
                if(incoming.Count==0)Cap(L("入口    /    无上游节点","Input    /    No upstream node"));
                foreach(var up in incoming)Val(T("入口"),Title(up),()=>Locate(up));
            }
            if(n.type=="Subgraph")
            {
                Btn(list,T("进入子图"),9,y,160,38,()=>EnterGroup(n.id),"graph");
                Btn(list,T("解包"),176,y,159,38,Ungroup,"group");y+=52;
                int i=0;
                foreach(var target in inputs[n.id])Val(T("输入")+" "+(++i),T("定位入口"),()=>Locate(N(target)));
            }
            int oi=0;
            foreach(var edge in ports[n.id])
            {
                string label=n.type=="Subgraph"?T("输出")+" "+(++oi):PortName(n,edge.Port);
                Val(label,Title(Proxy(edge.Target)??N(edge.Target)),()=>Target(N(edge.Source),edge.Port,edge.Target));
            }
            if(n.type=="Choice"&&!n.exposeFallback&&string.IsNullOrEmpty(n.fallback))Val(T("保底出口"),T("未连接"),()=>Target(n,"fallback",n.fallback));
            if(n.type=="End")Cap(T("出口    /    结束"));
            y+=7;Box(list,9,y,325,1,Line);y+=12;Cap(n.type=="Subgraph"?L("子图资产","Subgraph asset"):T("指令列表"));
            switch(n.type)
            {
                case "Subgraph":SubgraphInspector(n,list,ref y);break;
                case "End":
                    Cap(T("结局文字"));
                    StoryField(list,n.text,T("结局"),9,y,329,88,t=>{n.text=t;n.textId="";},true);
                    y+=96;break;
                case "Choice":
                    foreach(var opt in n.options)
                    {
                        var j=n.options.IndexOf(opt);
                        SectionRow(T("选项 ")+(j+1),()=>{n.options.Remove(opt);Commit();},j==0?null:(Action)(()=>{n.options.RemoveAt(j);n.options.Insert(j-1,opt);Commit();}));
                        StoryField(list,opt.text,T("选项文字"),9,y,329,38,s=>{opt.text=s;opt.textId="";});y+=46;
                        Val(T("去向"),Title(N(opt.target)),()=>Target(n,opt.id,opt.target));
                        y=ConditionFields(list,opt.condition??=new Test(),9,y,327,T("显示条件"),T("始终显示"));
                        foreach(var effect in opt.effects)
                        {
                            string add=VarType(effect.var)=="string"?L("追加","Append"):"+ / −";
                            Btn(list,VariableLabel(effect.var),9,y,200,36,()=>PickVariable(T("变更变量"),effect.var,k=>SetOperand(effect,k)));
                            Btn(list,effect.op=="Add"?add:T("赋值"),214,y,78,36,()=>{effect.op=effect.op=="Add"?"Set":"Add";Commit();});
                            Btn(list,"",298,y,36,36,()=>{opt.effects.Remove(effect);Commit();},"close");y+=42;
                            OperandField(list,effect,9,y,325);y+=46;
                        }
                        Btn(list,T("选择后修改变量"),9,y,325,35,()=>PickVariable(T("修改变量"),"",k=>opt.effects.Add(new Effect{var=k,op=VarType(k)=="string"?"Set":"Add",value=VarType(k)=="int"?1:0,floatValue=VarType(k)=="float"?1:0})),"add");y+=43;
                    }
                    Btn(list,T("添加选项"),9,y,325,40,()=>{n.options.Add(new Option{id=ID(),text=T("新选项")});Commit();},"add",Accent);
                    y+=54;break;
                case "If":y=ConditionFields(list,n.test??=new Test(),9,y,327,T("比较变量"));break;
                case "Block":
                    y=CommandList(n,list,y);
                    Btn(list,T("添加步骤"),10,y,155,38,()=>AddStep(n),"add",Tile);
                    Btn(list,T("粘贴多行"),173,y,161,38,()=>Ask(T("逐行粘贴对白"),"",s=>{
                        foreach(var line in s.Replace("\r","").Split('\n').Where(x=>!string.IsNullOrWhiteSpace(x)))
                        {
                            var idx=line.IndexOf('：');if(idx<0)idx=line.IndexOf(':');
                            n.steps.Add(new Step{id=ID(),speaker=idx>0?line.Substring(0,idx):"",text=idx>0?line.Substring(idx+1):line});
                        }
                        Commit();
                    },T("每行一句。可使用「角色名：对白」格式。"),true),"copy");y+=52;
                    break;
                default:Cap(Description(TypeIdx(n)));break;
            }
            if(commandOffset>=0){offset=commandOffset;commandOffset=-1;}
            SetHeight(list,y+45);list.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,list.sizeDelta.y-body));
        }
        static readonly string[] Lanes={"SFX","Music","UI"},Waits={"Accepted","Started","Ended"};
        static string Kind(string op)=>op=="ShowCG"?"image":op=="PlayAudio"?"audio":"video";
        string MediaName(string id)=>Path.GetFileName(P.assets.Find(m=>m.id==id)?.path??T("选择资产"));
        void PickMedia(string kind,Action<string> then)=>Pick(T("选择资产"),P.assets.Where(a=>a.kind==kind).Select(a=>a.id),then,MediaName);
    }
}
