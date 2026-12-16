Shader "DesktopAI/HardwareServerLeds"
{
    Properties
    {
        _PanelColor ("Rack Faceplate Color", Color) = (0.014, 0.016, 0.020, 1)
        _GreenLed ("Activity Green LED", Color) = (0.44, 0.98, 0.62, 1)
        _CyanLed ("Link Cyan LED", Color) = (0.21, 0.78, 1.0, 1)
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

                // Adjacent ports share a link color; each column has its own activity level.
                float bay = floor(IN.color.r * 255.0 + 0.5);
                float2 seed = float2(cell.x, bay);
                float rate = 0.8 + Hash21(seed) * 2.4;
                float tick = floor(_Time.y * rate + bay);
                float level = Hash21(seed + tick * 0.17);
                float active = step(cell.y + 0.5, level * (_Rows + 0.5));
                float group = Hash21(float2(floor(cell.x / 3.0), bay));
                half3 ledColor = group < 0.56 ? _GreenLed.rgb : (group < 0.96 ? _CyanLed.rgb : _AmberLed.rgb);

                float d = length(max(abs(local) - float2(0.20, 0.10), 0.0));
                float diode = 1.0 - smoothstep(0.035, 0.14, d);
                float halo = exp2(-d * 9.0);
                half3 glow = (ledColor * (0.58 * halo + 0.70 * diode) + 0.24 * diode) * active * _Intensity;
                half3 finalCol = _PanelColor.rgb * (1.0 - 0.5 * diode) + glow;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
