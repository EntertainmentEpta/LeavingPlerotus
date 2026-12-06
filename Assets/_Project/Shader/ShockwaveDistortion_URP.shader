Shader "Custom/ShockwaveDistortion_URP"
{
    Properties
    {
        _DistortionStrength ("Refraction Distortion", Range(0.0, 0.20)) = 0.085
        _ChromaticOffset ("Chromatic Aberration", Range(0.0, 0.04)) = 0.012
        [HDR] _RimColor ("Shockwave Rim Color (HDR)", Color) = (0.45, 1.55, 0.55, 1.0)
        _FresnelPower ("Rim Sharpness", Range(0.5, 6.0)) = 2.4
        _Fade ("Fade (1=Full, 0=Gone)", Range(0, 1)) = 1.0
    }

    SubShader
    {
        PackageRequirements
        {
            "com.unity.render-pipelines.universal"
        }

        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ShockwaveDistortionPass"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DistortionStrength;
                float _ChromaticOffset;
                half4 _RimColor;
                float _FresnelPower;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos  : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
                float3 normalVS   : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(posWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                output.normalVS = mul((float3x3)UNITY_MATRIX_V, output.normalWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 V = normalize(input.viewDirWS);
                float ndotv = saturate(abs(dot(N, V)));

                // Borda em anel onde a onda de choque comprime e deforma mais o ambiente
                float ringMask = pow(1.0 - ndotv, _FresnelPower);
                float wavePulse = sin(ndotv * 14.0 - _Time.y * 18.0) * 0.5 + 0.5;
                float distortionMask = saturate(ringMask * 1.15 + wavePulse * 0.18 * (1.0 - ndotv)) * _Fade;

                float2 screenUV = input.screenPos.xy / max(0.0001, input.screenPos.w);
                float2 refractDir = normalize(input.normalVS.xy + float2(0.0001, 0.0001));
                float2 baseOffset = refractDir * (_DistortionStrength * distortionMask);

                // Aberracao cromatica sutil (R, G, B deslocados diferente na borda da onda de choque!)
                float2 chromOff = refractDir * (_ChromaticOffset * distortionMask);
                half rCol = SampleSceneColor(saturate(screenUV + baseOffset + chromOff)).r;
                half gCol = SampleSceneColor(saturate(screenUV + baseOffset)).g;
                half bCol = SampleSceneColor(saturate(screenUV + baseOffset - chromOff)).b;
                half3 refracted = half3(rCol, gCol, bCol);

                // Brilho suave de pressao na crista da onda
                half3 rimGlow = _RimColor.rgb * (ringMask * 0.55 * _Fade);
                half3 finalCol = refracted + rimGlow;
                half finalAlpha = saturate(distortionMask * 1.35);

                return half4(finalCol, finalAlpha);
            }
            ENDHLSL
        }
    }
}
