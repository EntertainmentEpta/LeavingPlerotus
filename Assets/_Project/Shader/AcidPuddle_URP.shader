Shader "Custom/AcidPuddle_URP"
{
    Properties
    {
        [HDR] _CoreColor ("Core Toxic Color (HDR)", Color) = (0.04, 0.24, 0.07, 0.96)
        [HDR] _MidColor ("Swirl Acid Color (HDR)", Color) = (0.20, 0.95, 0.16, 0.96)
        [HDR] _RimColor ("Glowing Rim / Caustics (HDR)", Color) = (0.72, 1.85, 0.22, 1.0)
        [HDR] _MiasmaColor ("Miasma Undertone (HDR)", Color) = (0.34, 0.08, 0.52, 0.92)
        [HDR] _StainColor ("Scorched Floor Edge", Color) = (0.04, 0.10, 0.04, 0.72)
        _Seed ("Random Shape Seed", Float) = 1.37
        _ScrollSpeed ("Liquid Flow Speed", Float) = 0.45
        _BubbleDensity ("Boiling Bubble Density", Float) = 6.0
        _Spread ("Liquid Spread Progress", Range(0, 1)) = 1.0
        _EruptCharge ("Geyser Eruption Charge", Range(0, 1)) = 0.0
        _Dissolve ("Evaporation Dissolve", Range(0, 1)) = 0.0
        _Alpha ("Global Alpha", Range(0, 1)) = 1.0
        _DepthBias ("Camera Depth Bias", Range(0, 0.003)) = 0.0009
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
            "Queue" = "Transparent+5"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AcidPuddlePass"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                half4 _MiasmaColor;
                half4 _StainColor;
                float _Seed;
                float _ScrollSpeed;
                float _BubbleDensity;
                float _Spread;
                float _EruptCharge;
                float _Dissolve;
                float _Alpha;
                float _DepthBias;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float2 hash22(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i + float2(0.0, 0.0));
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                for (int i = 0; i < 4; i++)
                {
                    v += amp * vnoise(p);
                    p = mul(rot, p) * 2.03 + float2(7.1, 3.7);
                    amp *= 0.5;
                }
                return v;
            }

            float boilingBubbles(float2 uv, float timeVal)
            {
                float2 g = floor(uv);
                float2 f = frac(uv);
                float bubbleGlow = 0.0;

                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 lattice = float2(x, y);
                        float2 cellId = g + lattice;
                        float2 rnd = hash22(cellId + _Seed);
                        float2 offset = 0.2 + 0.6 * rnd;

                        float phase = frac(timeVal * (0.45 + rnd.x * 0.75) + rnd.y * 6.28);
                        float radius = lerp(0.04, 0.28, sin(phase * 3.14159));
                        float d = length(lattice + offset - f);

                        float ring = smoothstep(radius, radius - 0.045, d) * smoothstep(radius - 0.11, radius - 0.03, d);
                        float popFlash = smoothstep(0.72, 0.92, phase) * (1.0 - smoothstep(0.92, 1.0, phase));
                        float spec = smoothstep(radius * 0.55, 0.0, length((lattice + offset + float2(-0.04, 0.04)) - f));
                        bubbleGlow = max(bubbleGlow, (ring * 0.85 + spec * 0.45) * (0.55 + popFlash * 0.95));
                    }
                }
                return saturate(bubbleGlow);
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(posWS);

                #if UNITY_REVERSED_Z
                    output.positionCS.z += _DepthBias * output.positionCS.w;
                #else
                    output.positionCS.z -= _DepthBias * output.positionCS.w;
                #endif

                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0) discard;

                float t = _Time.y * (_ScrollSpeed + _EruptCharge * 1.4);
                float angle = atan2(p.y, p.x);

                // 1. Esparramamento líquido real (_Spread 0 -> 1):
                // Conforme o líquido bate no chão e escorre, dedos/línguas orgânicas se estendem de forma desigual!
                // (Sem oscilar nem encolher de volta — o contorno cresce/deforma para fora e assenta no piso!)
                float spread = saturate(_Spread);
                float fingerWarp = fbm(p * 3.8 + float2(_Seed * 5.3, _Seed * 2.9));
                float fineWarp = fbm(p * 7.2 + float2(-_Seed * 4.1, _Seed * 6.7));

                // Lóbulos assimétricos que se aprofundam conforme o líquido se espalha (líquido escorrendo no piso irregular)
                float lobe1 = sin(angle * 3.0 + _Seed * 6.28) * lerp(0.03, 0.11, spread);
                float lobe2 = cos(angle * 5.0 - _Seed * 4.13) * lerp(0.02, 0.08, spread);
                float lobe3 = sin(angle * 7.0 + _Seed * 9.71) * lerp(0.01, 0.045, spread);
                float tendrilNoise = (fingerWarp - 0.5) * lerp(0.14, 0.44, spread) + (fineWarp - 0.5) * 0.14 * spread;
                float warpedDist = r + lobe1 + lobe2 + lobe3 + tendrilNoise;

                // Raio máximo avança de 0.16 (ponto de impacto) até 0.78 (poça completamente esparramada)
                float spreadEdge = lerp(0.16, 0.78, spread);

                // Gotas satélites que respingam para fora conforme o líquido se esparrama
                float dropField = fbm(p * 6.8 + float2(_Seed * 11.7, -_Seed * 7.3));
                float satBand = smoothstep(spreadEdge - 0.08, spreadEdge + 0.04, r) * (1.0 - smoothstep(spreadEdge + 0.10, spreadEdge + 0.22, r));
                float satelliteDrops = smoothstep(0.67, 0.73, dropField) * satBand * smoothstep(0.35, 0.85, spread);

                // Dissolve orgânico de evaporação (seca das bordas finas para o centro!)
                float dissolveNoise = fbm(p * 4.8 + float2(_Seed * 3.1, t * 0.15));
                float activeEdge = lerp(spreadEdge, -0.15, _Dissolve);
                float shapeMask = smoothstep(activeEdge, activeEdge - 0.06, warpedDist - dissolveNoise * 0.18 * _Dissolve);
                shapeMask = saturate(max(shapeMask, satelliteDrops * (1.0 - _Dissolve * 1.35)));

                // Mancha escura corrosiva no piso acompanhando a borda molhada
                float stainMask = smoothstep(activeEdge + 0.11, activeEdge - 0.02, warpedDist) * (1.0 - _Dissolve);
                if (max(shapeMask, stainMask) < 0.01) discard;

                // 2. Fluxo interno do líquido (escorrendo radialmente para fora durante o spread + correnteza sutil depois)
                float2 radialPush = normalize(p + float2(0.0001, 0.0001)) * (-spread * 0.65);
                float2 flowUV1 = p * 2.8 + radialPush + float2(t * 0.16, -t * 0.12) + _Seed;
                float warp1 = fbm(flowUV1);
                float2 flowUV2 = p * 4.4 + radialPush * 0.5 + float2(warp1 * 1.25 - t * 0.18, warp1 * 1.1 + t * 0.14);
                float swirl = fbm(flowUV2);

                float veinBand = 1.0 - abs(swirl * 2.0 - 1.0);
                float causticVeins = pow(saturate(veinBand), 3.6);

                float edgeFactor = smoothstep(activeEdge - 0.20, activeEdge - 0.02, warpedDist) * shapeMask;
                float rimGlow = smoothstep(activeEdge - 0.09, activeEdge - 0.015, warpedDist) * shapeMask;

                // 3. Bolhas borbulhando na superfície do ácido
                float bubbles = boilingBubbles(p * _BubbleDensity + float2(warp1 * 0.45, -warp1 * 0.35), t * 1.5);
                bubbles *= shapeMask;

                // 4. Composição cromática (centro fundo e espesso -> bordas corrosivas brilhantes)
                float miasmaMix = smoothstep(0.55, 0.82, warp1) * (1.0 - edgeFactor * 0.7);
                half3 liquidCol = lerp(_CoreColor.rgb, _MiasmaColor.rgb, miasmaMix * 0.50);
                liquidCol = lerp(liquidCol, _MidColor.rgb, saturate(swirl * 0.85 + edgeFactor * 0.50));
                liquidCol += _RimColor.rgb * (causticVeins * 0.48 + rimGlow * 0.78 + bubbles * 1.10);

                // Reflexo úmido estático/sutil na superfície líquida
                float wetHighlight = smoothstep(0.70, 0.87, fbm(p * 5.2 + float2(-t * 0.16, t * 0.14) + _Seed));
                liquidCol += half3(0.55, 1.0, 0.45) * wetHighlight * 0.26 * shapeMask;

                // Borda ardente durante evaporação (_Dissolve)
                float dissolveEdge = smoothstep(0.05, 0.35, shapeMask) * (1.0 - smoothstep(0.35, 0.78, shapeMask)) * step(0.02, _Dissolve);
                liquidCol += _RimColor.rgb * dissolveEdge * 1.4;

                if (_EruptCharge > 0.001)
                {
                    float pulse = 0.65 + 0.35 * sin(_Time.y * 34.0);
                    half3 eruptCol = half3(1.4, 1.9, 0.35);
                    liquidCol = lerp(liquidCol, eruptCol, _EruptCharge * 0.55 * pulse);
                    liquidCol += eruptCol * (causticVeins + bubbles) * _EruptCharge * 1.25;
                }

                half3 finalRgb = lerp(_StainColor.rgb, liquidCol, shapeMask);
                half finalAlpha = saturate(max(stainMask * _StainColor.a * 0.65, shapeMask * 0.94)) * _Alpha;

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
