// Темнота подземной арены (01.12.2026): плоскость на уровне земли поверх
// всего нижнего кадра умножает цвет на освещённость — общий сумрак плюс
// тёплые пятна факелов и проёмов (мир XZ). Рисуется последней, без глубины.
// Слой объектов и строки «впереди бойца» берут цвет из нижнего кадра — там
// темнота уже есть.
Shader "Hidden/Kingdom Survival/MapLab Arena Darkness"
{
    Properties
    {
        _Ambient ("Сумрак", Color) = (0.55, 0.53, 0.52, 1)
        _LightColor ("Цвет огня", Color) = (1.0, 0.78, 0.5, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off
            Blend DstColor Zero

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Ambient;
                float4 _LightColor;
            CBUFFER_END

            // x, y — мир XZ; z — радиус; w — сила.
            float4 _ArenaLights[16];
            float _ArenaLightCount;

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 xz : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.xz = world.xz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 lit = _Ambient.rgb;
                [loop] for (int l = 0; l < 16; l++)
                {
                    if (l >= (int)_ArenaLightCount)
                        break;
                    float4 L = _ArenaLights[l];
                    float f = saturate(1.0 - distance(i.xz, L.xy) / max(0.01, L.z));
                    f = f * f * (3.0 - 2.0 * f);
                    lit += _LightColor.rgb * f * L.w;
                }
                return float4(min(lit, 1.08), 1);
            }
            ENDHLSL
        }
    }
}
