Shader "Hidden/Bar Promenade/Start Menu Bar"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Painted bar", 2D) = "black" {}
        [NoScaleOffset] _BarWall("Wall behind the sign", 2D) = "black" {}
        [NoScaleOffset] _BarGuests("Painted figures", 2D) = "black" {}
        [HideInInspector] _MenuDetails("Wall and guest layers", Vector) = (0,0,0,0)
        [HideInInspector] _MenuPhases("Animation phases", Vector) = (0,0,0,0)
        [HideInInspector] _MenuGust("Wind gust", Float) = 0
        [HideInInspector] _MenuLightning("Flash, sky position, strike seed, distance", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Blend Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Fragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            #include "StartMenuBarWater.hlsl"
            #include "StartMenuBarLife.hlsl"

            float4 _MenuPhases;
            float4 _MenuLightning;
            float _MenuGust;

            float BoltOffset(float y, float seed)
            {
                float step = y * 25.0;
                return lerp(WaterSeed(float2(floor(step), seed)),
                    WaterSeed(float2(floor(step)+1, seed)), frac(step)) - .5;
            }

            half3 StormLight(half3 color, float2 uv, float2 pixel, float2 ripple)
            {
                if (_MenuLightning.x <= 0.0) return color;
                float source = _MenuLightning.y, seed = _MenuLightning.z;
                float spread = exp2(-14.0*(uv.x-source)*(uv.x-source));
                // This gap in the painted skyline lies between the low far roofs
                // and the first tall chimney. The channel dies in the haze behind them.
                float openSky = (1.0-smoothstep(.34,.375,uv.x))*(1.0-smoothstep(.56,.635,uv.y));
                float head = .12+.09*WaterSeed(float2(seed,6));
                float boltX = source + (.44-uv.y)*.085 + .043*BoltOffset(uv.y,seed);
                float trunk = abs(uv.x-boltX);
                const float forkY = .325;
                float forkX = source + (.44-forkY)*.085 + .043*BoltOffset(forkY,seed)
                    - (uv.y-forkY)*.32 + .022*(BoltOffset(uv.y,seed+3)-BoltOffset(forkY,seed+3));
                float branch = (1.0-smoothstep(.0004,.0013+pixel.x,abs(uv.x-forkX))) *
                    smoothstep(forkY,forkY+.009,uv.y)*(1.0-smoothstep(.43,.48,uv.y));
                float channel = (1.0-smoothstep(.0005,.0018+pixel.x,trunk) +
                    .16*(1.0-smoothstep(.001,.012,trunk)) + .54*branch) *
                    smoothstep(head,head+.045,uv.y)*openSky;

                float cloud = spread*openSky*(.045+.15*saturate(.25+color.b*5));
                float2 ground = GroundSurfaces(uv);
                float wet = (ground.x*.35+ground.y*.18)*spread + Pools(uv+ripple)*.75;
                float warmWindow = smoothstep(.015,.11,color.r-color.b);
                half3 lit = color*(1.0+_MenuLightning.x*(1.0-warmWindow)*half3(.31,.49,.78));
                return lit + _MenuLightning.x*half3(.64,.76,1.0)*
                    (cloud + wet*.19 + channel*lerp(.85,.50,_MenuLightning.w));
            }

            // Layer: columns, rows, fall speed in rows per second, wind slant.
            float RainLayer(float2 artUv, float2 pixel, float4 layer, float density)
            {
                float slant = layer.w * (1.0 + 1.4 * _MenuGust);
                float column = (artUv.x + layer.w * .5 + slant * (artUv.y - .5)) * layer.x;
                float stagger = frac(floor(column) * .754878 + density);
                float2 grid = float2(column, artUv.y * layer.y - _MenuPhases.x * layer.z + stagger);
                float2 cell = floor(grid);
                // Wrap the cell identity with the twelve-second motion clock.
                float rowsPerLoop = 12.0 * layer.z;
                cell.y -= floor(cell.y / rowsPerLoop) * rowsPerLoop;
                float seed = frac(dot(cell, float2(.618034, .414214)) + density);
                float2 within = frac(grid);
                float variation = frac(seed * 13.7);
                float edge = min(.18, (pixel.x + slant * pixel.y) * layer.x * .5);
                float width = 1.0 - smoothstep(.021, .064 + edge,
                    abs(within.x - (.23 + variation * .54)));
                float tip = .32 + .29 * variation;
                float taper = smoothstep(.04, .19, within.y) *
                    (1.0 - smoothstep(tip - .11, tip, within.y));
                return width * taper * smoothstep(1.0 - density, .97, seed);
            }

            half3 Rain(float2 artUv, float2 pixel)
            {
                // The buildings occlude the distant layer to the right. The
                // closest streaks cross the picture independently of the facade.
                float openStreet = (1.0 - smoothstep(.43, .59, artUv.x)) *
                    (1.0 - smoothstep(.73, .88, artUv.y));
                float distant = 0.0;
                if (openStreet > 0.0)
                    distant = RainLayer(artUv, pixel, float4(207, 64, 15, .11), .28) * openStreet;

                float2 lamp = (artUv - float2(.710, .624)) / float2(.124, .168);
                float lamplight = 1.0 - smoothstep(.05, 1.0, dot(lamp, lamp));
                float middle = RainLayer(artUv, pixel, float4(133, 34, 16, .17), .32);
                float close = RainLayer(artUv, pixel, float4(64, 15, 13, .25), .21);
                float textVeil = lerp(.46, 1.0, smoothstep(.24, .47, artUv.x));

                return half3(.29, .36, .42) * textVeil *
                        (.15 * distant + .15 * middle + .22 * close) +
                    half3(.49, .27, .12) * lamplight * (.19 * middle + .14 * close);
            }

            fixed4 Fragment(v2f_img input) : SV_Target
            {
                // Artwork coordinates have their origin at the top left.
                float2 artUv = float2(input.uv.x, 1.0 - input.uv.y);
                float2 pixel = fwidth(artUv);
                float waterClock = _MenuPhases.y;
                float2 groundRefraction, drainRefraction;
                float wetGround = GroundWater(artUv, pixel, waterClock, groundRefraction);
                float wetRoof = RoofDrainage(artUv, pixel.y, waterClock);
                float pipeOutflow = DrainOutletWater(artUv, pixel, waterClock, drainRefraction);

                float2 refraction = groundRefraction + drainRefraction;
                half3 color = tex2D(_MainTex, input.uv + refraction * float2(1.0, -1.0)).rgb;
                float2 paintingPoint = artUv * PaintingSize;
                float paintingPixel = max(pixel.x * PaintingSize.x, pixel.y * PaintingSize.y);
                color = HangingSign(color, paintingPoint, paintingPixel, _MenuPhases.w, _MenuGust);
                color = OccupiedWindows(color, paintingPoint, _MenuPhases.w);
                // Broad, low-contrast haze drifts across the distant street.
                float2 haze = (artUv - float2(.295 + .045 * _MenuPhases.z, .693)) /
                    float2(.237, .112);
                float hazeAmount = (1.0 - smoothstep(.05, 1.0, dot(haze, haze))) * .26;
                color = lerp(color, half3(.055, .069, .063), hazeAmount);

                // Ground droplets borrow the porch light by the threshold and
                // stay cool across the darker end of the street.
                float2 light = (artUv - float2(.737, .827)) / float2(.19, .19);
                float lamplight = 1.0 - smoothstep(.06, 1.0, dot(light, light));
                half3 surfaceLight = lerp(half3(.24, .29, .31), half3(.55, .34, .17), lamplight);
                color += surfaceLight * wetGround + half3(.24, .31, .34) * (wetRoof + pipeOutflow);
                color = SeatedHero(color, paintingPoint, _MenuPhases.w);
                color += Rain(artUv, pixel);
                color = StormLight(color, artUv, pixel, groundRefraction);
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
}
