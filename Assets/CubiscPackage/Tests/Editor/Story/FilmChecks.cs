using System;
using System.Collections.Generic;

namespace Cubisc.Story.Tests
{
    public static class FilmChecks
    {
        static void Check(bool valid,string message)
        {
            if(!valid)throw new Exception("Film check failed: "+message);
        }
        public static string Run()
        {
            foreach(var fps in new[]{24,25,30,60})
            {
                for(int frame=0;frame<=fps*124;frame++)
                {
                    int ms=FilmTime.Ms(frame,fps);
                    Check(FilmTime.Frame(ms,fps)==frame,"round trip");
                    var code=FilmTime.Code(frame,fps);
                    Check(FilmTime.Parse(code,fps,out int value)&&value==frame,"timecode");
                }
                Check(!FilmTime.Parse("00:60:00",fps,out _),"invalid second");
                Check(!FilmTime.Parse("00:00:"+fps,fps,out _),"invalid frame");
                var b=new Board{fps=fps,durationMs=1};
                var c=new Clip{id="clip",op="PlayVideo",layer=1,sourceFrame=3,transitionIn="Wipe",fadeInFrames=4,
                    transitionOut="Brush",fadeOutFrames=5};
                b.clips.Add(c);
                FilmTime.Range(b,c,7,101);
                Check(FilmTime.Total(b)==108&&FilmTime.Out(b,c)==108,"video length");
                var first=FilmKey.Default;
                first.opacity=0;FilmTime.SetKey(c,first);
                var last=FilmKey.Default;
                last.frame=100;last.x=200;last.y=-150;last.rotation=120;last.width=200;last.height=50;last.scale=110;
                FilmTime.SetKey(c,last);FilmTime.SetKey(c,last);
                var mid=FilmTime.Pose(c,50,101);
                Check(c.keys.Count==2&&mid.x==100&&mid.y==-75&&mid.rotation==60&&mid.opacity==.5f&&
                    mid.width==150&&mid.height==75&&mid.scale==105,"transform interpolation");
                var right=FilmTime.Split(b,c,57,"second");
                Check(c.startMs+c.durationMs==right.startMs&&right.startMs+right.durationMs==b.durationMs,"continuous boundaries");
                Check(FilmTime.Length(b,c)==50&&FilmTime.Length(b,right)==51&&right.sourceFrame==53&&right.layer==1,"split source");
                Check(FilmTime.Pose(right,0,51).x==100&&right.transitionOut=="Brush"&&c.transitionOut=="None","split envelope");
                FilmTime.Trim(b,right,63,100);
                Check(right.sourceFrame==59&&FilmTime.In(b,right)==63&&FilmTime.Out(b,right)==100,"trim");
                FilmTime.ChangeRate(b,fps==60?24:60);
                Check(FilmTime.Total(b)==108&&FilmTime.Length(b,right)==37&&FilmTime.In(b,right)==63,"switch rate");
                var errors=new List<string>();FilmTime.Validate(b,errors);
                Check(errors.Count==0,"valid sequence");
                right.layer=2;FilmTime.Validate(b,errors);
                Check(errors.Count!=0,"reject invalid layer");

                var motion=new Board{id="sequence",name="第一幕",fps=fps,durationMs=1};
                var shot=new Clip{id="keyed"};
                motion.clips.Add(shot);
                FilmTime.Range(motion,shot,4,101);
                FilmTime.Write(shot,1,15,60);
                Check(shot.keys.Count==0&&FilmTime.Pose(shot,100,101).y==60,"static transform");
                FilmTime.Animate(shot,0,0,true);
                FilmTime.Write(shot,0,100,200);
                FilmTime.Animate(shot,4,30,true);
                FilmTime.Write(shot,4,50,80);
                Check(FilmTime.Pose(shot,40,101).x==80&&FilmTime.Pose(shot,40,101).scale==90,"sparse channels");
                var k=shot.keys[0];
                k.outgoing.Set(0,0);
                shot.keys[0]=k;
                k=shot.keys[3];k.incoming.Set(0,0);shot.keys[3]=k;
                Check(Math.Abs(FilmTime.Value(shot,0,25)-31.25f)<.0001f,"cubic handles");
                FilmTime.Write(shot,0,100,200);
                Check(FilmTime.Value(shot,0,25)==31.25f,"editing preserves handles");
                FilmTime.Write(shot,4,100,70);
                FilmTime.Animate(shot,4,40,false);
                Check(shot.keys.Count==2&&shot.keys.TrueForAll(key=>key.channels==1)&&
                      FilmTime.Pose(shot,99,101).scale==90,"stopwatch clears one channel and freezes value");
                var original=shot.CopyForEdit();
                var part=FilmTime.Split(motion,shot,44,"part");
                FilmTime.Trim(motion,part,51,93);
                for(int i=0;i<101;i++)
                {
                    if(i>=40 && (i<47||i>=89))continue;
                    var v=FilmTime.Value(i<40?shot:part,0,i<40?i:i-47);
                    Check(Math.Abs(v-FilmTime.Value(original,0,i))<.001f,"trimmed cubic");
                }
                motion.name="幕间 · 休息";
                Check(motion.id=="sequence"&&motion.DisplayName=="幕间 · 休息","sequence identity");
                errors.Clear();FilmTime.Validate(motion,errors);Check(errors.Count==0,"valid sparse keys");
                k=shot.keys[0];k.outgoing.Set(6,1);shot.keys[0]=k;
                FilmTime.Validate(motion,errors);Check(errors.Count!=0,"reject unkeyed tangent");
            }
            return "Film PASS | 24/25/30/60, split, trim, stopwatch, sparse keys, Hermite curves, static values, identity and layers.";
        }
    }
}
