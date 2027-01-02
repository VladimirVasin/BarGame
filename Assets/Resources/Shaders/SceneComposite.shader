Shader "Hidden/BarPromenade/SceneComposite"
{
    Properties
    {
        [NoScaleOffset] _HangoverGrain("Hangover Film Grain", 2D) = "gray" {}
        [HideInInspector] _HangoverGlassPixel("Glass pixel size", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // The renderer-list override and fullscreen passes share one material layout.
        CBUFFER_START(UnityPerMaterial)
            float4 _HangoverGrain_TexelSize;
            float4 _HangoverGlassPixel;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "NativeComposite"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragNative
            #include "SceneComposite.hlsl"

            float4 FragNative(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float2 targetUv = input.texcoord;
                targetUv.x = (targetUv.x - halfBar) / _SceneAspectFraction;
                float4 color = SampleSceneComposite(targetUv, true);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "NativePresentation"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragNativePresentation
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SceneAspectFraction, _ArrivalDarkness, _EyeClosure, _WatchGlare;

            float4 FragNativePresentation(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float4 color = SAMPLE_TEXTURE2D_X_LOD(
                    _BlitTexture, sampler_LinearClamp, input.texcoord, 0.0);
                if (_WatchGlare > 0.0)
                {
                    float2 gaze = (input.texcoord - .5) * float2(1.778 / _SceneAspectFraction, 1);
                    float core = exp2(-13.0 * dot(gaze, gaze));
                    float veil = _WatchGlare * (.14 + .86 * core);
                    color.rgb = lerp(color.rgb, float3(1, .984, .895) * (.89 + .11 * core), veil);
                }
                if (_EyeClosure > 0.0)
                {
                    float2 uv = input.texcoord;
                    #if UNITY_UV_STARTS_AT_TOP
                        uv.y = 1.0 - uv.y;
                    #endif
                    float x = uv.x * 2.0 - 1.0;
                    float bow = .14 * (1.0 - x*x) + .012 * sin(8.0*x);
                    float shutter = (1.0 - bow) * _EyeClosure * (1.0 + .24 * _EyeClosure);
                    float opening = min(1.0 - uv.y - .72 * shutter, uv.y - .28 * shutter);
                    color.rgb *= smoothstep(0.0, .034 * _EyeClosure, opening) * (1.0 - step(.999, _EyeClosure));
                }
                if (_ArrivalDarkness > 0.0)
                {
                    // Measure a circle in output pixels, up to the corner of the visible frame.
                    float2 size = _ScaledScreenParams.xy;
                    float radius = length((input.texcoord-.5)*size) / length(.5*size*float2(_SceneAspectFraction,1));
                    float front = (1.0-_ArrivalDarkness)*1.38;
                    color.rgb *= smoothstep(0.0,.38,front-radius);
                }
                return color;
            }
            ENDHLSL
        }

        // The light mask follows the same optics, but never the perceptual
        // colour grade: grading it would tint and amplify halation twice.
        Pass
        {
            Name "NativeLightSourceLens"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragLightSourceLens
            #include "SceneComposite.hlsl"

            float4 FragLightSourceLens(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float2 targetUv = input.texcoord;
                targetUv.x = (targetUv.x - halfBar) / _SceneAspectFraction;
                return SampleSceneComposite(targetUv, false);
            }
            ENDHLSL
        }
        Pass
        {
            Name "BlackoutColourReduction"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragReduce
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SceneAspectFraction;

            half4 FragReduce(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 d = fwidth(uv) * .25;
                float halfBar = .5 * (1.0 - _SceneAspectFraction);
                float2 lo = float2(halfBar, 0), hi = float2(1.0 - halfBar, 1);
                return .25h * (
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv - d, lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + d, lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + float2(d.x,-d.y), lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + float2(-d.x,d.y), lo, hi), 0));
            }
            ENDHLSL
        }
        Pass
        {
            Name "HangoverVisibleLight"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragLight
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D_X(_HangoverFixtures);
            TEXTURE2D_X(_HangoverGlass);
            float4 _HangoverMaskParams; // fixture mask present, visible width

            half Energy(half3 c)
            {
                // Preserve coloured emitters without mistaking red-brown varnish
                // or skin with one strong colour channel for an emitting surface.
                return lerp(dot(c, half3(.2126h, .7152h, .0722h)), max(c.r, max(c.g,c.b)), .22h);
            }
            half ScenePeak(float2 uv)
            {
                return Energy(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb);
            }
            half2 Flanks(float2 uv, float2 radius)
            {
                return half2(max(ScenePeak(uv + float2(radius.x,0)), ScenePeak(uv - float2(radius.x,0))),
                    max(ScenePeak(uv + float2(0,radius.y)), ScenePeak(uv - float2(0,radius.y))));
            }

            half4 FragLight(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                if (abs(uv.x - .5) > .5 * _HangoverMaskParams.y) return 0;
                half peak = ScenePeak(uv);
                half2 geometry = SAMPLE_TEXTURE2D_X_LOD(_HangoverGlass, sampler_LinearClamp, uv, 0).rg;
                half glass = geometry.r;
                half live = glass * smoothstep(.015h, .22h, peak) * lerp(.75h, 1.0h, smoothstep(.22h, .9h, peak));
                // Fixtures without a dedicated glass mesh must have both a
                // surface at the emitter's depth and light above its surroundings.
                half fixture = SAMPLE_TEXTURE2D_X_LOD(_HangoverFixtures, sampler_PointClamp, uv, 0).a;
                [branch] if (_HangoverMaskParams.x > .5 && fixture > .5h)
                {
                    float2 reach = .045 * float2(_ScreenParams.y / _ScreenParams.x, 1);
                    half2 flanks = Flanks(uv, reach);
                    half surplus = peak - min(flanks.x, flanks.y);
                    live = max(live, smoothstep(.035h, .19h, surplus) * smoothstep(.10h, .36h, peak));
                }
                return half4(live, geometry.g, 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "HangoverGlassGeometry"
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GlassVertex
            #pragma fragment GlassFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            TEXTURE2D_X_FLOAT(_HangoverGlassDepth);

            struct GlassAttributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct MaskVertex { float4 pixel : SV_POSITION; nointerpolation half2 channels : TEXCOORD0; };
            MaskVertex GlassVertex(GlassAttributes input)
            {
                MaskVertex output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.pixel = TransformObjectToHClip(input.positionOS);
                output.channels = (GetMeshRenderingLayer() & (1u << 24)) != 0u ? half2(0, 1) : half2(1, 0);
                return output;
            }

            half2 GlassFragment(MaskVertex input) : SV_Target
            {
                float4 pixel = input.pixel;
                float2 uv = pixel.xy * _HangoverGlassPixel.xy;
                float raw = SAMPLE_TEXTURE2D_X_LOD(_HangoverGlassDepth, sampler_PointClamp, uv, 0).r;
                float visible = unity_OrthoParams.w > .5 ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw, _ZBufferParams);
                float glass = unity_OrthoParams.w > .5 ? LinearDepthToEyeDepth(pixel.z) : LinearEyeDepth(pixel.z, _ZBufferParams);
                clip(visible + .018 - glass);
                return input.channels;
            }
            ENDHLSL
        }
        Pass
        {
            Name "HangoverSweptLight"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragTrail
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D_X(_HangoverPrevious);
            float4 _HangoverTrailStep; // low-res texel, elapsed gameplay seconds, UV vertical direction
            float4x4 _HangoverPreviousClip;

            half Seed(float2 uv)
            {
                // Integrate the four-by-four footprint before storing light at quarter resolution.
                float2 d = .25 * _HangoverTrailStep.xy;
                float2 e = float2(d.x, -d.y);
                return .25h * (SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv+d, 0).r
                    + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv-d, 0).r
                    + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv+e, 0).r
                    + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv-e, 0).r);
            }
            half2 History(float2 uv)
            {
                if (any(uv < 0) || any(uv > 1)) return 0;
                return SAMPLE_TEXTURE2D_X_LOD(_HangoverPrevious, sampler_LinearClamp, uv, 0).rg;
            }

            half4 FragTrail(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half seed = Seed(uv);
                float seconds = _HangoverTrailStep.z;
                if (seconds <= 0) return half4(seed, History(uv).g, 0, 1);
                float2 orient = float2(1, _HangoverTrailStep.w);
                float4 old = mul(_HangoverPreviousClip, float4((2 * uv - 1) * orient, 0, 1));
                float2 sweep = .5 + .5 * orient * old.xy / max(.001, old.w) - uv;
                float2 pixels = sweep / _HangoverTrailStep.xy;
                float lengthPixels = length(pixels);
                // Carry a fraction of the last wake with the moving light. Any remaining
                // energy dies in place once the camera stops (60 ms half-life).
                float tail = History(uv + .36 * sweep).g * exp2(-seconds / .06);
                float speed = lengthPixels * _HangoverTrailStep.y / seconds;
                [branch] if (speed > .045 && lengthPixels > .03)
                {
                    float2 crosswise = float2(-pixels.y, pixels.x) / lengthPixels * _HangoverTrailStep.xy;
                    float sum = 0;
                    // Integrate along the actual path between frames. Spread sideways
                    // with a wider penumbra toward the faint, older end of the sweep.
                    [unroll] for (int i = 0; i < 10; i++)
                    {
                        float t = (i + .5) * .1;
                        float2 at = uv + sweep * t;
                        float2 wing = crosswise * lerp(2.75, 1.15, smoothstep(0., 1., t));
                        float light = .38 * History(at).r + .25 * (History(at + wing).r + History(at - wing).r)
                            + .06 * (History(at + 2 * wing).r + History(at - 2 * wing).r);
                        sum += light * lerp(.32, 1.0, smoothstep(0., 1., t));
                    }
                    float2 gaze = (uv - .5) * float2(_HangoverTrailStep.y / _HangoverTrailStep.x, 1);
                    float attention = lerp(1.0, .24, smoothstep(.15, .52, length(gaze)));
                    float deposited = .115 * sum * smoothstep(.045, .50, speed) * attention;
                    tail = max(tail, deposited);
                }
                return half4(seed, tail * smoothstep(.001, .006, tail), 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DoorPeephole"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragPeephole
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D(_HangoverGrain);
            float4 _PeepholeLens; // eye offset, half field angle, inverse tangent
            float _SceneAspectFraction;

            // Reuse the material's neutral grain in fixed glass coordinates.
            float GlassNoise(float2 texel)
            {
                return (SAMPLE_TEXTURE2D_LOD(_HangoverGrain, sampler_LinearRepeat,
                    texel * _HangoverGrain_TexelSize.xy, 0).a - .502) * 38.;
            }

            half4 FragPeephole(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float aspect = _ScaledScreenParams.x / _ScaledScreenParams.y;
                float2 eye = _PeepholeLens.xy;
                #if !UNITY_UV_STARTS_AT_TOP
                    eye.y = -eye.y;
                #endif
                float2 p = (input.texcoord - .5) * float2(aspect, 1.) / .46 + .023 * eye;
                float r = length(p);
                [branch] if (r > 1.055) return half4(0, 0, 0, 1);

                // Slight central magnification over an equidistant fisheye.
                // Project the ray back into the rectilinear camera image.
                float2 ray = p / max(.0001, r) * float2(_SceneAspectFraction / aspect, 1.);
                float radius = min(r, 1.);
                float angle = radius * (.82 + .18 * radius * radius) * _PeepholeLens.z;
                float2 uv = .5 + .5 * ray * tan(angle) * _PeepholeLens.w;
                float edge = smoothstep(.34, 1., r);
                float2 fringe = ray * (.003 * edge * edge);
                half3 centre = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                half3 outer = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + fringe, 0).rgb;
                half3 inner = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv - fringe, 0).rgb;
                half3 glass = lerp(centre, half3(outer.r, .5 * (inner.g + outer.g), inner.b), .62);

                // Uneven wipe, dusty pits and arcs worn into the coating.
                float haze = GlassNoise(14. * p + 37.);
                float fleck = GlassNoise(106. * p);
                float grit = GlassNoise(283. * p + 18.);
                float arc = length(p + float2(.35, .91));
                float wipe = GlassNoise(float2(arc * 112., p.x * 5. + 42.));
                float film = saturate(.36 + haze * .21 + fleck * .13 + wipe * .18);
                float dirt = smoothstep(1.18, 2.5, grit + .63 * fleck + .33 * haze);
                float wear = .12 + .88 * smoothstep(.18, .92, r);
                float scuff = abs(arc - 1.35 + .0008 * haze);
                float scratch = (1. - smoothstep(.0005, .0045, scuff)) *
                    smoothstep(.16, .52, p.x) * saturate(.47 + .24 * fleck);
                float scatter = wear * (.014 * film + .019 * dirt + .032 * scratch);
                glass *= 1. - wear * (.22 * film + .48 * dirt);
                glass += half3(.92, .83, .61) * scatter;

                // The inner barrel clips more light on the far side of a glance.
                float bore = length(p + .062 * eye);
                float light = 1. - .48 * smoothstep(.52, 1., bore);
                float opening = (1. - smoothstep(.935, 1., r)) * (1. - smoothstep(.88, 1.03, bore));
                float reflection = saturate(.46 - p.x * .55 + .24 * eye.x + .11 * haze);
                float rim = .009 * (1. - smoothstep(0., .024, abs(r - .985)))
                          + .004 * (1. - smoothstep(0., .013, abs(r - 1.028)));
                return half4(glass * light * opening + half3(.78,.82,.67) * rim * reflection, 1);
            }
            ENDHLSL
        }

        // Only the locked bedroom. Viewport coordinates here are bottom-up,
        // independent of the active RenderGraph colour target's UV origin.
        Pass
        {
            Name "BedroomPerception"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragBedroom
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_ShutterRecent);
            TEXTURE2D(_ShutterOlder);
            float4 _ShutterFrame;    // held eye, signed aspect, seconds
            float4 _ShutterAnatomy;  // projected eye, abdomen
            float4 _ShutterCue;      // perspective pull, signed tear, echoes, face/full hold
            float4 _ShutterOffsets;  // pan since each exposure

            half4 FragBedroom(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 up = float2(1, sign(_ShutterFrame.z));
                float2 metric = float2(abs(_ShutterFrame.z), 1);
                float2 p = .5 + (uv - .5) * up;
                float2 eye = _ShutterAnatomy.xy;
                float2 belly = _ShutterAnatomy.zw;
                float2 head = (p - eye - float2(.012, -.035)) * metric;
                float2 trunk = (p - belly) * metric;
                float2 ribs = (p - lerp(belly, eye, .53)) * metric;
                float body = min(length(head * float2(6.1, 5.2)),
                    min(length(trunk * float2(4.2, 2.55)), length(ribs * float2(4, 4.6))));
                float figure = 1 - smoothstep(.55, 1.15, body);

                // Bend straight seams at the walls and press the ceiling down.
                // The gauze around the abdomen stays legible at the centre.
                float2 edge = p - .5;
                float field = smoothstep(.10, .73, length(edge * metric));
                float2 offset = _ShutterCue.x * field * (1 - .95 * figure) *
                    float2(-edge.x * .082, .042 * (p.y + .15) + .016 * sin(9 * p.x + _ShutterFrame.w));
                float tear = _ShutterCue.y;
                float y = p.y - eye.y;
                float slice = 1 - smoothstep(.013, .015, abs(y));
                slice -= .58 * (1 - smoothstep(.006, .008, abs(y + .043)));
                slice += .30 * (1 - smoothstep(.023, .025, abs(y + .242)));
                slice -= .8 * (1 - smoothstep(.003, .005, abs(y - .031)));
                offset.x += .061 * tear * slice;
                offset *= smoothstep(0, .085, min(.5 - abs(edge.x), .5 - abs(edge.y)));
                // Pin the live head itself. Spreading the pan over a wider area
                // keeps it connected to the neck without painting a second face.
                if (_ShutterCue.w > 0)
                {
                    float2 pan = eye - _ShutterFrame.xy;
                    float travel = length(pan * metric);
                    float lockWeight = _ShutterCue.w * (1 - smoothstep(.14, .31, travel));
                    float2 centre = eye - lockWeight * pan + float2(.012, -.035);
                    float radius = length((p - centre) * metric * float2(1.1, 1));
                    float lockMask = 1 - smoothstep(.086, .235 + 1.35 * travel, radius);
                    offset += pan * lockWeight * lockMask;
                }
                float2 at = uv + offset * up;
                half4 live = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, at, 0);

                // One short double edge at the periphery, with no colour split.
                float fringe = field * abs(_ShutterCue.x) * (1 - figure);
                half3 split = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp,
                    at - .021 * edge * up * fringe, 0).rgb;
                live.rgb = lerp(live.rgb, split, .35 * fringe);

                UNITY_BRANCH
                if (_ShutterCue.w < 0)
                {
                    half3 held = SAMPLE_TEXTURE2D_LOD(_ShutterRecent, sampler_LinearClamp, uv, 0).rgb;
                    live.rgb = lerp(live.rgb, held, -_ShutterCue.w);
                }
                else if (_ShutterCue.z > 0)
                {
                    float2 drift = _ShutterOffsets.xy * up;
                    half3 a = SAMPLE_TEXTURE2D_LOD(_ShutterRecent, sampler_LinearClamp, at + drift, 0).rgb;
                    half3 b = SAMPLE_TEXTURE2D_LOD(_ShutterOlder, sampler_LinearClamp,
                        at + _ShutterOffsets.zw * up, 0).rgb;
                    float strength = _ShutterCue.z * figure * (1 - smoothstep(.025, .095, length(drift)));
                    live.rgb = lerp(live.rgb, .64 * a + .36 * b, .57 * strength);
                }
                return live;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
