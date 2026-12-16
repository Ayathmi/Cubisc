using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cubisc.Story;
using Newtonsoft.Json;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        RectTransform inspectorContent;
        string inspecting;
        string NewVar=>P.variables.FirstOrDefault()?.id??"";
        void Help()
        {
            KeyGuide(T("画布操作"),new (string,string)[]{
                ("Tab",T("添加节点")),
                (L("左键","LMB"),L("选择或移动节点，拖动空白处框选","Select or move nodes, drag the canvas to marquee select")),
                (L("中键","MMB"),L("拖动平移画布","Drag to pan the graph")),
                (L("右键","RMB"),L("单击添加节点，拖动切断连线","Click to add a node, drag to cut links")),
                (L("Ctrl+左键","Ctrl+LMB"),L("拖动切断连线","Drag to cut links")),
                ("Ctrl+G",T("封装为子图")),("Ctrl+Shift+G",T("解包")),
                ("Ctrl+D",T("复制节点")),("Delete",T("删除节点")),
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
            group=n.parent??"";SelectOnly(n.id);wiring=null;
            zoom=Mathf.Clamp((WorkWidth-60)/890f,.78f,1f);
            pan=new Vector2((WorkWidth-CW*zoom)*.5f-n.x*zoom,viewH*.4f-n.y*zoom);RefreshGraph();
        }
        void Pack()
        {
            if(selected.Count<2){Notify(T("请在同一画布上选择两个或更多节点"));return;}
            var n=StoryGraph.Group(P,selected.ToList());SelectOnly(n.id);Commit();Fit();
        }
        void Ungroup()
        {
            var n=Focused;if(n?.type!="Subgraph")return;
            StoryGraph.Ungroup(P,n.id);SelectOnly("");Commit();Fit();
        }
        void Duplicate()
        {
            var n=Focused;if(n==null||n.type=="Entry"){Notify(T("请选择一个普通剧情节点"));return;}
            if(n.type=="Subgraph")
            {
                if(string.IsNullOrEmpty(n.prefabId))SaveAsSubgraphAsset(n,true);
                else AddSubgraphInstance(P.subgraphs.First(a=>a.id==n.prefabId),new Vector2(n.x+40,n.y+196));
                return;
            }
            var clone=JsonConvert.DeserializeObject<Node>(JsonConvert.SerializeObject(n));
            var commandMap=clone.steps.ToDictionary(t=>t.id,t=>ID());
            foreach(var s in clone.steps)
            {
                s.id=commandMap[s.id];s.textId="";
                if(!string.IsNullOrEmpty(s.commandId))s.commandId=commandMap[s.commandId];
            }
            clone.id=ID();clone.x+=40;clone.y+=170;clone.title+=T(" 副本");clone.textId="";
            foreach(var o in clone.options){o.id=ID();o.textId="";}
            P.nodes.Add(clone);SelectOnly(clone.id);Commit();
        }
        void DeleteSelection()
        {
            if(selected.Count==0)return;
            var removing=new HashSet<string>(selected);
            foreach(var n in P.nodes)
                if(Proxy(n.id) is Node outer&&selected.Contains(outer.id))removing.Add(n.id);
            if(removing.Contains(P.entry)){Notify(L("请保留主入口节点","Keep the main entry node"));return;}
            Confirm(T("移除所选节点"),L($"将移除 {removing.Count} 个节点以及相关的连线。可以使用撤销恢复。",$"Remove {removing.Count} nodes and their connections? This can be undone."),()=>{
                P.nodes.RemoveAll(n=>removing.Contains(n.id));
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
                if(!string.IsNullOrEmpty(n.prefabId))cmds.Add((L("新建实例","New instance"),Duplicate));
                cmds.Add((T("解包"),Ungroup));
                cmds.Add((T("删除节点"),DeleteSelection));
            }
            else if(n.id!=P.entry){cmds.Add((T("复制节点"),Duplicate));cmds.Add((T("删除节点"),DeleteSelection));}
            Menu(Title(n),cmds);
        }
        void AddNode(int index,Vector2? where,StoryEdge? source=null,string input=null)
        {
            Vector2 position=where??((new Vector2(WorkWidth,viewH)/2-pan)/zoom-new Vector2(118,70));
            if(input!=null)position.x-=CW;
            while(P.nodes.Any(a=>a.parent==group&&Math.Abs(a.x-position.x)<20&&Math.Abs(a.y-position.y)<20))position+=new Vector2(42,36);
            var n=new Node{id=ID(),parent=group,type=types[index],title=TypeName(index),x=position.x,y=position.y};
            if(n.type=="Block")n.steps.Add(new Step{id=ID(),text=T("新对白")});
            if(n.type=="If")n.test.var=NewVar;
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
            string heading=section switch{"assets"=>T("资产库"),"vars"=>T("剧情变量"),"boards"=>T("分镜库"),"audio"=>T("声音设置"),"skin"=>L("游戏界面","Game UI"),_=>T("剧情大纲")};
            Label(sidebar,T(heading),16,12,198,42,19,White,true);
            if(section=="graph")
            {
                Btn(sidebar,"",218,14,34,34,()=>AddMenu(),"add");
                Outline();return;
            }
            var p=Scroll(sidebar,4,64,260,viewH-73,out _);
            if(section=="assets")AssetLibrary(p);
            else if(section=="vars")Variables(p);
            else if(section=="boards")Boards(p);
            else if(section=="skin")SkinPanel(p);
            else VolumePanel(p);
        }
        void Variables(RectTransform p)
        {
            string CheckName(string name,Variable except=null)
            {
                string text=name.Trim();
                if(text.Length==0||P.variables.Any(v=>v!=except&&string.Equals(v.DisplayName,text,StringComparison.OrdinalIgnoreCase)))
                    throw new Exception(T("变量名为空或重复"));
                return text;
            }
            Btn(p,T("新建变量"),9,0,241,40,()=>Ask(T("新建变量"),"",s=>{
                P.variables.Add(new Variable{id=ID(),name=CheckName(s)});Commit();
            },T("例如 信任度")),"add",Accent);
            int i=0;
            foreach(var v in P.variables)
            {
                var r=Box(p,9,58+i++*133,241,123,Tile,"rounded");
                Label(r,v.DisplayName,12,5,145,33,15,White,true);
                Btn(r,"",162,6,30,29,()=>Ask(T("重命名变量"),v.DisplayName,x=>{v.name=CheckName(x,v);Commit();},L("只修改显示名称，现有引用和存档不变。","Only the display name changes. References and saves stay intact.")),"pencil",Panel);
                Btn(r,"",202,6,28,28,()=>ConfirmRemoval("变量",v.DisplayName,ReferencesFor("var",v.id),()=>{P.variables.Remove(v);Commit();}),"bin",Panel);
                int j=0;
                void Num(string key,int value,Action<int> apply){
                    float left=9+75*j++;Label(r,T(key),left,39,70,28,12,Muted);
                    Number(r,value,left,69,69,apply);
                }
                Num(T("最小值"),v.min,x=>v.min=x);Num(T("初始值"),v.@default,x=>v.@default=x);Num(T("最大值"),v.max,x=>v.max=x);
            }
            if(i==0)EmptyPanel(p,110,"variable",L("无变量","No variables"));
            SetHeight(p,i*133+75);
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
            foreach(var dst in P.nodes.Where(a=>a.type!="Subgraph"))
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
            void TestUI(Test t,bool optional)
            {
                Val(optional?T("显示条件"):T("比较变量"),string.IsNullOrEmpty(t.var)?optional?T("始终显示"):T("选择变量"):VarName(t.var),()=>{
                    var keys=P.variables.Select(v=>v.id);
                    Pick(T("条件变量"),optional?new[]{""}.Concat(keys):keys,s=>t.var=s,k=>k==""?T("始终显示"):VarName(k));
                });
                if(!string.IsNullOrEmpty(t.var))
                {
                    string[] ops={"gte","gt","lte","lt","eq","ne"};
                    Btn(list,CompareName(t.op),10,y,147,36,()=>Pick(T("比较方式"),ops,s=>t.op=s,CompareName));
                    Number(list,t.value,168,y,168,i=>t.value=i);y+=44;
                }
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
            Txt(n.title,T("节点名称"),s=>n.title=s);
            if(selected.Count>1){Btn(list,T("封装选择    Ctrl + G"),10,y,325,40,Pack,"group",Accent);y+=48;}
            var incoming=ports.SelectMany(pair=>pair.Value.Where(e=>Proxy(e.Target)==n).Select(edge=>N(pair.Key))).Distinct().ToList();
            if(incoming.Count==0)Cap(L("入口    /    无上游节点","Input    /    No upstream node"));
            foreach(var up in incoming)Val(T("入口"),Title(up),()=>Locate(up));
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
                case "End":Cap(T("结局文字"));Txt(n.text,T("结局"),t=>{n.text=t;n.textId="";},true);break;
                case "Choice":
                    foreach(var opt in n.options)
                    {
                        var j=n.options.IndexOf(opt);
                        SectionRow(T("选项 ")+(j+1),()=>{n.options.Remove(opt);Commit();},j==0?null:(Action)(()=>{n.options.RemoveAt(j);n.options.Insert(j-1,opt);Commit();}));
                        Txt(opt.text,T("选项文字"),s=>{opt.text=s;opt.textId="";});
                        Val(T("去向"),Title(N(opt.target)),()=>Target(n,opt.id,opt.target));
                        TestUI(opt.condition??=new Test(),true);
                        foreach(var effect in opt.effects)
                        {
                            Btn(list,VarName(effect.var),9,y,130,36,()=>Pick(T("变更变量"),P.variables.Select(v=>v.id),k=>effect.var=k,VarName));
                            Btn(list,effect.op=="Add"?"+ / −":T("赋值"),144,y,60,36,()=>{effect.op=effect.op=="Add"?"Set":"Add";Commit();});
                            Number(list,effect.value,210,y,82,v=>effect.value=v);
                            Btn(list,"",298,y,36,36,()=>{opt.effects.Remove(effect);Commit();},"close");y+=43;
                        }
                        Btn(list,T("选择后修改变量"),9,y,325,35,()=>Pick(T("修改变量"),P.variables.Select(v=>v.id),k=>opt.effects.Add(new Effect{var=k,value=1}),VarName),"add");y+=43;
                    }
                    Btn(list,T("添加选项"),9,y,325,40,()=>{n.options.Add(new Option{id=ID(),text=T("新选项")});Commit();},"add",Accent);
                    y+=54;break;
                case "If":TestUI(n.test??=new Test(),false);break;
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
