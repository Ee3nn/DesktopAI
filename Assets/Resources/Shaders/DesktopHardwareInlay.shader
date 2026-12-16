Shader "DesktopAI/HardwareInlay"
{
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }
        Blend One One
        ZWrite Off

        Pass
        {
            Name "Inlay"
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
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half3 light : TEXCOORD0;
                float distanceToCore : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.light = IN.color.rgb * IN.color.a;
                OUT.distanceToCore = IN.uv.y * 2.0 - 1.0;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                // Local spill keeps the LEDs luminous on XR cameras with post-processing disabled.
                float d = abs(IN.distanceToCore);
                float core = 1.0 - smoothstep(0.09, 0.22, d);
                float spill = exp2(-d * 6.0) * (1.0 - smoothstep(0.8, 1.0, d));
                half3 light = IN.light * (core * 0.75 + spill * 0.52);
                return half4(MixFogColor(light, half3(0, 0, 0), IN.fogFactor), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
