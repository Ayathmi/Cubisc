using System;
using System.Collections.Generic;
using System.IO;
using Cubisc.Audio;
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
        FileStoryAssets files;
        ReadHistory history;
        Func<string,Texture2D> loader;
        DialogueControls controls;
        DialogueStage view;
        RectTransform root, surface, mediaLayer;
        bool cgCovered;
        Text notice;
        Font generated;
        Vector2 size;
        float until, clock, duration;
        bool awaitingHost;
        bool paused, skipUnread = true;
        float typingRate = 36;
        int rendered;
        IDialogueMedia Media => mediaAdapter ? mediaAdapter as IDialogueMedia : null;
        string L(string zh, string en) => english ? en : zh;
        public DialoguePlayback Playback { get; private set; }
        public StoryRunner Runner => Playback?.Runner;
        public bool MenuOpen => controls?.IsOpen==true;
        public bool Typing => view?.Typing == true;
        public event Action Finished;

        /// <summary>Set the UI language, printing rate (zero shows whole lines), and auto/fast delays in seconds.</summary>
        public void SetReading(bool english, float typingCharactersPerSecond, float autoDelay,
            float fastDelay, bool skipUnread = true)
        {
            bool redraw = this.english != english;
            this.english = english;
            this.skipUnread = skipUnread;
            typingRate = Mathf.Clamp(typingCharactersPerSecond, 0, 1000);
            secondsPerCharacter = typingRate > 0 ? 1 / typingRate : 0;
            this.autoDelay = Mathf.Max(.1f, autoDelay);
            this.fastDelay = Mathf.Max(.04f, fastDelay);
            if (Playback == null) return;
            if (!skipUnread) history ??= new ReadHistory(saves, project.projectId);
            Playback.AutoSeconds = this.autoDelay;
            Playback.SecondsPerCharacter = secondsPerCharacter;
            Playback.FastSeconds = this.fastDelay;
            if (redraw)
            {
                controls?.Close();
                Draw(view.VisibleCharacters);
            }
            if (typingRate == 0) view?.FinishTyping();
        }

        public void Pause(bool pause)
        {
            paused = pause;
            if (Playback != null) Media?.Pause(paused || MenuOpen);
            if (paused) history?.Flush();
        }

        public void Configure(TextAsset json, string[] ids, Texture2D[] textures)
        {
            if(!json || ids==null || textures==null || ids.Length!=textures.Length)
                throw new ArgumentException("Invalid dialogue assets");
            projectJson=json; imageIds=ids; images=textures;
        }

        public void SetMedia(MonoBehaviour adapter)
        {
            if (adapter && adapter is not IDialogueMedia) throw new ArgumentException(nameof(adapter));
            if (Playback != null) throw new InvalidOperationException("Bind media before Play");
            mediaAdapter = adapter;
        }

        void Start()
        {
            if (Playback!=null || !projectJson) return;
            var source=JsonConvert.DeserializeObject<StoryProject>(projectJson.text);
            var table=new Dictionary<string,Texture2D>();
            for (int i=0;i<(imageIds?.Length??0);++i) table[imageIds[i]]=images[i];
            Play(source, id=>table.TryGetValue(id,out var image)?image:null);
        }

        public void Play(StoryProject story, Func<string,Texture2D> resolveImage, StorySaveStore storage=null) =>
            Begin(story, resolveImage, storage, null, null);

        /// <summary>Bind an installed game. Its assets remain owned by the host until the session ends.</summary>
        public void PlayFiles(FileStoryAssets assets, StorySaveStore storage = null, string slotId = null)
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            Begin(assets.Story, LoadFile, storage, assets, slotId);
        }

        Texture2D LoadFile(string id)
        {
            try { return files.Image(id); }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                                          error is UnauthorizedAccessException || error is ArgumentException)
            {
                Notify(L("图片加载失败 · ", "Image unavailable · ") + id + " · " + error.Message);
                return null;
            }
        }

        void Begin(StoryProject story, Func<string,Texture2D> resolveImage, StorySaveStore storage,
            FileStoryAssets assets, string slotId)
        {
            var errors=StoryGraph.Validate(story);
            if (errors.Count!=0) throw new ArgumentException(string.Join("\n",errors));
            storage ??= new StorySaveStore(Application.persistentDataPath);
            var playback = new DialoguePlayback(story) {
                AutoSeconds=autoDelay,SecondsPerCharacter=secondsPerCharacter,FastSeconds=fastDelay
            };
            // Restore before rendering so an opening video or cue never starts when resuming.
            bool restoring = !string.IsNullOrEmpty(slotId);
            if (restoring) storage.LoadDialogue(playback, slotId);
            if(Playback!=null) Media?.Stop();
            history?.Flush();
            if (files != null && assets == null && TryGetComponent(out GameAudio previous))
                previous.UseBoundClips();
            files = assets;
            if (files != null)
            {
                if (!TryGetComponent(out GameAudio sound)) sound = gameObject.AddComponent<GameAudio>();
                if (!TryGetComponent(out UnityDialogueMedia media)) media = gameObject.AddComponent<UnityDialogueMedia>();
                files.Bind(sound);
                mediaAdapter = media;
            }
            paused = cgCovered = false;
            project=story;
            loader=resolveImage;
            saves=storage;
            history = files == null && skipUnread ? null : new ReadHistory(saves, project.projectId);
            if(!font)
            {
                generated=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC","Noto Sans SC","Droid Sans Fallback","Arial"},24);
                font=generated?generated:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            Playback=playback;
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
            if (mediaAdapter is UnityDialogueMedia unity) unity.Bind(this, story, loader, files);
            Show(restoring);
        }

        public void Advance()
        {
            if(Playback==null||paused||MenuOpen||Runner.Options.Count!=0)return;
            if(view.FinishTyping())return;
            Playback.SetMode(ReadMode.Manual);
            if(Runner.Ended){Finished?.Invoke();return;}
            Next();
        }

        void Next()
        {
            if (Runner.Step?.op == "Say") history?.Mark(Runner);
            Runner.Advance();
            Show(false);
        }

        void Choose(string id,long visit)
        {
            if(!paused && !MenuOpen && (Playback.Choose(id,visit)||Runner.Error.Length!=0)) Show(false);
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
                "PlayStoryboard" when mediaAdapter is not UnityDialogueMedia =>project.boards.Find(b=>b.id==Runner.Step.boardId)?.durationMs??0,
                _=>0
            };
            Playback.Record();
            StopOnUnread();
            Draw();
            awaitingHost=Media?.Present(Runner,mediaLayer,restoring)??false;
            if(Media==null && Runner.Step?.op is "PlayVideo" or "PlayAudio" or "PlayStoryboard")
                Notify(L("未接入演出播放器","No media adapter"));
        }

        bool StopOnUnread()
        {
            if (skipUnread || Playback.Mode != ReadMode.FastForward || Runner.Step?.op != "Say" ||
                history?.Contains(Runner) == true) return false;
            Playback.SetMode(ReadMode.Manual);
            return true;
        }

        void Draw(int visible = 0)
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
            if (cgCovered) view.SyncCg(true);
            mediaLayer.SetParent(stage,false);
            mediaLayer.sizeDelta=stage.sizeDelta;
            if(Runner.Error.Length>0)view.Speak(L("错误","Error"),Runner.Error,Advance);
            else if(Runner.Ended)view.Speak(Runner.FormatText(Runner.Current.title),Runner.FormatText(Runner.Current.text),Advance);
            else if(Runner.Options.Count!=0)view.Options(Runner,Choose);
            else if(Runner.DialogVisible && (Runner.Step?.op=="Say" || Runner.Step?.op=="PlayStoryboard") &&
                    Runner.LastSpeech != null)
                view.Speak(Runner.SpeechSpeaker,Runner.SpeechText,Advance);
            if (visible > 0) view.ResumeText(visible);
            if (typingRate == 0 || Runner.Step?.op=="PlayStoryboard" || Runner.Error.Length>0) view.FinishTyping();
            controls=new DialogueControls(surface,font,Playback,english,Restore,
                pause=>Media?.Pause(paused || pause),Notify,saves,project);
            float width=1436*unit;
            controls.DrawBar((size.x-width)/2,h+9*unit,width,48*unit);
            files?.Trim(root, Runner.Cg, true);
        }

        internal void SyncBackdrop(bool hidden)
        {
            cgCovered = hidden;
            view?.SyncCg(hidden);
        }

        internal void Notify(string message)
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
            if (Playback==null || paused || rendered==Time.frameCount)return;
            if (size!=root.rect.size)
            {
                controls?.Close();Draw(view.VisibleCharacters);return;
            }
            if(MenuOpen)return;
            if (StopOnUnread()) { Draw(view.VisibleCharacters); return; }
            view.TickScene(Time.unscaledDeltaTime);
            view.TickText(Time.unscaledDeltaTime,Playback.Mode==ReadMode.FastForward,typingRate);
            switch(Playback.Tick(Time.unscaledDeltaTime,view.CharacterCount))
            {
                case ReadAction.Restored:Restore();return;
                case ReadAction.Advance:Next();return;
            }
            if(Playback.Mode==ReadMode.Rewind || Runner.Ended || Runner.Step==null || Runner.Step.op=="Say")return;
            clock+=Time.unscaledDeltaTime*1000;
            if (duration>0)Runner.ElapsedMs=(int)Mathf.Min(duration,clock);
            if(!awaitingHost && clock>=duration) Next();
        }

        void LateUpdate() { if (Playback != null) files?.Trim(root, Runner.Cg); }
        void OnDisable(){if(Playback!=null)Media?.Pause(true);history?.Flush();}
        void OnEnable(){if(Playback!=null&&!paused&&!MenuOpen)Media?.Pause(false);}
        void OnApplicationPause(bool value) { if (value) history?.Flush(); }
        void OnDestroy()
        {
            history?.Flush();
            if(Playback!=null) Media?.Stop();
            if (generated)Destroy(generated);
            if (surface)Destroy(surface.gameObject);
        }
    }
}
