using System;
using System.Collections.Generic;
using System.Globalization;

namespace Cubisc.Story
{
    // Position uses a 1920 x 1080 reference frame. Width, height and uniform scale
    // are separate percentages of the aspect-fitted image. Opacity is 0..1.
    [Serializable]
    public struct FilmKey
    {
        // A frame can contain several independent properties. A missing bit is
        // transparent to the interpolation of that property, not a held value.
        public int frame, channels;
        public float x, y, width, height, scale, rotation, opacity;
        public FilmTangents incoming, outgoing;
        public static FilmKey Default => new FilmKey { channels=127, width=100, height=100, scale=100, opacity=1 };
        public float Get(int i) => i switch {0=>x,1=>y,2=>width,3=>height,4=>scale,5=>rotation,6=>opacity,_=>throw new ArgumentOutOfRangeException()};
        public void Put(int i,float v)
        {
            switch(i)
            {
                case 0:x=v;break; case 1:y=v;break; case 2:width=v;break; case 3:height=v;break;
                case 4:scale=v;break;case 5:rotation=v;break;case 6:opacity=v;break;
                default:throw new ArgumentOutOfRangeException();
            }
        }
    }

    // Slopes are in property units per source frame. Unspecified sides are linear.
    [Serializable]
    public struct FilmTangents
    {
        public int mask;
        public float x,y,width,height,scale,rotation,opacity;
        public float Get(int i,float linear)=>(mask&(1<<i))==0?linear:
            i switch {0=>x,1=>y,2=>width,3=>height,4=>scale,5=>rotation,6=>opacity,_=>throw new ArgumentOutOfRangeException()};
        public void Set(int i,float? slope)
        {
            if(!slope.HasValue){mask&=~(1<<i);return;}
            float v=slope.Value;
            mask|=1<<i;
            switch(i)
            {
                case 0:x=v;break;case 1:y=v;break;case 2:width=v;break;case 3:height=v;break;
                case 4:scale=v;break;case 5:rotation=v;break;case 6:opacity=v;break;
                default:throw new ArgumentOutOfRangeException();
            }
        }
    }

    /// <summary>Editorial ranges are [in, out). The on-disk v1 contract keeps millisecond boundaries.</summary>
    public static class FilmTime
    {
        public const int MaxLayers = 32;
        public static int Rate(int fps) => fps == 24 || fps == 25 || fps == 30 ? fps : 60;
        public static int Frame(long ms,int fps) => (int)Math.Min(int.MaxValue,(Math.Max(0,ms)*Rate(fps)+500)/1000);
        public static int Ms(int frame,int fps) => (int)Math.Min(int.MaxValue,((long)Math.Max(0,frame)*1000+Rate(fps)/2)/Rate(fps));
        public static int Total(Board b) => Math.Max(1,Frame(b.durationMs,b.fps));
        public static int In(Board b,Clip c) => Frame(c.startMs,b.fps);
        public static int Out(Board b,Clip c) => Math.Max(In(b,c)+1,Frame((long)c.startMs+c.durationMs,b.fps));
        public static int Length(Board b,Clip c) => Out(b,c)-In(b,c);

        public static string Code(int frame,int rate)
        {
            int fps=Rate(rate), f=Math.Max(0,frame);
            return string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",f/fps/60,f/fps%60,f%fps);
        }
        public static bool Parse(string text,int rate,out int frame)
        {
            frame=0;
            var parts=(text??"").Trim().Split(':');
            if(parts.Length==1)return int.TryParse(text,out frame) && frame>=0;
            int fps=Rate(rate);
            if(parts.Length!=3 || !int.TryParse(parts[0],out int m) || !int.TryParse(parts[1],out int s) ||
               !int.TryParse(parts[2],out int f) || m<0 || m>1440 || s<0 || s>=60 || f<0 || f>=fps)return false;
            frame=(m*60+s)*fps+f;
            return true;
        }
        public static void Range(Board b,Clip c,int first,int length)
        {
            if(first<0||length<1||first+(long)length>Rate(b.fps)*86400L)throw new ArgumentOutOfRangeException(nameof(length));
            // Rounding a start and a length separately introduces +/-1 ms errors at split boundaries.
            c.startMs=Ms(first,b.fps);
            c.durationMs=Ms(first+length,b.fps)-c.startMs;
            b.durationMs=Math.Max(b.durationMs,c.startMs+c.durationMs);
        }

        public static void ChangeRate(Board b,int rate)
        {
            int fps=Rate(rate), old=Rate(b.fps);
            if(fps==old)return;
            int duration=Total(b);
            foreach(var c in b.clips)
            {
                int start=In(b,c), end=Out(b,c);
                c.startMs=Ms(start,fps);
                if(c.durationMs>0)c.durationMs=Ms(end,fps)-c.startMs;
            }
            b.durationMs=Ms(duration,fps);
            b.fps=fps;
        }

