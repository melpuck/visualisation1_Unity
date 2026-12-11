// URP shader for the elements of the circles in Visualization 1 (MatrixVisualizer).
// Each circle is drawn with one instanced draw call (Graphics.RenderMeshInstanced).
// Every element gets its own colour and glow (_InstColor / _InstEmission) from MatrixVisualizer,
// so louder elements glow brighter. Bloom on the Global Volume turns the glow into a halo.
Shader "Custom/InstancedGlowURP"
{
    Properties
    {
        _BaseMap ("Texture (optional)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _Ambient ("Ambient Light", Range(0, 1)) = 0.3
        _RimStrength ("Rim Light", Float) = 0.4
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "InstancedGlow"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _Metallic, _Smoothness, _Ambient, _RimStrength;
            CBUFFER_END

            // Per-element values, set by MatrixVisualizer every frame.
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _InstColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _InstEmission)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 baseCol = UNITY_ACCESS_INSTANCED_PROP(Props, _InstColor).rgb
                               * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                float3 glow = UNITY_ACCESS_INSTANCED_PROP(Props, _InstEmission).rgb;

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light light = GetMainLight();

                // Simple lighting: diffuse light, a specular highlight (metallic / smoothness) and a rim light.
                float ndl = saturate(dot(n, light.direction));
                float3 diffuse = baseCol * (1 - _Metallic * 0.8) * (ndl * (1 - _Ambient) + _Ambient);

                float3 h = normalize(light.direction + v);
                float specPower = exp2(_Smoothness * 10 + 1);
                float3 specCol = lerp(float3(0.04, 0.04, 0.04), baseCol, _Metallic);
                float3 spec = specCol * pow(saturate(dot(n, h)), specPower) * _Smoothness * 2;

                float rim = pow(1 - saturate(dot(n, v)), 3) * _RimStrength;

                // The glow is added on top, so it follows the loudness of each element.
                float3 col = (diffuse + spec) * light.color + baseCol * rim + glow;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
