using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>Passive imported geometry with metre-based collision. No visible runtime primitives.</summary>
    public static partial class CityTerracePilotWorld
    {
        public const string ResourceFolder = "CityTerraces/";

        public static GameObject Build(Transform parent, CityTerracePilotPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            return BuildParts(parent, plan.Floors, plan.Flights, plan, null);
        }

        public static GameObject Build(Transform parent, CityTerraceDistrictPlan district)
            => Build(parent, district, null);

        internal static GameObject Build(Transform parent, CityTerraceDistrictPlan district, List<CityRailRestSpot> rests)
            => district.IsEnabled ? BuildParts(parent, district.Floors, district.Flights, null, district, rests) : null;

        private static GameObject BuildParts(Transform parent,
            IReadOnlyList<CityTerracePilotFloor> floors,
            IReadOnlyList<CityExteriorStairFlightDescriptor> flights,
            CityTerracePilotPlan pilot, CityTerraceDistrictPlan district, List<CityRailRestSpot> rests = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            var root = new GameObject("Terraced Courtyards");
            root.transform.SetParent(parent, false);
            if (district != null)
            {
                root.transform.localPosition = district.Origin;
                root.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            }
            float foundationBottom = district == null ? -.30f : -3f;
            if (district != null)
            {
                foreach (CityTerracePilotFloor floor in floors)
                    foundationBottom = Mathf.Min(foundationBottom, floor.Center.y - floor.Thickness - .6f);
                foreach (CityExteriorStairFlightDescriptor flight in flights)
                    foundationBottom = Mathf.Min(foundationBottom, flight.BaseElevation - .85f);
            }
            FootProbeSurface.EnsureRuntimePolicy();
            FootstepGround.Stamp(root, FootstepGroundKind.Stone);
            // Only this finite build owns references. The resource assets and
            // City's material cache are shared, never destroyed per instance.
            var templates = new Dictionary<string, GameObject>();
            foreach (string name in new[] { "TerraceFlight", "TerraceSupport", "TerraceRail" }) LoadModel(name);
            foreach (CityTerracePilotFloor floor in floors) LoadModel(floor.ModelName);
            if (district != null) LoadModel("TerracePassage");
            if (district?.HasCourtyardLink == true) LoadModel("CourtReturnRail");

            void LoadModel(string name)
            {
                if (templates.ContainsKey(name)) return;
                GameObject model = Resources.Load<GameObject>(ResourceFolder + name);
                if (model == null) throw new InvalidOperationException("Missing terrace model: " + name);
                templates.Add(name, model);
            }
            var modules = district == null ? null : new ModuleBatches(root.transform);
            foreach (CityTerracePilotFloor floor in floors)
            {
                float thickness = floor.Thickness;
                // Plain courtyard slabs already serve measured street aprons;
                // the fixed stair, landing and bridge modules stay unscaled.
                Vector3 floorScale = floor.ModelName == "TerraceCourt"
                    ? new Vector3(floor.Size.x / CityTerracePilotPlan.CourtSize, 1f,
                        floor.Size.y / CityTerracePilotPlan.CourtSize)
                    : Vector3.one;
                Model(templates[floor.ModelName], root.transform,
                    floor.Id, floor.Center, Quaternion.identity, floorScale);
                Box(root.transform, floor.Id + " ground", floor.Center - Vector3.up * thickness * .5f,
                    new Vector3(floor.Size.x, thickness, floor.Size.y), Quaternion.identity);
                if (floor.HasFoundation)
                    Support(templates["TerraceSupport"], root.transform, floor.Id + " support",
                        floor.Center - Vector3.up * thickness, floor.Size, foundationBottom, modules);
                if (district == null || !floor.Id.StartsWith("residence-entry-", StringComparison.Ordinal))
                    BuildFloorRails(root.transform, templates[floor.Id == "link-inner-turn" || floor.Id == "link-bottom-turn"
                        ? "CourtReturnRail" : "TerraceRail"], floors, flights, floor, district, rests: rests, modules: modules);
            }
            foreach (CityExteriorStairFlightDescriptor flight in flights)
                BuildFlight(root.transform, flight, templates["TerraceFlight"], templates["TerraceSupport"], foundationBottom,
                    modules: modules);
            if (pilot != null) BuildResidentialContext(root.transform, templates["TerraceSupport"]);
            if (district != null)
            {
                // A shared post on each turning landing washes the nosings of both civic stairways.
                foreach (var flight in district.Pilot.Flights)
                    if (Vector3.Dot(flight.Direction, Vector3.forward) > .99f)
                        LightFlight(root.transform, flight, new Color(.90f, .88f, .74f), 32f);
                // The plain imported paving slab follows the measured street
                // attachment. Stair and rail modules retain their authored metres.
                Vector3 start = district.Local(district.EntryStartWorld);
                Vector3 end = district.Local(district.EntryEndWorld);
                Vector3 delta = end - start;
                Quaternion slope = Quaternion.LookRotation(delta.normalized, Vector3.up);
                Vector3 center = (start + end) * .5f;
                Model(templates["TerraceCourt"], root.transform, "Terrace street approach", center,
                    slope, new Vector3(district.EntryBounds.height / 10f, 1f, delta.magnitude / 10f));
                Box(root.transform, "Terrace street approach collision", center - slope * Vector3.up * .15f,
                    new Vector3(district.EntryBounds.height, .30f, delta.magnitude), slope);

                start = district.Local(district.LowerPassStartWorld);
                end = district.Local(district.LowerPassRampEndWorld);
                delta = end - start;
                slope = Quaternion.LookRotation(delta.normalized, Vector3.up);
                center = (start + end) * .5f;
                Model(templates["TerracePassage"], root.transform, "Terrace lower passage", center,
                    slope, new Vector3(1f, 1f, delta.magnitude / 21.5f));
                Box(root.transform, "Terrace lower passage collision", center - slope * Vector3.up * .15f,
                    new Vector3(CityTerraceDistrictPlan.LowerPassWidth, .30f, delta.magnitude), slope);

                start = district.Local(district.LowerHouseStreetWorld);
                end = district.Local(district.LowerCourtEntryEndWorld);
                delta = end - start;
                slope = Quaternion.LookRotation(delta.normalized, Vector3.up);
                center = (start + end) * .5f;
                Model(templates["TerraceCourt"], root.transform, "Lower house street entry", center,
                    slope, new Vector3(district.LowerCourtEntryBounds.height / 10f, 1f, delta.magnitude / 10f));
                Box(root.transform, "Lower house street entry collision", center - slope * Vector3.up * .15f,
                    new Vector3(district.LowerCourtEntryBounds.height, .30f, delta.magnitude), slope);
                int wallIndex = 0;
                foreach (RuntimeOrientedBox wall in district.LowerCourtRetainingWalls)
                {
                    Vector3 top = district.Local(wall.Center + Vector3.up * wall.Size.y * .5f);
                    Support(templates["TerraceSupport"], root.transform, "Lower court retaining wall " + wallIndex++,
                        top, new Vector2(wall.Size.z, wall.Size.x), top.y - wall.Size.y, modules);
                }

                foreach (RuntimeOrientedBox wall in district.ShortcutWalls)
                {
                    Vector3 top = district.Local(wall.Center + Vector3.up * wall.Size.y * .5f);
                    Support(templates["TerraceSupport"], root.transform, "Rear stair retaining wall " + wallIndex++,
                        top, new Vector2(wall.Size.z, wall.Size.x), top.y - wall.Size.y, modules);
                }

                if (district.HasCourtyardLink)
                {
                    DressLowerCourt(root.transform, district);
                    BuildCourtyardLinkRamp(root.transform, district, templates, foundationBottom);
                    foreach (RuntimeOrientedBox wall in district.CourtyardLinkWalls)
                    {
                        Vector3 top = district.Local(wall.Center + Vector3.up * wall.Size.y * .5f);
                        Support(templates["TerraceSupport"], root.transform, "Link retaining wall " + wallIndex++,
                            top, new Vector2(wall.Size.z, wall.Size.x), top.y - wall.Size.y, modules);
                        // .4 m is buried below the paving. Guard the public
                        // soil edge wherever the exposed fall exceeds .6 m.
                        if (wall.Size.y > 1f)
                        {
                            Vector3 run = wall.Size.z >= wall.Size.x
                                ? Vector3.right * wall.Size.z : Vector3.forward * wall.Size.x;
                            BuildRailRun(root.transform, templates["TerraceRail"], "Link excavation edge",
                                top - run * .5f, top + run * .5f, modules);
                        }
                    }
                }

                // The bounded trigger clears particles emitted beneath the
                // deck as well as those falling from above. Its ceiling stops
                // below the upper walking surface, which stays exposed to rain.
                float ceiling = district.Pilot.TotalRise - .35f;
                float bottom = district.Local(district.LowerCrossingWorld).y - .30f;
                BoxCollider shelter = Box(root.transform, "Terrace bridge rain shelter",
                    new Vector3(0f, (bottom + ceiling) * .5f, 20.08f),
                    new Vector3(4.8f, ceiling - bottom, 2.4f), Quaternion.identity);
                shelter.gameObject.layer = 2; // IgnoreRaycast: atmosphere volume, never player geometry.
                shelter.isTrigger = true;
                root.AddComponent<CityTerraceWorldAnchors>().Initialize(shelter);
            }
            modules?.Build();
            if (modules != null) CityStreetDetail.BuildRailSectors(root.transform);
            CitySurfaceLibrary.ApplyHierarchy(root.transform);
            Physics.SyncTransforms();
            return root;
        }

        internal static void BuildFlight(Transform root, CityExteriorStairFlightDescriptor flight,
            GameObject flightModel, GameObject supportModel, float foundationBottom, float riseScale = 1f,
            bool covered = false, ModuleBatches modules = null)
        {
            Quaternion yaw = Quaternion.LookRotation(flight.Direction);
            Model(flightModel, root, flight.Id, flight.Start, yaw, new Vector3(1f, riseScale, 1f), !covered);
            Vector3 delta = flight.End - flight.Start;
            Quaternion slope = Quaternion.LookRotation(delta.normalized, Vector3.up);
            BoxCollider ramp = Box(root, flight.Id + " continuous ramp",
                (flight.Start + flight.End) * .5f - slope * Vector3.up * .06f,
                new Vector3(flight.Width, .12f, delta.magnitude), slope);
            StairWalkableSurface.Stamp(ramp);
            // The imported tread body scales with the rise. Seat the footing
            // slightly inside that body so the two chamfers overlap.
            float treadBaseDepth = .25f * riseScale - .02f;
            Vector3 supportTop = flight.Start + flight.Direction * (flight.RunLength * .5f) - Vector3.up * treadBaseDepth;
            float slabWidth = Mathf.Max(CityHillsideShortcut.Width, flight.Width);
            Vector2 supportSize = Mathf.Abs(flight.Direction.z) > .5f
                ? new Vector2(slabWidth, flight.RunLength) : new Vector2(flight.RunLength, slabWidth);
            Support(supportModel, root, flight.Id + " support", supportTop, supportSize, foundationBottom, modules);
            for (int side = -1; side <= 1; side += 2)
                Box(root, flight.Id + " rail " + side,
                    (flight.Start + flight.End) * .5f + Vector3.up * (.55f * riseScale) + flight.Right * (side * (slabWidth * .5f - .06f)),
                    new Vector3(.12f, 1.05f * riseScale, delta.magnitude), slope);
            // Feet see each real tread. Keep the probes on one transform per imported flight.
            var probes = new GameObject(flight.Id + " tread probes");
            probes.transform.SetParent(root, false);
            probes.transform.localPosition = flight.Start;
            probes.transform.localRotation = yaw;
            probes.layer = FootProbeSurface.LayerIndex;
            for (int step = 0; step < flight.StepCount; step++)
            {
                var probe = probes.AddComponent<BoxCollider>();
                probe.center = new Vector3(0f, (step + 1) * flight.StepRise - .025f, (step + .5f) * flight.TreadDepth);
                probe.size = new Vector3(flight.Width, .05f, flight.TreadDepth);
                probe.isTrigger = true;
            }
        }

        public static void BuildHillsideShortcuts(Transform parent, CityHillsideAccessPlan access, Rect? retained = null)
        {
            if (access.Shortcuts.Count == 0) return;
            FootProbeSurface.EnsureRuntimePolicy();
            GameObject court = Resources.Load<GameObject>(ResourceFolder + "TerraceCourt");
            GameObject support = Resources.Load<GameObject>(ResourceFolder + "TerraceSupport");
            GameObject flightModel = Resources.Load<GameObject>(ResourceFolder + "TerraceFlight");
            GameObject rail = Resources.Load<GameObject>(ResourceFolder + "TerraceRail");
            var banks = CityHillsideGroundGrid.ForSurface(access.Layout);
            var quarter = CityHillsideQuarterGroundGrid.ForLayout(access.Layout);
            foreach (var walk in RidgeFootPlan.For(access.Layout))
            {
                if (retained.HasValue && !retained.Value.Overlaps(walk.Bounds)) continue;
                var strip = RidgeAddressDetails.FootWalk(parent, walk, !retained.HasValue);
                bool garden = walk.Stair == "transfer-east";
                var tint = garden ? new Color(1f, .84f, .66f) : new Color(.85f, .90f, .82f);
                // Mount on the coping. The bracket looks across the strip so the
                // rail throws its shadow away from the adjoining landing.
                for (int i = 2; i < walk.Sections.Length - 1; i += 3)
                {
                    var section = walk.Sections[i];
                    Vector3 inward = Vector3.ProjectOnPlane(section.Center - section.Right, Vector3.up).normalized;
                    Vector3 target = Vector3.Lerp(section.Center, walk.Sections[i + 1].Center, .34f);
                    StairLamp(strip, section.Right + inward * .08f, inward, target, tint, garden ? 31f : 36f);
                }
            }
            foreach (CityHillsideShortcut stair in access.AllStairs)
            {
                if (retained.HasValue && !retained.Value.Overlaps(stair.Bounds)) continue;
                var root = new GameObject("Hillside stairs " + stair.Id);
                root.transform.SetParent(parent, false);
                FootstepGround.Stamp(root, FootstepGroundKind.Stone);
                float baseY = stair.FoundationBottom;
                float entryY = stair.RouteWorld[0].y;
                if (stair == access.SharedCourt)
                    baseY = Mathf.Min(baseY, entryY - quarter.FoundationDepth(stair.Bounds, entryY));
                else
                    foreach (var bank in banks)
                        if (bank.Road.Bank == stair.Bank)
                            baseY = Mathf.Min(baseY, entryY - bank.FoundationDepth(stair.Bounds, entryY));
                GameObject module = stair == access.GableCourt ? Template("GableFlight") : flightModel;
                bool house = stair.Id == RidgePassagePlan.House;
                bool gallery = stair.Id == RidgePassagePlan.Gallery;
                float nominal = CityTerracePilotPlan.FlightRise;
                if (house) { module = RidgePassageWorld.Load("WoodGripRun"); nominal = 3.594f / 2; }
                if (gallery) { module = RidgePassageWorld.Load("GalleryRun"); nominal = 6.207f / 4; }
                if (stair.Id == RidgePassagePlan.Steps)
                { module = RidgePassageWorld.Load("CourtyardRun"); nominal = 2.868f / 2; }
                foreach (var flight in stair.Flights)
                    BuildFlight(root.transform, flight, module, support, baseY, flight.TotalRise / nominal, house);
                foreach (var floor in stair.Floors)
                {
                    Vector3 top = floor.Center;
                    Vector2 size = floor.Size;
                    bool throughHouse = stair == access.SharedCourt && floor.Id == stair.Floors[0].Id;
                    if (throughHouse) BuildPassagePaving(root.transform, access.Layout, floor);
                    else Model(court, root.transform, floor.Id, top, Quaternion.identity,
                            new Vector3(size.x / CityTerracePilotPlan.CourtSize, 1f, size.y / CityTerracePilotPlan.CourtSize),
                            !((house || gallery) && floor.Id == stair.Floors[house ? 1 : 2].Id));
                    Box(root.transform, floor.Id + " paving", top - Vector3.up * .15f,
                        new Vector3(size.x, .30f, size.y), Quaternion.identity);
                    Support(support, root.transform, floor.Id + " foundation", top - Vector3.up * .28f, size, baseY);
                    // The passage through the apartment building is flush with its courtyard.
                    if (throughHouse || (house && floor.Id == stair.Floors[1].Id)) continue;
                    BuildFloorRails(root.transform, rail, stair.Floors, stair.Flights, floor, null, stair);
                }
                if (stair.Id is "transfer-west" or "transfer-east")
                    for (int i = 0; i < stair.Flights.Count; i += 2)
                        LightFlight(root.transform, stair.Flights[i], new Color(.93f, .89f, .73f), 34f);
                if (house || gallery) RidgePassageWorld.Dress(root.transform, access, stair, !retained.HasValue);
                if (stair == access.GableCourt) DressGable(root.transform, access.Layout, stair);
                CitySurfaceLibrary.ApplyHierarchy(root.transform);
            }
        }

        private static void BuildPassagePaving(Transform parent, CityLayout layout, CityTerracePilotFloor floor)
        {
            Rect walk = floor.Bounds;
            foreach (var house in CityHillsideNeighborhoodPlan.ForLayout(layout).SharedCourtBuildings)
            {
                if (house.Lot.BuildingVariant != 3) continue;
                var passage = CityBuildingPrototypePlacement.TransformBounds(
                    CityBuildingAssetProvider.GetExpectedPassageBounds(house.Lot.District, house.Lot.BuildingVariant),
                    CityBuildingPrototypePlacement.ResolveExpectedCityPose(house.Lot));
                if (walk.xMin < passage.min.x || walk.xMax > passage.max.x ||
                    walk.yMin >= passage.max.z || walk.yMax <= passage.min.z) continue;
                float back = Mathf.Max(walk.yMin, passage.min.z);
                float front = Mathf.Min(walk.yMax, passage.max.z);
                var landing = Resources.Load<GameObject>(ResourceFolder + "TerraceLanding");
                var root = new GameObject(floor.Id).transform;
                root.SetParent(parent, false);
                Pave(walk.yMin, back, "Courtyard threshold", true);
                Pave(back, front, "Covered passage paving", false);
                Pave(front, walk.yMax, "Street threshold", true);
                // The grate receives the exposed paving at the rear drip line.
                // Only its rim and bars stand above the continuous walking plane.
                Vector3 drain = new Vector3(walk.xMax - .33f, floor.Center.y - .014f, back - .36f);
                if (drain.z - .325f > walk.yMin)
                    CityResidentialCourtyardAssetProvider.Create(root, CityResidentialCourtyardPropKind.Drain,
                        root.TransformPoint(drain), root.rotation);
                return;

                void Pave(float from, float to, string label, bool exposed)
                {
                    float length = to - from;
                    if (length < .001f) return;
                    float tile = CityTerracePilotPlan.LandingSize;
                    int count = Mathf.Max(1, Mathf.RoundToInt(length / tile));
                    float run = length / count;
                    for (int i = 0; i < count; i++)
                    {
                        var center = new Vector3(floor.Center.x, floor.Center.y, from + (i + .5f) * run);
                        var scale = new Vector3(walk.width / tile, floor.Thickness / .25f, run / tile);
                        // The Blender top face is XZ / 2. Restore world metres and the same texture
                        // phase on both sides of the drip line while retaining the authored bevels.
                        var uv = new Vector4(scale.x, scale.z, center.x * .5f, center.z * .5f);
                        Model(landing, root, label + " " + i, center, Quaternion.identity, scale, exposed, uv);
                    }
                }
            }
            throw new InvalidOperationException("The shared court paving must pass through its covered residential opening.");
        }

        private static void BuildCourtyardLinkRamp(Transform root, CityTerraceDistrictPlan district,
            IReadOnlyDictionary<string, GameObject> templates, float foundationBottom)
        {
            Vector3 start = district.Local(district.CourtyardLinkRampStartWorld);
            Vector3 end = district.Local(district.CourtyardLinkRampEndWorld);
            Vector3 delta = end - start;
            Quaternion slope = Quaternion.LookRotation(delta.normalized, Vector3.up);
            Vector3 center = (start + end) * .5f;
            float width = district.CourtyardLinkRampBounds.width;
            Model(templates["TerraceCourt"], root, "Pitched residential alley", center, slope,
                new Vector3(width / CityTerracePilotPlan.CourtSize, 1f, delta.magnitude / CityTerracePilotPlan.CourtSize));
            Box(root, "Pitched alley paving", center - slope * Vector3.up * .15f,
                new Vector3(width, .30f, delta.magnitude), slope);
            // Successive short supports meet its underside throughout the run.
            int spans = Mathf.CeilToInt(delta.magnitude / CityTerracePilotPlan.LandingSize);
            Vector3 span = delta / spans;
            for (int i = 0; i < spans; i++)
            {
                Vector3 from = start + span * i;
                Vector3 top = from + span * .5f;
                top.y = Mathf.Max(from.y, from.y + span.y) - .29f;
                Support(templates["TerraceSupport"], root, "Pitched alley retaining plinth " + i, top,
                    new Vector2(Mathf.Abs(span.x), width), foundationBottom);
            }
            Vector3 inset = slope * Vector3.right * (width * .5f - .06f);
            BuildRailRun(root, templates["TerraceRail"], "Pitched alley rail", start + inset, end + inset);
            BuildRailRun(root, templates["TerraceRail"], "Pitched alley rail", start - inset, end - inset);
        }

        internal static void BuildRailRun(Transform root, GameObject template, string name, Vector3 start, Vector3 end,
            ModuleBatches modules = null)
        {
            Vector3 delta = end - start;
            Quaternion rotation = Quaternion.LookRotation(delta.normalized);
            int count = Mathf.CeilToInt(delta.magnitude / CityTerracePilotPlan.LandingSize);
            Vector3 part = delta / count;
            if (modules == null) BuildRailModules(root, template, name, start, rotation, part, count);
            for (int i = 0; i < count; i++)
            {
                Vector3 foot = start + part * i;
                modules?.Add(template, name, foot, rotation, new Vector3(1f, 1f, part.magnitude / 2.4f));
                Box(root, name + " guard", foot + part * .5f + rotation * Vector3.up * .525f,
                    new Vector3(.12f, 1.05f, part.magnitude), rotation);
            }
        }

        // Only the passive one-material steel rails and concrete supports
        // opt in. Keep the ordered guards, rests, steps and lamps independent.
        internal sealed class ModuleBatches
        {
            private readonly Transform root;
            private readonly Dictionary<(GameObject template, Vector3Int cell),
                List<(string name, Vector3 point, Quaternion rotation, Vector3 scale)>> groups = new();

            internal ModuleBatches(Transform root) => this.root = root;

            internal void Add(GameObject template, string name, Vector3 point, Quaternion rotation, Vector3 scale)
            {
                // Separate storeys and keep each draw local to a short stretch.
                float span = template.name == "TerraceSupport" ? 16f : 12f;
                var cell = Vector3Int.FloorToInt(new Vector3(point.x / span, point.y / 4f, point.z / span));
                if (!groups.TryGetValue((template, cell), out var list))
                    groups.Add((template, cell), list = new());
                list.Add((name, point, rotation, scale));
            }

            internal void Build()
            {
                foreach (var entry in groups)
                {
                    GameObject template = entry.Key.template;
                    var list = entry.Value;
                    var filters = template.GetComponentsInChildren<MeshFilter>(true);
                    Mesh source = filters.Length == 1 ? filters[0].sharedMesh : null;
                    int limit = source != null && source.isReadable && source.subMeshCount == 1 && source.vertexCount > 0
                        ? Mathf.Clamp(65535 / source.vertexCount, 1, 16) : 1;
                    for (int start = 0; start < list.Count; start += limit)
                    {
                        int count = Math.Min(limit, list.Count - start);
                        var first = list[start];
                        if (count == 1)
                        {
                            var single = Model(template, root, first.name, first.point, first.rotation, first.scale);
                            if (template.name == "TerraceRail")
                                CityStreetDetail.BindShadow(single.GetComponentInChildren<Renderer>());
                            continue;
                        }
                        // Retain the original FBX transform, finish and probe settings.
                        // Express each copy in the first unscaled mesh's local frame.
                        var host = Model(template, root, first.name, first.point, Quaternion.identity, Vector3.one);
                        var filter = host.GetComponentInChildren<MeshFilter>(true);
                        Matrix4x4 basis = host.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                        Matrix4x4 inverse = basis.inverse;
                        var parts = new CombineInstance[count];
                        for (int i = 0; i < count; i++)
                        {
                            var piece = list[start + i];
                            var local = Matrix4x4.TRS(piece.point - first.point, piece.rotation, piece.scale);
                            parts[i] = new CombineInstance { mesh = source, transform = inverse * local * basis };
                        }
                        var mesh = new Mesh { name = template.name + " local batch" };
                        host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
                        mesh.CombineMeshes(parts);
                        filter.sharedMesh = mesh;
                        if (template.name == "TerraceRail") AddDistantRail(filter);
                    }
                }
            }

            // Keep the sides of every long tube, including the thin pickets.
            // Only the close mesh needs fixing plates, bolts and tube caps.
            // Measure after FBX units and short end modules have been applied.
            private static void AddDistantRail(MeshFilter filter)
            {
                Mesh source = filter.sharedMesh;
                var points = source.vertices;
                var basis = filter.transform.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++) points[i] = basis.MultiplyVector(points[i]);
                int[] indices = source.triangles;
                int count = 0;
                const float minEdgeSquared = .16f * .16f;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = points[indices[i]], b = points[indices[i + 1]], c = points[indices[i + 2]];
                    if ((a - b).sqrMagnitude < minEdgeSquared && (a - c).sqrMagnitude < minEdgeSquared &&
                        (b - c).sqrMagnitude < minEdgeSquared) continue;
                    indices[count++] = indices[i];
                    indices[count++] = indices[i + 1];
                    indices[count++] = indices[i + 2];
                }
                if (count == 0 || count == indices.Length) return;
                var distant = UnityEngine.Object.Instantiate(source);
                distant.name = "TerraceRail distant";
                distant.SetTriangles(indices, 0, count, 0, false);
                filter.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(distant);
                CityStreetDetail.BindRail(filter, distant);
            }
        }

        // Adjacent identical rail modules share one opaque draw and one shadow
        // draw per pass. Preserve the imported local frame, UVs and normals.
        // Cap the span so frustum, shadow and rain queries stay local.
        private static void BuildRailModules(Transform root, GameObject template, string name,
            Vector3 start, Quaternion rotation, Vector3 step, int count)
        {
            const int groupSize = 6;
            Vector3 scale = new Vector3(1f, 1f, step.magnitude / 2.4f);
            for (int i = 0; i < count;)
            {
                GameObject module = Model(template, root, name, start + step * i, rotation, scale);
                int copies = Mathf.Min(groupSize, count - i);
                i++;
                if (copies < 2 || template.name != "TerraceRail") continue;
                var filter = module.GetComponentInChildren<MeshFilter>();
                Mesh source = filter != null ? filter.sharedMesh : null;
                if (source == null || !source.isReadable || source.subMeshCount != 1 ||
                    source.vertexCount * copies > 65535) continue;
                Vector3 stride = filter.transform.InverseTransformVector(root.TransformVector(step));
                var parts = new CombineInstance[copies];
                for (int j = 0; j < copies; j++)
                    parts[j] = new CombineInstance { mesh = source, transform = Matrix4x4.Translate(stride * j) };
                var batch = new Mesh { name = "Terrace rail modules" };
                module.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(batch);
                batch.CombineMeshes(parts);
                filter.sharedMesh = batch;
                i += copies - 1;
            }
        }

        private static void BuildResidentialContext(Transform root, GameObject support)
        {
            // Reuse actual authored district prototypes and their appearance;
            // there is no new facade grammar or local NPC population here.
            CityLayout source = CityLayoutCache.GetOrGenerate(CityBlueprintCatalog.Default,
                CityGenerationSettings.Default, GameSessionState.DefaultCitySeed);
            CityBuildingAssetProvider provider = CityBuildingAssetProvider.LoadOrThrow();
            int placed = 0;
            foreach (BuildingLot lot in source.BuildingLots)
            {
                if (!lot.IsOrdinaryBuilding || lot.District != CityDistrictKind.Residential) continue;
                GameObject prefab = provider.GetPrefabOrThrow(lot.District, lot.BuildingVariant);
                GameObject model = UnityEngine.Object.Instantiate(prefab, root, false);
                model.name = "Pilot residential context " + placed;
                CityBuildingAssetRegistry registry = model.GetComponent<CityBuildingAssetRegistry>();
                Bounds bounds = registry.LocalBounds;
                float y = placed == 0 ? 0f : placed == 1 ? 3.84f : 7.68f;
                Vector3 center = placed == 0 ? new Vector3(-19.3f - bounds.extents.x, y, 10.04f) :
                    placed == 1 ? new Vector3(19.3f + bounds.extents.x, y, 10.04f) :
                    new Vector3(0f, y, 27f + bounds.extents.z);
                model.transform.localPosition = center - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                CityBuildingPrototypeWorldBuilder.ApplyAppearance(registry, lot, source.Seed);
                Support(support, root, model.name + " foundation", center, new Vector2(bounds.size.x, bounds.size.z));
                Box(root, model.name + " collision", center + Vector3.up * bounds.extents.y,
                    bounds.size, Quaternion.identity);
                if (++placed == 3) break;
            }
            if (placed != 3) throw new InvalidOperationException("The terrace pilot needs three existing residential prototypes.");
        }

        internal static void Support(GameObject template, Transform root, string name, Vector3 top, Vector2 size,
            float bottom = -.30f, ModuleBatches modules = null)
        {
            float depth = top.y - bottom;
            if (depth <= .051f) return;
            var scale = new Vector3(size.x / 2.4f, depth / 1.92f, size.y / 2.4f);
            if (modules != null) modules.Add(template, name, top, Quaternion.identity, scale);
            else Model(template, root, name, top, Quaternion.identity, scale);
            Box(root, name + " collision", top - Vector3.up * depth * .5f,
                new Vector3(size.x, depth, size.y), Quaternion.identity);
        }

        internal static GameObject Model(GameObject template, Transform parent, string name,
            Vector3 position, Quaternion rotation, Vector3 scale, bool cityClimate = true, Vector4? pavingUv = null)
        {
            // A unit wrapper owns the placed metres; the FBX's imported unit
            // factor stays on its original root, including for scaled supports.
            var wrapper = new GameObject(name);
            wrapper.transform.SetParent(parent, false);
            wrapper.transform.localPosition = position;
            wrapper.transform.localRotation = rotation;
            wrapper.transform.localScale = scale;
            GameObject model = UnityEngine.Object.Instantiate(template, wrapper.transform, false);
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                int separator = renderer.name.LastIndexOf("__", StringComparison.Ordinal);
                string role = separator >= 0 ? renderer.name.Substring(separator + 2) : "Concrete";
                // Blender numbers repeated mesh names across kit modules.
                int suffix = role.IndexOf('.');
                if (suffix >= 0) role = role.Substring(0, suffix);
                renderer.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(role);
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                if (template.name is "TerraceSupport" or "TerraceFlight" or "TerraceCourt" or "TerraceLanding")
                    CityStreetDetail.BindSolid(renderer);
                if (role == "Concrete" || role == "ConcreteWall")
                {
                    GroundAuthoredSurfaceAppearance.Apply(renderer, GroundSurfaceKind.Concrete, cityClimate: cityClimate);
                    if (pavingUv.HasValue)
                    {
                        var properties = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(properties);
                        properties.SetVector("_BaseMap_ST", pavingUv.Value);
                        renderer.SetPropertyBlock(properties);
                    }
                }
            }
            return wrapper;
        }

        internal static BoxCollider Box(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rotation)
        {
            var body = new GameObject(name);
            body.transform.SetParent(parent, false);
            body.transform.localPosition = center;
            body.transform.localRotation = rotation;
            BoxCollider collider = body.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }

        private static void BuildFloorRails(Transform root, GameObject template,
            IReadOnlyList<CityTerracePilotFloor> floors, IReadOnlyList<CityExteriorStairFlightDescriptor> flights,
            CityTerracePilotFloor floor, CityTerraceDistrictPlan district, CityHillsideShortcut stair = null,
            List<CityRailRestSpot> rests = null, ModuleBatches modules = null)
        {
            if (template.name != "TerraceRail") modules = null;
            for (int axis = 0; axis < 2; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                bool alongZ = axis == 0;
                Vector3 normal = (alongZ ? Vector3.right : Vector3.forward) * sign;
                Vector3 tangent = alongZ ? Vector3.forward : Vector3.right;
                float halfNormal = (alongZ ? floor.Size.x : floor.Size.y) * .5f;
                float halfRun = (alongZ ? floor.Size.y : floor.Size.x) * .5f;
                Vector3 center = floor.Center + normal * halfNormal;
                var gaps = new List<Vector2>();
                foreach (CityExteriorStairFlightDescriptor flight in flights)
                {
                    void AddEnd(Vector3 point)
                    {
                        Vector3 relative = point - center;
                        if (Mathf.Abs(relative.y) > .03f || Mathf.Abs(Vector3.Dot(relative, normal)) > .10f ||
                            Mathf.Abs(Vector3.Dot(flight.Direction, normal)) < .99f) return;
                        float at = Vector3.Dot(relative, tangent);
                        float half = Mathf.Max(CityHillsideShortcut.Width, flight.Width) * .5f + .02f;
                        gaps.Add(new Vector2(at - half, at + half));
                    }
                    AddEnd(flight.Start);
                    AddEnd(flight.End);
                }
                foreach (CityTerracePilotFloor other in floors)
                {
                    if (other.Id == floor.Id || Mathf.Abs(other.Center.y - center.y) > .01f) continue;
                    float otherHalf = (alongZ ? other.Size.x : other.Size.y) * .5f;
                    Vector3 relative = other.Center - center;
                    float distance = Vector3.Dot(relative, normal);
                    if (distance + otherHalf < .05f || distance - otherHalf > .10f) continue;
                    float at = Vector3.Dot(relative, tangent);
                    float half = (alongZ ? other.Size.y : other.Size.x) * .5f;
                    gaps.Add(new Vector2(at - half, at + half));
                }
                if (stair != null)
                {
                    AddOpening(stair.RouteWorld[0], CityTerracePilotPlan.LandingSize);
                    foreach (var walk in stair.FootWalks)
                        if (stair.Id == walk.Stair)
                            AddOpening(walk.End, (walk.Sections[^1].Right - walk.Sections[^1].Left).magnitude);
                    AddOpening(stair.RouteWorld[stair.RouteWorld.Count - 1], CityTerracePilotPlan.LandingSize);
                }
                if (district != null)
                {
                    AddOpening(district.Local(district.EntryEndWorld), district.EntryBounds.height);
                    AddOpening(district.Local(district.LowerPassStartWorld), CityTerraceDistrictPlan.LowerPassWidth);
                    AddOpening(district.Local(district.LowerPassRampEndWorld), CityTerraceDistrictPlan.LowerPassWidth);
                    AddOpening(district.Local(district.LowerPassEndWorld), CityTerraceDistrictPlan.LowerPassWidth);
                    AddOpening(district.Local(district.LowerCourtEntryEndWorld), district.LowerCourtEntryBounds.height);
                    if (district.HasShortcut)
                    {
                        var route = district.ShortcutRouteWorld;
                        AddOpening(district.Local(route[0]), district.ShortcutLowSocket.width);
                        AddOpening(district.Local(route[route.Count - 1]), district.ShortcutHighSocket.width);
                    }
                    if (district.HasCourtyardLink)
                    {
                        AddOpening(district.Local(district.CourtyardLinkRouteWorld[0]), district.CourtyardLinkSocket.width);
                        AddOpening(district.Local(district.CourtyardLinkRampStartWorld), district.CourtyardLinkRampBounds.width);
                        AddOpening(district.Local(district.CourtyardLinkRampEndWorld), district.CourtyardLinkRampBounds.width);
                    }
                    foreach (Vector3 door in district.HouseEntryWorld) AddOpening(district.Local(door), 1.8f);
                }
                gaps.Sort((a, b) => a.x.CompareTo(b.x));
                float cursor = -halfRun;
                foreach (Vector2 gap in gaps)
                {
                    AddRail(cursor, Mathf.Clamp(gap.x, -halfRun, halfRun));
                    cursor = Mathf.Max(cursor, Mathf.Clamp(gap.y, -halfRun, halfRun));
                }
                AddRail(cursor, halfRun);

                void AddOpening(Vector3 point, float width)
                {
                    Vector3 relative = point - center;
                    if (Mathf.Abs(relative.y) > .04f || Mathf.Abs(Vector3.Dot(relative, normal)) > .10f) return;
                    float at = Vector3.Dot(relative, tangent);
                    gaps.Add(new Vector2(at - width * .5f, at + width * .5f));
                }

                void AddRail(float from, float to)
                {
                    float length = to - from;
                    if (length < .10f) return;
                    // Split long edges into unchanged post-spacing modules;
                    // only the short end segment is trimmed to its metre span.
                    int count = Mathf.CeilToInt(length / 2.4f);
                    int full = Mathf.FloorToInt(length / 2.4f);
                    float inset = floor.Id == CityTerraceDistrictPlan.EastLandingFloorId ? -.06f : .06f;
                    Quaternion yaw = Quaternion.LookRotation(tangent);
                    if (modules == null)
                        BuildRailModules(root, template, floor.Id + " edge rail", center + tangent * from - normal * inset,
                            yaw, tangent * 2.4f, full);
                    for (int i = 0; i < count; i++)
                    {
                        float start = from + i * 2.4f;
                        float run = Mathf.Min(2.4f, to - start);
                        Vector3 position = center + tangent * start - normal * inset;
                        var scale = new Vector3(1f, 1f, run / 2.4f);
                        if (modules != null) modules.Add(template, floor.Id + " edge rail", position, yaw, scale);
                        else if (i >= full) Model(template, root, floor.Id + " edge rail", position, yaw, scale);
                        // One mid-module contact per uninterrupted edge of a wide court.
                        // Openings were already subtracted above. Keep both ends clear.
                        if (rests != null && halfNormal >= 2f && length >= 6f && i == (count - 1) / 2)
                            rests.Add(CityRailRestSpot.OnPublicEdge(root.TransformPoint(position + tangent * (run * .5f)),
                                root.TransformDirection(normal), 1.05f));
                        Box(root, floor.Id + " edge guard", position + tangent * run * .5f + Vector3.up * .525f,
                            new Vector3(.12f, 1.05f, run), yaw);
                    }
                }
            }
        }
    }
}
