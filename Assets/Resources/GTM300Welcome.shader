Shader "GTM300/Welcome"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Phase ("Elapsed seconds", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off Cull Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Phase;
            struct v2f { float4 vertex: SV_POSITION; float2 uv: TEXCOORD0; fixed4 color: COLOR; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }
            float bubble(float2 p)
            {
                float2 q = abs(p) - float2(54,28);
                float box = length(max(q,0)) + min(max(q.x,q.y),0) - 52;
                // A gently tapered tail, joined to the rounded glass body.
                float2 a = p - float2(-25,-55);
                float2 b = float2(-33,-50);
                float t = saturate(dot(a,b)/dot(b,b));
                float tail = length(a-b*t) - lerp(34,4,t);
                float join = saturate(.5 + .5*(tail-box)/12);
                return lerp(tail,box,join) - 12*join*(1-join);
            }
            half4 frag(v2f i): SV_Target
            {
                float2 p = (i.uv-.5)*float2(1120,720);
                float2 q = p-float2(0,87);
                float aa = max(.65,fwidth(p.x)*.75);
                float3 mint = float3(.44,1,.90);
                float3 blue = float3(.22,.49,.98);
                float3 light = lerp(blue,mint,saturate(.52-q.x/310+q.y/430));
                float2 r = q / float2(365,265);
                float alpha = pow(saturate(1-dot(r,r)),3)*.32;
                float3 col = light;
                if (abs(q.x)<116 && abs(q.y)<120)
                {
                    float d = bubble(q);
                    float body = 1-smoothstep(-aa,aa,d);
                    float edge = exp(-abs(d)*.34);
                    float shine = saturate(.45+q.y/160-q.x/460);
                    float3 glass = light*(.29 + shine*.50 + exp(-abs(d)*.064)*.31);
                    glass += float3(.45,.72,.8)*edge + .15*pow(shine,6);
                    // A travelling pulse through five round-ended waveform bars.
                    float k = clamp(round(q.x/28),-2,2);
                    float pulse = .5+.5*cos(_Phase*11-k*1.45);
                    float h = (1-abs(k)*.36)*(20+24*pulse);
                    float wave = length(float2(q.x-k*28, max(0,abs(q.y)-h)))-7.6;
                    glass = lerp(glass, float3(.96,1,1), 1-smoothstep(-aa,aa,wave));
                    col = lerp(col, glass, body);
                    alpha = lerp(alpha,1,body);
                }
                // Indeterminate shimmer, independent of STT readiness.
                float trackDistance = length(float2(max(0,abs(p.x)-140),p.y+179))-3;
                float glow = saturate(1-abs(p.x-lerp(-215,215,smoothstep(0,1,_Phase)))/115);
                float rail = 1-smoothstep(-aa,aa,trackDistance);
                col = lerp(col,lerp(float3(.22,.32,.45),mint,glow),rail);
                alpha = max(alpha,rail*.98);
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif
                return half4(col,alpha)*i.color;
            }
            ENDCG
        }
    }
}
