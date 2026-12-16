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
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes { float3 position : POSITION; float4 uv : TEXCOORD0; float2 cell : TEXCOORD1; float2 face : TEXCOORD2; half4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 cell : TEXCOORD2;
                float2 face : TEXCOORD3;
                float2 rockPosition : TEXCOORD1;
                half4 color : COLOR;
            };

            TEXTURE2D(_Excavation);
            SAMPLER(sampler_Excavation);
            float4 _Scan;
            float _ExcavationExtent;
            float _HasExcavation;
            half4 _ShellTint;
            float4 _Tool;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.rockPosition = input.position.xy;
                output.uv = input.uv;
                output.cell = input.cell;
                output.face = input.face;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.rockPosition;
                half grain = sin(p.x * 17 + sin(p.y * 11)) * sin(p.y * 21 - p.x * 7);
                half strata = sin(p.y * 5.2 + sin(p.x * 2.8) * 1.7);
                half fractures = smoothstep(0.85, 0.98, sin(p.x * 6 + p.y * 3 + sin(p.y * 4)));
                half relief = strata * 0.035 + grain * 0.017 - fractures * 0.023;
                float2 local = input.face;
                float east = abs(local.x);
                float northEast = abs(dot(local, float2(0.5, 0.866)));
                float southEast = abs(dot(local, float2(0.5, -0.866)));
                float bevelDist = max(east, max(northEast, southEast)) / 0.433;
                half bevel = smoothstep(0.75, 0.98, bevelDist);
                half face = (input.uv.w - 0.5) * 0.105 + local.y * 0.065;
                half rim = bevel * (local.y >= 0 ? 0.085 : -0.095);
                half seam = smoothstep(0.97, 1.0, bevelDist) * 0.024;
                half3 crust = _ShellTint.rgb + relief + face + rim - seam + input.uv.y * 0.025;
                if (input.uv.z > 0.5)
                {
                    half3 backing = _ShellTint.rgb * (0.59 + 0.13 * strata + 0.12 * bevel + grain * 0.08);
                    return half4(backing, 1);
                }
                crust = lerp(crust, input.color.rgb, input.uv.x * (0.32 + fractures * 0.22));
                half exposed = 0;
                half ring = 0;
                if (_HasExcavation > 0) exposed = SAMPLE_TEXTURE2D(_Excavation, sampler_Excavation, p / _ExcavationExtent + 0.5).r;
                if (_Scan.w > 0)
                {
                    float2 offset = input.cell - _Scan.xy;
                    float squared = dot(offset, offset);
                    if (squared <= _Scan.z * _Scan.z)
                    {
                        exposed = max(exposed, _Scan.w);
                        ring = (1 - smoothstep(0.0, 0.13, _Scan.z - sqrt(squared))) * _Scan.w;
                    }
                }
                half3 rock = crust;
                if (exposed > 0)
                {
                    half3 mineral = input.color.rgb * (0.76 + relief * 2.6 + face * 1.5) + rim * 0.67 - seam;
                    if (input.color.a >= 0.2)
                    {
                        half glint = smoothstep(0.92, 0.995, sin(dot(input.cell, float2(65, 91)) + _Time.y * 2.2));
                        if (input.color.a < 0.8)
                        {
                            half polish = smoothstep(0.65, 0.98, sin(p.x * 17 - p.y * 12 + _Time.y * 1.6));
                            mineral += 0.09 * polish + 0.13 * glint * (1 - bevel);
                        }
                        else
                        {
                            half facet = sin(dot(local, float2(31, 44)) + strata * 1.45);
                            half3 sheen = lerp(half3(0.06, 0.24, 0.27), half3(0.35, 0.17, 0.38),
                                0.5 + 0.5 * sin(p.x * 9 + p.y * 7 + _Time.y * 1.2));
                            mineral += sheen * (0.17 + 0.28 * facet * facet) + glint * 0.39 * (1 - bevel);
                        }
                    }
                    rock = lerp(crust, mineral, exposed);
                }
                if (_Tool.z > 0 && distance(input.cell, _Tool.xy) < 0.0001)
                {
                    half fill = 1 - smoothstep(_Tool.z * 0.88, _Tool.z * 0.88 + 0.035, bevelDist);
                    rock = lerp(rock, half3(1, 0.75, 0.33), fill * 0.76);
                    rock += half3(0.27, 0.15, 0.051) * _Tool.w * (1 - smoothstep(0.8, 1.0, bevelDist));
                }
                return half4(rock + half3(0.04, 0.23, 0.25) * ring, 1);
            }
            ENDHLSL
        }
    }
}
