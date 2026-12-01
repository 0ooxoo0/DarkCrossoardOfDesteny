// Трава: albedo = _BaseColor * vertex color, освещение — ламберт с ambient, туман обязателен.
// Двусторонний (Cull Off): травинка — один треугольник, и с изнанки она должна быть видна.
//
// Отличия от LowPolyVertexColor намеренные:
//  - НЕТ PBR: трава не должна блистать, UniversalFragmentPBR здесь лишний;
//  - НЕТ ShadowCaster: трава тени не отбрасывает, а проход по 47 тыс. вершин стоил бы дорого;
//  - НЕТ instancing: трава — один меш патча, а не инстансы.
//
// Uv читается: x — собственная фаза травинки, y — доля высоты (0 у корня, 1 у кончика).
// Ветер и приминание считает общий для всех проходов GrassDeform.hlsl (M7b).
Shader "DarkCrossroad/LowPolyGrass"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // ------------------------------------------------------------------
        //  Основной проход: ламберт + ambient + туман
        // ------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex GrassVertex
            #pragma fragment GrassFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            // Глобальные параметры ветра и приминания объявлены ВНЕ CBUFFER — внутри общего файла.
            #include "GrassDeform.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  color      : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                // Ветер и приминание: та же функция, что в DepthOnly и DepthNormals.
                float3 positionOS = input.positionOS.xyz + GrassDeform(input.positionOS.xyz, input.uv);

                VertexPositionInputs positions = GetVertexPositionInputs(positionOS);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                // Нормаль — нормаль ЗЕМЛИ, записанная в вершину: трава освещается как почва под ней,
                // а не как плоскость. Иначе на склоне полторы тысячи травинок смотрелись бы плашмя.
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 GrassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 albedo = _BaseColor.rgb * input.color.rgb;
                half3 normalWS = normalize(input.normalWS);

                // Двусторонняя нормаль: у треугольника нет «лица», и без разворота изнанка
                // оказалась бы в тени собственной геометрии.
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                normalWS *= sign(dot(normalWS, viewDir)) >= 0 ? 1.0 : -1.0;

                Light mainLight = GetMainLight();
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                // Ambient берётся из SH сферы: трава не получает лайтмапы и не должна чернеть в тени.
                half3 ambient = SampleSH(normalWS);

                half3 color = albedo * (mainLight.color * ndotl + ambient);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        //  DepthOnly: без него трава не попадает в depth prepass и мерцает об террейн
        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GrassDeform.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings DepthVertex(Attributes input)
            {
                Varyings output;
                // Деформация обязана совпасть с ForwardLit: иначе depth prepass запишет
                // недеформированную траву и качающиеся травинки обрежет об этот depth.
                float3 positionOS = input.positionOS.xyz + GrassDeform(input.positionOS.xyz, input.uv);
                output.positionCS = TransformObjectToHClip(positionOS);
                return output;
            }

            half4 DepthFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        //  DepthNormals: нужен SSAO и некоторым эффектам URP
        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GrassDeform.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings DepthNormalsVertex(Attributes input)
            {
                Varyings output;
                // Нормаль не пересчитывается под деформацию: травинка освещается как почва
                // под ней, а наклон кончика — деталь на 30 см, ради неё гонять дифференциалы
                // по всем 47 тыс. вершин незачем.
                float3 positionOS = input.positionOS.xyz + GrassDeform(input.positionOS.xyz, input.uv);
                output.positionCS = TransformObjectToHClip(positionOS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormalsFragment(Varyings input) : SV_Target
            {
                return half4(normalize(input.normalWS) * 0.5 + 0.5, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
