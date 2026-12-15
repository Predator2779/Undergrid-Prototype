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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _SectorPhase;
            float _SkyTime;

            struct Attributes { float3 position : POSITION; };
            struct Varyings { float4 position : SV_POSITION; float2 sky : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.sky = world.xy - _WorldSpaceCameraPos.xy * 0.79 + _SectorPhase.xy;
                return output;
            }

            float Hash(float2 coord)
            {
                float3 p = frac(coord.xyx * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float2 coord)
            {
                float2 cell = floor(coord);
                float2 t = frac(coord);
                t = t * t * (3 - 2 * t);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), t.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), t.x), t.y);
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

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.sky;
                float2 mist = p + _SkyTime * float2(0.62, -0.26);
                p += _SkyTime * float2(-0.19, 0.073);
                half cloud = smoothstep(0.23, 0.80, Noise(mist * 0.011) * 0.76 + Noise(mist * 0.029) * 0.24);
                half3 dusk = half3(0.0040, 0.0085, 0.020);
                half3 nebula = lerp(half3(0.037, 0.073, 0.135), half3(0.081, 0.043, 0.119), Noise(mist * 0.018)) * cloud;
                half faint = Stars(p * 0.75, 0.60, 0.021);
                half bright = Stars(p * 0.29 + float2(37.2, 19.8), 0.57, 0.018);
                return half4(dusk + nebula + faint * half3(0.22, 0.35, 0.59) + bright * half3(0.58, 0.72, 0.93), 1);
            }
            ENDHLSL
        }
    }
}
