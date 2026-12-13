Shader "DesktopAI/HardwareFanGlow"
{
    Properties
    {
        _GlowColor ("LED Ring Color", Color) = (0.14, 0.78, 1.0, 1)
        _HotspotColor ("LED Diode Color", Color) = (0.68, 0.97, 1.0, 1)
        _Intensity ("Glow Intensity", Range(0, 2)) = 0.68
        _DiodeCount ("Rim LED Count", Float) = 8.0
        _RingRadius ("Ring Radius", Range(0.5, 0.96)) = 0.85
        _PulseSpeed ("Subtle Breath Speed", Float) = 1.2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        Blend One One

        Pass
        {
            Name "FanHalo"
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

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half4 _HotspotColor;
                half  _Intensity;
                float _DiodeCount;
                float _RingRadius;
                float _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 p = IN.uv * 2.0 - 1.0;
                float r = length(p);
                float angle = atan2(p.y, p.x);

                // Clean circular mask inside the square fan bore.
                float outerClip = 1.0 - smoothstep(0.95, 1.0, r);

                // Crisp thin LED perimeter ring (Lian Li / ROG Astral aesthetic) so black blades stay dark and readable.
                float ringDist = abs(r - _RingRadius);
                float ringCore = exp(-ringDist * 30.0);
                float inwardSpill = smoothstep(0.58, _RingRadius, r) * exp(-max(0.0, _RingRadius - r) * 6.5) * (1.0 - smoothstep(_RingRadius, 0.99, r));

                // Subtle perimeter diode accents around the circumference.
                float diodeWave = pow(saturate(cos(angle * _DiodeCount) * 0.5 + 0.5), 5.0);
                float diodeSpot = exp(-ringDist * 34.0) * diodeWave;

                // Gentle breathing shimmer.
                float breath = 0.92 + 0.08 * sin(_Time.y * _PulseSpeed + angle * 1.0);

                half3 col = (_GlowColor.rgb * (ringCore * 0.78 + inwardSpill * 0.24 + diodeSpot * 0.36) +
                    _HotspotColor.rgb * diodeSpot * 0.46) * _Intensity * breath * outerClip;

                // Fade additive glow toward zero in distance fog so fog never brightens.
                col = MixFogColor(col, half3(0.0, 0.0, 0.0), IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
