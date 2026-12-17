Shader "ChemistryHUD/GlassOutlineRim"
{
    Properties
    {
        _Color ("Outline Color", Color) = (0.35, 0.95, 0.55, 1)
        _OffsetPixels ("Pixel Offset", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+101" }
        Pass
        {
            Name "GlassSilhouetteRim"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            // Draw only outside the original silhouette. Mark painted rim
            // pixels too, preventing overlapping copies from stacking alpha.
            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 8
                Comp NotEqual
                Pass Replace
                Fail Keep
                ZFail Keep
            }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _OffsetPixels;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4 clip = TransformObjectToHClip(input.positionOS);
                // Shift by a constant number of render pixels in screen space.
                clip.xy += (2.0 * _OffsetPixels.xy / max(_ScaledScreenParams.xy, float2(1, 1))) * clip.w;
                output.positionCS = clip;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target { return _Color; }
            ENDHLSL
        }
    }
    FallBack Off
}
