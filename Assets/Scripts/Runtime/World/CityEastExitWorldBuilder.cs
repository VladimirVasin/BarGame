using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    public sealed class CityEastExitWorldResult
    {
        internal CityEastExitWorldResult(GameObject root, CityFringePracticalAnchor practical, Collider rainShelter)
        { Root = root; Practical = practical; RainShelter = rainShelter; }
        public GameObject Root { get; }
        public CityFringePracticalAnchor Practical { get; }
        public Collider RainShelter { get; }
    }

    /// <summary>Imported passive geometry; the plan owns all placement and collision.</summary>
    public static class CityEastExitWorldBuilder
    {
        private static Material checkpointFinish;
        public const string ResourcePath = "City/EastExit/CityEastExit3D";
        public const string RootName = "Eastern Mainland Exit";
        public const string CanopyLightName = "Checkpoint Canopy Work Light";
        public const string ServiceLightName = "Checkpoint Service Shed Light";
        public const float CanopyNightIntensity = 17f;
        public const float ServiceNightIntensity = 10.5f;

        public static CityEastExitWorldResult Build(Transform parent, CityEastExitPlan plan,
            CityFringeYardPlan fringePlan)
        {
            CityEastExitWorldResult result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, fringePlan, value => result = value));
            return result;
        }

        internal static IEnumerator BuildSteps(Transform parent, CityEastExitPlan plan,
            CityFringeYardPlan fringePlan, Action<CityEastExitWorldResult> completed)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!plan.IsEnabled)
            {
                completed(null);
                yield break;
            }
            if (fringePlan == null) throw new ArgumentNullException(nameof(fringePlan));
            GameObject asset = Resources.Load<GameObject>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing authored eastern exit kit: " + ResourcePath);
            var templates = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform candidate in asset.GetComponentsInChildren<Transform>(true))
                if (!templates.ContainsKey(candidate.name)) templates.Add(candidate.name, candidate);
            CityEastExitDressingWorldBuilder.AddTemplates(templates);
            CityEastExitDressingPlan dressing = CityEastExitDressingPlan.Create(plan);
            Transform root = new GameObject(RootName).transform;
            root.SetParent(parent, false);
            yield return new CompositionStep("east_exit_plan", .391f);

            var stops = new List<float> { plan.ApproachStart.x,
                plan.ApproachStart.x + CityEastExitPlan.StreetGradeBlendLength,
                plan.CheckpointPosition.x - CityEastExitPlan.CheckpointApronLength,
                plan.CheckpointPosition.x, plan.RoadEnd.x + plan.RoadProfile.FlatEndX, plan.RealRoadEnd.x };
            int ordinal = 0;
            for (int s = 1; s < stops.Count; s++)
            {
                float first = stops[s - 1], last = stops[s];
                int count = Mathf.CeilToInt((last - first) / 4f);
                for (int i = 0; i < count; i++)
                {
                    float ax = Mathf.Lerp(first, last, i / (float)count);
                    float bx = Mathf.Lerp(first, last, (i + 1f) / count);
                    Vector3 a = plan.SampleRoadCenter(ax) - Vector3.up * CityEastExitPlan.RoadSurfaceLift;
                    Vector3 b = plan.SampleRoadCenter(bx) - Vector3.up * CityEastExitPlan.RoadSurfaceLift;
                    Transform road = Place(templates, root, "Road", "Road " + ordinal++, (a + b) * .5f,
                        Quaternion.identity, new Vector3((bx - ax) / 10f, 1f, 1f));
                    FitRoad(road, plan);
                    FootstepGround.Stamp(road.gameObject, FootstepGroundKind.Concrete);
                    if (ordinal % 12 == 0)
                        yield return new CompositionStep("east_exit_road", .392f);
                }
            }
            // One cooked mesh welds the shared slab edges. Separate collider
            // cooks can reject a ray exactly on the boundary of both slabs.
            var roadCollision = new List<CombineInstance>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.name.EndsWith("_Asphalt", StringComparison.Ordinal) ||
                    filter.name.EndsWith("_Ground", StringComparison.Ordinal))
                    roadCollision.Add(new CombineInstance { mesh = filter.sharedMesh,
                        transform = root.worldToLocalMatrix * filter.transform.localToWorldMatrix });
            var collisionMesh = new Mesh { name = "Continuous East Road Collision" };
            collisionMesh.CombineMeshes(roadCollision.ToArray(), true, true);
            Transform collisionRoot = new GameObject("EEX_Road_Collision").transform;
            collisionRoot.SetParent(root, false);
            collisionRoot.gameObject.AddComponent<MeshCollider>().sharedMesh = collisionMesh;
            collisionRoot.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(collisionMesh);
            FootstepGround.Stamp(collisionRoot.gameObject, FootstepGroundKind.Concrete);
            yield return new CompositionStep("east_exit_collision", .393f);
            Transform booth = Place(templates, root, "Booth", "Civilian Booth", plan.BoothPosition, Quaternion.identity, Vector3.one);
            AddBox(booth, new Vector3(0f, 1.795f, 0f), new Vector3(3f, 3.59f, 3.4f));
            Transform barrier = Place(templates, root, "Barrier", "Closed Road Barrier",
                plan.CheckpointPosition - Vector3.up * CityEastExitPlan.RoadSurfaceLift, Quaternion.identity, Vector3.one);
            AddBox(barrier, new Vector3(0f, .65f, 0f), new Vector3(.42f, 1.30f, 6f));
            Vector3 gatePosition = plan.CheckpointPosition + Vector3.back * 3.7f;
            gatePosition.y = plan.SampleGroundTop(new Vector2(gatePosition.x, gatePosition.z));
            Transform gate = Place(templates, root, "Gate", "Closed Pedestrian Gate", gatePosition,
                Quaternion.identity, Vector3.one);
            AddBox(gate, new Vector3(0f, .9275f, 0f), new Vector3(.20f, 1.855f, 1.4f));
            var apron = Place(templates, root, "Apron", "Worn stop line",
                plan.CheckpointPosition - Vector3.up * CityEastExitPlan.RoadSurfaceLift,
                Quaternion.identity, Vector3.one);
            foreach (var renderer in apron.GetComponentsInChildren<Renderer>())
                CityGroundSurfaceSystem.Register(renderer, 100, paint: true);
            var portal = Place(templates, root, "Portal", "Mainland Canopy",
                plan.CheckpointPosition - Vector3.up * CityEastExitPlan.RoadSurfaceLift,
                Quaternion.identity, Vector3.one);
            foreach (float z in new[] { -4.81f, 3.41f })
                AddBox(portal, new Vector3(.48f,2.04f,z), new Vector3(.80f,4.60f,.82f));
            AddBox(portal, new Vector3(1.81f,4.62f,-.7f), new Vector3(3.42f,.34f,10.13f));
            foreach (var step in BuildWall(root, templates, plan, dressing)) yield return step;
            float drainX = plan.YardBounds.xMin + 10.5f;
            Transform crossingDrain = Place(templates, root, "DrainCover", "Road Drain Crossing",
                new Vector3(drainX, plan.SampleRoadTop(drainX) + .015f, plan.CheckpointPosition.z),
                Quaternion.identity, Vector3.one);
            for (float z = -3.4f; z <= 3.4f; z += 1.7f)
                CityRainRunoffSite.AddInlet(crossingDrain, crossingDrain.TransformPoint(new Vector3(0f, .042f, z)),
                    crossingDrain.right, .78f, .46f);

            yield return new CompositionStep("east_exit_checkpoint", .394f);
            Collider rainShelter = null;
            foreach (var step in CityEastExitDressingWorldBuilder.BuildSteps(root, plan, dressing, templates,
                         shelter => rainShelter = shelter))
                yield return step;
            BuildRoadBed(root, plan);
            BuildNearDistrict(root, templates, plan, fringePlan);
            BuildSiteLights(root, dressing, fringePlan, templates);
            Transform lamp = Place(templates, root, "Lamp", "Checkpoint Practical", plan.LampPosition,
                Quaternion.identity, Vector3.one);
            Transform lightAnchor = null, roadAim = null;
            foreach (Transform part in lamp.GetComponentsInChildren<Transform>(true))
            {
                if (part.name == "LightAnchor") lightAnchor = part;
                if (part.name == "RoadAim") roadAim = part;
            }
            if (lightAnchor == null || roadAim == null) throw new InvalidOperationException("Checkpoint road optic lacks its lens or aim.");
            lightAnchor.rotation = Quaternion.LookRotation(roadAim.position - lightAnchor.position, Vector3.up);
            // Dressing embeds gravel into these meshes after their road
            // profile has been fitted. Snapshot their final material regions.
            yield return new CompositionStep("east_exit_lights", .398f);
            int registered = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.name.StartsWith("EEX_Road_", StringComparison.Ordinal)) continue;
                bool paint = renderer.name.EndsWith("_Paint", StringComparison.Ordinal);
                FootstepGround.Stamp(renderer, renderer.name.EndsWith("_Ground", StringComparison.Ordinal)
                    ? FootstepGroundKind.Soil : FootstepGroundKind.Concrete);
                CityGroundSurfaceSystem.Register(renderer, paint ? 100 : 20, paint: paint);
                if (++registered % 24 == 0)
                    yield return new CompositionStep("east_exit_materials", .398f);
            }
            CityGroundSurfaceSystem.ReplaceCollider(collisionRoot.GetComponent<MeshCollider>());
            // This is the fifth eligible location for the existing last
            // street Spot; it never creates another realtime Light.
            completed(new CityEastExitWorldResult(root.gameObject,
                new CityFringePracticalAnchor(CityFringeYardKind.EastUtilityEdge, lightAnchor), rainShelter));
        }

        // Beyond the closed boom the yard skin ends on rectangular excavations.
        // The imported road has a curved edge and its decorative continuation
        // has no collision. Carry one buried course of soil across both joins.
        private static void BuildRoadBed(Transform root, CityEastExitPlan site)
        {
            const CityFringeYardSurfaceKind finish = CityFringeYardSurfaceKind.ForefieldGround;
            float tile = CityFringeYardSurfaceAppearance.GetRecipe(finish).MetersPerTile;
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            var cuts = site.RoadGroundCuts;
            for (int i = 1; i < cuts.Count; i++)
            {
                Rect cut = cuts[i];
                int segments = Mathf.CeilToInt(cut.width / .5f);
                for (int n = i == 1 ? 0 : 1; n <= segments; n++)
                {
                    float x = Mathf.Lerp(cut.xMin, cut.xMax, n / (float)segments);
                    float south = cut.yMin, north = cut.yMax;
                    // At a step, share the wider edge of the adjacent excavations.
                    if (n == segments && i + 1 < cuts.Count)
                    {
                        south = Mathf.Min(south, cuts[i + 1].yMin);
                        north = Mathf.Max(north, cuts[i + 1].yMax);
                    }
                    // A flat underside still exposes the step at grazing
                    // angles. Fold both edges up to the sampled bank and bury
                    // the outside lip in the neighbouring textured terrain.
                    Vector3 road = site.SampleRoadCenter(x);
                    float width = site.SampleRoadGroundHalfWidth(x);
                    float bedTop = road.y - site.RoadProfile.OuterShoulderOffset - .035f;
                    float low = site.SampleGroundTop(new Vector2(x, south));
                    float high = site.SampleGroundTop(new Vector2(x, north));
                    int first = points.Count;
                    Add(south - .19f, low - .08f);
                    Add(south, low + .017f);
                    Add(Mathf.Max(south + .12f, road.z - width + .24f), bedTop);
                    Add(Mathf.Min(north - .12f, road.z + width - .24f), bedTop);
                    Add(north, high + .017f);
                    Add(north + .19f, high - .08f);
                    int stride = points.Count - first;
                    if (first == 0) continue;
                    for (int b = first; b < points.Count - 1; b++)
                    {
                        int a = b - stride;
                        faces.Add(a); faces.Add(a + 1); faces.Add(b);
                        faces.Add(b); faces.Add(a + 1); faces.Add(b + 1);
                    }
                    void Add(float z, float y)
                    {
                        points.Add(root.InverseTransformPoint(new Vector3(x, y, z)));
                        uv.Add(new Vector2(x, z) / tile);
                    }
                }
            }
            var bed = new GameObject("Mainland Road Bed");
            bed.transform.SetParent(root, false);
            var mesh = new Mesh { name = "Eastern graded shoulder infill" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            bed.AddComponent<MeshFilter>().sharedMesh = mesh;
            bed.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            var surface = bed.AddComponent<MeshRenderer>();
            surface.shadowCastingMode = ShadowCastingMode.Off;
            CityFringeYardSurfaceAppearance.ApplyCombined(surface, finish, CityExteriorAppearance.YardGround);
        }

        private static void BuildNearDistrict(Transform root, Dictionary<string, Transform> templates,
            CityEastExitPlan site, CityFringeYardPlan yards)
        {
            // Both wings are entirely behind the stop line. Keep a clear view
            // down the curve, with the physical yard between them and the post.
            Build("OldWorks", Foot(24f, 7.4f), Quaternion.identity);
            Build("Annex", Foot(40f, -.35f), Quaternion.identity);
            Build("Arcade", Foot(17.8f, -7.65f), Quaternion.identity);
            foreach (var yard in yards.Yards)
            {
                if (yard.Kind != CityFringeYardKind.EastUtilityEdge) continue;
                foreach (var shed in yard.Parts)
                {
                    if (shed.StableId != "yard-east-utility-shed-00") continue;
                    Build("Outbuilding", ShedOrigin(shed), shed.Rotation);
                    return;
                }
            }

            Vector3 Foot(float forward, float across)
            {
                Vector3 p = site.CheckpointPosition + new Vector3(forward, 0f, across);
                p.y = site.SampleGroundTop(new Vector2(p.x, p.z));
                return p;
            }

            void Build(string assembly, Vector3 origin, Quaternion facing)
            {
                var parts = new List<RuntimeMeshPlacement>();
                foreach (var filter in templates[assembly].GetComponentsInChildren<MeshFilter>(true))
                {
                    var basis = filter.transform;
                    parts.Add(new RuntimeMeshPlacement(filter.sharedMesh, origin,
                        facing * basis.rotation, basis.lossyScale));
                }
                var batch = RuntimePrimitiveFactory.CreateCombinedMeshes("Mainland " + assembly, root, parts, Color.white);
                Renderer surface = batch.GetComponent<Renderer>();
                surface.sharedMaterial = checkpointFinish;
                surface.shadowCastingMode = ShadowCastingMode.On;
                surface.receiveShadows = true;
                CityWetSurfaceRegistry.Register(surface, CityWetSurfaceKind.Sidewalk, Color.white);
            }
        }

        private static Vector3 ShedOrigin(CityFringeYardPartDescriptor shed) =>
            shed.Center + Vector3.up * (-shed.Size.y * .5f + .16f);

        private static void BuildSiteLights(Transform root, CityEastExitDressingPlan dressing,
            CityFringeYardPlan fringePlan, IDictionary<string, Transform> templates)
        {
            bool canopyFound = false, shedFound = false;
            foreach (CityEastExitDressingPart part in dressing.Parts)
            {
                if (part.Id != "Booth Shelter") continue;
                // Wash the door from the front lip of the sloping canopy. The leaf centre
                // lines up with the lens; the upper panel sits in the broad feather, while
                // the more distant kick plate and threshold receive the core of the beam.
                Transform fixture = Place(templates, root, "CanopyLamp", "Checkpoint Canopy Fixture",
                    part.Position + part.Rotation * new Vector3(.48f, 2.39f, -1.41f), part.Rotation, Vector3.one);
                AddSiteLight(fixture, CanopyLightName, part.Rotation * new Vector3(0, -1f, 1f),
                    CanopyNightIntensity, 6.4f, 152f, 32f);
                canopyFound = true;
                break;
            }
            foreach (CityFringeYardDescriptor yard in fringePlan.Yards)
            {
                if (yard.Kind != CityFringeYardKind.EastUtilityEdge) continue;
                foreach (CityFringeYardPartDescriptor shed in yard.Parts)
                {
                    if (shed.StableId != "yard-east-utility-shed-00") continue;
                    // The shed shell has its own terrain embed. Its imported
                    // root, rather than an independent ground sample, owns
                    // the height of this ordinary door fixture.
                    Vector3 modelRoot = ShedOrigin(shed);
                    Transform fixture = Place(templates, root, "ServiceWallLamp", "Checkpoint Service Shed Fixture",
                        modelRoot + shed.Rotation * new Vector3(-shed.Size.x * .5f - .005f, 2.55f, 0f),
                        shed.Rotation * Quaternion.Euler(0f, 90f, 0f), Vector3.one);
                    AddSiteLight(fixture, ServiceLightName, shed.Rotation * new Vector3(-.65f, -1f, 0f),
                        ServiceNightIntensity, 6.5f, 105f, 65f);
                    shedFound = true;
                    break;
                }
            }
            if (!canopyFound || !shedFound)
                throw new InvalidOperationException("Checkpoint local lamps require their existing canopy and first service shed.");
        }

        private static void AddSiteLight(Transform fixture, string name, Vector3 direction,
            float intensity, float range, float angle, float innerAngle)
        {
            Transform anchor = null;
            foreach (Transform candidate in fixture.GetComponentsInChildren<Transform>(true))
                if (candidate.name.EndsWith("LightAnchor", StringComparison.Ordinal)) { anchor = candidate; break; }
            if (anchor == null) throw new InvalidOperationException(name + " lacks its authored lens anchor.");
            // Preserve the imported anchor's world metres. The emitter itself
            // stays outside the FBX unit-scaled hierarchy so its halo does too.
            Transform emitter = new GameObject(name).transform;
            emitter.SetParent(fixture, false);
            emitter.position = anchor.position;
            emitter.rotation = Quaternion.LookRotation(direction, Vector3.forward);
            Light light = emitter.gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, .72f, .42f);
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = innerAngle;
            light.shadows = LightShadows.Hard;
            light.shadowStrength = .78f;
            light.shadowBias = .015f;
            light.shadowNormalBias = .06f;
            light.renderMode = LightRenderMode.ForcePixel;
#if UNITY_EDITOR
            light.lightmapBakeType = LightmapBakeType.Realtime;
#endif
            CityLightHalo halo = CityLightHalo.CreateAlwaysBurning(emitter, Vector3.zero,
                .16f, .52f, new Color(1f, .72f, .42f, .12f), new Color(.8f, .51f, .3f, .035f));
            // These two accepted fixed site lamps follow the shared day floor
            // and scene lifetime; the original twelve-slot pool is unchanged.
            CityNightSiteLightRegistry.Register(light, intensity, halo);
        }

        private static void FitRoad(Transform road, CityEastExitPlan plan)
        {
            // Deform the imported slab onto the same grade used by terrain
            // and landings. Tilting one box cannot match the crossfall at a
            // T-junction, and overlapping the city slab hides the seam badly.
            foreach (MeshFilter filter in road.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = Object.Instantiate(filter.sharedMesh);
                mesh.name = "Fitted " + filter.sharedMesh.name;
                Vector3[] vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 world = filter.transform.TransformPoint(vertices[i]);
                    // Consecutive slabs share a full top edge. Keeping the
                    // kit's end chamfers leaves a narrow V-shaped hole at
                    // every join once the duplicate terrain is removed.
                    Vector3 local = road.InverseTransformPoint(world);
                    if (Mathf.Abs(local.x) > 4.98f)
                    {
                        local.x = Mathf.Sign(local.x) * 5f;
                        world = road.TransformPoint(local);
                    }
                    float offset = world.y - road.position.y;
                    float across = world.z - road.position.z;
                    bool ground = filter.name.EndsWith("_Ground", StringComparison.Ordinal);
                    if (ground)
                        across *= plan.SampleRoadGroundHalfWidth(world.x) / 4f;
                    world.z = plan.SampleRoadCenter(world.x).z + across;
                    world.y = (ground ? plan.SampleRoadGroundTop(world.x, world.z) :
                        plan.SampleRoadTop(world.x, world.z) - CityEastExitPlan.RoadSurfaceLift) + offset;
                    vertices[i] = filter.transform.InverseTransformPoint(world);
                }
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                mesh.RecalculateNormals();
                filter.sharedMesh = mesh;
                filter.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            }
        }

        // Retain the imported basis, UVs and tangents. One surface and one
        // culling bound per short run instead of a renderer per casting part.
        private static IEnumerable<CompositionStep> BuildWall(Transform root,
            Dictionary<string, Transform> templates, CityEastExitPlan site, CityEastExitDressingPlan dressing)
        {
            var parts = new List<RuntimeMeshPlacement>(36);
            var library = new Dictionary<string, MeshFilter[]>();
            int sector = 0, ordinal = 0;
            Vector3 previous = default;
            foreach (var span in site.Fences)
            {
                if (parts.Count != 0 && (ordinal % 7 == 0 || previous != span.Start)) Flush();
                string module = dressing.IsRepairSpan(span) ? "Patch" :
                    span.Start.z > site.NorthYardBounds.yMax - 12f ? "Salt" :
                    (ordinal * 13 + site.Layout.Seed) % 5 < 2 ? "Raincut" : "Fence";
                Standing(span, module);
                previous = span.End;
                if (ordinal % 28 == 0) yield return new CompositionStep("east_exit_wall", .3935f);
            }
            Flush();
            foreach (var span in site.ShoreWall) Standing(span, "Salt");
            Flush();
            for (int i = 0; i < site.SeaWall.Count; i++)
            {
                var span = site.SeaWall[i];
                var (module, lean, yaw, sink) = i switch
                {
                    0 => ("Breach", 5f, 0f, .02f),
                    1 => ("Ruin", -16f, 7f, .08f),
                    2 => ("Stump", 23f, -8f, .12f),
                    3 => ("Breach", -27f, 12f, .18f),
                    _ => ("Breach", 6f, -13f, .09f)
                };
                Append(module, (span.Start + span.End) * .5f - Vector3.up * sink,
                    Quaternion.Euler(0, yaw, lean), 1f);
            }
            Flush(true);

            void Standing(CityEastExitFence span, string group)
            {
                // Step the head instead of tilting piers apart on an incline.
                Vector3 delta = span.End - span.Start;
                delta.y = 0f;
                var center = (span.Start + span.End) * .5f;
                center.y = Mathf.Min(center.y, Mathf.Min(span.Start.y, span.End.y) + .65f);
                Quaternion rotation = Quaternion.LookRotation(delta, Vector3.up);
                Append(group, center, rotation, delta.magnitude / 4f);
                var body = new GameObject("Boundary Fence " + ordinal++).transform;
                body.SetParent(root, false);
                body.SetPositionAndRotation(center, rotation);
                AddBox(body, new Vector3(0, (CityEastExitPlan.WallHeight - 1.1f) * .5f, 0),
                    new Vector3(CityEastExitPlan.FenceThickness, CityEastExitPlan.WallHeight + 1.1f, delta.magnitude));
            }

            void Append(string group, Vector3 center, Quaternion rotation, float scale)
            {
                if (!library.TryGetValue(group, out var meshes))
                    library.Add(group, meshes = templates[group].GetComponentsInChildren<MeshFilter>(true));
                foreach (var filter in meshes)
                {
                    Transform basis = filter.transform;
                    // FBX correction can rotate the long axis onto local Y.
                    Vector3 axis = Quaternion.Inverse(basis.rotation) * Vector3.forward;
                    var stretch = Vector3.one + (scale - 1f) * Vector3.Scale(axis, axis);
                    parts.Add(new RuntimeMeshPlacement(filter.sharedMesh, center, rotation * basis.rotation,
                        Vector3.Scale(basis.lossyScale, stretch)));
                }
            }

            void Flush(bool submerged = false)
            {
                if (parts.Count == 0) return;
                string label = submerged ? "Broken Sea Wall" : "Cast Wall " + sector++;
                var batch = RuntimePrimitiveFactory.CreateCombinedMeshes(label, root, parts, Color.white);
                Renderer surface = batch.GetComponent<Renderer>();
                surface.sharedMaterial = checkpointFinish;
                surface.shadowCastingMode = ShadowCastingMode.On;
                surface.receiveShadows = true;
                CityWetSurfaceRegistry.Register(surface, CityWetSurfaceKind.Sidewalk,
                    submerged ? new Color(.57f,.63f,.59f) : Color.white);
                parts.Clear();
            }
        }

        internal static Transform Place(IDictionary<string, Transform> templates, Transform parent,
            string assembly, string name, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (!templates.TryGetValue(assembly, out Transform template))
                throw new InvalidOperationException("Eastern model lacks assembly " + assembly);
            Transform placement = new GameObject(name).transform;
            placement.SetParent(parent, false);
            placement.SetPositionAndRotation(position, rotation);
            placement.localScale = scale;
            Transform clone = Object.Instantiate(template, placement, false);
            clone.localPosition = Vector3.zero;
            // FBX's bake-space correction can live on an ancestor empty.
            // Detaching a child must retain the complete imported basis,
            // exactly as it retains the root's hundredfold unit scale.
            clone.localRotation = template.rotation;
            clone.localScale = template.lossyScale;
            if (assembly == "Road" || assembly == "Booth") ValidatePlacedAssembly(placement, assembly);
            bool usesAtlas = assembly is "Booth" or "Barrier" or "Gate" or "Portal" or "Apron" or
                "Shelter" or "Bench" or "UtilityCabinet" or "CanopyLamp" or "Lamp";
            foreach (Renderer renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = assembly == "Booth" || assembly == "Portal" || assembly == "Lamp" || assembly == "Shelter" ||
                    assembly == "Bench" || assembly == "UtilityCabinet" || assembly == "Gate" || assembly == "Barrier"
                    ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                string[] words = renderer.name.Split('_');
                string role = words.Length >= 3 ? words[2] : "Metal";
                if (usesAtlas && role != "Glow")
                {
                    if (checkpointFinish == null)
                        checkpointFinish = Resources.Load<Material>("City/Surfaces/EastCheckpoint");
                    if (checkpointFinish == null) throw new InvalidOperationException("Missing eastern checkpoint finish atlas.");
                    renderer.sharedMaterial = checkpointFinish;
                    if (assembly != "CanopyLamp")
                    {
                        CityWetSurfaceKind exposure = role switch
                        {
                            "Wood" => CityWetSurfaceKind.WeatheredTimber,
                            "Wall" or "Stone" => CityWetSurfaceKind.Sidewalk,
                            _ => CityWetSurfaceKind.PaintedSteel
                        };
                        CityWetSurfaceRegistry.Register(renderer, exposure, Color.white);
                    }
                }
                else ApplyAppearance(renderer, role);
            }
            return placement;
        }

        private static void ValidatePlacedAssembly(Transform placement, string assembly)
        {
            Bounds bounds = default;
            bool first = true;
            foreach (MeshFilter filter in placement.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds mesh = filter.sharedMesh.bounds;
                Matrix4x4 matrix = placement.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = matrix.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents,
                        new Vector3((corner & 1) == 0 ? -1f : 1f,
                            (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f)));
                    if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                    else bounds.Encapsulate(point);
                }
            }
            Vector3 expected = assembly == "Road" ? new Vector3(10f, .238f, 8f) :
                new Vector3(3.75f, 3.59f, 4.105f);
            if (first || (bounds.size - expected).sqrMagnitude > .012f)
                throw new InvalidOperationException("Eastern imported " + assembly +
                    " changed its placed metre bounds: " + bounds + "; expected size " + expected);
        }

        internal static void AddBox(Transform parent, Vector3 center, Vector3 size)
        {
            BoxCollider collider = parent.gameObject.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
        }

        private static void ApplyAppearance(Renderer renderer, string role)
        {
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            Color tint;
            switch (role)
            {
                case "Asphalt": CityExteriorAppearance.ApplyRoadSurface(renderer); return;
                case "Ground": CityExteriorAppearance.ApplyGroundSurface(renderer, new Color(.72f, .68f, .58f)); return;
                case "Gravel": CityFringeYardSurfaceAppearance.ApplyCombined(renderer, CityFringeYardSurfaceKind.ForefieldGround,
                    new Color(.33f, .34f, .28f)); return;
                case "DryGrass": tint = new Color(.35f, .34f, .23f); break;
                case "Wall": case "Stone":
                    CityFringeYardSurfaceAppearance.ApplyCombined(renderer, CityFringeYardSurfaceKind.Concrete,
                        new Color(.38f, .40f, .34f)); return;
                case "Roof": tint = new Color(.20f, .25f, .23f); break;
                case "Glass": tint = new Color(.17f, .23f, .21f); break;
                case "Paint": tint = new Color(.60f, .55f, .39f); break;
                case "Wood": tint = new Color(.30f, .25f, .18f); break;
                case "Foliage": tint = new Color(.19f, .25f, .16f); break;
                case "Dark": tint = new Color(.055f, .065f, .06f); break;
                case "Glow":
                    renderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                    CityNightGlowRegistry.Register(renderer, new Color(2.5f, 1.5f, .65f)); return;
                default: tint = new Color(.20f, .24f, .22f); break;
            }
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", tint);
            properties.SetColor("_Color", tint);
            renderer.SetPropertyBlock(properties);
        }
    }
}
