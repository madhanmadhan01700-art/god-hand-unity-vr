Shader "GodHand/QuestTerrainSplatURP"
{
    Properties
    {
        [Header(Layer 0 Lush Meadow Grass (Vertex R))]
        _Layer0Albedo ("Grass Lush Albedo", 2D) = "white" {}
        [Normal] _Layer0Normal ("Grass Lush Normal", 2D) = "bump" {}
        _Layer0Tint ("Grass Lush Tint", Color) = (0.92, 1.00, 0.88, 1)
        _Layer0Scale ("Grass Lush UV Scale", Float) = 0.28

        [Header(Layer 1 Wild Warm Grass (Vertex G))]
        _Layer1Albedo ("Grass Warm Albedo", 2D) = "white" {}
        [Normal] _Layer1Normal ("Grass Warm Normal", 2D) = "bump" {}
        _Layer1Tint ("Grass Warm Tint", Color) = (0.98, 0.96, 0.84, 1)
        _Layer1Scale ("Grass Warm UV Scale", Float) = 0.24

        [Header(Layer 2 Soil and Forest Floor (Vertex B))]
        _Layer2Albedo ("Soil Dirt Albedo", 2D) = "white" {}
        [Normal] _Layer2Normal ("Soil Dirt Normal", 2D) = "bump" {}
        _Layer2Tint ("Soil Dirt Tint", Color) = (0.96, 0.92, 0.86, 1)
        _Layer2Scale ("Soil Dirt UV Scale", Float) = 0.30

        [Header(Layer 3 Rock and Gravel (Vertex A))]
        _Layer3Albedo ("Rock Gravel Albedo", 2D) = "white" {}
        [Normal] _Layer3Normal ("Rock Gravel Normal", 2D) = "bump" {}
        _Layer3Tint ("Rock Gravel Tint", Color) = (0.92, 0.92, 0.92, 1)
        _Layer3Scale ("Rock Gravel UV Scale", Float) = 0.22

        [Header(Surface and Anti Tiling)]
        _NormalStrength ("Normal Strength", Range(0.0, 2.0)) = 0.85
        _Smoothness ("Base Smoothness", Range(0.0, 0.5)) = 0.09
        _MacroVariation ("Macro Color Variation", Range(0.0, 0.35)) = 0.16
        _HeightContrast ("Blend Sharpness", Range(0.05, 0.5)) = 0.18
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Layer0Albedo); SAMPLER(sampler_Layer0Albedo);
            TEXTURE2D(_Layer0Normal); SAMPLER(sampler_Layer0Normal);
            TEXTURE2D(_Layer1Albedo); SAMPLER(sampler_Layer1Albedo);
            TEXTURE2D(_Layer1Normal); SAMPLER(sampler_Layer1Normal);
            TEXTURE2D(_Layer2Albedo); SAMPLER(sampler_Layer2Albedo);
            TEXTURE2D(_Layer2Normal); SAMPLER(sampler_Layer2Normal);
            TEXTURE2D(_Layer3Albedo); SAMPLER(sampler_Layer3Albedo);
            TEXTURE2D(_Layer3Normal); SAMPLER(sampler_Layer3Normal);

            CBUFFER_START(UnityPerMaterial)
                half4 _Layer0Tint;
                half4 _Layer1Tint;
                half4 _Layer2Tint;
                half4 _Layer3Tint;
                float _Layer0Scale;
                float _Layer1Scale;
                float _Layer2Scale;
                float _Layer3Scale;
                half _NormalStrength;
                half _Smoothness;
                half _MacroVariation;
                half _HeightContrast;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 splat : COLOR;
                half fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
                output.splat = input.color;
                output.fogFactor = half(ComputeFogFactor(posInputs.positionCS.z));
                return output;
            }

            // Two-octave rotated UV blend removes regular repeating tiles cleanly on mobile URP.
            inline void SampleAntiTiledLayer(
                TEXTURE2D_PARAM(albedoTex, albedoSamp),
                TEXTURE2D_PARAM(normalTex, normalSamp),
                float2 worldXZ,
                float scale,
                half3 tint,
                half blendMask,
                out half3 albedo,
                out half3 normalTS)
            {
                float2 uvA = worldXZ * scale;
                // ~29 degree rotated coarse octave prevents visible horizontal/vertical grid repetition
                float2 uvB = float2(
                    worldXZ.x * 0.8746h - worldXZ.y * 0.4848h,
                    worldXZ.x * 0.4848h + worldXZ.y * 0.8746h) * (scale * 0.51) + float2(0.37, 0.71);

                half3 colA = SAMPLE_TEXTURE2D(albedoTex, albedoSamp, uvA).rgb;
                half3 colB = SAMPLE_TEXTURE2D(albedoTex, albedoSamp, uvB).rgb;
                albedo = lerp(colA, colB, blendMask) * tint.rgb;

                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex, normalSamp, uvA), _NormalStrength);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex, normalSamp, uvB), _NormalStrength);
                normalTS = normalize(lerp(nA, nB, blendMask));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 worldXZ = input.positionWS.xz;

                // Smooth organic macro breakup across 12-30m meadow patches
                half oct1 = sin(worldXZ.x * 0.085h + cos(worldXZ.y * 0.072h) * 1.4h);
                half oct2 = cos(worldXZ.y * 0.145h - sin(worldXZ.x * 0.113h) * 1.2h);
                half blendMask = saturate(0.5h + 0.35h * oct1 + 0.15h * oct2);

                half4 w = max(input.splat, half4(0.001h, 0.001h, 0.001h, 0.001h));
                w /= dot(w, half4(1, 1, 1, 1));

                half3 a0 = 0, a1 = 0, a2 = 0, a3 = 0;
                half3 n0 = half3(0, 0, 1), n1 = half3(0, 0, 1), n2 = half3(0, 0, 1), n3 = half3(0, 0, 1);

                if (w.r > 0.015h)
                {
                    SampleAntiTiledLayer(
                        TEXTURE2D_ARGS(_Layer0Albedo, sampler_Layer0Albedo),
                        TEXTURE2D_ARGS(_Layer0Normal, sampler_Layer0Normal),
                        worldXZ, _Layer0Scale, _Layer0Tint, blendMask, a0, n0);
                }
                if (w.g > 0.015h)
                {
                    SampleAntiTiledLayer(
                        TEXTURE2D_ARGS(_Layer1Albedo, sampler_Layer1Albedo),
                        TEXTURE2D_ARGS(_Layer1Normal, sampler_Layer1Normal),
                        worldXZ, _Layer1Scale, _Layer1Tint, 1.0h - blendMask, a1, n1);
                }
                if (w.b > 0.015h)
                {
                    SampleAntiTiledLayer(
                        TEXTURE2D_ARGS(_Layer2Albedo, sampler_Layer2Albedo),
                        TEXTURE2D_ARGS(_Layer2Normal, sampler_Layer2Normal),
                        worldXZ, _Layer2Scale, _Layer2Tint, blendMask, a2, n2);
                }
                if (w.a > 0.015h)
                {
                    SampleAntiTiledLayer(
                        TEXTURE2D_ARGS(_Layer3Albedo, sampler_Layer3Albedo),
                        TEXTURE2D_ARGS(_Layer3Normal, sampler_Layer3Normal),
                        worldXZ, _Layer3Scale, _Layer3Tint, 1.0h - blendMask, a3, n3);
                }

                // Micro luminance contrast sharpens transitions so grass peeks naturally around soil/pebbles
                half4 hBias = half4(
                    dot(a0, half3(0.3h, 0.6h, 0.1h)),
                    dot(a1, half3(0.3h, 0.6h, 0.1h)),
                    dot(a2, half3(0.3h, 0.6h, 0.1h)) + 0.04h,
                    dot(a3, half3(0.3h, 0.6h, 0.1h)) + 0.08h);
                half4 hw = max(w + (hBias - 0.35h) * w * 1.35h, half4(0.0001h, 0.0001h, 0.0001h, 0.0001h));
                half maxW = max(max(hw.r, hw.g), max(hw.b, hw.a)) - _HeightContrast;
                hw = max(hw - maxW, half4(0, 0, 0, 0));
                hw /= max(dot(hw, half4(1, 1, 1, 1)), 0.0001h);

                half3 albedo = a0 * hw.r + a1 * hw.g + a2 * hw.b + a3 * hw.a;
                half3 normalTS = normalize(n0 * hw.r + n1 * hw.g + n2 * hw.b + n3 * hw.a);

                // Macro hue & value variation removes any distant overhead uniformity
                half macroVal = 1.0h + _MacroVariation * (0.6h * oct1 + 0.4h * sin(worldXZ.x * 0.037h + worldXZ.y * 0.041h));
                albedo *= macroVal;

                // World-space TBN aligned to terrain XZ plane for clean normal perturbation without tangent buffer bloat
                half3 nWS = normalize(input.normalWS);
                half3 tWS = normalize(cross(half3(0, 0, 1), nWS));
                half3 bWS = cross(nWS, tWS);
                half3 perturbedNormalWS = normalize(tWS * normalTS.x + bWS * normalTS.y + nWS * normalTS.z);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = saturate(dot(perturbedNormalWS, half3(mainLight.direction)));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 direct = mainLight.color * (ndotl * shadowAtten);
                half3 indirect = SampleSH(perturbedNormalWS);

                // Subtle low specular sheen only when viewing at grazing angle on damp/rocky ground
                half3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                half fresnel = pow(1.0h - saturate(dot(perturbedNormalWS, viewDir)), 4.0h);
                half3 spec = mainLight.color * (fresnel * _Smoothness * shadowAtten * ndotl * 0.25h);

                half3 color = albedo * (direct + indirect) + spec;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 biasedPos = ApplyShadowBias(positionWS, normalWS, _LightDirection);
                output.positionCS = TransformWorldToHClip(biasedPos);
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
