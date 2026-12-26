using Cysharp.Threading.Tasks;
using System;
using System.IO;
using Cubisc.Audio;
using Cubisc.Story;
using UnityEngine;

namespace Cubisc.Player
{
    [Serializable]
    internal sealed class Preferences
    {
        public bool english, fullscreen, skipUnread=true;
        public int music=5, sfx=5, ui=5, speed=36, autoMs=1500, fastMs=140, width;
        [NonSerialized] string path;

        public static Preferences Open(string root)
        {
            string path=StoryFiles.ResolveInside(root,"preferences.json");
            var p=new Preferences();
            if(File.Exists(path))
            {
                try { JsonUtility.FromJsonOverwrite(StoryFiles.ReadUtf8(path,8192),p); }
                catch(Exception e) { Debug.LogWarning(e.Message); p=new Preferences(); }
            }
            p.path=path;
            p.music=Mathf.Clamp(p.music,0,10);
            p.sfx=Mathf.Clamp(p.sfx,0,10);
            p.ui=Mathf.Clamp(p.ui,0,10);
            p.speed=Mathf.Clamp(p.speed,0,120);
            p.autoMs=Mathf.Clamp(p.autoMs,250,5000);
            p.fastMs=Mathf.Clamp(p.fastMs,40,500);
            if (p.width!=1280 && p.width!=1600 && p.width!=1920 && p.width!=2560) p.width=0;
            return p;
        }
        public void Save() => StoryFiles.WriteUtf8(path,JsonUtility.ToJson(this,true),8192);
        public void Display()
        {
#if !UNITY_EDITOR
            if (fullscreen)
                Screen.SetResolution(DisplayWidth(),DisplayHeight(),FullScreenMode.FullScreenWindow);
            else if (width>0)
                Screen.SetResolution(width,width*9/16,FullScreenMode.Windowed);
#endif
        }
        static int DisplayWidth() => UnityEngine.Display.main.systemWidth;
        static int DisplayHeight() => UnityEngine.Display.main.systemHeight;
    }

    public sealed partial class PlayerApp
    {
        void ApplyVolumes()
        {
            if (!audioLane) return;
            audioLane.SetVolume(AudioLane.SFX,prefs.sfx);
            audioLane.SetVolume(AudioLane.Music,prefs.music);
            audioLane.SetVolume(AudioLane.UI,prefs.ui);
        }
        void ApplyReading()
        {
            if (player) player.SetReading(prefs.english,prefs.speed,prefs.autoMs/1000f,prefs.fastMs/1000f,prefs.skipUnread);
        }

