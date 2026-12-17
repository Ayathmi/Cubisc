using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Cubisc.Story;

namespace Cubisc.Presentation
{
    /// <summary>Shared transport and log. Pass a save store only in the game.</summary>
    public sealed class DialogueControls
    {
        readonly RectTransform root;
        readonly Font font;
        readonly DialoguePlayback session;
        readonly bool english;
        readonly Action restored;
        readonly Action<bool> cover;
        readonly Action<string> notify;
        readonly StorySaveStore saves;
        readonly StoryProject project;
        RectTransform modal;

        public bool IsOpen => modal;
        string L(string cn, string en) => english ? en : cn;
        static readonly Color Tile = new Color32(53,53,53,255);
        static readonly Color Ink = new Color32(238,238,238,255);
        static readonly Color Accent = new Color32(109,225,228,255);
        readonly float scale;

        public DialogueControls(RectTransform root, Font font, DialoguePlayback session, bool english,
            Action restored, Action<bool> cover, Action<string> notify, StorySaveStore saves=null, StoryProject project=null)
        {
            this.root=root; this.font=font; this.session=session; this.english=english;
            this.restored=restored; this.cover=cover; this.notify=notify; this.saves=saves; this.project=project;
            scale = Mathf.Min(root.rect.width / 1500, root.rect.height / 870);
        }

        internal static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.gameObject.layer=parent.gameObject.layer;
            t.anchorMin=t.anchorMax=t.pivot=Vector2.up;
            t.sizeDelta=new Vector2(w,h);
            t.anchoredPosition=new Vector2(x,-y);
            return t;
        }

        internal static Image Fill(RectTransform t, Color color)
        {
            var image=t.gameObject.AddComponent<Image>();
            image.color=color;
            return image;
        }

        internal static Text Label(RectTransform t, Font font, string value, float size, Color color, bool left=false)
        {
            var label=t.gameObject.AddComponent<Text>();
            label.font=font;
            label.fontSize=Mathf.Max(1, Mathf.RoundToInt(size));
            label.supportRichText=false;
            label.text=value;
            label.raycastTarget=false;
            label.color=color;
            label.alignment=left?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter;
            return label;
        }

