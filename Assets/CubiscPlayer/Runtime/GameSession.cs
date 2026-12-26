using System;
using System.IO;
using System.Linq;
using Cubisc.Audio;
using Cubisc.Presentation;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Player
{
    public sealed partial class PlayerApp
    {
        StoryProject story;
        FileStoryAssets assets;
        DialoguePlayer player;
        GameAudio audioLane;
        Button[] menuButtons;
        string resumeSlot;
        double startedAt;
        bool tracking;

        void OpenGame(string id, string slot = null)
        {
            Work(L("加载游戏","Opening game"),(_,__)=>library.Open(id),loaded =>
            {
                StopSession();
                selected = loaded.projectId;
                session = app.CreateScope();
                story = loaded;
                session.RegisterInstance(story);
                assets = session.Own(new FileStoryAssets(story,library.DirectoryOf(story.projectId)));
                session.RegisterInstance(assets);
                ReleaseCovers();
                Go(Page.Title);
                if (!string.IsNullOrEmpty(slot)) StartStory(slot);
                if (story.assets.Any(a=>a.path.EndsWith(".flac",StringComparison.OrdinalIgnoreCase)))
                    Notice(L("含 FLAC 素材，请在 Studio 中转换为 WAV 或 OGG。","Convert FLAC to WAV or OGG in Studio."));
            });
        }

        void ReturnLibrary()
        {
            StopSession();
            Go(Page.Library);
        }

        void AccountTime()
        {
            if (!tracking) return;
            tracking=false;
            long seconds=(long)Math.Max(0,Time.realtimeSinceStartupAsDouble-startedAt);
            try { library.RecordPlay(story.projectId,seconds); }
            catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        void StopPlayback()
        {
            AccountTime();
            if (player) player.Finished -= Finished;
            if (audioLane) audioLane.StopAll();
            Clear(content);
            player=null;
            audioLane=null;
            menuButtons=null;
        }

        void StopSession()
        {
            StopPlayback();
            session?.Dispose();
            session=null; story=null; assets=null;
        }

        void DrawTitle()
        {
            StopPlayback();
            var stage=Rect(content,"Title",0,0,1920,1080);
            stage.localScale=Vector3.one*(Width/1920f);
            // One bad menu image must not prevent recovery or returning to the library.
            Texture2D Image(string id)
            {
                try { return assets.Image(id); }
                catch(Exception e) { Notice(e.Message); return null; }
            }
            var latest=saves.ForProject(story.projectId).OrderByDescending(s=>s.SavedUtc).FirstOrDefault();
            menuButtons=ReleaseMenuView.Draw(stage,story,Image,font,new[]{
                L("开始游戏","New game"),L("继续游戏","Continue"),L("读取存档","Load game"),
                L("设置","Settings"),L("返回游戏库","Library")},i=>Guard(()=>
            {
                switch (i)
                {
                    case 0: StartStory(); break;
                    case 1: if (latest!=null) StartStory(latest.Id); break;
                    case 2: ListSaves(story,0); break;
                    case 3: Settings(); break;
                    case 4: ReturnLibrary(); break;
                }
            }),latest!=null);
            if (!string.IsNullOrEmpty(story.release.musicAssetId))
            {
                audioLane=stage.gameObject.AddComponent<GameAudio>();
                assets.Bind(audioLane);
                ApplyVolumes();
                MenuMusic(audioLane,story.release.musicAssetId).Forget();
            }
            Fade(stage);
        }

        async UniTask MenuMusic(GameAudio output,string id)
        {
            var result=await output.PlayLoop(id);
            if (output && output==audioLane && result==AudioResult.Failed)
                Notice(output.LastError??L("菜单音乐播放失败","Menu music unavailable"));
        }

        void StartStory(string slot=null)
        {
            if (busy) return;
            if (!string.IsNullOrEmpty(slot))
            {
                // Validate first. Keep the current scene and progress alive if restoration fails.
                saves.LoadDialogue(new DialoguePlayback(story),slot);
            }
            if (player)
            {
                Close();
                player.PlayFiles(assets,saves,slot);
                return;
            }
            BeginStory(slot).Forget();
        }

        async UniTask BeginStory(string slot)
        {
            busy=true;
            var token=session.LifetimeToken;
            try
            {
                Dialog(L("正在载入场景…","Loading scene…"),476,90,()=>{},false);
                await assets.PrewarmAsync(token);
                token.ThrowIfCancellationRequested();
                resumeSlot=slot;
                Go(Page.Game);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested)
                {
                    Go(Page.Title);
                    ShowError(e);
                }
            }
            finally { busy=false; }
        }

        void DrawGame()
        {
            StopPlayback();
            var stage=Rect(content,"Story",0,0,Width,Height);
            audioLane=stage.gameObject.AddComponent<GameAudio>();
            player=stage.gameObject.AddComponent<DialoguePlayer>();
            ApplyReading();
            ApplyVolumes();
            player.Finished+=Finished;
            player.PlayFiles(assets,saves,resumeSlot);
            startedAt=Time.realtimeSinceStartupAsDouble;
            tracking=true;
            var pause=Btn(content,"",1471,18,46,43,()=>{ if(!player.MenuOpen) PauseMenu(); },"191B1DCC",White,"menu");
            pause.name="Pause";
            Notice(L("空格推进   ·   Esc 暂停   ·   F5 / F9 快速存读档","Space to advance   ·   Esc to pause   ·   F5 / F9 quick save and load"));
        }

        void Finished() => Guard(()=>Go(Page.Title));
        void QuickSave()
        {
            if (!player || !string.IsNullOrEmpty(player.Runner.Error)) return;
            saves.QuickSave(player.Playback);
            Notice(L("已快速存档","Quick save complete"));
        }

        void PauseMenu()
        {
            var p=Dialog(L("暂停","Paused"),518,506);
            Btn(p,L("继续","Resume"),32,88,454,52,Close,Mint,Dark);
            Btn(p,L("快速存档","Quick save"),32,154,454,52,()=>{QuickSave();Close();});
            Btn(p,L("读取存档","Load game"),32,220,454,52,()=>ListSaves(story,0));
            Btn(p,L("设置","Settings"),32,286,454,52,Settings);
            Btn(p,L("返回主菜单","Title screen"),32,352,454,52,()=>LeaveGame(Page.Title));
            Btn(p,L("返回游戏库","Library"),32,418,454,52,()=>LeaveGame(Page.Library));
        }

        void LeaveGame(Page dest) => Confirm(L("离开游戏","Leave game"),
            L("离开后未保存的进度会丢失。确定要离开吗？","Unsaved progress will be lost. Leave the game?"),
            L("离开","Leave"),()=>{if(dest==Page.Library)ReturnLibrary();else Go(dest);},PauseMenu,true);

        void Manage(LibraryGame game) =>
            Work(L("读取存档","Loading saves"),(_,__)=>library.Open(game.ProjectId),p=>ListSaves(p,0));

        void ListSaves(StoryProject p,int page)
        {
            var entries=saves.ForProject(p.projectId,p).OrderByDescending(s=>s.SavedUtc).ToList();
            int pages=Math.Max(1,(entries.Count+5)/6);
            page=Mathf.Clamp(page,0,pages-1);
            void Dismiss()
            {
                if (player) PauseMenu();
                else if (Current==Page.Title) Go(Page.Title);
                else Close();
            }
            var body=Dialog(L("存档管理","Saves")+"   /   "+p.release.DisplayTitle(p),962,710,Dismiss);
            if (entries.Count==0)
                Label(body,L("暂无存档","No saved games"),60,295,842,80,24,Muted,false,TextAnchor.MiddleCenter);
            int i=0;
            foreach (var e in entries.Skip(page*6).Take(6))
            {
                var row=Box(body,32,85+i++*90,898,79,Tile);
                Label(row,(e.Quick?L("快速存档","Quick"):L("普通存档","Manual"))+"   ·   "+e.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd   HH:mm:ss"),
                    18,8,626,28,16,e.Quick?Mint:Muted);
                Label(row,string.IsNullOrEmpty(e.Caption)?e.NodeId:e.Caption,18,37,626,34,19);
                Btn(row,L("读取","Load"),666,17,136,45,()=>
                {
                    if (story==null) OpenGame(p.projectId,e.Id);
                    else if (player) Confirm(L("读取存档","Load save"),L("替换当前游戏进度？","Replace current progress?"),
                        L("读取","Load"),()=>StartStory(e.Id),()=>ListSaves(p,page));
                    else StartStory(e.Id);
                },Line);
                Btn(row,"",820,17,55,45,()=>Confirm(L("删除存档","Delete save"),
                    e.SavedUtc.ToLocalTime()+"\n"+L("同时删除此槽位的备份，无法撤销。","This also removes its backup and cannot be undone."),
                    L("删除","Delete"),()=>{saves.Delete(p.projectId,e.Id);ListSaves(p,page);},()=>ListSaves(p,page),true),Line,Danger,"bin");
            }
            Label(body,entries.Count+L(" 个存档"," slots"),38,635,300,44,18,Muted);
            Pager(body,754,635,page,pages,n=>ListSaves(p,n));
        }
    }
}
