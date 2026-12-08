// v1.78: водопад над бездной, дымка у основания среза и шлейф брызг.
// Прозрачная лента без записи глубины: рисунок × тон, V прокручивается вниз
// (_Speed, 0 — без движения: дымка и брызги). Альфа вершин — растворение,
// uv1.x — доля пены (светлее у гребня).
Shader "Kingdom Survival/MapLab/Waterfall"
{
    Properties
    {
        _MainTex ("Рисунок (RGBA)", 2D) = "white" {}
        _Tint ("Тон", Color) = (1, 1, 1, 1)
        _Foam ("Пена", Color) = (0.86, 0.88, 0.86, 1)
        _Speed ("Скорость падения, повторов/с", Float) = 0.9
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
                float2 uv = i.uv + float2(0, _Time.y * _Speed);
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _Tint;
                tex.rgb = lerp(tex.rgb, _Foam.rgb, saturate(i.foam) * 0.7);
                tex.a *= i.color.a;
                clip(tex.a - 0.01);
                return tex;
            }
            ENDHLSL
        }
    }
}
