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
        void SaveAsSubgraphAsset(Node source,bool duplicate=false)
        {
            var name=Title(source);
            string proposed=name;
            for(int i=2;P.subgraphs.Any(a=>string.Equals(a.name,proposed,StringComparison.OrdinalIgnoreCase));i++)
                proposed=name+" "+i;
            Ask(L("存为子图资产","Save as subgraph asset"),proposed,value=>{
                var asset=StoryGraph.SaveSubgraph(P,source.id,value);
                if(duplicate)AddSubgraphInstance(asset,new Vector2(source.x+40,source.y+196));
                else
                {
                    Commit();
                    Notify(L("已保存到资产库","Saved to asset library"));
                }
            });
        }

        void SubgraphInspector(Node instance,RectTransform list,ref float y)
        {
            var asset=P.subgraphs.Find(a=>a.id==instance.prefabId);
            if(asset==null)
            {
                var save=Btn(list,L("存为子图资产","Save as subgraph asset"),9,y,326,38,
                    ()=>SaveAsSubgraphAsset(instance),"group");
                BindTip(save,L("存为子图资产","Save as subgraph asset"),
                    L("保留子图与端口，在资产库生成可重复使用的资产。原子图成为首个实例。",
                      "Keep this group and its ports as the first linked instance. Drag the new asset from the library to reuse it."),"group");
                y+=45;
                return;
            }
            int count=P.nodes.Count(n=>n.prefabId==asset.id);
            var name=Btn(list,asset.name,9,y,326,38,()=>SubgraphAssetMenu(asset),"group");
            BindTip(name,asset.name,L($"场景中有 {count} 个实例。点击管理此资产。",$"{count} instances in the project. Click to manage the asset."),"group");
            y+=44;
            var apply=Btn(list,L("应用到全部","Apply to all"),9,y,160,38,()=>
                Confirm(L("更新子图资产","Update subgraph asset"),
                    L($"将本实例的内容写回「{asset.name}」，并覆盖其他实例的内部修改。保留各实例的位置和已连接的外部端口。",
                      $"Write this version to “{asset.name}” and replace edits inside other instances. Positions and connected external ports are preserved."),()=>{
                        StoryGraph.ApplySubgraph(P,instance.id);
                        Commit();
                    }),"save");
            BindTip(apply,L("应用到全部","Apply to all"),L("进入实例编辑内部节点后，在这里将修改同步到资产和其他实例。",
                "Edit nodes inside this instance, then apply the changes to the asset and all its instances."),"save");
            Btn(list,L("还原到资产","Revert"),176,y,159,38,()=>
                Confirm(L("还原到资产","Revert instance"),
                    L("放弃这个实例的内部修改，使用资产库中保存的内容。","Discard local edits and use the version saved in the library."),()=>{
                        StoryGraph.RevertSubgraph(P,instance.id);
                        Commit();
                    }),"undo");
            y+=44;
            Btn(list,L("新建实例","New instance"),9,y,160,38,Duplicate,"add");
            Btn(list,L("解除关联","Detach"),176,y,159,38,()=>{
                StoryGraph.DetachSubgraph(instance);
                Commit();
            },"close");
            y+=44;
        }

        void SubgraphAssetMenu(SubgraphAsset asset)
        {
            var instances=P.nodes.Where(n=>n.prefabId==asset.id).ToList();
            string Caption(Node n)
            {
                var path=Title(n);
                var parent=N(n.parent);
                for(int i=0;parent!=null&&i<P.nodes.Count;i++)
                {
                    path=Title(parent)+" / "+path;
                    parent=N(parent.parent);
                }
                return T("主图")+" / "+path+"    ("+Mathf.RoundToInt(n.x)+", "+Mathf.RoundToInt(n.y)+")";
            }
            var menu=new List<(string,Action)>{
                (L("实例化","Instantiate"),()=>AddSubgraphInstance(asset)),
                (L("重命名子图资产","Rename subgraph asset"),()=>
                    Ask(L("重命名子图资产","Rename subgraph asset"),asset.name,value=>{
                        StoryGraph.RenameSubgraph(P,asset.id,value);
                        Commit();
                    })),
                (L("删除子图资产","Remove subgraph asset"),()=>{
                    var refs=instances.Select(Caption).ToList();
                    foreach(var host in P.subgraphs)
                        foreach(var child in host.nodes.Where(n=>n.prefabId==asset.id))
                            refs.Add(L("资产库","Library")+" / "+host.name+" / "+Title(child));
                    ConfirmRemoval("资产",asset.name,refs,()=>{
                        StoryGraph.RemoveSubgraphAsset(P,asset.id);
                        Commit();
                    },L("实例将保留为独立子图。可按 Ctrl+Z 撤销。","Instances remain as independent subgraphs. Ctrl+Z to undo."));
                })
            };
            foreach(var n in instances)menu.Add((L("定位    ","Locate    ")+Caption(n),()=>Locate(n)));
            Menu(asset.name,menu);
        }

        void AddSubgraphInstance(SubgraphAsset asset,Vector2? at=null)
        {
            Vector2 pos=at??((new Vector2(WorkWidth,viewH)*.5f-pan)/zoom-new Vector2(CW*.5f,78));
            var created=StoryGraph.InstantiateSubgraph(P,asset.id,group,pos.x,pos.y);
            if(!at.HasValue)
            {
                // Button placement avoids existing cards. Dragging preserves the exact drop point.
                float h=99+31*Mathf.Max(1,asset.inputs.Count,StoryGraph.Boundary(P,created.id,false).Count());
                var occupied=cards.Select(pair=>new Rect(N(pair.Key).x-20,N(pair.Key).y-20,
                    pair.Value.sizeDelta.x+40,pair.Value.sizeDelta.y+40)).ToList();
                float y=pos.y;
                foreach(var r in occupied.OrderBy(r=>r.yMin))
                    if(r.Overlaps(new Rect(pos.x,y,CW,h)))y=r.yMax;
                var descendants=StoryGraph.Descendants(P,created.id);
                foreach(var child in P.nodes.Where(n=>descendants.Contains(n.id)))child.y+=y-pos.y;
                pos.y=created.y=y;
            }
            SelectOnly(created.id);
            Commit();
            var corner=pan+pos*zoom;
            if(corner.x<0||corner.x+CW*zoom>WorkWidth||corner.y<55||corner.y>viewH-150)Locate(created);
            if(cards.TryGetValue(created.id,out var card))TweenInCard(card,0);
        }

        float DrawSubgraphAssets(RectTransform list,float width,float y)
        {
            foreach(var asset in P.subgraphs)
            {
                if(!string.IsNullOrEmpty(filter)&&asset.name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0&&
                    asset.id.IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0)continue;
                int count=P.nodes.Count(n=>n.prefabId==asset.id);
                var card=Box(list,12,y,width,107,Tile,"rounded",true);
                var header=Box(card,0,0,width,61,"00000000",null,true);
                Icon(header,"group",17,14,32,White);
                Label(header,asset.name,61,5,width-72,28,14,White,true);
                Label(header,L($"子图    ·    {count} 个实例",$"Subgraph    ·    {count} instances"),61,31,width-72,24,12,Muted);
                BindTip(header,asset.name,L("拖入主图或另一张子图即可创建关联实例。双击实例进入编辑。",
                    "Drag into the main graph or another subgraph to create a linked instance. Double-click the instance to edit it."),"group");
                var gesture=header.gameObject.AddComponent<Gesture>();
                gesture.wheel=e=>header.GetComponentInParent<ScrollRect>()?.OnScroll(e);
                gesture.click=e=>{if(e.button!=PointerEventData.InputButton.Middle)SubgraphAssetMenu(asset);};
                RectTransform ghost=null;
                void Follow(PointerEventData e)
                {
                    if(ghost&&RectTransformUtility.ScreenPointToLocalPointInRectangle(page,e.position,null,out var pt))
                        ghost.anchoredPosition=pt+new Vector2(13,-13);
                }
                gesture.begin=e=>{
                    if(e.button!=PointerEventData.InputButton.Left)return;
                    ghost=Box(page,0,0,205,42,Panel,"rounded");
                    Icon(ghost,"group",11,11,20,White);
                    Label(ghost,asset.name,41,0,155,42,14,White,true);
                    Follow(e);
                };
                gesture.drag=Follow;
                gesture.end=e=>{
                    if(!ghost)return;
                    Destroy(ghost.gameObject);ghost=null;
                    if(!viewport||modal||!RectTransformUtility.RectangleContainsScreenPoint(viewport,e.position,null))return;
                    if(detail.gameObject.activeSelf&&RectTransformUtility.RectangleContainsScreenPoint(detail,e.position,null))return;
                    Guard(()=>AddSubgraphInstance(asset,(Local(e)-pan)/zoom-new Vector2(CW*.5f,33)));
                };
                Btn(card,L("实例化","Instantiate"),8,65,width-55,34,()=>AddSubgraphInstance(asset),"add",Field);
                Btn(card,"",width-40,65,32,34,()=>SubgraphAssetMenu(asset),"menu",Field);
                y+=115;
            }
            return y;
        }
    }
}
