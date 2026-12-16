#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // Optional local fixture for the Player regression workspace only.
        async UniTask CheckTimelineFrames(Func<string,UniTask> capture=null)
        {
            string[] args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-cubiscFilmCheck");
            if(index<0)return;
            if(index+1>=args.Length||!File.Exists(args[index+1]))throw new IOException("Missing -cubiscFilmCheck source");
            if(P==null||!args.Contains("-cubiscStudioSelfCheck"))throw new InvalidOperationException("Missing self-check workspace");
            Dismiss();Clear(toast);toastUntil=0;
            var item=store.ImportAsset(folder,args[index+1]);P.assets.Insert(0,item);
            await ReadFilmInfo(item,null);
            if(item.frameCount<20)throw new InvalidDataException("Video probe failed or fixture too short");
            var board=new Board{id="QA"+ID(),durationMs=1};
            SetBoardName(board,L("转场与动画","Transitions and motion"));
            P.boards.Add(board);Timeline(board);
            InsertClip(item,false);
            if(FilmTime.Length(board,cut.clip)!=item.frameCount || FilmTime.Total(board)!=item.frameCount)
                throw new InvalidOperationException("Video conformance lost frames");
            var c=cut.clip;
            c.transitionOut="Brush";c.fadeOutFrames=Math.Min(18,item.frameCount/2);
            c.transitionIn="Radial";c.fadeInFrames=Math.Min(12,item.frameCount/2);
            var key=FilmKey.Default;key.channels=1|16;FilmTime.SetKey(c,key);
            key.frame=item.frameCount-1;key.scale=115;key.x=40;FilmTime.SetKey(c,key);
            Commit(false);
            cut.mode=1;
            await UniTask.DelayFrame(3);
            async UniTask<Texture> At(int destination)
            {
                SeekFilm(destination);
                float stop=Time.realtimeSinceStartup+12;
                int last=-1;
                while(Time.realtimeSinceStartup<stop)
                {
                    await UniTask.NextFrame();
                    if(cut==null)break;
                    var player=cut.stage.GetComponentInChildren<VideoPlayer>();
                    if(!player||!player.isPrepared)continue;
                    last=(int)player.frame;
                    var layer=player.GetComponent<RawImage>();
                    if(layer.enabled&&layer.texture&&Math.Abs(last-destination)<=1)
                    {
                        if(!layer.material || layer.material.shader.name!="Cubisc/FilmWipe" || !layer.material.shader.isSupported)
                            throw new InvalidOperationException("Missing wipe shader");
                        return layer.texture;
                    }
                }
                throw new TimeoutException("Video frame "+destination+" unavailable. Last decoded "+last);
            }
            Color32[] Pixels(Texture texture)
            {
                var temp=RenderTexture.GetTemporary(64,36,0,RenderTextureFormat.ARGB32);
                var prev=RenderTexture.active;
                var read=new Texture2D(64,36,TextureFormat.RGB24,false);
                try
                {
                    Graphics.Blit(texture,temp);RenderTexture.active=temp;
                    read.ReadPixels(new Rect(0,0,64,36),0,0,false);read.Apply();
                    return read.GetPixels32();
                }
                finally{RenderTexture.active=prev;RenderTexture.ReleaseTemporary(temp);Destroy(read);}
            }
            var first=Pixels(await At(1));
            int target=item.frameCount*2/3;
            var next=Pixels(await At(target));
            int changed=0;
            for(int i=0;i<next.Length;i++)if(Math.Abs(first[i].r-next[i].r)+Math.Abs(first[i].g-next[i].g)+Math.Abs(first[i].b-next[i].b)>18)changed++;
            if(changed<10)throw new InvalidDataException("Decoded frames identical. Use a moving test pattern");
            if(capture!=null)await capture("VideoTimeline");
            cut.mode=0;FilmProperties();
            foreach(string phase in new[]{"入场","出场"})
            {
                var button=cut.prop.GetComponentsInChildren<Button>().Single(t=>t.name.StartsWith(phase+"   /"));
                button.onClick.Invoke();
                var tips=cut.menu.GetComponentsInChildren<TipTarget>();
                if(tips.Length!=6)throw new InvalidOperationException("Missing transition guides");
                var targetTip=tips.Single(t=>t.name==EffectName("Brush"));
                targetTip.OnPointerEnter(new PointerEventData(EventSystem.current));
                await UniTask.Delay(370,ignoreTimeScale:true);
                if(!helpCard||hintTitle!=phase+"    /    "+EffectName("Brush"))
                    throw new InvalidOperationException("Transition hover failed");
                if(phase=="出场"&&capture!=null)await capture("Transitions");
                CloseFilmMenu();
            }
            cut.mode=1;FilmProperties();
            await At(item.frameCount/5);
            ToggleDesk();
            float timeout=Time.realtimeSinceStartup+6;
            while(cut.at<target && Time.realtimeSinceStartup<timeout)await UniTask.NextFrame();
            PauseDesk();
            if(cut.at<target)throw new TimeoutException("Timeline playback stalled");
            await At(target);
            CutClip(0);
            if(cut.clip.sourceFrame!=target || board.clips.Count!=2)
                throw new InvalidOperationException("Split did not advance source");
            await UniTask.DelayFrame(3);
            await At(target+1);
            if(capture!=null)await capture("VideoSplit");
            // Simulate pointer movement on the actual UGUI targets, including
            // monitor-space conversion and an upward track move after splitting.
            var desk=cut;
            var root=desk.screen;
            var monitor=desk.monitor;
            var decoder=desk.stage.GetComponentInChildren<VideoPlayer>();
            void Drag(Gesture gesture,Vector2 start,Vector2 delta,Action checkPreview=null)
            {
                var evt=new PointerEventData(EventSystem.current){position=start,pressPosition=start};
                gesture.OnPointerDown(evt);gesture.OnBeginDrag(evt);
                evt.delta=delta;evt.position+=delta;
                gesture.OnDrag(evt);checkPreview?.Invoke();gesture.OnEndDrag(evt);
            }
            Vector2 ScreenPoint(RectTransform rect,Vector2 pt)=>
                RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(pt));
            desk.dragMode=true;
            var initial=FilmTime.Pose(desk.clip,desk.Local,item.frameCount);
            var origin=ScreenPoint(desk.stage,desk.stage.rect.center);
            Drag(desk.stage.GetComponent<Gesture>(),origin,new Vector2(38,-22)*scale,()=>{
                if(desk.ghost==null||FilmTime.Value(desk.ghost,0,desk.Local)<=initial.x||
                    FilmTime.Value(desk.clip,0,desk.Local)!=initial.x)
                    throw new InvalidOperationException("Monitor drag draft failed");
            });
            var moved=FilmTime.Pose(desk.clip,desk.Local,item.frameCount);
            if(moved.x<=initial.x||moved.y<=initial.y||FilmTime.Enabled(desk.clip,1)||
                !desk.clip.keys.Exists(k=>k.frame==desk.Local&&k.channels==1))
                throw new InvalidOperationException("Monitor drag keyed the wrong axes");
            FilmUndo(false);
            if(Math.Abs(FilmTime.Value(desk.clip,0,desk.Local)-initial.x)>.001f)throw new InvalidOperationException("Undo did not restore X");
            FilmUndo(true);
            if(cut!=desk||desk.screen!=root||desk.monitor!=monitor||!decoder||
                desk.stage.GetComponentInChildren<VideoPlayer>()!=decoder||
                Math.Abs(FilmTime.Value(desk.clip,0,desk.Local)-moved.x)>.001f)
                throw new InvalidOperationException("Undo rebuilt the sequence or decoder");
            ToggleCurves();
            var graph=desk.tab.GetComponentsInChildren<Gesture>().First(g=>g.name=="Curve editor");
            var marker=graph.GetComponentsInChildren<RectTransform>().Where(t=>t.name=="Curve key").ElementAt(1);
            float px=desk.rulerWidth/desk.span;
            int old=desk.Local;
            Drag(graph,ScreenPoint(marker,marker.rect.center),new Vector2(2*px,-5)*scale);
            if(!desk.clip.keys.Exists(k=>k.frame==old+2&&k.channels==1))throw new InvalidOperationException("Curve point move failed");
            await UniTask.DelayFrame(3);
            if(capture!=null)await capture("CurveEditor");
            var beforeKeys=desk.clip.keys.Where(k=>FilmTime.Has(k,4)).Select(k=>k.frame).ToArray();
            var control=desk.prop.GetComponentsInChildren<Button>().Single(t=>t.name=="Watch.0");
            control.onClick.Invoke();
            await UniTask.DelayFrame(3);
            if(FilmTime.Enabled(desk.clip,0) || desk.clip.keys.Any(k=>FilmTime.Has(k,0)) ||
                !desk.clip.keys.Where(k=>FilmTime.Has(k,4)).Select(k=>k.frame).SequenceEqual(beforeKeys))
                throw new InvalidOperationException("Stopwatch affected a different property");
            FilmUndo(false);
            if(!FilmTime.Enabled(desk.clip,0)||desk.screen!=root)throw new InvalidOperationException("Restore property animation");
            ToggleCurves();
            var strip=desk.tab.GetComponentsInChildren<Gesture>().First(g=>g.name=="Strip."+desk.clip.id);
            var rect=(RectTransform)strip.transform;
            var pos=rect.anchoredPosition;
            Drag(strip,ScreenPoint(rect,rect.rect.center),new Vector2(-2*px,TrackHeight)*scale,()=>{
                var expected=pos+new Vector2(-2*px,TrackHeight);
                if(Vector2.Distance(rect.anchoredPosition,expected)>.1f||desk.ghost?.layer!=1||desk.clip.layer!=0)
                    throw new InvalidOperationException("Timeline drag preview disagrees with target");
            });
            if(desk.clip.layer!=1||FilmTime.In(desk.board,desk.clip)!=target-2)
                throw new InvalidOperationException("Timeline drag lost new range");
            FilmUndo(false);
            FilmHelp();
            if(!desk.menu||desk.menu.GetComponentsInChildren<Button>().Length!=1)
                throw new InvalidOperationException("Shortcut guide must be read-only");
            if(capture!=null)await capture("FilmKeys");
            CloseFilmMenu();
            Debug.Log("CUBISC_CURVES_PASS drag, in-place history, curve, layer, shortcuts");
            Dismiss();
            Debug.Log("CUBISC_FILM_PASS frames="+item.frameCount+" source="+item.sourceFps+" sequence="+board.fps+" changed="+changed);
        }
    }
}
#endif
