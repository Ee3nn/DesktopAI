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
        _DashScale ("Braid Weave Frequency", Float) = 18.0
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
                float3 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 viewDirWS   : TEXCOORD1;
                float3 uv          : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
                half   weight      : TEXCOORD4;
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
                float _DashScale;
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
                // Wrap time only. The entire packet clears the far end before the next cycle.
                float clock = lerp(_Time.y * _Speed, _CurrentPhase, step(0.5, _UseExternalPhase));
                float cycle = frac(clock * lerp(0.68, 1.36, IN.color.a) + IN.color.r);
                float along = IN.color.g > 0.5 ? IN.uv.z : 1.0 - IN.uv.z;
                OUT.uv = float3(IN.uv.xy, cycle * 1.55 - 0.10 - along);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                OUT.weight = IN.color.b;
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

                float behind = IN.uv.z;
                float packet = smoothstep(-0.035, 0.0, behind) * (1.0 - smoothstep(0.0, 0.16, behind));
                float head = 1.0 - smoothstep(0.0, 0.033, abs(behind));
                float arc = IN.uv.x * 0.55 + 0.12 * sin(IN.uv.x * 26.0 - behind * 40.0);
                float filament = 1.0 - smoothstep(0.015, 0.16, abs(frac(IN.uv.y - arc + 0.5) - 0.5));
                half3 aura = _PulseColor.rgb * packet * (0.58 + 0.42 * fresnel);
                half3 core = _SparkColor.rgb * (head + packet * filament * 0.55) * (0.45 + 0.55 * ndotv);
                half3 finalCol = baseCol + (aura + core) * IN.weight * (0.72 + 0.58 * _Activity) * _GlowIntensity;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
