Shader "Mixiang/Nocturne Mist"
{
    SubShader
    {
        // After the opaque depth copy, before the quartz, crystal and interaction indicators.
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 Vert(float3 positionOS : POSITION) : SV_POSITION
            {
                return float4(positionOS.xy, 0, 1);
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q,q.yzx + 33.33);
                return frac((q.x+q.y)*q.z);
            }

            float Noise(float2 p)
            {
                float2 a = floor(p), u = frac(p);
                u = u*u*(3-2*u);
                return lerp(lerp(Hash(a), Hash(a+float2(1,0)), u.x),
                            lerp(Hash(a+float2(0,1)), Hash(a+1), u.x), u.y);
            }

            float Drift(float2 p)
            {
                float density = 0;
                float weight = .51;
                [unroll] for (int j = 0; j < 5; ++j)
                {
                    density += weight * Noise(p);
                    p = mul(float2x2(1.72,-1.28,1.28,1.72),p) + 7.1;
                    weight *= .51;
                }
                return density;
            }

            // Distant vertical threads and beads. Their width is expressed in screen pixels.
            float Rain(float2 p, float t)
            {
                float column = floor(p.x*83);
                float r = Hash(float2(column,7));
                float x = abs(frac(p.x*83) - (.12 + .76*r)) * _ScreenParams.y / 83;
                float y = frac(p.y + Hash(float2(column,19)) + t*(.012 + .012*r)) * _ScreenParams.y;
                float thread = saturate(1-x) * exp2(-y*.009) * .15;
                float bead = saturate(1.3-x) * exp2(-y*.52);
                return (.04 + r*r*r) * (thread + bead);
            }

            // Condensation on the two horizontal inlays of RT_Table only. All positions in metres.
            half4 Dew(float2 pos)
            {
                pos = mul(float2x2(.89,-.46,.46,.89),pos);
                float2 cell = floor(pos * 6);
                float seed = Hash(cell);
                float2 centre = .25 + .5 * float2(Hash(cell+33), Hash(cell+11));
                float2 d = (frac(pos * 6) - centre) / (.047 + .135 * seed * seed);
                float r = length(d);
                float aa = clamp(fwidth(r), .04, .37);
                float bead = (1 - smoothstep(1-aa,1+aa,r)) * smoothstep(.45,.8,seed);
                float shine = saturate(1 - 1.8*length(d - float2(-.35,.46)));
                float edge = smoothstep(.55,1,r);
                float3 glint = float3(.046,.061,.09) + .16*edge + 1.4*shine;
                return half4(glint,.4 * bead);
            }

            half4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(positionCS);
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 world = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                bool sky = LinearEyeDepth(depth,_ZBufferParams) > 60;
                if (!sky && world.y > 1.4)
                {
                    if (abs(world.y - 1.561) < .003 && length(world.xz) < 2.63)
                        return Dew(world.xz);
                    return 0;
                }

                float2 p = uv - .5;
                #if UNITY_UV_STARTS_AT_TOP
                    p.y *= -_ProjectionParams.x;
                #endif
                p.x *= _ScreenParams.x / _ScreenParams.y;
                float t = _Time.y;
                float2 q = p * float2(3.1,5.3);
                float deep = Drift(q + float2(.009*t,9.3));
                float haze = Drift(q*1.8 + float2(-.016*t,deep*2.6));
                float vapor = smoothstep(.24,.88, .43*deep + .57*haze);
                float rim = smoothstep(.18,.65,length(p));
                float sea = 1 - smoothstep(-.52,-.06,p.y);
                float shafts = .55 + .45*Noise(float2(p.x*12,t*.017));
                float light = (.13 + rim*.36 + sea*.94) * vapor*vapor;
                float3 color = float3(.0013,.0023,.0047) + float3(.061,.089,.131) * light;
                color += float3(.006,.01,.017) * shafts * smoothstep(-.25,.61,p.y);
                color *= 1 - .62*smoothstep(.48,1.04,length(p));
                color += float3(.19,.34,.48) * (Rain(p,t) + .5*Rain(p*1.49+4,t*.6)) * (.36 + smoothstep(-.4,.5,p.y));
                color += float3(.026,.036,.056) * sea * smoothstep(.41,.72,haze);
                float veil = (1 - smoothstep(-.09, 1.38,world.y)) * (.57 + .42*vapor);
                return half4(color, sky ? 1 : veil);
            }
            ENDHLSL
        }
    }
}
