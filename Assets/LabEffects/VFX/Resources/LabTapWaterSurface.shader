Shader "LabEffects/Tap Water Surface"
{
    Properties {
        _Stream ("Stream", Float) = 0
        _Coverage ("Coverage", Range(0,1)) = 1
        _Impact ("Impact Position", Vector) = (0,0,0,0)
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Impact;
                float _Stream, _Coverage;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes i) {
                Varyings o;
                float3 p=i.positionOS.xyz;
                if (_Stream > .5) {
                    p.xz *= 1 + .11 * sin(p.y * 19 + _Time.y * 29);
                    p.x += .074 * sin(p.y * 13 + _Time.y * 18);
                }
                o.positionWS=TransformObjectToWorld(p);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                o.normalWS=TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target {
                if (_Stream > .5) {
                    float rim=pow(1-saturate(dot(normalize(i.normalWS),GetWorldSpaceNormalizeViewDir(i.positionWS))),2);
                    float glint=pow(.5+.5*sin(i.positionWS.y*84+_Time.y*34+i.normalWS.x*4),5);
                    return half4(lerp(float3(.49,.70,.79),float3(.92,.97,1),saturate(rim+.36*glint)), .24+.43*rim+.12*glint);
                }
                float2 p=i.positionWS.xz;
                float d=distance(p,_Impact.xz);
                float rings=pow(.5+.5*cos(d*103-_Time.y*15),8)*exp(-d*10);
                float shimmer=.5+.5*sin(p.x*37+p.y*19+_Time.y*1.2)*sin(p.y*45-_Time.y*1.7);
                return half4(lerp(float3(.22,.42,.53),float3(.75,.9,.96),saturate(.68*rings+.17*shimmer)),(.34+.20*rings)*_Coverage);
            }
            ENDHLSL
        }
    }
}

