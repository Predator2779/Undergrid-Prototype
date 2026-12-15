Shader "Undergrid/Expedition Beam"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half width = abs(input.uv.y - 0.5) * 2 / max(0.001, input.uv.x);
                half falloff = (1 - smoothstep(0.15, 1, width)) *
                    (1 - smoothstep(0.15, 1, input.uv.x)) * smoothstep(0, 0.08, input.uv.x);
                return half4(0.57, 0.86, 1, falloff * 0.20);
            }
            ENDHLSL
        }
    }
}
