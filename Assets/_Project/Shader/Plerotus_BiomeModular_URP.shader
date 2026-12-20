Shader "Plerotus/BiomeModular_URP"
{
    Properties
    {
        [Header(Textura Principal Opcional)]
        [MainTexture] _BaseMap("Textura Base (2D)", 2D) = "white" {}
        [MainColor] _BaseColor("Cor do Piso Base", Color) = (0.31, 0.28, 0.46, 1)
        [Toggle] _UseWorldUV("Usar UV no Espaco do Mundo (Apaga Emendas)", Float) = 1.0
        _WorldUVScale("Escala UV Mundo (Metros por Repeticao)", Float) = 6.0

        [Header(Normal Map Opcional)]
        [Toggle(_NORMALMAP)] _EnableNormalMap("Ativar Normal Map", Float) = 0.0
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Forca do Normal", Range(0.0, 2.0)) = 1.0

        [Header(Superficie PBR)]
        _Metallic("Metalico", Range(0.0, 1.0)) = 0.0
        _Smoothness("Suavidade (Roughness Inverso)", Range(0.0, 1.0)) = 0.18

        [Header(Macro Variacao World Space)]
        _MacroColor("Cor de Variacao Macro", Color) = (0.21, 0.19, 0.35, 1)
        _MacroScale("Escala Macro (Metros)", Float) = 14.0
        _MacroStrength("Forca da Variacao Macro", Range(0.0, 1.0)) = 0.45

        [Header(Gradiente de Altura e Bevel)]
        [Toggle] _EnableHeightTint("Ativar Contraste Piso vs Parede", Float) = 1.0
        _WallColor("Cor do Topo da Parede / Anti-Void", Color) = (0.22, 0.20, 0.36, 1)
        _BevelColor("Cor da Rampa / Borda Chanfrada", Color) = (0.40, 0.36, 0.56, 1)
        _HeightMin("Altura Inicio da Parede (Y)", Float) = 0.05
        _HeightMax("Altura Topo da Parede (Y)", Float) = 0.85
        _BevelHighlight("Destaque da Borda Chanfrada", Range(0.0, 1.0)) = 0.45
    }

    SubShader
    {
        PackageRequirements
        {
            "com.unity.render-pipelines.universal"
        }

        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _MacroColor;
            half4 _WallColor;
            half4 _BevelColor;
            float _UseWorldUV;
            float _WorldUVScale;
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            float _MacroScale;
            half _MacroStrength;
            float _EnableHeightTint;
            float _HeightMin;
            float _HeightMax;
            half _BevelHighlight;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise2D(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1.0, 0.0));
            float c = Hash21(i + float2(0.0, 1.0));
            float d = Hash21(i + float2(1.0, 1.0));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        float MacroFbm(float2 worldXZ, float scale)
        {
            float2 p = worldXZ / max(0.5, scale);
            float n1 = ValueNoise2D(p);
            float n2 = ValueNoise2D(p * 2.13 + float2(17.4, 9.2));
            float n3 = ValueNoise2D(p * 4.71 + float2(-6.1, 23.8));
            return saturate(n1 * 0.58 + n2 * 0.28 + n3 * 0.14);
        }
        ENDHLSL

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs vIn = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nIn = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = vIn.positionCS;
                output.positionWS = vIn.positionWS;
                output.normalWS = nIn.normalWS;
                output.tangentWS = float4(nIn.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(vIn.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 sampleUV = (_UseWorldUV > 0.5)
                    ? (input.positionWS.xz / max(0.1, _WorldUVScale)) * _BaseMap_ST.xy + _BaseMap_ST.zw
                    : input.uv;

                half3 texColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV).rgb;

                // Macro variacao suave no espaco do mundo (funde visualmente blocos vizinhos)
                half macroVal = (half)MacroFbm(input.positionWS.xz, _MacroScale);
                half3 baseTint = lerp(_BaseColor.rgb, _MacroColor.rgb, macroVal * _MacroStrength);

                half3 normalWS = normalize(input.normalWS);

                // Contraste suave entre Piso (Y=0), Bevel inclinado e Topo da Parede (Y=0.85)
                if (_EnableHeightTint > 0.5)
                {
                    half hFactor = (half)saturate((input.positionWS.y - _HeightMin) / max(0.01, _HeightMax - _HeightMin));
                    half3 wallTint = lerp(_WallColor.rgb, _MacroColor.rgb * 0.78h, macroVal * _MacroStrength);
                    baseTint = lerp(baseTint, wallTint, smoothstep(0.0h, 1.0h, hFactor));

                    // Realce sutil na borda chanfrada (rampa entre chao e parede) para leitura tatil da arena
                    half slopeMask = saturate((0.96h - abs(normalWS.y)) * 4.0h) * smoothstep(0.0h, 0.35h, hFactor) * (1.0h - smoothstep(0.75h, 1.0h, hFactor));
                    baseTint = lerp(baseTint, _BevelColor.rgb, slopeMask * _BevelHighlight);
                }

                half3 albedo = texColor * baseTint;

                #if defined(_NORMALMAP)
                    half4 normalSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, sampleUV);
                    half3 normalTS = UnpackNormalScale(normalSample, _BumpScale);
                    half3 bitangentWS = cross(normalWS, input.tangentWS.xyz) * input.tangentWS.w;
                    normalWS = normalize(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangentWS, normalWS)));
                #endif

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.fogCoord = input.fogFactor;

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.04h, 0.04h, 0.04h);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.emission = half3(0, 0, 0);
                surfaceData.occlusion = 1.0h;

                half4 col = UniversalFragmentPBR(inputData, surfaceData);
                col.rgb = MixFog(col.rgb, input.fogFactor);
                return col;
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _MainLightPosition.xyz));

                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
