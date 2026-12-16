#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Cubisc.Story;
using Cubisc.Transfer;
using Cubisc.Presentation;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        async UniTask CheckDialogue(Func<string,UniTask> capture)
        {
            var args=Environment.GetCommandLineArgs();
            int flag=Array.IndexOf(args,"-cubiscDialogueCheck");
            if(flag<0)return;
            string art=args[flag+1];
            void Check(bool ok,string key)
            {
                if(!ok)throw new InvalidOperationException("Dialogue check: "+key);
            }
            void Tap(Transform host,string key)
            {
                var b=host.GetComponentsInChildren<Button>().FirstOrDefault(o=>o.name==key);
                Check(b && b.interactable,key);
                b.onClick.Invoke();
            }
            async UniTask Until(Func<bool> test,string key)
            {
                float end=Time.realtimeSinceStartup+5;
                do { await UniTask.NextFrame(); if (test()) return; } while(Time.realtimeSinceStartup<end);
                throw new TimeoutException("Dialogue: "+key);
            }
            var previous=P; var previousFolder=folder;
            bool previousDirty=dirty;
            var previousSelection=current;var oldSection=section;
            RectTransform gameRoot=null;
            try
            {
                dirty=false;
                Project=TemplateStory(2,out _);
                P.title="午后的约定";
                P.variables.Single().name="剩余时间";
                P.projectId=ID();
                folder=store.Create(P);
                string Add(string file)
                {
                    var item=store.ImportAsset(folder,Path.Combine(art,file));
                    P.assets.Add(item);return item.id;
                }
                var scene=Add("scene.png");
                var a=Add("left.png");var b=Add("right.png");
                P.ui.dialogAssetId=Add("dialog.png");
                P.ui.optionAssetId=Add("option.png");
                P.ui.optionHoverAssetId=Add("hover.png");
                P.ui.fontSize=32;
                P.ui.speakerColor="FDE7B2";
                var block=N("scene");
                block.title="客厅";
                block.steps.Clear();
                block.steps.AddRange(new[]{
                    new Step{id="room",op="SetScene",assetId=scene},
                    new Step{id="friends",op="SetCast",spacing=-290,cast={
                        new Portrait{name="芽",assetId=a,height=98},
                        new Portrait{name="小满",assetId=b,height=98},
                        new Portrait{name="客人",assetId=a,state="Hidden"}
                    }},
                    new Step{id="tea",speaker="芽",text="你听，雨停了。我们还要在这里等吗？"},
                    new Step{id="reply",speaker="小满",text="再等一下吧。说好一起出发的，不能把她落下。"}
                });
                var choice=P.nodes.Find(n=>n.type=="Choice");
                choice.title="想好了吗？";
                choice.options[0].text="再等一会儿";
                choice.options[1].text="出门去接她";
                var end=N(choice.options[0].target);end.title="相聚";end.text="门铃响了。";
                var away=N(choice.options[1].target);away.title="出门";away.text="你们一起出门了。";
                store.Save(folder,P);
                StoryTransfer.Export(P,store.DirectoryOf(folder),Path.Combine(store.Root,"Dialogue.zip"));
                section="skin";SelectOnly(block.id);EditorPage();
                revealCommand="friends";Inspector();
                await capture("StageLayout");
                Preview();
                await UniTask.DelayFrame(2);
                Check(preview.Focus=="芽" && preview.SceneAssetId==scene &&
                    previewStage.Find("Scene/Portrait.芽") && !previewStage.Find("Scene/Portrait.客人"),"portrait visibility");
                await capture("DialoguePreview");
                Tap(popup,"Auto");
                await Until(()=>preview?.Step?.id=="reply","auto");
                Tap(popup,"Auto");
                Check(preview.Focus=="小满" && reading.Log.Count==2,"auto focus");
                Tap(popup,"Log");await capture("DialogueLog");
                Tap(popup,"Line.0");
                Check(preview.Step?.id=="tea" && reading.Log.Count==1,"history jump");
                Tap(popup,"FastForward");
                await Until(()=>preview.Options.Count==2,"fast forward");
                Check(reading.Mode==ReadMode.Manual,"choice stops fast forward");
                Tap(popup,"Option."+choice.options[0].id);
                Check(preview.Ended,"choice");
                Tap(popup,"Rewind");
                await Until(()=>preview.Options.Count==2,"rewind");
                Check(preview.Values.Values.Single()==1,"choice rollback");
                Dismiss();

                gameRoot=RectAt(canvas.transform,"Game fixture",0,0,W,H);
                var game=gameRoot.gameObject.AddComponent<DialoguePlayer>();
                var storage=new StorySaveStore(store.Root);
                game.Play(P,LoadImage,storage);
                await UniTask.DelayFrame(3);
                await capture("GameStage");
                Tap(gameRoot,"Save");Tap(gameRoot,"New save");
                Tap(gameRoot,"Dialogue");
                Check(game.Runner.Focus=="小满","step");
                Tap(gameRoot,"QuickSave");
                Tap(gameRoot,"Dialogue");
                Check(game.Runner.Options.Count==2,"show options");
                await UniTask.Delay(2150,ignoreTimeScale:true);
                await capture("GameOptions");
                Tap(gameRoot,"Option."+choice.options[0].id);
                Tap(gameRoot,"QuickLoad");
                Check(game.Runner.Step.id=="reply" && game.Playback.Log.Count==2,"quick restore");
                Tap(gameRoot,"Load");await capture("GameSave");
                var slot=storage.ForProject(P.projectId).Single(t=>!t.Quick);
                Tap(gameRoot,"Slot."+slot.Id);
                Check(game.Runner.Step.id=="tea" && game.Runner.SceneAssetId==scene && game.Runner.Cast.cast.Count==3,"manual restore");
                Tap(gameRoot,"FastForward");await Until(()=>game.Runner.Options.Count==2,"game fast");
                Tap(gameRoot,"Option."+choice.options[1].id);
                Tap(gameRoot,"Rewind");await Until(()=>game.Runner.Options.Count==2,"game rewind");
                Tap(gameRoot,"Log");Tap(gameRoot,"Line.0");
                Check(game.Runner.Step.id=="tea","game log");
                Debug.Log("CUBISC_DIALOGUE_PASS preview, visuals, game, log, rollback, manual and quick saves");
            }
            finally
            {
                if(gameRoot){gameRoot.gameObject.SetActive(false);Destroy(gameRoot.gameObject);}
                Dismiss();ReleaseImages();
                Project=previous; folder=previousFolder;dirty=previousDirty;
                SelectOnly(previousSelection);section=oldSection;
                EditorPage();
            }
        }
    }
}
#endif
