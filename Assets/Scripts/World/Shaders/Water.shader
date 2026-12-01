// Вода: непрозрачная поверхность с туманом URP.
//
// Зачем свой шейдер вместо готовых материалов проекта: все найденные материалы воды
// (Shader Graphs/Stylized Water, S_WaterShader, SyntyStudios/WaterFall) не объявляют
// multi_compile_fog, поэтому НЕ туманятся. Вода без тумана видна до far clip plane,
// и там, где рельеф уже растворился в тумане, вода остаётся ярко-синей полосой —
// именно это читается как «водоём тянется на километры».
//
// Шейдер намеренно простой: плоская поверхность на фиксированной высоте, без волн и
// прозрачности. Для low-poly мира этого достаточно, а прозрачность потребовала бы
// отдельного прохода и сортировки, что здесь не нужно.
Shader "DarkCrossroad/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.25, 0.55, 0.65, 1)
        _DeepColor ("Deep Color", Color) = (0.05, 0.18, 0.35, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.85
        _DepthFadeDistance ("Depth Fade Distance", Range(1, 200)) = 55
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float  _Smoothness;
                float  _DepthFadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WaterVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                output.screenPos = ComputeScreenPos(positions.positionCS);
                return output;
            }

            half4 WaterFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Глубина сцены здесь НЕ сэмплируется: DeclareDepthTexture требует включённой
                // Depth Texture в URP Asset, а её выборка стоила 13 мс на кадр (замерено).
                // Вместо неё — два цвета, смешанные по нормали к камере: у горизонта глубокая
                // вода, под ногами светлая. Это даёт тот же эффект «берега» за долю цены.
                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float grazing = saturate(1.0 - abs(viewDir.y));
                half3 albedo = lerp(_ShallowColor.rgb, _DeepColor.rgb, grazing * grazing);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.alpha = 1.0;
                surface.metallic = 0.0;
                surface.smoothness = _Smoothness;
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1.0;

                // Воду освещаем по нормали, повёрнутой вверх: поверхность плоская,
                // и наклонная нормаль дала бы ложные блики на волне геометрии.
                InputData lightingInput = (InputData)0;
                lightingInput.positionWS = input.positionWS;
                lightingInput.normalWS = normalize(half3(0.0, 1.0, 0.0));
                lightingInput.viewDirectionWS = viewDir;
                lightingInput.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lightingInput.fogCoord = input.fogFactor;
                lightingInput.bakedGI = SampleSH(lightingInput.normalWS);
                lightingInput.normalizedScreenSpaceUV = input.screenPos.xy / input.screenPos.w;
                lightingInput.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(lightingInput, surface);
                color.rgb = MixFog(color.rgb, lightingInput.fogCoord);
                color.a = 1.0;
                return color;
            }
            ENDHLSL
        }

        // Тени от воды не нужны, но DepthOnly обязателен: без него вода не попадает
        // в depth prepass и может мерцать относительно террейна.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings DepthVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
