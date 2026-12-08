Shader "GodHand/MountainCliffURP"
{
    Properties
    {
        [Header(Cliff Face Strata)]
        _CliffAlbedo ("Cliff Rock Albedo", 2D) = "white" {}
        [Normal] _CliffNormal ("Cliff Rock Normal", 2D) = "bump" {}
        _CliffTint ("Cliff Tint", Color) = (0.78, 0.78, 0.80, 1)
        _CliffScale ("Cliff UV Scale", Float) = 0.085

        [Header(Slope Granite Rock)]
        _SlopeAlbedo ("Slope Rock Albedo", 2D) = "white" {}
        [Normal] _SlopeNormal ("Slope Rock Normal", 2D) = "bump" {}
        _SlopeTint ("Slope Rock Tint", Color) = (0.86, 0.84, 0.80, 1)
        _SlopeScale ("Slope UV Scale", Float) = 0.11

        [Header(Alpine Peak Snow)]
        _SnowAlbedo ("Snow Albedo", 2D) = "white" {}
        [Normal] _SnowNormal ("Snow Normal", 2D) = "bump" {}
        _SnowTint ("Snow Tint", Color) = (0.96, 0.98, 1.00, 1)
        _SnowScale ("Snow UV Scale", Float) = 0.16
        _SnowLine ("Normalized Snow Height", Range(0.25, 0.90)) = 0.60
        _SnowBlend ("Snow Transition Softness", Range(0.03, 0.30)) = 0.12

        [Header(Shading and Detail)]
        _NormalStrength ("Normal Strength", Range(0.0, 2.0)) = 1.05
        _FoothillDarken ("Base Earth Integration", Range(0.0, 0.6)) = 0.28
        _GullyAO ("Gully Crevice AO", Range(0.0, 0.8)) = 0.42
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

            TEXTURE2D(_CliffAlbedo); SAMPLER(sampler_CliffAlbedo);
            TEXTURE2D(_CliffNormal); SAMPLER(sampler_CliffNormal);
            TEXTURE2D(_SlopeAlbedo); SAMPLER(sampler_SlopeAlbedo);
            TEXTURE2D(_SlopeNormal); SAMPLER(sampler_SlopeNormal);
            TEXTURE2D(_SnowAlbedo); SAMPLER(sampler_SnowAlbedo);
            TEXTURE2D(_SnowNormal); SAMPLER(sampler_SnowNormal);

            CBUFFER_START(UnityPerMaterial)
                half4 _CliffTint;
                half4 _SlopeTint;
                half4 _SnowTint;
                float _CliffScale;
                float _SlopeScale;
                float _SnowScale;
                half _SnowLine;
                half _SnowBlend;
                half _NormalStrength;
                half _FoothillDarken;
                half _GullyAO;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR; // r = normalized peak height [0..1], g = ridge/gully AO [0..1]
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 vertexData : COLOR;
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
                output.vertexData = input.color;
                output.fogFactor = half(ComputeFogFactor(posInputs.positionCS.z));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 posWS = input.positionWS;
                half3 nWS = normalize(input.normalWS);
                half3 absN = abs(nWS);

                // Dominant horizontal axis selection keeps cliff UV projection to 1 clean sample per pixel
                half sideAxis = step(absN.z, absN.x); // 1 = X-facing cliff (use ZY), 0 = Z-facing cliff (use XY)
                float2 cliffUV = lerp(posWS.xy, posWS.zy, sideAxis) * _CliffScale;
                float2 slopeUV = posWS.xz * _SlopeScale;
                float2 snowUV = posWS.xz * _SnowScale;

                half3 cliffAlb = SAMPLE_TEXTURE2D(_CliffAlbedo, sampler_CliffAlbedo, cliffUV).rgb * _CliffTint.rgb;
                half3 cliffN = UnpackNormalScale(SAMPLE_TEXTURE2D(_CliffNormal, sampler_CliffNormal, cliffUV), _NormalStrength);

                half3 slopeAlb = SAMPLE_TEXTURE2D(_SlopeAlbedo, sampler_SlopeAlbedo, slopeUV).rgb * _SlopeTint.rgb;
                half3 slopeN = UnpackNormalScale(SAMPLE_TEXTURE2D(_SlopeNormal, sampler_SlopeNormal, slopeUV), _NormalStrength * 0.85h);

                // Slope transition: steep faces show layered cliff strata, gentler ridges show weathered granite rock
                half slopeFactor = smoothstep(0.38h, 0.72h, nWS.y);
                half3 rockAlb = lerp(cliffAlb, slopeAlb, slopeFactor);
                half3 rockNTS = normalize(lerp(cliffN, slopeN, slopeFactor));

                // Large-scale world variation so peaks don't look uniform
                half rockNoise = sin(posWS.x * 0.14h + cos(posWS.z * 0.11h) * 1.3h) * 0.5h + 0.5h;
                rockAlb *= lerp(0.84h, 1.14h, rockNoise);

                // Snow accumulates on upper mountain peaks & flatter ridges, leaving steep cliffs as exposed dark rock
                half peakH = saturate(input.vertexData.r);
                half gullyAO = saturate(input.vertexData.g);
                half snowScore = peakH + (nWS.y - 0.58h) * 0.24h + (rockNoise - 0.5h) * 0.12h;
                half snowHeightMask = smoothstep(_SnowLine - _SnowBlend, _SnowLine + _SnowBlend, snowScore);
                half snowSlopeMask = smoothstep(0.32h, 0.62h, nWS.y);
                half snowMask = saturate(snowHeightMask * snowSlopeMask);

                half3 snowAlb = _SnowTint.rgb;
                half3 snowNTS = half3(0, 0, 1);
                if (snowMask > 0.02h)
                {
                    snowAlb = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, snowUV).rgb * _SnowTint.rgb;
                    snowNTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, snowUV), 0.65h);
                }

                half3 albedo = lerp(rockAlb, snowAlb, snowMask);
                half3 finalNTS = normalize(lerp(rockNTS, snowNTS, snowMask));

                // Foothill earthy shading near base skirt blends naturally into Stage 2 rocky terrain
                half foothill = 1.0h - smoothstep(0.0h, 0.16h, peakH);
                albedo *= lerp(1.0h, 1.0h - _FoothillDarken, foothill);
                albedo *= lerp(1.0h - _GullyAO, 1.0h, gullyAO);

                // World-space TBN aligned smoothly for triplanar-like normal perturbation
                half3 upRef = abs(nWS.y) > 0.92h ? half3(0, 0, 1) : half3(0, 1, 0);
                half3 tWS = normalize(cross(upRef, nWS));
                half3 bWS = cross(nWS, tWS);
                half3 perturbedN = normalize(tWS * finalNTS.x + bWS * finalNTS.y + nWS * finalNTS.z);

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(perturbedN, half3(mainLight.direction)));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

                half3 direct = mainLight.color * (ndotl * shadowAtten);
                half3 indirect = SampleSH(perturbedN);

                // Subtle cool rim/crisp highlight on snow vs matte stone
                half specPower = lerp(0.03h, 0.18h, snowMask);
                half3 viewDir = normalize(_WorldSpaceCameraPos - posWS);
                half fresnel = pow(1.0h - saturate(dot(perturbedN, viewDir)), 4.0h);
                half3 spec = mainLight.color * (fresnel * specPower * shadowAtten * ndotl);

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
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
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
                output.positionCS = TransformWorldToHClip(input.positionOS.xyz);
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
