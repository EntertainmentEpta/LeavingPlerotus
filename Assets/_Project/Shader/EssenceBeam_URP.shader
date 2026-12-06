Shader "Custom/EssenceBeam_URP"
{
    Properties
    {
        [HDR] _CoreColor ("Core Hot Color (HDR)", Color) = (2.6, 2.4, 1.3, 1.0)
        [HDR] _EdgeColor ("Outer Plasma Color (HDR)", Color) = (2.2, 1.35, 0.08, 1.0)
        _ScrollSpeed ("Stream Scroll Speed", Float) = 6.5
        _NoiseScale ("Stream Noise Scale", Vector) = (3.5, 1.8, 0, 0)
        _FresnelPower ("Edge Softness (Fresnel)", Range(0.3, 6.0)) = 1.6
        _WaveAmp ("Vertex Ripple Amplitude", Range(0.0, 0.25)) = 0.04
        _WaveFreq ("Vertex Ripple Frequency", Float) = 14.0
        _Intensity ("Intensity", Float) = 1.35
        _Alpha ("Global Alpha", Range(0, 1)) = 1.0
        _IsSphereMode ("Sphere Mode (0=Beam, 1=Orb)", Range(0, 1)) = 0.0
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
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "EssenceBeamPass"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                float _ScrollSpeed;
                float4 _NoiseScale;
                float _FresnelPower;
                float _WaveAmp;
                float _WaveFreq;
                float _Intensity;
                float _Alpha;
                float _IsSphereMode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm3(float2 p)
            {
                float v = 0.0;
                float amp = 0.52;
                for (int i = 0; i < 3; i++)
                {
                    v += amp * vnoise(p);
                    p = p * 2.07 + float2(5.3, 1.9);
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 posOS = input.positionOS.xyz;

                // Ondulacao energetica nos vertices para o plasma vibrar em tempo real!
                float wave1 = sin(posOS.y * _WaveFreq - _Time.y * (_ScrollSpeed * 3.8) + posOS.x * 4.0);
                float wave2 = cos(posOS.y * (_WaveFreq * 1.7) - _Time.y * (_ScrollSpeed * 5.2) + posOS.z * 5.0);
                float disp = (wave1 * 0.65 + wave2 * 0.35) * _WaveAmp;
                posOS += input.normalOS * disp;

                float3 posWS = TransformObjectToWorld(posOS);
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 V = normalize(input.viewDirWS);
                float ndotv = abs(dot(N, V));

                float t = _Time.y * _ScrollSpeed;

                // Camadas de plasma correndo ao longo do cilindro (UV.y) ou fervendo na esfera
                float2 uvA = float2(input.uv.x * _NoiseScale.x + sin(t * 0.35) * 0.4, input.uv.y * _NoiseScale.y - t);
                float2 uvB = float2(input.uv.x * (_NoiseScale.x * 1.9) - t * 0.35, input.uv.y * (_NoiseScale.y * 2.4) - t * 1.55);
                float n1 = fbm3(uvA);
                float n2 = fbm3(uvB);
                float streaks = saturate(n1 * 0.62 + n2 * 0.55);

                // Raias brilhantes de energia correndo em alta velocidade
                float hotStreaks = pow(saturate(streaks * 1.25), 2.4);

                // Perfil cilindrico/esferico: centro super quente (branco-dourado) -> borda plasma suave
                float coreMask = pow(saturate(ndotv), _FresnelPower);
                float rimMask = pow(saturate(1.0 - ndotv), 1.8) * _IsSphereMode;

                // Suavizacao nas extremidades do cilindro (origem nas maos e ponta final)
                float endFade = 1.0;
                if (_IsSphereMode < 0.5)
                {
                    float startRamp = smoothstep(0.0, 0.04, input.uv.y);
                    float tipFade = 1.0 - smoothstep(0.92, 1.0, input.uv.y);
                    endFade = startRamp * tipFade;
                }

                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(coreMask * 0.85 + hotStreaks * 0.55));
                col += _CoreColor.rgb * (hotStreaks * 0.65 + rimMask * 0.75);
                col *= _Intensity;

                float alpha = saturate((coreMask * 0.78 + streaks * 0.55 + rimMask * 0.50)) * endFade * _Alpha;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
