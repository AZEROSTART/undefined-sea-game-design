Shader "Mixiang/Invitation Ink"
{
    Properties
    {
        _MainTex ("Glyphs", 2D) = "white" {}
        _Written ("Written", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _Written;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 paper : TEXCOORD1; };

            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(position);
                o.uv = uv;
                o.paper = position.xy;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float cut = i.paper.x + .018*sin(621*i.paper.y) + .008*sin(1360*i.paper.y);
                float d = lerp(-.17,.17,_Written) - cut;
                float ink = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).a;
                return half4(float3(3.6,1.31,.54) + 3*exp(-abs(d)*90), ink*smoothstep(-.013,.006,d));
            }
            ENDHLSL
        }
    }
}
