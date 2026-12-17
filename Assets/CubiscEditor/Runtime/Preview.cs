using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cubisc.Audio;
using Cubisc.Presentation;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        sealed class RehearsalPoint
        {
            public string name, snapshot;
            public bool simulated;
        }

        StoryRunner preview;
        DialoguePlayback reading;
        DialogueStage dialogue;
        DialogueControls transport;
        bool beforeLog;
        StoryProject rehearsal;
        readonly List<RehearsalPoint> checkpoints = new List<RehearsalPoint>();
        string rehearsalRevision;
        bool simulated, frozen, pendingVoice, previewFilmDone, filmStarted;
        int previewEpoch, lastBoardTime, automaticSteps, renderFrame;
        float cueClock, cueLength, lastPreviewW, lastPreviewH;
        RectTransform previewStage, cueProgress;
        RawImage backdrop, film;
        Text cueReadout, previewSoundStatus;
        Board activeBoard;
        StoryboardView storyMonitor;
        VideoPlayer player;
        CancellationTokenSource session;
        CancellationTokenSource boardSound;
        RectTransform boardLayer;
        float backgroundClock;
        Step boardSource,videoSource;

        void Preview(string node = null, string step = null, int at = 0)
        {
            Dismiss();
            var revision = ToJson(P);
            if (revision != rehearsalRevision)
            {
                checkpoints.Clear();
                rehearsalRevision = revision;
            }
            rehearsal = JsonConvert.DeserializeObject<StoryProject>(revision);
            simulated = (!string.IsNullOrEmpty(node) && node != rehearsal.entry) || !string.IsNullOrEmpty(step) || at > 0;
            reading = new DialoguePlayback(rehearsal, node, step);
            preview = reading.Runner;
            if (preview.Step != null) preview.ElapsedMs = Math.Max(0, at);
            modal = true;
            session = new CancellationTokenSource();
            automaticSteps = 0;
            RenderPreview(false);
        }

        void StopPreview()
        {
            CloseTimeline();
            if (preview == null && session == null) return;
            ++previewEpoch;
            preview = null;
            transport = null; reading = null; dialogue = null;
            rehearsal = null;
            activeBoard = null;
            session?.Cancel();
            session?.Dispose();
            session = null;
            CloseStoryBoard();
            CloseFilm();
            if (sound) sound.StopAll();
        }

        void RestorePoint(RehearsalPoint point)
        {
            reading.RestoreCheckpoint(point.snapshot);
            ++previewEpoch;
            sound.StopAll();
            simulated = point.simulated;
            automaticSteps = 0;
            RenderPreview(true);
        }

        void Advance() => StepPreview(false);

        void StepPreview(bool playing)
        {
            if (preview == null || preview.Options.Count != 0 || renderFrame == Time.frameCount || transport?.IsOpen == true) return;
            if (!playing && dialogue?.FinishTyping()==true) return;
            if(!playing)reading.SetMode(ReadMode.Manual);
            if (preview.Ended) { Dismiss(); return; }
            if (pendingVoice) sound.Stop(preview.Step.lane);
            automaticSteps = 0;
            preview.Advance();
            RenderPreview(false);
        }

        void ChoosePreview(string id, long visit)
        {
            if (preview == null) return;
            if (!reading.Choose(id, visit) && preview.Error.Length == 0) return;
            automaticSteps = 0;
            RenderPreview(false);
        }

        void RenderPreview(bool restore, int visible = 0)
        {
            // These commands take effect before the next interaction, in authored order.
            int count = 0;
            bool resetBoard=restore,resetMovie=restore;
            while (!preview.Ended && preview.Step is Step immediate)
            {
                string op=immediate.op;
                if(op=="StopAudio")
                {
                    if(immediate.lane=="All")sound.StopAll();else sound.Stop(immediate.lane);
                }
                else if(op=="StopStoryboard" || (op=="PlayStoryboard" && immediate.background))resetBoard=true;
                else if(op=="StopVideo" || (op=="PlayVideo" && immediate.background))resetMovie=true;
                else if(op!="ShowCG" && op!="HideCG")break;
                if(++count>512){Dismiss();Notify(L("连续演出过长，请检查节点循环","Check for a loop in visual steps"),true);return;}
                preview.Advance();
            }

            ++previewEpoch;
            renderFrame = Time.frameCount;
            lastPreviewW = W;
            lastPreviewH = H;
            // Keep running decoders alive while the dialogue, choice or timer changes.
            bool keepBoard=!resetBoard && boardLayer && boardSource==preview.BackgroundBoard;
            bool keepVideo=!resetMovie && player && videoSource==preview.BackgroundVideo;
            if(frozen && (keepBoard||keepVideo))PausePreview(false);
            if(keepBoard)boardLayer.SetParent(canvas.transform,false);else CloseStoryBoard();
            if(keepVideo)film.rectTransform.SetParent(canvas.transform,false);else CloseFilm();
            frozen = pendingVoice = false;
            cueClock = preview.ElapsedMs;
            cueLength = 0;
            Clear(popup);
            Box(popup, 0, 0, W, H, "111111", null, true);
            Box(popup, 0, 0, W, 68, Panel);
            Icon(popup, "play", 25, 23, 22, Teal);
            Label(popup, L("剧情预览","Preview"), 58, 10, 122, 48, 20, White, true);
            var state = Box(popup, 181, 17, 112, 34, Tile, "rounded");
            Label(state, simulated ? L("模拟直达","Direct") : L("路线还原","Replay"), 0, 0, 112, 34, 14, simulated ? Warn : Teal, true, TextAnchor.MiddleCenter);
            var node = preview.Current;
            var step = preview.Step;
            string nodeLabel = !string.IsNullOrEmpty(node?.title) ? node.title : node?.id;
            Label(popup, rehearsal.title + "    /    " + nodeLabel + (step != null ? "    /    " + step.id : ""),
                320, 10, W - 688, 48, 15, Muted);
            Btn(popup, L("从头播放","Restart"), W - 306, 15, 124, 38, () => Preview(), "play");
            Btn(popup, L("退出  Esc","Exit  Esc"), W - 168, 15, 140, 38, Dismiss, "close", Tile);
            float width = W - 356, height = H - 192;
            previewStage = Box(popup, 28, 92, width, height, "0A0A0A", "rounded", true);
            dialogue = new DialogueStage(previewStage, rehearsal.ui, LoadImage, font);
            dialogue.DrawScene(preview);
            backdrop = StageImage("Backdrop");
            if (!string.IsNullOrEmpty(preview.VisualAssetId)) ShowTexture(backdrop, preview.VisualAssetId);
            if(keepBoard)boardLayer.SetParent(previewStage,false);
            else if(preview.BackgroundBoard!=null)
            {
                backgroundClock=preview.BackgroundBoardMs;
                OpenStoryBoard(preview.BackgroundBoard,(int)backgroundClock);
            }
            if(keepVideo)film.rectTransform.SetParent(previewStage,false);
            else
            {
                film=StageImage("Film");
                if(preview.BackgroundVideo!=null)StartFilm(preview.BackgroundVideo,preview.BackgroundVideoMs);
            }
            var stageGesture = previewStage.gameObject.AddComponent<Gesture>();
            stageGesture.click = e => { if (e.button == PointerEventData.InputButton.Left) Guard(Advance); };

            bool failed = preview.Error.Length != 0;
            if (failed)
                Speak(L("预览中断","Preview interrupted"), preview.Error, Warn);
            else if (preview.Ended)
                Speak(L("结局   /   ","Ending   /   ") + preview.FormatText(nodeLabel), preview.FormatText(node.text), Cyan);
            else if (preview.Options.Count > 0)
                PresentOptions();
            else if (step != null)
            {
                switch (step.op)
                {
                    case "Say":
                        if(preview.DialogVisible) SpeakCurrentLine();
                        break;
                    case "PlayStoryboard":
                        if (!OpenStoryBoard(step,(int)cueClock)) Speak(L("缺少分镜","Missing sequence"), step.boardId, Warn);
                        else
                        {
                            cueLength = Mathf.Max(1, activeBoard.durationMs);
                            cueClock = Mathf.Clamp(cueClock, 0, cueLength);
                            if(preview.DialogVisible && preview.LastSpeech!=null) SpeakCurrentLine();
                        }
                        break;
                    case "Wait": cueLength = Mathf.Max(1, step.durationMs); break;
                    case "PlayAudio":
                        if (!restore) PlayCueAudio(step.assetId, step.lane, step.policy, step.wait, true).Forget();
                        break;
                    case "PlayVideo":
                        StartFilm(step, (int)cueClock);
                        break;
                }
            }
            if (!restore && !failed && step?.op != "PlayAudio")
            {
                string label = preview.FormatText(nodeLabel) + (step?.op == "Say" ? "  ·  " + SpeechCaption(preview.SpeechText) : "");
                if (rehearsal.variables.Count != 0)
                    label = preview.ValueText(rehearsal.variables[0].id) + "   " + label;
                checkpoints.Add(new RehearsalPoint { name = label, snapshot = preview.Snapshot(), simulated = simulated });
                if (checkpoints.Count > 64) checkpoints.RemoveAt(0);
            }
            if (visible > 0) dialogue.ResumeText(visible);
            if (step?.op=="PlayStoryboard" || failed) dialogue.FinishTyping();
            reading.Record();
            PreviewSidebar();
            PreviewBar();
        }

        RawImage StageImage(string name)
        {
            var image = RectAt(previewStage, name, 0, 0, 1, 1).gameObject.AddComponent<RawImage>();
            image.raycastTarget = image.enabled = false;
            return image;
        }

        void SetFilmFrame(RawImage layer, Texture texture)
        {
            if (!texture) { layer.enabled = false; return; }
            var size = previewStage.sizeDelta;
            var extent = StageFraming.Extent(layer,texture,size,layer==backdrop);
            layer.rectTransform.sizeDelta = extent;
            layer.rectTransform.anchoredPosition = new Vector2((size.x - extent.x) / 2, (extent.y - size.y) / 2);
            layer.texture = texture;
            layer.enabled = true;
        }

        void ShowTexture(RawImage layer, string id)
        {
            try
            {
                Texture2D texture = LoadImage(id);
                if (!texture) throw new InvalidDataException(L("找不到图片 ","Missing image ") + id);
                SetFilmFrame(layer, texture);
            }
            catch (Exception e) { layer.enabled = false; Notify(e.Message, true); }
        }

        void Speak(string speaker, string text, string color)
            => dialogue.Speak(speaker,text,()=>Guard(Advance));

        void SpeakCurrentLine() => Speak(preview.SpeechSpeaker, preview.SpeechText, Cyan);

        void PresentOptions() => dialogue.Options(preview,(id,visit)=>Guard(()=>ChoosePreview(id,visit)));

        void AfterRewind()
        {
            ++previewEpoch;
            sound.StopAll();
            automaticSteps=0;
            RenderPreview(true);
        }

        void CoverPreview(bool cover)
        {
            if (cover) { beforeLog=frozen; PausePreview(true); }
            else PausePreview(beforeLog);
        }

        void PreviewSidebar()
        {
            var r = Box(popup, W - 308, 92, 280, H - 122, Panel, "rounded");
            Label(r, L("测试变量","Test values"), 18, 15, 131, 36, 17, White, true);
            Label(r, L("仅本次","Temporary"), 149, 16, 111, 34, 13, Teal, false, TextAnchor.MiddleRight);
            float variableHeight = Mathf.Clamp(rehearsal.variables.Count * 45, 48, 210);
            var variables = Scroll(r, 16, 62, 248, variableHeight, out _);
            int i = 0;
            foreach (var v in rehearsal.variables)
            {
                if (v == null || string.IsNullOrEmpty(v.id) || !string.IsNullOrEmpty(preview.Error)) continue;
                Label(variables, v.DisplayName, 4, i * 45, 104, 37, 14);
                var runner = preview;
                Edit(variables, runner.ValueText(v.id), 112, i * 45, 132, 36, s =>
                {
                    if (preview != runner || runner.Ended) return;
                    if (!runner.TrySetValue(v.id, s))
                    {
                        RenderPreview(true);
                        Notify(v.type=="float" ? L("请输入有效小数，如 1.5","Enter a decimal such as 1.5")
                            : L("变量值无效","Invalid variable value"), true);
                        return;
                    }
                    simulated = true;
                    sound.StopAll();
                    RenderPreview(true);
                });
                i++;
            }
            if (i == 0) Label(variables, L("没有声明变量","No variables"), 3, 0, 232, 40, 14, Muted);
            SetHeight(variables, i * 45);
            float y = 80 + variableHeight;
            Box(r, 18, y, 244, 1, Line);
            Label(r, L("路线快照","Checkpoints"), 18, y + 11, 180, 40, 16, White, true);
            var history = Scroll(r, 16, y + 61, 248, H - 395 - variableHeight, out _);
            for (i = 0; i < checkpoints.Count; i++)
            {
                var point = checkpoints[checkpoints.Count - 1 - i];
                Btn(history, point.name, 0, i * 43, 246, 38, () => RestorePoint(point), null,
                    i == 0 ? "444444" : Tile, point.simulated ? Warn : White, 14);
            }
            SetHeight(history, i * 43);
            Label(r, L("音频预览","Audio preview"), 18, H - 241, 236, 32, 14, Cyan, true);
            previewSoundStatus = Label(r, sound.Status, 18, H - 205, 243, 66, 13, Muted, false, TextAnchor.UpperLeft, true);
        }

        void PreviewBar()
        {
            float y = H - 85;
            var track = Box(popup, 28, y, W - 356, 20, "00000000", null, true);
            Box(track, 0, 8, W - 356, 4, Line);
            cueProgress = Box(track, 0, 8, 0, 4, Cyan);
            transport=new DialogueControls(popup,font,reading,English,AfterRewind,CoverPreview,
                message=>Notify(message,true));
            transport.DrawBar(28,y+24,408,38);
            var help=Btn(popup,"?",444,y+24,38,38,()=>transport.OpenRichHelp(RichExamples),size:18);
            help.name="Preview.RichHelp";
            if (cueLength > 0)
            {
                var gestures = track.gameObject.AddComponent<Gesture>();
                gestures.down = gestures.drag = e =>
                {
                    if (preview == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out var p)) return;
                    cueClock = Mathf.Clamp01(p.x / track.sizeDelta.x) * cueLength;
                    preview.ElapsedMs = (int)cueClock;
                    PausePreview(true);
                    if (boardSource!=null && !boardSource.background)
                    {
                        lastBoardTime = preview.ElapsedMs;
                        EvalBoard(lastBoardTime);
                    }
                };
                Btn(popup, L("播放 / 暂停","Play / Pause"), W - 623, y + 24, 120, 38, () =>
                {
                    PausePreview(!frozen);
                });
            }
            cueReadout = Label(popup, preview.Ended ? L("预览结束","Preview ended") :
                preview.Options.Count > 0 ? L("选择一个选项继续","Select an option to continue") : L("单击画面或按空格继续","Click the stage or press Space to continue"), 497, y + 24, W - (cueLength > 0 ? 1130 : 1005), 38, 14, Muted);
            if (preview.Options.Count == 0)
                Btn(popup, preview.Ended ? L("结束预览","End preview") : preview.Step?.op == "Say" ? L("继续","Continue") : L("跳过","Skip"),
                    W - 490, y + 24, 162, 38, Advance, "next", Accent, White);
        }

        async UniTask PlayCueAudio(string id, string lane, string policy, string wait, bool block)
        {
            int epoch = previewEpoch;
            if (block) pendingVoice = true;
            try
            {
                var result = await sound.Play(AssetPath(id), lane, policy, wait, token: session.Token);
                if (epoch == previewEpoch && (result == AudioResult.Failed || result == AudioResult.Busy))
                    Notify(L("音频未播放 · ","Audio unavailable · ") + sound.Status, true);
            }
            catch (Exception e) { if (epoch == previewEpoch) Notify(e.Message, true); }
            finally { if (epoch == previewEpoch && block) pendingVoice = false; }
        }

        async UniTask EmitFilmAudio(Board b,Clip c,int offset,CancellationToken token)
        {
            try
            {
                int start=FilmTime.Ms(c.sourceFrame,b.fps)+offset;
                int length=c.durationMs>0?Math.Max(1,c.durationMs-offset):0;
                int enter=c.transitionIn=="Fade"?Math.Max(0,FilmTime.Ms(c.fadeInFrames,b.fps)-offset):0;
                int exit=c.transitionOut=="Fade"?Math.Min(length,FilmTime.Ms(c.fadeOutFrames,b.fps)):0;
                var result=await sound.Play(AssetPath(c.assetId),c.lane,c.policy,c.wait,token:token,
                    startMs:start,durationMs:length,fadeInMs:enter,fadeOutMs:exit);
                if(!token.IsCancellationRequested && (result==AudioResult.Failed||result==AudioResult.Busy))
                    Notify(L("音频未播放","Audio unavailable")+" · "+sound.Status,true);
            }
            catch(OperationCanceledException){}
            catch(Exception e){if(this&&!token.IsCancellationRequested)Notify(e.Message,true);}
        }

        void RestartBoardAudio(Board b,int ms,CancellationToken token)
        {
            foreach(var c in b.clips)
                if(c.op=="PlayAudio" && c.startMs<=ms && (c.startMs==ms || c.startMs+c.durationMs>ms))
                    EmitFilmAudio(b,c,ms-c.startMs,token).Forget();
        }

        void PausePreview(bool pause)
        {
            if(frozen==pause)return;
            frozen=pause;
            if(player && filmStarted)
            {
                if(frozen)player.Pause();else player.Play();
            }
            if(activeBoard==null)return;
            int ms=(int)(boardSource.background?backgroundClock:cueClock);
            if(frozen)boardSound.Cancel();
            else
            {
                boardSound.Dispose();
                boardSound=new CancellationTokenSource();
                RestartBoardAudio(activeBoard,ms,boardSound.Token);
            }
            EvalBoard(ms);
        }

        bool OpenStoryBoard(Step step,int at)
        {
            activeBoard=rehearsal.boards.Find(b=>b.id==step.boardId);
            if(activeBoard==null)
            {
                if(step.background)
                {
                    Notify(L("缺少分镜","Missing sequence"),true);
                    preview.FinishBackgroundBoard(false);
                }
                return false;
            }
            boardSource=step;
            boardSound=new CancellationTokenSource();
            boardLayer=RectAt(previewStage,"Storyboard",0,0,previewStage.sizeDelta.x,previewStage.sizeDelta.y);
            storyMonitor=CreateMonitor(activeBoard,boardLayer);
            lastBoardTime=at;
            RestartBoardAudio(activeBoard,at,boardSound.Token);
            EvalBoard(at);
            return true;
        }

        void CloseStoryBoard()
        {
            boardSound?.Cancel();boardSound?.Dispose();boardSound=null;
            storyMonitor?.Dispose();storyMonitor=null;
            if(boardLayer){boardLayer.gameObject.SetActive(false);Destroy(boardLayer.gameObject);}
            boardLayer=null;activeBoard=null;boardSource=null;
        }

        void EvalBoard(int ms)
        {
            if(activeBoard==null || storyMonitor==null)return;
            if(!frozen && ms>lastBoardTime)
                foreach(var clip in activeBoard.clips)
                    if(clip.op=="PlayAudio" && lastBoardTime<clip.startMs && clip.startMs<=ms)
                        EmitFilmAudio(activeBoard,clip,0,boardSound.Token).Forget();
            lastBoardTime=ms;
            bool replace=storyMonitor.Draw(FilmTime.Frame(ms,activeBoard.fps),!frozen,preview.VisualAssetId);
            backdrop.enabled=backdrop.texture!=null&&!replace;
        }

        void StartFilm(Step step, int at)
        {
            videoSource=step;
            try
            {
                string id=step.assetId;
                string path = AssetPath(id);
                if (!File.Exists(path)) throw new FileNotFoundException(L("找不到视频 ","Missing video ") + id);
                player = film.gameObject.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.renderMode = VideoRenderMode.APIOnly;
                player.audioOutputMode = VideoAudioOutputMode.Direct;
                player.source = VideoSource.Url;
                player.url = new Uri(path).AbsoluteUri;
                filmStarted = false;
                previewFilmDone = false;
                player.errorReceived += (source, message) =>
                {
                    if (!source || source != player) return;
                    previewFilmDone = true;
                    Notify(message, true);
                };
                player.loopPointReached += source => { if (source && source == player) previewFilmDone = true; };
                player.prepareCompleted += source =>
                {
                    if (!source || source != player) return;
                    if (at > 0 && source.canSetTime) source.time = at / 1000d;
                    filmStarted = true;
                    if (!frozen) source.Play();
                };
                player.Prepare();
            }
            catch (Exception e) { previewFilmDone = true; Notify(e.Message, true); }
        }

        void CloseFilm()
        {
            videoSource=null;
            previewFilmDone=filmStarted=false;
            if (player)
            {
                var old = player;
                player = null;
                old.Stop();
                Destroy(old);
            }
            if (film) { film.texture = null; film.enabled = false; }
        }

        void UpdatePreview()
        {
            if (W != lastPreviewW || H != lastPreviewH)
            {
                RenderPreview(true,dialogue?.VisibleCharacters ?? 0);
                return;
            }
            if (renderFrame == Time.frameCount || transport?.IsOpen == true) return;
            if (!frozen)
            {
                dialogue?.TickScene(Time.unscaledDeltaTime);
                dialogue?.TickText(Time.unscaledDeltaTime, reading.Mode == ReadMode.FastForward);
                var move = reading.Tick(Time.unscaledDeltaTime, dialogue?.CharacterCount ?? -1);
                if (move == ReadAction.Restored) { AfterRewind(); return; }
                if (move == ReadAction.Advance) { StepPreview(true); return; }
                if (reading.Mode == ReadMode.Rewind) return;
            }
            if (previewSoundStatus && previewSoundStatus.text != sound.Status) previewSoundStatus.text = sound.Status;
            if (player && filmStarted && player.texture && film.texture != player.texture)
                SetFilmFrame(film, player.texture);
            if(player && filmStarted && player.time>=0)
            {
                int at=(int)Math.Min(int.MaxValue,player.time*1000);
                if(preview.BackgroundVideo!=null)preview.BackgroundVideoMs=at;
                else if(preview.Step?.op=="PlayVideo")preview.ElapsedMs=at;
            }
            if(preview.BackgroundVideo!=null && previewFilmDone)
            {
                preview.FinishBackgroundVideo();
                CloseFilm();
            }
            if(preview.BackgroundBoard!=null && activeBoard!=null)
            {
                if(!frozen && !storyMonitor.waiting)backgroundClock+=Time.unscaledDeltaTime*1000;
                preview.BackgroundBoardMs=(int)Mathf.Min(backgroundClock,activeBoard.durationMs);
                EvalBoard(preview.BackgroundBoardMs);
                if(backgroundClock>=activeBoard.durationMs)
                {
                    preview.FinishBackgroundBoard(true);
                    CloseStoryBoard();
                    if(!string.IsNullOrEmpty(preview.VisualAssetId))ShowTexture(backdrop,preview.VisualAssetId);
                }
            }
            if (preview.Ended || preview.Step == null) return;

            bool next = false;
            if (cueLength > 0)
            {
                bool sequence=preview.Step.op=="PlayStoryboard";
                if (!frozen && (!sequence||!storyMonitor.waiting)) cueClock = Mathf.Min(cueLength, cueClock + Time.unscaledDeltaTime * 1000);
                int ms = (int)cueClock;
                if (sequence) EvalBoard(ms);
                preview.ElapsedMs = ms;
                cueProgress.sizeDelta = new Vector2((W - 356) * cueClock / cueLength, 4);
                int fps=sequence?activeBoard.fps:60;
                cueReadout.text=(!sequence?L("等待","Wait"):L("分镜  ","Sequence  ")+activeBoard.DisplayName)+
                    "     "+FilmTime.Code(FilmTime.Frame(ms,fps),fps)+" / "+FilmTime.Code(FilmTime.Frame((int)cueLength,fps),fps)+
                    "     "+(sequence&&storyMonitor.waiting?L("正在解码","Decoding"):frozen?L("已暂停","Paused"):L("播放中","Playing"));
                next = !frozen && cueClock >= cueLength;
            }
            else if (preview.Step.op == "PlayAudio") next = !pendingVoice;
            else if (preview.Step.op == "PlayVideo") next = previewFilmDone;
            if (!next) return;
            if (++automaticSteps > 512)
            {
                Dismiss();
                Notify(L("自动播放超过 512 步，请检查循环或插入对白。","More than 512 automatic steps. Check for a loop or add dialogue."), true);
                return;
            }
            preview.Advance();
            RenderPreview(false);
        }
    }
}
