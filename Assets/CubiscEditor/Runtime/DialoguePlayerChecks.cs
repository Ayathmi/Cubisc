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
                P.release = new ReleaseInfo
                {
                    developer = "Cubisc", description = "雨刚停，朋友还在路上。是再等一会儿，还是出门去接她？",
                    coverAssetId = scene, iconAssetId = a, backgroundAssetId = scene,
                    titleColor = "704D54", logoY = 223, logoX = 975,
                    buttonAssetId = P.ui.optionAssetId, buttonHoverAssetId = P.ui.optionHoverAssetId,
                    buttonWidth = 480, buttonHeight = 67, buttonGap = 14, buttonY = 615
                };
                var block=N("scene");
                block.title="客厅";
                block.steps.Clear();
                block.steps.AddRange(new[]{
                    new Step{id="room",op="SetScene",assetId=scene},
                    new Step{id="friends",op="SetCast",spacing=-290,cast={
                        new Portrait{name="芽",assetId=a,height=98,offsetY=-38,enter="Left",enterMs=550,exit="Left",exitMs=450},
                        new Portrait{name="小满",assetId=b,height=95,offsetY=24,enter="Right",enterMs=650,exit="Right",exitMs=600},
                        new Portrait{name="客人",assetId=a,state="Hidden"}
                    }},
                    new Step{id="tea",speaker="芽",text="你听，<color=#6BE1DF><b>雨停了</b></color>。我们还要在这里等吗？"},
                    new Step{id="hop",op="AnimatePortrait",actorName="小满",animation="Jump",durationMs=480},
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
                together.steps.Add(new Step{id="quiet",text="门轻轻地合上了。窗外传来熟悉的脚步声。"});
                together.steps.Add(new Step{id="sunset",op="SetScene",fadeOutMs=600});
                store.Save(folder,P);
                string gamePath = Path.Combine(store.Root,"Dialogue.cubisc");
                StoryTransfer.Export(P,store.DirectoryOf(folder),gamePath);
                StoryTransfer.Export(P,store.DirectoryOf(folder),Path.Combine(store.Root,"Dialogue.zip"));
                var release = StoryTransfer.Inspect(gamePath).release;
                Check(release.coverAssetId == scene && release.buttonHeight == 67 && release.titleColor == "704D54" &&
                    release.DisplayTitle(P) == P.title && release.ValidLayout(), "release package round trip");
                section="release";menuTab=false;EditorPage();
                Check(ReferencesFor("asset", scene).Count == 3, "menu references");
                await capture("ReleaseDetails");
                Tap(sidebar, "Release.MenuTab");
                Check(sidebar.GetComponentsInChildren<InputField>().Any(f=>f.name=="Release.ButtonY"),"menu control");
                await capture("ReleaseMenu");
                Tap(sidebar, "Release.Preview");
                var surface = popup.GetComponentsInChildren<RectTransform>().Single(i=>i.name=="Release.PreviewCanvas");
                Check(surface.Find("ReleaseMenu.Title").GetComponent<Text>().text == P.title &&
                    surface.Find("ReleaseMenu.0/Art").GetComponent<RawImage>().texture == LoadImage(P.ui.optionAssetId) &&
                    surface.Find("ReleaseMenu.4"),"menu rendering");
                await capture("ReleasePreview"); Dismiss();
                Tap(sidebar,"Release.Export");
                Check(new[]{"Game","Zip","Test"}.All(mode=>popup.GetComponentsInChildren<Button>()
                    .Any(control=>control.name=="Export."+mode)), "export choices");
                await capture("ReleaseExport"); Dismiss();
                Debug.Log("CUBISC_RELEASE_060_PASS custom menu, preview, references, dual-format export");
                section="skin";SelectOnly(block.id);EditorPage();
                revealCommand="friends";Inspector();
                await capture("StageLayout");
                Preview();
                Check(dialogue.Typing && dialogue.VisibleCharacters==0,"typewriter starts hidden");
                Check(preview.SceneOpacity==0,"default fade in begins transparent");
                var left=previewStage.Find("Scene/Portrait.芽").GetComponent<RawImage>();
                var right=previewStage.Find("Scene/Portrait.小满").GetComponent<RawImage>();
                float entryX=left.rectTransform.anchoredPosition.x;
                Check(left.color.a==0 && right.color.a==0,"enter starts transparent");
                await Until(()=>preview.SceneOpacity>=1f && !preview.Portraits.Playing,"preview fades");
                var stageHeight=previewStage.rect.height;
                Check(left.color.a==1 && left.rectTransform.anchoredPosition.x>entryX &&
                    Mathf.Abs(left.rectTransform.anchoredPosition.y+38f/1080*stageHeight)<.1f &&
                    Mathf.Abs(right.rectTransform.anchoredPosition.y-(24f/1080-.035f)*stageHeight)<.1f,"offset with portrait focus");
                Check(preview.Focus=="芽" && preview.SceneAssetId==scene &&
                    previewStage.Find("Scene/Portrait.芽") && !previewStage.Find("Scene/Portrait.客人"),"portrait visibility");
                await Until(()=>!dialogue.Typing,"rich typewriter completes");
                Check(!checkpoints.Last().name.Contains("<color"),"plain route caption");
                Check(dialogue.CharacterCount=="你听，雨停了。我们还要在这里等吗？".Length,"TMP markup excluded");
                await capture("DialoguePreview");
                // Repeat the same shot with the untransformed timeline layer in the background slot.
                var scenery = (RectTransform)previewStage.Find("Scene");
                var background = scenery.Find("Background").GetComponent<RawImage>();
                var still = new Board { clips = { new Clip { id="compare", assetId=scene, durationMs=1800 } } };
                using (var monitor = CreateMonitor(still, scenery))
                {
                    monitor.Draw(0,false);
                    scenery.Find("Program").SetAsFirstSibling();
                    var layer = scenery.Find("Program/Layer compare").GetComponent<RawImage>();
                    Check(layer.uvRect==background.uvRect && layer.rectTransform.rect.size==background.rectTransform.rect.size,
                        "shared framing");
                    background.enabled = false;
                    await capture("MatchingStoryboard");
                    background.enabled = true;
                }
                Tap(popup,"Preview.RichHelp");await capture("RichHelp");Tap(popup,"Close");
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
                Check(preview.SpeechText==walk && previewStage.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t=>t.text==walk),
                    "combined variant on stage");
                await Until(()=>!dialogue.Typing,"variant printed");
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
                dialogue.FinishTyping();Advance();
                Check(preview.SpeechText=="快看，小雨就在前面！","variable-only variant");
                await UniTask.NextFrame();
                dialogue.FinishTyping();Advance();
                Check(preview.Portraits.Playing && preview.Step.id=="quiet" &&
                    !previewStage.Find("Dialogue/Speaker") && !previewStage.Find("Dialogue/Accent"),"preview prose during exit");
                await Until(()=>!preview.Portraits.Playing,"preview portrait exit");
                Check(!previewStage.GetComponentsInChildren<RawImage>().Any(i=>i.enabled && i.name.StartsWith("Portrait.")),
                    "departed portraits released");
                await capture("UnnamedDialogue");
                Dismiss();

                gameRoot=RectAt(canvas.transform,"Game fixture",0,0,W,H);
                var game=gameRoot.gameObject.AddComponent<DialoguePlayer>();
                var storage=new StorySaveStore(store.Root);
                game.Play(P,LoadImage,storage);
                void NextGame()
                {
                    if(game.Typing)
                    {
                        var before=game.Runner.Step;
                        Tap(gameRoot,"Dialogue");
                        Check(!game.Typing && game.Runner.Step==before,"first click completes text");
                    }
                    Tap(gameRoot,"Dialogue");
                }
                await Until(()=>game.Runner.SceneOpacity>=1f && !game.Runner.Portraits.Playing,"game fade");
                await capture("GameStage");
                Tap(gameRoot,"Save");Tap(gameRoot,"New save");
                NextGame();
                Check(game.Runner.Focus=="小满","step");
                Tap(gameRoot,"QuickSave");
                NextGame();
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
                NextGame();
                Check(game.Runner.SpeechText=="快看，阿夏就在前面！","game variable variant");
                NextGame();
                Check(game.Runner.Step.id=="quiet" && game.Runner.Portraits.Playing &&
                    !gameRoot.GetComponentsInChildren<Text>().Any(t=>t.name=="Speaker" || t.text=="旁白" || t.text=="Narrator"),
                    "game prose, no fallback name");
                Tap(gameRoot,"Log");
                var row=gameRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Line.5");
                Check(!row.transform.Find("Speaker") && row.transform.Find("Body"),"prose in log");
                Tap(gameRoot,"Line.5");
                Check(game.Runner.Portraits.Playing,"history resumes motion");
                await Until(()=>!game.Runner.Portraits.Playing,"game exit");
                NextGame();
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
                Debug.Log("CUBISC_DIALOGUE_PASS preview, game, rollback, saves, typed values, variants, fades, portrait Y, entrances, exits, nameless lines and log");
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
