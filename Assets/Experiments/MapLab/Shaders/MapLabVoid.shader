// v1.78: бездна под оторванным краем (LORE §17.0). Лист далеко под картой:
// тёмный градиент по высоте кадра и редкие тёплые огоньки — огни земли внизу
// (люди считают их звёздами). Огоньки — по ячейкам мира, слегка мерцают.
Shader "Kingdom Survival/MapLab/Void"
{
    Properties
    {
        _Top ("Цвет вверху кадра", Color) = (0.135, 0.15, 0.19, 1)
        _Bottom ("Цвет внизу кадра", Color) = (0.075, 0.082, 0.11, 1)
        _LightColor ("Огоньки", Color) = (1, 0.82, 0.55, 1)
        _Lights ("Доля ячеек с огоньком", Float) = 0.035
        _CellSize ("Ячейка огоньков, ед.", Float) = 5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Background+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "MapLabCommon.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Top;
                float4 _Bottom;
                float4 _LightColor;
                float _Lights;
                float _CellSize;
            CBUFFER_END

            float VoidHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.world);
                o.screen = ComputeScreenPos(o.positionCS);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float sy = saturate(i.screen.y / max(1e-5, i.screen.w));
                float3 c = lerp(_Bottom.rgb, _Top.rgb, smoothstep(0.0, 1.0, sy));
                // Огоньки: одна точка на ячейку, если ячейке выпало.
                float2 g = i.world.xz / max(0.5, _CellSize);
                float2 cell = floor(g);
                float h = VoidHash(cell);
                if (h < _Lights)
                {
                    float2 at = float2(VoidHash(cell + 17.3), VoidHash(cell + 41.9)) * 0.7 + 0.15;
                    float d = length(frac(g) - at) * _CellSize;
                    float size = lerp(0.12, 0.32, VoidHash(cell + 5.1));
                    float glow = saturate(1.0 - d / size);
                    float twinkle = 0.7 + 0.3 * sin(_Time.y * lerp(0.6, 1.8, h / max(1e-4, _Lights)) + h * 60.0);
                    c += _LightColor.rgb * glow * glow * twinkle * lerp(0.4, 1.0, VoidHash(cell + 9.7));
                }
                return float4(c, 1);
            }
            ENDHLSL
        }
    }
}
