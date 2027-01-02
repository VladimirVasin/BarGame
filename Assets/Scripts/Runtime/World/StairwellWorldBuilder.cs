using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static class StairwellWorldBuilder
    {
        private static readonly Color Concrete =
            new Color(0.16f, 0.18f, 0.16f);
        private static readonly Color Wall =
            new Color(0.20f, 0.235f, 0.205f);
        private static readonly Color LowerWall =
            new Color(0.105f, 0.135f, 0.120f);
        private static readonly Color Stair =
            new Color(0.225f, 0.225f, 0.195f);
        private static readonly Color Rust =
            new Color(0.20f, 0.095f, 0.050f);
        private static readonly Color Metal =
            new Color(0.095f, 0.115f, 0.105f);
        private static readonly Color ApartmentDoor =
            new Color(0.16f, 0.055f, 0.034f);
        private static readonly Color StreetDoor =
            new Color(0.075f, 0.11f, 0.095f);

        public static StairwellWorldResult Build(
            Transform parent,
            StairwellLayoutPlan plan)
        {
            StairwellWorldResult result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, world => result = world));
            return result;
        }

        internal static IEnumerator BuildSteps(Transform parent, StairwellLayoutPlan plan,
            System.Action<StairwellWorldResult> ready, bool landingOnly = false)
        {
            StairwellLayoutValidator.ValidateOrThrow(plan);
            Transform root =
                new GameObject("Apartment Stairwell").transform;
            root.SetParent(parent, false);
            // Floor, landings, treads and their hidden ramps are all one
            // poured concrete, so the root answers for every one of them.
            FootstepGround.Stamp(root, FootstepGroundKind.Concrete);

            var stairColliders = new List<Collider>();
            BuildLandings(root, plan);
            Transform apartmentDoor = BuildApartmentDoor(root, plan);
            yield return new CompositionStep("landing", .1f);
            if (plan.IsCorrupted) BuildCorruptedShell(root, plan);
            else BuildShell(root, plan);
            yield return new CompositionStep("shell", .3f);

            if (plan.IsCorrupted)
            {
                // The familiar lower stairwell survives beneath a displaced,
                // broken roof. Its descent remains sealed at the apartment floor.
                BuildFlight(root, plan.LowerFlight, "Lower", stairColliders);
                BuildFlight(root, plan.ApartmentFlight, "Apartment", stairColliders);
                BuildFlight(root, plan.UpperFlight, "Upper", stairColliders);
                BuildRailings(root, plan);
                BuildRailSegment(root, "Corrupted Apartment Back Rail",
                    new Vector3(plan.ApartmentLandingBounds.center.x, plan.ApartmentElevation + .58f, -4.45f),
                    new Vector3(6.45f, 1.16f, .10f), StairwellSurfaceProjection.BoxXY);
                BuildCorruptedRoute(root, plan, out Collider descentWall, out Collider upperLanding);
                Transform relief = CreateSurfaceBox("Corrupted Cat Stone Relief", root,
                    StairwellLayoutPlan.CatReliefPosition, StairwellLayoutPlan.CatReliefSize,
                    new Color(.33f, .34f, .30f), StairwellSurfaceKind.Concrete,
                    StairwellSurfaceProjection.BoxXY, false).transform;
                yield return new CompositionStep("rails", .6f);
                StairwellDressingBuilder.BuildCorrupted(root, plan);
                ApplyCorruptedSurfaces(root);
                yield return new CompositionStep("broken_stair", .7f);
                Transform warehouseDoor = null;
                if (!landingOnly)
                    yield return StairwellLabyrinthWorldBuilder.BuildSteps(root, plan.Labyrinth,
                        stairColliders, door => warehouseDoor = door);
                ready(new StairwellWorldResult(root, stairColliders.AsReadOnly(), null,
                    null, apartmentDoor, descentWall, upperLanding, relief, warehouseDoor));
                yield break;
            }

            BuildFlight(
                root,
                plan.LowerFlight,
                "Lower",
                stairColliders, floorColumn: 0);
            BuildFlight(
                root,
                plan.ApartmentFlight,
                "Apartment",
                stairColliders, floorColumn: 1);
            BuildFlight(
                root,
                plan.UpperFlight,
                "Upper",
                stairColliders, floorColumn: 2);

            BuildFlight(root, plan.ThirdFloorFlight, "Third", null);
            CreateLanding("High Landing", root, plan.UpperLandingBounds, plan.UpperFlight.TopElevation, null);
            CreateLanding("Third Floor", root, plan.ApartmentLandingBounds, plan.ThirdFloorFlight.TopElevation, null);
            yield return new CompositionStep("flights", .48f);
            BuildResidentialRails(root, plan);

            Transform streetDoor = BuildStreetDoor(root, plan);

            Collider blocker = BuildUpperBlocker(root, plan);
            yield return new CompositionStep("rails", .6f);
            StairwellDressingBuilder.Build(root, plan);
            ready(new StairwellWorldResult(
                root,
                stairColliders.AsReadOnly(),
                blocker,
                streetDoor,
                apartmentDoor));
        }

        private static void BuildCorruptedShell(Transform root, StairwellLayoutPlan plan)
        {
            const float familiarHeight = 6.25f;
            CreateSurfaceBox("Stairwell Ground Floor", root, new Vector3(0f, -.12f, 0f),
                new Vector3(8.6f, .24f, 9.6f), Concrete, StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXZ);
            CreateSurfaceBox("Stairwell Front Wall", root, new Vector3(0f, familiarHeight * .5f, -4.8f),
                new Vector3(8.6f, familiarHeight, .24f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY);
            CreateSurfaceBox("Stairwell Left Wall", root, new Vector3(-4.3f, familiarHeight * .5f, 0f),
                new Vector3(.24f, familiarHeight, 9.6f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxZY);
            CreateSurfaceBox("Stairwell Right Wall", root, new Vector3(4.3f, familiarHeight * .5f, 0f),
                new Vector3(.24f, familiarHeight, 9.6f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxZY);
            CreateSurfaceBox("Corrupted Back Wall Base", root, new Vector3(0f, 2.65f, 4.8f),
                new Vector3(8.6f, 5.3f, .24f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY);
            CreateSurfaceBox("Corrupted Back Wall Broken Left", root, new Vector3(-3.55f, 6.225f, 4.96f),
                new Vector3(1.9f, 2.25f, .30f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY);
            CreateSurfaceBox("Corrupted Back Wall Broken Right", root, new Vector3(2.05f, 6.575f, 5.13f),
                new Vector3(4.8f, 2.75f, .32f), Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY);
            CreateSurfaceBox("Corrupted Roof East", root, new Vector3(2.375f, 6.47f, 0f),
                new Vector3(4.15f, .74f, 9.5f), Concrete, StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXZ);
            CreateSurfaceBox("Corrupted Roof South", root, new Vector3(0f, 6.18f, -3.9f),
                new Vector3(8.6f, .24f, 1.8f), Concrete, StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXZ);
            BuildLowerWallBand(root, plan);
            CreateSurfaceBox("Stairwell Column 1", root, new Vector3(-3.85f, familiarHeight * .5f, 2.1f),
                new Vector3(.34f, familiarHeight, .34f), Concrete, StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXY);
            CreateSurfaceBox("Stairwell Column 2", root, new Vector3(2.47f, familiarHeight * .5f, 1.45f),
                new Vector3(.34f, familiarHeight, .34f), Concrete, StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXY);
        }

        private static void BuildCorruptedRoute(Transform root, StairwellLayoutPlan plan,
            out Collider descentWall, out Collider upperLanding)
        {
            Bounds wall = plan.DescentWallBounds;
            descentWall = CreateSurfaceBox("Corrupted Descent Wall", root,
                wall.center, wall.size, Wall, StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY).GetComponent<Collider>();
            Rect floor = plan.UpperLandingBounds;
            upperLanding = CreateSurfaceBox("Corrupted Upper Landing", root,
                new Vector3(floor.center.x, plan.UpperFlight.TopElevation - .12f, floor.center.y),
                new Vector3(floor.width, .24f, floor.height), Stair,
                StairwellSurfaceKind.StairConcrete, StairwellSurfaceProjection.BoxXZ)
                .GetComponent<Collider>();
            foreach (float x in new[] { floor.xMin - .055f, floor.xMax + .055f })
            {
                string side = x < floor.center.x ? "Left" : "Right";
                Transform rail = new GameObject("Corrupted Upper Landing " + side).transform;
                rail.SetParent(root, false);
                rail.localPosition = new Vector3(x, 5.38f, floor.center.y);
                rail.localRotation = Quaternion.Euler(0f, 90f, 0f);
                BuildRailSegment(rail, "Apartment Landing Center Rail", Vector3.zero,
                    new Vector3(1.2f, 1.16f, .10f), StairwellSurfaceProjection.BoxXY);
                rail.GetChild(0).name = "Corrupted Upper Landing " + side + " Rail";
                rail.GetChild(1).name = "Corrupted Upper Landing " + side + " Rail Top";
            }

        }

        // One construction pass over this room only. Reuse the authored damage
        // and rust families; no material instances or recurring scene scans.
        private static void ApplyCorruptedSurfaces(Transform root)
        {
            var kinds = (StairwellSurfaceKind[])System.Enum.GetValues(typeof(StairwellSurfaceKind));
            var properties = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                properties.Clear();
                renderer.GetPropertyBlock(properties);
                Texture texture = properties.GetTexture("_BaseMap");
                foreach (StairwellSurfaceKind kind in kinds)
                {
                    if (texture != StairwellSurfaceAppearance.GetTexture(kind)) continue;
                    // Keep repeatable fine material detail; the large damage
                    // chart covers this complete wall/object exactly once.
                    SurfaceDamageLibrary.Entry entry = SurfaceDamageLibrary.Resolve(
                        "stairwell", null, renderer.name, kind.ToString());
                    Material finish = renderer.sharedMaterial;
                    string family = finish.IsKeywordEnabled("_WORLD_CONTACT_FINISH") ? kind.ToString() : null;
                    SurfaceDamageLibrary.Apply(renderer, properties, entry, root, 1f, finish, family);
                    renderer.SetPropertyBlock(properties);
                    break;
                }
            }
        }

        private static void BuildShell(
            Transform root,
            StairwellLayoutPlan plan)
        {
            float width = plan.RoomSize.x;
            float depth = plan.RoomSize.y;
            float height = plan.RoomHeight;
            const float wallThickness = 0.24f;

            CreateSurfaceBox(
                "Stairwell Ground Floor",
                root,
                new Vector3(0f, -0.12f, 0f),
                new Vector3(width, 0.24f, depth),
                Concrete,
                StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXZ,
                floorChart: new RectInt(8, 8, 584, 656));
            CreateSurfaceBox(
                "Stairwell Ceiling",
                root,
                new Vector3(0f, height + 0.10f, 0f),
                new Vector3(width, 0.20f, depth),
                new Color(.38f,.393f,.357f),
                StairwellSurfaceKind.Concrete,
                StairwellSurfaceProjection.BoxXZ);
            // The stair core is narrower than the entrance and the residential halls.
            // Visual walls have reveals. Simple continuous proxies also stop the camera.
            void Barrier(string name, Vector3 position, Vector3 size, float yaw = 0f)
            {
                var host = new GameObject(name);
                host.transform.SetParent(root, false);
                host.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
                host.AddComponent<BoxCollider>().size = size;
            }
            Barrier("Street wall", new(0, height/2, -4.8f), new(width, height, wallThickness));
            Barrier("Window wall", new(0, height/2, 3.37f), new(4, height, wallThickness));
            for (int side = -1; side <= 1; side += 2)
            {
                Barrier("Flats", new(side*4.3f, height/2, -3.5f), new(.24f, height, 2.4f));
                Barrier("Hall return", new(side*3.04f, height/2, -2.21f), new(2.28f, height, .18f));
                Barrier("Flight wall", new(side*1.99f, height/2, .5f), new(.18f, height, 5.6f));
                for (int level = 0; level < 3; ++level)
                {
                    var number = new GameObject("Flat number");
                    number.transform.SetParent(root, false);
                    number.transform.localPosition = new Vector3(side*4.028f, 2.37f + level*3.2f,
                        side < 0 ? -3.50f : -3.72f);
                    number.transform.localRotation = Quaternion.LookRotation(Vector3.right * side);
                    var label = number.AddComponent<TMPro.TextMeshPro>();
                    label.font = CemeteryPlaqueFont.Get();
                    label.text = (level*2 + (side < 0 ? 1 : 2)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    label.fontSize = 1.12f;
                    label.alignment = TMPro.TextAlignmentOptions.Center;
                    label.rectTransform.sizeDelta = new Vector2(.21f,.14f);
                    label.color = new Color(.74f,.71f,.57f);
                    label.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            Barrier("Postal bank", new(.97f,1.3f,-4.54f), new(2.48f,1.06f,.3f));
            // Keep the recess open above and in front of the stored objects.
            Barrier("Pram", new(.92f,.4f,-1.655f), new(.94f,.8f,.59f), 24f);
            Barrier("Pram hood", new(1.135f,.95f,-1.75f), new(.48f,.3f,.48f), 24f);
            Barrier("Crutches", new(1.71f,.69f,-1.96f), new(.28f,1.38f,.44f));
            Barrier("Stored chair", new(.117f,.48f,-.769f), new(.46f,.96f,.45f), 23f);
            Barrier("Stored sacks", new(.096f,.34f,-1.364f), new(.47f,.68f,.48f));
            Barrier("Packed furniture", new(.83f,.639f,.257f), new(2.06f,1.278f,.835f));
            Barrier("Landing foundation", new(0,.68f,1.975f), new(3.8f,1.36f,2.55f));
            Barrier("Fuses", new(-2.87f,3.2f,-2.407f), new(1.04f,6.4f,.216f));
            // These groups use metre UVs on every face rather than unit-box UVs.
            GameObject Finish(string name, StairwellSurfaceKind kind, Color tint)
            {
                var part = StairwellAuthoredVisualFactory.CreateAnchoredPart("Walkup " + name, root,
                    Vector3.zero, Quaternion.identity, tint);
                var renderer = part.GetComponent<Renderer>();
                StairwellSurfaceAppearance.Apply(renderer, kind, StairwellSurfaceProjection.BoxXY, tint);
                float tile = 1f / StairwellSurfaceAppearance.GetRecipe(kind).MetersPerTile;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetVector("_BaseMap_ST", new Vector4(tile, tile, .5f, .5f));
                renderer.SetPropertyBlock(block);
                return part;
            }
            Finish("Limewash", StairwellSurfaceKind.WallPaint, new(.57f,.546f,.46f));
            Finish("Dado", StairwellSurfaceKind.WallPaint, new(.26f,.34f,.29f));
            Finish("Iron", StairwellSurfaceKind.CorrodedMetal, new(.092f,.105f,.095f));
            Finish("Grime", StairwellSurfaceKind.Damage, new(.217f,.26f,.205f));
            Finish("Repair", StairwellSurfaceKind.WallPaint, new(.32f,.37f,.31f));
            Finish("Soffits", StairwellSurfaceKind.Concrete, new(.32f,.33f,.29f));
            var foundation = Finish("Stair base", StairwellSurfaceKind.Concrete, new(.42f,.425f,.38f));
            var support = foundation.AddComponent<MeshCollider>();
            support.sharedMesh = foundation.GetComponent<MeshFilter>().sharedMesh;
            support.convex = true;
            Finish("Steel", StairwellSurfaceKind.CorrodedMetal, new(.18f,.236f,.207f));
            Finish("Oxide", StairwellSurfaceKind.CorrodedMetal, new(.34f,.19f,.116f));
            Finish("Joinery", StairwellSurfaceKind.DirtyWood, new(.26f,.17f,.11f));
            Finish("Ivory", StairwellSurfaceKind.DoorPaint, new(.56f,.54f,.445f));
            Finish("Door", StairwellSurfaceKind.DoorPaint, new(.16f,.216f,.218f));
            Finish("Brass", StairwellSurfaceKind.CorrodedMetal, new(.51f,.358f,.187f));
            Finish("Mat", StairwellSurfaceKind.Debris, new(.173f,.136f,.092f));
            Finish("Leather", StairwellSurfaceKind.Debris, new(.252f,.121f,.072f));
            Finish("Locked grille", StairwellSurfaceKind.CorrodedMetal, new(.123f,.176f,.15f));
            var hinge = new GameObject("Wicket hinge").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(-1.5f, 4.281f, -2.412f);
            foreach (var moving in new[] {
                Finish("Wicket", StairwellSurfaceKind.CorrodedMetal, new(.123f,.176f,.15f)),
                Finish("Wicket plate", StairwellSurfaceKind.CorrodedMetal, new(.092f,.105f,.095f)),
                Finish("Wicket grip", StairwellSurfaceKind.CorrodedMetal, new(.51f,.358f,.187f)) })
                moving.transform.SetParent(hinge, true);
            Finish("Paper", StairwellSurfaceKind.Debris, new(.518f,.482f,.355f));
            var bowl = StairwellInteriorModelLibrary.Load().UniqueBinding("Walkup Porch glass", "Box");
            StairwellAuthoredVisualFactory.CreateBox("Walkup Porch glass", root,
                StairwellAuthoredPart.Vector(bowl.position), bowl.Size, new Color(2.4f,1.87f,1.22f),
                CityNightResources.EmissiveMaterial, false);
            var windowMap = Resources.Load<Texture2D>("PlayerHome/ExteriorTextures/PlayerHomeExteriorWindowGlassAlbedo");
            foreach (string glass in new[] { "Walkup Glass", "Walkup High glass" })
            {
                var part = StairwellInteriorModelLibrary.Load().UniqueBinding(glass, "Box");
                var pane = StairwellAuthoredVisualFactory.CreateBox(glass, root, StairwellAuthoredPart.Vector(part.position),
                    part.Size, glass == "Walkup Glass" ? new Color(2.82f,2.67f,2.54f) : new Color(1.85f,1.83f,1.79f),
                    CityNightResources.EmissiveMaterial, false).GetComponent<Renderer>();
                var surface = new MaterialPropertyBlock();
                pane.GetPropertyBlock(surface);
                surface.SetTexture("_BaseMap", windowMap);
                surface.SetVector("_BaseMap_ST", new Vector4(1f/part.Size.x,1f/part.Size.y,.5f,.5f));
                pane.SetPropertyBlock(surface);
            }
        }

        private static void BuildResidentialRails(Transform root, StairwellLayoutPlan plan)
        {
            foreach (var flight in new[] { plan.LowerFlight, plan.ApartmentFlight, plan.UpperFlight, plan.ThirdFloorFlight })
            {
                float side = Mathf.Sign(flight.Start.x);
                Vector3 axis = new Vector3(0f, flight.TopElevation-flight.BaseElevation, flight.Direction.y*flight.RunLength);
                Quaternion rot = Quaternion.LookRotation(axis);
                Vector3 center = new Vector3(0f, flight.BaseElevation, flight.Start.y) + axis*.5f;
                foreach (float x in new[] { .237f, 1.75f })
                {
                    var cap = CreateSurfaceBox("Walkup Rail Cap", root, center + new Vector3(x*side,.953f,0f),
                        new Vector3(.087f,.087f,axis.magnitude), new Color(.30f,.18f,.107f),
                        StairwellSurfaceKind.DirtyWood, StairwellSurfaceProjection.BoxZY);
                    cap.transform.localRotation = rot;
                    StairwellRailFinish.Apply(cap.GetComponent<Renderer>(), true, true);
                    StairwellHandrail.Bind(cap.transform, true);
                }
                var guard = new GameObject("Flight guard");
                guard.transform.SetParent(root, false);
                guard.transform.SetLocalPositionAndRotation(center + new Vector3(side*.237f,.45f,0f),rot);
                guard.AddComponent<BoxCollider>().size = new Vector3(.06f,.87f,axis.magnitude-.27f);
            }
            foreach (float y in new[] { plan.MiddleElevation, plan.UpperFlight.TopElevation })
            {
                var rail = new GameObject("Middle Landing Back Rail");
                rail.transform.SetParent(root, false);
                rail.transform.localPosition = new Vector3(0f,y+.55f,plan.MiddleLandingBounds.yMax+.07f);
                rail.AddComponent<BoxCollider>().size = new Vector3(3.8f,1.1f,.09f);
                var top = CreateSurfaceBox("Middle Landing Back Rail Top", root, rail.transform.localPosition+Vector3.up*.567f,
                    new Vector3(3.8f,.086f,.1f), new Color(.30f,.18f,.107f),
                    StairwellSurfaceKind.DirtyWood, StairwellSurfaceProjection.BoxXY);
                StairwellRailFinish.Apply(top.GetComponent<Renderer>(), true, false);
                StairwellHandrail.Bind(top.transform, false);
            }
        }

        private static void BuildLowerWallBand(
            Transform root,
            StairwellLayoutPlan plan)
        {
            float halfWidth = plan.RoomSize.x * 0.5f;
            float halfDepth = plan.RoomSize.y * 0.5f;
            const float bandHeight = 1.18f;
            const float inset = 0.135f;
            CreateSurfaceBox(
                "Back Dirty Wall Band",
                root,
                new Vector3(0f, bandHeight * 0.5f, halfDepth - inset),
                new Vector3(
                    plan.RoomSize.x - 0.28f,
                    bandHeight,
                    0.025f),
                LowerWall,
                StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY,
                false);
            CreateSurfaceBox(
                "Front Dirty Wall Band",
                root,
                new Vector3(0f, bandHeight * 0.5f, -halfDepth + inset),
                new Vector3(
                    plan.RoomSize.x - 0.28f,
                    bandHeight,
                    0.025f),
                LowerWall,
                StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxXY,
                false);
            CreateSurfaceBox(
                "Left Dirty Wall Band",
                root,
                new Vector3(-halfWidth + inset, bandHeight * 0.5f, 0f),
                new Vector3(
                    0.025f,
                    bandHeight,
                    plan.RoomSize.y - 0.28f),
                LowerWall,
                StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxZY,
                false);
            CreateSurfaceBox(
                "Right Dirty Wall Band",
                root,
                new Vector3(halfWidth - inset, bandHeight * 0.5f, 0f),
                new Vector3(
                    0.025f,
                    bandHeight,
                    plan.RoomSize.y - 0.28f),
                LowerWall,
                StairwellSurfaceKind.WallPaint,
                StairwellSurfaceProjection.BoxZY,
                false);
        }

        private static void BuildStructuralColumns(
            Transform root,
            StairwellLayoutPlan plan)
        {
            Vector3[] positions =
            {
                new Vector3(-2.47f, plan.RoomHeight * 0.5f, 1.45f),
                new Vector3(2.47f, plan.RoomHeight * 0.5f, 1.45f)
            };
            for (int index = 0; index < positions.Length; index++)
            {
                CreateSurfaceBox(
                    $"Stairwell Column {index + 1}",
                    root,
                    positions[index],
                    new Vector3(0.34f, plan.RoomHeight, 0.34f),
                    Concrete,
                    StairwellSurfaceKind.Concrete,
                    StairwellSurfaceProjection.BoxXY);
            }
        }

        private static void BuildFlight(
            Transform root,
            StairwellFlightPlan flight,
            string label,
            List<Collider> colliders,
            int floorColumn = -1)
        {
            float yaw = Mathf.Atan2(
                flight.Direction.x,
                flight.Direction.y) * Mathf.Rad2Deg;
            for (int index = 0;
                 index < flight.StepCount;
                 index++)
            {
                Vector3 center = flight.GetStepCenter(index);
                Vector3 size = flight.GetStepSize(index);
                if (floorColumn >= 0 || colliders == null)
                {
                    // A thin riser sits on the sloping slab, leaving headroom below.
                    center.y += (size.y - flight.StepRise) * .5f;
                    size.y = flight.StepRise;
                }
                GameObject step = CreateSurfaceBox(
                    $"{label} Stair {index + 1:00}",
                    root,
                    center, size,
                    Stair,
                    StairwellSurfaceKind.StairConcrete,
                    StairwellSurfaceProjection.BoxXZ,
                    false,
                    floorChart: floorColumn < 0 ? null :
                        new RectInt(612 + 140 * floorColumn, 10 + 42 * index, 124, 22));
                step.transform.localRotation =
                    Quaternion.Euler(0f, yaw, 0f);
                // The controller walks the hidden ramp below; the tread
                // itself is a surface only the hero's foot probes see.
                if (colliders != null) FootProbeSurface.AddTreadCollider(step, flight.StepDepth);
            }

            colliders?.Add(BuildFlightRamp(root, flight, label));
        }

        private static Collider BuildFlightRamp(
            Transform root,
            StairwellFlightPlan flight,
            string label)
        {
            Vector3 slopeDirection = new Vector3(
                flight.Direction.x * flight.RunLength,
                flight.TopElevation - flight.BaseElevation,
                flight.Direction.y * flight.RunLength);
            Quaternion rotation = Quaternion.LookRotation(
                slopeDirection.normalized,
                Vector3.up);
            Vector3 upperNormal = rotation * Vector3.up;
            const float thickness = 0.12f;
            Vector2 planarCenter =
                flight.Start +
                flight.Direction * (flight.RunLength * 0.5f);
            Vector3 surfaceCenter = new Vector3(
                planarCenter.x,
                (flight.BaseElevation + flight.TopElevation) * 0.5f,
                planarCenter.y);
            GameObject ramp = RuntimePrimitiveFactory.CreateBox(
                $"{label} Stair Walkable Ramp",
                root,
                surfaceCenter - upperNormal * (thickness * 0.5f),
                new Vector3(
                    flight.Width,
                    thickness,
                    slopeDirection.magnitude),
                Stair);
            ramp.transform.localRotation = rotation;
            Renderer renderer = ramp.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }

            Collider collider = ramp.GetComponent<Collider>();
            StairWalkableSurface.Stamp(collider);
            return collider;
        }

        private static void BuildLandings(
            Transform root,
            StairwellLayoutPlan plan)
        {
            CreateLanding(
                "Middle Landing",
                root,
                plan.MiddleLandingBounds,
                plan.MiddleElevation,
                plan.IsCorrupted ? null : new RectInt(8, 680, 460, 150));
            CreateLanding(
                "Apartment Landing",
                root,
                plan.ApartmentLandingBounds,
                plan.ApartmentElevation,
                plan.IsCorrupted ? null : new RectInt(8, 846, 712, 150));
        }

        private static void CreateLanding(
            string name,
            Transform root,
            Rect bounds,
            float elevation,
            RectInt? floorChart)
        {
            CreateSurfaceBox(
                name,
                root,
                new Vector3(
                    bounds.center.x,
                    elevation - 0.12f,
                    bounds.center.y),
                new Vector3(
                    bounds.width,
                    0.24f,
                    bounds.height),
                Stair,
                StairwellSurfaceKind.StairConcrete,
                StairwellSurfaceProjection.BoxXZ, floorChart: floorChart);
        }

        private static void BuildRailings(
            Transform root,
            StairwellLayoutPlan plan)
        {
            BuildFlightRailings(root, plan.LowerFlight, "Lower");
            BuildFlightRailings(
                root,
                plan.ApartmentFlight,
                "Apartment");
            BuildFlightRailings(root, plan.UpperFlight, "Upper");

            BuildRailSegment(
                root,
                "Middle Landing Back Rail",
                new Vector3(0f, plan.MiddleElevation + 0.58f, 2.32f),
                new Vector3(4.75f, 1.16f, 0.10f),
                StairwellSurfaceProjection.BoxXY);
            BuildRailSegment(
                root,
                "Apartment Landing Center Rail",
                new Vector3(
                    0f,
                    plan.ApartmentElevation + 0.58f,
                    -2.96f),
                new Vector3(1.20f, 1.16f, 0.10f),
                StairwellSurfaceProjection.BoxXY);
            BuildRailSegment(
                root,
                "Apartment Landing Right Rail",
                new Vector3(
                    3.16f,
                    plan.ApartmentElevation + 0.58f,
                    -2.96f),
                new Vector3(1.65f, 1.16f, 0.10f),
                StairwellSurfaceProjection.BoxXY);
            BuildRailSegment(
                root,
                "Apartment Landing Left Edge",
                new Vector3(
                    -2.48f,
                    plan.ApartmentElevation + 0.58f,
                    -3.20f),
                new Vector3(0.10f, 1.16f, 2.35f),
                StairwellSurfaceProjection.BoxZY);
        }

        private static void BuildFlightRailings(
            Transform root,
            StairwellFlightPlan flight,
            string label)
        {
            Vector2 side =
                new Vector2(
                    -flight.Direction.y,
                    flight.Direction.x);
            for (int index = 0;
                 index < flight.StepCount;
                 index++)
            {
                Vector3 step = flight.GetStepCenter(index);
                float top =
                    flight.BaseElevation +
                    ((index + 1) * flight.StepRise);
                for (int sideIndex = -1;
                     sideIndex <= 1;
                     sideIndex += 2)
                {
                    Vector2 offset =
                        side *
                        (flight.Width * 0.5f + 0.055f) *
                        sideIndex;
                    var upright = CreateSurfaceBox(
                        $"{label} Rail Curb {index + 1:00} " +
                        (sideIndex < 0 ? "A" : "B"),
                        root,
                        new Vector3(
                            step.x + offset.x,
                            top + 0.34f,
                            step.z + offset.y),
                        new Vector3(
                            0.11f,
                            0.68f,
                            flight.StepDepth + 0.02f),
                        Metal,
                        StairwellSurfaceKind.CorrodedMetal,
                        StairwellSurfaceProjection.BoxZY);
                    StairwellRailFinish.Apply(upright.GetComponent<Renderer>(), false, true);
                }
            }

            BuildRailTop(root, flight, label, side, -1);
            BuildRailTop(root, flight, label, side, 1);
        }

        private static void BuildRailTop(
            Transform root,
            StairwellFlightPlan flight,
            string label,
            Vector2 side,
            int sideIndex)
        {
            Vector2 startPlanar =
                flight.Start +
                side *
                (flight.Width * 0.5f + 0.055f) *
                sideIndex;
            Vector2 endPlanar =
                flight.Start +
                flight.Direction * flight.RunLength +
                side *
                (flight.Width * 0.5f + 0.055f) *
                sideIndex;
            Vector3 start = new Vector3(
                startPlanar.x,
                flight.BaseElevation + 1.02f,
                startPlanar.y);
            Vector3 end = new Vector3(
                endPlanar.x,
                flight.TopElevation + 1.02f,
                endPlanar.y);
            string handrailName = $"{label} Handrail " + (sideIndex < 0 ? "A" : "B");
            Transform handrail = CreateBeamBetween(
                handrailName,
                root,
                start,
                end,
                0.095f,
                Rust);
            // The Blender assembly is authored in the beam's metric frame.
            // It is a sibling so the wood's nonuniform scale cannot stretch it.
            GameObject supports = StairwellAuthoredVisualFactory.CreateAnchoredPart(
                handrailName + " Supports", root, handrail.localPosition, handrail.localRotation, Metal);
            var steel = supports.GetComponent<Renderer>();
            StairwellSurfaceAppearance.Apply(steel,
                StairwellSurfaceKind.CorrodedMetal, StairwellSurfaceProjection.BoxZY, Metal);
            StairwellRailFinish.Apply(steel, false, true);
        }

        private static void BuildRailSegment(
            Transform root,
            string name,
            Vector3 center,
            Vector3 size,
            StairwellSurfaceProjection projection)
        {
            var railing = CreateSurfaceBox(
                name,
                root,
                center,
                size,
                Metal,
                StairwellSurfaceKind.CorrodedMetal,
                projection);
            bool alongZ = size.z > size.x;
            StairwellRailFinish.Apply(railing.GetComponent<Renderer>(), false, alongZ);
            var cap = CreateSurfaceBox(
                name + " Top",
                root,
                center + Vector3.up * (size.y * 0.5f),
                new Vector3(size.x + 0.08f, 0.10f, size.z + 0.08f),
                Rust,
                StairwellSurfaceKind.DirtyWood,
                StairwellSurfaceProjection.BoxXZ,
                false);
            StairwellRailFinish.Apply(cap.GetComponent<Renderer>(), true, alongZ);
            StairwellHandrail.Bind(cap.transform, alongZ);
        }

        private static Transform BuildStreetDoor(
            Transform root,
            StairwellLayoutPlan plan)
        {
            Transform door = new GameObject("Street Door").transform;
            door.SetParent(root, false);
            door.localPosition =
                new Vector3(
                    plan.StreetExitPosition.x,
                    0f,
                    -plan.RoomSize.y * 0.5f + 0.13f);
            CreateSurfaceBox(
                "Street Door Leaf",
                door,
                new Vector3(0f, 1.18f, 0f),
                new Vector3(1.72f, 2.36f, 0.13f),
                StreetDoor,
                StairwellSurfaceKind.DoorPaint,
                StairwellSurfaceProjection.BoxXY,
                true);
            BuildDoorFrame(
                door,
                Vector3.zero,
                Quaternion.identity,
                1.72f,
                2.36f);
            BuildDoorHardware(door, "Street Door Hardware", plan.StreetDoorHardwareLocal, plan.StreetDoorHardwareRotation);
            return door;
        }

        private static Transform BuildApartmentDoor(
            Transform root,
            StairwellLayoutPlan plan)
        {
            Transform door =
                new GameObject("Apartment Door").transform;
            door.SetParent(root, false);
            door.localPosition =
                new Vector3(
                    plan.RoomSize.x * 0.5f - 0.13f,
                    plan.ApartmentElevation,
                    plan.ApartmentEntrancePosition.z);
            var leaf = CreateSurfaceBox(
                "Apartment Door Leaf",
                door,
                new Vector3(0f, 1.16f, 0f),
                new Vector3(0.13f, 2.32f, 1.24f),
                ApartmentDoor,
                StairwellSurfaceKind.DoorPaint,
                StairwellSurfaceProjection.BoxZY,
                true);
            BuildDoorFrame(
                door,
                Vector3.zero,
                Quaternion.Euler(0f, 90f, 0f),
                1.24f,
                2.32f);
            if (!plan.IsCorrupted)
            {
                // Preserve the original iron fitting's measured position and scale.
                // It belongs to the moving leaf, never the fixed walkup batch.
                var eye = CreateSurfaceBox("Apartment Door Peephole", door, new Vector3(-.073f, 1.56f, 0f),
                    new Vector3(.034f, .045f, .045f), new Color(.092f, .105f, .095f),
                    StairwellSurfaceKind.CorrodedMetal, StairwellSurfaceProjection.BoxZY, false);
                eye.transform.SetParent(leaf.transform, true);
            }
            BuildDoorHardware(door, "Apartment Door Hardware", plan.ApartmentDoorHardwareLocal, plan.ApartmentDoorHardwareRotation);
            return door;
        }

        private static void BuildDoorHardware(Transform door, string name, Vector3 position, Quaternion rotation)
        {
            GameObject hardware = CreateSurfaceBox(name, door, position, new Vector3(.240f, .240f, .075f),
                new Color(.38f, .31f, .18f), StairwellSurfaceKind.CorrodedMetal, StairwellSurfaceProjection.BoxXY, false);
            hardware.transform.localRotation = rotation;
        }

        private static void BuildDoorFrame(
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            float width,
            float height)
        {
            Transform frame = new GameObject("Door Frame").transform;
            frame.SetParent(parent, false);
            frame.localPosition = position;
            frame.localRotation = rotation;
            CreateSurfaceBox(
                "Door Frame Left",
                frame,
                new Vector3(-width * 0.5f - 0.08f, height * 0.5f, 0f),
                new Vector3(0.16f, height + 0.20f, 0.20f),
                Rust,
                StairwellSurfaceKind.CorrodedMetal,
                StairwellSurfaceProjection.BoxXY,
                false);
            CreateSurfaceBox(
                "Door Frame Right",
                frame,
                new Vector3(width * 0.5f + 0.08f, height * 0.5f, 0f),
                new Vector3(0.16f, height + 0.20f, 0.20f),
                Rust,
                StairwellSurfaceKind.CorrodedMetal,
                StairwellSurfaceProjection.BoxXY,
                false);
            CreateSurfaceBox(
                "Door Frame Lintel",
                frame,
                new Vector3(0f, height + 0.10f, 0f),
                new Vector3(width + 0.32f, 0.18f, 0.20f),
                Rust,
                StairwellSurfaceKind.CorrodedMetal,
                StairwellSurfaceProjection.BoxXY,
                false);
        }

        private static Collider BuildUpperBlocker(
            Transform root,
            StairwellLayoutPlan plan)
        {
            Bounds bounds = plan.UpperBlockerBounds;
            GameObject blocker = RuntimePrimitiveFactory.CreateBox(
                "Locked grille collision",
                root,
                bounds.center,
                bounds.size,
                new Color(0.02f, 0.02f, 0.018f));
            Renderer renderer = blocker.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }

            return blocker.GetComponent<Collider>();
        }

        private static GameObject CreateSurfaceBox(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 size,
            Color color,
            StairwellSurfaceKind surfaceKind,
            StairwellSurfaceProjection projection,
            bool collider = true,
            RectInt? floorChart = null)
        {
            GameObject box = StairwellAuthoredVisualFactory.CreateBox(
                name,
                parent,
                position,
                size,
                color,
                collider);
            StairwellSurfaceAppearance.Apply(
                box.GetComponent<Renderer>(),
                surfaceKind,
                projection,
                color,
                floorChart);
            return box;
        }

        private static Transform CreateBeamBetween(
            string name,
            Transform parent,
            Vector3 start,
            Vector3 end,
            float thickness,
            Color color)
        {
            Vector3 direction = end - start;
            GameObject beam = CreateSurfaceBox(
                name,
                parent,
                (start + end) * 0.5f,
                new Vector3(
                    thickness,
                    thickness,
                    direction.magnitude),
                color,
                StairwellSurfaceKind.DirtyWood,
                StairwellSurfaceProjection.BoxZY,
                false);
            beam.transform.localRotation =
                Quaternion.LookRotation(direction.normalized, Vector3.up);
            StairwellRailFinish.Apply(beam.GetComponent<Renderer>(), true, true);
            StairwellHandrail.Bind(beam.transform, true);
            return beam.transform;
        }
    }
}
