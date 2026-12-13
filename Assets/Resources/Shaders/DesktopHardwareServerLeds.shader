Shader "DesktopAI/HardwareServerLeds"
{
    Properties
    {
        _PanelColor ("Rack Faceplate Color", Color) = (0.014, 0.016, 0.020, 1)
        _GreenLed ("Activity Green LED", Color) = (0.14, 0.82, 0.40, 1)
        _CyanLed ("Link Cyan LED", Color) = (0.16, 0.74, 0.96, 1)
        _AmberLed ("IO Amber LED", Color) = (0.96, 0.62, 0.14, 1)
        _Columns ("LED Columns", Float) = 28.0
        _Rows ("LED Rows", Float) = 4.0
        _Intensity ("LED Brightness", Range(0, 2)) = 0.62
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
            Name "ServerLeds"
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
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float  fogFactor   : TEXCOORD1;
                float4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _PanelColor;
                half4 _GreenLed;
                half4 _CyanLed;
                half4 _AmberLed;
                float _Columns;
                float _Rows;
                half  _Intensity;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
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
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 grid = float2(_Columns, _Rows);
                float2 cell = floor(IN.uv * grid);
                float2 local = frac(IN.uv * grid) - 0.5;

                // Subtle dark rack slot recesses and port bezels.
                float portBox = step(abs(local.x), 0.36) * step(abs(local.y), 0.32);
                half3 baseCol = _PanelColor.rgb * (1.0 - 0.42 * portBox);

                // Deterministic seed per bay (via vertex color R) + per LED cell.
                float2 seed = cell + floor(IN.color.r * 53.0);
                float rnd = Hash21(seed);
                float present = step(0.28, rnd);

                // Asynchronous blinking rates per LED (some steady, some blinking fast like switch traffic).
                float blinkRate = 1.2 + Hash21(seed + 7.1) * 7.5;
                float tick = floor(_Time.y * blinkRate + rnd * 19.0);
                float blink = rnd > 0.78 ? 1.0 : step(0.42, Hash21(seed + tick * 0.17));

                // Color mix: mostly dim emerald green & ice cyan, occasional warm amber drive I/O.
                half3 ledColor = rnd < 0.62 ? _GreenLed.rgb : (rnd < 0.90 ? _CyanLed.rgb : _AmberLed.rgb);

                // Crisp small LED diode + soft optical halo around each active diode.
                float d = length(local * float2(1.0, 1.35));
                float diode = smoothstep(0.16, 0.05, d);
                float halo = exp(-d * 5.2) * 0.42;

                half3 glow = ledColor * (diode + halo) * present * blink * _Intensity;
                half3 finalCol = baseCol + glow;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
