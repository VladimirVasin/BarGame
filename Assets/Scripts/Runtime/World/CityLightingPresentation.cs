using System;
using System.Collections;
using System.Collections.Generic;
using BarPromenade.Rendering;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>One bounded lighting owner for the City's existing fixtures and reconstructed balcony.</summary>
    [DisallowMultipleComponent]
    public sealed partial class CityLightingPresentation : SceneLightingPresentation, ISceneLocalLightVolumeSource
    {
        public enum Zone { Residential, OldTown, Nightlife, Industrial, Park, ChurchCemetery, River, CoastPort, Fringe }
        public const int MaximumHalationSources = 24, MaximumVolumeSources = 4, MaximumBounceRegions = 4;
        public const int MaximumPracticals = CityNightAtmosphere.MaximumRealtimeLights + 192;
        public const int MaximumEmitterCandidates = 8192;
        private const float RefreshSeconds = .1f, EmitterCellSize = 16f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BounceCountId = Shader.PropertyToID("_WarehouseBounceCount");
        private static readonly int BounceCentersId = Shader.PropertyToID("_WarehouseBounceCenters");
        private static readonly int BounceColorsId = Shader.PropertyToID("_WarehouseBounceColors");
        private static readonly int BounceMinId = Shader.PropertyToID("_WarehouseBounceMin");
        private static readonly int BounceMaxId = Shader.PropertyToID("_WarehouseBounceMax");
        private static readonly int BounceNormalsId = Shader.PropertyToID("_SceneBounceNormals");

        internal readonly struct SourceZoneBinding
        {
            internal readonly Zone? FixedZone;
            internal readonly bool FixtureBound;

            internal SourceZoneBinding(string name)
            {
                FixtureBound = name.StartsWith(CityNightAtmosphere.FixedLightPrefix, StringComparison.Ordinal);
                FixedZone = name.StartsWith("Port ", StringComparison.Ordinal) || name == "Hut Lamp Light" || name == "Ferryman Car Floodlight Light" ? Zone.CoastPort :
                    name.Contains("Cemetery") || name == "Porch Lamp Light" || name == "Ground Planting Light" ? Zone.ChurchCemetery :
                    name.StartsWith("Cannery ", StringComparison.Ordinal) || name.StartsWith("Delivery Truck ", StringComparison.Ordinal) ? Zone.Industrial :
                    name == "Chess Lamp Light" ? Zone.Park :
                    name == CityArchShelterPresentation.FireLightObjectName || name == "Island Mast Floodlight Light" ? Zone.Nightlife : null;
            }
        }

        private sealed class Practical
        {
            internal readonly Light Light;
            internal readonly bool Watch;
            internal readonly SourceZoneBinding ZoneBinding;
            internal readonly Transform Anchor;
            internal readonly bool PortBound;
            internal Vector3 ZonePosition;
            internal Vector3 BoundsPosition;
            internal Quaternion BoundsRotation;
            internal LightType BoundsType;
            internal float BoundsRange, BoundsAngle;
            internal bool HasBounds;
            internal int Order;
            internal bool FixedShape;
            internal SceneLocalLightSource.Shape Shaft;
            internal Zone Zone;
            internal bool Moving, FixtureBound, AllowVolume, AllowBounce, SupportValid, CafeInterior;
            internal CityBusStopLighting BusStop;
            internal bool Entrance, SurfaceOnly;
            internal Bounds Bounds;
            internal Vector3 SupportPosition;
            internal Quaternion SupportRotation;
            internal float SupportAt;
            internal int SupportVersion;
            internal readonly Vector4[] Planes = new Vector4[SceneLocalLightSource.MaximumClipPlanes];
            internal readonly Bounds[] Blockers = new Bounds[SceneLocalLightSource.MaximumBlockers];

            internal Practical(Light light, string registeredName)
            {
                Light = light;
                Watch = registeredName == CityEastWatch.LightName;
                ZoneBinding = new SourceZoneBinding(registeredName);
                Anchor = light.transform;
                ZonePosition = Anchor.position;
                PortBound = registeredName.StartsWith("Port ", StringComparison.Ordinal) &&
                    registeredName != "Port Vessel Searchlight";
            }
        }

        private struct Emitter
        {
            internal Renderer Renderer;
            internal Transform Anchor;
            internal Light Light;
            internal Vector3 LocalPosition;
            internal float Radius, Strength;
            internal bool Window;
        }

        internal struct Patch
        {
            internal Light Light;
            internal bool ExteriorPaving;
            internal Vector3 Center, Normal, SourcePosition;
            internal Bounds Bounds;
            internal Color Albedo;
            internal float Radius, Visibility;
            internal bool Fixed;
            internal float Transfer;

            internal static float Diffuse(Vector3 normal, Vector3 delta) =>
                Mathf.Max(0f, Vector3.Dot(normal, -delta.normalized)) / (1f + delta.sqrMagnitude);
        }

        public readonly struct BounceRegionInfo
        {
            public readonly Light Source;
            public readonly Vector3 Center, Normal;
            public readonly Bounds Bounds;
            public readonly float Visibility;
            public readonly Color Irradiance;
            internal BounceRegionInfo(Patch patch, Vector4 color)
            {
                Source = patch.Light; Center = patch.Center; Normal = patch.Normal;
                Bounds = patch.Bounds; Visibility = patch.Visibility;
                Irradiance = new Color(color.x, color.y, color.z, 1f);
            }
        }

        private readonly List<Practical> practicals = new List<Practical>(MaximumPracticals);
        private readonly CityLightGrid fixedPracticals = new();
        private readonly int[] practicalIndices = new int[MaximumPracticals];
        private readonly int[] bounceIndices = new int[MaximumPracticals];
        private int livePracticalCount, volumeCandidateCount;
        private Matrix4x4 volumeView;
        private readonly Dictionary<Light, CityWindowShadowCache.FixedSource> shadowFixtures = new();
        private readonly List<Emitter> emitters = new List<Emitter>(1024);
        private readonly Dictionary<Vector2Int, List<int>> emitterCells = new Dictionary<Vector2Int, List<int>>();
        private readonly Dictionary<Vector3, Zone> fixtureZones = new Dictionary<Vector3, Zone>();
        private readonly List<int> movingEmitters = new List<int>(MaximumPracticals);
        private enum StructuralSurface : byte { Unclassified, Ground, Solid }
        private readonly Dictionary<Collider, StructuralSurface> structure = new();
        private readonly List<Material> bounceMaterials = new List<Material>(8);
        private readonly Plane[] frustum = new Plane[6];
        private readonly SceneHalationSource[] halos = new SceneHalationSource[MaximumHalationSources];
        private readonly float[] haloDistances = new float[MaximumHalationSources];
        private readonly Practical[] selectedPracticals = new Practical[MaximumVolumeSources * 2];
        private readonly SceneLocalLightSource[] selected = new SceneLocalLightSource[MaximumVolumeSources];
        private readonly float[] volumeDistances = new float[MaximumVolumeSources * 2];
        private readonly Patch[] patches = new Patch[MaximumBounceRegions];
        private readonly Vector4[] centers = new Vector4[MaximumBounceRegions];
        private readonly Vector4[] colors = new Vector4[MaximumBounceRegions];
        private readonly Vector4[] minima = new Vector4[MaximumBounceRegions];
        private readonly Vector4[] maxima = new Vector4[MaximumBounceRegions];
        private readonly Vector4[] normals = new Vector4[MaximumBounceRegions];
        private readonly Practical[] bounceCandidates = new Practical[MaximumBounceRegions * 2];
        private readonly float[] bounceDistances = new float[MaximumBounceRegions * 2];
        private Collider[] overlaps = new Collider[64];
        private Transform sourceRoot;
        private Camera exteriorCamera;
        private Func<bool> exteriorActive;
        private CityLayout layout;
        private CityMetalAppearance metal;
        private MountainRoadCafeWorldResult cafe;
        private Bounds cafeBounds;
        private readonly Bounds[] cafeStructure = new Bounds[MountainRoadCafeCollisionWorldBuilder.PerimeterColliderCount + 1];
        private MaterialPropertyBlock properties;
        private float refreshAt;
        private Vector3 lastBounceCamera;
        private bool initialized, appliedBounce;

        public CityGameRoot Root { get; private set; }
        public Transform SourceRoot => sourceRoot;
        public CityNightAtmosphere Atmosphere { get; private set; }
        public CityReflectionController Reflection { get; private set; }
        public CityWindowLighting WindowLights { get; private set; }
        public override Light VolumeLight => null;
        private int halationSourceCount;
        private Func<bool> districtActive;
        public override int HalationSourceCount => halationSourceCount;
        public int EmitterCandidateCount => emitters.Count;
        public int PracticalCount => practicals.Count;
        public int VolumeSourceCount { get; private set; }
        public int BounceRegionCount { get; private set; }

        public void Initialize(CityGameRoot root) => RuntimeComposition.RunSynchronously(
            InitializeSteps(root, root.World, root.Night, root.transform, null, false));

        internal IEnumerator InitializeSteps(CityGameRoot root, CityWorldResult world,
            CityNightWorldResult night, Transform region, Func<bool> regionIsActive, bool incremental)
        {
            if (initialized) throw new InvalidOperationException("City lighting is already initialized.");
            Root = root != null && world != null && night?.Atmosphere != null ? root :
                throw new ArgumentNullException(nameof(root));
            sourceRoot = region;
            Atmosphere = night.Atmosphere;
            layout = root.Layout;
            districtActive = regionIsActive;
            Atmosphere.ConfigureStopShadowCamera(root.Camera, () => IsForCamera(root.Camera));
            cafe = world.Cafe;
            CacheCafeSupport();
            yield return CitySurfaceLibrary.ApplyHierarchySteps(sourceRoot, incremental);
            yield return CityFacadeLod.Build(sourceRoot, incremental);
            yield return CacheWorldSteps(world.Root.transform, world.RiverQuayLampAnchors, incremental);
            metal = new CityMetalAppearance();
            metal.InitializeExterior(region);
            if (incremental) yield return new CompositionStep("district_metal", .99f);
            Reflection = gameObject.AddComponent<CityReflectionController>();
            yield return Reflection.InitializeSteps(root, this, world, region, Atmosphere, incremental);
            if (incremental) yield return new CompositionStep("district_reflection", .99f);
            yield return InitializeWindowLights(root.Camera, incremental);
            initialized = true;
        }

        public void InitializeExterior(Transform exteriorRoot, Camera camera, CityNightAtmosphere atmosphere,
            Func<bool> active, CityLayout cityLayout = null)
        {
            if (initialized) throw new InvalidOperationException("City lighting is already initialized.");
            sourceRoot = exteriorRoot != null ? exteriorRoot : throw new ArgumentNullException(nameof(exteriorRoot));
            exteriorCamera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            Atmosphere = atmosphere != null ? atmosphere : throw new ArgumentNullException(nameof(atmosphere));
            exteriorActive = active ?? throw new ArgumentNullException(nameof(active));
            Atmosphere.ConfigureStopShadowCamera(camera, active);
            // The reconstructed balcony is rotated into Home space. Original
            // City district coordinates must never classify those transformed fixtures.
            layout = null;
            CitySurfaceLibrary.ApplyHierarchy(exteriorRoot);
            RuntimeComposition.RunSynchronously(CacheWorldSteps(exteriorRoot, null, false));
            CacheExteriorSupport();
            metal = new CityMetalAppearance(); metal.InitializeExterior(exteriorRoot);
            Reflection = gameObject.AddComponent<CityReflectionController>();
            Reflection.InitializeExterior(exteriorRoot, this, atmosphere, active);
            initialized = true;
            RuntimeComposition.RunSynchronously(InitializeWindowLights(camera, false));
        }

        private IEnumerator InitializeWindowLights(Camera camera, bool incremental)
        {
            WindowLights = gameObject.AddComponent<CityWindowLighting>();
            yield return WindowLights.InitializeSteps(sourceRoot, camera, () => IsForCamera(camera), incremental);
            foreach (Light light in WindowLights.Lights)
                shadowFixtures[light] = new(light, CityWindowShadowCache.Fixture.Window);
            WindowLights.ShadowFixtures = shadowFixtures;
            WindowLights.enabled = isActiveAndEnabled;
        }

        internal bool IsIndustrialShadow(Light light) => shadowFixtures.TryGetValue(light, out var fixture) &&
            fixture.Kind == CityWindowShadowCache.Fixture.Industrial;

        private void RegisterFixedShadow(Light light, string name)
        {
            // Stop strengths are leased only while nearby. Register all five
            // fixed positions now, and let the live URP atlas decide eligibility.
            if (Atmosphere.TryGetBusStopSource(light, out _, out _))
                shadowFixtures[light] = new(light, CityWindowShadowCache.Fixture.Stop);
            else if (light.shadows != LightShadows.None)
            {
                if (name.StartsWith(CityNightAtmosphere.FixedLightPrefix, StringComparison.Ordinal))
                    shadowFixtures[light] = new(light, Atmosphere.IsIndustrialWorkLight(light)
                        ? CityWindowShadowCache.Fixture.Industrial : CityWindowShadowCache.Fixture.Street);
                else if (name is "Stair landing light" or "Cemetery Lamp Light" or "Porch Lamp Light" or
                    "Hut Lamp Light" or "Chess Lamp Light" or "Home Yard Spotlight Light" or "Island Mast Floodlight Light")
                    shadowFixtures[light] = new(light, CityWindowShadowCache.Fixture.Street);
                else if (name is "Cannery Service Work Light" or "QuayFloodWest Light" or "QuayFloodEast Light" or
                    "Drying Yard Floodlight Light" or CityEastExitWorldBuilder.CanopyLightName or CityEastExitWorldBuilder.ServiceLightName ||
                    name.StartsWith("Cannery Ceiling Light ", StringComparison.Ordinal) ||
                    (name.StartsWith("Port ", StringComparison.Ordinal) && name != "Port Vessel Searchlight"))
                    shadowFixtures[light] = new(light, CityWindowShadowCache.Fixture.Industrial);
            }
        }

        private IEnumerator CacheWorldSteps(Transform staticRoot, IReadOnlyList<Transform> quayAnchors,
            bool incremental)
        {
            int processed = 0;
            properties = new MaterialPropertyBlock();
            foreach (Collider collider in staticRoot.GetComponentsInChildren<Collider>(true))
            {
                if (incremental && ++processed % 128 == 0)
                    yield return new CompositionStep("district_light_collision", .98f);
                if (structure.Count >= 65536) throw new InvalidOperationException("City static collision budget exceeds 65536.");
                if (!collider.isTrigger && collider.attachedRigidbody == null)
                    structure.Add(collider, StructuralSurface.Unclassified);
            }
            Renderer[] renderers = sourceRoot.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (incremental && ++processed % 128 == 0)
                    yield return new CompositionStep("district_light_emitters", .98f);
                // The long cafe soffit has three authored luminous runs, not
                // a light at the empty centre of its combined mesh.
                if (cafe != null && renderer.transform.IsChildOf(cafe.Root.transform)) continue;
                Material material = renderer.sharedMaterial;
                bool window = material != null && material.name.StartsWith("City Window ", StringComparison.Ordinal) &&
                    material.IsKeywordEnabled("_EMISSION") && material.HasProperty(EmissionColorId) &&
                    material.GetColor(EmissionColorId).maxColorComponent > .001f;
                if (material == null || material.shader == null || renderer is ParticleSystemRenderer ||
                    !(window || material == CityNightResources.EmissiveMaterial || material.shader.name.Contains("Emissive"))) continue;
                // A combined sign/garland pivot is not a luminous source. Keep
                // its existing glow; only compact physical geometry gets a mask.
                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude > 16f || bounds.size.sqrMagnitude < .00001f) continue;
                string emitterName = renderer.name;
                if (emitterName.Contains("Spill") || emitterName.Contains("Halo") ||
                    emitterName.Contains("Flame") || emitterName.Contains("Ember")) continue;
                if (emitterName == "EEX_Drum_Glow") continue; // Moving lens uses the live light below.
                bool moving = renderer.GetComponentInParent<CityBusPresentation>(true) != null ||
                    renderer.GetComponentInParent<CityPortController>(true) != null ||
                    Root?.Cannery?.Truck != null && renderer.transform.IsChildOf(Root.Cannery.Truck);
                AddEmitter(new Emitter { Renderer = renderer, Anchor = renderer.transform,
                    LocalPosition = renderer.transform.InverseTransformPoint(bounds.center),
                    Radius = Mathf.Clamp(bounds.extents.magnitude * .35f, .06f, .35f), Strength = window ? .18f : .28f,
                    Window = window }, moving);
            }
            // Street glass is batched. Its point light hangs below the bulb
            // to clear the housing, even when that light aims down a slope.
            for (int index = 0; index < Atmosphere.LampAnchors.Count; index++)
            {
                Transform anchor = Atmosphere.LampAnchors[index];
                if (anchor == null) continue;
                fixtureZones[anchor.position] = ResolveDistrict(anchor.position);
                // The court fixtures already have registered physical lenses.
                if (RidgeKioskCourtWorld.IsLampAnchor(anchor.name) || DistrictKioskCourtWorld.IsLampAnchor(anchor.name)) continue;
                Vector3 lens = anchor.position;
                if (index < Atmosphere.StreetMastCount)
                    lens += sourceRoot.up * CityNightWorldBuilder.StreetLightBelowBulb;
                if (!HasEmitterNear(lens)) AddEmitter(new Emitter { Anchor = anchor,
                    LocalPosition = anchor.InverseTransformPoint(lens),
                    Radius = index < Atmosphere.StreetMastCount ? .18f : .13f, Strength = .25f }, false);
            }
            foreach (CityBusStopLighting stop in Atmosphere.BusStopFixtures)
            {
                if (Root != null)
                    CityFixedShadowCaster.BindShell(stop.transform,
                        "Imported Route 01 Shelter Shell ", "Imported Route 01 Pole Shell ");
                for (int source = 0; source < CityBusStopLighting.LightCount; source++)
                {
                    Transform anchor = stop.SourceAnchors[source];
                    fixtureZones[anchor.position] = ResolveDistrict(anchor.position);
                    if (!HasEmitterNear(anchor.position)) AddEmitter(new Emitter { Anchor = anchor,
                        Light = stop.Lights[source], Radius = .07f, Strength = .16f }, false);
                }
            }
            if (quayAnchors != null)
                foreach (Transform anchor in quayAnchors)
                    if (anchor != null) fixtureZones[anchor.position] = Zone.River;
            foreach (Light light in sourceRoot.GetComponentsInChildren<Light>(true))
            {
                if (incremental && ++processed % 128 == 0)
                    yield return new CompositionStep("district_practical_lights", .98f);
                if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                string name = light.name;
                if (Root != null)
                {
                    RegisterFixedShadow(light, name);
                    if (name == "Cannery Ceiling Light 0")
                        CityFixedShadowCaster.BindShell(light.transform.parent.Find("Hall"), "HallVisible", "HallRoof");
                    if (name == "Port Quay Work Light" && light.GetComponentInParent<CityPortController>(true) is { } port)
                        CityFixedShadowCaster.BindShell(port.Dock, "DockVisible");
                }
                int cafeLight = CafeLightIndex(light);
                if (cafeLight < 0 && !IsExistingPractical(name)) continue;
                if (practicals.Count >= MaximumPracticals) throw new InvalidOperationException("City practical catalogue exceeds its fixed fixture budget.");
                bool fixtureBound = name.StartsWith(CityNightAtmosphere.FixedLightPrefix, StringComparison.Ordinal);
                bool entrance = fixtureBound && Atmosphere.IsResidentialEntranceLight(light);
                bool courtLight = fixtureBound &&
                    (name.EndsWith(RidgeKioskCourtWorld.LampPurpose, StringComparison.Ordinal) ||
                     name.EndsWith(RidgeKioskCourtWorld.EdgeLampPurpose, StringComparison.Ordinal) ||
                     name.EndsWith(DistrictKioskCourtWorld.ResidentialLamp, StringComparison.Ordinal) ||
                     name.EndsWith(DistrictKioskCourtWorld.IndustrialLamp, StringComparison.Ordinal));
                bool garlandLight = fixtureBound && name.Contains(CityFairWorld.GarlandLampPrefix, StringComparison.Ordinal);
                bool moving = name.StartsWith("Bus ", StringComparison.Ordinal) ||
                    name.StartsWith("Delivery Truck Headlamp ", StringComparison.Ordinal) ||
                    name == "Port Vessel Searchlight" || name == CityEastWatch.LightName;
                bool volume = !courtLight && !garlandLight && name != "Home Yard Spotlight Light" &&
                    name != "Island Mast Floodlight Light" &&
                    name != "Ferryman Car Floodlight Light" &&
                    name != "Ground Planting Light" && !name.StartsWith("Bus Cabin Light ", StringComparison.Ordinal);
                var practical = new Practical(light, name) { Moving = moving, FixtureBound = fixtureBound, AllowVolume = volume,
                    Entrance = entrance, SurfaceOnly = fixtureBound && !entrance && Atmosphere.IsLaundryDiffuser(light),
                    // Keep the court's direct pools and the gaps between them.
                    AllowBounce = name != CityEastWatch.LightName && !courtLight && !garlandLight && name != CityArchShelterPresentation.FireLightObjectName &&
                        name != "Ground Planting Light" && !name.StartsWith("Bus Cabin Light ", StringComparison.Ordinal) };
                if (Atmosphere.TryGetBusStopSource(light, out CityBusStopLighting stopFixture, out int stopSource))
                {
                    practical.BusStop = stopFixture;
                    // A continuous frosted rail washes surfaces. It does not
                    // draw a spotlight cone from the middle of the canopy.
                    practical.AllowVolume = stopSource >= CityBusStopLighting.StripLightCount;
                }
                if (cafeLight >= 0)
                {
                    // The third Light only extends the same warm energy at the
                    // entrance. It is never a new emitter, air or bounce source.
                    practical.CafeInterior = cafeLight < 2;
                    practical.AllowVolume = practical.AllowBounce = cafeLight < 2;
                }
                practical.Zone = ResolveZone(practical);
                practical.Order = practicals.Count;
                practical.FixedShape = Root != null && fixtureBound && !practical.Moving && !practical.PortBound &&
                    !practical.CafeInterior && ReferenceEquals(practical.BusStop, null);
                if (practical.FixedShape)
                {
                    // A fixture's shaft and its anchor can occupy different
                    // cells. Include both for volume and bounce queries.
                    var reach = new Bounds(practical.ZonePosition, Vector3.zero);
                    if (AllowsVolume(practical))
                    {
                        ConfigureBounds(practical, practical.ZonePosition);
                        practical.Shaft = new SceneLocalLightSource.Shape(light);
                        reach.Encapsulate(practical.Bounds);
                    }
                    if (AllowsVolume(practical) || practical.AllowBounce)
                        fixedPracticals.Add(practical.Order, practical.ZonePosition, reach);
                }
                else
                {
                    practicalIndices[livePracticalCount] = bounceIndices[livePracticalCount] = practical.Order;
                    livePracticalCount++;
                }
                practicals.Add(practical);
                if (cafeLight >= 0) continue;
                // Fixed mast bulbs have their own stable physical emitters. The
                // fixed fixture binding is not another visible bulb.
                if (fixtureBound) continue;
                Renderer nearest = null; float nearestDistance = .8f * .8f;
                foreach (Emitter emitter in emitters)
                {
                    if (emitter.Renderer == null) continue;
                    float distance = (emitter.Renderer.bounds.center - light.transform.position).sqrMagnitude;
                    if (distance >= nearestDistance) continue;
                    nearestDistance = distance; nearest = emitter.Renderer;
                }
                if (nearest != null) continue;
                AddEmitter(new Emitter { Anchor = light.transform, Light = light,
                    LocalPosition = Vector3.forward * .035f, Radius = moving ? .10f : .13f, Strength = .30f }, moving);
            }
            CacheCafeEmitters();
        }

        private int CafeLightIndex(Light light)
        {
            if (cafe != null)
                for (int index = 0; index < cafe.Lights.Count; index++)
                    if (cafe.Lights[index] == light) return index;
            return -1;
        }

        private void CacheCafeSupport()
        {
            if (cafe == null) return;
            Physics.SyncTransforms();
            MountainRoadCafePlan plan = cafe.Plan;
            cafeBounds = new Bounds(new Vector3(plan.FootprintXZ[0].x, plan.FloorY, plan.FootprintXZ[0].y), Vector3.zero);
            foreach (Vector2 point in plan.FootprintXZ)
                cafeBounds.Encapsulate(new Vector3(point.x, plan.FloorY + plan.Height, point.y));
            for (int index = 0; index < MountainRoadCafeCollisionWorldBuilder.PerimeterColliderCount; index++)
                cafeStructure[index] = cafe.Collision.Colliders[index].bounds;
            Bounds roof = cafeBounds;
            roof.SetMinMax(new Vector3(roof.min.x, roof.max.y - .05f, roof.min.z),
                new Vector3(roof.max.x, roof.max.y + .18f, roof.max.z));
            cafeStructure[cafeStructure.Length - 1] = roof;
        }

        private void CacheCafeEmitters()
        {
            if (cafe == null) return;
            foreach (MountainRoadCafePartBinding part in cafe.Model.Parts)
            {
                if (!part.Emissive || part.Renderer == null) continue;
                if (part.Role == "stove_task_lens")
                    AddEmitter(new Emitter { Light = cafe.Lights[1], Renderer = part.Renderer,
                        Anchor = part.Renderer.transform,
                        LocalPosition = part.Renderer.transform.InverseTransformPoint(part.Renderer.bounds.center),
                        Radius = .23f, Strength = .7f }, false);
                if (part.Role != "practical_emission") continue;
                MountainRoadCafePlan plan = cafe.Plan;
                for (int edge = 0; edge < 3; edge++)
                {
                    Vector2 middle = Vector2.Lerp(plan.FootprintXZ[edge], plan.FootprintXZ[edge + 1], edge == 0 ? .68f : .5f);
                    Vector3 point = new Vector3(middle.x, plan.FloorY + 3.68f, middle.y);
                    AddEmitter(new Emitter { Light = cafe.Lights[0], Renderer = part.Renderer,
                        Anchor = part.Renderer.transform, LocalPosition = part.Renderer.transform.InverseTransformPoint(point),
                        Radius = .26f, Strength = .7f }, false);
                }
            }
        }

        private static bool IsExistingPractical(string name)
        {
            return name == CityEastWatch.LightName || name.StartsWith(CityNightAtmosphere.FixedLightPrefix, StringComparison.Ordinal) ||
                name.StartsWith("Bar Entrance Light ", StringComparison.Ordinal) ||
                name.StartsWith("Bus Headlight ", StringComparison.Ordinal) || name.StartsWith("Bus Cabin Light ", StringComparison.Ordinal) ||
                name.StartsWith("Delivery Truck Headlamp ", StringComparison.Ordinal) ||
                name.StartsWith("Cannery Ceiling Light ", StringComparison.Ordinal) || name == "Cannery Service Work Light" ||
                name.StartsWith("Port ", StringComparison.Ordinal) || name == "Ground Planting Light" ||
                name == "Cemetery Lamp Light" || name == "Porch Lamp Light" || name == "Hut Lamp Light" ||
                name == "Chess Lamp Light" || name == "Drying Yard Floodlight Light" ||
                name == "Home Yard Spotlight Light" || name == "Island Mast Floodlight Light" ||
                name == "Ferryman Car Floodlight Light" || name == CityArchShelterPresentation.FireLightObjectName;
        }

        private void AddEmitter(Emitter emitter, bool moving)
        {
            if (emitters.Count == MaximumEmitterCandidates) throw new InvalidOperationException("City emitter catalogue exceeds 8192.");
            int index = emitters.Count; emitters.Add(emitter);
            if (moving) { movingEmitters.Add(index); return; }
            Vector2Int cell = EmitterCell(emitter.Anchor.TransformPoint(emitter.LocalPosition));
            if (!emitterCells.TryGetValue(cell, out List<int> entries))
                emitterCells.Add(cell, entries = new List<int>());
            entries.Add(index);
        }

        private static Vector2Int EmitterCell(Vector3 point) =>
            new Vector2Int(Mathf.FloorToInt(point.x / EmitterCellSize), Mathf.FloorToInt(point.z / EmitterCellSize));

        private bool HasEmitterNear(Vector3 point)
        {
            Vector2Int cell = EmitterCell(point);
            for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++)
                if (emitterCells.TryGetValue(cell + new Vector2Int(x, z), out List<int> entries))
                    foreach (int index in entries)
                    {
                        Emitter emitter = emitters[index];
                        if ((emitter.Anchor.TransformPoint(emitter.LocalPosition) - point).sqrMagnitude < .09f) return true;
                    }
            return false;
        }

        public override bool IsForCamera(Camera camera) => initialized && isActiveAndEnabled && camera != null &&
            camera.cameraType == CameraType.Game && !camera.TryGetComponent(out ScenePresentationExclusion _) &&
            (Root != null ? Root.IsInitialized && Root.isActiveAndEnabled && !Root.IsDormant && camera == Root.Camera &&
                camera.gameObject.scene == Root.gameObject.scene && (districtActive == null || districtActive()) :
                camera == exteriorCamera && exteriorActive != null && exteriorActive());

        public override void PrepareForCamera(Camera camera)
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.Light);
#endif
            bool eligible = IsForCamera(camera);
            Reflection?.Prepare(camera, eligible && GraphicsEffectsSettings.CleanReflectionsEnabled);
            metal?.Prepare(eligible && GraphicsEffectsSettings.CleanDirectionalHighlightsEnabled);
            VolumeSourceCount = 0; halationSourceCount = 0;
            if (!eligible) { Shader.SetGlobalInt(BounceCountId, 0); return; }
            Matrix4x4 view = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (!view.Equals(volumeView))
            {
                volumeView = view;
                GeometryUtility.CalculateFrustumPlanes(view, frustum);
                volumeCandidateCount = -1;
            }
            if (GraphicsEffectsSettings.CleanHalationEnabled || IntoxicationRenderState.HangoverFor(camera).x > 0f)
                SelectHalos(camera);
            if (GraphicsEffectsSettings.CleanVolumeEnabled) SelectVolumes(camera);
            bool moved = (lastBounceCamera - camera.transform.position).sqrMagnitude > 2.25f;
            if ((!GameTimeScaleRuntime.IsPaused && Time.unscaledTime >= refreshAt) || moved ||
                appliedBounce != GraphicsEffectsSettings.CleanBounceEnabled || BounceSourceMoved()) RefreshBounce(camera);
            BindBounce();
        }

        private void SelectHalos(Camera camera)
        {
            Vector3 position = camera.transform.position;
            Vector2Int cell = EmitterCell(position);
            int radius = Mathf.Min(4, Mathf.CeilToInt(Mathf.Min(48f, camera.farClipPlane) / EmitterCellSize));
            for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                    if (emitterCells.TryGetValue(cell + new Vector2Int(x, z), out List<int> entries))
                        foreach (int index in entries) ConsiderHalo(emitters[index], camera, position);
            foreach (int index in movingEmitters) ConsiderHalo(emitters[index], camera, position);
        }

        private void ConsiderHalo(Emitter emitter, Camera camera, Vector3 cameraPosition)
        {
            if (emitter.Anchor == null || !emitter.Anchor.gameObject.activeInHierarchy ||
                emitter.Renderer != null && !emitter.Renderer.enabled ||
                emitter.Light != null && (!emitter.Light.isActiveAndEnabled || emitter.Light.intensity <= .001f)) return;
            Vector3 position = emitter.Anchor.TransformPoint(emitter.LocalPosition);
            float distance = (position - cameraPosition).sqrMagnitude;
            if (halationSourceCount == MaximumHalationSources && distance >= haloDistances[MaximumHalationSources - 1]) return;
            if (distance > 48f * 48f || !GeometryUtility.TestPlanesAABB(frustum, new Bounds(position, Vector3.one * emitter.Radius))) return;
            // Fade the screen-space glow before the spatial query drops this emitter.
            float fade = Mathf.InverseLerp(48f, 36f, Mathf.Sqrt(distance));
            float strength = emitter.Strength * Mathf.SmoothStep(0f, 1f, fade);
            if (emitter.Renderer != null)
            {
                properties.Clear(); emitter.Renderer.GetPropertyBlock(properties);
                Material material = emitter.Renderer.sharedMaterial;
                int colorId = emitter.Window ? EmissionColorId : BaseColorId;
                Color tint = properties.HasColor(colorId) ? properties.GetColor(colorId) :
                    material != null && material.HasProperty(colorId) ? material.GetColor(colorId) : Color.white;
                strength *= Mathf.Clamp01(Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b)));
            }
            else if (emitter.Light == null && Atmosphere != null)
                strength *= GameTimeDayNightRules.FixtureFactor(Atmosphere.NightFactor) * CityPowerGrid.At(position);
            int slot = HalationSourceCount;
            while (slot > 0 && distance < haloDistances[slot - 1]) slot--;
            if (slot >= MaximumHalationSources || strength <= .001f) return;
            for (int move = Mathf.Min(HalationSourceCount, MaximumHalationSources - 1); move > slot; move--)
            { halos[move] = halos[move - 1]; haloDistances[move] = haloDistances[move - 1]; }
            halos[slot] = new SceneHalationSource(position, emitter.Radius, strength); haloDistances[slot] = distance;
            halationSourceCount = Mathf.Min(HalationSourceCount + 1, MaximumHalationSources);
        }

        private void SelectVolumes(Camera camera)
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.Volume);
#endif
            int candidateCount = 0;
            Vector3 eye = camera.transform.position;
            if (volumeCandidateCount < 0)
            {
                int count = fixedPracticals.Collect(frustum, practicalIndices, livePracticalCount);
                volumeCandidateCount = livePracticalCount;
                for (int i = livePracticalCount; i < count; i++)
                {
                    int id = practicalIndices[i];
                    Practical fixedEntry = practicals[id];
                    if (AllowsVolume(fixedEntry) && GeometryUtility.TestPlanesAABB(frustum, fixedEntry.Bounds))
                        practicalIndices[volumeCandidateCount++] = id;
                }
            }
            for (int index = 0; index < volumeCandidateCount; index++)
            {
                Practical entry = practicals[practicalIndices[index]];
                if (!AllowsVolume(entry)) continue;
                Light light = entry.Light;
                if (!IsLit(light)) continue;
                Vector3 position = entry.FixedShape ? entry.ZonePosition : entry.Anchor.position;
                if (!position.Equals(entry.ZonePosition))
                {
                    entry.ZonePosition = position;
                    entry.Zone = ResolveSourceZone(entry.ZoneBinding, position, fixtureZones, layout);
                }
                // A 7 m reach plus a 4 m cone is a conservative box even
                // after rotation. Site-clipped and moving sources use their
                // own live bounds. Keep the exact frustum test and tie order.
                if (!entry.FixedShape)
                {
                    if (!entry.Moving && !entry.PortBound && !entry.CafeInterior && ReferenceEquals(entry.BusStop, null) &&
                        !GeometryUtility.TestPlanesAABB(frustum, new Bounds(position, Vector3.one * 22f))) continue;
                    ConfigureBounds(entry, position);
                    if (!GeometryUtility.TestPlanesAABB(frustum, entry.Bounds)) continue;
                }
                float distance = entry.Bounds.SqrDistance(eye) + (position - eye).sqrMagnitude * .08f;
                if (entry.Watch) distance *= .06f;
                if (entry.Entrance) distance *= .7f;
                int slot = candidateCount;
                while (slot > 0 && (distance < volumeDistances[slot - 1] ||
                    distance == volumeDistances[slot - 1] && entry.Order < selectedPracticals[slot - 1].Order)) slot--;
                if (slot >= selectedPracticals.Length) continue;
                for (int move = Mathf.Min(candidateCount, selectedPracticals.Length - 1); move > slot; move--)
                { selectedPracticals[move] = selectedPracticals[move - 1]; volumeDistances[move] = volumeDistances[move - 1]; }
                selectedPracticals[slot] = entry; volumeDistances[slot] = distance;
                candidateCount = Mathf.Min(candidateCount + 1, selectedPracticals.Length);
            }
            int valid = 0, entrances = 0;
            for (int i = 0; i < candidateCount && valid < MaximumVolumeSources; i++)
            {
                Practical entry = selectedPracticals[i];
                // Entrance air gets a modest priority, while other working
                // sources retain at least half of the unchanged shared budget.
                if (entry.Entrance && entrances >= MaximumVolumeSources / 2) continue;
                if (entry.Watch)
                {
                    // The moving cone has a depth-clipped volume and its own shadow map.
                    // A 70 m overlap query would include whole blocks of unrelated geometry.
                    selected[valid++] = new SceneLocalLightSource(entry.Light, entry.Bounds,
                        Vector4.zero, 1f, entry.Light.shadows != LightShadows.None,
                        entry.Planes, Array.Empty<Bounds>());
                    continue;
                }
                if (Time.unscaledTime >= entry.SupportAt ||
                    (entry.FixedShape ? entry.SupportVersion != CityStreetDetail.GeometryVersion :
                        !entry.SupportValid || (entry.SupportPosition - entry.Anchor.position).sqrMagnitude > .25f ||
                        Quaternion.Angle(entry.SupportRotation, entry.Anchor.rotation) > 3f)) ConfigureSupport(entry);
                if (!entry.SupportValid) continue;
                float gain = entry.BusStop != null ? .16f : entry.Entrance ? .25f : entry.CafeInterior ? .30f : entry.Zone == Zone.Industrial ? .18f : entry.Zone == Zone.Park ? .12f :
                    entry.Zone == Zone.ChurchCemetery ? .16f : entry.Zone == Zone.CoastPort ? .30f : .34f;
                if (!entry.CafeInterior && entry.BusStop == null)
                    gain *= Mathf.Lerp(.91f, 1.06f, CityWetSurfaceRegistry.CurrentWetness);
                selected[valid++] = new SceneLocalLightSource(entry.Light, entry.Bounds, Vector4.zero, gain,
                    entry.Light.type == LightType.Spot && entry.Light.shadows != LightShadows.None,
                    entry.Planes, entry.Blockers, entry.Shaft);
                if (entry.Entrance) entrances++;
            }
            VolumeSourceCount = valid;
        }

        private void ConfigureBounds(Practical entry, Vector3 position)
        {
            if (entry.CafeInterior) { entry.Bounds = cafeBounds; return; }
            Light light = entry.Light;
            LightType type = light.type;
            float range = light.range;
            float angle = type == LightType.Point ? 0f : light.spotAngle;
            Quaternion rotation = type == LightType.Spot ? entry.Anchor.rotation : Quaternion.identity;
            if (entry.Watch)
            {
                Vector3 axis = rotation * Vector3.forward;
                float radius = range * Mathf.Tan(.5f * angle * Mathf.Deg2Rad);
                Vector3 extents = new Vector3(Vector3.Cross(axis, Vector3.right).magnitude,
                    Vector3.Cross(axis, Vector3.up).magnitude, Vector3.Cross(axis, Vector3.forward).magnitude) * radius;
                entry.Bounds = new Bounds(position + axis * range, extents * 2f);
                entry.Bounds.Encapsulate(position);
                // Integrate the same ten samples over a tight, rotating pyramid.
                // The broad world-space box alone undersamples a diagonal shaft.
                Vector3 slope = axis * (radius / range);
                Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up;
                entry.Planes[0] = Clip(slope + right);
                entry.Planes[1] = Clip(slope - right);
                entry.Planes[2] = Clip(slope + up);
                entry.Planes[3] = Clip(slope - up);
                return;

                Vector4 Clip(Vector3 normal)
                {
                    normal.Normalize();
                    return new Vector4(normal.x, normal.y, normal.z, .16f - Vector3.Dot(normal, position));
                }
            }
            // Reuse only the shape. Occluders, light power and colour still
            // follow the original live support and rendering clocks.
            if (!entry.Moving && !entry.PortBound && ReferenceEquals(entry.BusStop, null))
            {
                if (entry.HasBounds && entry.BoundsPosition.Equals(position) &&
                    entry.BoundsRotation.Equals(rotation) && entry.BoundsType == type &&
                    entry.BoundsRange == range && entry.BoundsAngle == angle) return;
                entry.HasBounds = true;
                entry.BoundsPosition = position;
                entry.BoundsRotation = rotation;
                entry.BoundsType = type;
                entry.BoundsRange = range;
                entry.BoundsAngle = angle;
            }
            float reach = Mathf.Min(range, entry.Moving && !entry.FixtureBound ? 16f : 7f);
            if (entry.Entrance && type == LightType.Point)
            {
                // A doorway bulb has finite support above and beside its lens,
                // including a real balcony soffit. Existing structure/depth
                // clipping still owns occlusion; no scene fog is added.
                entry.Bounds = new Bounds(position, Vector3.one * (reach * 2f));
                return;
            }
            Vector3 end = type == LightType.Spot ? position + rotation * Vector3.forward * reach : position;
            entry.Bounds = new Bounds(position, Vector3.zero); entry.Bounds.Encapsulate(end);
            float width = type == LightType.Point ? Mathf.Min(3f, range * .5f) :
                Mathf.Min(4f, Mathf.Tan(Mathf.Min(75f, angle * .5f) * Mathf.Deg2Rad) * reach);
            entry.Bounds.Expand(new Vector3(width * 2f, 1f, width * 2f));
            Vector3 min = entry.Bounds.min, max = entry.Bounds.max;
            max.y = Mathf.Min(max.y, position.y + .4f);
            if (entry.BusStop != null)
            {
                // Strip and hooded apron heads emit below their diffuser. The
                // visual-only canopy must not acquire a volume above its roof.
                Bounds site = entry.BusStop.WorldBounds;
                min.x = Mathf.Max(min.x, site.min.x); max.x = Mathf.Min(max.x, site.max.x);
                min.z = Mathf.Max(min.z, site.min.z); max.z = Mathf.Min(max.z, site.max.z);
                max.y = Mathf.Min(max.y, position.y + .01f);
            }
            // The working harbour and its ship retain their own finite side of
            // the shore; source scattering cannot turn the boat approaches into a destination.
            if (entry.PortBound && Root?.World.PortPlan != null)
            {
                Rect site = Root.World.PortPlan.LandBounds;
                min.x = Mathf.Max(min.x, site.xMin); max.x = Mathf.Min(max.x, site.xMax);
                min.z = Mathf.Max(min.z, site.yMin); max.z = Mathf.Min(max.z, site.yMax);
            }
            if (max.x < min.x || max.z < min.z) max = min;
            entry.Bounds.SetMinMax(min, max);
        }

        private void ConfigureSupport(Practical entry)
        {
            entry.SupportAt = Time.unscaledTime + RefreshSeconds;
            entry.SupportVersion = CityStreetDetail.GeometryVersion;
            entry.SupportPosition = entry.Light.transform.position; entry.SupportRotation = entry.Light.transform.rotation;
            Array.Clear(entry.Planes, 0, entry.Planes.Length); Array.Clear(entry.Blockers, 0, entry.Blockers.Length);
            if (entry.CafeInterior)
            {
                MountainRoadCafePlan plan = cafe.Plan;
                for (int index = 0; index < plan.FootprintXZ.Count; index++)
                {
                    Vector2 a = plan.FootprintXZ[index], b = plan.FootprintXZ[(index + 1) % plan.FootprintXZ.Count];
                    Vector3 normal = new Vector3(-(b.y - a.y), 0f, b.x - a.x).normalized;
                    Vector3 edge = new Vector3(a.x, 0f, a.y);
                    if (Vector3.Dot(normal, plan.Center - edge) < 0f) normal = -normal;
                    entry.Planes[index] = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, edge));
                }
                Array.Copy(cafeStructure, entry.Blockers, cafeStructure.Length);
                entry.SupportValid = true;
                return;
            }
            if (Root == null) { ConfigureExteriorSupport(entry); return; }
            int count;
            while (true)
            {
                count = Physics.OverlapBoxNonAlloc(entry.Bounds.center, entry.Bounds.extents, overlaps,
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (count < overlaps.Length) break;
                if (overlaps.Length >= 1024) { entry.SupportValid = false; return; }
                Array.Resize(ref overlaps, overlaps.Length * 2);
            }
            int blockers = 0;
            for (int i = 0; i < count; i++)
            {
                Collider collider = overlaps[i]; overlaps[i] = null;
                if (collider == null || !structure.TryGetValue(collider, out var surface) ||
                    surface == StructuralSurface.Ground || !collider.enabled) continue;
                Bounds bounds = collider.bounds;
                if (bounds.size.y < .45f || bounds.max.y < entry.Bounds.min.y) continue;
                // Structural names are fixed at composition. Read each native
                // string only if the surface actually enters a local shaft.
                if (surface == StructuralSurface.Unclassified)
                {
                    string label = collider.name;
                    bool ground = label.Contains("Terrain") || label.Contains("Ground") || label.Contains("Road");
                    structure[collider] = ground ? StructuralSurface.Ground : StructuralSurface.Solid;
                    if (ground) continue;
                }
                if (bounds.Contains(entry.SupportPosition)) continue;
                // More structural solids than the shader can represent is a
                // closed support, never silently truncated light through walls.
                if (blockers == entry.Blockers.Length) { entry.SupportValid = false; return; }
                entry.Blockers[blockers++] = bounds;
            }
            // The imported roof is visual-only; the shared outdoor owner must
            // still stop light above the room without adding gameplay collision.
            if (cafe != null && entry.Bounds.Intersects(cafeStructure[cafeStructure.Length - 1]))
            {
                if (blockers == entry.Blockers.Length) { entry.SupportValid = false; return; }
                entry.Blockers[blockers] = cafeStructure[cafeStructure.Length - 1];
            }
            entry.SupportValid = true;
        }

        private bool BounceSourceMoved()
        {
            for (int i = 0; i < BounceRegionCount; i++)
                if (patches[i].Light == null || (!patches[i].Fixed &&
                    (patches[i].Light.transform.position - patches[i].SourcePosition).sqrMagnitude > .25f)) return true;
            return false;
        }

        private void RefreshBounce(Camera camera)
        {
            refreshAt = Time.unscaledTime + RefreshSeconds; lastBounceCamera = camera.transform.position;
            appliedBounce = GraphicsEffectsSettings.CleanBounceEnabled; BounceRegionCount = 0;
            if (!appliedBounce) return;
            int count = 0;
            int nearby = fixedPracticals.Collect(lastBounceCamera, 30f, bounceIndices, livePracticalCount);
            for (int index = 0; index < nearby; index++)
            {
                Practical entry = practicals[bounceIndices[index]];
                if (!entry.AllowBounce) continue;
                Vector3 position;
                if (entry.FixtureBound && !entry.Moving) position = entry.ZonePosition;
                else if (entry.Anchor != null) position = entry.Anchor.position;
                else continue;
                float distance = (position - lastBounceCamera).sqrMagnitude;
                if (distance > 30f * 30f || !IsLit(entry.Light)) continue;
                int slot = count;
                while (slot > 0 && (distance < bounceDistances[slot - 1] ||
                    distance == bounceDistances[slot - 1] && entry.Order < bounceCandidates[slot - 1].Order)) slot--;
                if (slot == bounceCandidates.Length) continue;
                for (int move = Mathf.Min(count, bounceCandidates.Length - 1); move > slot; move--)
                { bounceCandidates[move] = bounceCandidates[move - 1]; bounceDistances[move] = bounceDistances[move - 1]; }
                bounceCandidates[slot] = entry; bounceDistances[slot] = distance;
                count = Mathf.Min(count + 1, bounceCandidates.Length);
            }
            for (int i = 0; i < count && BounceRegionCount < MaximumBounceRegions; i++) TryAddPatch(bounceCandidates[i]);
        }

        private void TryAddPatch(Practical entry)
        {
            if (Root == null) { TryAddExteriorPatch(entry); return; }
            Light light = entry.Light; Vector3 position = light.transform.position;
            Vector3 direction = light.type == LightType.Spot && light.transform.forward.y < -.12f ? light.transform.forward : Vector3.down;
            Vector3 origin = position + direction * .1f;
            float rayLength = Mathf.Min(light.range, 15f);
            if (entry.CafeInterior)
            {
                Vector3 aim = position;
                if (direction.y < -.15f) aim += direction * ((cafe.Plan.FloorY - aim.y) / direction.y);
                aim.y = cafe.Plan.FloorY;
                if (!cafe.Plan.ContainsInterior(aim, .4f)) aim = new Vector3(position.x, cafe.Plan.FloorY, position.z);
                origin = aim + Vector3.up * .6f; direction = Vector3.down; rayLength = 1.2f;
            }
            if (!Physics.Raycast(origin, direction, out RaycastHit hit, rayLength,
                    ~0, QueryTriggerInteraction.Ignore) || !structure.ContainsKey(hit.collider) || hit.normal.y < .85f) return;
            if (entry.CafeInterior && Mathf.Abs(hit.point.y - cafe.Plan.FloorY) > .20f) return;
            Vector3 center = hit.point + hit.normal * .035f;
            if (!SourceReaches(light, center)) return;
            float radius = entry.Zone == Zone.Park || entry.Zone == Zone.ChurchCemetery ? .55f : 1.1f;
            for (int pass = 0; pass < 3; pass++)
            {
                bool continuous = true;
                for (int side = 0; side < 4; side++)
                {
                    Vector3 offset = new Vector3((side & 1) == 0 ? -radius : radius, 0f, (side & 2) == 0 ? -radius : radius);
                    if (!Physics.Raycast(center + offset + Vector3.up * .3f, Vector3.down, out RaycastHit corner, .6f,
                            ~0, QueryTriggerInteraction.Ignore) || !structure.ContainsKey(corner.collider) || corner.normal.y < .85f ||
                        Mathf.Abs(corner.point.y - hit.point.y) > .15f) continuous = false;
                }
                if (continuous) break;
                radius *= .6f; if (pass == 2) return;
            }
            bool paving = !entry.CafeInterior && (entry.Zone == Zone.Residential ||
                entry.Zone == Zone.Industrial || entry.Zone == Zone.OldTown || entry.Zone == Zone.Nightlife);
            float receiverReach = radius * (paving ? 2.55f : 2.1f);
            Bounds bounds = new Bounds(center + Vector3.up * .85f, new Vector3(receiverReach * 2f, 1.8f, receiverReach * 2f));
            for (int side = 0; side < 4; side++)
            {
                Vector3 along = side == 0 ? Vector3.right : side == 1 ? Vector3.left : side == 2 ? Vector3.forward : Vector3.back;
                if (!Physics.Raycast(center + Vector3.up * .20f, along, out RaycastHit wall, receiverReach,
                        ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3 min = bounds.min, max = bounds.max;
                // The first visible face is a receiver; include its rasterized
                // surface while stopping transport immediately inside the solid.
                if (side == 0) max.x = Mathf.Min(max.x, wall.point.x + .01f);
                else if (side == 1) min.x = Mathf.Max(min.x, wall.point.x - .01f);
                else if (side == 2) max.z = Mathf.Min(max.z, wall.point.z + .01f);
                else min.z = Mathf.Max(min.z, wall.point.z - .01f);
                if (max.x <= min.x || max.z <= min.z) return;
                bounds.SetMinMax(min, max);
            }
            Color tint = ReadBounceTint(hit);
            int index = BounceRegionCount++;
            patches[index] = new Patch { Light = light, ExteriorPaving = paving, Center = center, Normal = hit.normal, Bounds = bounds,
                Radius = radius, SourcePosition = position, Albedo = tint.linear, Visibility = 1f,
                Fixed = entry.FixedShape, Transfer = entry.FixedShape ? Patch.Diffuse(hit.normal, center - position) : 0f };
            centers[index] = new Vector4(center.x, center.y, center.z, receiverReach);
            minima[index] = bounds.min; maxima[index] = bounds.max; normals[index] = hit.normal;
        }

        private Color ReadBounceTint(RaycastHit hit)
        {
            Color tint = new Color(.23f, .245f, .225f);
            Renderer floor = hit.collider.GetComponent<Renderer>();
            if (floor == null) return tint;
            int slot = 0;
            if (hit.triangleIndex >= 0 && hit.collider is MeshCollider collision && collision.sharedMesh != null)
            {
                Mesh mesh = collision.sharedMesh;
                int triangle = hit.triangleIndex;
                // MeshCollider triangle indices address the original mesh's
                // ordered submeshes. Descriptor metadata needs no readable vertices.
                for (int index = 0; index < mesh.subMeshCount; index++)
                {
                    int count = mesh.GetSubMesh(index).indexCount / 3;
                    if (triangle < count) { slot = index; break; }
                    triangle -= count;
                }
            }
            floor.GetSharedMaterials(bounceMaterials);
            Material material = bounceMaterials.Count > 0 ? bounceMaterials[Mathf.Min(slot, bounceMaterials.Count - 1)] : null;
            properties.Clear(); floor.GetPropertyBlock(properties, slot);
            if (properties.isEmpty) floor.GetPropertyBlock(properties);
            if (properties.HasColor(BaseColorId)) tint = properties.GetColor(BaseColorId);
            else if (material != null && material.HasProperty(BaseColorId)) tint = material.GetColor(BaseColorId);
            return tint;
        }

        private void BindBounce()
        {
            for (int i = 0; i < BounceRegionCount; i++)
            {
                Patch patch = patches[i]; Light light = patch.Light;
                // Keep the live occlusion refresh, but evaluate the geometric
                // transfer once per patch for a fixed fixture. Flicker, power,
                // colour and the wet-surface gain are still sampled every draw.
                float energy = 0f;
                if (appliedBounce && IsLit(light))
                {
                    float transfer = patch.Fixed ? patch.Transfer : Patch.Diffuse(patch.Normal, patch.Center - light.transform.position);
                    energy = Mathf.Min(.11f, light.intensity * .16f * transfer) * patch.Visibility;
                }
                // Scatter the existing pool upwards. Only a real horizontal hit is eligible.
                if (patch.ExteriorPaving) energy = Mathf.Min(.11f, energy *
                    Mathf.Lerp(1.12f, 1.48f, CityWetSurfaceRegistry.CurrentWetness));
                Color color = light != null ? light.color.linear * patch.Albedo * energy : Color.black;
                colors[i] = new Vector4(color.r, color.g, color.b, 0f);
            }
            Shader.SetGlobalInt(BounceCountId, BounceRegionCount);
            Shader.SetGlobalVectorArray(BounceCentersId, centers); Shader.SetGlobalVectorArray(BounceColorsId, colors);
            Shader.SetGlobalVectorArray(BounceMinId, minima); Shader.SetGlobalVectorArray(BounceMaxId, maxima);
            Shader.SetGlobalVectorArray(BounceNormalsId, normals);
        }

        private Zone ResolveZone(Practical practical) => ResolveSourceZone(practical.ZoneBinding,
            practical.Light.transform.position, fixtureZones, layout);

        internal static Zone ResolveSourceZone(in SourceZoneBinding binding, Vector3 position,
            IReadOnlyDictionary<Vector3, Zone> fixtureZones, CityLayout layout)
        {
            if (binding.FixedZone.HasValue) return binding.FixedZone.Value;
            if (binding.FixtureBound && fixtureZones.TryGetValue(position, out Zone zone)) return zone;
            return ResolveDistrict(layout, position);
        }

        private Zone ResolveDistrict(Vector3 position) => ResolveDistrict(layout, position);

        private static Zone ResolveDistrict(CityLayout layout, Vector3 position)
        {
            if (layout == null) return Zone.Residential;
            Vector2Int cell = Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(position));
            for (int index = 0; index < layout.Districts.Count; index++)
            {
                CityDistrictDescriptor district = layout.Districts[index];
                if (!district.ContainsCell(cell)) continue;
                switch (district.Kind)
                {
                    case CityDistrictKind.OldTown: return Zone.OldTown;
                    case CityDistrictKind.Nightlife: return Zone.Nightlife;
                    case CityDistrictKind.Industrial: return Zone.Industrial;
                    case CityDistrictKind.CentralPark: return Zone.Park;
                    default: return Zone.Residential;
                }
            }
            var xz = new Vector2(position.x, position.z);
            var slopes = CityHillsideStreetPlan.ForLayout(layout).Routes;
            for (int i = 0; i < slopes.Count; i++)
                if (CityHillsideNeighborhoodPlan.TerrainBounds(slopes[i]).Contains(xz)) return Zone.Residential;
            return CityHillsideQuarterPlan.ForLayout(layout).TerrainBounds.Contains(xz) ? Zone.Residential : Zone.Fringe;
        }

        private static bool IsLit(Light light) => light != null && light.isActiveAndEnabled && light.intensity > .001f;
        private static bool SourceReaches(Light light, Vector3 point)
        {
            if (!IsLit(light)) return false;
            Vector3 delta = point - light.transform.position;
            if (delta.sqrMagnitude < .01f || delta.sqrMagnitude >= light.range * light.range ||
                light.type == LightType.Spot && Vector3.Dot(delta.normalized, light.transform.forward) <
                Mathf.Cos(light.spotAngle * .5f * Mathf.Deg2Rad)) return false;
            return !Physics.Raycast(light.transform.position + delta.normalized * .08f, delta.normalized,
                delta.magnitude - .12f, ~0, QueryTriggerInteraction.Ignore);
        }

        public override bool TryGetHalationSource(int index, out SceneHalationSource source)
        {
            source = index >= 0 && index < HalationSourceCount ? halos[index] : default;
            return index >= 0 && index < HalationSourceCount;
        }
        public bool TryGetPractical(int index, out Light light)
        {
            light = index >= 0 && index < practicals.Count ? practicals[index].Light : null; return light != null;
        }
        public bool IsVolumeAllowed(Light light)
        {
            foreach (Practical entry in practicals) if (entry.Light == light) return AllowsVolume(entry);
            return false;
        }

        private bool AllowsVolume(Practical entry) => entry.AllowVolume && !entry.SurfaceOnly;
        public Zone GetSourceZone(Light light)
        {
            if (light == null) return Zone.Residential;
            foreach (Practical practical in practicals)
                if (practical.Light == light) return ResolveZone(practical);
            return ResolveSourceZone(new SourceZoneBinding(light.name), light.transform.position, fixtureZones, layout);
        }
        public bool TryGetVolumeSource(int index, out SceneLocalLightSource source)
        {
            source = index >= 0 && index < VolumeSourceCount ? selected[index] : default;
            return index >= 0 && index < VolumeSourceCount;
        }
        public bool TryGetBounceRegion(int index, out BounceRegionInfo info)
        {
            info = index >= 0 && index < BounceRegionCount ? new BounceRegionInfo(patches[index], colors[index]) : default;
            return index >= 0 && index < BounceRegionCount;
        }
        public bool IsInsideVolumeSupport(int index, Vector3 point)
        {
            if (!TryGetVolumeSource(index, out SceneLocalLightSource source) || !source.Bounds.Contains(point) ||
                !SourceConeContains(source.Light, point)) return false;
            foreach (Vector4 plane in source.ClipPlanes)
                if (Vector3.Dot(new Vector3(plane.x, plane.y, plane.z), point) + plane.w < -.0001f) return false;
            Vector3 delta = point - source.Light.transform.position; Ray ray = new Ray(source.Light.transform.position, delta.normalized);
            foreach (Bounds bounds in source.Blockers)
                if (bounds.size.sqrMagnitude > .0001f && bounds.IntersectRay(ray, out float enter) && enter < delta.magnitude - .025f) return false;
            return true;
        }
        private static bool SourceConeContains(Light light, Vector3 point)
        {
            Vector3 delta = point - light.transform.position;
            return delta.sqrMagnitude <= light.range * light.range && (light.type != LightType.Spot ||
                Vector3.Dot(delta.normalized, light.transform.forward) >= Mathf.Cos(light.spotAngle * .5f * Mathf.Deg2Rad));
        }

        protected override void OnEnable()
        {
            base.OnEnable(); if (!initialized) return;
            if (Reflection != null) Reflection.enabled = true; refreshAt = 0f;
            if (WindowLights != null) WindowLights.enabled = true;
        }
        protected override void OnDisable()
        {
            halationSourceCount = 0; VolumeSourceCount = 0; BounceRegionCount = 0;
            if (Reflection != null) Reflection.enabled = false;
            if (WindowLights != null) WindowLights.enabled = false;
            metal?.Restore(); base.OnDisable();
        }
        private void OnDestroy() { metal?.Dispose(); metal = null; }
    }
}
