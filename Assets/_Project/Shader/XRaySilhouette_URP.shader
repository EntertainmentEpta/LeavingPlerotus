Shader "Custom/XRaySilhouette_URP"
{
    Properties
    {
        [HDR] _CoreColor("Core Fill Color", Color) = (0.12, 0.85, 1.0, 0.28)
        [HDR] _RimColor("Rim Glow Color", Color) = (0.55, 0.98, 1.0, 0.95)
        _RimPower("Rim Power", Range(0.5, 6.0)) = 2.0
        _ScanlineDensity("Scanline Density", Range(0.0, 2.0)) = 0.55
        _ScanlineSpeed("Scanline Speed", Range(0.0, 10.0)) = 3.5
        _ScanlineStrength("Scanline Strength", Range(0.0, 0.5)) = 0.14
        _Opacity("Global Opacity", Range(0.0, 1.0)) = 1.0
        _StencilRef("Stencil Ref", Float) = 77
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

        // PASS 1: Marca no Stencil todos os pixels VISÍVEIS do personagem (ZTest LEqual).
        // Isso elimina 100% da auto-oclusão (braços/pernas atrás do próprio tronco) sem precisar de Raycast!
        Pass
        {
            Name "XRayStencilMask"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ColorMask 0
            ZTest LEqual
            ZWrite Off
            Cull Back

            Stencil
            {
                Ref [_StencilRef]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vertMask
            #pragma fragment fragMask

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            Varyings vertMask(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 fragMask(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // PASS 2: Desenha a silhueta holográfica APENAS onde o personagem está atrás de uma parede visual (ZTest Greater)
        // e onde o Pass 1 não marcou como visível (Stencil != _StencilRef). Funciona mesmo em paredes sem MeshCollider!
        Pass
        {
            Name "XRaySilhouette"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZTest Greater
            ZWrite Off
            Cull Back

            Stencil
            {
                Ref [_StencilRef]
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _RimColor;
                half _RimPower;
                half _ScanlineDensity;
                half _ScanlineSpeed;
                half _ScanlineStrength;
                half _Opacity;
                float _StencilRef;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_Opacity <= 0.001h)
                    discard;

                half3 normalWS = normalize(IN.normalWS);
                half3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                half ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                half rim = pow(1.0h - ndotv, _RimPower);

                half scanWave = 0.5h + 0.5h * sin(IN.positionHCS.y * _ScanlineDensity - _Time.y * _ScanlineSpeed);
                half scanMod = lerp(1.0h - _ScanlineStrength, 1.0h + _ScanlineStrength, scanWave);

                half3 color = lerp(_CoreColor.rgb, _RimColor.rgb, rim) * scanMod;
                half alpha = saturate(lerp(_CoreColor.a, _RimColor.a, rim)) * _Opacity;

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
