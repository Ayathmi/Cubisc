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
                var time=P.variables.Single();
                time.name="剩余时间";
                var friend=new Variable{id=ID(),name="name",type="string",stringDefault="阿夏"};
                var distance=new Variable{id=ID(),name="距离",type="float",floatDefault=1.5f,floatMin=0,floatMax=10};
                P.variables.Add(friend);
                P.variables.Add(distance);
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
                    new Step{id="reply",speaker="小满",text="再等一下吧。说好一起出发的，不能把{name}落下。"}
                });
                var choice=P.nodes.Find(n=>n.type=="Choice");
                choice.title="想好了吗？";
                choice.options[0].text="再等一会儿";
                choice.options[1].text="出门去接{name}";
                choice.options[1].effects.Add(new Effect{op="Add",var=distance.id,floatValue=-1f});
                var end=N(choice.options[0].target);end.title="相聚";end.text="你们终于等到了{name}。";
                var together=N(choice.options[1].target);
                together.title="回音";together.type="Block";together.text="";together.next=end.id;
                together.x=1026;together.y=172;end.x=1348;end.y=172;
                choice.options[0].target=choice.fallback=together.id;
                const string wait="那就再等一会儿吧。给阿夏留杯热茶。";
                const string walk="好，带上伞。阿夏离这里还有 0.5 公里。";
                together.steps.Add(new Step{id="response",speaker="芽",text="我给{name}打个电话吧。",variants={
                    new DialogueVariant{id="stay",nodeId=choice.id,optionId=choice.options[0].id,
                        text="那就再等一会儿吧。给{name}留杯热茶。"},
                    new DialogueVariant{id="pick-up",nodeId=choice.id,optionId=choice.options[1].id,
                        condition=new Test{var=distance.id,op="lt",floatValue=1f},
                        text="好，带上伞。{name}离这里还有 {距离} 公里。"}
                }});
                together.steps.Add(new Step{id="call",speaker="小满",text="还有 {距离} 公里。她说会走快点。",variants={
                    new DialogueVariant{id="near",condition=new Test{var=distance.id,op="lt",floatValue=1f},
                        text="快看，{name}就在前面！"}
                }});
                together.steps.Add(new Step{id="empty",op="SetCast"});
                together.steps.Add(new Step{id="sunset",op="SetScene",fadeOutMs=600});
                store.Save(folder,P);
                StoryTransfer.Export(P,store.DirectoryOf(folder),Path.Combine(store.Root,"Dialogue.zip"));
                section="skin";SelectOnly(block.id);EditorPage();
                revealCommand="friends";Inspector();
                await capture("StageLayout");
                Preview();
                Check(preview.SceneOpacity==0,"default fade in begins transparent");
                await Until(()=>preview.SceneOpacity>=1f,"preview fade");
                Check(preview.Focus=="芽" && preview.SceneAssetId==scene &&
                    previewStage.Find("Scene/Portrait.芽") && !previewStage.Find("Scene/Portrait.客人"),"portrait visibility");
                await capture("DialoguePreview");
                Tap(popup,"Auto");
                await Until(()=>preview?.Step?.id=="reply","auto");
                Tap(popup,"Auto");
                Check(preview.Focus=="小满" && reading.Log.Count==2 && reading.Log[1].Text.Contains("阿夏"),"auto focus");
                Tap(popup,"Log");await capture("DialogueLog");
                Tap(popup,"Line.0");
                Check(preview.Step?.id=="tea" && reading.Log.Count==1,"history jump");
                Tap(popup,"FastForward");
                await Until(()=>preview.Options.Count==2,"fast forward");
                Check(reading.Mode==ReadMode.Manual,"choice stops fast forward");
                Tap(popup,"Option."+choice.options[0].id);
                Check(preview.SpeechText==wait && reading.Log.Last().Text==wait,"choice variant");
                Tap(popup,"Rewind");
                await Until(()=>preview.Options.Count==2,"rewind");
                Check(preview.Values[time.id]==1,"choice rollback");
                Tap(popup,"Option."+choice.options[1].id);
                Check(preview.SpeechText==walk && previewStage.GetComponentsInChildren<Text>().Any(t=>t.text==walk),
                    "combined variant on stage");
                await capture("VariantPreview");
                void SetPreview(string oldValue,string next)
                {
                    var input=popup.GetComponentsInChildren<InputField>().Single(x=>x.text==oldValue);
                    input.text=next;input.onEndEdit.Invoke(next);
                }
                SetPreview("0.5","2.25");
                SetPreview("阿夏","小雨");
                Check(preview.SpeechText=="我给小雨打个电话吧。" && preview.ValueText(distance.id)=="2.25","variant fallback");
                SetPreview("2.25","0.5");
                await UniTask.NextFrame();
                Advance();
                Check(preview.SpeechText=="快看，小雨就在前面！","variable-only variant");
                Dismiss();

                gameRoot=RectAt(canvas.transform,"Game fixture",0,0,W,H);
                var game=gameRoot.gameObject.AddComponent<DialoguePlayer>();
                var storage=new StorySaveStore(store.Root);
                game.Play(P,LoadImage,storage);
                await Until(()=>game.Runner.SceneOpacity>=1f,"game fade");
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
                Check(game.Runner.SpeechText==wait,"game choice variant");
                Tap(gameRoot,"QuickLoad");
                Check(game.Runner.Step.id=="reply" && game.Playback.Log.Count==2,"quick restore");
                Tap(gameRoot,"Load");await capture("GameSave");
                var slot=storage.ForProject(P.projectId).Single(t=>!t.Quick);
                Tap(gameRoot,"Slot."+slot.Id);
                Check(game.Runner.Step.id=="tea" && game.Runner.SceneAssetId==scene && game.Runner.Cast.cast.Count==3,"manual restore");
                Tap(gameRoot,"FastForward");await Until(()=>game.Runner.Options.Count==2,"game fast");
                Tap(gameRoot,"Option."+choice.options[1].id);
                Check(game.Runner.SpeechText==walk,"game combined variant");
                Tap(gameRoot,"QuickSave");
                Tap(gameRoot,"Dialogue");
                Check(game.Runner.SpeechText=="快看，阿夏就在前面！","game variable variant");
                Tap(gameRoot,"Dialogue");
                Check(game.Runner.Ended && game.Runner.Scene.SourceCount>0 && game.Runner.Scene.SourceWeight(0)>0,"fade out starts");
                await Until(()=>game.Runner.Scene.SourceCount==0,"game fade out");
                Tap(gameRoot,"QuickLoad");
                Check(game.Runner.SpeechText==walk && game.Playback.Log.Last().Text==walk &&
                    game.Playback.Log[2].Text=="出门去接阿夏" &&
                    storage.ForProject(P.projectId,P).Single(e=>e.Quick).Caption.Contains(walk),"variant save and log");
                Tap(gameRoot,"Rewind");await Until(()=>game.Runner.Options.Count==2,"game rewind");
                Check(game.Runner.ValueText(distance.id)=="1.5","rollback float effect");
                Tap(gameRoot,"Log");Tap(gameRoot,"Line.0");
                Check(game.Runner.Step.id=="tea","game log");
                Debug.Log("CUBISC_DIALOGUE_PASS preview, visuals, game, log, rollback, manual and quick saves, typed values, variants, fades");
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
