Shader "GTM300/Glass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Shape ("Width height radius style", Vector) = (1000,280,55,0)
        _Active ("Active", Range(0,1)) = 0
        _Stroke ("Panel stroke", Range(0,1)) = 1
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
            float4 _Shape;
            float _Active, _Stroke;
            struct v2f { float4 vertex: SV_POSITION; float2 uv: TEXCOORD0; fixed4 color: COLOR; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }
            half4 frag(v2f i): SV_Target
            {
                float2 uv = i.uv;
                float2 p = (uv - 0.5) * _Shape.xy;
                float2 d = abs(p) - _Shape.xy * 0.5 + _Shape.z;
                float sd = length(max(d,0)) + min(max(d.x,d.y),0) - _Shape.z;
                float aa = max(0.6,fwidth(sd));
                float alpha = 1.0 - smoothstep(-aa,0.0,sd);
                float edge = smoothstep(-2.6-aa,-1.1,sd);
                float highlight = saturate(0.12 + pow(uv.y,5)*0.52 + pow(1-uv.x,4)*0.2);
                float3 color;
                if (_Shape.w > 1.5)
                {
                    float2 q = (uv-float2(0.5,0.46))*float2(2.6,2.0);
                    color = lerp(float3(.22,.34,.65),float3(.23,.68,.74),uv.x);
                    alpha = pow(saturate(1-dot(q,q)),2)*0.46;
                }
                else if (_Shape.w > 0.5)
                {
                    color = lerp(float3(.16,.255,.34),float3(.23,.36,.45),uv.y);
                    color = lerp(color,lerp(float3(.32,.86,.92),float3(.64,1,.92),uv.y),_Active);
                    color += edge * (highlight + .09) * .59;
                    alpha *= .88 + .12*_Active;
                }
                else
                {
                    color = lerp(float3(.06,.095,.16),float3(.14,.205,.285),uv.y);
                    color += float3(.035,.08,.10)*pow(saturate(1-uv.x),3)*uv.y;
                    color += float3(.055,.035,.08)*uv.x*(1-uv.y);
                    color += _Stroke * (edge*highlight*.86 + exp(min(sd,0)*.075)*.034);
                    alpha *= .87 + _Stroke*edge*.12;
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,alpha)*i.color;
            }
            ENDCG
        }
    }
}
