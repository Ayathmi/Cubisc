using System;
using System.Collections.Generic;
using Cubisc.Story;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Presentation
{
    /// <summary>Game-specific video, storyboard and audio integration. Return true while waiting.</summary>
    public interface IDialogueMedia
    {
        bool Present(StoryRunner runner, RectTransform mediaLayer, bool restoring);
        void Pause(bool pause);
        void Stop();
    }

    /// <summary>Attach to a stretched RectTransform below a Canvas with a GraphicRaycaster.</summary>
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public sealed class DialoguePlayer : MonoBehaviour
    {
        [SerializeField] TextAsset projectJson;
        [SerializeField, HideInInspector] string[] imageIds;
        [SerializeField, HideInInspector] Texture2D[] images;
        [SerializeField] Font font;
        [SerializeField] bool english;
        [SerializeField] MonoBehaviour mediaAdapter;
        [SerializeField, Min(.1f)] float autoDelay=1.5f;
        [SerializeField, Min(0f)] float secondsPerCharacter=.065f;
        [SerializeField, Min(.04f)] float fastDelay=.14f;

        StoryProject project;
        StorySaveStore saves;
        Func<string,Texture2D> loader;
        DialogueControls controls;
        DialogueStage view;
        RectTransform root, surface, mediaLayer;
        Text notice;
        Font generated;
        Vector2 size;
        float until, clock, duration;
        bool awaitingHost;
        int rendered;
        IDialogueMedia Media => mediaAdapter ? mediaAdapter as IDialogueMedia : null;
        string L(string zh, string en) => english ? en : zh;
        public DialoguePlayback Playback { get; private set; }
        public StoryRunner Runner => Playback?.Runner;
        public bool MenuOpen => controls?.IsOpen==true;
        public event Action Finished;

        public void Configure(TextAsset json, string[] ids, Texture2D[] textures)
        {
            if(!json || ids==null || textures==null || ids.Length!=textures.Length)
                throw new ArgumentException("Invalid dialogue assets");
            projectJson=json; imageIds=ids; images=textures;
        }

        void Start()
        {
            if (Playback!=null || !projectJson) return;
            var source=JsonConvert.DeserializeObject<StoryProject>(projectJson.text);
            var table=new Dictionary<string,Texture2D>();
            for (int i=0;i<(imageIds?.Length??0);++i) table[imageIds[i]]=images[i];
            Play(source, id=>table.TryGetValue(id,out var image)?image:null);
        }

        public void Play(StoryProject story, Func<string,Texture2D> resolveImage, StorySaveStore storage=null)
        {
            var errors=StoryGraph.Validate(story);
            if (errors.Count!=0) throw new ArgumentException(string.Join("\n",errors));
            if(Playback!=null) Media?.Stop();
            project=story;
            loader=resolveImage;
            saves=storage??new StorySaveStore(Application.persistentDataPath);
            if(!font)
            {
                generated=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC","Noto Sans SC","Droid Sans Fallback","Arial"},24);
                font=generated?generated:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            Playback=new DialoguePlayback(story) {
                AutoSeconds=autoDelay,SecondsPerCharacter=secondsPerCharacter,FastSeconds=fastDelay
            };
            root=(RectTransform)transform;
            if(!surface)
            {
                surface=DialogueControls.Rect(root,"Cubisc Dialogue",0,0,0,0);
                DialogueControls.Fill(surface,new Color32(15,15,15,255));
            }
            if(!mediaLayer)
            {
                mediaLayer=DialogueControls.Rect(root,"Media",0,0,0,0);
            }
            Show(false);
        }

        public void Advance()
        {
            if(Playback==null||MenuOpen||Runner.Options.Count!=0)return;
            Playback.SetMode(ReadMode.Manual);
            if(Runner.Ended){Finished?.Invoke();return;}
            Next();
        }

        void Next()
        {
            Runner.Advance();
            Show(false);
        }

        void Choose(string id,long visit)
        {
            if(!MenuOpen && (Playback.Choose(id,visit)||Runner.Error.Length!=0)) Show(false);
        }

        void Restore()
        {
            Media?.Stop();
            Show(true);
        }

        // A host completing a delayed playback must echo the originating step and visit.
        public void MediaEnded(Step step,long visit)
        {
            if(Playback!=null && Runner.Step==step && Runner.Visit==visit)awaitingHost=false;
        }

        public void CloseMenu() => controls?.Close();

        void Show(bool restoring)
        {
            int immediate=0;
            while (!Runner.Ended && Runner.Step is Step step)
            {
                if(step.op=="StopAudio" || step.op=="StopVideo" || step.op=="StopStoryboard" ||
                    (step.background && (step.op=="PlayVideo" || step.op=="PlayStoryboard")))
                    Media?.Present(Runner,mediaLayer,restoring);
                else if(step.op!="ShowCG" && step.op!="HideCG")break;
                if(++immediate>512) throw new InvalidOperationException("Too many consecutive presentation commands");
                Runner.Advance();
            }
            clock=Runner.ElapsedMs;
            duration=Runner.Step?.op switch {
                "Wait"=>Runner.Step.durationMs,
                "PlayStoryboard"=>project.boards.Find(b=>b.id==Runner.Step.boardId)?.durationMs??0,
                _=>0
            };
            Playback.Record();
            Draw();
            awaitingHost=Media?.Present(Runner,mediaLayer,restoring)??false;
            if(Media==null && Runner.Step?.op is "PlayVideo" or "PlayAudio" or "PlayStoryboard")
                Notify(L("未接入演出播放器","No media adapter"));
        }

        void Draw()
        {
            rendered=Time.frameCount;
            size=root.rect.size;
            surface.sizeDelta=size;
            mediaLayer.SetParent(root,false);
            for(int i=surface.childCount-1;i>=0;--i)
            {
                var item=surface.GetChild(i).gameObject;
                item.SetActive(false);Destroy(item);
            }
            float unit=Mathf.Min(size.x/1500f,size.y/870f);
            float h=size.y-66*unit;
            var stage=DialogueControls.Rect(surface,"Stage",0,0,size.x,h);
            var tap=stage.gameObject.AddComponent<Button>();
            tap.targetGraphic=DialogueControls.Fill(stage,Color.clear);
            tap.navigation=new Navigation{mode=Navigation.Mode.None};
            tap.onClick.AddListener(Advance);
            view=new DialogueStage(stage,project.ui,loader,font);
            view.DrawScene(Runner);
            if(!string.IsNullOrEmpty(Runner.VisualAssetId))
            {
                var texture=loader?.Invoke(Runner.VisualAssetId);
                if(texture)
                {
                    float fit=Mathf.Min(size.x/texture.width,h/texture.height);
                    var cg=DialogueControls.Rect(stage,"CG",(size.x-texture.width*fit)/2,(h-texture.height*fit)/2,
                        texture.width*fit,texture.height*fit).gameObject.AddComponent<RawImage>();
                    cg.texture=texture;cg.raycastTarget=false;
                }
            }
            mediaLayer.SetParent(stage,false);
            mediaLayer.sizeDelta=stage.sizeDelta;
            if(Runner.Error.Length>0)view.Speak(L("错误","Error"),Runner.Error,Advance);
            else if(Runner.Ended)view.Speak(Runner.FormatText(Runner.Current.title),Runner.FormatText(Runner.Current.text),Advance);
            else if(Runner.Options.Count!=0)view.Options(Runner,Choose);
            else if(Runner.DialogVisible && (Runner.Step?.op=="Say" || Runner.Step?.op=="PlayStoryboard") &&
                    Runner.LastSpeech != null)
                view.Speak(string.IsNullOrEmpty(Runner.SpeechSpeaker)?L("旁白","Narrator"):Runner.SpeechSpeaker,Runner.SpeechText,Advance);
            controls=new DialogueControls(surface,font,Playback,english,Restore,
                pause=>Media?.Pause(pause),Notify,saves,project);
            float width=1436*unit;
            controls.DrawBar((size.x-width)/2,h+9*unit,width,48*unit);
        }

        void Notify(string message)
        {
            if(!notice)
            {
                float u=Mathf.Min(size.x/1500f,size.y/870f);
                var panel=DialogueControls.Rect(root,"Save status",(size.x-700*u)/2,35*u,700*u,68*u);
                DialogueControls.Fill(panel,new Color32(32,32,32,250)).raycastTarget=false;
                notice=DialogueControls.Label(DialogueControls.Rect(panel,"Message",16*u,0,668*u,68*u),font,message,20*u,Color.white);
            }
            notice.transform.parent.SetAsLastSibling();
            notice.text=message;
            until=Time.unscaledTime+2;
        }

        void Update()
        {
            if (notice && Time.unscaledTime>=until) {Destroy(notice.transform.parent.gameObject);notice=null;}
            if (Playback==null || rendered==Time.frameCount)return;
            if (size!=root.rect.size)
            {
                controls?.Close();Draw();return;
            }
            if(MenuOpen)return;
            view.TickScene(Time.unscaledDeltaTime);
            switch(Playback.Tick(Time.unscaledDeltaTime))
            {
                case ReadAction.Restored:Restore();return;
                case ReadAction.Advance:Next();return;
            }
            if(Playback.Mode==ReadMode.Rewind || Runner.Ended || Runner.Step==null || Runner.Step.op=="Say")return;
            clock+=Time.unscaledDeltaTime*1000;
            if (duration>0)Runner.ElapsedMs=(int)Mathf.Min(duration,clock);
            if(!awaitingHost && clock>=duration) Next();
        }

        void OnDisable(){if(Playback!=null)Media?.Pause(true);}
        void OnEnable(){if(Playback!=null&&!MenuOpen)Media?.Pause(false);}
        void OnDestroy()
        {
            if(Playback!=null) Media?.Stop();
            if (generated)Destroy(generated);
            if (surface)Destroy(surface.gameObject);
        }
    }
}