        public const int ChannelCount=7;
        public static float Min(int i)=>i<2?-100000:i==5?-36000:0;
        public static float Max(int i)=>i<2?100000:i==5?36000:i==6?1:10000;
        public static bool Enabled(Clip c,int i)=>(c.animated&(1<<i))!=0;
        public static bool Has(FilmKey key,int i)=>(key.channels&(1<<i))!=0;
        public static float Evaluate(FilmKey a,FilmKey b,int i,float frame,out float slope)
        {
            float size=b.frame-a.frame;
            if(size<=0){slope=0;return a.Get(i);}
            float t=(frame-a.frame)/size;
            float start=a.Get(i),end=b.Get(i),linear=(end-start)/size;
            float left=a.outgoing.Get(i,linear),right=b.incoming.Get(i,linear);
            if(left==linear&&right==linear){slope=linear;return start+(end-start)*t;}
            // Cubic Hermite with handles at one third of the segment, not a
            // second approximation of the curve used by the preview renderer.
            float p=left*size,q=right*size;
            float cubic=2*(start-end)+p+q,quadratic=3*(end-start)-2*p-q;
            slope=(p+t*(2*quadratic+t*3*cubic))/size;
            return Math.Max(Min(i),Math.Min(Max(i),start+t*(p+t*(quadratic+t*cubic))));
        }
        public static float Value(Clip clip,int i,float frame)
        {
            if(!Enabled(clip,i))return clip.pose.Get(i);
            int before=-1;
            for(int n=0;n<clip.keys.Count;n++)
            {
                var key=clip.keys[n];
                if(!Has(key,i))continue;
                if(key.frame==frame)return key.Get(i);
                if(key.frame>frame)return before<0?key.Get(i):Evaluate(clip.keys[before],key,i,frame,out _);
                before=n;
            }
            return before<0?clip.pose.Get(i):clip.keys[before].Get(i);
        }
        public static FilmKey Pose(Clip clip,int frame,int length)
        {
            var a=clip.pose;
            a.frame=Math.Max(0,Math.Min(frame,length-1));
            a.channels=clip.animated;
            for(int i=0;i<ChannelCount;i++)if(Enabled(clip,i))a.Put(i,Value(clip,i,a.frame));
            return a;
        }
        public static void SetKey(Clip c,FilmKey key)
        {
            if(key.channels==0)return;
            c.animated|=key.channels;
            int n=c.keys.FindIndex(k=>k.frame>=key.frame);
            if(n<0)c.keys.Add(key);
            else if(c.keys[n].frame==key.frame)
            {
                var target=c.keys[n];
                for(int i=0;i<ChannelCount;i++)if(Has(key,i))
                {
                    target.Put(i,key.Get(i));
                    if((key.incoming.mask&(1<<i))!=0)target.incoming.Set(i,key.incoming.Get(i,0));
                    if((key.outgoing.mask&(1<<i))!=0)target.outgoing.Set(i,key.outgoing.Get(i,0));
                }
                target.channels|=key.channels;c.keys[n]=target;
            }
            else c.keys.Insert(n,key);
        }
        public static void Write(Clip c,int i,int frame,float value)
        {
            value=Math.Max(Min(i),Math.Min(Max(i),value));
            if(!Enabled(c,i)){c.pose.Put(i,value);return;}
            var key=FilmKey.Default;key.channels=1<<i;key.frame=frame;key.Put(i,value);SetKey(c,key);
        }
        public static void RemoveKey(Clip c,int i,int frame)
        {
            for(int n=c.keys.Count-1;n>=0;n--)
            {
                var k=c.keys[n];
                if(!Has(k,i)||(frame>=0&&k.frame!=frame))continue;
                k.channels&=~(1<<i);
                k.incoming.Set(i,null);k.outgoing.Set(i,null);
                if(k.channels==0)c.keys.RemoveAt(n);else c.keys[n]=k;
                if(frame>=0&&!c.keys.Exists(a=>Has(a,i)))c.pose.Put(i,k.Get(i));
            }
        }
        public static void Animate(Clip c,int i,int frame,bool on)
        {
            if(on==Enabled(c,i))return;
            if(on)
            {
                c.animated|=1<<i;
                Write(c,i,frame,c.pose.Get(i));
            }
            else
            {
                c.pose.Put(i,Value(c,i,frame));
                c.animated&=~(1<<i);
                RemoveKey(c,i,-1);
            }
        }
        // Bake only the property crossing a trim boundary. A tangent left in
        // linear mode needs its old secant preserved if the other side was curved.
        static void Boundary(Clip c,int i,int frame)
        {
            int prev=c.keys.FindLastIndex(k=>Has(k,i)&&k.frame<=frame);
            int next=c.keys.FindIndex(k=>Has(k,i)&&k.frame>frame);
            if(prev>=0&&c.keys[prev].frame==frame)return;
            if(prev<0&&next<0)return;
            var point=FilmKey.Default;point.channels=1<<i;point.frame=frame;
            if(prev<0||next<0)point.Put(i,Value(c,i,frame));
            else
            {
                var a=c.keys[prev];var b=c.keys[next];
                point.Put(i,Evaluate(a,b,i,frame,out float m));
                if(((a.outgoing.mask|b.incoming.mask)&(1<<i))!=0)
                {
                    float line=(b.Get(i)-a.Get(i))/(b.frame-a.frame);
                    a.outgoing.Set(i,a.outgoing.Get(i,line));
                    b.incoming.Set(i,b.incoming.Get(i,line));
                    c.keys[prev]=a;c.keys[next]=b;
                    point.incoming.Set(i,m);point.outgoing.Set(i,m);
                }
            }
            SetKey(c,point);
        }
        public static void Trim(Board b,Clip c,int first,int end)
        {
            int trim=first-In(b,c),length=end-first, old=Length(b,c);
            if(trim<0||end>Out(b,c)||length<1)throw new ArgumentOutOfRangeException(nameof(first));
            if(trim==0&&length==old)return;
            for(int i=0;i<ChannelCount;i++)if(Enabled(c,i))
            {
                if(trim>0)Boundary(c,i,trim);
                if(trim+length<old)Boundary(c,i,trim+length-1);
            }
            c.keys.RemoveAll(k=>k.frame<trim||k.frame>=trim+length);
            for(int n=0;n<c.keys.Count;n++){var k=c.keys[n];k.frame-=trim;c.keys[n]=k;}
            c.sourceFrame+=trim;
            c.fadeInFrames=Math.Min(length,c.fadeInFrames);
            c.fadeOutFrames=Math.Min(length,c.fadeOutFrames);
            Range(b,c,first,length);
        }

