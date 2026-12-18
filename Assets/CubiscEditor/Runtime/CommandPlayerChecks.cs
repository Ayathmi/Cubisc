#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        async UniTask CheckCommandLayers(Func<string,UniTask> capture)
        {
            void Require(bool ok,string test)
            {
                if(!ok)throw new InvalidOperationException("Command check failed: "+test);
            }
            var original=P;
            var origin=current;
            var oldUndo=undo.ToArray();var oldRedo=redo.ToArray();
            var before=baseline;
            bool unsaved=dirty;
            try
            {
                Project=JsonConvert.DeserializeObject<StoryProject>(ToJson(original));
                var block=P.nodes.First(n=>n.type=="Block");
                string id=block.id;
                SelectOnly(id);
                block.steps.Clear();
                string folderId=StoryGraph.PackCommand(block,0,0,"场景切换");
                var sequence=new Board{id=ID(),name="远景",durationMs=9000};
                P.boards.Add(sequence);
                block.steps.AddRange(new[]{
                    new Step{id="clear",op="HideCG"},
                    new Step{id="stop",op="StopVideo"},
                    new Step{id="mute",op="StopAudio",lane="All"},
                    new Step{id="play",op="PlayStoryboard",boardId=sequence.id,background=true},
                    new Step{id="hold",op="Say",text="先让分镜在后台播放。"},
                    new Step{id="end",op="StopStoryboard"},
                    new Step{id="after",op="Say",text="分镜已停止。"}
                });
                baseline=EditSnapshot(P);
                revealCommand=folderId;
                RefreshGraph();
                await UniTask.Delay(270,ignoreTimeScale:true);
                RectTransform Header(string key)=>(RectTransform)inspectorContent.Find("Command."+key);
                void Drag(string key,string target,float y)
                {
                    Canvas.ForceUpdateCanvases();
                    var row=Header(key);
                    var input=row.GetComponent<Gesture>();
                    var evt=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
                    evt.position=evt.pressPosition=row.TransformPoint(new Vector3(34,-18,0));
                    input.OnBeginDrag(evt);
                    evt.position=Header(target).TransformPoint(new Vector3(36,-y,0));
                    input.OnDrag(evt);input.OnEndDrag(evt);
                }
                Drag("clear",folderId,18);
                Require(block.steps[1].commandId==folderId,"drag into empty folder");
                Drag("stop",folderId,18);
                Require(block.steps[2].commandId==folderId,"append to folder");
                Drag("stop","clear",4);
                Require(block.steps[1].id=="stop","reorder");
                Drag("clear",folderId,3);
                Require(block.steps[0].id=="clear" && block.steps[0].commandId=="","drag out");
                History(false);
                Require(N(id).steps[2].commandId==folderId,"undo");
                block=N(id);
                dirty=false;
                revealCommand=folderId;
                Inspector();
                await capture("CommandGroup");
                AddStep(block);
                var buttons=popup.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Insert.")).ToArray();
                Require(buttons.Length==Ops.Length && buttons.All(b=>b.GetComponent<TipTarget>()),"command tips");
                buttons.First(b=>b.name=="Insert.StopStoryboard").GetComponent<TipTarget>().OnPointerEnter(new PointerEventData(EventSystem.current));
                await WaitForTooltip();
                Require(helpCard,"command tooltip visible");
                await capture("CommandPicker");
                Dismiss();
                Preview(id);
                await UniTask.NextFrame();
                Require(preview.Step?.id=="hold" && activeBoard!=null && preview.BackgroundBoard!=null,"background cue");
                dialogue.FinishTyping();Advance();
                Require(preview.Step?.id=="after" && activeBoard==null && boardSound==null && preview.BackgroundBoard==null,"interrupt cue");
                Dismiss();
                string[] args=Environment.GetCommandLineArgs();
                int fixture=Array.IndexOf(args,"-cubiscFilmCheck");
                if(fixture>=0)
                {
                    var movie=store.ImportAsset(folder,args[fixture+1]);
                    var cover=store.ImportAsset(folder,System.IO.Path.Combine(store.Root,"CommandGroup.png"));
                    P.assets.Add(movie);P.assets.Add(cover);
                    block.steps.Clear();
                    block.steps.AddRange(new[]{
                        new Step{id="cover",op="ShowCG",assetId=cover.id},
                        new Step{id="movie",op="PlayVideo",background=true,assetId=movie.id},
                        new Step{id="one",op="Say",text="播放中"},
                        new Step{id="clear",op="HideCG"},
                        new Step{id="two",op="Say",text="清空背景"},
                        new Step{id="stop",op="StopVideo"},
                        new Step{id="three",op="Say",text="视频已停止"}
                    });
                    Preview(id);
                    float deadline=Time.realtimeSinceStartup+10;
                    while(!film.enabled && Time.realtimeSinceStartup<deadline)await UniTask.NextFrame();
                    Require(preview.Step?.id=="one" && dialogue.CgImage.enabled && player && film.enabled,"movie decoded behind dialogue");
                    var live=player;
                    dialogue.FinishTyping();Advance();
                    Require(preview.Step?.id=="two" && !dialogue.CgImage.enabled && player==live,"persistent video across CG hide");
                    await UniTask.NextFrame();
                    dialogue.FinishTyping();Advance();
                    Require(preview.Step?.id=="three" && !player && preview.BackgroundVideo==null,"interrupt video");
                    Dismiss();
                    await CheckCgAuthoring(block, cover, capture);
                }
                Debug.Log("CUBISC_COMMAND_LAYERS_PASS");
            }
            finally
            {
                Dismiss();
                Project=original;baseline=before;dirty=unsaved;
                undo.Clear();undo.AddRange(oldUndo);redo.Clear();redo.AddRange(oldRedo);
                SelectOnly(origin);RefreshGraph();
            }
        }

        async UniTask CheckCgAuthoring(Node block, Media source, Func<string,UniTask> capture)
        {
            void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("CG check failed: " + name);
            }
            void Tap(Transform root, string name)
            {
                var b = root.GetComponentsInChildren<Button>().FirstOrDefault(item => item.name == name);
                Check(b, name);
                b.onClick.Invoke();
            }
            var args = Environment.GetCommandLineArgs();
            int art = Array.IndexOf(args, "-cubiscDialogueCheck");
            if (art >= 0)
            {
                source = store.ImportAsset(folder, System.IO.Path.Combine(args[art + 1], "scene.png"));
                if (!P.assets.Exists(a => a.id == source.id)) P.assets.Add(source);
            }
            var show = new Step { id = "cg.show", op = "ShowCG" };
            var hide = new Step { id = "cg.hide", op = "HideCG" };
            block.steps.Clear();
            block.steps.AddRange(new[] { show, new Step { id="cg.line", text="灯亮了。" },
                hide, new Step { id="cg.after", text="画面消失了。" } });
            revealCommand = show.id;
            baseline = EditSnapshot(P);
            RefreshGraph();
            Tap(inspectorContent, "CG.Image");
            await capture("CGPicker");
            Tap(popup, "Image." + source.id);
            Check(show.assetId == source.id, "select thumbnail");
            Tap(inspectorContent, "CG.Preset." + show.id);
            Tap(popup, CgPresetName("Checker"));
            var field = inspectorContent.GetComponentsInChildren<InputField>().Single(f => f.name == "Duration.Seconds");
            field.onEndEdit.Invoke("0.8");
            Tap(inspectorContent, "CG.Preset." + hide.id);
            Tap(popup, CgPresetName("Vertical"));
            Check(show.cgTransition == "Checker" && show.durationMs == 800 && hide.cgTransition == "Vertical" &&
                hide.durationMs == 500, "independent transitions");
            await capture("CGSettings");
            foreach (var mode in new[] { "Checker", "Brush", "Black", "White", "Radial", "Horizontal", "Vertical" })
            {
                show.cgTransition = hide.cgTransition = mode;
                Preview(block.id, show.id);
                frozen = true;
                dialogue.TickScene(.4f);
                dialogue.FinishTyping();
                var layer = dialogue.CgImage;
                Check(layer.enabled && layer.material.IsKeywordEnabled("CUBISC_CG") &&
                    layer.material.GetVector("_Effects").y == .5f && preview.Cg.Preset == mode, "enter " + mode);
                if (mode == "Checker" || mode == "Brush") await capture("CG" + mode);
                dialogue.TickScene(.4f);
                Check(layer.enabled && !preview.Cg.Playing && layer.texture == LoadImage(source.id), "settled " + mode);
                preview.Advance();
                RenderPreview(false);
                frozen = true;
                dialogue.TickScene(.25f);
                Check(preview.Cg.PreviousId == source.id && dialogue.CgImage.enabled &&
                    dialogue.CgImage.material.GetVector("_Effects").w == 0, "exit " + mode);
                dialogue.TickScene(.25f);
                Check(!dialogue.CgImage.enabled && !preview.Cg.Playing, "hidden " + mode);
                Dismiss();
            }
            Debug.Log("CUBISC_CG_PASS thumbnail picker, seconds, 7 entrances and exits");
        }
    }
}
#endif
