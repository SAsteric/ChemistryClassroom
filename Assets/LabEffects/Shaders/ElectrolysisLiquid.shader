Shader "LabEffects/ElectrolysisLiquid"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _WorldToRig, _RigToWorld;
            float4 _Levels, _Geometry, _LiquidColor, _SpreadColor;
            float3 _SpreadOrigin;
            float _SpreadRadius;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 rigPosition : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 rig = mul(_WorldToRig, float4(TransformObjectToWorld(input.positionOS), 1)).xyz;
                bool cathode = abs(rig.x - _Geometry.x) <= abs(rig.x - _Geometry.y);
                float level = cathode ? _Levels.z : _Levels.w;
                float offset = cathode ? _Levels.x : _Levels.y;
                rig.y += offset * saturate((rig.y - _Geometry.z) / max(0.0001, level - _Geometry.z));
                output.rigPosition = rig;
                output.positionCS = TransformWorldToHClip(mul(_RigToWorld, float4(rig, 1)).xyz);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float middle = (_Geometry.x + _Geometry.y) * 0.5;
                float3 samplePosition = input.rigPosition;
                bool sameBranch = (samplePosition.x - middle) * (_SpreadOrigin.x - middle) >= 0;
                float path = sameBranch ? distance(samplePosition, _SpreadOrigin) :
                    abs(samplePosition.y - _Geometry.z) + abs(_SpreadOrigin.y - _Geometry.z) +
                    abs(samplePosition.x - _SpreadOrigin.x);
                float spread = _SpreadRadius > 0 ?
                    1 - smoothstep(_SpreadRadius - _Geometry.w, _SpreadRadius, path) : 0;
                half4 color = lerp(_LiquidColor, _SpreadColor, spread);
                color.rgb *= 0.74 + 0.26 * abs(normalize(input.normal).y);
                return color;
            }
            ENDHLSL
        }
    }
}