        public static Clip Split(Board b,Clip c,int at,string id)
        {
            int start=In(b,c),end=Out(b,c);
            if(at<=start||at>=end||string.IsNullOrEmpty(id))throw new ArgumentOutOfRangeException(nameof(at));
            var right=new Clip
            {
                id=id,assetId=c.assetId,op=c.op,track=c.track,lane=c.lane,policy=c.policy,wait=c.wait,
                layer=c.layer,startMs=c.startMs,durationMs=c.durationMs,sourceFrame=c.sourceFrame,
                pose=c.pose,animated=c.animated,from=c.from,to=c.to,hold=c.hold,transitionOut=c.transitionOut,fadeOutFrames=c.fadeOutFrames,
                keys=c.keys==null?new List<FilmKey>():new List<FilmKey>(c.keys)
            };
            Trim(b,right,at,end);
            Trim(b,c,start,at);
            c.transitionOut="None";c.fadeOutFrames=0;c.hold=false;
            b.clips.Add(right);
            return right;
        }

        public static int Effect(string id) => id switch
        {
            "Fade"=>1,"Wipe"=>2,"Radial"=>3,"Checker"=>4,"Brush"=>5,_=>0
        };

        static bool Between(float n,float lo,float hi) => n>=lo&&n<=hi;
        public static void Validate(Board b,List<string> errors)
        {
            if(b.fps!=Rate(b.fps)||b.visualTracks<1||b.audioTracks<1||b.visualTracks>MaxLayers||b.audioTracks>MaxLayers)
                errors.Add(b.DisplayName+" 帧率或轨道数无效");
            if(b.clips==null)return;
            foreach(var c in b.clips)
            {
                if(c==null)continue;
                int length=Length(b,c);
                string label=b.DisplayName+" / "+c.id;
                bool audio=c.op=="PlayAudio";
                bool Valid(string effect,int count) => count>=0 && count<=length &&
                    (effect=="None"||(Effect(effect)>0 && (!audio||effect=="Fade") && count>0));
                if(c.layer<0||c.layer>=(audio?b.audioTracks:b.visualTracks)||c.sourceFrame<0||
                   (long)c.sourceFrame+length>int.MaxValue||!Valid(c.transitionIn,c.fadeInFrames)||!Valid(c.transitionOut,c.fadeOutFrames))
                    errors.Add(label+" 轨道、源帧或转场范围无效");
                if((c.animated&~127)!=0||audio&&c.animated!=0)errors.Add(label+" 动画属性无效");
                for(int i=0;i<ChannelCount;i++)if(!Between(c.pose.Get(i),Min(i),Max(i)))errors.Add(label+" 静态参数无效");
                int previous=-1;
                if(c.keys==null){errors.Add(label+" 缺少关键帧列表");continue;}
                foreach(var k in c.keys)
                {
                    if(k.frame<=previous||k.frame>=length||k.channels==0||(k.channels&c.animated)!=k.channels||
                        ((k.incoming.mask|k.outgoing.mask)&~k.channels)!=0||!Between(k.x,-100000,100000)||
                        !Between(k.y,-100000,100000)||!Between(k.rotation,-36000,36000)||!Between(k.opacity,0,1)||
                        !Between(k.width,0,10000)||!Between(k.height,0,10000)||!Between(k.scale,0,10000))
                    { errors.Add(label+" 关键帧重复、越界或数值无效"); break; }
                    previous=k.frame;
                    for(int i=0;i<ChannelCount;i++)if(!Between(k.incoming.Get(i,0),-1000000,1000000)||!Between(k.outgoing.Get(i,0),-1000000,1000000))errors.Add(label+" 切线无效");
                }
            }
        }
    }
}
