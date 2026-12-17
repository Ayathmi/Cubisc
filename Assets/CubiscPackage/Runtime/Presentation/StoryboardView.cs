using System;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static UnityEngine.Object;

namespace Cubisc.Presentation
{
    /// <summary>The Studio monitor and the game share layer selection, timing, cropping and transitions.</summary>
    public sealed class StoryboardView : IDisposable
    {
        static void Release(UnityEngine.Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
        readonly Func<string,Texture2D> resolve;
        readonly Action<VideoPlayer,string> prepare;
        readonly Action<string> report;
        // One decoder for each visible movie, shared by the sequence monitor and story playback.
        // While scrubbing, coalesce frame requests until the previous seek completes.
        sealed class FilmLayer : IDisposable
        {
            public Clip clip;
            readonly Action<string> report;
            readonly RawImage image;
            readonly Material wipe;
            readonly VideoPlayer video;
            readonly int rate;
            readonly string sourceId;
            bool prepared, failed, shown, moving, seeking;
            long target, requested=-1;
            float deadline;
            public bool Waiting => video && !failed && (!shown || seeking || !image.texture);
            public FilmLayer(StoryboardView owner,RectTransform parent,Clip clip,int fps)
            {
                report=owner.report;this.clip=clip;sourceId=clip.assetId;rate=FilmTime.Rate(fps);
                image=DialogueControls.Rect(parent,"Layer "+clip.id,0,0,1,1).gameObject.AddComponent<RawImage>();
                image.enabled=false;image.raycastTarget=false;
                var rect=image.rectTransform;
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                var shader=Resources.Load<Shader>("FilmWipe");
                if(shader){wipe=new Material(shader);image.material=wipe;}
                try
                {
                    if(clip.op=="ShowCG")image.texture=owner.resolve(clip.assetId);
                    if(clip.op=="PlayVideo")
                    {
                        video=image.gameObject.AddComponent<VideoPlayer>();
                        video.sendFrameReadyEvents=true;
                        video.prepareCompleted+=Prepared;
                        video.errorReceived+=Failed;
                        video.frameReady+=Ready;
                        video.seekCompleted+=Seeked;
                        deadline=Time.realtimeSinceStartup+12;
                        owner.prepare(video,clip.assetId);
                    }
                }
                catch(Exception ex){Failed(video,ex.Message);}
            }
            void Prepared(VideoPlayer source)
            {
                if(failed||!image)return;
                prepared=true;
                if(source.canSetPlaybackSpeed&&source.frameRate>0)
                    source.playbackSpeed=Mathf.Clamp(rate/source.frameRate,.05f,8);
                source.Play();
                if(target>0)Seek();
            }
            void Failed(VideoPlayer source,string message)
            {
                if(failed||!image)return;
                failed=true;image.enabled=false;
                if(source)source.Stop();
                report?.Invoke(message);
            }
            void Seeked(VideoPlayer source) {seeking=false;}
            void Ready(VideoPlayer source,long frame)
            {
                if(failed||!image)return;
                shown=true;
                if(!moving && frame>=target && source.isPlaying)source.Pause();
            }
            void Seek()
            {
                if(!prepared||!video.canSetTime||seeking)return;
                deadline=Time.realtimeSinceStartup+4;
                requested=target;seeking=true;
                video.frame=target;
            }
            void TickMovie(long frame,bool run)
            {
                target=prepared && video.frameCount>0 ? Math.Min(frame,(long)video.frameCount-1):frame;
                moving=run;
                if(seeking && Time.realtimeSinceStartup>deadline)seeking=false;
                if((!shown || !image.texture) && Time.realtimeSinceStartup>deadline)
                {
                    Failed(video,"Video decode timed out");
                    return;
                }
                if(!prepared||failed)return;
                if(!shown && video.frame>=0 && video.texture)shown=true;
                if(!shown)return;
                if(video.frame==target)seeking=false;
                if(!run)
                {
                    if(video.isPlaying)video.Pause();
                    if(video.frame!=target && target!=requested)Seek();
                    if(video.frame==target)requested=target;
                }
                else
                {
                    if(!video.isPlaying && (video.frameCount==0||target+1<(long)video.frameCount))video.Play();
                    if(Math.Abs(video.frame-target)>Math.Max(4,rate/5) && requested!=target)Seek();
                }
                image.texture=video.texture;
            }
            static float Ramp(int n,int duration)=>duration<2?1:Mathf.Clamp01(n/(float)(duration-1));
            public void Draw(int local,int length,Vector2 size,bool run)
            {
                if(failed||!image)return;
                local=Mathf.Clamp(local,0,length-1);
                if(video)TickMovie((long)clip.sourceFrame+local,run);
                var source=image.texture;
                if(!source||failed)return;
                var extent=StageFraming.Extent(image,source,size,clip.op=="ShowCG");
                var key=FilmTime.Pose(clip,local,length);
                var r=image.rectTransform;
                r.sizeDelta=Vector2.Scale(extent,new Vector2(key.width,key.height))*.01f;
                r.anchoredPosition=new Vector2(size.x*key.x/1920f,-size.y*key.y/1080f);
                r.localScale=Vector3.one*(key.scale*.01f);
                r.localRotation=Quaternion.Euler(0,0,-key.rotation);
                int a=FilmTime.Effect(clip.transitionIn),b=FilmTime.Effect(clip.transitionOut);
                float enter=a>0?Ramp(local,clip.fadeInFrames):1;
                float exit=b>0?Ramp(length-1-local,clip.fadeOutFrames):1;
                if(wipe)wipe.SetVector("_Effects",new Vector4(a,enter,b,exit));
                image.color=new Color(1,1,1,key.opacity*(wipe?1:enter*exit));
                image.enabled=true;
            }
            public void Dispose()
            {
                if(video)
                {
                    video.prepareCompleted-=Prepared;video.errorReceived-=Failed;
                    video.frameReady-=Ready;video.seekCompleted-=Seeked;
                    video.Stop();
                }
                if(wipe)Release(wipe);
                if(image){image.enabled=false;Release(image.gameObject);}
            }
            public void BringForward(){if(image)image.transform.SetAsLastSibling();}
            public bool Reuse(Clip next,int fps)
            {
                if(next==null||clip.id!=next.id||next.assetId!=sourceId||rate!=FilmTime.Rate(fps))return false;
                clip=next;return true;
            }
            public bool Hit(Vector2 screen,Camera camera)=>image&&image.enabled&&
                RectTransformUtility.RectangleContainsScreenPoint(image.rectTransform,screen,camera);
        }


        Board board;
        readonly RectTransform surface;
        FilmLayer[] layers;
        Clip[] chosen;
        public bool waiting;
        public StoryboardView(Board board,RectTransform stage,Func<string,Texture2D> resolve,
            Action<VideoPlayer,string> prepare, Action<string> report)
        {
            this.board=board;
            this.resolve=resolve; this.prepare=prepare; this.report=report;
            surface=DialogueControls.Rect(stage,"Program",0,0,stage.rect.width,stage.rect.height);
            surface.gameObject.AddComponent<RectMask2D>();
            int count=Mathf.Clamp(board.visualTracks,1,FilmTime.MaxLayers);
            layers=new FilmLayer[count];chosen=new Clip[count];
        }
        public void Resize(Vector2 size) => surface.sizeDelta=size;
        public void SetBoard(Board next)
        {
            board=next;
            int count=Mathf.Clamp(next.visualTracks,1,FilmTime.MaxLayers);
            if(count==layers.Length)return;
            for(int i=count;i<layers.Length;i++)layers[i]?.Dispose();
            Array.Resize(ref layers,count);Array.Resize(ref chosen,count);
        }
        public Clip Pick(Vector2 screen,Camera camera,Clip selected)
        {
            Clip top=null;
            for(int i=layers.Length-1;i>=0;i--)
            {
                var layer=layers[i];
                if(layer==null||!layer.Hit(screen,camera))continue;
                if(layer.clip==selected)return selected;
                top??=layer.clip;
            }
            return top;
        }
        public bool Draw(int frame,bool play,string backdrop=null,Clip draft=null)
        {
            frame=Mathf.Clamp(frame,0,FilmTime.Total(board)-1);
            waiting=false;
            Array.Clear(chosen,0,chosen.Length);
            foreach(var original in board.clips)
            {
                var clip=draft!=null&&draft.id==original.id?draft:original;
                if(clip.op=="PlayAudio"||clip.layer<0||clip.layer>=chosen.Length||frame<FilmTime.In(board,clip))continue;
                if(frame>=FilmTime.Out(board,clip) && !(clip.hold && clip.op=="ShowCG") && !(clip.op=="PlayVideo" && clip.durationMs==0))continue;
                var current=chosen[clip.layer];
                if(current==null||current.startMs<=clip.startMs)chosen[clip.layer]=clip;
            }
            bool hides=false,sort=false;
            for(int i=0;i<chosen.Length;i++)
            {
                var c=chosen[i];
                if(layers[i]!=null?!layers[i].Reuse(c,board.fps):c!=null)
                {
                    layers[i]?.Dispose();
                    layers[i]=c==null?null:new FilmLayer(this,surface,c,board.fps);
                    sort=true;
                }
                if(c==null)continue;
                hides|=backdrop==c.assetId;
                int length=c.op=="PlayVideo"&&c.durationMs==0?FilmTime.Total(board)-FilmTime.In(board,c):FilmTime.Length(board,c);
                layers[i].Draw(frame-FilmTime.In(board,c),length,surface.sizeDelta,play);
                waiting|=layers[i].Waiting;
            }
            if(sort)foreach(var layer in layers)layer?.BringForward();
            return hides;
        }
        public void Dispose()
        {
            foreach(var layer in layers)layer?.Dispose();
            if(surface){surface.gameObject.SetActive(false);Release(surface.gameObject);}
        }
    }
}
