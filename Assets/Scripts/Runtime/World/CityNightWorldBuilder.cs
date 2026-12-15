using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    public static class CityNightWorldBuilder
    {
        private const float LampSpatialChunkSize = 48f;
        private const float HillsideLampSpacing = 23f;
        private static readonly Vector3 StreetBulbCenter = new Vector3(0f, 5f, 1.07f);
        internal const float StreetLightBelowBulb = .30f;
        private static readonly ConditionalWeakTable<CityLayout, List<StreetLampDescriptor>> HillsideLampPlans = new();

        private static readonly Color FixtureColor =
            new Color(0.085f, 0.095f, 0.120f);
        private static readonly Color LampGlow =
            new Color(3.20f, 1.65f, 0.45f);

        // Every mast carries its own always-on fog halo at the bulb —
        // the pooled realtime lights bring light to the nearest few,
        // but the blurred ball a lamp is at distance in fog belongs to
        // the fixture itself, or the street reads dark past the pool's
        // reach. The look is the pool's old travelling street halo,
        // now standing still.
        private const float LampHaloInnerSize = 1.15f;
        private const float LampHaloOuterSize = 3.10f;
        private static readonly Color LampHaloInner =
            new Color(4.0f, 2.0f, 0.55f, 0.18f);
        private static readonly Color LampHaloOuter =
            new Color(2.2f, 1.25f, 0.42f, 0.045f);
        private static readonly Color SignalHousing =
            new Color(0.070f, 0.080f, 0.095f);
        private static readonly Color SignalRed =
            new Color(0.28f, 0.022f, 0.014f);
        private static readonly Color SignalAmber =
            new Color(0.10f, 0.045f, 0.012f);
        private static readonly Color SignalGreen =
            new Color(0.014f, 0.18f, 0.060f);
        private static readonly Color SignalHaloInner =
            new Color(3.4f, 1.65f, 0.38f, 0.16f);
        private static readonly Color SignalHaloOuter =
            new Color(2.0f, 0.95f, 0.22f, 0.035f);

        /// <param name="buildCollision">
        /// Whether the lamp poles get their blocking boxes. True for the
        /// City, where a lamp is something you walk into. False for the
        /// view through the Home balcony window, which is scenery on the
        /// far side of a facade the player can never reach - colliders
        /// there cost physics for nothing and can fence off the balcony
        /// itself.
        /// </param>
        public static CityNightWorldResult Build(
            Transform parent,
            CityNightFixturePlan plan,
            IReadOnlyList<BarEntrance> bars,
            bool buildCollision = true,
            CityEastExitPlan eastExit = null,
            CityLayout cityLayout = null)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (bars == null)
            {
                throw new ArgumentNullException(nameof(bars));
            }

            if ((eastExit != null && eastExit.IsEnabled) || cityLayout != null)
            {
                // The first valley mast is another location in the existing
                // street pool. Its shell, bulb, halo and lifetime follow the
                // same owner as every city lamp; no fixed Light is added.
                var lamps = new List<StreetLampDescriptor>(plan.StreetLamps);
                if (eastExit != null && eastExit.IsEnabled)
                    foreach (CityEastRoadProfile.Lamp lamp in eastExit.RoadProfile.Lamps)
                        if (lamp.real)
                            lamps.Add(new StreetLampDescriptor(default, 0f, StreetLampSide.Right,
                                eastExit.RoadEnd + lamp.Position, lamp.Forward));
                if (cityLayout != null) AppendHillsideLamps(cityLayout, lamps);
                plan = new CityNightFixturePlan(lamps, new List<TrafficSignalDescriptor>(plan.TrafficSignals));
            }

            Transform root = new GameObject("Night Street Furniture").transform;
            root.SetParent(parent, false);
            Material emissiveMaterial = CityNightResources.EmissiveMaterial;
            CityMiscAssetProvider miscProvider =
                CityMiscAssetProvider.Load();

            var lampAnchors =
                new List<Transform>(plan.StreetLamps.Count);
            var lampChunks =
                new Dictionary<LampChunkCoordinate, LampChunkGeometry>();
            for (int index = 0; index < plan.StreetLamps.Count; index++)
            {
                StreetLampDescriptor descriptor =
                    plan.StreetLamps[index];
                lampAnchors.Add(CreateStreetLampAnchor(
                    root,
                    descriptor,
                    index));
                AddStreetLampGeometry(
                    lampChunks,
                    descriptor,
                    miscProvider);
                // Not a child of the anchor: the anchors stay bare
                // teleport targets for the pool, a contract the night
                // presentation test pins.
                CityLightHalo.CreateNightRegistered(
                    root,
                    descriptor.Position +
                    (Quaternion.LookRotation(
                         descriptor.Forward,
                         Vector3.up) *
                     new Vector3(0f, 5.00f, 1.07f)),
                    LampHaloInnerSize,
                    LampHaloOuterSize,
                    LampHaloInner,
                    LampHaloOuter);
            }

            var streetLampBulbRenderers =
                new List<Renderer>(lampChunks.Count);
            BuildStreetLampChunks(
                root,
                lampChunks,
                emissiveMaterial,
                streetLampBulbRenderers,
                buildCollision);
            var trafficSignals = BuildTrafficSignals(
                root,
                plan.TrafficSignals,
                emissiveMaterial,
                miscProvider);
            var barLightPositions = new List<Vector3>(bars.Count);
            for (int index = 0; index < bars.Count; index++)
            {
                Vector3 position = bars[index].transform.position;
                position.y += 1.63f;
                barLightPositions.Add(position);
            }

            return new CityNightWorldResult(
                root.gameObject,
                plan,
                lampAnchors,
                trafficSignals,
                barLightPositions,
                streetLampBulbRenderers,
                LampGlow);
        }

        // Reuse the municipal bulb geometry, day floor and moving pool. Place poles
        // at the outside of the paving; never consume a stair or a doorway as an anchor.
        internal static void AppendHillsideLamps(CityLayout layout, List<StreetLampDescriptor> lamps) =>
            lamps.AddRange(HillsideLampPlans.GetValue(layout, city => CitySectorArchive.CanRead(city)
                ? new List<StreetLampDescriptor>(CitySectorFixtures.ReadNight(CitySectorFixtures.HillsideLights).StreetLamps)
                : CreateHillsideLamps(city)));

        private static List<StreetLampDescriptor> CreateHillsideLamps(CityLayout layout)
        {
            var lamps = new List<StreetLampDescriptor>();
            var roads = CityHillsideStreetPlan.ForLayout(layout).Routes;
            if (roads.Count == 0) return lamps;
            var access = CityHillsideAccessPlan.ForLayout(layout);
            foreach (var road in roads)
            foreach (var stair in access.Shortcuts)
            {
                if (stair.Bank != road.Bank) continue;
                for (int end = 0; end < 2; end++)
                {
                    Vector3 gate = stair.RouteWorld[end == 0 ? 0 : stair.RouteWorld.Count - 1];
                    float side = end == 0 ? 1f : -1f;
                    var foot = new Vector2(gate.x + side * (CityHillsideShortcut.Width * .5f + 1.1f), gate.z + side * .32f);
                    if (road.TrySampleTop(foot, out float y, out var kind) && kind == CityStreetSupportKind.Sidewalk)
                    {
                        Vector3 intoFlight = stair.RouteWorld[end == 0 ? 2 : stair.RouteWorld.Count - 3];
                        Add(new Vector3(foot.x, y, foot.y), new Vector3(-side, 0, side).normalized,
                            Vector3.Lerp(gate, intoFlight, .65f));
                    }
                }
            }
            var shared = access.SharedCourt;
            if (shared != null)
            {
                // An ordinary street lamp at each turn carries the route into the
                // open court beyond the covered doorway. The outer corners are
                // outside both connecting flights and stay clear of the walker.
                int turnIndex = 0;
                foreach (var floor in shared.Floors)
                {
                    if (Mathf.Abs(floor.Size.x - CityTerracePilotPlan.LandingSize) > .01f ||
                        Mathf.Abs(floor.Size.y - CityTerracePilotPlan.LandingSize) > .01f) continue;
                    Vector3 corner = (turnIndex++ == 0 ? new Vector3(-1,0,-1) : new Vector3(1,0,1));
                    Vector3 foot = floor.Center + corner * .80f;
                    // The source stays on its original pole, but looks along
                    // the flight rather than across an imaginary level street.
                    Vector3 target = floor.Center;
                    foreach (var flight in shared.Flights)
                        if (Vector3.Distance(flight.Start, floor.Center) < 4f ||
                            Vector3.Distance(flight.End, floor.Center) < 4f)
                        {
                            target = Vector3.Lerp(flight.Start, flight.End, .5f);
                            break;
                        }
                    Add(foot, -corner.normalized, target);
                }
            }
            var quarter = CityHillsideQuarterPlan.ForLayout(layout);
            foreach (var bridge in quarter.Bridges)
            {
                // A lamp at each landfall silhouettes the parapet without
                // illuminating the entire cut. Use the common municipal pool.
                var deck = bridge.DeckBounds;
                foreach (int side in new[] { -1, 1 })
                {
                    float x = (side < 0 ? deck.xMin : deck.xMax) + side * 1.4f;
                    var link = bridge.Link;
                    if (side < 0 && link.Id == "summit" && layout.HasSummitHome)
                    {
                        // Keep the same lamp on the landfall but leave the full
                        // door apron and an approaching capsule clear of its plinth.
                        float poleRadius = CityStaticCollisionBuilder.CreateLowerPoleBounds(Vector3.zero).extents.x;
                        x = Mathf.Min(x, layout.SummitHome.ApproachBounds.xMin -
                            poleRadius - CityPedestrianPlanner.AgentRadius - .10f);
                    }
                    Add(new Vector3(x, link.PavementTopAt(x), deck.center.y + side * 4.68f),
                        new Vector3(0,0,-side), new Vector3(x,
                            link.PavementTopAt(x), deck.center.y + side * 3.8f));
                }
            }
            foreach (var link in quarter.Links)
            {
                bool crest = link.Id == "summit";
                Vector3 turn = shared.RouteWorld[crest ? shared.RouteWorld.Count - 1 : 0];
                var entry = new Vector3(turn.x + 2.4f, link.PavementTopAt(turn.x + 2.4f), turn.z + (crest ? -.32f : .32f));
                Add(entry, Vector3.ProjectOnPlane(turn - entry, Vector3.up).normalized, turn);
                // The street is east-west; service both sides alternately.
                int stations = Mathf.Max(1, Mathf.RoundToInt((link.EastGateWorld.x - link.WestGateWorld.x) / HillsideLampSpacing));
                for (int i = 0; i < stations; i++)
                {
                    bool north = (i & 1) == 0;
                    var walk = north ? link.NorthSidewalk : link.SouthSidewalk;
                    float x = Mathf.Lerp(walk[0].x, walk[walk.Count - 1].x, (i + .5f) / stations);
                    if (!link.TrySampleStreetLampBase(x, north, out Vector3 foot)) continue;
                    Vector3 forward = north ? Vector3.back : Vector3.forward;
                    // A broad downward beam serves both directions of the footway.
                    Add(foot, forward, foot + forward * 1.07f);
                }
            }

            if (RidgeKioskSitePlan.TryCreate(layout, out var kiosk) && kiosk.StreetLamp is { } streetLamp)
                lamps.Add(streetLamp);

            AppendHillsideRoadRows(layout, roads, kiosk, lamps);
            // The upper lamp still serves the crosswalk. Split the pool of light
            // between the kerb and the first return slab, without an extra source.
            foreach (var walk in RidgeFootPlan.For(layout))
            {
                if (!walk.Upper) continue;
                float best = 10f;
                int nearest = -1;
                for (int i = 0; i < lamps.Count; i++)
                {
                    float distance = Vector3.Distance(lamps[i].Position, walk.Entrance);
                    if (distance >= best) continue;
                    nearest = i;
                    best = distance;
                }
                if (nearest < 0) continue;
                var lamp = lamps[nearest];
                lamps[nearest] = new StreetLampDescriptor(lamp.Edge, lamp.EdgeT, lamp.Side, lamp.Position,
                    lamp.Forward, Vector3.Lerp(lamp.LightTarget ?? lamp.Position, walk.Entrance, .52f), lamp.Purpose);
            }
            if (RidgeParkingPlan.ForLayout(layout) is { } parking)
            {
                lamps.RemoveAll(lamp => parking.Entrance.Contains(new Vector2(lamp.Position.x, lamp.Position.z)));
                lamps.AddRange(parking.Lamps);
            }
            return lamps;

            void Add(Vector3 foot, Vector3 forward, Vector3? target = null)
            {
                for (int i = 0; i < lamps.Count; i++)
                    if ((lamps[i].Position - foot).sqrMagnitude < 36f) return;
                lamps.Add(new StreetLampDescriptor(default, 0f, StreetLampSide.Right, foot, forward,
                    target ?? foot + forward * 2.5f));
            }
        }

        private static void AppendHillsideRoadRows(CityLayout layout, IReadOnlyList<CityHillsideStreetRoute> roads,
            RidgeKioskSitePlan kiosk, List<StreetLampDescriptor> lamps)
        {
            var clearance = CityBusPlatformClearance.ForLayout(layout);
            var furniture = CityHillsideFurniturePlan.ForLayout(layout);
            var reserved = new List<Rect>(furniture.BusReservations);
            // The arriving capsule projects past the last stair tread onto the pavement.
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            foreach (var transfer in CityHillsideAccessPlan.ForLayout(layout).Transfers)
                reserved.Add(Rect.MinMaxRect(transfer.Bounds.xMin - radius, transfer.Bounds.yMin - radius,
                    transfer.Bounds.xMax + radius, transfer.Bounds.yMax + radius));
            foreach (var walk in RidgeFootPlan.For(layout)) reserved.AddRange(walk.Reservations);
            foreach (var item in furniture.Placements) reserved.Add(item.AccessBounds);
            foreach (var detail in CityHillsideSiteDetails.ForLayout(layout)) reserved.Add(detail.Bounds);
            foreach (var pocket in CityHillsideBenchPocketPlan.ForLayout(layout).Pockets)
            {
                reserved.Add(pocket.LampFootprint);
                foreach (var surface in pocket.SurfacePolygons) reserved.Add(CityRoadPolygon.Bounds(surface));
            }
            foreach (var approach in CityPawnshopDescentPlan.ForLayout(layout).ApproachPolygons)
                reserved.Add(CityRoadPolygon.Bounds(approach));
            if (kiosk != null)
            {
                reserved.Add(kiosk.Bounds);
                reserved.Add(kiosk.Apron);
            }

            float halfPole = CityStaticCollisionBuilder.CreateLowerPoleBounds(Vector3.zero).extents.x;
            foreach (var road in roads)
            {
                float length = road.Path.Length;
                int stations = Mathf.Max(1, Mathf.RoundToInt(length / HillsideLampSpacing));
                float pitch = length / stations;
                var side = StreetLampSide.Left;
                float previous = -pitch * .5f;
                for (int station = 0; station < stations; station++)
                {
                    float nominal = (station + .5f) * pitch;
                    // The neighbouring station also guides the search so one
                    // blocked socket does not bunch up the next two poles.
                    float preferred = (nominal + previous + pitch) * .5f;
                    for (int step = 0; step <= 36; step++)
                    {
                        float shift = ((step + 1) / 2) * (step % 2 == 0 ? -.5f : .5f);
                        float distance = preferred + shift;
                        if (Mathf.Abs(distance - nominal) > pitch * .5f - 1f || distance - previous < pitch * .6f ||
                            !road.TrySampleStreetLamp(distance, side, out var foot, out var target)) continue;
                        Rect footprint = new(foot.x - halfPole, foot.z - halfPole, 2f * halfPole, 2f * halfPole);
                        if (!clearance.IsStaticFootprintClear(footprint) ||
                            reserved.Exists(area => area.Overlaps(footprint)) ||
                            kiosk?.Court?.Overlaps(footprint) == true ||
                            lamps.Exists(lamp => (lamp.Position - foot).sqrMagnitude < 9f)) continue;
                        Vector3 forward = Vector3.ProjectOnPlane(target - foot, Vector3.up).normalized;
                        lamps.Add(new StreetLampDescriptor(default, distance / length, side, foot, forward, target));
                        side = side == StreetLampSide.Left ? StreetLampSide.Right : StreetLampSide.Left;
                        previous = distance;
                        break;
                    }
                }
            }
        }

        private static Transform CreateStreetLampAnchor(
            Transform parent,
            StreetLampDescriptor descriptor,
            int index)
        {
            Quaternion rotation = Quaternion.LookRotation(
                descriptor.Forward,
                Vector3.up);
            Transform anchor = new GameObject(
                (descriptor.Purpose == StreetLampPurpose.Parking ? RidgeParkingPlan.LampAnchorPrefix : "Street Lamp Anchor ") +
                (index + 1)).transform;
            anchor.SetParent(parent, false);
            anchor.localPosition =
                descriptor.Position +
                (rotation * (StreetBulbCenter - Vector3.up * StreetLightBelowBulb));
            anchor.localRotation = rotation;
            if (descriptor.LightTarget.HasValue)
            {
                Vector3 aim = descriptor.LightTarget.Value - anchor.localPosition;
                if (aim.y < -.1f) anchor.localRotation = Quaternion.LookRotation(aim, Vector3.up);
            }
            return anchor;
        }

        private static void AddStreetLampGeometry(
            IDictionary<LampChunkCoordinate, LampChunkGeometry> chunks,
            StreetLampDescriptor descriptor,
            CityMiscAssetProvider provider)
        {
            LampChunkCoordinate coordinate =
                LampChunkCoordinate.FromPosition(descriptor.Position);
            if (!chunks.TryGetValue(
                    coordinate,
                    out LampChunkGeometry geometry))
            {
                geometry = new LampChunkGeometry();
                chunks.Add(coordinate, geometry);
            }

            Quaternion rotation = Quaternion.LookRotation(
                descriptor.Forward,
                Vector3.up);
            Vector3 origin = coordinate.Origin;
            if (TryGetImportedParts(
                    provider,
                    CityMiscKind.StreetLampShell,
                    out List<CityMiscMeshPart> fixtureParts) &&
                fixtureParts.Count == 1 &&
                fixtureParts[0].Role == CityMiscMeshRole.Fixture)
            {
                geometry.FixtureMeshes.Add(new RuntimeMeshPlacement(
                    fixtureParts[0].Mesh,
                    descriptor.Position - origin,
                    rotation));
            }
            else
            {
                // Asset setup and Home test fixtures are allowed to lag a
                // catalog wave. Keep the old shell as a deliberate fallback;
                // the bulb, halo, pooled-light anchor and collider never move.
                geometry.FixtureBoxes.Add(CreateLampBox(
                    descriptor.Position,
                    rotation,
                    origin,
                    new Vector3(0f, 2.65f, 0f),
                    new Vector3(0.14f, 5.30f, 0.14f)));
                geometry.FixtureBoxes.Add(CreateLampBox(
                    descriptor.Position,
                    rotation,
                    origin,
                    new Vector3(0f, 5.22f, 0.48f),
                    new Vector3(0.15f, 0.15f, 1.12f)));
                geometry.FixtureBoxes.Add(CreateLampBox(
                    descriptor.Position,
                    rotation,
                    origin,
                    new Vector3(0f, 5.12f, 1.06f),
                    new Vector3(0.62f, 0.20f, 0.54f)));
            }
            geometry.BulbBoxes.Add(CreateLampBox(
                descriptor.Position,
                rotation,
                origin,
                StreetBulbCenter,
                new Vector3(0.38f, 0.15f, 0.35f)));
            geometry.CollisionBoxes.Add(
                CityStaticCollisionBuilder.CreateLowerPoleBounds(
                    descriptor.Position - origin));
        }

        private static Bounds CreateLampBox(
            Vector3 fixturePosition,
            Quaternion fixtureRotation,
            Vector3 chunkOrigin,
            Vector3 localCenter,
            Vector3 localSize)
        {
            Vector3 right = fixtureRotation * Vector3.right;
            Vector3 up = fixtureRotation * Vector3.up;
            Vector3 forward = fixtureRotation * Vector3.forward;
            Vector3 size =
                (Absolute(right) * localSize.x) +
                (Absolute(up) * localSize.y) +
                (Absolute(forward) * localSize.z);
            Vector3 center =
                fixturePosition +
                (fixtureRotation * localCenter) -
                chunkOrigin;
            return new Bounds(center, size);
        }

        private static void BuildStreetLampChunks(
            Transform parent,
            IDictionary<LampChunkCoordinate, LampChunkGeometry> chunks,
            Material emissiveMaterial,
            ICollection<Renderer> bulbRenderers,
            bool buildCollision)
        {
            var coordinates =
                new List<LampChunkCoordinate>(chunks.Keys);
            coordinates.Sort(LampChunkCoordinate.Compare);
            for (int index = 0; index < coordinates.Count; index++)
            {
                LampChunkCoordinate coordinate = coordinates[index];
                LampChunkGeometry geometry = chunks[coordinate];
                Transform chunk = new GameObject(
                    $"Street Lamp Chunk {coordinate.X} {coordinate.Z}")
                    .transform;
                chunk.SetParent(parent, false);
                chunk.localPosition = coordinate.Origin;

                if (buildCollision)
                {
                    CityStaticCollisionBuilder.AddBoxColliders(
                        chunk,
                        geometry.CollisionBoxes);
                }

                if (geometry.FixtureMeshes.Count > 0)
                {
                    RuntimePrimitiveFactory.CreateCombinedMeshes(
                        "Imported Street Lamp Fixtures",
                        chunk,
                        geometry.FixtureMeshes,
                        FixtureColor);
                }

                if (geometry.FixtureBoxes.Count > 0)
                {
                    RuntimePrimitiveFactory.CreateCombinedBoxes(
                        "Street Lamp Fixture Fallbacks",
                        chunk,
                        geometry.FixtureBoxes,
                        FixtureColor);
                }

                GameObject bulbs =
                    RuntimePrimitiveFactory.CreateCombinedBoxes(
                        "Street Lamp Bulbs",
                        chunk,
                        geometry.BulbBoxes,
                        LampGlow,
                        emissiveMaterial);
                var glass = bulbs.GetComponent<Renderer>();
                glass.renderingLayerMask |= Rendering.HangoverLightHistory.GlassRenderingLayer;
                bulbRenderers.Add(glass);
            }
        }

        private static Vector3 Absolute(Vector3 value)
        {
            return new Vector3(
                Mathf.Abs(value.x),
                Mathf.Abs(value.y),
                Mathf.Abs(value.z));
        }

        private static List<TrafficSignalController> BuildTrafficSignals(
            Transform parent,
            IReadOnlyList<TrafficSignalDescriptor> descriptors,
            Material emissiveMaterial,
            CityMiscAssetProvider miscProvider)
        {
            var controllers = new List<TrafficSignalController>(
                descriptors.Count / 2);
            int descriptorIndex = 0;
            while (descriptorIndex < descriptors.Count)
            {
                Vector2Int node =
                    descriptors[descriptorIndex].IntersectionNode;
                Transform intersection = new GameObject(
                    $"Traffic Signal Intersection {node.x}-{node.y}").transform;
                intersection.SetParent(parent, false);
                var amberLenses = new List<Renderer>(2);
                var amberHalos = new List<CityLightHalo>(2);
                float phase01 =
                    descriptors[descriptorIndex].BlinkPhase01;

                while (descriptorIndex < descriptors.Count &&
                       descriptors[descriptorIndex].IntersectionNode == node)
                {
                    TrafficSignalVisual visual = BuildTrafficSignalHead(
                        intersection,
                        descriptors[descriptorIndex],
                        emissiveMaterial,
                        miscProvider);
                    amberLenses.Add(visual.Lens);
                    amberHalos.Add(visual.Halo);
                    descriptorIndex++;
                }

                TrafficSignalController controller =
                    intersection.gameObject.AddComponent<
                        TrafficSignalController>();
                controller.Initialize(
                    amberLenses,
                    amberHalos,
                    phase01 * TrafficSignalController.BlinkPeriod);
                controllers.Add(controller);
            }

            return controllers;
        }

        private static TrafficSignalVisual BuildTrafficSignalHead(
            Transform parent,
            TrafficSignalDescriptor descriptor,
            Material emissiveMaterial,
            CityMiscAssetProvider miscProvider)
        {
            Transform signal = new GameObject(
                $"Traffic Signal {descriptor.PairIndex + 1}").transform;
            signal.SetParent(parent, false);
            signal.localPosition = descriptor.Position;
            signal.localRotation = Quaternion.LookRotation(
                descriptor.Forward,
                Vector3.up);
            CityStaticCollisionBuilder.AddLowerPoleCollider(signal);

            if (!TryBuildTrafficSignalShell(signal, miscProvider))
            {
                RuntimePrimitiveFactory.CreateCylinder(
                    "Signal Pole",
                    signal,
                    new Vector3(0f, 1.28f, 0f),
                    new Vector3(0.075f, 1.28f, 0.075f),
                    FixtureColor,
                    false);
                RuntimePrimitiveFactory.CreateBox(
                    "Signal Housing",
                    signal,
                    new Vector3(0f, 2.55f, 0.06f),
                    new Vector3(0.50f, 1.02f, 0.28f),
                    SignalHousing,
                    false);
            }

            RuntimePrimitiveFactory.CreateBox(
                "Red Lens",
                signal,
                new Vector3(0f, 2.86f, 0.22f),
                new Vector3(0.30f, 0.24f, 0.10f),
                SignalRed,
                emissiveMaterial,
                false);
            GameObject amber = RuntimePrimitiveFactory.CreateBox(
                "Amber Lens",
                signal,
                new Vector3(0f, 2.55f, 0.20f),
                new Vector3(0.30f, 0.24f, 0.10f),
                SignalAmber,
                emissiveMaterial,
                false);
            RuntimePrimitiveFactory.CreateBox(
                "Green Lens",
                signal,
                new Vector3(0f, 2.24f, 0.22f),
                new Vector3(0.30f, 0.24f, 0.10f),
                SignalGreen,
                emissiveMaterial,
                false);

            GameObject haloObject = new GameObject("Amber Fog Halo");
            haloObject.transform.SetParent(amber.transform, false);
            CityLightHalo halo =
                haloObject.AddComponent<CityLightHalo>();
            halo.Initialize(
                CityNightResources.AtmosphereMaterial,
                0.34f,
                0.82f,
                SignalHaloInner,
                SignalHaloOuter);
            return new TrafficSignalVisual(
                amber.GetComponent<Renderer>(),
                halo);
        }

        private static bool TryBuildTrafficSignalShell(
            Transform parent,
            CityMiscAssetProvider provider)
        {
            if (!TryGetImportedParts(
                    provider,
                    CityMiscKind.TrafficSignalShell,
                    out List<CityMiscMeshPart> parts))
            {
                return false;
            }

            for (int index = 0; index < parts.Count; index++)
            {
                CityMiscMeshPart part = parts[index];
                RuntimePrimitiveFactory.CreateCombinedMeshes(
                    $"Imported Traffic Signal Shell {part.Role}",
                    parent,
                    new[]
                    {
                        new RuntimeMeshPlacement(
                            part.Mesh,
                            Vector3.zero,
                            Quaternion.identity)
                    },
                    ResolveTrafficSignalShellColor(part.Role));
            }

            return true;
        }

        private static Color ResolveTrafficSignalShellColor(
            CityMiscMeshRole role)
        {
            return role == CityMiscMeshRole.Fixture
                ? FixtureColor
                : SignalHousing;
        }

        private static bool TryGetImportedParts(
            CityMiscAssetProvider provider,
            CityMiscKind kind,
            out List<CityMiscMeshPart> parts)
        {
            parts = null;
            if (provider == null ||
                !CityMiscAssetProvider.Supports(kind))
            {
                return false;
            }

            try
            {
                int partCount = CityMiscAssetProvider.GetPartCount(kind);
                if (partCount < 1)
                {
                    return false;
                }

                var result = new List<CityMiscMeshPart>(partCount);
                for (int index = 0; index < partCount; index++)
                {
                    CityMiscMeshPart part = provider.GetPartOrThrow(
                        kind,
                        0,
                        index);
                    if (part.Mesh == null)
                    {
                        return false;
                    }

                    result.Add(part);
                }

                parts = result;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private readonly struct TrafficSignalVisual
        {
            public TrafficSignalVisual(
                Renderer lens,
                CityLightHalo halo)
            {
                Lens = lens;
                Halo = halo;
            }

            public Renderer Lens { get; }
            public CityLightHalo Halo { get; }
        }

        private readonly struct LampChunkCoordinate :
            IEquatable<LampChunkCoordinate>
        {
            public LampChunkCoordinate(int x, int z)
            {
                X = x;
                Z = z;
            }

            public int X { get; }
            public int Z { get; }
            public Vector3 Origin =>
                new Vector3(
                    X * LampSpatialChunkSize,
                    0f,
                    Z * LampSpatialChunkSize);

            public bool Equals(LampChunkCoordinate other)
            {
                return X == other.X && Z == other.Z;
            }

            public override bool Equals(object obj)
            {
                return obj is LampChunkCoordinate other &&
                       Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (X * 397) ^ Z;
                }
            }

            public static LampChunkCoordinate FromPosition(
                Vector3 position)
            {
                return new LampChunkCoordinate(
                    Mathf.FloorToInt(
                        position.x / LampSpatialChunkSize),
                    Mathf.FloorToInt(
                        position.z / LampSpatialChunkSize));
            }

            public static int Compare(
                LampChunkCoordinate left,
                LampChunkCoordinate right)
            {
                int zComparison = left.Z.CompareTo(right.Z);
                return zComparison != 0
                    ? zComparison
                    : left.X.CompareTo(right.X);
            }
        }

        private sealed class LampChunkGeometry
        {
            public List<RuntimeMeshPlacement> FixtureMeshes { get; } =
                new List<RuntimeMeshPlacement>();
            public List<Bounds> FixtureBoxes { get; } =
                new List<Bounds>();
            public List<Bounds> BulbBoxes { get; } =
                new List<Bounds>();
            public List<Bounds> CollisionBoxes { get; } =
                new List<Bounds>();
        }
    }
}
