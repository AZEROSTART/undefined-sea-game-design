Shader "Mixiang/Invitation Haze"
{
    SubShader
    {
        Tags { "Queue"="Transparent-90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _Weather;

            float4 Vert(float3 pos : POSITION) : SV_POSITION { return float4(pos.xy,0,1); }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.103,.0973));
                q += dot(q,q.yzx + 33.33);
                return frac((q.x+q.y)*q.z);
            }

            float Cloud(float2 p)
            {
                float2 a = floor(p), f = smoothstep(0,1,frac(p));
                return lerp(lerp(Hash(a),Hash(a+float2(1,0)),f.x),
                            lerp(Hash(a+float2(0,1)),Hash(a+1),f.x),f.y);
            }

            half4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(pos);
                float z = LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
                float2 p = uv - .5;
                #if UNITY_UV_STARTS_AT_TOP
                    p.y *= -_ProjectionParams.x;
                #endif
                p.x *= _ScreenParams.x / _ScreenParams.y;
                float t = _Weather.x, heat = _Weather.y, mist = _Weather.z;
                float2 q = p*float2(3.5,7) + float2(-.14*t, .065*t);
                float n = Cloud(q)*.52 + .31*Cloud(2.9*q + .21*t) + .17*Cloud(q*6.1);
                float shaft = p.x - p.y*.46 - .1*n;
                float beam = Cloud(float2(shaft*13,t*.15)) * .64 + .36*Cloud(float2(shaft*46,t*.18));
                float halo = exp(-2.7*length(p - float2(.38,.29))) * (beam*beam*4 + .32);
                float depth = smoothstep(.8,6,z);
                float3 tint = lerp(float3(.24,.42,.59),float3(.36,.075,.038),heat);
                float fog = mist * (.19 + halo) * n * n;
                return half4(tint * (.36 + halo), saturate(depth*fog + heat*.24*depth*n));
            }
            ENDHLSL
        }
    }
}
