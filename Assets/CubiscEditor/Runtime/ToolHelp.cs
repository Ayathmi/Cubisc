using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        string hintTitle,hintBody,hintSymbol;

        void BindTip(RectTransform target,string title,string description,string icon=null)
        {
            if(target.TryGetComponent<Graphic>(out var graphic))graphic.raycastTarget=true;
            var hover=target.gameObject.AddComponent<TipTarget>();
            hover.show=over=>{
                if(!over && pendingAnchor!=target)return;
                ClearHints();
                if(!over)return;
                hintTitle=title;hintBody=description;hintSymbol=icon;
                pendingAnchor=target;showTip=Time.unscaledTime+.3f;
            };
        }
        void DrawControlTip()
        {
            var t=pendingAnchor;
            float width=string.IsNullOrEmpty(hintBody)?238:354;
            float height=string.IsNullOrEmpty(hintBody)?52:English?150:130;
            var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(popup,t);
            float x=bounds.center.x-width/2, y=10-bounds.min.y;
            // Dock help next to the palette instead of obscuring the adjacent actions.
            if(t.name.StartsWith("Insert.",StringComparison.Ordinal) || (cut!=null && cut.menu && t.IsChildOf(cut.menu)))
            {
                var host=t;
                while(host.parent!=popup && host.parent!=(cut?.menu))host=(RectTransform)host.parent;
                var dialog=RectTransformUtility.CalculateRelativeRectTransformBounds(popup,host);
                x=dialog.max.x+12;
                y=-bounds.max.y;
            }
            else if(bounds.size.x>=140 && bounds.min.x>width+18)
            {
                x=bounds.min.x-width-10;y=-bounds.max.y;
            }
            else if(y+height>H-10)y=-bounds.max.y-height-10;
            helpCard=Box(popup,Mathf.Clamp(x,10,W-width-10),Mathf.Clamp(y,10,H-height-10),
                width,height,"3B3B3B","rounded");
            helpCard.name="Control tip";
            var group=helpCard.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts=false;group.interactable=false;
            float left=15;
            if(!string.IsNullOrEmpty(hintSymbol)){Icon(helpCard,hintSymbol,15,14,24,White);left=51;}
            Label(helpCard,hintTitle,left,7,width-left-12,38,16,White,true);
            if(!string.IsNullOrEmpty(hintBody))
                Label(helpCard,hintBody,15,49,width-30,height-53,14,"D4D4D4",false,TextAnchor.UpperLeft,true);
            Appear(helpCard,4);
        }
        void KeyGuide(string title,IEnumerable<(string keys,string action)> rows)
        {
            ClearHints();
            var shortcuts=rows.ToList();
            float w=694,h=Mathf.Min(H-108,94+shortcuts.Count*49);
            RectTransform panel;
            if(cut!=null)
            {
                PauseDesk();CloseFilmMenu();
                var overlay=cut.menu=Box(cut.screen,0,0,W,H,"000000B0",null,true);
                panel=Box(overlay,(W-w)/2,(H-h)/2,w,h,Panel,"rounded",true);
                Btn(panel,"",w-52,14,34,34,CloseFilmMenu,"close");
                Label(panel,title,24,14,w-80,36,20,White,true);
                Appear(panel,9);
            }
            else panel=Dialog(title,w,h);
            panel.name="Shortcut guide";
            var list=Scroll(panel,20,65,w-40,h-81,out _);
            int row=0;
            foreach(var (keys,action) in shortcuts)
            {
                float y=49*row++;
                var r=Box(list,0,y,w-40,47,row%2==0?"2A2A2A":Panel);
                r.name="Shortcut row";
                float x=13;
                var keyString=keys.Replace(" + ","+").Replace(" / ","/").Trim();
                var split=keyString.Split('/'); 
                for(int i=0;i<split.Length;i++)
                {
                    if(i>0){Label(r,"/",x,0,18,47,14,Muted,false,TextAnchor.MiddleCenter);x+=22;}
                    var chord=split[i]=="+"?new[]{"+"}:split[i].Split('+');
                    foreach(var part in chord)
                    {
                        string key=part.Trim();
                        if(key.Length==0)continue;
                        float size=32;
                        foreach(char c in key)size+=c>127?14:8;
                        size=Mathf.Max(33,size-13);
                        var cap=Box(r,x,8,size,31,"484848","rounded");
                        cap.name="Keycap";
                        Label(cap,key,0,0,size,31,14,White,true,TextAnchor.MiddleCenter);
                        x+=size+5;
                    }
                }
                float offset=Mathf.Max(271,x+8);
                Label(r,action,offset,0,w-56-offset,47,14,White,false,TextAnchor.MiddleLeft,true);
            }
            SetHeight(list,row*49);
        }
        void EmptyPanel(RectTransform parent,float y,string icon,string message)
        {
            float width=parent.sizeDelta.x;
            Icon(parent,icon,(width-34)*.5f,y,34,Muted);
            Label(parent,message,6,y+46,width-12,36,15,Muted,false,TextAnchor.MiddleCenter);
        }
    }
}
