Shader "LabEffects/ElectrolysisElectrode"
{
    Properties
    {
        _Deposit ("Deposit", Range(0,1)) = 0
        _Corrosion ("Corrosion", Range(0,1)) = 0
        _DepositColor ("Deposit Color", Color) = (0.9, 0.54, 0.25, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+1" }
        Pass
        {
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Deposit, _Corrosion;
            half4 _DepositColor;
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; float3 normal : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.positionOS = input.positionOS;
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float flecks = frac(sin(dot(floor(input.positionOS * 45), float3(31.63, 83.14, 63.36))) * 4375.86);
                clip(max(_Deposit, _Corrosion) - flecks);
                half3 depositDark = _DepositColor.rgb * 0.4;
                half3 depositLight = saturate(_DepositColor.rgb * 1.15);
                half3 depositCol = lerp(depositDark, depositLight, flecks);
                half3 etched = lerp(half3(0.05,0.04,0.035), half3(0.36,0.22,0.13), flecks);
                half3 color = lerp(depositCol, etched, _Corrosion / max(0.001, _Deposit + _Corrosion));
                half light = 0.55 + 0.45 * saturate(dot(normalize(input.normal), normalize(float3(-0.4, 0.7, -0.6))));
                return half4(color * light, 1);
            }
            ENDHLSL
        }
    }
}