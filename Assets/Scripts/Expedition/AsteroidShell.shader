Shader "Undergrid/Asteroid Shell"
{
    Properties
    {
        _ShellTint ("Shell tint", Color) = (0.19, 0.225, 0.29, 1)
        _CellScale ("Cell scale", Float) = 0.4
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

            struct Attributes { float3 position : POSITION; float4 uv : TEXCOORD0; float2 cell : TEXCOORD1; float2 seams : TEXCOORD2; half4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 cell : TEXCOORD2;
                float seams : TEXCOORD3;
                float2 rockPosition : TEXCOORD1;
                half4 color : COLOR;
            };

            TEXTURE2D(_Excavation);
            SAMPLER(sampler_Excavation);
            float4 _Scan;
            half4 _ShellTint;
            float _CellScale;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.rockPosition = input.position.xy;
                output.uv = input.uv;
                output.cell = input.cell;
                output.seams = input.seams.x;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.rockPosition;
                half dug = SAMPLE_TEXTURE2D(_Excavation, sampler_Excavation, p / 40.0 + 0.5).r;
                float distanceToScan = distance(input.cell, _Scan.xy);
                half scan = step(distanceToScan, _Scan.z) * _Scan.w;
                half ring = (1 - smoothstep(0.0, 0.13, abs(distanceToScan - _Scan.z))) * scan;
                half grain = sin(p.x * 17 + sin(p.y * 11)) * sin(p.y * 21 - p.x * 7);
                half strata = sin(p.y * 5.2 + sin(p.x * 2.8) * 1.7);
                half fractures = smoothstep(0.85, 0.98, sin(p.x * 6 + p.y * 3 + sin(p.y * 4)));
                half relief = strata * 0.035 + grain * 0.017 - fractures * 0.023;
                float2 local = (p - input.cell) / _CellScale;
                float east = local.x;
                float northEast = dot(local, float2(0.5, 0.866));
                float southEast = dot(local, float2(0.5, -0.866));
                float distanceToEdge = abs(east);
                float edge = east >= 0 ? 1 : 4;
                if (abs(northEast) > distanceToEdge)
                {
                    distanceToEdge = abs(northEast);
                    edge = northEast >= 0 ? 0 : 3;
                }
                if (abs(southEast) > distanceToEdge)
                {
                    distanceToEdge = abs(southEast);
                    edge = southEast >= 0 ? 2 : 5;
                }
                float hidden = fmod(floor(input.seams / exp2(edge)), 2.0);
                float bevelDist = distanceToEdge / 0.433;
                half bevel = smoothstep(0.75, 0.97, bevelDist) * (1 - hidden);
                half face = (input.uv.w - 0.5) * 0.105 + local.y * lerp(0.065, 0.018, hidden);
                half rim = bevel * (local.y >= 0 ? 0.085 : -0.095);
                half seam = smoothstep(0.96, 1.0, bevelDist) * 0.045 * (1 - hidden);
                half3 crust = _ShellTint.rgb + relief + face + rim - seam + input.uv.y * 0.025;
                if (input.uv.z > 0.5)
                {
                    half3 backing = _ShellTint.rgb * (0.25 + 0.12 * strata + 0.19 * bevel);
                    return half4(backing, 1);
                }
                crust = lerp(crust, input.color.rgb, input.uv.x * (0.32 + fractures * 0.22));
                half3 rock = lerp(crust, input.color.rgb + rim * 0.6 - seam, max(dug, scan));
                return half4(rock + half3(0.04, 0.23, 0.25) * ring, 1);
            }
            ENDHLSL
        }
    }
}
