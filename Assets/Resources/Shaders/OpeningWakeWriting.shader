Shader "Hidden/Bar Promenade/Opening Wake Writing"
{
    Properties { _MainTex("Wall ink and walking poses", 2D) = "white" {} _RunTime("Scatter time", Float) = -1 }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" }
        Cull Off ZTest LEqual ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Offset -1, -1
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _RunTime;
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 origin : TEXCOORD1; // stroke centre, delay, insect flag
                float4 route : TEXCOORD2;  // destination, travel time, size
            };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half opacity : TEXCOORD1; };

            Output Vertex(Input v)
            {
                Output o;
                float2 pos = v.vertex.xy;
                float age = max(0, _RunTime-v.origin.z);
                float t = saturate(age/v.route.z);
                float fold = smoothstep(0,.22,age);
                o.uv = v.uv;
                o.opacity = 1;
                if (v.origin.w < .5)
                {
                    pos = lerp(pos,v.origin.xy,fold);
                    o.opacity = 1-fold;
                }
                else
                {
                    float seed = v.origin.z*41;
                    float2 delta = v.route.xy-v.origin.xy;
                    float2 side = normalize(float2(delta.y,-delta.x)+float2(0,.0001));
                    float lead = t*t*(2-t);
                    float stride = lead*12+seed;
                    // A sideways dodge in the middle of the run turns the body along its tangent.
                    float turn = sin(3.14159*lead);
                    float bend = turn*(.14*sin(stride)+.036*sin(2.9*stride));
                    float tangent = 3.14159*cos(3.14159*lead)*(.14*sin(stride)+.036*sin(2.9*stride))
                                  + turn*(1.68*cos(stride)+1.253*cos(2.9*stride));
                    float2 forward = normalize(delta+side*tangent);
                    float2 right = float2(forward.y,-forward.x);
                    float2 corner = (v.uv-.5)*v.route.w*fold;
                    pos = v.origin.xy+delta*lead+side*bend+right*corner.x+forward*corner.y;
                    float gait = fmod(floor(age*18+seed),4);
                    o.uv = float2((gait+v.uv.x)*.25,v.uv.y*.5);
                    o.opacity = fold*(1-smoothstep(.82,1,t));
                }
                o.position = UnityObjectToClipPos(float4(pos,v.vertex.z,1));
                return o;
            }

            half4 Fragment(Output i) : SV_Target
            {
                half4 color = tex2D(_MainTex,i.uv);
                color.a *= i.opacity;
                return color;
            }
            ENDCG
        }
    }
}
