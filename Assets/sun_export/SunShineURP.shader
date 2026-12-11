// Glowing halo with slowly turning light rays, for the sun.
// Put it on a sphere that is a child of the Sun, scaled about 2.4 times bigger.
// Brightest at the sun's rim, fading outwards. Additive, so it only ever adds light.
Shader "Custom/SunShineURP"
{
    Properties
    {
        [HDR] _Color ("Glow Colour", Color) = (3, 1.4, 0.35, 1)
        _Glow ("Glow", Float) = 1
        _SunSize ("Sun Size (sun / halo)", Range(0.1, 0.9)) = 0.42
        _Falloff ("Falloff", Range(0.5, 6)) = 3
        _RayAmount ("Rays", Range(0, 1)) = 0.6
        _RayCount ("Ray Count", Float) = 14
        _RaySpeed ("Ray Speed", Float) = 0.15
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Glow, _SunSize, _Falloff, _RayAmount, _RayCount, _RaySpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewWS     : TEXCOORD1;
                float4 screen     : TEXCOORD2;
                float4 centre     : TEXCOORD3;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(posWS);
                o.screen = o.positionCS;
                o.centre = TransformWorldToHClip(TransformObjectToWorld(float3(0, 0, 0)));
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float ndv = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float x = sqrt(saturate(1 - ndv * ndv));          // 0 centre .. 1 halo edge

                float rise = saturate((x - _SunSize * 0.6) / (_SunSize * 0.4));
                float fall = pow(saturate((1 - x) / (1 - _SunSize)), _Falloff);
                float halo = rise * fall;

                // rays: angle around the sun's centre on screen
                float2 p = i.screen.xy / i.screen.w - i.centre.xy / i.centre.w;
                p.x *= _ScreenParams.x / _ScreenParams.y;
                float a = atan2(p.y, p.x) / 6.2831853 + 0.5;       // 0..1 round the circle
                float t = _Time.y * _RaySpeed;
                float r1 = 0.5 + 0.5 * sin((a + t) * 6.2831853 * floor(_RayCount));
                float r2 = 0.5 + 0.5 * sin((a - t * 0.7) * 6.2831853 * floor(_RayCount * 1.7 + 3));
                float rays = pow(r1 * r2, 1.5);
                // rays matter more towards the outside of the halo
                float rayMask = saturate((x - _SunSize) / (1 - _SunSize));
                float shine = halo * lerp(1, 0.35 + rays * 1.6, _RayAmount * rayMask);

                return half4(_Color.rgb * shine * _Glow, 1);
            }
            ENDHLSL
        }
    }
}
