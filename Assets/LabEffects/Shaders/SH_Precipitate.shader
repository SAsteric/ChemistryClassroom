Shader "LabEffects/Precipitate"
{
    Properties
    {
        _Tint ("Precipitate Color", Color) = (0.96, 0.93, 0.78, 1)
        _Amount ("Sediment Amount", Range(0, 1)) = 0.75
        _Phase ("Settling Progress", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Tint;
            float _Amount, _Phase;
            struct Varyings { float4 clip : SV_POSITION; float3 local : TEXCOORD0; };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.clip = UnityObjectToClipPos(vertex);
                o.local = vertex.xyz;
                return o;
            }

            float hash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float4 a = float4(hash(i), hash(i+float3(0,1,0)), hash(i+float3(0,0,1)), hash(i+float3(0,1,1)));
                i.x += 1;
                float4 b = float4(hash(i), hash(i+float3(0,1,0)), hash(i+float3(0,0,1)), hash(i+float3(0,1,1)));
                float4 edges = lerp(a, b, f.x);
                return lerp(lerp(edges.x, edges.y, f.y), lerp(edges.z, edges.w, f.y), f.z);
            }

            float4 frag(Varyings input) : SV_Target
            {
                if (_Phase <= 0 || _Amount <= 0) discard;
                float3 cameraOS = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz;
                float3 dir = normalize(input.local - cameraOS);
                if (unity_OrthoParams.w > 0.5)
                    dir = normalize(mul((float3x3)unity_WorldToObject, -UNITY_MATRIX_V[2].xyz));

                // Trace the cylinder inside the unit cube. Origin is on the cube's visible face.
                float3 origin = input.local;
                float a = max(dot(dir.xz, dir.xz), 0.000001);
                float b = dot(origin.xz, dir.xz);
                float c = dot(origin.xz, origin.xz) - 0.49 * 0.49;
                float disc = b*b - a*c;
                if (disc <= 0) discard;
                float root = sqrt(disc);
                float start = max(0, (-b - root) / a);
                float end = (-b + root) / a;
                if (abs(dir.y) > 0.00001)
                {
                    float2 caps = (float2(-0.5, 0.5) - origin.y) / dir.y;
                    start = max(start, min(caps.x, caps.y));
                    end = min(end, max(caps.x, caps.y));
                }
                if (end <= start) discard;

                float settle = smoothstep(0.26, 1.0, _Phase);
                float formed = smoothstep(0.03, 0.28, _Phase);
                float opacity = 0, light = 0;
                const int steps = 32;
                float stride = (end - start) / steps;
                [loop] for (int k = 0; k < steps; k++)
                {
                    float3 p = origin + dir * (start + (k+0.5) * stride);
                    float height = p.y + 0.5;
                    float bedDepth = _Amount * settle * (0.046 + 0.038 * noise3(float3(p.xz*20, 2)));
                    float bed = (bedDepth > 0.0001) ? 1 - smoothstep(bedDepth, bedDepth+0.012, height) : 0;
                    float suspended = 0;
                    if (settle < 0.997)
                    {
                        float3 moving = p + float3(0, settle*0.85, 0);
                        float broad = noise3(moving*5.2);
                        float detail = noise3(moving*24);
                        float flake = smoothstep(0.64, 0.79, detail);
                        float cloud = smoothstep(0.39, 0.72, broad);
                        float ceiling = 1 - smoothstep(0.80 - settle*0.8, 1.0 - settle*0.8, height);
                        suspended = formed * (1-settle) * ceiling * _Amount * cloud * (0.68 + 19*flake);
                    }
                    float alpha = 1-exp2(-stride*(suspended+105*bed));
                    float weight = (1-opacity) * alpha;
                    light += weight * (0.76 + 0.22 * noise3(p*33));
                    opacity += weight;
                    if (opacity > 0.99) break;
                }
                return float4(_Tint.rgb * (light/max(opacity, 0.0001)), opacity*_Tint.a);
            }
            ENDHLSL
        }
    }
}
