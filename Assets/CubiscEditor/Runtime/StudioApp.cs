using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Cubisc.Framework;
using Cubisc.Story;
using Cubisc.Transfer;
using Cubisc.Studio.Audio;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using Newtonsoft.Json;
using Cysharp.Threading.Tasks;

namespace Cubisc.Studio
{
    [DisallowMultipleComponent]
    public sealed partial class StudioApp : MonoBehaviour
    {
        public const string StudioVersion = "0.4.4";
        sealed class Desk {public string page;}
        readonly struct Navigate { public readonly string name; public Navigate(string n){ name=n; } }
        readonly struct Notice { public readonly string text; public readonly bool error; public Notice(string s,bool e){text=s;error=e;} }
        Scope scope;
        Controller<Desk> controller;
        StudioAudio sound;
        WorkspaceStore store;
        public StoryProject Project { get; private set; }
        StoryProject P=>Project;
        RectTransform page, popup, toast, root;
        Canvas canvas;
        float W,H, scale, toastUntil;
        int lastWidth,lastHeight;
        string folder, pageName="home",section="graph",group="", current="",filter="";
        bool dirty,modal,busy;
        readonly List<string> undo=new List<string>(),redo=new List<string>();
        string baseline, savedState;
        readonly HashSet<string> selected=new HashSet<string>();
        Node N(string id)=>P?.nodes.Find(n=>n.id==id);
        Node Focused=>N(current);
        static string ID()=>WorkspaceStore.Id();
        static string ToJson(StoryProject p)=>JsonConvert.SerializeObject(p);
        static string EditSnapshot(StoryProject p)
        {
            var json=Newtonsoft.Json.Linq.JObject.FromObject(p);
            json.Remove("revisionId");return json.ToString(Formatting.None);
        }
        public static StudioApp Instance { get; private set; }

