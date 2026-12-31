Shader "Bar Promenade/New Year Music Wipe"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Holiday Broadcast"
            ZWrite Off Cull Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _MusicSweep; // leading edge, trailing edge, studio ident time
            float4 _MusicPalm;

            float Glint(float2 d)
            {
                d = abs(d);
                float rays = saturate(1 - 2.7 * max(d.x,d.y) - 23 * min(d.x,d.y));
                return rays * rays * 3 + .44 * saturate(1 - 41 * dot(d,d));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                #if !UNITY_UV_STARTS_AT_TOP
                    uv.y = 1 - uv.y;
                #endif
                float aspect = _ScaledScreenParams.x / _ScaledScreenParams.y;
                float t = _MusicSweep.z;
                float flight = _MusicSweep.x + _MusicSweep.y - 1;
                // Diagonal chrome ribbon. Both edges clear the entire raster
                // at the splice, independent of the camera's aspect ratio.
                float axis = dot(uv,float2(.71,.29));
                float2 d = uv-_MusicPalm.xy;
                float spread = abs(dot(d,float2(.71,.29))) + .46*abs(dot(d,float2(-.29,.71)));
                float edge = min(lerp(-.04,1.06,smoothstep(.16,1.,_MusicSweep.x)) - spread,
                                 axis - lerp(-.06,1.04,_MusicSweep.y));
                float cover = smoothstep(-.001,.001,edge);
                half3 cyan = half3(.015,.90,1);
                half3 pink = half3(.96,.012,.32);
                float sweep = axis - .42 * flight;
                float gleam = 1 - smoothstep(.01,.12,abs(sweep-.53));
                half3 colour = lerp(half3(.014,.005,.11),half3(.24,.012,.39),uv.y);
                colour += cyan * (.05 + .23 * gleam);
                float trim = 1 - smoothstep(.095,.098,edge);
                half3 chrome = lerp(cyan,pink,smoothstep(.04,.046,edge));
                chrome *= .18 + .80 * abs(frac(edge * 19) * 2 - 1);
                chrome += .83 * (1 - smoothstep(.001,.007,abs(edge-.044)));
                colour = lerp(colour,chrome,trim);

                // The star banks as it flies past the lens. Fold the five points
                // into one wedge and shade the two triangular facets separately.
                float outPhase = _MusicSweep.y;
                float2 travel = float2(.5*aspect+.72,.28) * outPhase;
                float radius = lerp(.012,.43,smoothstep(0,1,_MusicSweep.x))-.11*outPhase*outPhase;
                float2 p = (d*float2(aspect,1) - travel) / radius;
                p.x *= 1 + .83*outPhase*outPhase;
                float s,c;
                sincos(4.9*(t-.42)-.11,s,c);
                float2 q = float2(c*p.x-s*p.y,s*p.x+c*p.y);
                float sector = floor(atan2(q.x,q.y+.00001) * (5/TWO_PI) + .5);
                float sn,cs;
                sincos(sector*(TWO_PI/5),sn,cs);
                float along = dot(q,float2(sn,cs));
                float across = dot(q,float2(cs,-sn));
                float r = along + 2.44*abs(across);
                float aa = max(.001,.55*fwidth(r));
                // Concentric video echoes and a slowly travelling highlight.
                float halo = 1 - smoothstep(1.34-aa,1.34+aa,r);
                float aqua = 1 - smoothstep(1.17-aa,1.17+aa,r);
                half3 echo = lerp(pink,cyan,aqua);
                float ring = min(abs(r-1.09),abs(r-1.26));
                float scan = .92 + .08*cos(uv.y * min(288.,_ScaledScreenParams.y*.45) * TWO_PI);
                echo *= scan * (1 - smoothstep(.025,.070,ring));
                colour = lerp(colour,echo,halo);
                float light = saturate(.48 + .42*cs + .43*sign(across)*sn + .22*s);
                half3 gold = lerp(half3(.27,.045,.002),half3(1,.69,.088),light);
                gold *= 1.14 - .27*r;
                gold += half3(.96,.85,.63) * (1 - smoothstep(.008,.10,abs(sweep-.53)));
                gold = lerp(gold,half3(1,.8,.24),smoothstep(.935-aa,.935+aa,r));
                colour = lerp(colour,gold,1-smoothstep(1-aa,1+aa,r));
                colour += half3(1,.95,.80) * (Glint(q-float2(0,.97)) +
                    Glint(q-float2(-.91,.297)) * (.55 + .4*c));
                return half4(saturate(colour), max(cover,halo*smoothstep(0,.065,_MusicSweep.x)));
            }
            ENDHLSL
        }
    }
}
