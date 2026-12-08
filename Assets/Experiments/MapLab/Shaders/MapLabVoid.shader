// v1.78: бездна под оторванным краем (LORE §17.0). Лист далеко под картой:
// тёмный градиент по высоте кадра и редкие тёплые огоньки — огни земли внизу
// (люди считают их звёздами). Огоньки — по ячейкам мира, слегка мерцают.
// Пакет 08 (_Backdrop 1): слои в экранных координатах с параллаксом — дальние
// искры, лист земли внизу (сдвиг в пределах запаса листа), тучи, ближние искры,
// ближняя дымка. Параллакс — от точки карты в центре кадра (не от камеры).
Shader "Kingdom Survival/MapLab/Void"
{
    Properties
    {
        _Top ("Цвет вверху кадра", Color) = (0.135, 0.15, 0.19, 1)
        _Bottom ("Цвет внизу кадра", Color) = (0.075, 0.082, 0.11, 1)
        _LightColor ("Огоньки", Color) = (1, 0.82, 0.55, 1)
        _Lights ("Доля ячеек с огоньком", Float) = 0.035
        _CellSize ("Ячейка огоньков, ед.", Float) = 5

        _Backdrop ("Слои пакета 08, 0/1", Float) = 0
        _LandTex ("Земля внизу", 2D) = "black" {}
        _CloudTex ("Тучи", 2D) = "black" {}
        _SparkFarTex ("Дальние искры", 2D) = "black" {}
        _SparkNearTex ("Ближние искры", 2D) = "black" {}
        _HazeTex ("Ближняя дымка", 2D) = "black" {}
        _Has ("Есть: земля, тучи, искры дальние, ближние (0/1)", Vector) = (0, 0, 0, 0)
        _HasHaze ("Есть дымка, 0/1", Float) = 0
        _MapArea ("Карта: центр xz, половина размера xz", Vector) = (0, 0, 50, 50)
        _MapY ("Высота плоскости карты", Float) = 0
        _LandCover ("Ширина листа земли, ширин экрана", Float) = 1.35
        _LandParallax ("Ход листа земли, доля запаса", Float) = 0.8
        _Brightness ("Яркость слоёв", Float) = 1
        _Parallax ("Параллакс: тучи, искры дальние, ближние, дымка", Vector) = (0.2, 0.05, 0.3, 0.45)
        _Opacity ("Непрозрачность: тучи, дымка", Vector) = (0.6, 0.35, 0, 0)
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

            TEXTURE2D(_LandTex); SAMPLER(sampler_LandTex);
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            TEXTURE2D(_SparkFarTex); SAMPLER(sampler_SparkFarTex);
            TEXTURE2D(_SparkNearTex); SAMPLER(sampler_SparkNearTex);
            TEXTURE2D(_HazeTex); SAMPLER(sampler_HazeTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Top;
                float4 _Bottom;
                float4 _LightColor;
                float _Lights;
                float _CellSize;
                float _Backdrop;
                float4 _LandTex_ST;
                float4 _CloudTex_ST;
                float4 _SparkFarTex_ST;
                float4 _SparkNearTex_ST;
                float4 _HazeTex_ST;
                float4 _Has;
                float _HasHaze;
                float4 _MapArea;
                float _MapY;
                float _LandCover;
                float _LandParallax;
                float _Brightness;
                float4 _Parallax;
                float4 _Opacity;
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

            // Слой поверх: цвет рисунка с его альфой.
            float3 Over(float3 c, float4 tex, float k)
            {
                return lerp(c, tex.rgb, saturate(tex.a * k));
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 s = saturate(i.screen.xy / max(1e-5, i.screen.w));
                float3 c = lerp(_Bottom.rgb, _Top.rgb, smoothstep(0.0, 1.0, s.y));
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
                if (_Backdrop < 0.5)
                    return float4(c, 1);

                // Точка карты в центре кадра и размер кадра на плоскости карты, ед.
                float3 cam = GetCameraPositionWS();
                float3 fwd = -UNITY_MATRIX_V[2].xyz;
                float reach = (_MapY - cam.y) / min(-1e-3, fwd.y);
                float2 target = cam.xz + fwd.xz * reach;
                // Ортокамера: высота кадра = 2 / P11; перспектива — по высоте камеры над картой.
                float span = unity_OrthoParams.w > 0.5 ? 2.0 / max(1e-4, UNITY_MATRIX_P[1][1]) : 2.0 * max(1.0, cam.y - _MapY) / max(0.05, UNITY_MATRIX_P[1][1]);
                span = max(1.0, span);
                float aspect = _ScreenParams.x / max(1.0, _ScreenParams.y);
                // Положение на карте от центра до края: -1..1.
                float2 norm = clamp((target - _MapArea.xy) / max(float2(1, 1), _MapArea.zw), -1.0, 1.0);
                // Кадр в высотах экрана (x вправо, y вверх).
                float2 q = float2((s.x - 0.5) * aspect, s.y - 0.5);
                float3 bright = _Brightness.xxx;

                // Дальние искры — за землёй: видны над дугой лимба.
                if (_Has.z > 0.5)
                {
                    float2 uv = (q + target / span * _Parallax.y) / 0.8;
                    c = Over(c, SAMPLE_TEXTURE2D(_SparkFarTex, sampler_SparkFarTex, uv) * float4(bright, 1), 1.0);
                }
                // Земля внизу: лист шире экрана, ходит в пределах запаса и не уходит за кадр.
                if (_Has.x > 0.5)
                {
                    float cover = max(1.01, _LandCover);
                    float hfrac = cover * aspect * 0.5;
                    float maxU = (1.0 - 1.0 / cover) * 0.5;
                    float maxV = max(0.0, (1.0 - 1.0 / hfrac) * 0.5);
                    float2 shift = norm * float2(maxU, maxV) * _LandParallax;
                    float t = 1.0 - s.y;
                    float2 uv = float2(0.5 + (s.x - 0.5) / cover + shift.x, 0.5 + (t - 0.5) / hfrac - shift.y);
                    float4 land = SAMPLE_TEXTURE2D(_LandTex, sampler_LandTex, float2(uv.x, 1.0 - uv.y));
                    land.a *= step(0.0, uv.y) * step(uv.y, 1.0);
                    land.rgb *= bright;
                    c = Over(c, land, 1.0);
                }
                // Тучи: полоса в высоту экрана, повтор по горизонтали.
                if (_Has.y > 0.5)
                {
                    float2 o = target / span * _Parallax.x;
                    float2 uv = float2((q.x + o.x) / 2.0, s.y + norm.y * 0.12);
                    float4 cl = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv);
                    cl.a *= step(0.0, uv.y) * step(uv.y, 1.0);
                    cl.rgb *= bright;
                    c = Over(c, cl, _Opacity.x);
                }
                // Ближние искры, медленно мерцают.
                if (_Has.w > 0.5)
                {
                    float2 uv = (q + target / span * _Parallax.z) / 1.1;
                    float4 sp = SAMPLE_TEXTURE2D(_SparkNearTex, sampler_SparkNearTex, uv);
                    float tw = 0.7 + 0.3 * sin(_Time.y * 1.1 + VoidHash(floor(uv * 24.0)) * 6.283);
                    c = Over(c, sp * float4(bright, 1), tw);
                }
                // Ближняя дымка: полоса в полэкрана по середине кадра.
                if (_HasHaze > 0.5)
                {
                    float2 o = target / span * _Parallax.w;
                    float2 uv = float2((q.x + o.x) / 2.0, (s.y - 0.42 + norm.y * 0.08) / 0.5 + 0.5);
                    float4 hz = SAMPLE_TEXTURE2D(_HazeTex, sampler_HazeTex, uv);
                    hz.a *= step(0.0, uv.y) * step(uv.y, 1.0);
                    hz.rgb *= bright;
                    c = Over(c, hz, _Opacity.y);
                }
                return float4(c, 1);
            }
            ENDHLSL
        }
    }
}
