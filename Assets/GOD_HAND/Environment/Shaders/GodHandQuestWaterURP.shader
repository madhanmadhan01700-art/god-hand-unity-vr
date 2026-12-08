Shader "GodHand/QuestWaterURP"
{
    Properties
    {
        [Normal] _RippleNormal ("Ripple Normal Map", 2D) = "bump" {}
        _ShallowColor ("Shallow Water Color", Color) = (0.19, 0.44, 0.41, 0.46)
        _DeepColor ("Deep Water Color", Color) = (0.04, 0.19, 0.25, 0.84)
        _FoamColor ("Shoreline Foam Color", Color) = (0.86, 0.93, 0.94, 0.70)
        _RippleScale ("Ripple UV Tiling", Float) = 0.34
        _RippleStrength ("Ripple Normal Strength", Range(0.0, 1.5)) = 0.48
        _FlowSpeed ("Downstream Flow Speed", Float) = 0.16
        _WaveSpeed ("Ambient Ripple Speed", Float) = 0.08
        _ReflectionStrength ("Sky Reflection Strength", Range(0.0, 1.5)) = 0.72
        _FresnelPower ("Fresnel Power", Range(1.0, 8.0)) = 3.6
        _SpecIntensity ("Sun Specular Intensity", Range(0.0, 3.0)) = 1.15
        _Shininess ("Sun Specular Sharpness", Range(16.0, 256.0)) = 128.0
        _ShoreFoamWidth ("Shore Foam Band", Range(0.02, 0.55)) = 0.22
        _EdgeFeather ("Outer Bank Feather", Range(0.01, 0.45)) = 0.14
        [Toggle] _UseUVDepth ("Use Cross-UV Depth (River)", Float) = 0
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

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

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

            TEXTURE2D(_RippleNormal);
            SAMPLER(sampler_RippleNormal);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _RippleScale;
                half _RippleStrength;
                float _FlowSpeed;
                float _WaveSpeed;
                half _ReflectionStrength;
                half _FresnelPower;
                half _SpecIntensity;
                half _Shininess;
                half _ShoreFoamWidth;
                half _EdgeFeather;
                half _UseUVDepth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // r = depthFactor [0..1], g = edgeMask [0..1]
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uvFlow : TEXCOORD2;
                half4 waterData : COLOR;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                half depth = saturate(input.color.r);

                // Subtle gentle surface undulation scaled by water depth (zero bobbing at bank edge)
                float bob = sin(posWS.x * 1.4 + posWS.z * 1.1 + _Time.y * 1.8) * 0.008 * depth;
                posWS.y += bob;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
                output.uvFlow = input.uv;
                output.waterData = input.color;
                output.fogFactor = half(ComputeFogFactor(output.positionCS.z));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 xz = input.positionWS.xz;
                float t = _Time.y;

                // Dual counter-scrolling ripples: layer A follows UV flow (river current) or slow breeze; layer B cross-drifts
                float2 uv1 = float2(xz.x, xz.y - t * _FlowSpeed) * _RippleScale + float2(t * _WaveSpeed, t * _WaveSpeed * 0.65);
                float2 uv2 = float2(
                    xz.x * 0.809 - xz.y * 0.588,
                    xz.x * 0.588 + xz.y * 0.809) * (_RippleScale * 1.55) + float2(-t * _WaveSpeed * 0.85, t * _WaveSpeed * 0.45);

                half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_RippleNormal, sampler_RippleNormal, uv1), _RippleStrength);
                half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_RippleNormal, sampler_RippleNormal, uv2), _RippleStrength * 0.82h);
                half3 rippleTS = normalize(half3(n1.xy + n2.xy, 1.0h));

                // Horizontal world tangent basis for water surface
                half3 baseN = normalize(input.normalWS);
                half3 tWS = half3(1, 0, 0);
                half3 bWS = half3(0, 0, 1);
                half3 waterN = normalize(tWS * rippleTS.x + bWS * rippleTS.y + baseN * rippleTS.z);

                half uvProfile = saturate(1.0h - abs(half(input.uvFlow.x) * 2.0h - 1.0h));
                half depth = lerp(saturate(input.waterData.r), pow(uvProfile, 0.75h), _UseUVDepth);
                half edgeMask = lerp(saturate(input.waterData.g), uvProfile, _UseUVDepth);

                // Shallow-to-deep natural water tint + alpha
                half4 baseWater = lerp(_ShallowColor, _DeepColor, smoothstep(0.0h, 0.85h, depth));

                half3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                half ndotv = saturate(dot(waterN, viewDir));
                half fresnel = pow(1.0h - ndotv, _FresnelPower);

                // Zero-cost environment skybox reflection via built-in URP reflection cubemap
                half3 reflDir = reflect(-viewDir, waterN);
                reflDir.y = abs(reflDir.y); // prevent below-horizon dark artifacts on tilted normals
                half3 skyRefl = GlossyEnvironmentReflection(reflDir, input.positionWS, 0.08h, 1.0h);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half shadowAtten = lerp(0.55h, 1.0h, mainLight.shadowAttenuation) * mainLight.distanceAttenuation;

                // Crisp sun specular sparkle across ripples
                half3 halfVec = normalize(half3(mainLight.direction) + viewDir);
                half ndoth = saturate(dot(waterN, halfVec));
                half spec = pow(ndoth, _Shininess) * _SpecIntensity * mainLight.shadowAttenuation;

                // Diffuse water tint + organic shoreline foam near shallow bank edge
                half3 litBody = baseWater.rgb * (SampleSH(waterN) + mainLight.color * shadowAtten * 0.55h);
                half rippleFoamNoise = saturate(0.5h + (n1.x + n2.y) * 1.35h);
                half shoreMask = (1.0h - smoothstep(0.02h, _ShoreFoamWidth, depth)) * smoothstep(0.01h, 0.14h, edgeMask);
                half foam = shoreMask * smoothstep(0.32h, 0.85h, rippleFoamNoise + (1.0h - depth) * 0.35h) * _FoamColor.a;

                half reflWeight = saturate(fresnel * _ReflectionStrength + 0.08h);
                half3 surfaceCol = lerp(litBody, skyRefl, reflWeight);
                surfaceCol += _FoamColor.rgb * foam * (0.65h + 0.35h * shadowAtten);
                surfaceCol += mainLight.color * spec;

                half alpha = saturate(baseWater.a + fresnel * 0.32h + foam * 0.45h);
                alpha *= smoothstep(0.0h, _EdgeFeather, edgeMask);

                surfaceCol = MixFog(surfaceCol, input.fogFactor);
                return half4(surfaceCol, alpha);
            }
            ENDHLSL
        }
    }
}
