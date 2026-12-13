Shader "DesktopAI/HardwareCpuCore"
{
    Properties
    {
        _MainTex ("CPU Circuit Map (R:Trace G:Dist B:Core/ALU A:Halo)", 2D) = "black" {}
        _SubstrateColor ("Silicon Substrate", Color) = (0.010, 0.012, 0.016, 1)
        _TraceColor ("Trace Base Color", Color) = (0.04, 0.16, 0.24, 1)
        _PulseColor ("Signal Pulse Color", Color) = (0.18, 0.76, 0.96, 1)
        _CoreColor ("Core Hot Color", Color) = (0.72, 0.94, 1.0, 1)
        _Intensity ("Overall Intensity", Range(0, 2.5)) = 0.65
        _Speed ("Execution Speed", Float) = 0.65
        _CorePhase ("External Phase", Float) = 0.0
        _UseExternalPhase ("Use External Phase", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Back
        ZWrite On

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float  fogFactor   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4  _SubstrateColor;
                half4  _TraceColor;
                half4  _PulseColor;
                half4  _CoreColor;
                half   _Intensity;
                float  _Speed;
                float  _CorePhase;
                float  _UseExternalPhase;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 map = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                float traceMask = map.r;
                float radialDist = map.g;
                float coreAluMask = map.b;
                float haloMask = map.a;

                float2 centered = IN.uv - 0.5;
                float dist = length(centered) * 2.0;
                float angle = atan2(centered.y, centered.x);
                float t = lerp(_Time.y * _Speed, _CorePhase, step(0.5, _UseExternalPhase));

                // Subtle dark silicon wafer micro-grid behind the traces.
                float2 gridUv = frac(IN.uv * 48.0);
                float gridLine = step(0.94, gridUv.x) + step(0.94, gridUv.y);
                half3 bg = _SubstrateColor.rgb * (1.0 - 0.35 * saturate(dist * 0.85)) +
                    half3(0.012, 0.028, 0.045) * saturate(gridLine) * (1.0 - saturate(dist * 0.7));

                // Quadrant-phased execution pulses shooting outward from CPU core along traces.
                float sectorPhase = floor((angle + 3.14159265) / 1.5707963) * 0.27;
                float outWave1 = frac(radialDist * 2.1 - t * 0.95 + sectorPhase);
                float pulseOut1 = smoothstep(0.0, 0.09, outWave1) * pow(1.0 - outWave1, 3.6);

                // Secondary high-frequency interrupt burst travelling inward/outward.
                float outWave2 = frac(radialDist * 3.6 - t * 1.65 - sectorPhase * 1.7);
                float pulseOut2 = smoothstep(0.0, 0.05, outWave2) * pow(1.0 - outWave2, 5.5);

                // Independent ALU / cache register activity flickering per quantized cell.
                float2 aluCell = floor(IN.uv * 16.0);
                float cellTick = floor(t * (2.4 + Hash21(aluCell) * 3.6));
                float cellActive = step(0.45, Hash21(aluCell + cellTick * 0.13));
                float cellPulse = 0.32 + 0.68 * cellActive;

                // Central processor core breathing glow.
                float coreRegion = smoothstep(0.32, 0.08, dist);
                float coreBreath = 0.72 + 0.28 * sin(t * 2.8) + 0.12 * sin(t * 7.3);
                float coreAmbient = exp(-dist * 4.4) * 0.38 * coreBreath;

                // Subtle diagnostic horizontal scanline shimmer.
                float scan = 0.92 + 0.08 * sin(IN.uv.y * 220.0 - t * 5.0);

                // Combine dim base traces + live signal pulses + soft optical halo.
                half3 traceLight = _TraceColor.rgb * traceMask * 0.75 +
                    _PulseColor.rgb * traceMask * (pulseOut1 * 1.15 + pulseOut2 * 0.95);

                half3 aluLight = _PulseColor.rgb * coreAluMask * (1.0 - coreRegion) * cellPulse * 0.95;
                half3 coreLight = lerp(_PulseColor.rgb, _CoreColor.rgb, 0.65) * coreAluMask * coreRegion * coreBreath * 1.25;

                half3 haloLight = _PulseColor.rgb * (haloMask * (0.20 + 0.35 * pulseOut1) + coreAmbient);

                // Subtle dim glowing border frame around the CPU die window.
                float edge = max(abs(centered.x), abs(centered.y));
                float borderLine = smoothstep(0.468, 0.474, edge) * (1.0 - smoothstep(0.482, 0.488, edge));
                half3 borderLight = _TraceColor.rgb * borderLine * (0.8 + 0.35 * sin(t * 1.6 + angle * 2.0));

                half3 finalCol = bg + (traceLight + aluLight + coreLight + haloLight + borderLight) * _Intensity * scan;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
