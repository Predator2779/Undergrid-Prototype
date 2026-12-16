Shader "Undergrid/Sector Sky"
{
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _SkyTime;

            struct Attributes
            {
                float3 position : POSITION;
                float4 broadFog : TEXCOORD0;
                float4 fineFog : TEXCOORD1;
                float4 colorFog : TEXCOORD2;
                float3 horizontal : TEXCOORD3;
                float3 vertical : TEXCOORD4;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 stars : TEXCOORD0;
                nointerpolation float4 broadFog : TEXCOORD1;
                nointerpolation float4 fineFog : TEXCOORD2;
                nointerpolation float4 colorFog : TEXCOORD3;
                float3 horizontal : TEXCOORD4;
                float3 vertical : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                // Вершины заданы в координатах тумана. У звёзд своя скорость дрейфа.
                output.stars = input.position.xy + _SkyTime * float2(-0.81, 0.333);
                output.broadFog = input.broadFog;
                output.fineFog = input.fineFog;
                output.colorFog = input.colorFog;
                output.horizontal = input.horizontal;
                output.vertical = input.vertical;
                return output;
            }

            float Hash(float2 coord)
            {
                float3 p = frac(coord.xyx * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half Stars(float2 coord, float density, float size)
            {
                float2 cell = floor(coord);
                float seed = Hash(cell);
                float2 star = 0.18 + float2(Hash(cell + 41.3), Hash(cell - 49.7)) * 0.64;
                float distanceToStar = length(frac(coord) - star);
                float antialias = max(fwidth(coord.x), fwidth(coord.y)) * 0.85;
                half visible = 1 - smoothstep(size, size + antialias, distanceToStar);
                half flicker = 0.73 + 0.27 * sin(_SkyTime * (0.7 + seed * 1.6) + seed * 51.0);
                return visible * step(density, seed) * (0.25 + 0.75 * seed) * flicker;
            }

            float Fog(float4 nodes, float x, float y)
            {
                return lerp(lerp(nodes.x, nodes.y, x), lerp(nodes.z, nodes.w, x), y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 x = saturate(input.horizontal);
                float3 y = saturate(input.vertical);
                x = x * x * (3 - 2 * x);
                y = y * y * (3 - 2 * y);
                half cloud = smoothstep(0.23, 0.80, Fog(input.broadFog, x.x, y.x) * 0.76
                    + Fog(input.fineFog, x.y, y.y) * 0.24);
                half3 dusk = half3(0.0040, 0.0085, 0.020);
                half3 nebula = lerp(half3(0.037, 0.073, 0.135), half3(0.081, 0.043, 0.119),
                    Fog(input.colorFog, x.z, y.z)) * cloud;
                half faint = Stars(input.stars * 0.75, 0.60, 0.021);
                half bright = Stars(input.stars * 0.29 + float2(37.2, 19.8), 0.57, 0.018);
                return half4(dusk + nebula + faint * half3(0.22, 0.35, 0.59) + bright * half3(0.58, 0.72, 0.93), 1);
            }
            ENDHLSL
        }
    }
}
