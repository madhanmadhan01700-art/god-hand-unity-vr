Shader "GodHand/GrassFoliageURP"
{
    Properties
    {
        _MainTex ("Grass Blades Cutout Atlas (RGBA)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.8)) = 0.36
        _BaseColor ("Base Meadow Tint", Color) = (0.78, 0.92, 0.68, 1)
        _TipColor ("Sunlit Tip Tint", Color) = (0.98, 1.04, 0.78, 1)
        _RootAO ("Root Occlusion", Range(0.2, 1.0)) = 0.48
        _WindSpeed ("Wind Speed", Range(0.0, 4.0)) = 1.65
        _WindAmplitude ("Wind Sway Amplitude", Range(0.0, 0.2)) = 0.055
        _Translucency ("Backlit Translucency", Range(0.0, 0.8)) = 0.32
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half _Cutoff;
                half4 _BaseColor;
                half4 _TipColor;
                half _RootAO;
                half _WindSpeed;
                half _WindAmplitude;
                half _Translucency;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tintAndHeight : COLOR;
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
                half tipWeight = input.color.r;
                float gustPhase = posWS.x * 0.42 + posWS.z * 0.37 + _Time.y * _WindSpeed;
                float swayX = sin(gustPhase) + 0.45 * cos(gustPhase * 1.7 + posWS.z * 0.25);
                float swayZ = cos(gustPhase * 0.85) * 0.65;
                posWS.x += swayX * _WindAmplitude * tipWeight;
                posWS.z += swayZ * _WindAmplitude * tipWeight;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
                half4 instCol = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceColor);
                // Fallback if material drawn non-instanced in preview
                if (dot(instCol, half4(1, 1, 1, 1)) < 0.01h)
                    instCol = half4(1, 1, 1, 1);
                output.tintAndHeight = half4(instCol.rgb, tipWeight);
                output.fogFactor = half(ComputeFogFactor(output.positionCS.z));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                clip(tex.a - _Cutoff);

                half h = saturate(input.tintAndHeight.a);
                half3 baseTint = lerp(_BaseColor.rgb, _TipColor.rgb, h) * input.tintAndHeight.rgb;
                half3 albedo = tex.rgb * baseTint * lerp(_RootAO, 1.0h, h);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half3 nWS = normalize(input.normalWS);
                // Grass uses soft wrap lighting + upward sky bias so crossed cards shade naturally without hard creases
                half wrapNdotL = saturate(dot(nWS, half3(mainLight.direction)) * 0.5h + 0.5h);
                half skyUp = saturate(dot(half3(0, 1, 0), half3(mainLight.direction)));
                half lightFactor = lerp(skyUp, wrapNdotL, 0.45h);
                half shadow = lerp(0.55h, 1.0h, mainLight.shadowAttenuation) * mainLight.distanceAttenuation;

                half3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                half backLit = pow(saturate(dot(viewDir, -half3(mainLight.direction))), 2.5h) * _Translucency * h;

                half3 direct = mainLight.color * (lightFactor * shadow + backLit * shadow);
                half3 indirect = SampleSH(half3(0, 1, 0));

                half3 color = albedo * (direct + indirect);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
