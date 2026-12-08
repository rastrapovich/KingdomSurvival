// Рисованная стена уступа (пакет скал ревизии 06): рисунок на непрерывной
// ленте вдоль обрыва, свет уже нарисован — второго освещения нет, только
// мягкий тон по стороне к свету и тень рельефа. Стены, обращённые от
// камеры, не рисуются (по нормали наружу всего куска): там видна площадка.
// Подошва и травяная кромка лежат на земле — их чуть ближе к камере, чтобы
// не мерцать с рельефом. Мягкая альфа рисунка (растворение подошвы и
// кромки) — смешиванием; стена рисуется после карточек (они уже в кадре).
Shader "Kingdom Survival/MapLab/Cliff"
{
    Properties
    {
        _ColorAdjust ("Коррекция автора: яркость, тон°, насыщенность", Vector) = (1, 0, 1, 0)
        _ColorLevels ("Уровни: вход чёрная, 1−вход белая, гамма−1, выход чёрная", Vector) = (0, 0, 0, 0)
        _ColorLevelsOut ("Уровни: 1−выход белая", Vector) = (0, 0, 0, 0)
        _MainTex ("Стена (RGBA)", 2D) = "white" {}
        _ShadeTex ("Shade (R свет, G затенение)", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0.05, 0.95)) = 0.5
        _AlphaFloor ("Отбросить бледную кайму: альфа ниже порога, 0 — нет", Range(0, 0.9)) = 0
        _MapSize ("Map size", Float) = 256
        _ShadowTint ("Shadow tint", Color) = (0.62, 0.58, 0.5, 1)
        _GroundShade ("Тень рельефа", Range(0, 1)) = 0.45
        _LightDir ("Light dir", Vector) = (-0.62, 0.72, 0.06, 0)
        _Saturation ("Saturation", Float) = 1
        _DepthPush ("Сдвиг кромки и подошвы к камере", Float) = 0.08
        [Enum(Off, 0, On, 1)] _AlphaToMask ("AlphaToMask", Float) = 0
        _BaseV ("Подошва рисунка, v (0 — нет)", Float) = 0
        _FootFadeV ("Растворение полосы ниже подошвы, v", Float) = 0.035
        _InkColor ("Тушь подошвы", Color) = (0.28, 0.2, 0.12, 1)
        _FootInk ("Тушь подошвы: x непрозрачность, y полутолщина пикс., z доля, w волна v", Vector) = (0.85, 0.75, 0.72, 0.006)
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest+20" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "MapLabCommon.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 outward : TEXCOORD1;   // наружу от стены (мир XZ)
                float4 color : COLOR;         // a — растворение концов
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float facing : TEXCOORD1;
                float tone : TEXCOORD2;
                float shade : TEXCOORD3;
                float fade : TEXCOORD4;
                float2 world : TEXCOORD5;
            };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_ShadeTex); SAMPLER(sampler_ShadeTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Cutoff;
                float _AlphaFloor;
                float _MapSize;
                float4 _ShadowTint;
                float _GroundShade;
                float4 _LightDir;
                float _Saturation;
                float _DepthPush;
                float _AlphaToMask;
                float _BaseV;
                float _FootFadeV;
                float4 _InkColor;
                float4 _FootInk;
                float4 _ColorAdjust;
                float4 _ColorLevels;
                float4 _ColorLevelsOut;
            CBUFFER_END

            float _MapLabPixelScale;

            float CliffHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float CliffNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(CliffHash(i), CliffHash(i + float2(1, 0)), f.x), lerp(CliffHash(i + float2(0, 1)), CliffHash(i + float2(1, 1)), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS);
                float3 toCamera = normalize(UNITY_MATRIX_V[2].xyz);
                float3 n = TransformObjectToWorldNormal(input.normalOS);
                // Лежащие на земле полосы — чуть к камере (без мерцания с рельефом).
                float flat = step(0.7, n.y);
                o.positionCS = TransformWorldToHClip(world + toCamera * _DepthPush * flat);
                o.uv = input.uv;
                float3 outward = normalize(float3(input.outward.x, 0, input.outward.y) + 1e-5);
                o.facing = dot(outward, toCamera);
                float3 L = normalize(_LightDir.xyz);
                o.tone = lerp(0.9, 1.03, saturate(dot(outward, normalize(float3(L.x, 0, L.z) + 1e-5)) * 0.5 + 0.5));
                float4 s = SAMPLE_TEXTURE2D_LOD(_ShadeTex, sampler_ShadeTex, world.xz / max(1.0, _MapSize), 0);
                o.shade = saturate((1.0 - s.r) * 0.8 + (1.0 - s.g) * 0.25);
                o.fade = input.color.a;
                o.world = world.xz;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // Стена смотрит от камеры — не рисуется целиком (и кромка, и подошва).
                clip(i.facing + 0.06);
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                // Кайма рисунка, вырезанного со светлого фона (корни), — светлая
                // полупрозрачная: отбрасывается, край остаётся мягким.
                if (_AlphaFloor > 0.0)
                    tex.a = saturate((tex.a - _AlphaFloor) / max(0.05, 1.0 - _AlphaFloor) * 1.6);
                tex.a *= i.fade;
                // Почти прозрачное не пишет глубину (за ним видны дальние объекты).
                clip(tex.a - 0.04);
                float a = saturate((tex.a - 0.04) / 0.96);
                float3 c = tex.rgb * i.tone;
                c = MapLabLevels(MapLabColorAdjust(c, _ColorAdjust), _ColorLevels, _ColorLevelsOut);
                if (_BaseV > 0.0)
                {
                    // Полоса травы рисунка ниже подошвы быстро уходит в землю:
                    // под стеной — обычный луг покраски, без светлой ленты.
                    float below = _BaseV - i.uv.y;
                    a *= 1.0 - smoothstep(_FootFadeV * 0.15, _FootFadeV, below);
                    // Тушь по подошве: чуть неровная, выбранными участками, толщина — в пикселях.
                    float wobble = (CliffNoise(i.world * 0.9) - 0.5) * 2.0 * _FootInk.w;
                    float dv = i.uv.y - _BaseV + wobble;
                    float px = max(fwidth(i.uv.y), 1e-5);
                    float scale = _MapLabPixelScale > 0.0 ? _MapLabPixelScale : 1.0;
                    float halfPx = _FootInk.y * scale * lerp(0.8, 1.25, CliffNoise(i.world * 0.35 + 7.0));
                    float cover = saturate((halfPx * px - abs(dv)) / px + 0.5);
                    float pick = CliffNoise(i.world * 0.16 + 3.1) * 0.65 + CliffNoise(i.world * 0.55 + 11.0) * 0.35;
                    float keep = smoothstep(1.0 - _FootInk.z - 0.05, 1.0 - _FootInk.z + 0.05, pick);
                    float ink = cover * keep * _FootInk.x * i.fade;
                    c = lerp(c, _InkColor.rgb, ink);
                    a = max(a, ink);
                }
                clip(a - 0.02);
                c = MapLabShadow(c, i.shade * _GroundShade, _ShadowTint.rgb);
                c = MapLabSaturate(c, _Saturation);
                return float4(c, a);
            }
            ENDHLSL
        }
    }
}
