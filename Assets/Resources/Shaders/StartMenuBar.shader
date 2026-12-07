Shader "Hidden/Bar Promenade/Start Menu Bar"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Painted bar", 2D) = "black" {}
        [NoScaleOffset] _BarWall("Wall behind the sign", 2D) = "black" {}
        [NoScaleOffset] _BarGuests("Painted figures", 2D) = "black" {}
        [HideInInspector] _MenuDetails("Wall and guest layers", Vector) = (0,0,0,0)
        [HideInInspector] _MenuPhases("Animation phases", Vector) = (0,0,0,0)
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

            // Layer: columns, rows, fall speed in rows per second, wind slant.
            float RainLayer(float2 artUv, float2 pixel, float4 layer, float density)
            {
                float column = (artUv.x + layer.w * artUv.y) * layer.x;
                float stagger = frac(floor(column) * .754878 + density);
                float2 grid = float2(column, artUv.y * layer.y - _MenuPhases.x * layer.z + stagger);
                float2 cell = floor(grid);
                // Wrap the cell identity with the twelve-second motion clock.
                float rowsPerLoop = 12.0 * layer.z;
                cell.y -= floor(cell.y / rowsPerLoop) * rowsPerLoop;
                float seed = frac(dot(cell, float2(.618034, .414214)) + density);
                float2 within = frac(grid);
                float variation = frac(seed * 13.7);
                float edge = min(.18, (pixel.x + layer.w * pixel.y) * layer.x * .5);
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
                color = HangingSign(color, paintingPoint, paintingPixel, _MenuPhases.w);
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
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
}
