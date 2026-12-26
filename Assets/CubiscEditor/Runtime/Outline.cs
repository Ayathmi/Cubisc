using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;
using Node=Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        string VarName(string id)=>P.variables.Find(v=>v.id==id)?.DisplayName??(string.IsNullOrEmpty(id)?T("选择变量"):T("已删除变量"));
        static string CompareName(string op)=>op switch{
            "gte" or "ge" or ">=" or "≥"=>L("大于或等于","At least"),"gt" or ">"=>L("大于","Greater than"),
            "lte" or "le" or "<=" or "≤"=>L("小于或等于","At most"),"lt" or "<"=>L("小于","Less than"),
            "eq" or "=" or "=="=>L("等于","Equal to"),"ne" or "neq" or "!=" or "≠"=>L("不等于","Not equal to"),_=>T("比较方式")};
        string Condition(Test t)=>t==null||string.IsNullOrEmpty(t.var)?T("未配置条件"):
            VarName(t.var)+" "+CompareName(t.op)+" "+OperandText(t);
        string NodeSummary(Node node)
        {
            switch(node.type)
            {
                case "Block":
                    var say=node.steps.FirstOrDefault(s=>s.op=="Say");
                    if(say!=null)return (string.IsNullOrEmpty(say.speaker)?"":say.speaker+" · ")+SpeechCaption(say.text);
                    if(node.steps.Count==0)return T("暂无指令");
                    var s=node.steps[0];
                    if(s.op=="SetScene")return ImageCaption(s.assetId,L("清除背景","Clear background"));
                    if(s.op=="SetCast")return s.cast?.Count>0?string.Join(" · ",s.cast.Select(a=>a.name)):L("清除立绘","Clear portraits");
                    return StepName(s.op)+"  "+(s.op=="Add"||s.op=="Set"?VarName(s.var)+" "+OperandText(s):s.op=="PlayStoryboard"?P.boards.Find(b=>b.id==s.boardId)?.DisplayName:s.op=="Group"?s.commandName:"");
                case "Choice":return string.Join(" / ",node.options.Select(o=>o.text+(string.IsNullOrEmpty(o.condition?.var)?"":" · "+Condition(o.condition))));
                case "If":return Condition(node.test);
                case "Subgraph":return inputs.TryGetValue(node.id,out var ins)?
                    L($"双击进入    ·    {ins.Count} 入    {ports[node.id].Count} 出",$"Open    ·    {ins.Count} in    {ports[node.id].Count} out"):T("双击进入");
                case "End":return SpeechCaption(node.text);
                default:return "→  "+Title(N(node.next));
            }
        }
        void Outline()
        {
            var search=SearchBox(sidebar,filter,"搜索节点或台词",12,62,242,39);
            Btn(sidebar,T("节点列表"),12,112,118,35,()=>{branchView=false;LeftPanel();},"graph",branchView?Tile:Accent);
            Btn(sidebar,T("分支路线"),136,112,118,35,()=>{branchView=true;LeftPanel();},"route",branchView?Accent:Tile);
            var list=Scroll(sidebar,8,159,250,viewH-175,out _);
            void ShowList(string term)
            {
                filter=term;Clear(list);list.anchoredPosition=Vector2.zero;
                bool Has(string value)=>value?.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
                bool Match(Node n)=>string.IsNullOrWhiteSpace(term)||Has(Title(n))||Has(NodeSummary(n))||
                    n.steps.Any(x=>Has(x.speaker)||Has(x.text)||x.variants.Any(rule=>Has(rule.text)||Has(Condition(rule.condition))));
                if(branchView){Route(list,Match);return;}
                int i=0;
                foreach(var n in P.nodes)
                {
                    if(!Match(n)||(string.IsNullOrWhiteSpace(term)&&(n.parent??"")!=group))continue;
                    int idx=TypeIdx(n);
                    var r=Btn(list,"",0,i++*67,248,62,()=>Locate(n),null,selected.Contains(n.id)?"444444":"292929");
                    Icon(r,icons[idx],11,13,17,colors[idx]);
                    Label(r,Title(n),37,5,199,29,15,White,true);
                    Label(r,NodeSummary(n),37,32,198,24,13,Muted);
                }
                if(i==0)EmptyPanel(list,65,"graph",L("无节点","No nodes"));
                SetHeight(list,i*67+5);
            }
            search.onValueChanged.AddListener(ShowList);ShowList(filter);
        }
        // Iterative traversal visits each node once. Merge points and cycles become jump rows.
        void Route(RectTransform list,Func<Node,bool> matches)
        {
            var seen=new HashSet<string>();var incoming=new HashSet<string>();
            foreach(var set in ports.Values)foreach(var edge in set)
            {
                var target=Proxy(edge.Target);if(target!=null)incoming.Add(target.id);
            }
            var q=new Stack<(Node node,int depth,string via,int previous)>();
            int y=4;
            foreach(var rootNode in cards.Keys.Select(N).OrderBy(n=>n.id==P.entry?0:incoming.Contains(n.id)?2:1))
            {
                if(seen.Contains(rootNode.id))continue;
                q.Push((rootNode,0,"",-1));
                while(q.Count>0)
                {
                    var (n,depth,via,previous)=q.Pop();
                    bool merge=!seen.Add(n.id);
                    float x=Mathf.Min(depth,5)*15+15;
                    int height=merge?33:56;
                    bool dim=!matches(n);
                    if(previous>=0)
                    {
                        float stem=via.Length==0?x:x-15;
                        Box(list,stem,previous,2,y+17-previous,"5B5B5B");
                        if(via.Length!=0)Box(list,stem,y+16,15,2,"5B5B5B");
                    }
                    Box(list,x-4,y+12,10,10,dim?Line:colors[TypeIdx(n)],"pill");
                    var row=Btn(list,"",x+12,y,230-x,height,()=>Locate(n),null,selected.Contains(n.id)?"454545":"292929");
                    Label(row,(merge?"↪  ":"")+Title(n),9,0,211-x,32,14,dim?"858585":White,true);
                    if(!merge)Label(row,via.Length>0?via:NodeSummary(n),9,28,211-x,24,12,dim?"777777":Muted);
                    int start=y+17;y+=height+9;
                    if(merge)continue;
                    var outs=ports[n.id];
                    for(int j=outs.Count-1;j>=0;j--)
                    {
                        var e=outs[j];Node to=Proxy(e.Target);if(to==null)continue;
                        bool branch=outs.Count>1;
                        string caption=n.type=="Subgraph"?T("输出")+" "+(j+1):PortName(n,e.Port);
                        q.Push((to,depth+(branch?1:0),branch?caption:"",start));
                    }
                }
            }
            if(y==4)EmptyPanel(list,65,"route",L("无路线","No routes"));
            SetHeight(list,y+7);
        }
        List<string> ReferencesFor(string kind,string id)
        {
            var refs=new List<string>();
            var declaration=kind=="var"?P.variables.Find(v=>v.id==id):null;
            void Scan(List<Node> nodes,string prefix)
            {
            foreach(var n in nodes)
            {
                // Names can be reused in other subgraphs. IDs still report an invalid cross-scope link.
                bool Uses(string text)=>declaration!=null&&
                    (string.IsNullOrEmpty(declaration.ownerId)||nodes==P.nodes&&declaration.ownerId==n.parent)&&
                    StoryText.Contains(text,declaration.DisplayName);
                string path=Title(n);
                var parent=n.parent;
                for(int depth=0;!string.IsNullOrEmpty(parent)&&depth<nodes.Count;depth++)
                {
                    var p=nodes==P.nodes?N(parent):nodes.Find(candidate=>candidate.id==parent);
                    if(p==null)break;
                    path=Title(p)+" / "+path;parent=p.parent;
                }
                path=prefix+path;
                if((n.type=="End"||n.type=="Choice")&&Uses(n.title))refs.Add(path+" · "+T("节点名称"));
                if(n.type=="End"&&Uses(n.text))refs.Add(path+" · "+T("结局文字"));
                if(kind=="var"&&n.type=="If"&&n.test?.var==id)refs.Add(path+" · "+T("条件分支"));
                foreach(var o in n.options)
                {
                    if(kind!="var")continue;
                    if(Uses(o.text))refs.Add(path+" / "+o.text+" · "+T("选项文字"));
                    if(o.condition?.var==id)refs.Add(path+" / "+o.text+" · "+T("显示条件"));
                    if(o.effects.Any(e=>e.var==id))refs.Add(path+" / "+o.text+" · "+T("修改变量"));
                }
                int i=0;
                foreach(var s in n.steps)
                {
                    i++;
                    if(kind=="var"&&s.var==id&&(s.op=="Add"||s.op=="Set")||kind=="board"&&s.boardId==id||kind=="asset"&&s.assetId==id)
                        refs.Add(path+"   /   "+(string.IsNullOrWhiteSpace(s.commandId)?"":n.steps.Find(h=>h.id==s.commandId)?.commandName+" · ")+i+"  "+StepName(s.op));
                    if(kind=="var"&&s.op=="Say")
                    {
                        var location=path+" / "+i+"  "+StepName(s.op);
                        if(Uses(s.speaker)||Uses(s.text))refs.Add(location);
                        int index=0;
                        foreach(var rule in s.variants)
                        {
                            index++;
                            string item=location+L(" / 变体 "," / Variant ")+index;
                            if(rule.condition?.var==id)refs.Add(item+" · "+T("条件变量"));
                            if(Uses(rule.text))refs.Add(item+" · "+L("台词","Text"));
                        }
                    }
                    if(kind=="asset"&&s.op=="SetCast"&&s.cast!=null)
                        foreach(var actor in s.cast)
                            if(actor.assetId==id)refs.Add(path+" / "+i+"  "+StepName(s.op)+" · "+actor.name);
                }
            }
            }
            Scan(P.nodes,"");
            foreach(var asset in P.subgraphs)Scan(asset.nodes,L("子图资产 / ","Subgraph asset / ")+asset.name+" / ");
            if(kind=="asset"&&P.ui!=null)
            {
                var prefix=L("游戏界面 / ","Game UI / ");
                if(P.ui.dialogAssetId==id)refs.Add(prefix+L("对话框","Dialogue box"));
                if(P.ui.optionAssetId==id)refs.Add(prefix+L("选项","Choice"));
                if(P.ui.optionHoverAssetId==id)refs.Add(prefix+L("选项悬停","Choice hover"));
            }
            if(kind=="asset" && P.release is ReleaseInfo release)
            {
                var prefix=L("发行 / ","Release / ");
                if(release.coverAssetId==id)refs.Add(prefix+L("封面","Cover"));
                if(release.iconAssetId==id)refs.Add(prefix+L("图标","Icon"));
                if(release.backgroundAssetId==id)refs.Add(prefix+L("主菜单背景","Menu background"));
                if(release.logoAssetId==id)refs.Add(prefix+L("主菜单标志","Menu logo"));
                if(release.buttonAssetId==id)refs.Add(prefix+L("按钮底图","Button art"));
                if(release.buttonHoverAssetId==id)refs.Add(prefix+L("按钮悬停","Button hover"));
                if(release.musicAssetId==id)refs.Add(prefix+L("主菜单音乐","Menu music"));
            }
            if(kind=="asset")foreach(var b in P.boards)
            {
                int i=0;
                foreach(var c in b.clips){i++;if(c.assetId==id)refs.Add(T("分镜")+" / "+b.DisplayName+"    ·    "+i+"  "+StepName(c.op));}
            }
            return refs;
        }
        void ConfirmRemoval(string kind,string name,List<string> refs,Action remove,string detail=null)
        {
            var d=Dialog(T("删除")+ "  /  "+name,625,462);
            Label(d,L("该"+kind+"还在这些地方被引用：","References to this "+T(kind).ToLowerInvariant())+"  "+refs.Count,26,65,565,34,16,Warn,true);
            Box(d,24,108,577,204,Field,"rounded");
            var list=Scroll(d,32,112,560,196,out _);
            if(refs.Count==0)Label(list,T("没有引用"),12,8,534,38,15,Muted);
            for(int i=0;i<refs.Count;i++)Label(list,refs[i],12,i*48,534,46,14,White,false,TextAnchor.MiddleLeft,true);
            SetHeight(list,refs.Count*48+10);
            Label(d,T("确定要删除吗？"),26,324,569,31,16,White,true);
            Label(d,detail??T("可用 Ctrl+Z 撤销。删除后请修复断开的引用。"),26,353,568,27,14,Muted);
            Btn(d,T("取消"),357,397,110,40,Dismiss);
            Btn(d,T("删除"),476,397,124,40,()=>{Dismiss();remove();},"bin","505050");
        }
    }
}
