Shader "GTM300/TransparentSign"
{
    Properties
    {
        [PerRendererData] _MainTex ("RGB and alpha", 2D) = "black" {}
        _Rest ("Neutral pose", 2D) = "black" {}
        _Motion ("Motion", Range(0,1)) = 1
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
            sampler2D _MainTex;
            sampler2D _Rest;
            half _Motion;
            struct v2f { float4 vertex: SV_POSITION; float2 uv: TEXCOORD0; fixed4 color: COLOR; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }
            half4 unpackSign(sampler2D frame, float2 uv)
            {
                half3 rgb = tex2D(frame, uv).rgb;
                half mask = tex2D(frame, uv + float2(0.5,0)).r;
                #ifndef UNITY_COLORSPACE_GAMMA
                    mask = LinearToGammaSpace(mask.xxx).r;
                #endif
                // Remove white matte fringe. Keep the full horizontal signing space.
                half a = smoothstep(0.20, 0.94, mask) * smoothstep(0.08, 0.20, uv.y);
                return half4(saturate(rgb * 1.38 + 0.008) * a, a);
            }
            fixed4 frag(v2f i): SV_Target
            {
                float2 uv = clamp(i.uv,0.002,0.998) * float2(0.5,1);
                half4 pose = unpackSign(_MainTex, uv);
                if (_Motion < 1) pose = lerp(unpackSign(_Rest,uv),pose,_Motion);
                return half4(pose.rgb/max(0.001,pose.a),pose.a) * i.color;
            }
            ENDCG
        }
    }
}
