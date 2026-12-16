using System;
using System.Collections.Generic;
using System.IO;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // Metadata comes from Unity's actual video backend. An imported movie occupies
        // one timeline frame per source frame, even if the sequence frame rate differs.
        void ProbeImportedVideo(Media item)
        {
            if(item?.kind=="video")ReadFilmInfo(item,null).Forget();
        }
        async UniTask ReadFilmInfo(Media item, Action complete)
        {
            var owner=P;
            string path=item.path;
            var host=new GameObject("Video metadata");
            host.transform.SetParent(transform,false);
            try
            {
                var player=host.AddComponent<VideoPlayer>();
                string error=null;
                player.errorReceived+=(s,text)=>error=text;
                PrepareVideo(player,AssetPath(item.id));
                float timeout=Time.realtimeSinceStartup+15;
                while(player && !player.isPrepared && error==null && Time.realtimeSinceStartup<timeout)
                    await UniTask.NextFrame();
                if(!this||owner!=P||!owner.assets.Contains(item)||item.path!=path)return;
                if(!player||!player.isPrepared||error!=null||player.frameCount==0||player.frameCount>int.MaxValue)
                    throw new InvalidDataException(error??L("无法读取视频帧数，检查编码","Unable to read video frame count. Check the codec."));
                item.frameCount=(int)player.frameCount;
                item.sourceFps=player.frameRate;
                Commit(false);complete?.Invoke();
            }
            catch(Exception e){if(this&&P==owner)Notify(e.Message,true);}
            finally{if(host)Destroy(host);}
        }

        static void PrepareVideo(VideoPlayer source,string path)
        {
            if(!File.Exists(path))throw new FileNotFoundException(L("找不到视频","Video not found"));
            source.playOnAwake=false;
            source.source=VideoSource.Url;
            source.url=new Uri(path).AbsoluteUri;
            source.audioOutputMode=VideoAudioOutputMode.None;
            source.renderMode=VideoRenderMode.APIOnly;
            source.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;
            source.waitForFirstFrame=true;
            source.Prepare();
        }

        // One decoder for each visible movie, shared by the sequence monitor and story playback.
        // While scrubbing, coalesce frame requests until the previous seek completes.
        sealed class FilmLayer : IDisposable
        {
            public Clip clip;
            readonly StudioApp app;
            readonly RawImage image;
            readonly Material wipe;
            readonly VideoPlayer video;
            readonly int rate;
            readonly string sourceId;
            bool prepared, failed, shown, moving, seeking;
            long target, requested=-1;
            float deadline;
            public bool Waiting => video && !failed && (!shown || seeking || !image.texture);
            public FilmLayer(StudioApp app,RectTransform parent,Clip clip,int fps)
            {
                this.app=app;this.clip=clip;sourceId=clip.assetId;rate=FilmTime.Rate(fps);
                image=RectAt(parent,"Layer "+clip.id,0,0,1,1).gameObject.AddComponent<RawImage>();
                image.enabled=false;image.raycastTarget=false;
                var rect=image.rectTransform;
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                var shader=Resources.Load<Shader>("FilmWipe");
                if(shader){wipe=new Material(shader);image.material=wipe;}
                try
                {
                    if(clip.op=="ShowCG")image.texture=app.LoadImage(clip.assetId);
                    if(clip.op=="PlayVideo")
                    {
                        video=image.gameObject.AddComponent<VideoPlayer>();
                        video.sendFrameReadyEvents=true;
                        video.prepareCompleted+=Prepared;
                        video.errorReceived+=Failed;
                        video.frameReady+=Ready;
                        video.seekCompleted+=Seeked;
                        deadline=Time.realtimeSinceStartup+12;
                        PrepareVideo(video,app.AssetPath(clip.assetId));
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
                if(app)app.Notify(message,true);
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
                    Failed(video,L("视频解码超时","Video decode timed out"));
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
                float fit=Mathf.Min(size.x/source.width,size.y/source.height);
                var key=FilmTime.Pose(clip,local,length);
                var r=image.rectTransform;
                r.sizeDelta=new Vector2(source.width*key.width,source.height*key.height)*(.01f*fit);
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
                if(wipe)Destroy(wipe);
                if(image){image.enabled=false;Destroy(image.gameObject);}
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

        sealed class FilmMonitor : IDisposable
        {
            readonly StudioApp app;
            Board board;
            readonly RectTransform surface;
            FilmLayer[] layers;
            Clip[] chosen;
            public bool waiting;
            public FilmMonitor(StudioApp owner,Board board,RectTransform stage)
            {
                app=owner;this.board=board;
                var size=stage.sizeDelta;
                float width=Mathf.Min(size.x,size.y*16/9);
                float height=width*9/16;
                surface=RectAt(stage,"Program",.5f*(size.x-width),.5f*(size.y-height),width,height);
                surface.gameObject.AddComponent<RectMask2D>();
                int count=Mathf.Clamp(board.visualTracks,1,FilmTime.MaxLayers);
                layers=new FilmLayer[count];chosen=new Clip[count];
            }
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
                        layers[i]=c==null?null:new FilmLayer(app,surface,c,board.fps);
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
                if(surface)Destroy(surface.gameObject);
            }
        }
    }
}
