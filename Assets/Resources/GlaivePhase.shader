Shader "LeavingPlerotus/GlaivePhase"
{
    Properties { _Opacity ("Opacity", Range(0,1)) = 0.94 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            CBUFFER_START(UnityPerMaterial)
                float _Opacity;
            CBUFFER_END
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float rim = pow(1 - saturate(dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS))), 2.0);
                float facet = saturate(dot(n, normalize(float3(-0.4,0.8,0.2))));
                float3 teal = lerp(float3(0.015,0.24,0.23), float3(0.13,1.22,0.94), facet);
                return half4(lerp(teal, float3(1.4,2.6,2.1), rim), _Opacity);
            }
            ENDHLSL
        }
    }
}
