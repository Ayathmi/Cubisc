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

        Cubisc.Presentation.StoryboardView CreateMonitor(Board board, RectTransform stage) =>
            new Cubisc.Presentation.StoryboardView(board, stage, LoadImage,
                (video,id) => PrepareVideo(video,AssetPath(id)), message=>Notify(message,true));
    }
}
