Shader "LabEffects/PipetteDrop"
{
    Properties { _Tint ("Water Tint", Color) = (0.68, 0.90, 1, 1) }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint, _Motion; // progress, distance to surface, drop radius, outer ripple radius
            float _Shape;
            struct Input { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct Varying { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; float2 disc : TEXCOORD2; };
            Varying vert(Input v)
            {
                Varying o;
                float t = _Motion.x;
                float3 p;
                if (_Shape < 0.5)
                {
                    float grow = smoothstep(0, 0.31, t);
                    float fall = saturate((t-0.31)/0.31);
                    float r = _Motion.z * grow;
                    float stretch = 1 + 0.28*sin(fall*3.14159);
                    p = v.vertex.xyz * (2*r) * float3(1,stretch,1);
                    p.y -= lerp(r, _Motion.y-r, fall*fall);
                }
                else
                {
                    p = float3(v.vertex.x*2*_Motion.w, -_Motion.y+0.00015, v.vertex.y*2*_Motion.w);
                }
                o.pos=UnityObjectToClipPos(float4(p,1));
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=WorldSpaceViewDir(float4(p,1));
                o.disc=v.vertex.xy*2;
                return o;
            }
            float4 frag(Varying i, bool front : SV_IsFrontFace) : SV_Target
            {
                if (_Shape < 0.5)
                {
                    if (!front || _Motion.x >= 0.62) discard;
                    float3 n=normalize(i.normal);
                    float3 v=normalize(i.view);
                    float rim=pow(1-saturate(dot(n,v)),2);
                    float shine=pow(saturate(dot(reflect(-v,n), normalize(float3(-0.5,0.8,-0.45)))),14);
                    return float4(lerp(_Tint.rgb*0.52,1,saturate(rim+shine)),0.48+0.48*saturate(rim+shine));
                }
                float u=saturate((_Motion.x-0.62)/0.38);
                if (u<=0 || u>=1) discard;
                float radius=length(i.disc);
                float outer=lerp(0.06,0.96,u);
                float inner=lerp(0.025,0.70,saturate((u-0.12)/0.88));
                float width=max(0.014,fwidth(radius));
                float a=1-smoothstep(width,2.2*width,abs(radius-outer));
                float b=(1-smoothstep(width,2.2*width,abs(radius-inner)))*smoothstep(0.12,0.24,u);
                return float4(lerp(_Tint.rgb,1,0.45),max(a,0.78*b)*(1-u*u)*0.9);
            }
            ENDHLSL
        }
    }
}