        void Guard(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                session.SetMode(ReadMode.Manual);
                notify(e is System.IO.FileNotFoundException || e is System.IO.DirectoryNotFoundException
                    ? L("未找到存档","No save found") : e.Message);
            }
        }

        static Sprite rounded;
        Button ButtonAt(RectTransform t, Action click)
        {
            var b=t.gameObject.AddComponent<Button>();
            var face=Fill(t,Tile);
            if (!rounded)
            {
                var mask=Resources.Load<Texture2D>("CubiscRounded");
                if (mask) rounded=Sprite.Create(mask,new Rect(0,0,mask.width,mask.height),
                    Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*15);
            }
            face.sprite=rounded;
            face.type=Image.Type.Sliced;
            face.pixelsPerUnitMultiplier=1.6f;
            b.targetGraphic=face;
            b.navigation=new Navigation {mode=Navigation.Mode.None};
            var colors=b.colors;
            colors.highlightedColor=new Color(1.3f,1.3f,1.3f);
            colors.pressedColor=new Color(.72f,.72f,.72f);
            b.colors=colors;
            b.onClick.AddListener(()=>Guard(click));
            return b;
        }

        Button Key(RectTransform parent, string name, string caption, float x, float y, float w, float h,
            Action action, Color color)
        {
            var t=Rect(parent,name,x,y,w,h);
            var b=ButtonAt(t,action);
            var label=Label(Rect(t,"Label",3,0,w-6,h),font,caption,h*.42f,color);
            label.resizeTextMinSize=Math.Max(1,label.fontSize*2/3);
            label.resizeTextMaxSize=label.fontSize;
            label.resizeTextForBestFit=true;
            return b;
        }

        public void DrawBar(float x, float y, float width, float height)
        {
            float gap=height*.16f;
            int count=saves==null?4:8;
            float w=(width-(count-1)*gap)/count;
            var holder=Rect(root,"Dialogue controls",x,y,width,height);
            float left=0;
            void Tool(string key,string title,Action act,ReadMode mode=ReadMode.Manual,bool enabled=true)
            {
                bool active=mode!=ReadMode.Manual && mode==session.Mode;
                if(active)title=L("停止","Stop");
                var b=Key(holder,key,title,left,0,w,height,act,!enabled?Color.gray:active?Accent:Ink);
                if(active)b.targetGraphic.color=new Color32(74,74,74,255);
                b.interactable=enabled;
                left+=w+gap;
            }
            void Change(ReadMode target)
            {
                session.Toggle(target);
                holder.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(holder.gameObject);
                DrawBar(x,y,width,height);
            }
            var runner=session.Runner;
            bool playing=!runner.Ended && runner.Options.Count==0;
            Tool("Rewind",L("快退","Rewind"),()=>Change(ReadMode.Rewind),ReadMode.Rewind,session.CanRewind);
            Tool("Auto",L("自动","Auto"),()=>Change(ReadMode.Auto),ReadMode.Auto,playing);
            Tool("FastForward",L("快进","Fast"),()=>Change(ReadMode.FastForward),ReadMode.FastForward,playing);
            Tool("Log",L("对话日志","Log"),OpenLog);
            if(saves==null)return;
            Tool("Save",L("存档","Save"),()=>OpenSlots(false),enabled:runner.Error.Length==0);
            Tool("Load",L("读档","Load"),()=>OpenSlots(true));
            Tool("QuickSave",L("快速存档","Quick save"),()=>{
                saves.QuickSave(session);
                notify(L("快速存档完成","Quick save complete"));
            },enabled:runner.Error.Length==0);
            Tool("QuickLoad",L("快速读档","Quick load"),()=>{saves.QuickLoad(session);restored();});
        }

        public void Close()
        {
            if (!modal) return;
            modal.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(modal.gameObject);
            modal=null;
            cover(false);
        }

        RectTransform Panel(string title,out float width)
        {
            cover(true);
            if(modal){ modal.gameObject.SetActive(false); UnityEngine.Object.Destroy(modal.gameObject); }
            float w=root.rect.width, h=root.rect.height, u=scale;
            modal=Rect(root,"Dialogue menu",0,0,w,h);
            Fill(modal,new Color(0,0,0,.7f));
            float pw=990*u, ph=690*u;
            var panel=Rect(modal,"Panel",(w-pw)/2,(h-ph)/2,pw,ph);
            Fill(panel,new Color32(32,32,32,255));
            Label(Rect(panel,"Title",32*u,10*u,pw-200*u,68*u),font,title,26*u,Ink,true).fontStyle=FontStyle.Bold;
            Key(panel,"Close",L("关闭","Close"),pw-135*u,20*u,107*u,42*u,Close,Ink);
            width=pw-56*u;
            float height=ph-110*u;
            var viewport=Rect(panel,"Viewport",28*u,82*u,width,height);
            Fill(viewport,Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var list=Rect(viewport,"List",0,0,width,0);
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport=viewport;
            scroll.content=list;
            scroll.horizontal=false;
            scroll.scrollSensitivity=60*u;
            ScrollFeather.Attach(scroll,new Color32(32,32,32,255));
            scroll.movementType=ScrollRect.MovementType.Clamped;
            return list;
        }

        public void OpenRichHelp(Action<RectTransform,float,float> populate)
        {
            var list = Panel(L("富文本语法","Rich text syntax"), out float width);
            list.sizeDelta = new Vector2(width,540);
            populate(list,12,5);
        }

        public void OpenLog()
        {
            float u=scale;
            var list=Panel(L("对话日志   /   点击回到该句","Dialogue log   /   Select a line to rewind"),out float width);
            float y=0;
            if(session.Log.Count==0)
                Label(Rect(list,"Empty",0,0,width,72*u),font,L("暂无对话","No dialogue yet"),22*u,Ink);
            for (int i=session.Log.Count-1;i>=0;--i)
            {
                int index=i;
                var line=session.Log[i];
                var row=Rect(list,"Line."+i,0,y,width,91*u);
                ButtonAt(row,()=>{session.Jump(index);Close();restored();});
                bool hasSpeaker=!string.IsNullOrWhiteSpace(line.Speaker);
                string marker=line.IsChoice?"◇  ":"";
                if(hasSpeaker)
                    Label(Rect(row,"Speaker",22*u,8*u,width-44*u,34*u),font,
                        marker+line.Speaker,18*u,Accent,true).fontStyle=FontStyle.Bold;
                float top=(hasSpeaker?43:15)*u;
                var body=DialogueTypeface.Body(Rect(row,"Body",22*u,top,width-44*u,40*u),font,
                    hasSpeaker?line.Text:marker+line.Text,21*u,Ink);
                float height=Mathf.Max(34*u,body.preferredHeight+6*u);
                body.rectTransform.sizeDelta=new Vector2(width-44*u,height);
                row.sizeDelta=new Vector2(width,height+top+15*u);
                y+=row.sizeDelta.y+7*u;
            }
            list.sizeDelta=new Vector2(width,y);
        }

        public void OpenSlots(bool load)
        {
            var entries=saves.ForProject(session.ProjectId,project).OrderByDescending(e=>e.SavedUtc).ToList();
            var list=Panel(load?L("读档","Load game"):L("存档","Save game"),out float width);
            float u=scale, y=0;
            if(!load)
            {
                Key(list,"New save",L("＋   新建存档","+   New save"),0,0,width,57*u,()=>{
                    saves.SaveDialogue(session);
                    Close();
                    notify(L("已保存","Saved"));
                },Accent);
                y=68*u;
            }
            if(load && entries.Count==0)
                Label(Rect(list,"Empty",0,0,width,72*u),font,L("暂无存档","No saves"),22*u,Ink);
            foreach (var entry in entries)
            {
                if(entry.Quick&&!load)continue;
                string title=entry.Caption ?? entry.NodeId;
                var row=Rect(list,"Slot."+entry.Id,0,y,width,82*u);
                ButtonAt(row,()=>{
                    if (load) {saves.LoadDialogue(session,entry.Id);Close();restored();}
                    else ConfirmOverwrite(entry);
                });
                string kind=entry.Quick?L("快速存档","Quick save"):L("手动存档","Manual");
                Label(Rect(row,"Time",22*u,6*u,width-44*u,31*u),font,
                    kind+"     "+entry.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),17*u,Accent,true);
                DialogueTypeface.Body(Rect(row,"Label",22*u,38*u,width-44*u,33*u),font,title,20*u,Ink);
                y+=89*u;
            }
            list.sizeDelta=new Vector2(width,y);
        }

        void ConfirmOverwrite(StorySaveStore.Entry slot)
        {
            var list=Panel(L("覆盖这个存档？","Overwrite this save?"),out var width);
            float u=scale;
            Label(Rect(list,"Time",0,0,width,80*u),font,slot.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),24*u,Ink);
            Key(list,"Cancel",L("取消","Cancel"),width/2-230*u,112*u,215*u,54*u,()=>OpenSlots(false),Ink);
            Key(list,"Confirm",L("覆盖","Overwrite"),width/2+15*u,112*u,215*u,54*u,()=>{
                saves.SaveDialogue(session,slot.Id);
                Close();notify(L("已保存","Saved"));
            },Accent);
        }
    }
}
