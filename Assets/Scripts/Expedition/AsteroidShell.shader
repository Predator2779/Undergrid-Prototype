Shader "Undergrid/Asteroid Shell"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Excavation ("Excavation", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes { float3 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 rockPosition : TEXCOORD1;
                half4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Excavation);
            SAMPLER(sampler_Excavation);
            float4x4 _RockWorldToLocal;
            float4 _Scan;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.rockPosition = mul(_RockWorldToLocal, float4(world, 1)).xy;
                output.uv = input.uv;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float2 p = input.rockPosition;
                half dug = SAMPLE_TEXTURE2D(_Excavation, sampler_Excavation, p / 32.0 + 0.5).r;
                float distanceToScan = distance(p, _Scan.xy);
                half scan = (1 - smoothstep(_Scan.z - 0.52, _Scan.z, distanceToScan)) * _Scan.w;
                half ring = (1 - smoothstep(0.0, 0.13, abs(distanceToScan - _Scan.z))) * _Scan.w;
                half grain = sin(p.x * 17 + sin(p.y * 11)) * sin(p.y * 21 - p.x * 7);
                half3 crust = half3(0.25, 0.28, 0.34) + grain * 0.025;
                half3 rock = lerp(crust, sprite.rgb * input.color.rgb, max(dug, scan));
                return half4(rock + half3(0.04, 0.23, 0.25) * ring, sprite.a * input.color.a);
            }
            ENDHLSL
        }
    }
}
