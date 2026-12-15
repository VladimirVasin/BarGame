using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityChurchPlanningTests
    {
        private const float Tolerance = 0.001f;

        [Test]
        [Category("CityChurch")]
        public void DefaultBlueprint_SplitsChurchFromEastYardWithoutMovingCity()
        {
            CityGenerationSettings settings =
                CityGenerationSettings.Default;
            CityBlueprint blueprint = CityBlueprintCatalog.Default;

            Assert.That(
                blueprint.TryGetArea(
                    CityChurchPlanner.DefaultAreaId,
                    out CityAreaPlacement church),
                Is.True);
            Assert.That(
                church.Cells,
                Is.EquivalentTo(Cells(new RectInt(13, 2, 4, 2))));
            Assert.That(
                church.Definition.Archetype,
                Is.EqualTo(CityDistrictKind.Church));
            Assert.That(
                church.Definition.Feature,
                Is.EqualTo(CityAreaFeatureKind.Church));
            Assert.That(
                church.Cells.All(cell => !blueprint.CreatesLot(cell)),
                Is.True);

            Assert.That(
                blueprint.TryGetArea(
                    "yard-east",
                    out CityAreaPlacement yard),
                Is.True);
            Assert.That(
                yard.Cells,
                Is.EquivalentTo(Cells(new RectInt(13, 4, 4, 4))));
            Assert.That(
                blueprint.TryGetArea(
                    "cemetery",
                    out CityAreaPlacement cemetery),
                Is.True);
            Assert.That(
                cemetery.Cells,
                Is.EquivalentTo(Cells(new RectInt(13, 0, 3, 2))));
            Assert.That(blueprint.Cells, Has.Count.EqualTo(248));

            CityLayout layout = CityLayoutGenerator.Generate(
                blueprint,
                settings,
                GameSessionState.DefaultCitySeed);
            Assert.That(layout.BuildingLots, Has.Count.EqualTo(144));
            Assert.That(layout.BlockCount, Is.EqualTo(new Vector2Int(17, 14)));
            Assert.DoesNotThrow(layout.ValidateOrThrow);
        }

        [Test]
        [Category("CityChurch")]
        public void DefaultPlan_UsesSouthernWestStreetAndModelContract()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan plan = CityChurchPlanner.Create(layout);

            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.Cells, Has.Count.EqualTo(8));
            Assert.That(plan.Access.Cell, Is.EqualTo(new Vector2Int(13, 2)));
            Assert.That(
                plan.Access.FrontageEdge,
                Is.EqualTo(new RoadEdge(
                    new Vector2Int(13, 2),
                    new Vector2Int(13, 3))));
            Assert.That(
                plan.Access.StreetSideDirection,
                Is.EqualTo(Vector2Int.left));
            Assert.That(
                layout.GetPathKind(plan.Access.FrontageEdge),
                Is.EqualTo(CityPathKind.Street));
            Assert.That(plan.Access.OutwardNormal, Is.EqualTo(Vector3.right));

            // The authored basilica is 23 x 32 x 44 m; the City places
            // that same prefab shrunk, so the town keeps a church it can
            // be looked at from its own pavement.
            Assert.That(
                new Vector3(
                    CityChurchPlanner.SourceModelWidth,
                    CityChurchPlanner.SourceModelHeight,
                    CityChurchPlanner.SourceModelLength),
                Is.EqualTo(new Vector3(23f, 32f, 44f)));
            Assert.That(
                CityChurchPlanner.ExteriorModelScale,
                Is.LessThan(1f));
            Assert.That(
                CityChurchPlanner.ModelLocalSize,
                Is.EqualTo(
                    new Vector3(23f, 32f, 44f) *
                    CityChurchPlanner.ExteriorModelScale));
            Assert.That(
                Vector3.Distance(
                    plan.ModelRotation * Vector3.forward,
                    Vector3.left),
                Is.LessThan(Tolerance));
            Assert.That(plan.AltarDirection, Is.EqualTo(Vector3.right));
            Assert.That(
                plan.ModelFootprint.width,
                Is.EqualTo(CityChurchPlanner.ModelLength).Within(Tolerance));
            Assert.That(
                plan.ModelFootprint.height,
                Is.EqualTo(CityChurchPlanner.ModelWidth).Within(Tolerance));
            Assert.That(
                plan.ModelFootprint.yMin - plan.Grounds.yMin,
                Is.GreaterThanOrEqualTo(
                    CityChurchPlanner.MinimumCemeteryClearance - Tolerance));
            Assert.That(
                plan.CemeteryClearance,
                Is.GreaterThanOrEqualTo(
                    CityChurchPlanner.MinimumCemeteryClearance - Tolerance));
            Vector3 transformedEntranceAnchor = plan.ModelRootPosition +
                plan.ModelRotation *
                CityChurchPlanner.ExteriorEntranceModelOffset;
            Assert.That(
                CityChurchPlanner.ExteriorEntranceAnchorLocalPosition,
                Is.EqualTo(new Vector3(0f, 0f, 22.05f)));
            Assert.That(
                CityChurchPlanner.ExteriorEntranceModelOffset,
                Is.EqualTo(
                    new Vector3(0f, 0f, 22.05f) *
                    CityChurchPlanner.ExteriorModelScale));
            Assert.That(
                new Vector2(
                    plan.DoorGroundPosition.x,
                    plan.DoorGroundPosition.z),
                Is.EqualTo(new Vector2(
                    transformedEntranceAnchor.x,
                    transformedEntranceAnchor.z)));
            Assert.That(
                plan.DoorGroundPosition.z,
                Is.EqualTo(plan.ModelFootprint.center.y).Within(Tolerance));
            // The nave is laid on the frontage's axis, so the walk in
            // from the street is straight rather than a dog-leg across
            // the forecourt.
            Assert.That(
                plan.DoorGroundPosition.z,
                Is.EqualTo(plan.ReturnPosition.z).Within(Tolerance));
            // Leaving the church stands the hero on its own forecourt,
            // a stride in from the frontage: the access point itself is
            // on the street's outer edge, where the pavement is still
            // two decimetres above the church ground.
            Assert.That(
                plan.ReturnPosition,
                Is.EqualTo(new Vector3(
                    plan.Access.Center.x +
                    CityChurchPlanner.CityReturnInsetFromFrontage,
                    plan.GroundTopY + PlayerFactory.GroundedRootOffset,
                    plan.Access.Center.z)));
            Assert.That(
                plan.ApproachBounds.Contains(new Vector2(
                    plan.ReturnPosition.x,
                    plan.ReturnPosition.z)),
                Is.True);
            Assert.That(
                plan.ApproachBounds.Contains(new Vector2(
                    plan.DoorDockPosition.x,
                    plan.DoorDockPosition.z)),
                Is.True);
            Assert.That(
                plan.DoorAction.InteractionPosition,
                Is.EqualTo(plan.InteractionPosition));
            Assert.That(
                plan.DoorAction.EntryRootPosition,
                Is.EqualTo(plan.DoorDockPosition));
            Assert.That(
                plan.DoorAction.EntryFacingDirection,
                Is.EqualTo(plan.AltarDirection));
            Assert.DoesNotThrow(
                () => CityChurchPlanner.ValidateOrThrow(layout, plan));
        }

        /// <summary>
        /// The forecourt paving carries no collider, so a dock measured
        /// from its top stands where nobody can. The door action refuses
        /// an entry pose further than InteractionVerticalTolerance from
        /// the hero's own root, so four centimetres of decorative slab
        /// is the whole difference between a door that opens and a
        /// prompt that does nothing when it is pressed.
        /// </summary>
        [Test]
        [Category("CityChurch")]
        public void DoorDock_StandsOnTheAuthoredThresholdRamp()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan plan = CityChurchPlanner.Create(layout);

            CitySurfaceDescriptor ground = layout.Surfaces.First(surface =>
                surface.Kind == CitySurfaceKind.ChurchGround);
            float standing =
                ground.PhysicalTopY + PlayerFactory.GroundedRootOffset;

            Assert.That(
                plan.GroundTopY,
                Is.EqualTo(ground.PhysicalTopY).Within(Tolerance));
            Assert.That(
                plan.DoorDockPosition.y,
                Is.EqualTo(standing + Mathf.Lerp(
                    CityChurchPlanner.FoundationTopAboveGround,
                    CityChurchPlanner.ApproachSurfaceTopAboveGround,
                    CityChurchPlanner.DoorDockOutwardDistance / CityChurchWorldBuilder.DoorThresholdDepth))
                    .Within(Tolerance),
                "The door action docks on the actual sloped sill, while the return stays on the forecourt.");
            Assert.That(
                plan.ReturnPosition.y,
                Is.EqualTo(standing).Within(
                    PlayerMotor.InteractionVerticalTolerance));
            Assert.That(
                CityChurchPlanner.ApproachSurfaceTopAboveGround,
                Is.LessThan(PlayerFactory.GroundedRootOffset),
                "Collider-free paving must stay under the controller's " +
                "own skin, or the hero visibly wades through it.");

            // Standing at the dock, the hero's whole capsule has to be
            // inside the forecourt rather than balanced on its lip.
            Assert.That(
                plan.ApproachBounds.xMin +
                CityGroundTraversalPlanner.MaximumAgentRadius,
                Is.LessThanOrEqualTo(plan.DoorDockPosition.x));
            Assert.That(
                plan.ApproachBounds.xMax -
                CityGroundTraversalPlanner.MaximumAgentRadius,
                Is.GreaterThanOrEqualTo(plan.DoorDockPosition.x));
            Assert.That(
                Vector3.Distance(
                    plan.DoorDockPosition,
                    plan.InteractionPosition) -
                Mathf.Abs(
                    plan.DoorDockPosition.y -
                    plan.InteractionPosition.y),
                Is.LessThan(Tolerance),
                "The City's ordinary doors put the dock and the prompt " +
                "at one point; the church now does too.");
        }

        [Test]
        [Category("CityChurch")]
        public void DefaultPlan_UsesTypedWalkableGroundAndMapRegion()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan plan = CityChurchPlanner.Create(layout);
            CitySurfaceDescriptor[] surfaces = layout.Surfaces
                .Where(surface =>
                    surface.Feature == CityAreaFeatureKind.Church)
                .ToArray();

            Assert.That(surfaces, Has.Length.EqualTo(8));
            Assert.That(
                surfaces.All(surface =>
                    surface.Kind == CitySurfaceKind.ChurchGround &&
                    surface.IsWalkable),
                Is.True);
            RoadWalkableArea walkable =
                RoadWalkableArea.FromLayout(layout);
            Assert.That(
                walkable.Contains(
                    plan.ReturnPosition,
                    CityGroundTraversalPlanner.MaximumAgentRadius),
                Is.True);
            Assert.That(
                walkable.Contains(
                    plan.DoorDockPosition,
                    CityGroundTraversalPlanner.MaximumAgentRadius),
                Is.True);

            CityMapAreaRegion region = CityMapAreaOverlayBuilder
                .Create(layout)
                .Single(candidate =>
                    candidate.Feature == CityAreaFeatureKind.Church);
            Assert.That(region.AreaId, Is.EqualTo("church"));
            Assert.That(region.LandBounds, Has.Count.EqualTo(8));
            Assert.That(region.WaterBounds, Is.Empty);
            Assert.That(region.Gates, Has.Count.EqualTo(1));
            Assert.That(region.IsUrban, Is.False);
        }

        [Test]
        [Category("CityChurch")]
        [Category("CityChurchCourtyard")]
        public void GardenGrade_JoinsNorthYardAndClosesOnlyRealBoundaries()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan church = CityChurchPlanner.Create(layout);
            CitySurfaceDescriptor[] grounds = layout.Surfaces.Where(
                surface => surface.Kind == CitySurfaceKind.ChurchGround)
                .ToArray();
            RoadWalkableArea walkable = RoadWalkableArea.FromLayout(layout);

            // The complete occupied garden, including bench approaches,
            // remains level; the reserve behind it pays for the grade.
            for (float x = 0.5f; x <= 44f; x += 2.5f)
            {
                for (float z = 0.5f; z <= 38f; z += 2.5f)
                {
                    Vector2 point = church.Grounds.min + new Vector2(x, z);
                    Assert.That(CityTerrainSurfacePlan.TrySampleGroundTop(
                        layout, point, out float top, out _), Is.True);
                    Assert.That(top, Is.EqualTo(church.GroundTopY)
                        .Within(Tolerance));
                }
            }

            CitySurfaceDescriptor[] north = grounds.Where(surface =>
                Mathf.Abs(surface.WorldBounds.yMax - church.Grounds.yMax) <
                Tolerance).ToArray();
            Assert.That(north, Has.Length.EqualTo(4));
            foreach (CitySurfaceDescriptor surface in north)
            {
                CitySurfaceDescriptor neighbour = layout.Surfaces.Single(
                    candidate => candidate.Cell == surface.Cell + Vector2Int.up);
                for (int sample = 0; sample <= 8; sample++)
                {
                    Vector2 point = new Vector2(Mathf.Lerp(
                        surface.WorldBounds.xMin, surface.WorldBounds.xMax,
                        sample / 8f), church.Grounds.yMax);
                    float top = CityTerrainSurfacePlan.SampleTop(layout,
                        surface, point);
                    Assert.That(top, Is.EqualTo(CityTerrainSurfacePlan
                        .SampleTop(layout, neighbour, point)).Within(Tolerance),
                        "The north seam must meet real terrain on both sides.");
                }
            }

            CityChurchCourtyardPlan garden = CityChurchCourtyardPlanner.Create(layout, church,
                CityChurchCemeteryPassagePlanner.Create(layout, church));
            Rect opening = ChurchGardenBorderPlan.GetNorthOpeningBounds(garden);
            const float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            CityEastExitPlan checkpoint = CityEastExitPlanner.Create(layout);
            bool reachesCheckpoint = checkpoint.IsEnabled &&
                opening.center.x >= checkpoint.ClosedGroundBounds.xMin &&
                opening.center.x <= checkpoint.ClosedGroundBounds.xMax;
            float accessibleEnd = reachesCheckpoint
                ? checkpoint.ClosedGroundBounds.yMin - radius
                : opening.yMax;
            for (float z = opening.yMin; z < accessibleEnd; z += .25f)
            {
                Vector3 entry = new Vector3(opening.center.x, church.GroundTopY, z);
                Assert.That(walkable.Contains(entry, radius), Is.True,
                    $"The north hedge opening must pass a capsule at {entry:F3}.");
            }
            if (reachesCheckpoint)
            {
                Vector3 behindFence = new Vector3(opening.center.x, church.GroundTopY, opening.yMax + radius);
                Assert.That(walkable.Contains(behindFence, radius), Is.False,
                    "The church garden must not bypass the eastern checkpoint fence.");
            }

            var fences = CityChurchGroundPlan.CreateFenceSpans(layout, church);
            Assert.That(fences, Is.Not.Empty);
            float openingMinimum = church.Access.Center.z -
                church.Access.Width * 0.5f;
            float openingMaximum = church.Access.Center.z +
                church.Access.Width * 0.5f;
            float eastLength = 0f;
            foreach (CityChurchGroundFenceSpan span in fences)
            {
                if (span.First.x - church.Grounds.xMin < 0.2f &&
                    span.Second.x - church.Grounds.xMin < 0.2f)
                {
                    Assert.That(span.Second.z + 0.09f <=
                        openingMinimum + Tolerance ||
                        span.First.z - 0.09f >= openingMaximum - Tolerance,
                        Is.True, "The sole west aperture stays fully clear.");
                }

                if (church.Grounds.xMax - span.First.x < 0.2f &&
                    church.Grounds.xMax - span.Second.x < 0.2f)
                {
                    eastLength += span.Second.z - span.First.z;
                }

                Assert.That(Mathf.Abs(span.First.z - church.Grounds.yMax) <
                    Tolerance && Mathf.Abs(span.Second.z -
                    church.Grounds.yMax) < Tolerance, Is.False,
                    "The healed northern seam must not acquire a fence.");
            }

            Assert.That(eastLength, Is.Zero, "No second iron fence behind the concrete.");
            var exit = CityEastExitPlanner.Create(layout);
            var cemetery = CityCemeteryPlanner.Create(layout);
            float line = cemetery.Grounds.xMax;
            float nextZ = church.Grounds.yMax;
            float level = exit.CheckpointPosition.y - CityEastExitPlan.RoadSurfaceLift;
            Assert.That(exit.Fences.Any(b => b.End == new Vector3(line, level, nextZ)), Is.True);
            foreach (var bay in exit.Fences.Where(b => b.End.z < church.Grounds.yMax))
            {
                Assert.That(bay.Start, Is.EqualTo(new Vector3(line, level, nextZ)));
                Assert.That(bay.End.x, Is.EqualTo(line));
                Assert.That(bay.End.y, Is.EqualTo(level));
                Assert.That(bay.End.z, Is.LessThan(nextZ));
                nextZ = bay.End.z;
            }
            Assert.That(nextZ, Is.LessThan(cemetery.Grounds.yMin));
            Assert.That(cemetery.Parts.Any(p => p.Kind == CityCemeteryPartKind.FenceRail &&
                p.Center.x > line - .5f), Is.False);
            Assert.That(walkable.Contains(new Vector3(line + 1f, level, church.Grounds.center.y)), Is.False);

            var owner = new GameObject("Church Garden Grade Test");
            try
            {
                GameObject built = CityChurchGroundWorldBuilder.Build(
                    owner.transform, layout);
                // ab602774: the drawn grass is cut out under the
                // courtyard paving while the collider keeps the whole
                // continuous terrain, so the two are different meshes
                // that follow the same sampled grade.
                Mesh skin = built.GetComponent<MeshFilter>().sharedMesh;
                Mesh collision =
                    built.GetComponent<MeshCollider>().sharedMesh;
                Assert.That(collision, Is.Not.Null);
                AssertFollowsSampledGrade(layout, grounds, skin, "drawn skin");
                AssertFollowsSampledGrade(layout, grounds, collision,
                    "collider");

                CityChurchCourtyardPlan courtyard =
                    CityChurchCourtyardPlanner.Create(layout, church,
                        CityChurchCemeteryPassagePlanner.Create(layout, church));
                int pavingCuts = 0;
                foreach (CityChurchCourtyardSurfaceDescriptor surface in
                    courtyard.Surfaces)
                {
                    Vector2 center = surface.Bounds.center;
                    if (surface.Kind == CityChurchCourtyardSurfaceKind.Lawn ||
                        !church.Grounds.Contains(center))
                    {
                        continue;
                    }

                    pavingCuts++;
                    Assert.That(CoversFromAbove(collision, center), Is.True,
                        "The collider keeps continuous terrain under the " +
                        $"paving at {center}.");
                    Assert.That(CoversFromAbove(skin, center), Is.False,
                        $"The drawn grass is cut out under the paving at " +
                        $"{center}.");
                }

                Assert.That(pavingCuts, Is.GreaterThan(0),
                    "The courtyard pays for the split skin with real paving.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        [Category("CityChurch")]
        public void WestFence_OpensAroundTheShelterStandingOnItsLine()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan church = CityChurchPlanner.Create(layout);
            float line = church.Grounds.xMin +
                (CityChurchGroundPlan.FenceThickness * 0.5f);
            // Grounding a stop moves nothing but its height, so the
            // routing plan carries the same footprints the game builds.
            Rect[] furniture = CityBusNetworkFurniture.Stops(CityDistrictBusPlanner.Create(layout))
                .Select(CityBusStopWorldBuilder.DescribeFurnitureFootprint)
                .ToArray();
            Rect[] straddling = furniture
                .Where(footprint =>
                    footprint.xMin <= line &&
                    footprint.xMax >= line &&
                    footprint.yMax >= church.Grounds.yMin &&
                    footprint.yMin <= church.Grounds.yMax)
                .ToArray();
            Assert.That(
                straddling,
                Has.Length.EqualTo(1),
                "A shelter set behind the kerb lands on church land; the " +
                "west run must be told about it.");

            CityChurchGroundFenceSpan[] west = CityChurchGroundPlan
                .CreateFenceSpans(layout, church, furniture)
                .Where(span =>
                    span.First.x - church.Grounds.xMin < 0.2f &&
                    span.Second.x - church.Grounds.xMin < 0.2f)
                .ToArray();
            Assert.That(west, Is.Not.Empty);
            Rect shelter = straddling[0];
            foreach (CityChurchGroundFenceSpan span in west)
            {
                Assert.That(
                    span.Second.z <= shelter.yMin + Tolerance ||
                    span.First.z >= shelter.yMax - Tolerance,
                    Is.True,
                    "No rail may cross the shelter bench at " +
                    $"{span.First.z:F2}..{span.Second.z:F2}.");
            }

            float opened = west.Sum(span => span.Second.z - span.First.z);
            CityChurchGroundFenceSpan[] closedSpans = CityChurchGroundPlan
                .CreateFenceSpans(layout, church)
                .Where(span =>
                    span.First.x - church.Grounds.xMin < 0.2f &&
                    span.Second.x - church.Grounds.xMin < 0.2f)
                .ToArray();
            // The aperture is the footprint plus an end post at each
            // side, clipped to the run and to whatever the church's own
            // gate already leaves open beside it.
            float postInset =
                CityChurchGroundPlan.FenceThickness * 0.5f;
            float from = Mathf.Max(
                shelter.yMin - postInset, church.Grounds.yMin);
            float to = Mathf.Min(
                shelter.yMax + postInset, church.Grounds.yMax);
            float removed = closedSpans.Sum(span =>
                Mathf.Max(
                    0f,
                    Mathf.Min(span.Second.z, to) -
                    Mathf.Max(span.First.z, from)));
            float closed = closedSpans.Sum(span =>
                span.Second.z - span.First.z);
            Assert.That(
                removed,
                Is.GreaterThan(3f),
                "The shelter must really have stood behind iron.");
            Assert.That(
                closed - opened,
                Is.EqualTo(removed).Within(0.001f),
                "The run loses exactly the iron that crossed the shelter.");
        }

        private static void AssertFollowsSampledGrade(
            CityLayout layout,
            CitySurfaceDescriptor[] grounds,
            Mesh mesh,
            string label)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            for (int index = 0; index < vertices.Length; index++)
            {
                if (normals[index].y <= 0f)
                {
                    // The skirt closes the garden's edges downward.
                    continue;
                }

                Vector3 point = vertices[index];
                CitySurfaceDescriptor source = grounds.First(surface =>
                    point.x >= surface.WorldBounds.xMin - Tolerance &&
                    point.x <= surface.WorldBounds.xMax + Tolerance &&
                    point.z >= surface.WorldBounds.yMin - Tolerance &&
                    point.z <= surface.WorldBounds.yMax + Tolerance);
                float top = CityTerrainSurfacePlan.SampleTop(layout,
                    source, new Vector2(point.x, point.z));
                Assert.That(point.y, Is.EqualTo(top).Within(Tolerance),
                    $"The {label} uses the sampled grade at {point}.");
            }
        }

        /// <summary>
        /// Whether an upward-facing triangle of the mesh covers the XZ
        /// point: the skirt's vertical faces do not count.
        /// </summary>
        private static bool CoversFromAbove(Mesh mesh, Vector2 point)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.triangles;
            for (int index = 0; index < triangles.Length; index += 3)
            {
                int a = triangles[index];
                int b = triangles[index + 1];
                int c = triangles[index + 2];
                if (normals[a].y <= 0f || normals[b].y <= 0f ||
                    normals[c].y <= 0f)
                {
                    continue;
                }

                float first = EdgeSideXZ(vertices[a], vertices[b], point);
                float second = EdgeSideXZ(vertices[b], vertices[c], point);
                float third = EdgeSideXZ(vertices[c], vertices[a], point);
                bool negative = first < -Tolerance || second < -Tolerance ||
                    third < -Tolerance;
                bool positive = first > Tolerance || second > Tolerance ||
                    third > Tolerance;
                if (!(negative && positive))
                {
                    return true;
                }
            }

            return false;
        }

        private static float EdgeSideXZ(Vector3 from, Vector3 to, Vector2 point)
        {
            return (to.x - from.x) * (point.y - from.z) -
                (to.z - from.z) * (point.x - from.x);
        }

        [Test]
        [Category("CityChurch")]
        public void ResidualEastYard_StaysValidAndClearOfChurchSite()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan church = CityChurchPlanner.Create(layout);
            CityMountainBoundaryPlan mountains =
                CityMountainBoundaryPlanner.Create(layout);
            CityFringeYardPlan fringe =
                CityFringeYardPlanner.Create(layout, mountains);

            Assert.That(
                fringe.TryGetYard(
                    "yard-east",
                    out CityFringeYardDescriptor eastYard),
                Is.True);
            Assert.That(
                eastYard.Kind,
                Is.EqualTo(CityFringeYardKind.EastUtilityEdge));
            Assert.That(
                eastYard.Parts.All(part =>
                    !part.Footprint.Overlaps(church.Grounds)),
                Is.True,
                "The residual utility yard cannot dress the church site.");
        }

        [Test]
        [Category("CityChurch")]
        public void ExteriorAnchorValidator_RejectsVisibleDoorDrift()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
            CityChurchPlan plan = CityChurchPlanner.Create(layout);
            var model = new GameObject("Synthetic Church Exterior");
            var anchor = new GameObject("Synthetic Entrance Anchor");
            try
            {
                ChurchAssetRegistry registry =
                    model.AddComponent<ChurchAssetRegistry>();
                registry.Configure(
                    ChurchAssetKind.Exterior,
                    model.transform,
                    anchor.transform,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    Array.Empty<Renderer>(),
                    Array.Empty<ChurchRendererBinding>(),
                    new Bounds(Vector3.zero, Vector3.one),
                    new ChurchDimensions(23f, 44f, 32f, 2f, 4f),
                    0,
                    "synthetic",
                    "catholic-basilica-test",
                    "synthetic-signature");
                model.transform.SetPositionAndRotation(
                    plan.ModelRootPosition,
                    plan.ModelRotation);
                // The placer shrinks the prefab; the anchor stays at its
                // authored prefab-local position and travels with it.
                model.transform.localScale =
                    Vector3.one * CityChurchPlanner.ExteriorModelScale;
                anchor.transform.SetParent(model.transform, false);
                anchor.transform.localPosition =
                    CityChurchPlanner.ExteriorEntranceAnchorLocalPosition;

                Assert.DoesNotThrow(() =>
                    CityChurchWorldBuilder
                        .ValidateExteriorEntranceAnchor(registry, plan));

                anchor.transform.localPosition += Vector3.right * 0.01f;
                Assert.Throws<InvalidOperationException>(() =>
                    CityChurchWorldBuilder
                        .ValidateExteriorEntranceAnchor(registry, plan));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        [Test]
        [Category("CityChurch")]
        public void ChurchSessionReturn_IsExplicitAndConsumable()
        {
            GameSessionState.BeginNewGame();
            try
            {
                GameSessionState.EnterChurch();
                Assert.That(
                    GameSessionState.ReturnKind,
                    Is.EqualTo(CityReturnKind.None));
                GameSessionState.PrepareChurchReturn();
                Assert.That(
                    GameSessionState.ReturnKind,
                    Is.EqualTo(CityReturnKind.Church));
                Assert.That(GameSessionState.IsReturningToCity, Is.True);

                GameSessionState.CompleteCityReturn();
                Assert.That(
                    GameSessionState.ReturnKind,
                    Is.EqualTo(CityReturnKind.None));
            }
            finally
            {
                GameSessionState.BeginNewGame();
            }
        }

        [Test]
        public void ChurchEnums_AreAppendedWithoutRenumberingExistingValues()
        {
            Assert.That((int)CityDistrictKind.Yard, Is.EqualTo(8));
            Assert.That((int)CityDistrictKind.Church, Is.EqualTo(9));
            Assert.That((int)CityAreaFeatureKind.Yard, Is.EqualTo(5));
            Assert.That((int)CityAreaFeatureKind.Church, Is.EqualTo(6));
            Assert.That((int)CitySurfaceKind.RiverWater, Is.EqualTo(7));
            Assert.That((int)CitySurfaceKind.ChurchGround, Is.EqualTo(8));
            Assert.That((int)CityReturnKind.Supermarket, Is.EqualTo(3));
            Assert.That((int)CityReturnKind.Church, Is.EqualTo(4));
            Assert.That(
                CitySoundDistrictProfiles.Get(
                    CityDistrictKind.Church).AllowedCues,
                Is.Empty);
        }

        private static Vector2Int[] Cells(RectInt bounds)
        {
            return Enumerable.Range(bounds.yMin, bounds.height)
                .SelectMany(z => Enumerable.Range(bounds.xMin, bounds.width)
                    .Select(x => new Vector2Int(x, z)))
                .ToArray();
        }

    }
}