        void Awake()
        {
            Instance=this;
            Application.wantsToQuit += WantsToQuit;
            Application.runInBackground=true;
            LoadStrings();
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","DengXian","SimHei","Arial"},18);
            if(!font)font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go=new GameObject("Cubisc • Studio",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            go.transform.SetParent(transform,false);
            canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=120;
            if(!EventSystem.current)
            {
                var events=new GameObject("Studio input",typeof(EventSystem),typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform,false);
            }
            sound=gameObject.AddComponent<StudioAudio>();sound.UseEnglish=English;
            scope=CubiscApp.Create();
            scope.RegisterInstance(new Desk());
            scope.RegisterInstance(sound);
            page=RectAt(go.transform,"Page",0,0,1,1);root=page;
            popup=RectAt(go.transform,"Modal",0,0,1,1);
            toast=RectAt(go.transform,"Notice",0,0,1,1);
            Resize();
            #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(Environment.GetCommandLineArgs().Contains("-cubiscStudioSelfCheck"))
            {
                store=new WorkspaceStore(Path.Combine(Application.temporaryCachePath,"StudioChecks",ID()));
                RunSelfCheck().Forget();
            }
            else
#endif
            store=GetStore();
            controller=scope.Bind<Desk>(s=>{if(s.page!=null)scope.Resolve<IUIService>().Show(s.page);});
            controller.UI.Register("home",v=>{if(v)Home();});
            controller.UI.Register("editor",v=>{if(v)EditorPage();});
            controller.OnCommand<Navigate>(n=>controller.Model.page=n.name);
            controller.Events.Subscribe<Notice>(e=>ShowToast(e.text,e.error));
            Go("home");
        }
        WorkspaceStore GetStore()
        {
            string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Cubisc Workspace");
            try{return new WorkspaceStore(PlayerPrefs.GetString("Cubisc.Workspace",fallback));}
            catch{return new WorkspaceStore(Path.Combine(Application.persistentDataPath,"Workspace"));}
        }
        void Resize()
        {
            lastWidth=Screen.width;lastHeight=Screen.height;
            scale=Mathf.Max(.1f,Mathf.Min(lastWidth/1500f,lastHeight/872f));
            canvas.scaleFactor=scale; W=lastWidth/scale;H=lastHeight/scale;
            foreach(var r in new[]{page,popup,toast})r.sizeDelta=new Vector2(W,H);
        }
        void Go(string name)
        {
            pageName=name;Dismiss();
            if(controller.UI.Active==name)Redraw();
            else controller.Commands.Execute(new Navigate(name));
        }
        void Redraw(){if(pageName=="home")Home();else EditorPage();}
        void Update()
        {
            if(lastWidth!=Screen.width||lastHeight!=Screen.height)
            {
                Resize(); if(!modal)Redraw();
            }
            if(toastUntil>0&&Time.unscaledTime>=toastUntil){Clear(toast);toastUntil=0;}
            if(leavePrompt)
            {
                if(Keyboard.current?.escapeKey.wasPressedThisFrame==true)CancelLeave();
                return;
            }
            if(preview!=null)UpdatePreview();
            UpdateGraphHints();
            if(UpdateTimeline())return;
            var k=Keyboard.current;if(k==null||busy)return;
            var focus=EventSystem.current?.currentSelectedGameObject;
            if(focus && focus.TryGetComponent<InputField>(out var f) && f.isFocused)
            {
                if(k.ctrlKey.isPressed && k.sKey.wasPressedThisFrame && P!=null && preview==null)
                    Guard(()=>{f.DeactivateInputField();Save();Notify(T("已保存到工作区"));});
                return;
            }
            if(k.escapeKey.wasPressedThisFrame)
            {
                if(transport?.IsOpen==true)transport.Close();
                else if(modal)Dismiss();
                else if(P==null||pageName!="editor")return;
                else if(wiring!=null||reverseInput!=null){CancelCable();DrawGraph();}
                else if(group!="")EnterGroup(N(group)?.parent??"");
                return;
            }
            if(modal){if(preview!=null&&(k.spaceKey.wasPressedThisFrame||k.enterKey.wasPressedThisFrame))Guard(Advance);return;}
            if(pageName!="editor")return;
            Guard(()=>{
                if(k.ctrlKey.isPressed)
                {
                    if(k.sKey.wasPressedThisFrame){Save();Notify(T("已保存到工作区"));}
                    if(k.zKey.wasPressedThisFrame)History(false);
                    if(k.yKey.wasPressedThisFrame)History(true);
                    if(k.gKey.wasPressedThisFrame){if(k.shiftKey.isPressed)Ungroup();else Pack();}
                    if(k.cKey.wasPressedThisFrame)CopySelection();
                    if(k.vKey.wasPressedThisFrame)PasteSelection();
                    if(!k.shiftKey.isPressed&&k.dKey.wasPressedThisFrame)Duplicate();
                    if(!k.shiftKey.isPressed&&k.xKey.wasPressedThisFrame)CutSelection();
                }
                else if(k.fKey.wasPressedThisFrame)Fit();
                else if(k.deleteKey.wasPressedThisFrame)DeleteSelection();
                else if(k.tabKey.wasPressedThisFrame)AddMenu();
                else if(k.f5Key.wasPressedThisFrame)Preview();
            });
        }
        void FlushEdits()
        {
            if(P==null)return;
            var field=EventSystem.current?.currentSelectedGameObject;
            if(field && field.TryGetComponent<InputField>(out var f) && f.isFocused)f.DeactivateInputField();
        }
        void OnApplicationFocus(bool focus){if(!focus)FlushEdits();}
        void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            StopPreview();
            scope?.Dispose();ReleaseStrings();
            foreach(var s in sprites.Values)if(s)Destroy(s);
            ReleaseImages();
            if(Instance==this)Instance=null;
        }
        void Save()
        {
            if(P==null)return;
            store.Save(folder,P);
            savedState=baseline=EditSnapshot(P);
            UpdateSaveStatus();
        }
        void UpdateSaveStatus()
        {
            dirty=baseline!=savedState;
            if(status)status.text=dirty?L("未保存","Unsaved"):"";
        }
        void Commit(bool repaint=true)
        {
            string state=EditSnapshot(P);
            if(state==baseline)return;
            undo.Add(baseline);if(undo.Count>80)undo.RemoveAt(0);redo.Clear();
            baseline=state;UpdateSaveStatus();
            if(repaint)RefreshGraph();
        }
        void History(bool forward,bool repaint=true)
        {
            var from=forward?redo:undo;var to=forward?undo:redo;
            if(from.Count==0)return;
            to.Add(baseline);baseline=from[from.Count-1];from.RemoveAt(from.Count-1);
            long last=P.revisionId;
            Project=JsonConvert.DeserializeObject<StoryProject>(baseline);P.revisionId=last;
            UpdateSaveStatus();
            if(N(group)==null)group="";
            SelectOnly(N(current)?.id??"");
            if(repaint)EditorPage();
        }
        void Notify(string text,bool error=false)=>controller.Events.Publish(new Notice(error?Diagnostic(text):text,error));
        void ShowToast(string text,bool fail)
        {
            Clear(toast);
            var p=Box(toast,W/2-320,H-104,640,56,"393939","rounded",true);
            Appear(p,12);
            Label(p,text,16,3,608,50,15,fail?Warn:White,false,TextAnchor.MiddleCenter,true);
            toastUntil=Time.unscaledTime+(fail?7:3);
        }
        void Dismiss()
        {
            ClearHints();
            StopPreview();Clear(popup);modal=false;
        }
        RectTransform Dialog(string title,float w,float h)
        {
            Dismiss();modal=true;
            Box(popup,0,0,W,H,"000000AA",null,true);
            var d=Box(popup,(W-w)/2,(H-h)/2,w,h,Panel,"rounded",true);
            Appear(d,10);
            Label(d,title,24,14,w-80,36,20,White,true);
            Btn(d,"",w-52,14,34,34,Dismiss,"close");
            return d;
        }
        void Ask(string title,string value,Action<string> done,string tip="",bool multi=false)
        {
            int height=(multi?368:228)-(string.IsNullOrEmpty(tip)?34:0);
            var d=Dialog(title,620,height);
            var v=Edit(d,value,24,69,572,multi?180:44,null,tip,multi);
            if(!string.IsNullOrEmpty(tip))Label(d,tip,26,height-108,560,36,13,Muted);
            Btn(d,T("取消"),380,height-62,94,38,Dismiss);
            Btn(d,T("确定"),486,height-62,110,38,()=>{string s=v.text;Dismiss();done(s);},null,Accent);
            v.ActivateInputField();
        }
        void Confirm(string title,string detail,Action then)
        {
            var d=Dialog(title,520,206);
            Label(d,detail,25,56,470,74,15,Muted,false,TextAnchor.MiddleLeft,true);
            Btn(d,T("取消"),295,146,90,36,Dismiss);
            Btn(d,T("确定"),395,146,100,36,()=>{Dismiss();then();},null,Accent);
        }
        void Menu(string title,List<(string,Action)> items)
        {
            var d=Dialog(title,460,Mathf.Min(630,100+items.Count*45));
            float h=d.sizeDelta.y-80;
            var r=Scroll(d,18,64,424,h,out _);
            int i=0;
            foreach(var pair in items)Btn(r,pair.Item1,0,i++*45,424,40,()=>{Dismiss();pair.Item2();});
            SetHeight(r,i*45);
        }
        void ChangeWorkspace(string dir)
        {
            store=new WorkspaceStore(dir);projectQuery="";
            PlayerPrefs.SetString("Cubisc.Workspace",store.Root); PlayerPrefs.Save();
            Home();
        }
        public void Create(string title)
        {
            if(string.IsNullOrWhiteSpace(title))throw new Exception(T("项目名称不能为空"));
            var data=NewStory(title.Trim());OpenProject(store.Create(data));
        }
        void OpenFile(string path)
        {
            if(!File.Exists(path)||!string.Equals(Path.GetFileName(path),"project.json",StringComparison.OrdinalIgnoreCase))throw new Exception(T("请选择项目目录中的 project.json"));
            var dir=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(path)));
            ChangeWorkspace(dir.Parent.FullName);OpenProject(dir.Name);
        }
        public void OpenProject(string dir)
        {
            var loaded=store.Open(dir);
            ReleaseImages();
            graphClipboard=null;ResetGraph();
            Project=loaded;folder=dir;undo.Clear();redo.Clear();dirty=false;filter="";group="";section="graph";
            savedState=baseline=EditSnapshot(P);SelectOnly(P.nodes.FirstOrDefault(n=>n.type=="Block"&&n.parent=="")?.id??P.entry);
            Go("editor");FitGraph(false);Appear(page,7);
            if(zoom<.82f && Focused!=null && cards.ContainsKey(current))
            {
                zoom=Mathf.Clamp((WorkWidth-64)/884f,.82f,1f);
                pan=new Vector2((WorkWidth-CW*zoom)/2,viewH*.43f)-new Vector2(Focused.x,Focused.y)*zoom;
                TransformGraph();
            }
        }
        void ReturnHome()
        {
            FlushEdits();
            if(dirty){AskBeforeLeaving(false);return;}
            CloseProject();
        }
        void CloseProject()
        {
            dirty=false;baseline=savedState=null;
            undo.Clear();redo.Clear();
            graphClipboard=null;cameraTween.Kill();sidebarTween.Kill();
            sound.StopAll();ReleaseImages();wiring=null;group="";SelectOnly("");Project=null;Go("home");
        }
        void ImportPackage(string file)
        {
            string dir="Imported-"+ID();
            var data=StoryTransfer.Import(file,store.DirectoryOf(dir));store.Save(dir,data);
            OpenProject(dir);Notify(T("已导入副本，原项目未更改"));
        }
        void Export()
        {
            Save();
            var errors=StoryGraph.Validate(P);
            if(errors.Count>0){Problems();return;}
            string path=Path.Combine(store.DirectoryOf(folder),"exports");
            Directory.CreateDirectory(path);
            string zip=Path.Combine(path,"Cubisc-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".zip");
            StoryTransfer.Export(P,store.DirectoryOf(folder),zip);
            Notify(T("已导出 ")+Path.GetFileName(zip));
            Reveal(path);
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        sealed class Picker
        {
            public int size;
            public IntPtr owner,instance;
            public IntPtr filter;
            public IntPtr custom;
            public int maxCustom,index=1;
            public IntPtr file;
            public int max=8192;
            public IntPtr name;
            public int nameSize;
            public IntPtr dir,title;
            public int flags=0x0008180C;
            public short offset,ext;
            public IntPtr defExt,data,hook,template,reserved;
            public int reserved2,ex;
        }
        [DllImport("comdlg32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern bool GetOpenFileNameW([In,Out] Picker ofn);
        void PickFile(string pattern,string title,Action<string> done)
        {
            var dlg=new Picker{owner=Explorer.GetActiveWindow()};
            dlg.size=Marshal.SizeOf(dlg);
            try
            {
                // OPENFILENAMEW expects a sequence of NUL-separated strings, then another NUL.
                dlg.filter=Marshal.StringToHGlobalUni(title+"\0"+pattern+"\0");
                dlg.dir=Marshal.StringToHGlobalUni(store.Root);
                dlg.title=Marshal.StringToHGlobalUni(T(title));
                dlg.file=Marshal.AllocHGlobal(dlg.max*2);
                Marshal.WriteInt16(dlg.file,0);
                if(GetOpenFileNameW(dlg))done(Marshal.PtrToStringUni(dlg.file));
            }
            finally
            {
                Marshal.FreeHGlobal(dlg.file);Marshal.FreeHGlobal(dlg.dir);
                Marshal.FreeHGlobal(dlg.title);Marshal.FreeHGlobal(dlg.filter);
            }
        }
    }
}
