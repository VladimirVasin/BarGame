Shader "Hidden/Bar Promenade/Pistol Choice"
{
    Properties
    {
        _BaseMap("Albedo", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1,1,1,1)
        _DetailAlbedoMap("Contacts", 2D) = "white" {}
        _DetailAlbedoMapScale("Soil", Float) = 1
        _DetailNormalMapScale("Finish", Float) = 1
        _Smoothness("Smoothness", Float) = .25
        _Metallic("Metal", Float) = 0
        _Cull("Cull", Float) = 2
        _PortraitImage("Portrait", 2D) = "black" {}
        _PortraitDepth("City depth", 2D) = "black" {}
        _QuestInk("Two ink impressions", 2D) = "black" {}
        _LetterAtlas("Letters", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Portrait"
            Cull [_Cull] ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PortraitVertex
            #pragma fragment PortraitFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "HeroStreetSoil.hlsl"
            float3 _PortraitKey, _PortraitFace;
            struct Attributes { float3 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };
            Varyings PortraitVertex(Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normal);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            half4 PortraitFragment(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 v = GetWorldSpaceNormalizeViewDir(i.world);
                SurfaceData surface;
                HeroStreetGBufferSurface(i.uv, surface);
                ApplyCharacterFinish(i.uv, n, surface);
                half3 light = _PortraitKey;
                half direct = saturate((dot(n, light) + .16h) * .87h);
                half3 warm = half3(1, .83, .63);
                half3 cold = half3(.48, .67, .90);
                half edge = pow(1 - saturate(dot(n, v)), 3) * saturate(dot(n, -light) + .36h);
                half shine = pow(saturate(dot(n, normalize(v + light))), 36) * surface.smoothness;
                float3 relative = i.world - _PortraitFace;
                half falloff = 1 - .95h * smoothstep(.13, .58, length(relative));
                falloff *= 1 - .77h * smoothstep(.12, .38, -relative.y);
                half3 lit = surface.albedo * (.16h * half3(.91,.87,.92) + 1.52h * warm * direct);
                lit += .38h * cold * edge + .23h * warm * shine;
                // A broad, cool reflection along the steel bevels. Keep the
                // existing skin response, shaft and background black point.
                half steel = smoothstep(.26h, .58h, surface.metallic);
                half shoulder = saturate(dot(n, normalize(v + half3(-.48h, .81h, -.33h))));
                lit += steel * cold * (.28h * surface.albedo + .14h * pow(shoulder, 12));
                return half4(lit * falloff, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Darkness"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Darkness
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D_X(_PortraitImage);
            TEXTURE2D_X_FLOAT(_PortraitDepth);
            TEXTURE2D(_QuestInk);
            float4 _QuestInk_TexelSize;
            float4 _Impression; // first word, second word, release, pulse
            float4 _PortraitFeet;
            float _Isolation, _PortraitUvUp;
            float Dust(float2 coord, float clock)
            {
                float2 grid = coord * 11 + float2(-.11, .19) * clock;
                float2 cell = floor(grid);
                float3 h = frac(cell.xyx * float3(.1031,.11369,.13787));
                h += dot(h, h.yzx + 19.19);
                float2 random = frac((h.xx + h.yz) * h.zy);
                float2 offset = frac(grid) - .16 - .68 * random;
                offset.x += .08 * sin(clock + 6 * random.y);
                return smoothstep(.58, .96, random.x) * (1 - smoothstep(.004,.045,length(offset)));
            }
            float Grain(float2 uv)
            {
                return frac(52.982 * frac(dot(floor(uv * float2(850, 155)), float2(.06711056, .00583715))));
            }

            // Both halves of the atlas have the prologue's ink / rim / release map.
            // Draw in the private background so the face and hands cut into the type.
            half PrintWord(float2 p, float width, float y, float row, float impact)
            {
                float height = width * .5 * _QuestInk_TexelSize.w / _QuestInk_TexelSize.z;
                float2 uv = (p - float2(0, y)) / (float2(width, height) * lerp(1.046, 1, impact)) + .5;
                float release = _Impression.z;
                if (abs(uv.x - .5) > .54 || uv.y > 1 || uv.y < -1 || impact <= 0) return 0;
                float2 offset = float2(0, row * .5);
                half3 ink = SAMPLE_TEXTURE2D_LOD(_QuestInk, sampler_LinearClamp,
                    saturate(uv) * float2(1, .5) + offset, 0).rgb;
                float g = Grain(uv);
                float onset = .38 * ink.b + .22 * g;
                // Coarser dry flecks stay legible even after the city upscale.
                float fleck = Grain(uv * float2(.43, .57));
                half cover = max(ink.r, ink.g * .35) * step(0, uv.y) * (.66 + .34 * g)
                    * lerp(.12, 1, smoothstep(.016, .049, fleck))
                    * (1 - smoothstep(onset, onset + .12, release));
                half dust = 0;
                if (release > 0)
                {
                    [unroll] for (int layer = 0; layer < 3; ++layer)
                    {
                        float start = .06 + .18 * layer;
                        float t = saturate((release - start) / .58);
                        float2 src = uv + float2(.017 * sin(layer * 2.4 + t * 3) * t, t * t);
                        half3 loose = SAMPLE_TEXTURE2D_LOD(_QuestInk, sampler_LinearClamp,
                            saturate(src) * float2(1, .5) + offset, 0).rgb;
                        float grain = Grain(src);
                        float gate = 1 - smoothstep(.04,.12,abs(.38 * loose.b + .22 * grain - start));
                        dust += loose.r * step(0,src.y) * step(src.y,1) * gate * smoothstep(.44,.89,grain)
                            * smoothstep(0,.16,t) * (1 - t);
                    }
                }
                return saturate(max(cover, dust) * impact);
            }
            half4 Darkness(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                half3 world = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                half4 hero = SAMPLE_TEXTURE2D_X(_PortraitImage, sampler_LinearClamp, uv);
                float raw = SAMPLE_TEXTURE2D_X(_PortraitDepth, sampler_PointClamp, uv).r;
                float distance = LinearEyeDepth(raw, _ZBufferParams);
                float nearField = 1 - smoothstep(.75, 7, distance);
                float fade = smoothstep(.24 * nearField, .71 + .29 * nearField, _Isolation);
                float2 p = uv - .5;
                p.x *= _ScreenParams.x / _ScreenParams.y;
                p.y *= _PortraitUvUp;
                float axis = (p.x - p.y * .26) / (.39 - p.y * .31);
                float shaft = exp2(-axis * axis * 2.5) * smoothstep(-.49, .58, p.y);
                half3 haze = half3(.001, .0012, .0016) + half3(1, .82, .60) *
                    shaft * (.046 + .15 * Dust(p, _PortraitFeet.w));
                // A fleeting pool on the pavement survives the buildings.
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 floorPos = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP) - _PortraitFeet.xyz;
                float pool = (1 - smoothstep(.52, 1.07, length(floorPos.xz))) *
                    (1 - smoothstep(.025, .14, abs(floorPos.y))) * (1 - smoothstep(.66,1,_Isolation));
                half3 background = lerp(world, haze + half3(.105,.081,.049) * pool, fade);
                if (_Impression.x > 0 && _Impression.z < 1)
                {
                    float fit = min(1, (_ScreenParams.x / _ScreenParams.y) * .59);
                    float2 paper = p / _Impression.w;
                    float stamp = max(PrintWord(paper, .75 * fit, .375, 1, _Impression.x),
                                      PrintWord(paper, 1.39 * fit, .137, 0, _Impression.y));
                    background = lerp(background, half3(.74,.76,.745), stamp * _Isolation);
                }
                half3 portrait = lerp(world, hero.rgb, smoothstep(0,.88,_Isolation));
                return half4(lerp(background, portrait, hero.a), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Thoughts"
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LetterVertex
            #pragma fragment LetterFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_LetterAtlas);
            float4 _ChoiceLayout, _ChoiceFade;
            struct Attributes { float3 position : POSITION; float4 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float4 uv : TEXCOORD0; };
            Varyings LetterVertex(Attributes i)
            {
                float side = i.uv.z;
                float width = 180 * _ChoiceLayout.x * _ChoiceLayout.y;
                float2 p = i.position.xy * min(1, width / 307);
                p.x += side * min(width * .68, 220);
                p.y += 6 + 1.65 * sin(_ChoiceFade.z * .89 + side * 1.34);
                p.y -= width < 212 ? 110 : 102 * smoothstep(.05, .91, abs(_ChoiceLayout.w));
                if (side == 0) p = i.position.xy - float2(0, 146 + sin(_ChoiceFade.z * 1.7));
                Varyings o;
                o.position = float4(p.x / (180 * _ChoiceLayout.x), p.y * _ChoiceLayout.z / 180, 0, 1);
                o.uv = i.uv;
                return o;
            }
            half4 LetterFragment(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_LetterAtlas, sampler_LinearClamp, i.uv.xy).a;
                float selected = saturate(i.uv.z * _ChoiceLayout.w);
                if (i.uv.w > 1.5)
                {
                    float2 p = (i.uv.xy - .5) * 18;
                    float r = length(p);
                    float aa = max(.22, .5 * fwidth(r));
                    float ring = 1 - smoothstep(.45 - aa, .45 + aa, abs(r - 7.35));
                    // Clockwise from twelve. Smooth both radial edges even across the seam.
                    float angle = atan2(p.x, p.y + .00001) / TWO_PI;
                    float delta = abs(frac(angle - .5 * selected + .5) - .5);
                    float edge = (.5 * selected - delta) * TWO_PI * r;
                    float sector = selected <= 0 ? 0 : selected >= 1 ? 1 : smoothstep(-aa, aa, edge);
                    alpha = max(.78 * ring, sector * (1 - smoothstep(6.05 - aa, 6.05 + aa, r)));
                }
                else if (i.uv.w > .5)
                {
                    float2 p = (i.uv.xy - .5) * float2(14,20);
                    float2 q = abs(p) - float2(.75,3.65);
                    float d = length(max(q, 0)) + min(max(q.x,q.y), 0) - 4.7;
                    float aa = max(.24, .5 * fwidth(d));
                    float stroke = 1 - smoothstep(.44 - aa, .44 + aa, abs(d));
                    float button = min(p.y - .62, p.x * i.uv.z - .48);
                    float fill = smoothstep(-aa, aa, min(button, -d - .94));
                    alpha = max(.75 * stroke, fill);
                }
                float right = step(0, i.uv.z);
                half gain = i.uv.z == 0 ? _ChoiceFade.w : lerp(_ChoiceFade.x, _ChoiceFade.y, right);
                return half4(half3(.88,.79,.65) + selected * .12, alpha * gain);
            }
            ENDHLSL
        }
    }
}
