Shader "Bar Promenade/New Year Tape"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always
        Pass
        {
            Name "Camcorder"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _TapeSignal;
            // Clean widescreen mix, tube collapse, horizontal slip, colour drain.
            float4 _TapeLoss;
            // Projected centre X, width, height and room exposure during the dolly.
            float4 _Tube;

            float Noise(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(.1031,.1030,.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z) - .5;
            }

            half3 ReadTape(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float t = _TapeSignal.x, glitch = _TapeSignal.z;
                float power = _TapeSignal.w;
                if (power <= 0) return half4(0,0,0,1);
                // Only the foreground star is this close during the wipe.
                // Let the mesh cross both bars. Never expose widescreen stage pixels.
                float ratio = .75 * _ScaledScreenParams.x / _ScaledScreenParams.y;
                float2 scale = max(float2(ratio,rcp(ratio)),1.0);
                float2 origin = float2(.5,.5);
                bool mounted = _Tube.z > 0;
                [branch] if (mounted)
                {
                    scale = rcp(_Tube.yz);
                    origin.x = _Tube.x;
                }
                float2 glass = (uv-origin)*scale*2;
                // Bow the raster and its border together. The centre retains
                // unit magnification. Use the glass height for corner radii.
                float2 raster = glass*(1+.047*glass.yx*glass.yx);
                float2 curved = origin+.5*raster/scale;
                [branch] if (_TapeSignal.y > .5)
                {
                    if (LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)<.25)
                        return half4(ReadTape(uv),1);
                    // A bent sampling ray must not pick up the foreground star twice.
                    if (LinearEyeDepth(SampleSceneDepth(saturate(curved)),_ZBufferParams)<.25)
                        curved = uv;
                }
                float2 corner = (abs(raster)-1)*float2(1.333333,1)+.135;
                float edge = .135-length(max(corner,0))-min(max(corner.x,corner.y),0);
                float pixel = 2*scale.y/_ScaledScreenParams.y;
                // Mix the clean signal only on the first fields of the ending.
                // The original tape and both blue holds need no extra tap.
                half3 clean = 0;
                [branch] if (_TapeLoss.x > 0) clean = ReadTape(uv);
                if (edge < -pixel)
                {
                    // Black enamel between the bowed picture and the bezel.
                    if (mounted && max(abs(glass.x),abs(glass.y)) > 1.012)
                        return half4(ReadTape(uv)*_Tube.w,1);
                    return half4(clean*_TapeLoss.x,1);
                }
                float2 frame = raster*.5+.5;

                float field = floor(t * 50);
                float rows = min(288.0, .48 * _ScaledScreenParams.y / scale.y);
                float y = frame.y;
                #if !UNITY_UV_STARTS_AT_TOP
                    y = 1.0-y;
                #endif
                float row = floor(y*rows);
                float lineNoise = Noise(float2(row, field));
                float snow = Noise(float2(floor(frame.x*458)+field*7,row+17*field));
                float tear = 1-smoothstep(.007,.063,abs(y-frac(.32+3.5*t)));
                float seam = smoothstep(.967,.996,y+.005*sin(35*t));
                float fault = glitch*tear+seam*.36;
                float dx = (.00095*lineNoise+.00062*sin(18*y+6*t)+(.038+.025*lineNoise)*fault)/scale.x;
                float2 signal = curved + float2(dx,.0017*glitch*sin(10*field));
                [branch] if (abs(_TapeLoss.z) > .0001)
                {
                    // Tear in groups of scan lines. Wrap the displaced rows
                    // within the tube so the sides never reveal the wide frame.
                    float strip = Noise(float2(floor(row/12),floor(field/4)));
                    float band = 1-smoothstep(.025,.11+.09*glitch,abs(y-frac(.74*t+.13)));
                    float shift = _TapeLoss.z*(.44*strip+band*(.83+.15*lineNoise));
                    signal.x = .5+(frac((signal.x-.5)*scale.x+shift+.5)-.5)/scale.x;
                    fault += .24*band*glitch;
                }
                float2 tap = float2(.00205/scale.x,0);
                half3 centre = ReadTape(signal);
                half3 left = ReadTape(signal-tap);
                half3 right = ReadTape(signal+tap);
                // Let the existing echo tap lag behind the broken field.
                // No history buffer, so seeking to a cue gives the same ghost.
                float2 echo = signal-3*tap;
                [branch] if (_TapeLoss.w > 0)
                    echo = lerp(echo,curved+float2(-.024,.003)/scale,_TapeLoss.w);
                half3 ghost = ReadTape(echo);
                half3 colour = .62*centre + .19*(left+right);
                // Lower chroma bandwidth, a delayed red edge and soft luma echoes.
                colour.r = lerp(colour.r,left.r,.46+.35*glitch);
                colour.b = lerp(colour.b,right.b,.44+.35*glitch);
                colour = lerp(colour,ghost,.06);
                half luma = dot(colour, half3(.299,.587,.114));
                colour = lerp(colour,luma.xxx,saturate(.17+.34*fault+_TapeLoss.w))*half3(1.02,.97,.89);
                float scan = .96+.04*cos(y*rows*6.283185);
                colour *= scan * (1+.05*lineNoise);
                colour += half3(.008,.009,.014) + (.016+.04*luma)*snow + fault*(.15+.30*snow);
                // The tube first draws a thin line. Vertical sweep and exposure
                // settle inside the curved glass, before the record key is pressed.
                [branch] if (power < 1)
                {
                    float beam = smoothstep(0,.24,power);
                    float sweep = smoothstep(.18,.98,power);
                    float width = 1-smoothstep(beam,beam+.06,abs(raster.x));
                    float band = 1-smoothstep(sweep,sweep+.026,abs(raster.y));
                    float scanLine = 1-smoothstep(.003,.017+pixel,abs(raster.y));
                    float glow = beam * width * (1-smoothstep(.19,.52,power));
                    colour *= band * smoothstep(.14,.96,power);
                    colour += half3(.62,.78,.88) * glow * (scanLine*.64 + .07*band) * (.92+.16*snow);
                }
                float shade = 1-.12*dot(glass*glass,glass*glass);
                shade *= .36+.64*smoothstep(0,.085,edge);
                [branch] if (_TapeLoss.w > 0)
                {
                    // Subtract a displaced copy of the lettering and rooftops.
                    // The cold contour lingers after the last sync failure.
                    half memory = dot(ghost,half3(.299,.587,.114));
                    half rim = abs(luma-memory);
                    half3 trace = half3(.34,.57,.72)*(.54*max(0,luma-.48*memory)+.42*rim);
                    colour = lerp(colour,trace+.18*colour,_TapeLoss.w);
                }
                [branch] if (_TapeLoss.y > 0)
                {
                    // Collapse to a dim phosphor line, then extinguish it.
                    float sweep = 1-_TapeLoss.y;
                    float band = sweep*sweep;
                    float phosphor = 1-smoothstep(.002,.012+pixel,abs(raster.y));
                    colour *= sweep*(1-smoothstep(band,band+.03,abs(raster.y)));
                    colour += half3(.08,.16,.21)*phosphor*(4*sweep*_TapeLoss.y);
                }
                half3 picture = max(0,colour)*shade*smoothstep(-pixel,pixel,edge);
                return half4(lerp(picture,clean,_TapeLoss.x),1);
            }
            ENDHLSL
        }
    }
}
