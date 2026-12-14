Shader "Undergrid/Asteroid Shell"
{
    Properties
    {
        _ShellTint ("Shell tint", Color) = (0.19, 0.225, 0.29, 1)
        _Excavation ("Excavation", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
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

            TEXTURE2D(_Excavation);
            SAMPLER(sampler_Excavation);
            float4 _Scan;
            half4 _ShellTint;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.rockPosition = input.position.xy;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.rockPosition;
                half dug = SAMPLE_TEXTURE2D(_Excavation, sampler_Excavation, p / 40.0 + 0.5).r;
                float distanceToScan = distance(p, _Scan.xy);
                half scan = (1 - smoothstep(_Scan.z - 0.52, _Scan.z, distanceToScan)) * _Scan.w;
                half ring = (1 - smoothstep(0.0, 0.13, abs(distanceToScan - _Scan.z))) * _Scan.w;
                half grain = sin(p.x * 17 + sin(p.y * 11)) * sin(p.y * 21 - p.x * 7);
                half strata = sin(p.y * 5.2 + sin(p.x * 2.8) * 1.7);
                half fractures = smoothstep(0.85, 0.98, sin(p.x * 6 + p.y * 3 + sin(p.y * 4)));
                half relief = strata * 0.035 + grain * 0.017 - fractures * 0.023;
                half3 crust = _ShellTint.rgb + relief + input.uv.y * 0.035;
                crust = lerp(crust, input.color.rgb, input.uv.x * (0.32 + fractures * 0.22));
                half3 rock = lerp(crust, input.color.rgb, max(dug, scan));
                return half4(rock + half3(0.04, 0.23, 0.25) * ring, 1);
            }
            ENDHLSL
        }
    }
}
