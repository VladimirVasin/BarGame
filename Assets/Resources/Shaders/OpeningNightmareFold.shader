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
                float4 _Fold, _SkyEye, _EclipseDisc;
                float _RidgeLift, _CoronaPhase, _ValleyGlow, _StreetEclipse;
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

            // A prominence leaves the limb as a ribbon. Its two edges separate
            // in the middle and draw together again around a hooked, finer tip.
            float2 Prominence(float radius, float bearing, float root, float reach, float curl, float width)
            {
                float phase = _CoronaPhase;
                float lift = sin(2*phase+3.8*root);
                float u = saturate((radius-.98)/(reach*(1+.15*lift)));
                float arch = sin(3.14159*u);
                float axis = root + curl*(.80*arch-.54*smoothstep(.42,1,u));
                axis += arch*(.12*sin(4*u-phase+2*root) + .22*curl*sin(7.7*u-2*phase+root));
                float offset = bearing-axis;
                float side = (offset-6.283185*floor(offset/6.283185+.5))*radius;
                float taper = 1-.93*u;
                float w = width*taper+.003;
                float fork = curl*(.43+.11*lift)*arch*arch;
                float d = min(abs(side),abs(side-fork));
                float tip = 1-smoothstep(.84,1,u);
                // Bright knots travel from footpoint to tip along the folding strands.
                float flow = .5+.5*cos(16*u-6*phase+root+1.4*sin(7*u-2*phase-root));
                float threads = exp2(-1.8*d/w)*tip*(.55+.65*flow);
                float gas = exp2(-abs(side-.45*fork)/(1.9*w+.30*abs(fork)))*tip;
                return float2(threads,gas);
            }

            // A low loop of plasma returns to the limb at a second footpoint.
            float PlasmaLoop(float2 disc, float2 root, float2 along, float2 size, float warp)
            {
                float2 offset = disc-root;
                float2 p = float2(dot(offset,along),dot(offset,float2(-along.y,along.x)))/size;
                float edge = abs(length(p)-1+warp);
                return exp2(-8*edge);
            }

            half3 EclipseScatter(half3 color, half strength)
            {
                half luminance = dot(color,half3(.25,.62,.13));
                half3 crimson = half3(color.r+.58*luminance,.28*color.g,.40*color.b);
                return lerp(color,crimson,strength);
            }

            half3 EclipseSky(half3 sky, float3 ray, float wool, float wisps)
            {
                float facing = dot(ray,_EclipseDisc.xyz);
                const float coronaExtent = 3.55;
                if (facing <= 0 || facing*facing*(1+coronaExtent*coronaExtent*_EclipseDisc.w*_EclipseDisc.w)<1 ||
                    _SkyEye.z < -159) return sky;
                float3 right = normalize(float3(1,0,0)-_EclipseDisc.x*_EclipseDisc.xyz);
                float3 up = cross(_EclipseDisc.xyz,right);
                float2 disc = float2(dot(ray,right),dot(ray,up))/(facing*_EclipseDisc.w);
                float r = length(disc);
                if (r > coronaExtent) return sky;
                float angle = atan2(disc.y,disc.x);
                float aa = clamp(fwidth(r),.0015,.055);
                half3 umbra = half3(.006,.0035,.006);
                if (r < .986-aa) return umbra;

                float2 radials = disc/max(r,.001);
                float2 drift = float2(cos(_CoronaPhase),sin(_CoronaPhase));
                // Small moving cells refract the bright edge; the umbra stays centred on the roof.
                float2 seeing = float2(cos(4*_CoronaPhase),sin(4*_CoronaPhase));
                float cells = CloudNoise(radials*19+1.9*seeing);
                float rimRadius = 1+.023*(cells-.5);
                float h = max(0,r-rimRadius);
                float eddies = CloudNoise(radials*9 + disc*1.2 + 1.35*drift);
                float streaks = CloudNoise(radials*46 + disc*3.6 + 1.6*seeing);
                float haze = exp2(-1.85*h)*(.78+.22*wool);
                half3 redSky = lerp(sky,half3(.30,.006,.018),haze*.94);
                float warp = CloudNoise(disc*2.4+.55*drift)-.5;
                angle += warp*(.016+.27*smoothstep(0,1.3,h));
                float2 plumes = Prominence(r,angle, .14,1.36, .43,.137);
                plumes = max(plumes,Prominence(r,angle, .84, .69,-.57,.087));
                plumes = max(plumes,Prominence(r,angle,1.91,2.05, .84,.166));
                plumes = max(plumes,Prominence(r,angle,2.58,1.09,-.62,.091));
                plumes = max(plumes,Prominence(r,angle,-2.86,1.74,.68,.100));
                plumes = max(plumes,Prominence(r,angle,-1.93, .92,-.43,.078));
                plumes = max(plumes,Prominence(r,angle,-.80,1.38,-.66,.095));
                float loops = max(PlasmaLoop(disc,float2(.83,.57),float2(.55,-.835),float2(.47,.23+.06*drift.x),warp*.19),
                    PlasmaLoop(disc,float2(-.72,-.82),float2(.88,-.475),float2(.68,.29+.08*drift.y),warp*.26));
                float fringe = exp2(-h*(5+26*eddies))*(.16+.84*streaks);
                float limb = exp2(-h/max(aa,.012+.035*eddies))*(.57+.60*cells);
                float veil = .72+.28*wisps;
                redSky = lerp(redSky,half3(.40,.008,.025),saturate(1.38*plumes.y+.48*loops)*veil);
                redSky += veil*(half3(.68,.025,.040)*(plumes.x+fringe+.74*loops) +
                                half3(.96,.26,.14)*limb);
                half3 eclipse = lerp(umbra,redSky,smoothstep(rimRadius-aa,rimRadius+aa,r));
                return lerp(eclipse,sky,smoothstep(2.85,coronaExtent,r));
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
                float ceiling = lerp(51,26,march) + _RidgeLift*toRidge;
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
                float rim = elevation - _RidgeLift - (.67-.49*spur+.055*sin(bearing*3)+.038*(wool-.5));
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
                float sunward = saturate(.5+.5*dot(ray,_EclipseDisc.xyz));
                sky = EclipseScatter(sky,_ValleyGlow*(.62+.38*sunward*sunward));
                return EclipseSky(sky,ray,wool,wisps);
            }

            // Integral of a linear density ramp along the cableway cutting.
            // The same length of fog obscures a lamp, bare timber and the sky.
            float BankIntegral(float z)
            {
                float d = max(0, -107-z);
                float ramp = min(d,23);
                return ramp*(d-.5*ramp)/23;
            }

            half4 FoldFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float rawDepth = SampleSceneDepth(uv);
                float depth = LinearEyeDepth(rawDepth, _ZBufferParams);
                if (_StreetEclipse > 0)
                {
                    half3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                    if (abs(rawDepth - UNITY_RAW_FAR_CLIP_VALUE) < .000001)
                    {
                        float3 farPoint = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                        float3 ray = normalize(farPoint - _WorldSpaceCameraPos);
                        half3 sky = lerp(scene, half3(.23,.021,.027), .78*_StreetEclipse);
                        half3 corona = EclipseSky(sky, ray, .45, .65);
                        return half4(lerp(sky, corona, smoothstep(.16,.93,_StreetEclipse)), 1);
                    }
                    // Scatter across distant blocks; near surfaces are lit by the directional source.
                    return half4(lerp(scene, half3(.26,.024,.033),
                        _StreetEclipse*.42*smoothstep(12,90,depth)), 1);
                }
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
                half outdoorGlow = _ValleyGlow*_SkyEye.w;
                cold = EclipseScatter(cold,.30*outdoorGlow*(1-amber));
                half3 valleyAir = EclipseScatter(half3(.19,.222,.216),outdoorGlow);
                cold = lerp(cold, valleyAir, aerial * .76 * (1.0-.72*amber));
                half3 result = lerp(color, cold, _Fold.w);
                if (_SkyEye.w > 0)
                {
                    float2 backdropUV = saturate(.5 + warped);
                    float deviceDepth = SampleSceneDepth(backdropUV);
                    if (abs(deviceDepth - UNITY_RAW_FAR_CLIP_VALUE) < .000001)
                        result = lerp(result, CloudRange(uv), _SkyEye.w);
                    #if !UNITY_REVERSED_Z
                        deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE,1,deviceDepth);
                    #endif
                    float3 world = ComputeWorldSpacePosition(backdropUV,deviceDepth,UNITY_MATRIX_I_VP);
                    float3 path = mul((float3x3)_VillageFrame,world-_WorldSpaceCameraPos);
                    if (min(_SkyEye.z,_SkyEye.z+path.z) < -107)
                    {
                        float density = abs(path.z) < .01 ? saturate((-107-_SkyEye.z)/23) :
                            (BankIntegral(_SkyEye.z)-BankIntegral(_SkyEye.z+path.z))/path.z;
                        float metres = length(path);
                        float opacity = smoothstep(5,24,metres*density)*_SkyEye.w;
                        half3 fog = lerp(half3(.23,.265,.27),half3(.36,.39,.39),
                            saturate(.47+.65*path.y/max(.01,metres)));
                        fog = EclipseScatter(fog,_ValleyGlow);
                        result = lerp(result,fog,opacity);
                    }
                }
                // The distant well drops into darkness. Only real geometry at the
                // foot of the shaft comes into view as the camera reaches it.
                float wellHaze = smoothstep(.62,.97,_Fold.z)*_Fold.w*smoothstep(23,62,depth);
                result = lerp(result,half3(.014,.022,.022),wellHaze);
                return half4(result, 1);
            }
            ENDHLSL
        }
    }
}
