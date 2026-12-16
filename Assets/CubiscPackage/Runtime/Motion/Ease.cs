using System;

namespace Cubisc.Motion
{
    public enum Ease : byte
    {
        Linear,
        InQuad, OutQuad, InOutQuad,
        InCubic, OutCubic, InOutCubic,
        InQuart, OutQuart, InOutQuart,
        InQuint, OutQuint, InOutQuint,
        InSine, OutSine, InOutSine,
        InExpo, OutExpo, InOutExpo,
        InCirc, OutCirc, InOutCirc,
        InBack, OutBack, InOutBack,
        InElastic, OutElastic, InOutElastic,
        InBounce, OutBounce, InOutBounce
    }

    public static class Easing
    {
        // Curves share their incoming half. Exact endpoints avoid floating point drift.
        public static float Sample(Ease ease, float time)
        {
            if (time <= 0) return 0;
            if (time >= 1) return 1;
            if (ease == Ease.Linear) return time;
            int n = (int)ease - 1;
            int curve = n / 3;
            switch (n % 3)
            {
                case 0: return Incoming(curve, time);
                case 1: return 1 - Incoming(curve, 1 - time);
                default: return time < .5f
                    ? .5f * Incoming(curve, 2 * time)
                    : 1 - .5f * Incoming(curve, 2 * (1 - time));
            }
        }

        static float Incoming(int curve, float t)
        {
            float sq = t * t;
            switch (curve)
            {
                case 0: return sq;
                case 1: return sq * t;
                case 2: return sq * sq;
                case 3: return sq * sq * t;
                case 4: return (float)(1 - Math.Cos(t * Math.PI * .5));
                case 5: return (float)((Math.Pow(2, 10 * t) - 1) / 1023);
                case 6: return (float)(1 - Math.Sqrt(1 - sq));
                case 7: return sq * (2.70158f * t - 1.70158f);
                case 8: return (float)(Math.Cos((1 - t) * Math.PI * 6.5) * Math.Pow(2, 10 * (t - 1)));
                case 9: return 1 - Bounce(1 - t);
                default: return t;
            }
        }

        static float Bounce(float t)
        {
            if (t < 1f / 2.75f) return 7.5625f * t * t;
            if (t < 2f / 2.75f) { t -= 1.5f / 2.75f; return .75f + 7.5625f * t * t; }
            if (t < 2.5f / 2.75f) { t -= 2.25f / 2.75f; return .9375f + 7.5625f * t * t; }
            t -= 2.625f / 2.75f;
            return .984375f + 7.5625f * t * t;
        }
    }
}
