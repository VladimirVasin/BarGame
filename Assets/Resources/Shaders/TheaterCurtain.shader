Shader "Hidden/Bar Promenade/Theater Curtain"
{
    Properties
    {
        _MainTex("Ink", 2D) = "black" {}
        _InkAspect("Ink aspect", Float) = 1
        _Side("Wing", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _InkAspect, _Side;
            // Same lattice as TheaterCurtain. Rows run from track to floor.
            float4 _Cloth[143];

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 weave : TEXCOORD0;
                float3 world : TEXCOORD1;
            };

            Varyings Vertex(float4 vertex : POSITION)
            {
                Varyings o;
                float3 origin = unity_ObjectToWorld._m03_m13_m23;
                float3 p = mul(unity_ObjectToWorld, vertex).xyz;
                float2 grid = saturate(float2(abs(p.x)/3.4, (5.60-p.y)/4.75))*float2(10,12);
                int2 cell = min(int2(grid), int2(9,11));
                float2 w = grid - cell;
                int i = cell.y*11 + cell.x;
                float3 delta = lerp(lerp(_Cloth[i],_Cloth[i+1],w.x),
                                    lerp(_Cloth[i+11],_Cloth[i+12],w.x),w.y).xyz;
                p.x = abs(p.x)*_Side;
                o.weave = float3(p.x, p.y, p.z-origin.z);
                p += delta*float3(_Side,1,1);
                // A slow draught reaches the loose folds after the runners stop.
                // Leave the rail and the printed centre seam fixed.
                float free = smoothstep(.025,.58,abs(o.weave.x)) * (grid.y/12);
                float wave = sin(_Time.y*1.83 + grid.x*.84 + grid.y*.31 + _Side);
                float ripple = sin(_Time.y*2.65 - grid.x*1.29 + grid.y*.44);
                p.z += free * (.021*wave + .009*ripple);
                p.x += free * .007 * ripple;
                o.world = p;
                o.pos = UnityWorldToClipPos(p);
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 cloth = i.weave.xy;
                float3 normal = normalize(cross(ddx(i.world),ddy(i.world)));
                normal *= sign(normal.z);
                float ridge = saturate(.50 + i.weave.z * 12 + normal.x * .24);
                float2 spot = (i.world.xy-float2(0,2.73))*float2(1.0,1.34);
                float key = exp2(-2.4 * dot(spot,spot));
                float grain = frac(52.982 * frac(dot(floor(cloth*1040), float2(.06711,.00584))));
                float nap = .94 + .12*grain;
                float glint = pow(ridge,4);
                half3 velvet = lerp(half3(.039,.002,.006), half3(.36,.014,.025),ridge);
                velvet += glint * half3(.11,.031,.012);
                velvet *= (.19 + .81*key) * nap;

                // Printed into the rest coordinates so that the letters follow
                // every ripple without sliding when the bottom swings past.
                float2 print = float2(-_Side * (abs(cloth.x) - .009), (cloth.y-2.84)*.91*_InkAspect)/.79 + .5;
                half3 ink = tex2D(_MainTex,saturate(print)).rgb;
                float edge = abs(cloth.x);
                float piping = 1-smoothstep(.0006,.0016, min(abs(edge-.017),abs(edge-.022)));
                half3 gold = half3(.99,.74,.36) * (.62 + .38*ridge)*nap;
                velvet = lerp(velvet, gold, piping*.34*key*smoothstep(.12,.19,abs(cloth.y-2.84)));
                velvet *= 1-.52*ink.g;
                return half4(lerp(velvet,gold,ink.r),1);
            }
            ENDCG
        }
    }
}
