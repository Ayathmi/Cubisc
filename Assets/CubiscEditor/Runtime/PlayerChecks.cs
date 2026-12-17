#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Cubisc.Story;
using Cubisc.Transfer;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        async UniTask WaitForTooltip()
        {
            // A hidden swapchain can take longer than the hover delay to render a frame.
            // Check the actual panel after Update instead of waking before the first eligible Update.
            float deadline = Time.realtimeSinceStartup + 2;
            while (!helpCard && Time.realtimeSinceStartup < deadline)
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
        }

        // Opt-in Player regression check. Never use the author's workspace or open external programs.
        async UniTask RunSelfCheck()
        {
            void Expect(bool ok,string what)
            {
                if(!ok)throw new InvalidOperationException("Check failed: "+what);
            }
            void Click(string caption)
            {
                var b=canvas.GetComponentsInChildren<Button>().FirstOrDefault(x=>x.name==caption);
                Expect(b!=null,"missing button "+caption);
                b.onClick.Invoke();
            }
            async UniTask Capture(string name)
            {
                // A hidden Win32 swapchain can return an all-black back buffer.
                // Send the same canvas to a temporary camera target for this frame.
                var camera=Camera.main;
                var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
                var oldTarget=camera.targetTexture;
                var screen=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    camera.targetTexture=target;
                    canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=2;
                    await UniTask.Delay(410,ignoreTimeScale:true);
                    // Unity skips the automatic render loop for a hidden native window.
                    Canvas.ForceUpdateCanvases();
                    Expect(!canvas.GetComponentInChildren<Shadow>(true),"UGUI shadow in "+name);
                    Expect(!canvas.GetComponentsInChildren<Image>(true).Any(i=>i.name=="shadow" ||
                        (i.sprite && i.sprite.texture && i.sprite.texture.name=="shadow")),"bitmap shadow in "+name);
                    camera.Render();
                    var active=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=target;
                        screen.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                        screen.Apply(false,false);
                    }
                    finally{RenderTexture.active=active;}
                    var px=screen.GetPixel(30,30);
                    if(px.r+px.g+px.b<=.005f)
                    {
                        Debug.LogWarning("CUBISC_EMPTY_FRAME "+name+" "+target.width+"x"+target.height);
                        return;
                    }
                    File.WriteAllBytes(Path.Combine(store.Root,name+".png"),screen.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture=oldTarget;
                    canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                    RenderTexture.ReleaseTemporary(target);Destroy(screen);
                }
            }
            try
            {
                await UniTask.NextFrame();
                Debug.Log("CUBISC_CHECK_ROOT "+store.Root);
                Expect(Application.version==StudioVersion,"Studio version "+Application.version);
                Expect(!Resources.Load<Texture2D>("CubiscUI/shadow"),"unused shadow texture in Resources");
                English=false;Home();
                await Capture("Home");
                var homeLabels=page.GetComponentsInChildren<Text>();
                Expect(homeLabels.Any(t=>t.text=="教学案例")&&homeLabels.Any(t=>t.text=="STUDIO "+StudioVersion),"home copy");
                var disposable=store.Create(NewStory("删除项目测试"));
                Home();Click("Project.Delete."+disposable);Click("取消");
                Expect(Directory.Exists(store.DirectoryOf(disposable)),"cancel project deletion");
                Click("Project.Delete."+disposable);await Capture("ProjectDeletion");Click("删除");
                Expect(!Directory.Exists(store.DirectoryOf(disposable)),"confirmed project deletion");
                Expect(types.Length==7&&!types.Contains("Call")&&!types.Contains("Return"),"authoring types");
                Expect(Explorer.PickDirectory(store.Root,true)==store.Root,"Explorer COM directory round trip");
                var strip=canvas.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Templates");
                var startX=strip.anchoredPosition.x;
                Click("next");await UniTask.Delay(400,ignoreTimeScale:true);
                Expect(strip.anchoredPosition.x<startX-50,"animated template carousel");Click("back");
                await CheckUnityAudio();
                for(int i=0;i<types.Length;i++)
                {
                    var template=TemplateStory(i,out string focusId);
                    var errors=StoryGraph.Validate(template);
                    Expect(errors.Count==0,"template "+i+" "+string.Join(", ",errors));
                    var run=new StoryRunner(template);
                    for(int n=0;n<24&&!run.Ended;n++)
                    {
                        if(run.Options.Count>0)run.Choose(run.Options[0].id);else run.Advance();
                    }
                    Expect(run.Ended&&run.Error.Length==0,"template route "+i);
                }
                Click("Template.Choice");await Capture("Template");Click("创建案例副本");
                Expect(P!=null&&Focused.type=="Choice","template");
                string dir=folder;
                var choice=Focused;branchView=true;RefreshGraph();
                Expect(mapLines.lines.Count>=4,"minimap links");
                await Capture("StoryGraph");
                Expect(!tools.GetComponentsInChildren<Button>().Single(b=>b.name=="back").interactable,"main back disabled");
                var beforeZoom=zoom;
                ZoomAt(new Vector2(WorkWidth,viewH)*.5f,.85f);
                Expect(cameraTween.IsActive&&zoom==beforeZoom,"zoom starts as a tween");
                await UniTask.Delay(370,ignoreTimeScale:true);
                Expect(zoom<beforeZoom&&!cameraTween.IsActive,"zoom completed");
                Fit();
                foreach(var icon in new[]{"save","check","export","language"})
                {
                    var button=page.GetComponentsInChildren<Button>().Single(x=>x.name=="Toolbar."+icon);
                    Expect(button.GetComponentInChildren<Text>()==null&&button.GetComponent<TipTarget>(),icon+" icon and tooltip");
                }
                Help();
                Expect(popup.GetComponentsInChildren<Button>().Length==1 &&
                    popup.GetComponentsInChildren<RectTransform>().Count(t=>t.name=="Keycap")>12,"read only shortcuts");
                await Capture("GraphKeys");
                var guide=popup.GetComponentInChildren<ScrollRect>();
                var feather=guide.GetComponentInChildren<Cubisc.Presentation.ScrollFeather>();
                Expect(feather&&!feather.raycastTarget&&!feather.Top,"top of shortcuts");
                if(guide.content.rect.height>guide.viewport.rect.height+2)
                {
                    Expect(feather.Bottom,"more shortcuts below");
                    guide.verticalNormalizedPosition=0;
                    await UniTask.DelayFrame(3);
                    Expect(feather.Top&&!feather.Bottom,"end of shortcuts");
                }
                Dismiss();
                await CheckCommandLayers(Capture);
                await CheckStageAuthoring(Capture);
                await CheckTypedAuthoring(Capture);
                await CheckDialogue(Capture);
                Expect(!detail.GetComponentsInChildren<Gesture>().Any(g=>g.name=="Inspector header"),"fixed inspector");
                var panBefore=pan;var card=cards[current];
                float xBefore=Focused.x;
                var gesture=card.GetComponent<Gesture>();
                var evt=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Middle,position=card.position,pressPosition=card.position};
                gesture.OnPointerDown(evt);gesture.OnBeginDrag(evt);evt.delta=new Vector2(48,0);evt.position+=evt.delta;
                gesture.OnDrag(evt);gesture.OnEndDrag(evt);
                Expect(pan.x>panBefore.x&&Focused.x==xBefore,"middle drag pans only");pan=panBefore;TransformGraph();
                Click("fold");Expect(collapsed&&sidebarTween.IsActive&&sidebar.gameObject.activeSelf,"animated collapse");
                await UniTask.Delay(340,ignoreTimeScale:true);
                Expect(!sidebar.gameObject.activeSelf&&Mathf.Approximately(viewport.anchoredPosition.x,63),"collapse");
                Click("fold");Expect(!collapsed&&sidebarTween.IsActive,"animated expand");
                await UniTask.Delay(340,ignoreTimeScale:true);
                Expect(Mathf.Approximately(viewport.anchoredPosition.x,330),"expand");
                await UniTask.DelayFrame(3);
                var context=viewport.GetComponent<Gesture>();
                evt.button=PointerEventData.InputButton.Right;
                evt.position=evt.pressPosition=(Vector2)viewport.position+new Vector2(362,-156)*scale;
                context.OnPointerDown(evt);context.OnPointerClick(evt);
                Expect(modal&&palette,"right click");
                var target=palette.GetComponentsInChildren<TipTarget>().First(t=>t.gameObject.name=="Create.If");
                target.OnPointerEnter(evt);
                await WaitForTooltip();
                Expect(helpCard,"rich tooltip");
                await Capture("Hint");Dismiss();
                Click("添加节点");await Capture("AddPanel");Dismiss();
                section="audio";EditorPage();await Capture("Audio");
                Expect(sidebar.GetComponentsInChildren<Text>().Count(t=>t.text.Contains("队列中"))==3,"queue captions");
                section="boards";EditorPage();Expect(sidebar.GetComponentsInChildren<Text>().Any(t=>t.text=="无分镜")&&
                    sidebar.GetComponentsInChildren<Image>().Any(i=>i.name=="movie"),"empty board library");
                section="graph";EditorPage();
                ProjectSettingsDialog();
                var fields=popup.GetComponentsInChildren<InputField>();
                string versionLabel="RC / 内部试用 #"+new string('2',76);
                fields[1].text=versionLabel;Click("应用");
                Expect(P.contentVersion==versionLabel&&!page.GetComponentsInChildren<Text>().Single(t=>t.name=="Project.Version").GetComponent<Button>(),"free-form static version");
                Save();var rev=P.revisionId;Save();Expect(P.revisionId>rev,"revision");
                var field=detail.GetComponentsInChildren<InputField>().First(f=>f.text==Focused.title);
                string name=Focused.title;
                field.onEndEdit.Invoke("New");Expect(Focused.title=="New","edit");
                field.onEndEdit.Invoke(name);Expect(Focused.title==name,"restore edit");
                var refs=ReferencesFor("var",P.variables[0].id);Expect(refs.Count==2,"condition and effect references");
                ConfirmRemoval("变量","燃料",refs,()=>{P.variables.Clear();Commit();});
                await Capture("References");Click("删除");Expect(P.variables.Count==0,"remove");
                History(false);Expect(P.variables.Count==1,"restore deletion");
                choice=Focused;
                var a=N("scene");SelectOnly(a.id);selected.Add(choice.id);
                CopySelection();PasteAt(graphClipboard,new Vector2(380,500));
                Expect(selected.Count==2&&selected.Contains(Focused.next)&&Focused.id!="scene"&&P.nodes.Count==7,"multi paste");
                History(false);Expect(P.nodes.Count==5,"undo aggregate paste");
                SelectOnly("scene");CutSelection();Expect(N("scene")==null&&N("start").next=="","cut node");
                PasteAt(graphClipboard,new Vector2(382,200));
                Expect(N("start").next=="scene"&&Focused.id=="scene","move restores connections");
                selected.Add(choice.id);Pack();
                string sub=current;Expect(Focused.type=="Subgraph"&&inputs[sub].Count==1&&ports[sub].Count==3,"ports");
                Locate(Focused);Click("存为子图资产");Click("确定");
                var asset=P.subgraphs.Single();Expect(N(sub).prefabId==asset.id,"asset linked");
                section="assets";EditorPage();
                Click("Assets.Subgraphs");Click("Assets.Media");
                Expect(subgraphsCollapsed&&mediaCollapsed&&!sidebar.GetComponentsInChildren<Button>().Any(b=>b.name=="实例化"),"fold asset sections");
                Click("Assets.Media");Click("Assets.Subgraphs");Click("实例化");
                Expect(Focused.id!=sub&&Focused.prefabId==asset.id&&inputs[current].Count==1&&ports[current].Count==3,"prefab ports");
                Fit();Clear(toast);await Capture("SubgraphAssets");
                History(false);section="graph";EditorPage();Locate(N(sub));
                Click("进入子图");Expect(cards.Count==2&&Breadcrumb().EndsWith("/主图/子图"),"nested graph");
                Expect(tools.GetComponentsInChildren<Button>().Single(btn=>btn.name=="back").interactable,"nested back enabled");
                EnterGroup("");Locate(N(sub));Click("解包");Expect(cards.Count==5,"unpack");
                var upstream=StoryGraph.Edges(N("start")).First();
                AddMenu(new Vector2(420,430),upstream);
                await Capture("NodeMenu");Click("Create.Block");
                Expect(N("start").next==current,"new node from output");
                History(false);
                AddMenu(new Vector2(200,480),null,"scene");
                await Capture("InputMenu");Click("Create.Block");
                Expect(Focused.next=="scene","new node from input");History(false);
                var bladeTest=new[]{new Vector2(50,-50),new Vector2(50,50)};
                Expect(HitCable(Vector2.zero,new Vector2(100,0),bladeTest),"wire cut");
                Save();ReturnHome();OpenProject(dir);
                var scene=N("scene");var b=new Board{id=ID(),name="开场",durationMs=2400};
                P.boards.Add(b);
                scene.steps.Add(new Step{id=ID(),op="DialogVisibility",value=0});
                var play=new Step{id=ID(),op="PlayStoryboard",boardId=b.id,wait="true"};
                scene.steps.Add(play);scene.steps.Add(new Step{id=ID(),op="DialogVisibility",value=1});
                StoryGraph.PackCommand(scene,1,3,"特写");
                SetBoardName(b,"灯塔 · 开场");Expect(play.boardId==b.id&&b.DisplayName=="灯塔 · 开场","stable board");
                Commit();Save();
                Timeline(b,scene,play,1200);await Capture("Timeline");
                Click("60 fps");
                var rates=cut.menu.GetComponentsInChildren<Button>().Where(t=>t.name.EndsWith(" fps")).ToArray();
                Expect(rates.Length==4&&rates.Select(x=>x.transform.localPosition.y).Distinct().Count()==4,"four frame rate options");
                CloseFilmMenu();
                Click("从此处播放");
                Expect(simulated&&preview.ElapsedMs==1200&&activeBoard!=null&&!preview.DialogVisible,"scrub");
                Dismiss();
                Preview();await UniTask.NextFrame();dialogue?.FinishTyping();Advance();frozen=true;
                Expect(activeBoard!=null&&!preview.DialogVisible,"hide dialogue");
                await UniTask.NextFrame();dialogue?.FinishTyping();Advance();Expect(preview.DialogVisible&&preview.Options.Count==2,"restore dialogue");
                var saves=new StorySaveStore(store.Root);
                var slot=saves.Save(preview);var copy=new StoryRunner(P);saves.Load(copy,slot);
                Dismiss();
                string zip=Path.Combine(store.Root,"Lighthouse.zip");
                StoryTransfer.Export(P,store.DirectoryOf(dir),zip);ImportPackage(zip);
                Expect(dir!=folder&&P.nodes.Count==5&&P.boards.Count==1&&P.boards[0].id==b.id&&
                    P.boards[0].name==b.name&&P.subgraphs.Single().id==asset.id,"round trip");
                Clear(toast);English=true;Redraw();Expect(TypeName(2)=="Choice","locale");await Capture("GraphEnglish");
                English=false;Redraw();
                await CheckTimelineFrames(Capture);
                ReturnHome();
                Debug.Log("CUBISC_STUDIO_SELF_CHECK_PASS");
                Application.Quit(0);
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                Application.Quit(2);
            }
        }
    }
}
#endif
