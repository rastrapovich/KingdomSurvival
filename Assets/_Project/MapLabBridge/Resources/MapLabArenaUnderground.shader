// Подземная арена (пещера, нора, шахта, погреб; 01.12.2026): толща породы
// сверху, лента стен и срезы ближнего края. Рисунок уже несёт свет и объём —
// здесь только тон стороны (цвет вершины) и вырезание по альфе. Толща
// (_Planar = 1) берёт рисунок по мировым XZ и вырезается по полю «порода /
// пол» в альфе вершины. Слой «впереди бойца» и слой-ключ арены — как у
// карточек MapLab (_MapLabFrontOn/_MapLabFrontZ, _MapLabKeyOut).
Shader "Hidden/Kingdom Survival/MapLab Arena Underground"
{
    Properties
    {
        _MainTex ("Рисунок", 2D) = "white" {}
        _Cutoff ("Порог альфы", Range(0.05, 0.95)) = 0.5
        _Planar ("Рисунок по мировым XZ (толща)", Float) = 0
        _PlanarScale ("Единиц мира на плитку толщи", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Cutoff;
                float _Planar;
                float _PlanarScale;
            CBUFFER_END

            float _MapLabFrontOn;
            float _MapLabFrontZ;
            float _MapLabKeyOut;
            float2 _MapLabKeyRange;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float3 world : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS);
                // Слой «впереди бойца»: только то, что ближе к зрителю, чем ноги бойца.
                if (_MapLabFrontOn > 0.5 && world.z >= _MapLabFrontZ)
                {
                    o = (Varyings)0;
                    o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }
                o.positionCS = TransformWorldToHClip(world);
                o.uv = input.uv;
                o.color = input.color;
                o.world = world;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = _Planar > 0.5 ? i.world.xz / max(0.01, _PlanarScale) : i.uv;
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                // Толща: альфа вершины — поле «порода (>0.5) / пол».
                float alpha = _Planar > 0.5 ? i.color.a : tex.a;
                clip(alpha - _Cutoff);
                if (_MapLabKeyOut > 0.5)
                {
                    float key = saturate((i.world.z - _MapLabKeyRange.x) * _MapLabKeyRange.y) * 65535.0;
                    float hi = floor(key / 256.0);
                    float2 bytes = float2(hi, key - hi * 256.0) / 255.0;
                    float2 lin = bytes <= 0.04045 ? bytes / 12.92 : pow((bytes + 0.055) / 1.055, 2.4);
                    return float4(lin, 0, 1);
                }
                return float4(tex.rgb * i.color.rgb, 1);
            }
            ENDHLSL
        }
    }
}
