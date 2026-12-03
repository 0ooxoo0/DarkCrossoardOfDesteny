Shader "Custom/CameraOcclusionDissolve"
{
    Properties
    {
        [MainTexture] _MainTex ("Main Texture", 2D) = "white" {}
        [MainColor]   _BaseColor ("Base Color", Color) = (1,1,1,1)
        _NoiseTex ("Noise Texture (R)", 2D) = "white" {}
        _NoiseStrength ("Noise Strength", Range(0, 0.5)) = 0.05
        _DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0
        [HDR] _EdgeColor ("Edge Color", Color) = (1, 0.5, 0, 1)
        _EdgeWidth ("Edge Width", Range(0.001, 0.5)) = 0.08
        _Smoothness ("Smoothness", Range(0, 1)) = 0.2
        _Metallic ("Metallic", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        // ================== FORWARD ==================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 3.0

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);  SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4  _BaseColor;
                half4  _EdgeColor;
                float  _DissolveAmount;
                float  _EdgeWidth;
                float  _NoiseStrength;
                half   _Smoothness;
                half   _Metallic;
            CBUFFER_END

            float4 _OcclusionHeroScreen;
            float  _OcclusionRadius;
            float  _OcclusionSoftness;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uvMain      : TEXCOORD0;
                float2 uvNoise     : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float3 positionWS  : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                float  fogCoord    : TEXCOORD5;
                float4 screenPos   : TEXCOORD6;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs pos  = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs   norm = GetVertexNormalInputs(input.normalOS);

                o.positionCS  = pos.positionCS;
                o.positionWS  = pos.positionWS;
                o.normalWS    = norm.normalWS;
                o.uvMain      = TRANSFORM_TEX(input.uv, _MainTex);
                o.uvNoise     = TRANSFORM_TEX(input.uv, _NoiseTex);
                o.shadowCoord = GetShadowCoord(pos);
                o.fogCoord    = ComputeFogFactor(pos.positionCS.z);
                o.screenPos   = ComputeScreenPos(pos.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 mainCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uvMain) * _BaseColor;

                // Экранная маска вокруг героя: только она решает, где исчезает объект.
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float2 delta = screenUV - _OcclusionHeroScreen.xy;
                delta.x *= _ScreenParams.x / _ScreenParams.y;

                half noise = SAMPLE_TEXTURE2D(
                    _NoiseTex, sampler_NoiseTex,
                    screenUV * _NoiseTex_ST.xy + _NoiseTex_ST.zw).r;

                float softness = max(_OcclusionSoftness, 0.001);
                float distanceFromHero = length(delta) + (noise - 0.5) * _NoiseStrength;
                float mask = 1.0 - smoothstep(
                    _OcclusionRadius,
                    _OcclusionRadius + softness,
                    distanceFromHero);

                float pixelDistance = distance(_WorldSpaceCameraPos, i.positionWS);
                float depthMask = 1.0 - smoothstep(
                    _OcclusionHeroScreen.z - 0.05,
                    _OcclusionHeroScreen.z + 0.05,
                    pixelDistance);

                float hole = saturate(
                    mask * _DissolveAmount * depthMask * _OcclusionHeroScreen.w);

                float edge = saturate(
                    1.0 - abs(hole - 0.5) * 2.0 / max(_EdgeWidth, 0.001));

                // Освещение (упрощённый PBR-лайт для прозрачности)
                float3 nWS = normalize(i.normalWS);
                Light  mainLight = GetMainLight(i.shadowCoord);
                half   NdotL    = saturate(dot(nWS, mainLight.direction));
                half3  diffuse  = mainLight.color * NdotL * mainLight.shadowAttenuation;
                half3  ambient  = SampleSH(nWS);

                half3 color = mainCol.rgb * (diffuse + ambient);
                color += _EdgeColor.rgb * edge * _DissolveAmount;
                color  = MixFog(color, i.fogCoord);

                half alpha = saturate(1.0 - hole + edge * _DissolveAmount);
                return half4(color, alpha);
            }
            ENDHLSL
        }

        // ================== SHADOW CASTER ==================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4  _BaseColor;
                half4  _EdgeColor;
                float  _DissolveAmount;
                float  _EdgeWidth;
                float  _NoiseStrength;
                half   _Smoothness;
                half   _Metallic;
            CBUFFER_END

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nWS   = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif

                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lightDir));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, cs.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, cs.w * UNITY_NEAR_CLIP_VALUE);
                #endif

                o.positionCS = cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ================== DEPTH ONLY ==================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4  _BaseColor;
                half4  _EdgeColor;
                float  _DissolveAmount;
                float  _EdgeWidth;
                float  _NoiseStrength;
                half   _Smoothness;
                half   _Metallic;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ================== DEPTH NORMALS ==================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4  _BaseColor;
                half4  _EdgeColor;
                float  _DissolveAmount;
                float  _EdgeWidth;
                float  _NoiseStrength;
                half   _Smoothness;
                half   _Metallic;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
