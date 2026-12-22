using System;
using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>Admit whole additional-light shadows before URP packs the City's atlas.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    internal sealed class CityShadowBudget : MonoBehaviour
    {
        internal const int MaximumLights = 8;
        internal const int MaximumFaces = 12;
        private const float FadeSeconds = .12f;

        private struct Source
        {
            internal Light Lamp;
            internal Transform Anchor;
            internal CityFixedLight Fixed;
            internal bool Wanted, BehindWall, WallTested, MissedCone, MaskedSpot;
            internal int Faces, LastVisit, WallVersion;
            internal float Score, Weight, Strength;
            internal LightShadows Mode;
        }

        private readonly Plane[] planes = new Plane[6];
        private readonly int[] desired = new int[MaximumLights];
        private readonly CityLightGrid fixedGrid = new();
        private Source[] sources = Array.Empty<Source>();
        private int[] nearby = Array.Empty<int>(), visible = Array.Empty<int>(), withheld = Array.Empty<int>();
        private int[] rejected = Array.Empty<int>();
        private int sourceCount, nearbyCount, visibleCount, rejectedCount, withheldCount, visit;
        private Matrix4x4 lastMatrix;
        private int lastWallVersion;
        private bool usedWalls;
        private CityGameRoot city;
        private CityAmbientTraffic traffic;
        private LastRouteCarAssetRegistry car;
        private bool lowerReady, ridgeReady;
        private Scene ridge;
        private Vector3 lastEye;
        private Quaternion lastRotation;
        private int lastFrame = -1;

        internal int FixedCount => sourceCount - LiveCount;
        internal int LiveCount { get; private set; }
        internal int FixedInView { get; private set; }
        internal int FixedOccluded { get; private set; }
        internal int FixedConeMisses { get; private set; }
        internal int CookieCulled { get; private set; }
        internal int CandidateCount { get; private set; }
        internal int SelectedCount { get; private set; }
        internal int FaceCount { get; private set; }

        internal static void Prepare(Camera camera)
        {
            if (!CityRenderBudget.TryGetActive(camera, out var render) || render.Root == null ||
                render.Shadows == null || !render.Shadows.isActiveAndEnabled) return;
            var budget = render.Shadows;
            budget.RefreshRegistry(render.Root);
            budget.Select(camera, Mathf.Min(camera.farClipPlane, UniversalRenderPipeline.asset.shadowDistance),
                Time.frameCount, Time.unscaledDeltaTime);
        }

        private void RefreshRegistry(CityGameRoot root)
        {
            // Publication follows composition of the streamed district. Loading
            // its empty scene alone is too early to find its fixtures.
            if (city == root && ridge == root.RidgeScene && lowerReady == root.LowerDistrictReady &&
                ridgeReady == root.RidgeDistrictReady && traffic == root.AmbientTraffic && car == root.LastRouteCar)
                return;
            city = root;
            ridge = root.RidgeScene;
            lowerReady = root.LowerDistrictReady;
            ridgeReady = root.RidgeDistrictReady;
            traffic = root.AmbientTraffic;
            car = root.LastRouteCar;
            // Include switched-off daylight fixtures and pooled cars. Only
            // changes to the owners above require a new component inventory.
            Cache(FindObjectsByType<Light>(FindObjectsInactive.Include), root.Scene, ridge);
        }

        internal void Cache(Light[] inventory, Scene main, Scene additive)
        {
            Restore();
            if (sources.Length < inventory.Length)
            {
                sources = new Source[inventory.Length];
                nearby = new int[inventory.Length];
                visible = new int[inventory.Length];
                withheld = new int[inventory.Length];
                rejected = new int[inventory.Length];
            }
            else Array.Clear(sources, 0, sourceCount);
            fixedGrid.Clear();
            sourceCount = LiveCount = CookieCulled = 0;
            lastFrame = -1;
            foreach (Light lamp in inventory)
            {
                if (lamp == null || (lamp.type != LightType.Spot && lamp.type != LightType.Point)) continue;
                Scene scene = lamp.gameObject.scene;
                if (scene != main && scene != additive) continue;
                Transform anchor = lamp.transform;
                Transform owner = anchor.parent;
                int index = sourceCount++;
                ref Source source = ref sources[index];
                source.Lamp = lamp;
                source.Anchor = anchor;
                // Port, sign and glass-return cookies are bound before publication.
                // Late assignments can stay on URP's ordinary path until the next inventory.
                source.MaskedSpot = lamp.type == LightType.Spot && lamp.cookie != null;
                // Only the two fixture owners guarantee a constant pose and
                // cone after binding. Headlights, searchlights, cranes and
                // unknown sources follow the live path on every camera cut.
                if (owner != null && !lamp.forceVisible && !lamp.useBoundingSphereOverride &&
                    !lamp.TryGetComponent(out NpcGlareSource _) &&
                    (owner.TryGetComponent(out CityNightAtmosphere _) || owner.TryGetComponent(out CityWindowLighting _)))
                {
                    float radius = lamp.range;
                    Vector3 center = anchor.position;
                    source.Fixed = new CityFixedLight(center, anchor.forward, radius,
                        lamp.type == LightType.Spot ? lamp.spotAngle : 0f);
                    fixedGrid.Add(index, center, new Bounds(center, Vector3.one * (2f * radius + .2f)));
                }
                else nearby[LiveCount++] = index;
            }
        }

        private void CullFixtures(Camera camera)
        {
            Matrix4x4 matrix = camera.cullingMatrix;
            bool walls = city != null && city.Visibility != null && city.Visibility.isActiveAndEnabled &&
                (camera.cullingMask & 1) != 0;
            if (lastFrame >= 0 && matrix.Equals(lastMatrix) && walls == usedWalls &&
                (!walls || lastWallVersion == CityWallOcclusion.Version)) return;
            lastMatrix = matrix;
            usedWalls = walls;
            lastWallVersion = CityWallOcclusion.Version;
            GeometryUtility.CalculateFrustumPlanes(matrix, planes);
            int candidates = fixedGrid.Collect(planes, nearby, LiveCount);
            nearbyCount = LiveCount;
            rejectedCount = 0;
            for (int i = LiveCount; i < candidates; i++)
            {
                int index = nearby[i];
                ref Source source = ref sources[index];
                var visibility = source.Fixed.Classify(planes);
                // Ordinary off-screen spheres cost no Unity property writes.
                if (visibility == CityFixedLight.Visibility.Offscreen) continue;
                // Camera rotation changes cone coverage, but the wall planes
                // depend on eye, lens and loaded masonry, not view direction.
                bool testWall = walls && visibility == CityFixedLight.Visibility.PotentialReceiver;
                if (testWall && (!source.WallTested || source.WallVersion != lastWallVersion))
                {
                    source.WallVersion = lastWallVersion;
                    source.WallTested = true;
                    source.BehindWall = CityWallOcclusion.Hidden(source.Fixed.Receivers);
                }
                source.MissedCone = visibility == CityFixedLight.Visibility.MissedCone;
                if ((testWall && source.BehindWall) || source.MissedCone)
                    rejected[rejectedCount++] = index;
                else nearby[nearbyCount++] = index;
            }
        }

        private void WithholdFixtures()
        {
            // Only the geometry decision is cached. A timed pane, a faulty
            // passage lamp and a facade already handled by CityFacadeBake all
            // retain their current scheduled state, even for a static camera.
            FixedInView = FixedOccluded = FixedConeMisses = 0;
            for (int i = 0; i < rejectedCount; i++)
            {
                int index = rejected[i];
                ref Source source = ref sources[index];
                if (!source.Lamp || !source.Lamp.isActiveAndEnabled || source.Lamp.intensity <= 0f) continue;
                if (source.MissedCone) FixedConeMisses++;
                else FixedOccluded++;
                withheld[withheldCount++] = index;
                source.Lamp.enabled = false;
            }
        }

        private static float StreetRadius(Camera camera)
        {
            // The hangover pass also uses the untrimmed visible-light list as an optical mask.
            if (camera.cameraType != CameraType.Game || camera.orthographic || camera.stereoEnabled ||
                !CityStreetViewRange.IsActive(camera) || IntoxicationRenderState.HangoverFor(camera).x > 0f)
                return 0f;
            // Match CityStreetViewRangePass, including zoom. Leave room for depth precision.
            return camera.farClipPlane + .5f;
        }

        internal void Select(Camera camera, float distance, int frame, float delta)
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.ShadowSelection);
#endif
            Restore();
            Vector3 eye = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            Vector3 forward = rotation * Vector3.forward;
            float movement = (eye - lastEye).sqrMagnitude;
            float turn = Quaternion.Angle(rotation, lastRotation);
            bool cut = lastFrame < 0 || movement > 64f || turn > 65f;
            lastEye = eye;
            lastRotation = rotation;
            CullFixtures(camera);
            WithholdFixtures();
            CandidateCount = SelectedCount = FaceCount = CookieCulled = 0;
            float streetRadius = StreetRadius(camera);
            visit++;
            for (int i = 0; i < nearbyCount; i++)
            {
                int index = nearby[i];
                ref Source source = ref sources[index];
                bool fixture = i >= LiveCount;
                Light light = source.Lamp;
                if (!light || !light.isActiveAndEnabled || light.intensity <= 0f) continue;
                if (!fixture && light.type != LightType.Spot && light.type != LightType.Point) continue;
                // In the corners of a perspective view an entire spot can be inside
                // URP's frustum yet outside the street sphere. Even a shadowless
                // cookie there would switch _LIGHT_COOKIES for every lit material.
                // Test the entire range, including possible offscreen spill.
                if (source.MaskedSpot && streetRadius > 0f && !light.forceVisible && !light.useBoundingSphereOverride)
                {
                    Vector3 position = fixture ? source.Fixed.Position : source.Anchor.position;
                    float reach = fixture ? source.Fixed.Range : light.range;
                    float limit = streetRadius + reach;
                    if ((position - eye).sqrMagnitude > limit * limit &&
                        (fixture || GeometryUtility.TestPlanesAABB(planes, new Bounds(position, Vector3.one * (2f * reach)))))
                    {
                        withheld[withheldCount++] = index;
                        light.enabled = false;
                        CookieCulled++;
                        continue;
                    }
                }
                if (fixture) FixedInView++;
                if (light.shadows == LightShadows.None || light.shadowStrength <= 0f) continue;
                Vector3 center = fixture ? source.Fixed.Position : source.Anchor.position;
                float radius = fixture ? source.Fixed.Range : light.range;
                if (!fixture && !GeometryUtility.TestPlanesAABB(planes, new Bounds(center, Vector3.one * (2f * radius))))
                    continue;
                visible[visibleCount++] = index;
                source.Mode = light.shadows;
                source.Strength = light.shadowStrength;
                int faces = light.type == LightType.Point ? 6 : 1;
                if (source.Faces != faces || source.LastVisit != visit - 1) source.Weight = 0f;
                source.LastVisit = visit;
                source.Faces = faces;
                source.Wanted = false;
                var offset = center - eye;
                float depth = offset.magnitude;
                // URP can reserve atlas slices even for distant visible lamps
                // whose range doesn't overlap the actual shadow volume.
                if (depth >= distance + radius || distance <= 0f)
                {
                    source.Score = float.PositiveInfinity;
                    source.Weight = 0f;
                    continue;
                }
                if (!fixture && faces == 1)
                {
                    // A narrow beam pointing away can have a visible range
                    // sphere while its entire cone misses the screen.
                    float halfAngle = light.spotAngle * (.5f * Mathf.Deg2Rad);
                    if (halfAngle < Mathf.PI * .25f)
                    {
                        float reach = radius / (2f * Mathf.Cos(halfAngle));
                        Vector3 middle = center + source.Anchor.forward * reach;
                        if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(middle, Vector3.one * (2f * reach))))
                        {
                            source.Score = float.PositiveInfinity;
                            source.Weight = 0f;
                            continue;
                        }
                    }
                }
                CandidateCount++;
                float facing = Vector3.Dot(offset, forward) / Mathf.Max(.01f, depth);
                float hold = !cut && source.Weight > 0f ? .8f : 1f;
                source.Score = (depth + 1f) * (1.2f - .3f * facing) * hold;
            }

            int wanted = 0, remaining = MaximumFaces;
            while (wanted < MaximumLights && remaining > 0)
            {
                int best = -1;
                float score = float.PositiveInfinity;
                for (int i = 0; i < visibleCount; i++)
                {
                    int index = visible[i];
                    ref Source source = ref sources[index];
                    if (source.Wanted || source.Faces > remaining || source.Score >= score) continue;
                    best = index;
                    score = source.Score;
                }
                if (best < 0) break;
                desired[wanted++] = best;
                sources[best].Wanted = true;
                remaining -= sources[best].Faces;
            }

            // Retiring shadows keep their actual slices until fully faded.
            // Newcomers can only use released capacity, never a partial cube.
            float step = cut ? 1f : frame == lastFrame ? 0f : Mathf.Clamp01(delta / FadeSeconds);
            lastFrame = frame;
            for (int i = 0; i < visibleCount; i++)
            {
                ref Source source = ref sources[visible[i]];
                if (source.Weight <= 0f) continue;
                source.Weight = Mathf.MoveTowards(source.Weight, source.Wanted ? 1f : 0f, step);
                if (source.Weight <= 0f) continue;
                SelectedCount++;
                FaceCount += source.Faces;
            }
            for (int i = 0; i < wanted; i++)
            {
                ref Source source = ref sources[desired[i]];
                if (source.Weight > 0f || step <= 0f || SelectedCount >= MaximumLights ||
                    FaceCount + source.Faces > MaximumFaces) continue;
                source.Weight = step;
                SelectedCount++;
                FaceCount += source.Faces;
            }
            for (int i = 0; i < visibleCount; i++)
            {
                ref Source source = ref sources[visible[i]];
                if (source.Weight <= 0f) source.Lamp.shadows = LightShadows.None;
                else if (source.Weight < 1f) source.Lamp.shadowStrength = source.Strength * source.Weight;
            }
        }

        internal void RestoreFixtures()
        {
            for (int i = 0; i < withheldCount; i++)
            {
                Light lamp = sources[withheld[i]].Lamp;
                if (lamp) lamp.enabled = true;
            }
            withheldCount = 0;
        }

        internal void Restore()
        {
            RestoreFixtures();
            for (int i = 0; i < visibleCount; i++)
            {
                ref Source source = ref sources[visible[i]];
                if (!source.Lamp) continue;
                if (source.Weight <= 0f) source.Lamp.shadows = source.Mode;
                else if (source.Weight < 1f) source.Lamp.shadowStrength = source.Strength;
            }
            visibleCount = 0;
        }

        private void OnDisable()
        {
            Restore();
            Array.Clear(sources, 0, sourceCount);
            fixedGrid.Clear();
            sourceCount = nearbyCount = rejectedCount = LiveCount = 0;
            FixedInView = FixedOccluded = FixedConeMisses = CookieCulled = 0;
            city = null;
            traffic = null;
            car = null;
            CandidateCount = SelectedCount = FaceCount = 0;
        }
    }
}
