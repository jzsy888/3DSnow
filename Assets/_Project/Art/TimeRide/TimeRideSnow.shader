Shader "SnowGame/Time Ride Snow"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Baked diffuse lighting", 2D) = "white" {}
        _ValleyUV("Valley world mapping", Vector) = (0,0,0,0)
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _ValleyUV;
            CBUFFER_END
            float4 _TimeRideRiderPosition;
            struct Attributes { float3 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position);
                output.position = TransformObjectToHClip(input.position);
                output.uv = _ValleyUV.x != 0 ? output.world.xz * _ValleyUV.xy + _ValleyUV.zw : input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                // Restore the packed snow's soft reflected light omitted by the diffuse bake.
                if (_ValleyUV.x == 0)
                    color += color * half3(.35, .23, .025) * (1 - smoothstep(.15, .50, Luminance(color)));
                // The scenery's soft shadows are baked. Receive the moving rider's
                // real-time shadow only along the light ray below the rider.
                float3 toRider = _TimeRideRiderPosition.xyz - input.world;
                Light sun = GetMainLight();
                float alongRay = dot(toRider, sun.direction);
                float offRay = length(toRider - alongRay * sun.direction);
                half influence = (1 - smoothstep(.8, 1.4, offRay)) * smoothstep(-1.2, 0, alongRay);
                if (influence > 0)
                    color *= lerp(1, lerp(.50, 1, MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world))), influence);
                return half4(color, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