        void ToggleFullScreen()
        {
            prefs.fullscreen=!Screen.fullScreen;
            if (prefs.fullscreen && prefs.width==0) prefs.width=1600;
            prefs.Save();
            prefs.Display();
        }
        void Settings()
        {
            void Return()
            {
                if (player) PauseMenu();
                else Go(Current);
            }
            var p=Dialog(L("设置","Settings"),1020,744,Return);
            Label(p,L("声音","AUDIO"),36,90,414,34,17,Mint,true);
            Label(p,L("显示与操作","DISPLAY & INPUT"),536,90,432,34,17,Mint,true);
            Box(p,509,92,1,586,Line,false);

            void Row(string name,int y,int value,int min,int max,int delta,string caption,Action<int> set)
            {
                Label(p,name,36,y,188,46,19);
                void Change(int v)
                {
                    set(Mathf.Clamp(v,min,max));
                    ApplyVolumes(); ApplyReading(); prefs.Save(); Settings();
                }
                Btn(p,"",235,y,45,44,value<=min?null:()=>Change(value-delta),Tile,White,"minus");
                Label(p,caption,285,y,140,44,18,White,false,TextAnchor.MiddleCenter);
                Btn(p,"",430,y,45,44,value>=max?null:()=>Change(value+delta),Tile,White,"add");
            }
            Row(L("音乐","Music"),140,prefs.music,0,10,1,prefs.music.ToString(),v=>prefs.music=v);
            Row(L("音效","SFX"),200,prefs.sfx,0,10,1,prefs.sfx.ToString(),v=>prefs.sfx=v);
            Row(L("界面","UI"),260,prefs.ui,0,10,1,prefs.ui.ToString(),v=>prefs.ui=v);
            Label(p,L("阅读","READING"),36,339,414,34,17,Mint,true);
            Row(L("打字速度","Typing"),390,prefs.speed,0,120,6,prefs.speed==0?L("立即","Instant"):prefs.speed+L(" 字/秒"," cps"),v=>prefs.speed=v);
            Row(L("自动播放间隔","Auto delay"),450,prefs.autoMs,250,5000,250,(prefs.autoMs/1000f).ToString("0.00")+" s",v=>prefs.autoMs=v);
            Row(L("快进间隔","Fast delay"),510,prefs.fastMs,40,500,20,(prefs.fastMs/1000f).ToString("0.00")+" s",v=>prefs.fastMs=v);
            Label(p,L("快进范围","Fast-forward"),36,570,182,44,19);
            Btn(p,prefs.skipUnread?L("全部对白","All lines"):L("仅已读对白","Read lines only"),235,570,240,44,()=>
            { prefs.skipUnread=!prefs.skipUnread; ApplyReading(); prefs.Save(); Settings(); });
            Label(p,L("界面语言","Interface"),536,140,190,44,19);
            Btn(p,L("简体中文","English"),736,140,248,44,()=>
            { prefs.english=!prefs.english; ApplyReading(); prefs.Save(); Settings(); });
            Label(p,L("显示模式","Display"),536,200,190,44,19);
            Btn(p,Screen.fullScreen?L("全屏","Fullscreen"):L("窗口","Windowed"),736,200,248,44,()=>
            { ToggleFullScreen(); RefreshDisplay().Forget(); });
            Label(p,L("窗口分辨率","Window size"),536,260,188,44,19);
            Btn(p,Screen.width+" × "+Screen.height,736,260,248,44,()=>
            {
                prefs.width=Screen.width switch {1280=>1600,1600=>1920,1920=>2560,_=>1280};
                prefs.fullscreen=false; prefs.Save(); prefs.Display(); RefreshDisplay().Forget();
            });
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (!test)
            {
                bool registered=DesktopFiles.Registered;
                Btn(p,registered?L("取消 .cubisc 文件关联","Remove .cubisc association"):L("关联 .cubisc 文件","Associate .cubisc files"),
                    536,320,448,44,()=>Confirm(L("文件关联","File association"),
                    registered?L("取消当前用户的关联？","Remove this user's registration?"):
                        L("使用此播放器打开 .cubisc 文件。Windows 可能仍会要求你选择默认应用。","Open .cubisc files in this Player. Windows may ask you to choose a default app."),
                    L("确定","Confirm"),()=>{DesktopFiles.Associate();Settings();},Settings));
            }
#endif
            Label(p,L("快捷键","SHORTCUTS"),536,401,414,34,17,Mint,true);
            string[] keys={"Ctrl + O","Space / Enter","Esc","F5 / F9","F11"};
            string[] hints={L("游戏库导入","Import from library"),L("推进对白","Advance"),L("返回或暂停","Back or pause"),
                L("快速存档 / 读档","Quick save / load"),L("切换全屏","Toggle fullscreen")};
            for(int i=0;i<keys.Length;i++)
            {
                var key=Box(p,536,446+42*i,158,34,Line);
                Label(key,keys[i],4,0,150,34,16,White,true,TextAnchor.MiddleCenter);
                Label(p,hints[i],716,446+42*i,263,34,18,Muted);
            }
            Btn(p,L("完成","Done"),790,672,194,46,Return,Mint,Dark);
        }
        async UniTask RefreshDisplay()
        {
            await UniTask.DelayFrame(3);
            if (this && back!=null && !busy) Settings();
        }
    }
}
