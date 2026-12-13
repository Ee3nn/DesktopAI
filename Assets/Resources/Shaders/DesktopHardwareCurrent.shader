Shader "DesktopAI/HardwareCurrent"
{
    Properties
    {
        _BaseColor ("Base Cable Color", Color) = (0.012, 0.014, 0.018, 1)
        _RimColor ("Dark Sleeve Rim", Color) = (0.032, 0.038, 0.046, 1)
        _PulseColor ("Electricity Glow Color", Color) = (0.14, 0.78, 1.0, 1)
        _SparkColor ("Electricity Core Color", Color) = (0.85, 0.98, 1.0, 1)
        _GlowIntensity ("Electricity Intensity", Range(0, 3)) = 1.15
        _Speed ("Fallback Current Speed", Float) = 0.85
        _PulseScale ("Pulse Spacing", Float) = 0.28
        _DashScale ("Braid Weave Frequency", Float) = 18.0
        _AmbientGlow ("Base Conduit Glow", Range(0, 1)) = 0.0
        _CurrentPhase ("External Phase", Float) = 0.0
        _UseExternalPhase ("Use External Phase", Float) = 0.0
        _Activity ("Player Activity Level", Range(0, 1)) = 0.15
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
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 viewDirWS   : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
                float4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half4 _PulseColor;
                half4 _SparkColor;
                half  _GlowIntensity;
                float _Speed;
                float _PulseScale;
                float _DashScale;
                half  _AmbientGlow;
                float _CurrentPhase;
                float _UseExternalPhase;
                half  _Activity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(IN.viewDirWS);
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, 2.8);

                // Dark matte-black braided cable sleeve with subtle cross-weave texture so unlit
                // cable segments remain strictly black rather than glowing constantly.
                float braidA = sin((IN.uv.x * _DashScale + IN.uv.y * 6.0) * 6.2831853);
                float braidB = sin((IN.uv.x * _DashScale - IN.uv.y * 6.0) * 6.2831853);
                float braid = 0.84 + 0.16 * (braidA * braidB);

                float3 L = normalize(float3(0.22, 0.88, -0.32));
                float diffuse = saturate(dot(N, L) * 0.45 + 0.55);
                half3 baseCol = _BaseColor.rgb * braid * (0.55 + 0.45 * diffuse) + _RimColor.rgb * fresnel * 0.35;

                // Vertex color encodes per-cable phase (r), direction (g), and relative weight (b).
                float phase = IN.color.r * 19.7;
                float dir = IN.color.g > 0.5 ? 1.0 : -1.0;
                float cableWeight = max(0.30, IN.color.b);

                float phaseTime = lerp(_Time.y * _Speed, _CurrentPhase, step(0.5, _UseExternalPhase));
                float t = phaseTime * dir;

                // Discrete primary electric surge packet: ~84% of cable stays pure dark black,
                // only the localized travelling bolt illuminates the sleeve.
                float u1 = frac(IN.uv.x * _PulseScale - t + phase);
                float bolt1 = smoothstep(0.0, 0.025, u1) * smoothstep(0.18, 0.03, u1);
                float head1 = exp(-pow((u1 - 0.032) / 0.018, 2.0));

                // Secondary faster high-voltage arc that intensifies with player activity.
                float u2 = frac(IN.uv.x * (_PulseScale * 1.45) - t * 1.65 + phase * 1.73 + 0.41);
                float bolt2 = smoothstep(0.0, 0.018, u2) * smoothstep(0.11, 0.022, u2) * (0.28 + 0.72 * _Activity);

                // Crackling lightning-like filament snaking around the cable circumference inside the pulse.
                float jitter = sin(IN.uv.x * 26.0 - t * 18.0 + phase * 5.0) * 0.14
                             + sin(IN.uv.x * 57.0 + t * 29.0 + phase * 11.0) * 0.06;
                float arcPos = frac(IN.uv.x * 0.55 - t * 0.7 + phase * 0.37 + jitter);
                float vDiff = abs(frac(IN.uv.y - arcPos + 0.5) - 0.5);
                float filament = smoothstep(0.16, 0.015, vDiff);
                float crackle = 0.72 + 0.28 * sin(IN.uv.x * 42.0 - t * 24.0 + phase * 7.0);

                float pulseMask = saturate(bolt1 + bolt2);
                float coreMask = saturate((head1 * 0.95 + bolt1 * 0.65 + bolt2 * 1.1) * (0.35 + 0.85 * filament) * crackle);

                // Strictly zero constant glow unless explicitly tuned via _AmbientGlow.
                float activityBoost = 0.72 + 0.58 * _Activity;
                half3 pulseAura = _PulseColor.rgb * (_AmbientGlow + pulseMask * (0.58 + 0.42 * fresnel)) * cableWeight * activityBoost * _GlowIntensity;
                half3 pulseCore = _SparkColor.rgb * coreMask * (0.45 + 0.55 * ndotv) * cableWeight * activityBoost * _GlowIntensity;

                half3 finalCol = baseCol + pulseAura + pulseCore;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
