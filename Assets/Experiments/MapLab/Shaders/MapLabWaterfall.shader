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
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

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
                float foam : TEXCOORD1;
                float4 color : COLOR;
            };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float4 _Foam;
                float _Speed;
                float _Flow;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.uv = input.uv;
                o.foam = input.extra.x;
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
                    tex.a *= smoothstep(0.0, 0.18, i.uv.x) * smoothstep(1.0, 0.82, i.uv.x) * smoothstep(0.0, 0.12, i.uv.y);
                }
                else
                    tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(0, _Time.y * _Speed)) * _Tint;
                tex.rgb = lerp(tex.rgb, _Foam.rgb, saturate(i.foam) * 0.7);
                tex.a *= i.color.a;
                clip(tex.a - 0.01);
                return tex;
            }
            ENDHLSL
        }
    }
}
