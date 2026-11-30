Shader "Custom/MistVeil"
{
    Properties
    {
        _Color ("Color", Color) = (0.05, 0.07, 0.12, 1)
        _Density ("Density", Range(0, 1)) = 0.9
        _NoiseScale ("Noise Scale (world units)", Float) = 18
        _NoiseContrast ("Noise Contrast", Range(0, 1)) = 0.5
        _ScrollSpeed ("Drift Speed (world units/sec)", Vector) = (0.6, 0.15, 0.4, 0)
        _EdgeFade ("Edge Fade (uv x, uv y)", Vector) = (0.15, 0.15, 0, 0)
        _EdgeNoise ("Edge Raggedness (uv)", Range(0, 1)) = 0
        _EdgeNoiseScale ("Edge Raggedness Scale (world units)", Float) = 30
        _NearFade ("Camera Near Fade Distance", Float) = 12
        _Roundness ("Roundness (0 = rectangle, 1 = soft oval)", Range(0, 1)) = 0
        _FarFade ("Fade In Between Distances (start, end; 0,0 = off)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Density;
                float _NoiseScale;
                half _NoiseContrast;
                float4 _ScrollSpeed;
                float4 _EdgeFade;
                half _EdgeNoise;
                float _EdgeNoiseScale;
                float _NearFade;
                half _Roundness;
                float4 _FarFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            float hash(float n) { return frac(sin(n) * 43758.5453123); }

            float noise(float3 x)
            {
                const float3 step = float3(110, 241, 171);
                float3 i = floor(x);
                float3 f = frac(x);
                float n = dot(i, step);
                float3 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash(n + dot(step, float3(0, 0, 0))), hash(n + dot(step, float3(1, 0, 0))), u.x),
                                 lerp(hash(n + dot(step, float3(0, 1, 0))), hash(n + dot(step, float3(1, 1, 0))), u.x), u.y),
                            lerp(lerp(hash(n + dot(step, float3(0, 0, 1))), hash(n + dot(step, float3(1, 0, 1))), u.x),
                                 lerp(hash(n + dot(step, float3(0, 1, 1))), hash(n + dot(step, float3(1, 1, 1))), u.x), u.y), u.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // World-space noise so long or stretched surfaces don't smear the mist.
                float3 drift = _ScrollSpeed.xyz * _Time.y;
                float3 p = (input.positionWS + drift) / _NoiseScale;
                float cloud = noise(p) * 0.6 + noise(p * 2.3 + 17.0) * 0.4;
                float variation = lerp(1.0, cloud, _NoiseContrast);

                // Push the fade edge in and out with slow noise so edges read as wisps, not a straight line.
                float3 edgeSample = (input.positionWS + drift * 0.5) / _EdgeNoiseScale;
                float raggedness = (noise(edgeSample) * 0.65 + noise(edgeSample * 2.7 + 5.0) * 0.35) * _EdgeNoise;
                float2 edgeDistance = min(input.uv, 1.0 - input.uv) - raggedness;
                float2 edgeFade = smoothstep(0.0, 1.0, saturate(edgeDistance / max(_EdgeFade.xy, 0.0001)));
                float rectangleFade = edgeFade.x * edgeFade.y;

                float distanceInsideOval = 1.0 - length(input.uv * 2.0 - 1.0) - raggedness * 2.0;
                float ovalFade = smoothstep(0.0, 1.0, saturate(distanceInsideOval / max(_EdgeFade.x * 2.0, 0.0001)));
                float shapeFade = lerp(rectangleFade, ovalFade, _Roundness);

                float cameraDistance = distance(_WorldSpaceCameraPos, input.positionWS);
                // Fades out as the camera gets close, so running through a layer doesn't pop.
                float nearFade = saturate(cameraDistance / max(_NearFade, 0.0001));
                // Fades in with distance, so the layer doesn't appear all at once as a shape on the horizon.
                float farFade = _FarFade.y > _FarFade.x ? 1.0 - saturate((cameraDistance - _FarFade.x) / (_FarFade.y - _FarFade.x)) : 1.0;

                half alpha = _Density * variation * shapeFade * nearFade * farFade;
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
