using System;
using System.Collections.Generic;
using System.Threading;
using Cubisc.Audio;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Cubisc.Presentation
{
    /// <summary>Scene-bound media. Foreground commands block the runner, background tracks survive dialogue changes.</summary>
    [DisallowMultipleComponent]
    public sealed class UnityDialogueMedia : MonoBehaviour, IDialogueMedia
    {
        [SerializeField] string[] videoIds = Array.Empty<string>();
        [SerializeField] VideoClip[] videos = Array.Empty<VideoClip>();
        readonly Dictionary<string, VideoClip> lookup = new Dictionary<string, VideoClip>();
        DialoguePlayer owner;
        StoryRunner runner;
        StoryProject project;
        FileStoryAssets files;
        Func<string, Texture2D> resolve;
        GameAudio sound;
        RectTransform layer;
        Step movie, sequence;
        long movieVisit, boardVisit;
        VideoPlayer video;
        RawImage picture;
        bool paused, movieEnded, covered;
        float deadline;
        int movieStart, previous;
        Board board;
        float boardMs;
        StoryboardView view;
        CancellationTokenSource boardSound, voice;

        public void Configure(string[] ids, VideoClip[] clips)
        {
            if (ids == null || clips == null || ids.Length != clips.Length)
                throw new ArgumentException("Video IDs and clips must be paired");
            videoIds = ids;
            videos = clips;
        }

        internal void Bind(DialoguePlayer player, StoryProject story, Func<string, Texture2D> load, FileStoryAssets assets)
        {
            owner = player;
            files = assets;
            project = story;
            resolve = load;
            sound = GetComponent<GameAudio>();
            lookup.Clear();
            for (int i = 0; i < videoIds.Length; i++) lookup.Add(videoIds[i], videos[i]);
        }

        public bool Present(StoryRunner current, RectTransform surface, bool restoring)
        {
            runner = current;
            layer = surface;
            var step = runner.Step;
            Cancel(ref voice);
            switch (step?.op)
            {
                case "StopAudio": if (sound) sound.Stop(step.lane); return false;
                case "StopStoryboard": StopBoard(); return false;
                case "StopVideo": StopMovie(); return false;
                case "PlayVideo" when step.background: StopMovie(); return false;
                case "PlayStoryboard" when step.background: StopBoard(); return false;
            }

            // Background commands have been consumed by the runner at this point.
            var nextMovie = step?.op == "PlayVideo" ? step : runner.BackgroundVideo;
            var nextBoard = step?.op == "PlayStoryboard" ? step : runner.BackgroundBoard;
            if (movie != nextMovie || (movie != null && !movie.background && runner.Visit != movieVisit))
            {
                StopMovie();
                if (nextMovie != null) StartMovie(nextMovie);
            }
            if (sequence != nextBoard || (sequence != null && !sequence.background && runner.Visit != boardVisit))
            {
                StopBoard();
                if (nextBoard != null) StartBoard(nextBoard);
            }
            owner.SyncBackdrop(covered);
            if (step?.op == "PlayAudio")
            {
                if (!sound) { owner.Notify("Missing GameAudio"); return false; }
                voice = new CancellationTokenSource();
                PlayVoice(step, runner.Visit, voice).Forget();
                return voice != null;
            }
            return step != null && (step == movie || step == sequence);
        }

        async UniTask PlayVoice(Step step, long visit, CancellationTokenSource request)
        {
            try
            {
                var result = await sound.Play(step.assetId, step.lane, step.policy, step.wait, token: request.Token);
                if (voice == request) CheckAudio(result);
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (voice == request)
                {
                    // An accepted or started cue continues independently of the next line.
                    voice = null;
                    request.Dispose();
                    owner.MediaEnded(step, visit);
                }
            }
        }

        void CheckAudio(AudioResult result)
        {
            if (result == AudioResult.Failed || result == AudioResult.Busy)
                owner.Notify("Audio · " + (sound.LastError ?? result.ToString()));
        }

        void Prepare(VideoPlayer source, string id)
        {
            source.playOnAwake = false;
            source.renderMode = VideoRenderMode.APIOnly;
            if (files != null)
            {
                source.source = VideoSource.Url;
                source.url = files.VideoUrl(id);
            }
            else
            {
                if (!lookup.TryGetValue(id, out var clip) || !clip)
                    throw new InvalidOperationException("Missing VideoClip " + id);
                source.source = VideoSource.VideoClip;
                source.clip = clip;
            }
            source.audioOutputMode = source == video ? VideoAudioOutputMode.Direct : VideoAudioOutputMode.None;
            source.waitForFirstFrame = true;
            source.Prepare();
        }

        void StartMovie(Step step)
        {
            movie = step;
            movieVisit = runner.Visit;
            movieStart = movie.background ? runner.BackgroundVideoMs : runner.ElapsedMs;
            picture = DialogueControls.Rect(layer, "Movie", 0, 0, 1, 1).gameObject.AddComponent<RawImage>();
            picture.raycastTarget = picture.enabled = false;
            var rect = picture.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = Vector2.zero;
            movieEnded = false;
            deadline = Time.realtimeSinceStartup + 12;
            video = picture.gameObject.AddComponent<VideoPlayer>();
            video.prepareCompleted += Prepared;
            video.errorReceived += Failed;
            video.loopPointReached += Ended;
            try { Prepare(video, step.assetId); }
            catch (Exception ex) { Failed(video, ex.Message); }
        }

        void Prepared(VideoPlayer source)
        {
            if (source != video) return;
            if (movieStart > 0 && source.canSetTime) source.time = movieStart / 1000d;
            if (!paused) source.Play();
        }

        void Failed(VideoPlayer source, string message)
        {
            if (source != video) return;
            owner.Notify(message);
            movieEnded = true;
        }

        void Ended(VideoPlayer source) { if (source == video) movieEnded = true; }

        void TickMovie()
        {
            if (!movieEnded && !video.texture && Time.realtimeSinceStartup > deadline)
                Failed(video, "Video decode timed out");
            if (movieEnded)
            {
                if (movie.background) runner.FinishBackgroundVideo();
                else owner.MediaEnded(movie, movieVisit);
                StopMovie();
                return;
            }
            if (!video.texture || video.frame < 0) return;
            picture.texture = video.texture;
            picture.rectTransform.sizeDelta = StageFraming.Extent(picture, picture.texture, layer.rect.size, false);
            picture.enabled = true;
            int ms = Math.Max(0, (int)(video.time * 1000));
            if (movie.background) runner.BackgroundVideoMs = ms;
            else runner.ElapsedMs = ms;
        }

        void StartBoard(Step step)
        {
            board = project.boards.Find(b => b.id == step.boardId);
            if (board == null) return;
            sequence = step;
            boardVisit = runner.Visit;
            boardMs = step.background ? runner.BackgroundBoardMs : runner.ElapsedMs;
            previous = -1;
            boardSound = new CancellationTokenSource();
            view = new StoryboardView(board, layer, resolve, Prepare, owner.Notify);
            DrawBoard();
        }

        void DrawBoard()
        {
            view.Resize(layer.rect.size);
            int ms = (int)boardMs;
            bool hides = view.Draw(FilmTime.Frame(ms, board.fps), !paused, runner.Cg.VisibleId);
            if (covered != hides) owner.SyncBackdrop(covered = hides);
            if (paused || view.waiting) return;
            if (sound)
                foreach (var c in board.clips)
                    if (c.op == "PlayAudio" && previous < c.startMs && c.startMs <= ms &&
                        (c.durationMs == 0 || ms < c.startMs + c.durationMs))
                        PlayClip(c, ms - c.startMs, boardSound.Token).Forget();
            previous = ms;
        }

        async UniTask PlayClip(Clip c, int offset, CancellationToken token)
        {
            int start = FilmTime.Ms(c.sourceFrame, board.fps) + offset;
            int length = c.durationMs > 0 ? Math.Max(1, c.durationMs - offset) : 0;
            int fadeIn = c.transitionIn == "Fade" ? Math.Max(0, FilmTime.Ms(c.fadeInFrames, board.fps) - offset) : 0;
            int fadeOut = c.transitionOut == "Fade" ? Math.Min(length, FilmTime.Ms(c.fadeOutFrames, board.fps)) : 0;
            try
            {
                var result = await sound.Play(c.assetId, c.lane, c.policy, c.wait, token: token,
                    startMs: start, durationMs: length, fadeInMs: fadeIn, fadeOutMs: fadeOut);
                if (!token.IsCancellationRequested) CheckAudio(result);
            }
            catch (OperationCanceledException) { }
        }

        void LateUpdate()
        {
            if (paused || !owner || !layer) return;
            if (movie != null) TickMovie();
            if (view == null) return;
            DrawBoard();
            if (view.waiting) return;
            boardMs += Time.unscaledDeltaTime * 1000;
            if (boardMs >= board.durationMs)
            {
                if (sequence.background) runner.FinishBackgroundBoard(true);
                else owner.MediaEnded(sequence, boardVisit);
                StopBoard();
                owner.SyncBackdrop(false);
            }
            else if (sequence.background) runner.BackgroundBoardMs = (int)boardMs;
            else runner.ElapsedMs = (int)boardMs;
        }

        public void Pause(bool pause)
        {
            paused = pause;
            if (sound) sound.Pause(pause);
            if (video)
            {
                if (pause) video.Pause();
                else
                {
                    deadline = Time.realtimeSinceStartup + 12;
                    if (video.isPrepared) video.Play();
                }
            }
            if (view != null) DrawBoard();
        }

        static void Cancel(ref CancellationTokenSource source)
        {
            var active = source;
            source = null;
            active?.Cancel();
            active?.Dispose();
        }

        void StopMovie()
        {
            if (video)
            {
                video.prepareCompleted -= Prepared;
                video.errorReceived -= Failed;
                video.loopPointReached -= Ended;
                video.Stop();
            }
            if (picture) { picture.enabled = false; Destroy(picture.gameObject); }
            picture = null;
            video = null;
            movie = null;
        }

        void StopBoard()
        {
            Cancel(ref boardSound);
            view?.Dispose();
            view = null;
            board = null;
            sequence = null;
            covered = false;
        }

        public void Stop()
        {
            Cancel(ref voice);
            StopMovie();
            StopBoard();
            if (sound) { sound.StopAll(); sound.Pause(false); }
            paused = false;
        }

        void OnDestroy() => Stop();
    }
}
