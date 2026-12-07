Shader "Bar Promenade/Opening Nightmare Fold"
{
    Properties { _Fold("Strength, metres past workshop, fall, envelope", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FoldFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Fold, _SkyEye;
                float4x4 _VillageFrame;
                float4 _SkyTracks[8];
            CBUFFER_END
            float CloudHash(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(.1031, .1030, .0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x+p.y)*p.z);
            }

            float CloudNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(CloudHash(i),CloudHash(i+float2(1,0)),f.x),
                    lerp(CloudHash(i+float2(0,1)),CloudHash(i+1),f.x),f.y);
            }

            // Same spacing, flattened summits and height sequence as the actual
            // mountain meshes. The two nearest peaks suffice inside each saddle.
            float Summit(float index, float offset)
            {
                return (24+11*sin(index*1.8)) * (1-saturate((abs(offset)-2.6)/20.5));
            }

            half3 CloudRange(float2 uv)
            {
                float3 farPoint = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 ray = normalize(mul((float3x3)_VillageFrame,farPoint-_WorldSpaceCameraPos));
                float march = smoothstep(-119,-4,_SkyEye.z);
                float toRidge = (31-_SkyEye.z)/max(ray.z,.48);
                float2 section = _SkyEye.xy + ray.xy*toRidge;
                float peak = floor((section.x+76)/24);
                float offset = section.x - (peak*24-76);
                float ridge = max(Summit(peak,offset),Summit(peak+1,offset-24));

                // A direction-locked vaulted cloud sheet carries long folds and broken wisps.
                // Looking or walking back retraces it; there is no calendar or shader-time scroll.
                float2 vault = ray.xz/max(.22,.42+ray.y);
                float2 cloud = vault*float2(8,14);
                float billow = CloudNoise(cloud);
                float detail = CloudNoise(cloud*2.13 + billow*2.7);
                float wisps = CloudNoise(cloud*float2(5.1,3.2) + detail*3.4);
                float wool = .54*billow + .31*detail + .15*wisps;
                float ceiling = lerp(51,26,march);
                float edge = section.y - (ceiling-.76*ridge) + (wool-.5)*12;
                float front = smoothstep(-1.7,2.7,edge);
                float distant = smoothstep(-6.5,2.5,edge + 5.5 + 2.5*detail);
                half3 air = lerp(half3(.33,.37,.37), half3(.54,.55,.50),
                    saturate(.64 + .32*ray.y + .30*(wool-.5)));
                half3 veil = lerp(half3(.46,.48,.46),half3(.29,.34,.35),wool);
                half3 sky = lerp(air,veil,distant);
                half3 bank = lerp(half3(.095,.122,.145),half3(.38,.40,.38),
                    saturate(wool*1.15 + .17*exp2(-.12*abs(edge))));
                sky = lerp(sky,bank,front);
                sky += half3(.075,.068,.052)*exp2(-.40*abs(edge+2.5))*(.4+.6*wisps);

                // The valley's pale opening narrows above the lane towards the lintel.
                float opening = lerp(.18,.025,march);
                float slit = 1-smoothstep(opening,opening+.065,abs(ray.x+.015*(detail-.5)));
                float underside = 1-smoothstep(4,28,edge);
                sky = lerp(sky,air,.76*slit*front*underside*smoothstep(.25,.85,ray.z));
                // The close shelf slides across a much more distant ridge when the
                // observer crosses a courtyard. A cable shadow cuts its scored underside.
                float shelfX = section.x + .60*_SkyEye.x;
                float nextEdge = edge-5.5 + 3.6*sin(.14*shelfX)+1.5*detail;
                float facets = .5+.5*sin(.52*shelfX + .31*section.y + 4.0*billow);
                sky += front*smoothstep(-2,4,nextEdge)*(facets-.5)*half3(.072,.068,.059);
                // The nearer bank breaks into overhanging spurs. Two directional
                // strata separate in parallax; the tips carry a thin line of snow.
                float bearing = atan2(ray.x,ray.z);
                float chain = bearing*(8.0/6.2831853) + .012*_SkyEye.x + .21;
                float shoulder = frac(chain);
                float spur = min(shoulder/.34,(1-shoulder)/.66);
                float elevation = asin(clamp(ray.y,-1,1));
                float rim = elevation - (.67-.49*spur+.055*sin(bearing*3)+.038*(wool-.5));
                float overhang = smoothstep(-.014,.023,rim);
                half3 underRock = lerp(half3(.066,.087,.096),half3(.255,.284,.286),
                    saturate(.32+.51*wool+.19*facets+.15*step(.34,shoulder)));
                sky = lerp(sky,underRock,.77*overhang);
                sky += half3(.079,.075,.058)*exp2(-71*abs(rim))*(.35+.65*wool);
                float groove = ray.x + .11*sin(ray.z*7+ray.y*4) - .012*_SkyEye.x;
                float tread = smoothstep(.20,.72,frac(ray.y*27+ray.z*9));
                sky *= 1 - .35*front*(1-smoothstep(.012,.043,abs(groove)))*(.55+.45*tread);
                float cable = abs(ray.y - .19 - ray.x*.29 - .0025*_SkyEye.x);
                sky *= 1-.27*front*(1-smoothstep(.003,.012,cable));
                if (ray.y > .32 && _SkyEye.z > -87)
                {
                    float2 ceilingPoint = _SkyEye.xz + ray.xz*(18-_SkyEye.y)/ray.y;
                    float marks = 0;
                    [unroll] for (int i=0;i<8;i++)
                    {
                        float4 heel = _SkyTracks[i];
                        float2 offset = ceilingPoint-heel.xy;
                        float2 local = float2(dot(offset,float2(heel.w,-heel.z))*4.6,dot(offset,heel.zw)*2.1);
                        marks = max(marks,step(.5,dot(heel.zw,heel.zw))*(1-smoothstep(.42,1.1,dot(local,local))));
                    }
                    sky *= 1-.40*marks;
                }
                return sky;
            }

            half4 FoldFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float2 radial = uv - 0.5;
                float peripheral = smoothstep(0.045, 0.40, length(radial));
                float moving = smoothstep(2.0, 8.0, depth) * peripheral;
                float pleat = sin(log2(1.0 + min(depth, 110.0)) * 2.7 - _Fold.y * 0.31);
                float2 warp = radial * (.24 * pleat);
                warp.x += (1 - _Fold.z) * .052 * sin(radial.y * 9.0 + pleat);
                warp.y += _Fold.z * (.15 * radial.y + .10 * sin(radial.x * 7.0 + pleat));
                // Approaching the glued chair, a shelf of distant eaves closes
                // towards one line. Walking back unwinds the same perspective.
                float eaves = 1.0 - smoothstep(2.0, 8.0, abs(_Fold.y + 5.0));
                warp.y += eaves * smoothstep(8.0, 20.0, depth) * radial.y * 1.65;
                float2 warped = radial + moving * _Fold.x * warp;
                half3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(0.5 + warped)).rgb;
                // A second, opposing fold pulls a narrow oxide-green print from far edges.
                // The near hand, handle and undistorted core remain registered.
                float split = moving * _Fold.x * _Fold.w;
                float2 printUV = saturate(0.5 + warped - radial * (0.055 * pleat * split));
                half3 printColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, printUV).rgb;
                color.gb = lerp(color.gb, printColor.gb, 0.7 * split);
                half luma = dot(color, half3(0.25, 0.62, 0.13));
                half3 cold = lerp(color, luma * half3(0.74, 0.88, 0.85), 0.53);
                // Warm window glass survives the cold adaptation of the street.
                float amber = saturate((color.r - color.b) * 2.2);
                cold = lerp(cold, color, amber);
                float aerial = smoothstep(8.0, 92.0, depth) * (1.0 - _Fold.z);
                cold = lerp(cold, half3(0.19, 0.222, 0.216), aerial * .76 * (1.0-.72*amber));
                half3 result = lerp(color, cold, _Fold.w);
                if (_SkyEye.w > 0)
                {
                    float2 backdropUV = saturate(.5 + warped);
                    float deviceDepth = SampleSceneDepth(backdropUV);
                    if (abs(deviceDepth - UNITY_RAW_FAR_CLIP_VALUE) < .000001)
                        // The fold moves the silhouettes, but a ray into the clear sky
                        // always samples the vault in its actual world direction.
                        result = lerp(result, CloudRange(uv), _SkyEye.w);
                }
                // The distant well drops into darkness. Only real geometry at the
                // foot of the shaft comes into view as the camera reaches it.
                float wellHaze = smoothstep(.62,.97,_Fold.z)*_Fold.w*smoothstep(17,44,depth);
                result = lerp(result,half3(.013,.017,.017),wellHaze);
                return half4(result, 1);
            }
            ENDHLSL
        }
    }
}
