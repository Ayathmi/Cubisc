Shader "Cubisc/FilmWipe"
{
    Properties
    {
        [PerRendererData] _MainTex ("Layer", 2D) = "white" {}
        _Effects ("In type, progress, out type, progress", Vector) = (0,1,0,1)
        _Color ("Color",Color) = (1,1,1,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct In { float4 pos : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Out { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 p : TEXCOORD1; };
            sampler2D _MainTex;
            float4 _Effects, _ClipRect, _Color;
            Out vert(In v)
            {
                Out o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv; o.color=v.color * _Color; o.p=v.pos.xy;
                return o;
            }
            float hash(float2 p)
            {
                float3 a=frac(p.xyx * float3(.1031,.11369,.13787));
                a+=dot(a,a.yzx+19.19);
                return frac((a.x+a.y)*a.z);
            }
            float mask(float mode,float t,float2 uv)
            {
                if(mode<.5 || t>=1)return 1;
                if(t<=0)return 0;
                if(mode<1.5)return t;
                float progress=uv.x;
                if(mode>2.5 && mode<3.5)
                    progress=length(uv-.5)*1.414214;
                if(mode>3.5 && mode<4.5)
                {
                    float2 tile=uv*float2(24,14);
                    float2 cell=floor(tile);
                    float parity=frac(.5*(cell.x+cell.y));
                    progress=parity+.28*hash(cell)+.44*length(frac(tile)-.5)*.707107;
                }
                if(mode>4.5)
                {
                    // A serpentine stroke with curved edges and small gaps between bristles.
                    float y=(uv.y*.915+.042+sin(uv.x*6.6)*.02+uv.x*.037)*8;
                    float row=clamp(floor(y),0,7);
                    float x=lerp(uv.x,1-uv.x,step(.5,frac(row*.5)));
                    float bristle=hash(float2(floor(y*84),row));
                    float edge=abs(frac(y)-.5);
                    x=x*.80+edge*edge*.41+.055*bristle+.04*sin(y*3.14);
                    progress=saturate((row+x)/8);
                }
                return 1-smoothstep(t-.006,t+.006,progress);
            }
            fixed4 frag(Out i) : SV_Target
            {
                fixed4 c=tex2D(_MainTex,i.uv)*i.color;
                c.a*=mask(_Effects.x,_Effects.y,i.uv)*mask(_Effects.z,_Effects.w,i.uv);
                #ifdef UNITY_UI_CLIP_RECT
                c.a*=UnityGet2DClipping(i.p,_ClipRect);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
