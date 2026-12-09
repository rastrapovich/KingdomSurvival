// v1.78: водопад над бездной, дымка у основания среза и шлейф брызг.
// Прозрачная лента без записи глубины: рисунок × тон, V прокручивается вниз
// (_Speed, 0 — без движения: дымка); _Flow 1 — брызги перетекают двумя фазами. Альфа вершин — растворение,
// uv1.x — доля пены (светлее у гребня).
Shader "Kingdom Survival/MapLab/Waterfall"
{
    Properties
    {
        _MainTex ("Рисунок (RGBA)", 2D) = "white" {}
        _Tint ("Тон", Color) = (1, 1, 1, 1)
        _Foam ("Пена", Color) = (0.86, 0.88, 0.86, 1)
        _Speed ("Скорость падения, повторов/с", Float) = 0.9
        _Flow ("Течение зажатого рисунка (брызги), 0/1", Float) = 0
        _SeamFix ("Без шва повтора по V (тело водопада), 0/1", Float) = 0
        _River ("Цвет реки (лента на воде и перегиб)", Color) = (0.4, 0.48, 0.53, 1)
        _DepthPull ("Глубина к камере, ед. (экранное место то же)", Float) = 0
        _Drift ("Дрейф вбок (дымка), повторов/с; 0 — нет", Float) = 0
        _Opacity ("Плотность тела струи: 1 — как в рисунке, больше — стена сквозь воду не видна", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite Off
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
                float2 uv : TEXCOORD0;
                float2 extra : TEXCOORD1;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 foam : TEXCOORD1;
                float4 color : COLOR;
            };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float4 _Foam;
                float _Speed;
                float _Flow;
                float _SeamFix;
                float4 _River;
                float _DepthPull;
                float _Drift;
                float _Opacity;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                float pull = _DepthPull * input.color.r;
                if (pull > 0.0)
                {
                    // Только глубина ближе к камере: место на экране прежнее. Струю
                    // не закрывает кусок стены в загибе устья; дальняя суша — закрывает.
                    float3 ws = TransformObjectToWorld(input.positionOS);
                    float3 toCam = normalize(GetCameraPositionWS() - ws);
                    float4 pulled = TransformWorldToHClip(ws + toCam * pull);
                    o.positionCS.z = pulled.z / pulled.w * o.positionCS.w;
                }
                o.uv = input.uv;
                o.foam = input.extra;
                o.color = input.color;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 tex;
                if (_Flow > 0.5)
                {
                    // Течение для зажатого рисунка (брызги): две фазы со сдвигом
                    // в полпериода сползают вниз на долю высоты и перетекают
                    // одна в другую — движение без шва и без скачка.
                    float t = _Time.y * _Speed;
                    float pa = frac(t), pb = frac(t + 0.5);
                    float wa = 1.0 - abs(2.0 * pa - 1.0);
                    float2 ua = i.uv + float2(sin((t - pa) * 3.1) * 0.015, (pa - 0.5) * 0.16);
                    float2 ub = i.uv + float2(sin((t - pb) * 2.3 + 1.7) * 0.015, (pb - 0.5) * 0.16);
                    tex = (SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, ua) * wa
                         + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, ub) * (1.0 - wa)) * _Tint;
                    // Края квадрата растворяются: сдвиг зажатого рисунка не даёт жёсткой кромки.
                    tex.a *= smoothstep(0.0, 0.2, i.uv.x) * smoothstep(1.0, 0.8, i.uv.x) * smoothstep(0.0, 0.12, i.uv.y);
                }
                else
                {
                    float2 uv = i.uv + float2(0, _Time.y * _Speed);
                    tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    if (abs(_Drift) > 0.0)
                    {
                        // Дымка: два слоя клочьев плывут вбок с разной скоростью и
                        // шагом — туман живой, повтор рисунка не читается.
                        float t = _Time.y * _Drift;
                        float4 a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(t, 0));
                        float4 b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, float2(i.uv.x * 1.7 + 0.37 - t * 0.6, i.uv.y * 0.92 + 0.04));
                        tex = float4(lerp(a.rgb, b.rgb, 0.45), saturate(1.0 - (1.0 - a.a) * (1.0 - b.a * 0.8)) * 0.8);
                    }
                    if (_SeamFix > 0.5)
                    {
                        // Верх и низ рисунка тела — растянутые полосы: на шве повтора
                        // берётся второй отсчёт, сдвинутый на полплитки (его шов — в
                        // середине первого). Поперечного стыка посреди падения нет.
                        float d = abs(frac(uv.y) - 0.5);
                        float wa = 1.0 - smoothstep(0.3, 0.45, d);
                        tex = lerp(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0, 0.5)), tex, wa);
                    }
                    // Плотная струя: середина тела почти непрозрачна (стена и кромка
                    // травы за водой не просвечивают), мягкие края рисунка остаются.
                    if (_Opacity > 1.0)
                    {
                        tex.a = 1.0 - pow(saturate(1.0 - tex.a), _Opacity);
                        // Сплошная толща воды под рисунком струй: в середине струи
                        // (видимая часть рисунка — 14…86% холста) стена за водой не
                        // видна вовсе, к бокам толща истончается.
                        float core = smoothstep(0.11, 0.18, i.uv.x) * smoothstep(0.89, 0.82, i.uv.x);
                        float3 deep = _River.rgb * 0.92 + float3(0.04, 0.05, 0.06);
                        float a = tex.a + core * (1.0 - tex.a);
                        tex.rgb = (tex.rgb * tex.a + deep * core * (1.0 - tex.a)) / max(a, 1e-4);
                        tex.a = a;
                    }
                    tex *= _Tint;
                }
                tex.rgb = lerp(tex.rgb, _Foam.rgb, saturate(i.foam.x) * 0.7);
                // На реке и перегибе лента — цвета воды (с рисунком струй), к
                // середине падения светлеет: переход с реки без резкой смены цвета.
                float lum = dot(tex.rgb, float3(0.3, 0.59, 0.11));
                tex.rgb = lerp(tex.rgb, _River.rgb * (0.78 + 0.5 * lum), saturate(i.foam.y));
                tex.a *= i.color.a;
                clip(tex.a - 0.01);
                return tex;
            }
            ENDHLSL
        }
    }
}
