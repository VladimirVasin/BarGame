using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class SceneFlowSmokeTests
    {
        private const string CityRootName = "[Bar Promenade] City Runtime";
        private const string InteriorRootName = "[Bar Promenade] Bar Interior Runtime";
        private const string HomeRootName =
            "[Bar Promenade] Home Interior Runtime";
        private const string StairwellRootName =
            "[Bar Promenade] Stairwell Interior Runtime";
        private const float TimeoutSeconds = 15f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ResetSessionState();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ResetSessionState();
            yield return null;
        }

        [UnityTest]
        public IEnumerator CityScene_BootstrapsGeneratedWorldPlayerAndOneHomeBar()
        {
            CityGameRoot cityRoot = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => cityRoot = root);
            yield return WaitUntil(
                () => cityRoot.IsInitialized,
                "City runtime root did not finish initialization.");

            Assert.That(cityRoot.Layout, Is.Not.Null);
            Assert.That(cityRoot.World, Is.Not.Null);
            // Against the blueprint, not against a literal. This used to
            // read (12, 12), which stopped describing the default city the
            // moment it grew a seacoast, a cemetery, yards and a tunnel
            // forecourt - and then failed as if the runtime root were
            // broken. What this smoke test is actually for is that the root
            // built the blueprint it was given, so that is what it says.
            Assert.That(
                cityRoot.Layout.BlockCount,
                Is.EqualTo(new Vector2Int(
                    CityBlueprintCatalog.Default.CellBounds.xMax,
                    CityBlueprintCatalog.Default.CellBounds.yMax)),
                "The generated layout must span the default blueprint.");
            Assert.That(
                cityRoot.Layout.BuildingLots,
                Has.Count.EqualTo(144));
            Assert.That(
                cityRoot.Layout.Districts.Select(district => district.Kind),
                Is.EquivalentTo(CityBlueprintCatalog.Default.UrbanAreas.Select(area => area.Definition.Archetype)
                    .Append(CityDistrictKind.CentralPark)));
            Assert.That(cityRoot.Layout.Park, Is.Not.Null);
            Assert.That(
                cityRoot.Layout.Park.Cells,
                Is.EquivalentTo(CityBlueprintCatalog.Default.CentralPark.Cells));
            Assert.That(cityRoot.World.ParkRoot, Is.Not.Null);
            Assert.That(
                cityRoot.World.ParkRoot.name,
                Is.EqualTo("Central Park"));
            Assert.That(cityRoot.Player.GameObject, Is.Not.Null);
            Assert.That(
                cityRoot.Player.GameObject.transform.IsChildOf(cityRoot.transform),
                Is.True);
            Assert.That(
                cityRoot.GetComponentsInChildren<BarEntrance>(true),
                Has.Length.EqualTo(1));
            Assert.That(cityRoot.Layout.PlayerHome, Is.Not.Null);
            Assert.That(cityRoot.World.PlayerHome, Is.Not.Null);
            Assert.That(
                cityRoot.GetComponentsInChildren<HomeEntrance>(true),
                Has.Length.EqualTo(1));
            // The street board and projecting corner housing belong to the imported facade.
            Transform supermarket =
                cityRoot.World.Root.transform.Find("Supermarket");
            Assert.That(supermarket, Is.Not.Null);
            Transform supermarketExterior =
                supermarket.Find("Supermarket Exterior");
            Assert.That(
                supermarketExterior,
                Is.Not.Null,
                "The grocery must stand as its authored exterior.");
            SupermarketExteriorAssetRegistry supermarketRegistry =
                supermarketExterior
                    .GetComponent<SupermarketExteriorAssetRegistry>();
            Assert.That(supermarketRegistry, Is.Not.Null);
            Assert.That(
                HasSupermarketExteriorPart(
                    supermarketRegistry,
                    "Two Sided Blade Sign Housing"),
                Is.True,
                "The grocery must hang its vertical street sign.");
            Assert.That(
                HasSupermarketExteriorPart(
                    supermarketRegistry,
                    CitySupermarketFacadeWorldBuilder.PrintedSignName),
                Is.True,
                "The grocery sign must carry real lettering.");
            Assert.That(
                GameObject.Find("Home Roof Beacon"),
                Is.Not.Null,
                "The hero's roof beacon must mark the home block.");
            Assert.That(
                GameObject.Find("Home Number Plaque"),
                Is.Not.Null,
                "The hero's door must carry its lit house number.");
            var barDistricts = new HashSet<CityDistrictKind>();
            var barLots = new List<BuildingLot>();
            for (int index = 0;
                 index < cityRoot.Layout.BuildingLots.Count;
                 index++)
            {
                BuildingLot lot =
                    cityRoot.Layout.BuildingLots[index];
                if (!lot.IsBar)
                {
                    continue;
                }

                barLots.Add(lot);
                barDistricts.Add(lot.District);
            }

            Assert.That(barLots, Has.Count.EqualTo(1));
            Assert.That(
                barDistricts,
                Is.EquivalentTo(new[] { CityDistrictKind.Residential }));
            Assert.That(
                barLots[0].Cell,
                Is.EqualTo(CityBar.DefaultHomeBarCell));
            Assert.That(
                cityRoot.Layout.PlayerHome.Cell,
                Is.EqualTo(cityRoot.Layout.SummitHome.Lot.Cell));
            Vector3 playerSpawn =
                cityRoot.Player.GameObject.transform.position;
            Assert.That(
                Vector2.Distance(
                    new Vector2(playerSpawn.x, playerSpawn.z),
                    new Vector2(
                        cityRoot.Layout.SpawnWorldPosition.x,
                        cityRoot.Layout.SpawnWorldPosition.z)),
                Is.LessThan(0.001f));
            CharacterController playerController =
                cityRoot.Player.GameObject.GetComponent<
                    CharacterController>();
            Assert.That(
                cityRoot.World.WalkableArea.Contains(
                    playerSpawn,
                    playerController.radius),
                Is.True);
            Assert.That(cityRoot.Map, Is.Not.Null);
            Assert.That(cityRoot.Map.IsInitialized, Is.True);
            Assert.That(
                cityRoot.Map.PlayerHome,
                Is.SameAs(cityRoot.Layout.PlayerHome));
            Assert.That(cityRoot.DebugWindow, Is.Not.Null);
            Assert.That(cityRoot.DebugWindow.IsInitialized, Is.True);
            Assert.That(cityRoot.Music, Is.Not.Null);
            Assert.That(cityRoot.Music.Source, Is.Not.Null);
            Assert.That(cityRoot.Music.Source.loop, Is.False);
            Assert.That(cityRoot.Music.Source.playOnAwake, Is.False);
            Assert.That(cityRoot.Music.Source.spatialBlend, Is.Zero);
            Assert.That(cityRoot.Music.ActiveClip, Is.Not.Null);
            Assert.That(
                cityRoot.Music.ActiveClip.name,
                Is.EqualTo(CityMusicPlayer.TrackName));
            Assert.That(
                cityRoot.Music.transform.IsChildOf(cityRoot.transform),
                Is.True);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<BarMusicPlayer>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(CountExactRoots(SceneIds.City, CityRootName), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CityScene_GroundTraversalUsesPhysicalBoundaries()
        {
            CityGameRoot cityRoot = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => cityRoot = root);
            yield return WaitUntil(
                () => cityRoot.IsInitialized,
                "City runtime root did not finish initialization.");
            yield return null;

            BoxCollider[] decorationProxies =
                cityRoot.World.DecorationRoot.GetComponentsInChildren<
                    BoxCollider>(true);
            Assert.That(decorationProxies, Is.Not.Empty);
            Assert.That(
                cityRoot.Night.Root.GetComponentsInChildren<BoxCollider>(
                    true),
                Is.Not.Empty);
            Assert.That(cityRoot.Pedestrians, Is.Not.Null);
            Assert.That(cityRoot.Pedestrians.IsInitialized, Is.True);
            Assert.That(
                cityRoot.Pedestrians.Count,
                Is.LessThanOrEqualTo(
                    CityPedestrianDirector.MaximumActiveModels));
            // Presentations load as the walkers need them. Each active walker
            // has a slot and the lazy pool stays within the population profile.
            Assert.That(
                cityRoot.Pedestrians.PoolCapacity,
                Is.InRange(cityRoot.Pedestrians.ActiveCount, cityRoot.Pedestrians.Profile.PoolSize));
            Assert.That(
                cityRoot.Pedestrians.ActiveCount,
                Is.InRange(
                    0,
                    CityPedestrianDirector.MaximumActiveModels));
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    CityPedestrianCollision.DefaultLayerIndex,
                    CityPedestrianCollision.LayerIndex),
                Is.False);
            for (int actorIndex = 0;
                 actorIndex < cityRoot.Pedestrians.Actors.Count;
                 actorIndex++)
            {
                CityPedestrianActor actor =
                    cityRoot.Pedestrians.Actors[actorIndex];
                Assert.That(
                    actor.CollisionEnabled,
                    Is.EqualTo(actor.IsSpawned));
                Assert.That(
                    actor.gameObject.layer,
                    Is.EqualTo(CityPedestrianCollision.LayerIndex));
            }

            Assert.That(cityRoot.BusPlans.Select(p => p.Number), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(cityRoot.BusStops.transform.childCount,
                Is.EqualTo(CityBusNetworkFurniture.Stops(cityRoot.BusPlans).Count()));
            Assert.That(cityRoot.BusVehicles.Count, Is.EqualTo(cityRoot.BusPlans.Count * CityBusDirector.VehiclesPerLine));
            foreach (var line in cityRoot.BusVehicles)
            {
                Assert.That(line.IsInitialized && line.Actor.HasRoutePhase, Is.True);
                Assert.That(line.Plan.IsEmpty, Is.False);
                Assert.That(line.Plan.SpawnAnchors, Is.Not.Empty);
                Assert.That(line.Count, Is.EqualTo(1));
                Assert.That(line.PoolCapacity, Is.EqualTo(1));
                Assert.That(line.Actor.gameObject.layer, Is.EqualTo(CityBusCollision.LayerIndex));
            }
            Assert.That(cityRoot.BusVehicles.Sum(l => l.ActiveCount), Is.InRange(0, CityBusDirector.MaximumActiveModels));
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    CityBusCollision.DefaultLayerIndex,
                    CityBusCollision.LayerIndex),
                Is.False);
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    CityPedestrianCollision.LayerIndex,
                    CityBusCollision.LayerIndex),
                Is.False);

            // Visibility follows the scheduled vehicle. Stand beside an actual phase,
            // outside both its hull and the truck's delivery reservation.
            var inspected = cityRoot.BusVehicles.First(l => !l.CanneryBlocksSpawn(l.Actor.Position, l.Actor.Rotation));
            Vector3 returnPosition = cityRoot.Player.GameObject.transform.position;
            cityRoot.Player.Motor.Teleport(inspected.Actor.Position + inspected.Actor.transform.right * 8f);
            inspected.Advance(.20f);
            Assert.That(inspected.ActiveCount, Is.EqualTo(1), "An approaching real line must expose its model.");
            cityRoot.Player.Motor.Teleport(returnPosition);

            Transform homeRoot =
                (cityRoot.World.RidgeRoot ?? cityRoot.World.Root).transform.Find("Player Home");
            Assert.That(homeRoot, Is.Not.Null);
            Transform mailboxCollider =
                homeRoot.Find("Home Mailbox Collider");
            Assert.That(mailboxCollider, Is.Not.Null);
            Assert.That(
                mailboxCollider.GetComponent<BoxCollider>(),
                Is.Not.Null);

            Transform fenceRoot = cityRoot.World.Root.transform.Find(
                "Road Edge Fences");
            Assert.That(fenceRoot, Is.Not.Null);
            Assert.That(cityRoot.World.FencePlan, Is.Not.Null);
            Assert.That(
                fenceRoot.childCount,
                Is.GreaterThan(2));
            Renderer[] fenceRenderers =
                fenceRoot.GetComponentsInChildren<Renderer>(true);
            Assert.That(fenceRenderers.Length, Is.GreaterThan(2));
            for (int index = 0;
                 index < fenceRoot.childCount;
                 index++)
            {
                Transform chunk = fenceRoot.GetChild(index);
                Assert.That(
                    chunk.name,
                    Does.StartWith("Fence Chunk "));
                Assert.That(
                    chunk.childCount,
                    Is.GreaterThan(0));
            }

            for (int index = 0;
                 index < fenceRenderers.Length;
                 index++)
            {
                Assert.That(
                    fenceRenderers[index].bounds.size.x,
                    Is.LessThanOrEqualTo(49f));
                Assert.That(
                    fenceRenderers[index].bounds.size.z,
                    Is.LessThanOrEqualTo(49f));
            }

            MeshCollider[] railColliders =
                fenceRoot.GetComponentsInChildren<MeshCollider>(true);
            Assert.That(railColliders, Is.Not.Empty);
            int safetyRailCount = 0;
            for (int index = 0; index < fenceRenderers.Length; index++)
            {
                Renderer renderer = fenceRenderers[index];
                if (renderer.name == "Safety Rails")
                {
                    safetyRailCount++;
                    Assert.That(
                        renderer.GetComponent<MeshCollider>(),
                        Is.Not.Null);
                }
                else if (renderer.name == "Fence Posts")
                {
                    Assert.That(renderer.GetComponent<Collider>(), Is.Null);
                }
            }

            Assert.That(railColliders, Has.Length.EqualTo(safetyRailCount));
            Assert.That(
                cityRoot.World.FencePlan.ParkGateOpenings,
                Has.Count.EqualTo(
                    cityRoot.Layout.Park.Gates.Count));
            Assert.That(
                cityRoot.World.FencePlan.PlayerHomeOpenings,
                Has.Count.EqualTo(1));

            CharacterController playerController =
                cityRoot.Player.GameObject.GetComponent<
                    CharacterController>();
            foreach (BuildingLot lot in cityRoot.Layout.BuildingLots)
            {
                if (!lot.IsBar)
                {
                    continue;
                }

                Assert.That(
                    TryFindOpening(
                        cityRoot.World.FencePlan,
                        lot.BarId,
                        out RoadFenceOpeningDescriptor opening),
                    Is.True,
                    lot.BarId);
                Assert.That(
                    opening.Width,
                    Is.GreaterThan(
                        BarEntranceGeometry.WalkwayWidth));

                Assert.That(
                    cityRoot.World.TryGetBar(
                        lot.BarId,
                        out BarEntrance entrance),
                    Is.True);
                for (int sample = 0; sample <= 8; sample++)
                {
                    Vector3 point = Vector3.Lerp(
                        lot.ReturnPosition,
                        entrance.transform.position,
                        sample / 8f);
                    Assert.That(
                        cityRoot.World.WalkableArea.Contains(
                            point,
                            playerController.radius),
                        Is.True,
                        $"Entrance path is not walkable for {lot.BarId}.");
                }
            }

            BuildingLot home = cityRoot.Layout.PlayerHome;
            HomeEntrance homeEntrance =
                cityRoot.World.PlayerHome;
            for (int sample = 0; sample <= 8; sample++)
            {
                Vector3 point = Vector3.Lerp(
                    home.ReturnPosition,
                    homeEntrance.transform.position,
                    sample / 8f);
                Assert.That(
                    cityRoot.World.WalkableArea.Contains(
                        point,
                        playerController.radius),
                    Is.True,
                    "The player home entrance path is not walkable.");
            }

            for (int gateIndex = 0;
                 gateIndex < cityRoot.Layout.Park.Gates.Count;
                 gateIndex++)
            {
                CityParkGateDescriptor gate =
                    cityRoot.Layout.Park.Gates[gateIndex];
                Assert.That(
                    TryFindParkGateOpening(
                        cityRoot.World.FencePlan,
                        gate.Id,
                        out RoadFenceOpeningDescriptor opening),
                    Is.True,
                    gate.Id);
                Assert.That(
                    opening.Width,
                    Is.GreaterThanOrEqualTo(gate.Width));
                for (int sample = -5; sample <= 5; sample++)
                {
                    Vector3 point =
                        gate.Center +
                        gate.OutwardNormal * sample;
                    Assert.That(
                        cityRoot.World.WalkableArea.Contains(
                            point,
                            playerController.radius),
                        Is.True,
                        $"Park gate '{gate.Id}' is not continuously walkable.");
                }
            }

            AssertPlayerCanLeaveRoadAndBuildingBlocks(
                cityRoot,
                playerController);
        }

        [UnityTest]
        public IEnumerator CityMap_IsModalAndListsTheHomeBarAndPlaces()
        {
            CityGameRoot cityRoot = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => cityRoot = root);
            yield return WaitUntil(
                () => cityRoot.IsInitialized,
                "City runtime root did not finish initialization.");

            CityMapController map = cityRoot.Map;
            PlayerCameraFollow follow =
                Camera.main.GetComponent<PlayerCameraFollow>();
            IntoxicationHudView hud =
                cityRoot.GetComponentInChildren<IntoxicationHudView>(true);

            Assert.That(map, Is.Not.Null);
            Assert.That(map.Bars, Has.Count.EqualTo(1));
            AssertMapPointsOfInterest(cityRoot, map);
            Assert.That(map.Open(), Is.True);
            Assert.That(cityRoot.Player.Motor.InputEnabled, Is.False);
            Assert.That(cityRoot.Player.Interactor.InputEnabled, Is.False);
            Assert.That(follow.OrbitInputEnabled, Is.False);
            Assert.That(hud.Visible, Is.False);

            Assert.That(cityRoot.DebugWindow.Open(), Is.True);
            Assert.That(map.IsOpen, Is.False);
            Assert.That(map.Open(), Is.False);
            Assert.That(cityRoot.DebugWindow.Close(), Is.True);
            Assert.That(cityRoot.Player.Motor.InputEnabled, Is.True);
            Assert.That(cityRoot.Player.Interactor.InputEnabled, Is.True);
            Assert.That(follow.OrbitInputEnabled, Is.True);
            Assert.That(hud.Visible, Is.True);
            Assert.That(map.Open(), Is.True);
            Assert.That(map.GetBarLabel(0), Is.Not.Empty);

            Assert.That(map.Close(), Is.True);
            Assert.That(cityRoot.Player.Motor.InputEnabled, Is.True);
            Assert.That(cityRoot.Player.Interactor.InputEnabled, Is.True);
            Assert.That(follow.OrbitInputEnabled, Is.True);
            Assert.That(hud.Visible, Is.True);
        }

        [UnityTest]
        public IEnumerator CityScene_BarsHaveUniqueColliderFreeSignGeometry()
        {
            CityGameRoot cityRoot = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => cityRoot = root);
            yield return WaitUntil(
                () => cityRoot.IsInitialized,
                "City runtime root did not finish initialization.");

            BarBuildingMarker[] markers =
                cityRoot.World.Root.GetComponentsInChildren<BarBuildingMarker>(true);
            Assert.That(markers, Has.Length.EqualTo(cityRoot.World.Bars.Count));

            GameObject exteriorPrefab =
                BarModelResources.LoadFacadePrefab();
            Assert.That(exteriorPrefab, Is.Not.Null);
            BarAssetRegistry exteriorRegistry =
                exteriorPrefab.GetComponent<BarAssetRegistry>();
            Assert.That(exteriorRegistry, Is.Not.Null);
            Assert.That(
                exteriorRegistry.DesignId,
                Is.EqualTo("bar_exterior_v2"));
            Assert.That(
                exteriorPrefab.transform.localScale,
                Is.EqualTo(Vector3.one),
                "The complete pub is authored directly in metres.");

            var markerIds = new HashSet<string>(StringComparer.Ordinal);
            Material sharedMarkerMaterial = null;
            for (int index = 0; index < markers.Length; index++)
            {
                BarBuildingMarker marker = markers[index];
                Assert.That(marker.BarId, Is.Not.Null.And.Not.Empty);
                Assert.That(
                    markerIds.Add(marker.BarId),
                    Is.True,
                    $"Bar '{marker.BarId}' must have exactly one visual marker.");

                // The sign is real geometry rather than a camera-facing
                // sprite, so the shared-asset rule it has to satisfy is the
                // material one: no bar may instance its own.
                Assert.That(marker.PanelRenderer, Is.Not.Null);
                Assert.That(
                    marker.PanelRenderer.name,
                    Is.EqualTo("Bar Sign Panel"),
                    "The marker must expose the backing panel, not whichever " +
                    "alphabetically sorted hanger registered first.");
                Assert.That(
                    marker.SignRenderers,
                    Is.Not.Empty,
                    $"Bar '{marker.BarId}' must carry a built sign.");
                if (sharedMarkerMaterial == null)
                {
                    sharedMarkerMaterial = marker.PanelRenderer.sharedMaterial;
                    Assert.That(sharedMarkerMaterial, Is.Not.Null);
                }
                else
                {
                    Assert.That(
                        marker.PanelRenderer.sharedMaterial,
                        Is.SameAs(sharedMarkerMaterial),
                        "All bar signs must reuse one shared material.");
                }

                for (int part = 0; part < marker.SignRenderers.Count; part++)
                {
                    Renderer signPart = marker.SignRenderers[part];
                    Assert.That(signPart, Is.Not.Null);
                    Assert.That(
                        signPart.transform.IsChildOf(marker.transform),
                        Is.True,
                        "Every sign plate hangs under its own marker.");
                }

                Assert.That(
                    marker.GetComponentsInChildren<Collider>(true),
                    Is.Empty,
                    $"Bar marker '{marker.BarId}' must be visual-only.");
                Assert.That(
                    marker.GetComponentsInChildren<Collider2D>(true),
                    Is.Empty,
                    $"Bar marker '{marker.BarId}' must be visual-only.");

                Assert.That(
                    cityRoot.World.TryGetBar(
                        marker.BarId,
                        out BarEntrance entrance),
                    Is.True);
                Transform barBuilding = entrance.transform.parent;
                Transform canopy = barBuilding.Find("Bar Entrance Canopy");
                Assert.That(
                    canopy,
                    Is.Not.Null,
                    $"Bar '{marker.BarId}' is missing its entrance canopy.");
                Assert.That(
                    canopy.GetComponent<Collider>(),
                    Is.Null);

                BuildingLot markerLot = null;
                for (int lotIndex = 0;
                     lotIndex < cityRoot.Layout.BuildingLots.Count;
                     lotIndex++)
                {
                    BuildingLot candidate =
                        cityRoot.Layout.BuildingLots[lotIndex];
                    if (candidate.BarId == marker.BarId)
                    {
                        markerLot = candidate;
                        break;
                    }
                }

                Assert.That(markerLot, Is.Not.Null);
                Vector3 frontage = new Vector3(
                    markerLot.FrontageDirection.x,
                    0f,
                    markerLot.FrontageDirection.y);
                Assert.That(
                    barBuilding.Find("Front Windows"),
                    Is.Null,
                    "The authored pub must not keep generic window bands.");

                Transform model = barBuilding.Find(
                    CitySpecialBuildingWorldBuilder.ModelRootName);
                Assert.That(model, Is.Not.Null);
                Transform foundation = model.Find(
                    CitySpecialBuildingWorldBuilder.FoundationObjectName);
                Assert.That(foundation, Is.Not.Null);
                Assert.That(foundation.GetComponent<Collider>(), Is.Null);
                Renderer foundationRenderer =
                    foundation.GetComponent<Renderer>();
                Assert.That(foundationRenderer, Is.Not.Null);
                Assert.That(
                    foundationRenderer.bounds.size.x,
                    Is.LessThan(markerLot.Size.x - 0.07f));
                Assert.That(
                    foundationRenderer.bounds.size.z,
                    Is.LessThan(markerLot.Size.y - 0.07f));
                var foundationProperties = new MaterialPropertyBlock();
                foundationRenderer.GetPropertyBlock(foundationProperties);
                Assert.That(
                    foundationProperties.GetTexture(
                        Shader.PropertyToID("_BaseMap")),
                    Is.EqualTo(
                        BarExteriorSurfaceAppearance.GetTexture(
                            BarExteriorSurfaceKind.Brick)));
                Assert.That(
                    model.Find(
                        CitySpecialBuildingWorldBuilder.ShellObjectName),
                    Is.Null,
                    "The complete pub must replace the old CityMisc shell.");
                Assert.That(
                    model.Find(
                        CitySpecialBuildingWorldBuilder.RoofObjectName),
                    Is.Null);

                string[] requiredParts =
                {
                    "Pub Brick Shell",
                    "Pub Rendered Upper Storey",
                    "Pub Slate Roof",
                    "Pub Ground Floor Glass",
                    "Pub Upper Sash Frames",
                    "Bar Entrance Flanking Panels",
                    "Bar Outer Bay Flanking Panels",
                    "Bar Entrance Reveal Panels",
                    "Bar Door",
                    "Bar Door Frame Left",
                    "Bar Door Frame Right"
                };
                for (int partIndex = 0;
                     partIndex < requiredParts.Length;
                     partIndex++)
                {
                    Transform part =
                        barBuilding.Find(requiredParts[partIndex]);
                    Assert.That(
                        part,
                        Is.Not.Null,
                        $"Bar '{marker.BarId}' is missing " +
                        $"'{requiredParts[partIndex]}'.");
                    Assert.That(
                        part.GetComponentsInChildren<Collider>(true),
                        Is.Empty);
                    Assert.That(
                        part.GetComponentsInChildren<Light>(true),
                        Is.Empty);
                    Assert.That(
                        part.GetComponentsInChildren<Camera>(true),
                        Is.Empty);
                }

                float lotFrontage = Mathf.Abs(frontage.x) > 0.5f
                    ? markerLot.Size.y
                    : markerLot.Size.x;
                float lotDepth = Mathf.Abs(frontage.x) > 0.5f
                    ? markerLot.Size.x
                    : markerLot.Size.y;
                Assert.That(
                    exteriorRegistry.Dimensions.Width,
                    Is.EqualTo(lotFrontage).Within(0.001f));
                Assert.That(
                    exteriorRegistry.Dimensions.Depth,
                    Is.EqualTo(lotDepth).Within(0.001f));
                Assert.That(
                    exteriorRegistry.Dimensions.Height,
                    Is.EqualTo(markerLot.Height).Within(0.001f));

                Renderer door = barBuilding
                    .Find("Bar Door")
                    .GetComponent<Renderer>();
                Assert.That(door, Is.Not.Null);
                Vector3 expectedDoorCentre = markerLot.DoorPosition -
                    (frontage * 0.16f) +
                    (Vector3.up * 1.17f);
                Assert.That(
                    Vector3.Distance(
                        door.bounds.center,
                        expectedDoorCentre),
                    Is.LessThan(0.02f),
                    $"Bar '{marker.BarId}' moved away from its door anchor.");

                Renderer canopyRenderer =
                    canopy.GetComponent<Renderer>();
                Assert.That(canopyRenderer, Is.Not.Null);
                Vector3 frontageOffset =
                    canopyRenderer.bounds.center - markerLot.DoorPosition;
                frontageOffset.y = 0f;
                Assert.That(
                    Vector3.Dot(frontageOffset.normalized, frontage),
                    Is.GreaterThan(0.999f),
                    $"Bar '{marker.BarId}' must face its frontage road.");

                Assert.That(
                    barBuilding.Find("Bar Door Frame"),
                    Is.Null,
                    "The obsolete duplicate frame object must not survive.");
                Transform logicalCollision = barBuilding.Find(
                    CityBuildingPrototypeWorldBuilder
                        .LogicalCollisionObjectName);
                Assert.That(logicalCollision, Is.Not.Null);
                Assert.That(
                    logicalCollision.GetComponent<BoxCollider>(),
                    Is.Not.Null);
            }

            for (int index = 0; index < cityRoot.World.Bars.Count; index++)
            {
                string expectedBarId = cityRoot.World.Bars[index].BarId;
                Assert.That(
                    markerIds,
                    Does.Contain(expectedBarId),
                    $"Bar '{expectedBarId}' is missing its visual marker.");
            }

            int ordinaryBuildingCount = 0;
            for (int index = 0; index < cityRoot.Layout.BuildingLots.Count; index++)
            {
                BuildingLot lot = cityRoot.Layout.BuildingLots[index];
                if (lot.IsBar ||
                    lot.IsPlayerHome ||
                    lot.IsSupermarket ||
                    !lot.HasBuilding)
                {
                    continue;
                }

                ordinaryBuildingCount++;
                Transform building = cityRoot.World.Root.transform.Find(
                    $"Building {lot.Cell.x}-{lot.Cell.y}");
                Assert.That(building, Is.Not.Null);
                Assert.That(
                    building.GetComponentsInChildren<BarBuildingMarker>(true),
                    Is.Empty,
                    $"Ordinary building at {lot.Cell} must not have a bar marker.");
                Assert.That(
                    building.Find("Bar Entrance Canopy"),
                    Is.Null,
                    $"Ordinary building at {lot.Cell} must not have a bar canopy.");
            }

            Assert.That(ordinaryBuildingCount, Is.GreaterThan(0));
            Transform playerHome =
                (cityRoot.World.RidgeRoot ?? cityRoot.World.Root).transform.Find("Player Home");
            Assert.That(playerHome, Is.Not.Null);
            // The door has been a part of the authored exterior model since
            // the home stopped being primitives (3713d2d0); the mailbox is
            // still the lot's own.
            Transform homeExterior = playerHome.Find(
                CityPlayerHomeExteriorWorldBuilder.CityObjectName);
            Assert.That(
                homeExterior,
                Is.Not.Null,
                "The hero's home must stand as its authored exterior.");
            PlayerHomeExteriorAssetRegistry homeRegistry =
                homeExterior.GetComponent<PlayerHomeExteriorAssetRegistry>();
            Assert.That(homeRegistry, Is.Not.Null);
            Assert.That(
                HasPlayerHomeExteriorPart(
                    homeRegistry,
                    "Player Home Entrance Door"),
                Is.True,
                "The authored home exterior must carry its entrance door.");
            Assert.That(
                playerHome.Find("Home Mailbox"),
                Is.Not.Null);
            Assert.That(
                playerHome.GetComponentInChildren<HomeEntrance>(true),
                Is.Not.Null);
            Assert.That(cityRoot.World.ParkRoot, Is.Not.Null);
            Assert.That(
                cityRoot.World.ParkRoot.transform.Find("Park Lawn"),
                Is.Not.Null);
            // One plaza per authored park region, asked of the plan rather
            // than spelled out. The park had two regions when this was
            // written and the literal names outlived that; what the scene
            // owes is a plaza for every region the plan declares, however
            // many the city's shape leaves room for.
            Assert.That(
                cityRoot.Layout.Park.Regions.Count,
                Is.GreaterThan(0),
                "A park with no regions has no plazas to build.");
            for (int region = 0;
                 region < cityRoot.Layout.Park.Regions.Count;
                 region++)
            {
                Assert.That(
                    cityRoot.World.ParkRoot.transform.Find(
                        $"Park Plaza {region + 1}"),
                    Is.Not.Null,
                    $"Park region {region + 1} has no plaza.");
            }
            // Boundary hedges are a LAYOUT decision - `BuildPark` only
            // raises them when the blueprint asks for them - so the test
            // asks the same question the builder does instead of demanding
            // a hedge round every park the city can generate.
            Transform hedgeGroup =
                cityRoot.World.ParkRoot.transform.Find(
                    "Park Boundary Hedges");
            Transform hedgeColliders =
                cityRoot.World.ParkRoot.transform.Find(
                    "Park Hedge Colliders");
            if (cityRoot.Layout.HasParkBoundaryHedges)
            {
                Assert.That(hedgeGroup, Is.Not.Null);
                Assert.That(hedgeColliders, Is.Not.Null);
                Assert.That(
                    hedgeColliders.GetComponents<BoxCollider>(),
                    Is.Not.Empty);
            }
            else
            {
                Assert.That(
                    hedgeGroup,
                    Is.Null,
                    "A park the blueprint did not hedge must not grow one.");
            }

            Transform benchColliders =
                cityRoot.World.ParkRoot.transform.Find(
                    "Park Bench Colliders");
            Assert.That(benchColliders, Is.Not.Null);
            Assert.That(
                benchColliders.GetComponents<BoxCollider>(),
                Has.Length.EqualTo(
                    cityRoot.Layout.Park.BenchPositions.Count));
            int hedgeColliderCount = hedgeColliders == null
                ? 0
                : hedgeColliders.GetComponents<BoxCollider>().Length;
            Assert.That(
                cityRoot.World.ParkRoot.GetComponentsInChildren<
                    Collider>(true),
                Has.Length.EqualTo(
                    cityRoot.Layout.Park.TreePositions.Count +
                    cityRoot.Layout.Park.BenchPositions.Count +
                    hedgeColliderCount +
                    3));

            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            PlayerCameraFollow follow = camera.GetComponent<PlayerCameraFollow>();
            Assert.That(follow, Is.Not.Null);

            Vector3 initialCameraForward = Vector3.ProjectOnPlane(
                camera.transform.forward,
                Vector3.up).normalized;

            // A sign made of geometry belongs to the building, not to the
            // viewer. The sprite it replaced turned to face the camera, which
            // is exactly what must no longer happen: capture every plate's
            // world pose, swing the camera a quarter turn, and require the
            // signs not to have moved at all.
            var signPoses = new List<(Transform Plate, Vector3 Position,
                Quaternion Rotation)>();
            for (int index = 0; index < markers.Length; index++)
            {
                IReadOnlyList<Renderer> plates = markers[index].SignRenderers;
                for (int part = 0; part < plates.Count; part++)
                {
                    Transform plate = plates[part].transform;
                    signPoses.Add(
                        (plate, plate.position, plate.rotation));
                }
            }

            Assert.That(signPoses, Is.Not.Empty);

            follow.RotateYaw(90f);
            follow.Snap();
            yield return null;

            Vector3 rotatedCameraForward = Vector3.ProjectOnPlane(
                camera.transform.forward,
                Vector3.up).normalized;
            Assert.That(
                Vector3.Angle(initialCameraForward, rotatedCameraForward),
                Is.GreaterThan(80f));

            for (int index = 0; index < signPoses.Count; index++)
            {
                (Transform plate, Vector3 position, Quaternion rotation) =
                    signPoses[index];
                Assert.That(
                    Vector3.Distance(plate.position, position),
                    Is.LessThan(0.0001f),
                    $"Sign plate '{plate.name}' moved with the camera.");
                Assert.That(
                    Quaternion.Angle(plate.rotation, rotation),
                    Is.LessThan(0.01f),
                    $"Sign plate '{plate.name}' turned with the camera; a " +
                    "hanging sign keeps the orientation of the wall it hangs " +
                    "on.");
            }

        }

        [UnityTest]
        public IEnumerator BarInteriorScene_BootstrapsPlayerAndSingleExitOnly()
        {
            BarTestTime.StartFullAttendance("bar-smoke-test");
            GameSessionState.EnterBar("bar-smoke-test");

            BarInteriorRoot interiorRoot = null;
            yield return LoadSceneAndWaitForRoot<BarInteriorRoot>(
                SceneIds.BarInterior,
                InteriorRootName,
                root => interiorRoot = root);
            yield return WaitUntil(
                () => interiorRoot.IsInitialized,
                "Bar interior runtime root did not finish initialization.");

            Assert.That(interiorRoot.Player.GameObject, Is.Not.Null);
            Assert.That(
                interiorRoot.Player.GameObject.transform.IsChildOf(interiorRoot.transform),
                Is.True);
            Assert.That(
                interiorRoot.GetComponentsInChildren<BarExit>(true),
                Has.Length.EqualTo(1));
            Assert.That(interiorRoot.DebugWindow, Is.Not.Null);
            Assert.That(
                interiorRoot.DebugWindow.IsInitialized,
                Is.True);
            Assert.That(interiorRoot.Layout, Is.Not.Null);
            Assert.That(interiorRoot.Layout.RoomSize,
                Is.EqualTo(new Vector2(BarInteriorLayoutPlanner.RoomWidth, BarInteriorLayoutPlanner.RoomDepth)));
            Assert.That(interiorRoot.Layout.RoomHeight, Is.EqualTo(BarInteriorLayoutPlanner.RoomHeight));
            Assert.That(interiorRoot.Room, Is.Not.Null);
            //  The room is built from an authored model now, but its
            //  parts are still direct children under their own names -
            //  the placer flattens the model's wrapper away precisely so
            //  that lookups like these keep working.
            Assert.That(interiorRoot.Room.Find("Ceiling"), Is.Not.Null);
            //  Collision hangs off the ROOM, on a child per authored
            //  box, never on the model part it describes: a part's
            //  transform carries the FBX unit factor of a hundred and
            //  the axis conversion, and a BoxCollider reads its centre
            //  and size in that space.
            Collider floorCollider = interiorRoot.Room
                .Find("Floor Collision")
                .GetComponent<Collider>();
            Assert.That(
                floorCollider,
                Is.Not.Null,
                "the floor still needs its authored collision");
            Physics.SyncTransforms();
            Assert.That(
                floorCollider.bounds.size.x,
                Is.EqualTo(interiorRoot.Layout.RoomSize.x).Within(0.1f),
                $"the floor collides across {floorCollider.bounds.size}, " +
                "not across the room");
            Assert.That(
                floorCollider.bounds.max.y,
                Is.EqualTo(0f).Within(0.05f),
                "the hero has no floor at his own feet");
            Assert.That(interiorRoot.Room.Find("Backbar Amber Sign"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Booth Base 1 Near"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Booth Base 1 Far"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Small Stage"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Coat Rack"), Is.Null);
            Assert.That(interiorRoot.Room.Find("Coat Rack Hooks"), Is.Null);
            Assert.That(interiorRoot.Room.Find("Coat Rack Collision"), Is.Null);
            Assert.That(interiorRoot.Room.Find("Social Pub Table 4"), Is.Null);
            Assert.That(interiorRoot.Room.GetComponentsInChildren<Transform>(true).Count(part =>
                part.name.StartsWith("Social Pub Table ", StringComparison.Ordinal) &&
                !part.name.EndsWith(" Leg", StringComparison.Ordinal) &&
                part.GetComponent<Renderer>() != null), Is.EqualTo(2));
            Assert.That(interiorRoot.Room.Find("Jukebox Rug"), Is.Not.Null);
            Collider stageCollider = interiorRoot.Room
                .Find("Small Stage Collision")
                .GetComponent<Collider>();
            Collider counterCollider = interiorRoot.Room
                .Find("Bar Counter Collision")
                .GetComponent<Collider>();
            Assert.That(stageCollider.bounds.center.x, Is.EqualTo(4.1f).Within(.001f));
            Assert.That(stageCollider.bounds.center.z, Is.EqualTo(-2.7f).Within(.001f));
            Assert.That(stageCollider.bounds.size.x, Is.EqualTo(2.1f).Within(.001f));
            Assert.That(stageCollider.bounds.size.z, Is.EqualTo(1.65f).Within(.001f));
            Assert.That(
                stageCollider.bounds.Intersects(
                    counterCollider.bounds),
                Is.False,
                $"Stage {stageCollider.bounds} overlaps counter " +
                $"{counterCollider.bounds}.");
            Assert.That(interiorRoot.Atmosphere, Is.Not.Null);
            Assert.That(Camera.main.GetUniversalAdditionalCameraData()
                .renderPostProcessing, Is.True);
            Assert.That(interiorRoot.Atmosphere.PracticalLights,
                Has.Count.EqualTo(BarInteriorAtmosphere.MaximumPracticalLights));
            for (int lightIndex = 0;
                 lightIndex <
                 interiorRoot.Atmosphere.PracticalLights.Count;
                 lightIndex++)
            {
                Light light = interiorRoot.Atmosphere.PracticalLights[lightIndex];
                LightShadows expectedShadows = light.name switch
                {
                    "counter-pendant-left" or "washroom-ceiling" => LightShadows.Hard,
                    "washroom-sign" => LightShadows.Soft,
                    _ => LightShadows.None
                };
                Assert.That(light.shadows, Is.EqualTo(expectedShadows), light.name);
            }

            Assert.That(interiorRoot.Patrons, Is.Not.Null);
            Assert.That(
                interiorRoot.Patrons,
                Is.Not.Empty,
                "The bar must seat its 3D guests.");
            int drinkingPatrons = 0;
            int boothPatrons = 0;
            int counterPatrons = 0;
            int tablePatrons = 0;
            var drinkKinds = new HashSet<BarPatronDrinkPropKind>();
            foreach (BarPatron patron in interiorRoot.Patrons)
            {
                Assert.That(patron.Registry, Is.Not.Null);
                Assert.That(patron.Presentation, Is.Not.Null);
                Assert.That(
                    patron.Registry.DesignId,
                    Is.Not.EqualTo(
                        CityPedestrianResources.BabushkaDesignId),
                    "The bar crowd must never select the standing-only " +
                    "grandmother model for furniture seating.");
                Assert.That(
                    patron.Anchor.Role,
                    Is.Not.EqualTo(BarNpcRole.Bartender),
                    "The bartender anchor belongs to the dedicated " +
                    "ordinary bartender, not a patron slot.");

                switch (patron.Anchor.Role)
                {
                    case BarNpcRole.SeatedPatron:
                        boothPatrons++;
                        Assert.That(patron.IsSeated, Is.True);
                        Assert.That(patron.Presentation.IsSeated, Is.True);
                        Assert.That(patron.Drinking, Is.Not.Null);
                        Assert.That(patron.Drinking.IsTableLean, Is.True);
                        Assert.That(patron.Drinking.IsSeatedTable, Is.True);
                        Assert.That(patron.Drinking.AuthoredDrinkClip, Is.Null,
                            "Sofa drinking must retain the shared seated lower body.");
                        Assert.That(patron.Drinking.SurfaceRenderer, Is.Not.Null);
                        Assert.That(patron.Drinking.SurfaceRenderer.name,
                            Does.StartWith("Booth Table Top "));
                        break;
                    case BarNpcRole.CounterPatron:
                        counterPatrons++;
                        Assert.That(patron.IsSeated, Is.True);
                        Assert.That(patron.Presentation.IsSeated, Is.True);
                        Assert.That(patron.Drinking, Is.Not.Null);
                        Assert.That(
                            patron.Drinking.AuthoredDrinkClip,
                            Is.Not.Null);
                        Assert.That(
                            patron.Drinking.IsTableLean,
                            Is.False);
                        Assert.That(patron.Drinking.IsSeatedTable, Is.False);
                        break;
                    case BarNpcRole.StandingPatron:
                        tablePatrons++;
                        Assert.That(patron.IsSeated, Is.False);
                        Assert.That(
                            patron.Registry.transform.localPosition.y,
                            Is.EqualTo(0f).Within(0.001f));
                        Assert.That(patron.Drinking, Is.Not.Null);
                        Assert.That(
                            patron.Drinking.IsTableLean,
                            Is.True);
                        Assert.That(patron.Drinking.IsSeatedTable, Is.False);
                        break;
                }

                if (patron.Drinking == null)
                {
                    continue;
                }

                drinkingPatrons++;
                Assert.That(patron.Drinking.DrinkProp, Is.Not.Null);
                BarPatronDrinkProp drink = patron.Drinking.DrinkProp;
                drinkKinds.Add(drink.Kind);
                Assert.That(drink.Root, Is.SameAs(patron.Drinking.BottleRoot));
                Assert.That(drink.Mouth, Is.SameAs(patron.Drinking.BottleMouth));
                Assert.That(patron.Drinking.GripKind, Is.EqualTo(drink.GripKind));
                Assert.That(patron.Drinking.HandPose.GetGripKind(false),
                    Is.EqualTo(drink.GripKind),
                    "Each drink must select its matching authored hand shape.");
                Assert.That(patron.Drinking.SurfaceRenderer, Is.Not.Null);
                Assert.That(
                    patron.Drinking.BottleRoot,
                    Is.Not.Null);
                Assert.That(
                    patron.Drinking.BottleRoot.IsChildOf(
                        patron.Registry.transform),
                    Is.True,
                    "The visit-owned drink rig must stay owned by its guest.");
                Assert.That(
                    patron.Drinking.BottleRoot
                        .GetComponentsInChildren<Renderer>(true),
                    Is.Not.Empty,
                    "The held drink must be a visible authored prop.");
            }

            Assert.That(
                drinkingPatrons,
                Is.EqualTo(8),
                "All four sofa, two counter and two standing guests drink.");
            Assert.That(drinkKinds, Is.SupersetOf(new[]
            {
                BarPatronDrinkPropKind.Pint,
                BarPatronDrinkPropKind.WineGlass,
                BarPatronDrinkPropKind.ShotGlass,
                BarPatronDrinkPropKind.Snifter
            }), "Every visit uses all four glasses. The table and booth guests can also get a bottle.");
            Assert.That(
                boothPatrons,
                Is.EqualTo(4));
            Assert.That(counterPatrons, Is.EqualTo(2));
            Assert.That(tablePatrons, Is.EqualTo(2));

            Assert.That(
                interiorRoot.Bartender,
                Is.Not.Null,
                "The ordinary bartender must stand behind the counter.");
            Assert.That(
                interiorRoot.Bartender.IsInitialized,
                Is.True);
            Assert.That(
                interiorRoot.Bartender.UsesOrdinaryRig,
                Is.True,
                "The active provider must not spawn the retained " +
                "six-armed legacy asset.");
            Assert.That(
                interiorRoot.Bartender.ChainCount,
                Is.EqualTo(
                    BarBartenderPresentation.OrdinaryHandCount));
            for (int chain = 0;
                 chain < interiorRoot.Bartender.ChainCount;
                 chain++)
            {
                Assert.That(
                    interiorRoot.Bartender.GetChainGrip(chain),
                    Is.Not.Null,
                    "Each ordinary service hand must expose its grip.");
            }

            Assert.That(interiorRoot.Soundscape, Is.Not.Null);
            Assert.That(
                interiorRoot.Soundscape.CrowdSource,
                Is.Not.Null);
            Assert.That(
                interiorRoot.Soundscape.CueSource,
                Is.Not.Null);
            Assert.That(
                interiorRoot.ArrivalPresentation,
                Is.Not.Null);
            Assert.That(
                interiorRoot.ArrivalPresentation.IsPlaying,
                Is.True);
            const int arrivalSamples = 32;
            for (int sample = 0;
                 sample <= arrivalSamples;
                 sample++)
            {
                Physics.SyncTransforms();
                Assert.That(
                    Physics.CheckSphere(
                        Camera.main.transform.position,
                        0.08f,
                        Physics.AllLayers,
                        QueryTriggerInteraction.Ignore),
                    Is.False,
                    $"Arrival camera intersects geometry at sample {sample}.");
                interiorRoot.ArrivalPresentation.AdvancePresentation(
                    interiorRoot.ArrivalPresentation.Duration /
                    arrivalSamples);
            }

            Assert.That(
                interiorRoot.ArrivalPresentation.IsPlaying,
                Is.False);
            Assert.That(interiorRoot.Music, Is.Not.Null);
            Assert.That(interiorRoot.Music.Source, Is.Not.Null);
            Assert.That(interiorRoot.Music.Source.loop, Is.True);
            Assert.That(interiorRoot.Music.Source.playOnAwake, Is.False);
            Assert.That(
                interiorRoot.Music.Source.spatialBlend,
                Is.EqualTo(BarMusicPlayer.SpatialBlend));
            Assert.That(
                interiorRoot.Music.Source.rolloffMode,
                Is.EqualTo(AudioRolloffMode.Linear));
            Assert.That(
                interiorRoot.Music.ToneFilter.cutoffFrequency,
                Is.EqualTo(
                    BarMusicPlayer.SpeakerLowPassFrequency).Within(1f));
            Assert.That(interiorRoot.Music.SpeakerHighPass, Is.Not.Null);
            Assert.That(interiorRoot.Music.SpeakerDistortion, Is.Not.Null);
            Assert.That(interiorRoot.Music.CabinetSource, Is.Not.Null);
            Assert.That(interiorRoot.Music.ActiveClip, Is.Not.Null);
            Assert.That(
                interiorRoot.Music.ActiveClip.name,
                Is.EqualTo(BarMusicPlayer.TrackName));
            Assert.That(
                interiorRoot.Music.transform.IsChildOf(interiorRoot.transform),
                Is.True);
            Transform jukebox =
                interiorRoot.Room.Find("Bar Jukebox");
            Transform grille = jukebox != null
                ? jukebox.Find("Jukebox Grille")
                : null;
            Renderer grilleRenderer = grille != null
                ? grille.GetComponent<Renderer>()
                : null;
            Assert.That(jukebox, Is.Not.Null);
            Assert.That(grilleRenderer, Is.Not.Null);
            Assert.That(
                interiorRoot.Music.transform.parent,
                Is.SameAs(jukebox));
            Assert.That(
                Vector3.Distance(
                    interiorRoot.Music.transform.position,
                    grilleRenderer.bounds.center),
                Is.LessThan(0.001f));
            BarJukeboxInteraction jukeboxInteraction =
                jukebox.GetComponentInChildren<
                    BarJukeboxInteraction>(true);
            Assert.That(jukeboxInteraction, Is.Not.Null);
            Assert.That(
                jukeboxInteraction.MusicPlayer,
                Is.SameAs(interiorRoot.Music));
            // `LightRenderers` is an array behind `IReadOnlyList`, and this
            // NUnit's `Has.Count` reflects for a public `Count` property an
            // array does not have. Ask the interface for its count instead.
            Assert.That(
                jukeboxInteraction.LightRenderers.Count,
                Is.EqualTo(BarJukeboxInteraction.LightChannelCount));
            Assert.That(
                jukebox.GetComponentsInChildren<Light>(true),
                Is.Empty);
            Assert.That(interiorRoot.CounterStation, Is.Not.Null);
            Assert.That(interiorRoot.DrinkShop, Is.Not.Null);
            Assert.That(interiorRoot.CounterStation.UsesPhysicalSeat, Is.True);
            Assert.That(
                interiorRoot.DrinkShop.HasPhysicalMenuPresentation,
                Is.True);
            var bartenderRig = interiorRoot.Bartender.Registry;
            Transform carrier = interiorRoot.DrinkShop.MenuPresentation.Carrier;
            Assert.That(carrier, Is.EqualTo(bartenderRig.MenuGripAnchor));
            Assert.That(carrier.IsChildOf(bartenderRig.LeftHand), Is.True,
                "The bartender's authored menu edge grasp is driven by his left hand.");
            Assert.That(interiorRoot.CounterStation.Seat, Is.Not.Null);
            Assert.That(interiorRoot.CounterStation.SeatView, Is.Not.Null);
            Assert.That(
                interiorRoot.GetComponentsInChildren<BarCounterStation>(true),
                Has.Length.EqualTo(5));
            Assert.That(interiorRoot.CounterStations, Has.Count.EqualTo(3));
            Transform drinkOrderPoint =
                interiorRoot.Room.Find("Drink Order Point");
            Transform drinkOrderSign =
                interiorRoot.Room.Find("Drink Order Sign");
            Assert.That(
                drinkOrderPoint,
                Is.Null,
                "The hero stool must not have a unique floor marker.");
            Renderer drinkOrderSignRenderer = drinkOrderSign != null
                ? drinkOrderSign.GetComponent<Renderer>()
                : null;
            Assert.That(
                drinkOrderSignRenderer == null ||
                !drinkOrderSignRenderer.enabled,
                Is.True,
                "The former single-seat attraction sign stays absent.");
            BoxCollider counterStationTrigger =
                interiorRoot.CounterStation.GetComponent<BoxCollider>();
            Assert.That(counterStationTrigger, Is.Not.Null);
            Physics.SyncTransforms();
            Assert.That(
                counterStationTrigger.bounds.Intersects(
                    counterCollider.bounds),
                Is.False);
            Assert.That(CountExactRoots(SceneIds.BarInterior, InteriorRootName), Is.EqualTo(1));
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityGameRoot>(
                    FindObjectsInactive.Include),
                Is.Empty,
                "The city bootstrap must not be installed in BarInterior.");
            Assert.That(
                UnityEngine.Object.FindObjectsByType<BarExit>(
                    FindObjectsInactive.Include),
                Has.Length.EqualTo(1));
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityMusicPlayer>(
                    FindObjectsInactive.Include),
                Is.Empty,
                "The exterior music player must not survive in BarInterior.");

            PlayerCameraFollow follow =
                Camera.main.GetComponent<PlayerCameraFollow>();
            Vector3 counterStationPosition =
                interiorRoot.CounterStation.transform.position;
            counterStationPosition.y = 0.12f;
            interiorRoot.Player.Motor.Teleport(
                counterStationPosition);
            yield return null;
            Assert.That(
                interiorRoot.Player.Interactor.ActiveInteractable,
                Is.EqualTo(interiorRoot.CounterStation));
            Assert.That(
                interiorRoot.CounterStation.PromptKey,
                Is.EqualTo(BarCounterStation.SitPromptKey));

            int cashBefore = GameSessionState.CashBalance;
            int drinksBefore = GameSessionState.DrinksConsumed;
            interiorRoot.CounterStation.Interact(
                interiorRoot.Player.Interactor);
            Assert.That(interiorRoot.DrinkShop.IsOpen, Is.False);
            Assert.That(
                interiorRoot.CounterStation.Seat.OwnsActiveInteraction,
                Is.True,
                "The counter must begin with the visible authored approach.");
            yield return WaitUntil(
                () => interiorRoot.DrinkShop.IsOpen,
                "The drink shop did not open after the hero sat down.");
            Assert.That(interiorRoot.CounterStation.Seat.IsSeated, Is.True);
            Assert.That(
                interiorRoot.CounterStation.SeatView.IsFirstPerson,
                Is.True);
            Assert.That(
                drinkOrderSignRenderer == null ||
                !drinkOrderSignRenderer.enabled,
                Is.True);
            Assert.That(interiorRoot.Player.Motor.InputEnabled, Is.False);
            Assert.That(
                interiorRoot.Player.Interactor.InputEnabled,
                Is.True,
                "The seated interaction must retain E/Enter/South for " +
                "standing, as in the mountain cafe.");
            yield return WaitUntil(
                () => interiorRoot.DrinkShop.MenuState ==
                    BarPromenade.Runtime.World.CounterMenuState.Open,
                "The bartender did not carry and place the menu.");
            Assert.That(
                interiorRoot.DrinkShop.Phase,
                Is.EqualTo(BarDrinkServicePhase.Browsing));
            // The seated service itself - a mug drawn at the tap, carried
            // over and drunk from the hero's own hand - has no fixed
            // duration to skip (8ac6074d), and its whole run, including
            // that an ordinary cancel does not interrupt a committed
            // order, is BarDrinkPhysicalShopPlayModeTests' contract. What
            // the smoke owns is the seat's lifecycle around the menu: a
            // cancel while browsing only rests the menu on the counter,
            // buys nothing, and leaves the hero seated with his hands out
            // of the frame.
            interiorRoot.DrinkShop.Cancel();
            yield return WaitUntil(
                () => interiorRoot.DrinkShop.MenuState ==
                    BarPromenade.Runtime.World.CounterMenuState.Resting,
                "The browsing cancel did not rest the menu on the counter.");
            Assert.That(interiorRoot.DrinkShop.IsOpen, Is.True);
            Assert.That(
                interiorRoot.DrinkShop.Phase,
                Is.EqualTo(BarDrinkServicePhase.Browsing));
            Assert.That(interiorRoot.DrinkShop.IsServing, Is.False);
            Assert.That(
                interiorRoot.DrinkShop.PurchaseCommitted,
                Is.False);
            Assert.That(
                interiorRoot.DrinkShop.FirstPersonArms.IsVisible,
                Is.False,
                "The seated bar view must not draw legacy camera-local arms.");
            Assert.That(
                interiorRoot.DrinkShop.FirstPersonArms.VisualsSuppressed,
                Is.True);
            Assert.That(follow.FixedPoseActive, Is.True);
            Assert.That(
                drinkOrderSignRenderer == null ||
                !drinkOrderSignRenderer.enabled,
                Is.True);
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(cashBefore),
                "Nothing was bought.");
            Assert.That(
                GameSessionState.DrinksConsumed,
                Is.EqualTo(drinksBefore));
            Assert.That(interiorRoot.Player.Motor.InputEnabled, Is.False);
            Assert.That(
                interiorRoot.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(
                follow.OrbitInputEnabled,
                Is.True,
                "With the menu rested the seated hero looks around - and " +
                "at the menu, which is how it reopens.");

            Assert.That(interiorRoot.CounterStation.Seat.RequestExit(), Is.True);
            Assert.That(
                interiorRoot.DrinkShop.MenuState,
                Is.EqualTo(
                    BarPromenade.Runtime.World.CounterMenuState.Resting));
            Assert.That(
                drinkOrderSignRenderer == null ||
                !drinkOrderSignRenderer.enabled,
                Is.True);
            Assert.That(interiorRoot.Player.Motor.InputEnabled, Is.False);
            yield return WaitUntil(
                () => interiorRoot.CounterStation.Seat.Controller.Phase ==
                    PlayerAnimatedInteractionPhase.Idle,
                "The hero did not finish the visible counter stand-up.");
            Assert.That(
                interiorRoot.DrinkShop.MenuState,
                Is.EqualTo(
                    BarPromenade.Runtime.World.CounterMenuState.Retrieving));
            interiorRoot.DrinkShop.AdvancePresentation(
                BarDrinkServiceTimeline.CameraReturnDurationSeconds + 0.01f);
            yield return WaitUntil(
                () => !interiorRoot.DrinkShop.IsOpen,
                "The bartender did not carry the closed menu home.");
            Assert.That(interiorRoot.DrinkShop.IsOpen, Is.False);
            Assert.That(
                drinkOrderSignRenderer == null ||
                !drinkOrderSignRenderer.enabled,
                Is.True);
            Assert.That(follow.FixedPoseActive, Is.False);
            Assert.That(interiorRoot.Player.Motor.InputEnabled, Is.True);
            Assert.That(
                interiorRoot.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(follow.OrbitInputEnabled, Is.True);
        }

        [UnityTest]
        public IEnumerator BarInterior_KeepsJukeboxAisleClear()
        {
            const string barId = CityBar.DefaultHomeBarId;
            BarTestTime.StartFullAttendance(barId);
            GameSessionState.EnterBar(barId);

            BarInteriorRoot interiorRoot = null;
            yield return LoadSceneAndWaitForRoot<BarInteriorRoot>(
                SceneIds.BarInterior,
                InteriorRootName,
                root => interiorRoot = root);
            yield return WaitUntil(
                () => interiorRoot.IsInitialized,
                "Bar interior did not initialize.");

            Assert.That(interiorRoot.Room.Find("Household Wall Field"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Household Wall Detail"), Is.Not.Null);
            Assert.That(interiorRoot.Room.Find("Jukebox Rug"), Is.Not.Null);
            Transform jukebox = interiorRoot.Room.Find("Bar Jukebox");
            Assert.That(jukebox, Is.Not.Null);
            Assert.That(Vector3.Distance(jukebox.localPosition, new Vector3(5f, 0f, -.65f)),
                Is.LessThan(.001f));
            var aisle = new Bounds(interiorRoot.Room.TransformPoint(4.05f, .82f, -.835f),
                new Vector3(1.1f, 1.4f, 1.8f));
            foreach (Collider obstacle in interiorRoot.Room.GetComponentsInChildren<Collider>())
                if (obstacle.enabled && !obstacle.isTrigger)
                    Assert.That(obstacle.bounds.Intersects(aisle), Is.False, obstacle.name);
            Assert.That(Vector3.Dot(jukebox.TransformDirection(Vector3.right), Vector3.left),
                Is.GreaterThan(.999f));
            Assert.That(
                interiorRoot.GetComponentsInChildren<BarCounterStation>(true),
                Has.Length.EqualTo(5));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EnterAndExitBar_ReturnsToSameBarInSameCity()
        {
            float savedDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = .05f;
                yield return VisitBar();
            }
            finally { Time.captureDeltaTime = savedDelta; }
        }

        private sealed class BarDoorCast
        {
            private BarBartenderPresentation bartender;
            private BarCrowdController crowd;
            private CityServiceLantern lamp;
            private BarPatron[] guests;

            internal void Check(string frame, bool capture)
            {
                bartender ??= UnityEngine.Object.FindAnyObjectByType<BarBartenderPresentation>();
                crowd ??= UnityEngine.Object.FindAnyObjectByType<BarCrowdController>();
                lamp ??= crowd.EntranceHinge.parent.GetComponentInChildren<CityServiceLantern>();
                Assert.That(lamp && lamp.isActiveAndEnabled, Is.True, frame);
                Transform room = lamp.transform.parent;
                if (capture) CaptureHall(room, frame);
                Assert.That(bartender && bartender.isActiveAndEnabled, Is.True, frame);
                guests ??= crowd.Patrons.ToArray();
                Assert.That(guests.Any(p => p.Anchor.Role == BarNpcRole.SeatedPatron), Is.True);
                CollectionAssert.AreEquivalent(guests, crowd.Patrons, frame);
                CheckActor(bartender.transform, bartender.Registry.Head);
                foreach (var guest in crowd.Patrons)
                {
                    CheckActor(guest.Registry.transform, guest.Registry.HeadAnchor);
                    if (guest.Drinking)
                    {
                        var drink = guest.Drinking;
                        Assert.That(Vector3.Distance(drink.BottleRestPoint, drink.BottleBasePosition),
                            Is.LessThan(1.5f), $"{frame} {guest.Anchor.Id} drink left the table");
                        Assert.That(drink.SurfaceRenderer.bounds.SqrDistance(drink.TableSupportPoint),
                            Is.LessThan(.1f), $"{frame} {guest.Anchor.Id} hand left the table");
                    }
                }

                void CheckActor(Transform actor, Transform head)
                {
                    Vector3 local = room.InverseTransformPoint(head.position);
                    bool visible = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Any(skin =>
                        skin.enabled && !skin.forceRenderingOff &&
                        skin.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly &&
                        (skin.bounds.center - head.position).sqrMagnitude < 1f);
                    Assert.That(visible && Mathf.Abs(local.x) < 6f && Mathf.Abs(local.z) < 4f &&
                        local.y > .7f && local.y < 2.2f, Is.True, $"{frame} {actor.name} head={local} visible={visible}");
                }
            }

            private static void CaptureHall(Transform room, string frame)
            {
                var camera = Camera.main;
                var pose = new Pose(camera.transform.position, camera.transform.rotation);
                float lens = camera.fieldOfView;
                try
                {
                    camera.transform.SetPositionAndRotation(room.TransformPoint(new Vector3(-1.4f, 1.73f, -1.93f)),
                        room.rotation * Quaternion.Euler(6f, -5f, 0f));
                    camera.fieldOfView = 79f;
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "BarPassageReview", frame + "-hall", 960, 540);
                }
                finally
                {
                    camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                    camera.fieldOfView = lens;
                }
            }
        }

        private static IEnumerator WatchBarDoor(bool entering, BarDoorCast cast, Action<float> recordGap, bool returning = false)
        {
            bool capture = Environment.GetEnvironmentVariable("BP_BAR_PASSAGE_FRAMES") == "1";
            if (capture) Assert.That(AudioListener.volume, Is.Zero);
            string side = returning ? "return" : entering ? "in" : "out";
            yield return WaitUntil(() => SceneTransitionService.IsTransitioning, "No grip at the bar door");
            var shot = UnityEngine.Object.FindAnyObjectByType<ApartmentPassage>();
            Assert.That(shot, Is.Not.Null);
            Assert.That(SceneTransitionService.RequestDoorLoad(SceneIds.City, DoorTransitionDirection.ExitBar), Is.False);
            int phase = 0;
            float gap = 0f;
            bool braced = false;
            float deadline = Time.realtimeSinceStartup + 120f;
            while (SceneTransitionService.IsTransitioning)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"Bar door phase {phase}");
                Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);
                if (shot && shot.Joined && shot.MovingLeaf && shot.ContactWeight > .99f)
                {
                    gap = Mathf.Max(gap, shot.GripError);
                    braced |= shot.Braced;
                    bool sample = phase switch
                    {
                        0 => shot.Swing < .05f,
                        1 => shot.Swing >= .52f,
                        2 => shot.Through >= .79f,
                        3 => shot.Closing && shot.Swing <= .55f,
                        4 => shot.Closing && shot.Swing == 0f,
                        _ => false
                    };
                    if (sample)
                    {
                        Assert.That(shot.MovingLeaf.gameObject.activeInHierarchy, Is.True);
                        Assert.That(Camera.main && Camera.main.enabled, Is.True);
                        if (capture)
                        {
                            shot.RefreshHandContact();
                            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BarPassageReview",
                                $"{side}-{phase}", 800, 450);
                        }
                        cast.Check($"{side}-{phase}", capture && phase == 1);
                        ++phase;
                    }
                }
                yield return null;
            }
            Debug.Log($"Bar passage entering={entering} gap={gap:F4} braced={braced} phase={phase}");
            Assert.That(phase, Is.EqualTo(5));
            Assert.That(braced, Is.True);
            recordGap(gap);
        }

        private static IEnumerator VisitBar()
        {
            BarTestTime.StartFullAttendance(CityBar.DefaultHomeBarId);
            CityGameRoot firstCity = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => firstCity = root);
            yield return WaitUntil(
                () => firstCity.IsInitialized,
                "Initial city did not finish initialization.");
            Assert.That(firstCity.Music, Is.Not.Null);
            Assert.That(firstCity.LocationMusic, Is.Not.Null);
            Assert.That(firstCity.LocationMusic.IsInitialized, Is.True);
            Assert.That(
                firstCity.LocationMusic.ActiveLocationId,
                Is.EqualTo(CityLocationMusicDirector.DefaultLocationId),
                "The hero spawns on the street, not on a place theme.");
            Assert.That(
                firstCity.LocationMusic.ActiveTheme,
                Is.SameAs(firstCity.Music));
            yield return WaitUntil(
                () => firstCity.Music.PlaybackState !=
                      SceneMusicPlaybackState.Loading,
                "City music did not finish loading.");
            firstCity.Music.AdvanceFade(MusicMix.FadeInSeconds);
            CityMusicPlayer outgoingCityMusic = firstCity.Music;

            BarEntrance entrance = firstCity.World.Bars[0];
            string expectedBarId = entrance.BarId;
            BuildingLot barLot = firstCity.Layout.BuildingLots.Single(lot => lot.IsBar && lot.BarId == expectedBarId);
            Assert.That(Vector3.Distance(barLot.DoorPosition, entrance.InteractionPosition),
                Is.LessThan(1.5f), "The entry interaction belongs to the bar's facade.");
            Vector3 expectedReturn = entrance.ReturnPosition;
            int expectedSeed = firstCity.Layout.Seed;
            const int expectedIntoxication = 37;
            const int expectedDrinkCount = 2;
            const DrinkId expectedLastDrink = DrinkId.RedWine;
            RoadEdge[] expectedRoads = new RoadEdge[firstCity.Layout.RoadEdges.Count];
            for (int i = 0; i < expectedRoads.Length; i++)
            {
                expectedRoads[i] = firstCity.Layout.RoadEdges[i];
            }

            GameSessionState.UpdateDrinkingProgress(
                expectedIntoxication,
                expectedLastDrink,
                expectedDrinkCount);
            PlacePlayerAtDoor(firstCity.Player, entrance);
            entrance.Interact(firstCity.Player.Interactor);
            Assert.That(SceneTransitionService.IsTransitioning, Is.False);
            Assert.That(
                firstCity.Player.GameObject.GetComponent<
                    PlayerDoorActionController>().IsPlaying,
                Is.True);
            float entryGap = 0f, exitGap = 0f;
            var cast = new BarDoorCast();
            yield return WatchBarDoor(true, cast, value => entryGap = value);
            Assert.That(firstCity.IsDormant, Is.True);
            Assert.That(outgoingCityMusic.IsSceneExitFadeRequested, Is.True);

            BarInteriorRoot interior = null;
            yield return WaitForLoadedRoot<BarInteriorRoot>(
                SceneIds.BarInterior,
                InteriorRootName,
                root => interior = root);
            yield return WaitUntil(
                () => interior.IsInitialized && !SceneTransitionService.IsTransitioning,
                "Bar transition did not settle.");
            Assert.That(interior.ArrivalPresentation, Is.Null);
            Assert.That(interior.Player.Interactor.InputEnabled && interior.Player.Motor.InputEnabled, Is.True);
            Assert.That(interior.Crowd.EntranceHinge.Find("Entrance Door Collision").gameObject.activeInHierarchy, Is.True);
            yield return WaitUntil(() => !outgoingCityMusic.IsDetachedForSceneExit,
                "City theme did not return to the parked city.");
            Assert.That(interior.Music, Is.Not.Null);
            yield return WaitUntil(() => interior.Music.ActiveClip, "Bar theme did not load.");
            Assert.That(
                interior.Music.ActiveClip.name,
                Is.EqualTo(BarMusicPlayer.TrackName));
            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo(expectedBarId));

            cast.Check("inside", Environment.GetEnvironmentVariable("BP_BAR_PASSAGE_FRAMES") == "1");
            Vector3 speaker = interior.Music.transform.localPosition;
            BarExit exit = interior.GetComponentInChildren<BarExit>(true);
            Assert.That(exit, Is.Not.Null);
            PlacePlayerAtDoor(interior.Player, exit);
            exit.Interact(interior.Player.Interactor);

            yield return WatchBarDoor(false, cast, value => exitGap = value);

            CityGameRoot returnedCity = null;
            yield return WaitForLoadedRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => returnedCity = root);
            yield return WaitUntil(
                () => returnedCity.IsInitialized && !SceneTransitionService.IsTransitioning,
                "Return transition did not settle.");

            Assert.That(returnedCity.Music, Is.Not.Null);
            yield return WaitUntil(() => returnedCity.Music.ActiveClip, "City theme did not resume.");
            Assert.That(
                returnedCity.Music.ActiveClip.name,
                Is.EqualTo(CityMusicPlayer.TrackName));
            Assert.That(returnedCity, Is.SameAs(firstCity));
            Assert.That(returnedCity.Player.Interactor.InputEnabled && returnedCity.Player.Motor.InputEnabled, Is.True);
            Assert.That(returnedCity.Player.GameObject.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(interior.gameObject.activeInHierarchy, Is.False);
            Assert.That(interior.Music.IsDetachedForSceneExit, Is.False);
            Assert.That(interior.Music.transform.localPosition, Is.EqualTo(speaker));
            Assert.That(interior.Music.Source.spatialBlend, Is.EqualTo(BarMusicPlayer.SpatialBlend));
            Assert.That(entrance.transform.parent.Find("Bar Door Furniture"), Is.Not.Null);
            Assert.That(returnedCity.Layout.Seed, Is.EqualTo(expectedSeed));
            CollectionAssert.AreEqual(expectedRoads, returnedCity.Layout.RoadEdges);
            Assert.That(
                returnedCity.World.TryGetBar(expectedBarId, out BarEntrance returnedBar),
                Is.True);
            Assert.That(returnedBar.ReturnPosition, Is.EqualTo(expectedReturn));

            Vector2 actualPosition = new Vector2(
                returnedCity.Player.GameObject.transform.position.x,
                returnedCity.Player.GameObject.transform.position.z);
            Vector2 expectedPosition = new Vector2(expectedReturn.x, expectedReturn.z);
            Assert.That(Vector2.Distance(actualPosition, expectedPosition), Is.LessThan(0.05f));
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            // Sobering up during a scene load is CORRECT behaviour, not
            // a lost value: at this level the session gives back a point
            // every few seconds and a round trip through two scenes takes
            // longer than that in batch mode. What must survive the trip
            // is the level itself - it must not reset, and it must not
            // climb - so that is what is asserted, with room for the
            // recovery the clock is entitled to.
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.InRange(expectedIntoxication - 3, expectedIntoxication));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(expectedLastDrink));
            Assert.That(
                GameSessionState.DrinksConsumed,
                Is.EqualTo(expectedDrinkCount));
            Assert.That(Mathf.Max(entryGap, exitGap), Is.LessThan(.025f), "Bar door grip missed");

            // Reuse the parked visit. Its cast must be visible before the
            // interior controller wakes, including when the door opens again.
            PlacePlayerAtDoor(returnedCity.Player, returnedBar);
            returnedBar.Interact(returnedCity.Player.Interactor);
            yield return WatchBarDoor(true, cast, gap => Assert.That(gap, Is.LessThan(.025f)), returning: true);
            Assert.That(interior.isActiveAndEnabled, Is.True);
            cast.Check("returned", Environment.GetEnvironmentVariable("BP_BAR_PASSAGE_FRAMES") == "1");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator EnterAndExitHome_UsesStairwellAndReturnsToSameCity()
        {
            CityGameRoot firstCity = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => firstCity = root);
            yield return WaitUntil(
                () => firstCity.IsInitialized,
                "Initial city did not finish initialization.");

            HomeEntrance entrance = firstCity.World.PlayerHome;
            Assert.That(entrance, Is.Not.Null);
            Assert.That(firstCity.Layout.HasSummitHome, Is.True);
            var homeShell = (firstCity.World.RidgeRoot ?? firstCity.World.Root).GetComponentsInChildren<PlayerHomeExteriorAssetRegistry>(true).Single();
            Assert.That(HasPlayerHomeExteriorPart(homeShell, "Player Home Entrance Door"), Is.True);
            Assert.That(Vector3.Distance(firstCity.Layout.PlayerHome.DoorPosition, entrance.InteractionPosition),
                Is.LessThan(1.5f), "The entry interaction belongs to the summit facade.");
            Vector3 expectedReturn = entrance.ReturnPosition;
            int expectedSeed = firstCity.Layout.Seed;
            RoadEdge[] expectedRoads =
                new RoadEdge[firstCity.Layout.RoadEdges.Count];
            for (int index = 0;
                 index < expectedRoads.Length;
                 index++)
            {
                expectedRoads[index] =
                    firstCity.Layout.RoadEdges[index];
            }

            yield return CollectHomeMail(firstCity, entrance);

            GameSessionState.UpdateDrinkingProgress(
                37,
                DrinkId.RedWine,
                2);
            firstCity.Player.Motor.Teleport(expectedReturn);
            yield return WalkSummitWaypoints(firstCity, new[] { entrance.GetComponent<PlayerDoorActionTarget>().Plan.EntryRootPosition });
            firstCity.Player.Motor.transform.rotation = entrance.GetComponent<PlayerDoorActionTarget>().Plan.EntryRotation;
            Physics.SyncTransforms();
            Assert.That(entrance.CanInteract(firstCity.Player.Interactor), Is.True);
            entrance.Interact(firstCity.Player.Interactor);

            Assert.That(SceneTransitionService.IsTransitioning, Is.True);
            yield return WaitUntil(() => !SceneTransitionService.IsTransitioning, "Street passage did not finish.");
            Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);

            StairwellInteriorRoot enteringStairwell = null;
            yield return WaitForLoadedRoot<StairwellInteriorRoot>(
                SceneIds.StairwellInterior,
                StairwellRootName,
                root => enteringStairwell = root);
            yield return WaitUntil(
                () =>
                    enteringStairwell.IsInitialized &&
                    !SceneTransitionService.IsTransitioning,
                "Street-to-stairwell transition did not settle.");

            Assert.That(
                enteringStairwell.Arrival,
                Is.EqualTo(StairwellArrivalKind.StreetDoor));
            Assert.That(enteringStairwell.World, Is.Not.Null);
            Assert.That(
                enteringStairwell.World.UpperBlocker,
                Is.Not.Null);
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));

            PlacePlayerAtDoor(
                enteringStairwell.Player,
                enteringStairwell.ApartmentEntrance);
            enteringStairwell.ApartmentEntrance.Interact(
                enteringStairwell.Player.Interactor);

            Assert.That(SceneTransitionService.IsTransitioning, Is.True);
            yield return WaitUntil(() => !SceneTransitionService.IsTransitioning, "Apartment entry did not finish.");
            Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);

            HomeInteriorRoot home = null;
            yield return WaitForLoadedRoot<HomeInteriorRoot>(
                SceneIds.HomeInterior,
                HomeRootName,
                root => home = root);
            yield return WaitUntil(
                () =>
                    home.IsInitialized &&
                    !SceneTransitionService.IsTransitioning,
                "Home transition did not settle.");

            Assert.That(home.ExteriorContext.HomeBusNumber, Is.EqualTo(3));
            Assert.That(home.ExteriorContext.PlayerHome.Cell, Is.EqualTo(home.ExteriorContext.Layout.SummitHome.Lot.Cell));
            Assert.That(home.ExteriorView.Find("Summit street from home/Shared residential hillside"), Is.Not.Null);
            Assert.That(home.Room, Is.Not.Null);
            Assert.That(home.Player.GameObject, Is.Not.Null);
            Assert.That(home.Exit, Is.Not.Null);
            Assert.That(home.Layout.Furniture.Select(f => f.Kind), Is.EquivalentTo(HomeInteriorLayoutPlanner.Generate().Furniture.Select(f => f.Kind)));
            Assert.That(
                home.Layout.TryGetFurniture(
                    HomeFurnitureKind.Toilet,
                    out _),
                Is.True);
            Assert.That(
                home.Layout.TryGetFurniture(
                    HomeFurnitureKind.Shower,
                    out _),
                Is.True);
            Assert.That(
                home.Layout.TryGetFurniture(
                    HomeFurnitureKind.Sink,
                    out _),
                Is.True);
            Assert.That(home.Ambience, Is.Not.Null);
            Assert.That(home.Ambience.Source.loop, Is.True);
            Assert.That(home.Music, Is.Not.Null);
            Assert.That(
                HomeMusicPlayer.ResourcePath,
                Is.EqualTo("Audio/HomeMusic/home_theme"));
            Assert.That(
                home.Music.transform.IsChildOf(home.transform),
                Is.True);
            Assert.That(home.Soundscape, Is.Not.Null);
            Assert.That(home.Soundscape.IsInitialized, Is.True);
            Assert.That(home.AlarmClock, Is.Not.Null);
            Assert.That(home.AlarmClock.IsInitialized, Is.True);
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            // One base ambience source, one background-music source, one
            // smoking-music source, the soundscape's own, the alarm's own
            // and the weather behind the window - each asked of its owner,
            // so a fixture gaining an on-demand voice moves no total.
            HomeAudioSourceContract.AssertSourcesAreDeclaredOrOnDemand(
                home);
            Assert.That(
                home.Atmosphere,
                Is.Not.Null);
            Assert.That(
                home.Atmosphere.IsInitialized,
                Is.True);
            Assert.That(
                home.Atmosphere.PracticalLights,
                Has.Count.EqualTo(HomeInteriorAtmosphere.MaximumPracticalLights));
            Assert.That(
                home.FixedCamera,
                Is.Not.Null);
            Assert.That(
                home.FixedCamera.ActiveShotKind,
                Is.EqualTo(HomeCameraShotKind.MainRoom));
            Assert.That(
                home.CameraFollow.FixedPoseActive,
                Is.True);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<Camera>(
                    FindObjectsInactive.Exclude),
                Has.Length.EqualTo(1));
            Assert.That(
                UnityEngine.Object.FindObjectsByType<AudioListener>(
                    FindObjectsInactive.Exclude),
                Has.Length.EqualTo(1));
            Assert.That(
                UnityEngine.Object.FindObjectsByType<
                    BarInteriorRoot>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<
                    CityMusicPlayer>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(GameSessionState.ActiveBarId, Is.Empty);
            // Sobering up during a scene load is CORRECT behaviour, not
            // a lost value: at this level the session gives back a point
            // every few seconds and a round trip through two scenes takes
            // longer than that in batch mode. What must survive the trip
            // is the level itself - it must not reset, and it must not
            // climb - so that is what is asserted, with room for the
            // recovery the clock is entitled to.
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.InRange(34, 37));

            PlacePlayerAtDoor(home.Player, home.Exit);
            home.Exit.Interact(home.Player.Interactor);

            Assert.That(SceneTransitionService.IsTransitioning, Is.True);
            yield return WaitUntil(() => !SceneTransitionService.IsTransitioning,
                "Apartment passage did not complete.");
            Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));

            StairwellInteriorRoot exitingStairwell = null;
            yield return WaitForLoadedRoot<StairwellInteriorRoot>(
                SceneIds.StairwellInterior,
                StairwellRootName,
                root => exitingStairwell = root);
            yield return WaitUntil(
                () =>
                    exitingStairwell.IsInitialized &&
                    !SceneTransitionService.IsTransitioning,
                "Apartment-to-stairwell transition did not settle.");
            Assert.That(
                exitingStairwell.Arrival,
                Is.EqualTo(StairwellArrivalKind.ApartmentDoor));
            Vector3 arrived = exitingStairwell.Player.GameObject
                .transform.position;
            Vector3 apartmentSpawn =
                exitingStairwell.Layout.PassageExit;
            Assert.That(
                Vector2.Distance(
                    new Vector2(arrived.x, arrived.z),
                    new Vector2(apartmentSpawn.x, apartmentSpawn.z)),
                Is.LessThan(0.05f));
            Assert.That(
                arrived.y,
                Is.InRange(
                    exitingStairwell.Layout.ApartmentElevation +
                    PlayerFactory.GroundedRootOffset - 0.01f,
                    apartmentSpawn.y + 0.01f));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));

            PlacePlayerAtDoor(
                exitingStairwell.Player,
                exitingStairwell.StreetExit);
            exitingStairwell.StreetExit.Interact(
                exitingStairwell.Player.Interactor);

            Assert.That(SceneTransitionService.IsTransitioning, Is.True);
            yield return WaitUntil(() => !SceneTransitionService.IsTransitioning, "Street passage did not finish.");
            Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);

            CityGameRoot returnedCity = null;
            yield return WaitForLoadedRoot<CityGameRoot>(
                SceneIds.City,
                CityRootName,
                root => returnedCity = root);
            yield return WaitUntil(
                () =>
                    returnedCity.IsInitialized &&
                    !SceneTransitionService.IsTransitioning,
                "Home return transition did not settle.");

            Assert.That(HomeMailbox.HasMail, Is.False);
            Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.HomeBills), Is.EqualTo(1));
            var emptyMailbox = returnedCity.World.PlayerHome.transform.parent.GetComponentInChildren<HomeMailbox>();
            Assert.That(emptyMailbox.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(2));

            Assert.That(
                returnedCity.Layout.Seed,
                Is.EqualTo(expectedSeed));
            CollectionAssert.AreEqual(
                expectedRoads,
                returnedCity.Layout.RoadEdges);
            Vector3 actualPosition =
                returnedCity.Player.GameObject.transform.position;
            Assert.That(
                Vector2.Distance(
                    new Vector2(
                        actualPosition.x,
                        actualPosition.z),
                    new Vector2(
                        expectedReturn.x,
                        expectedReturn.z)),
                Is.LessThan(0.05f));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));
            // Sobering up during a scene load is CORRECT behaviour, not
            // a lost value: at this level the session gives back a point
            // every few seconds and a round trip through two scenes takes
            // longer than that in batch mode. What must survive the trip
            // is the level itself - it must not reset, and it must not
            // climb - so that is what is asserted, with room for the
            // recovery the clock is entitled to.
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.InRange(34, 37));
            Assert.That(actualPosition.y, Is.EqualTo(expectedReturn.y).Within(.16f));
            yield return WalkSummitWaypoints(returnedCity, SummitHomeStopWaypoints(returnedCity));
            PlayerCameraFollow returnedFollow =
                Camera.main.GetComponent<PlayerCameraFollow>();
            Assert.That(returnedFollow, Is.Not.Null);
            Assert.That(
                returnedFollow.FixedPoseActive,
                Is.False);
        }

        private static IEnumerator CollectHomeMail(CityGameRoot city, HomeEntrance entrance)
        {
            var interactor = city.Player.Interactor;
            var screen = WorldItemFoundScreen.For(interactor);
            var mailbox = entrance.transform.parent.GetComponentInChildren<HomeMailbox>();
            Assert.That(mailbox, Is.Not.Null);
            var lid = mailbox.GetComponentsInChildren<Transform>().Single(part => part.name == "LidHinge");
            Quaternion closed = lid.localRotation;
            var envelope = mailbox.GetComponentsInChildren<MeshRenderer>().Single(part => part.name == "FoldedBills");
            Bounds envelopeBounds = envelope.bounds;
            Assert.That(envelopeBounds.size.x + envelopeBounds.size.z, Is.InRange(.29f, .40f));
            var cabinet = mailbox.GetComponentsInChildren<MeshRenderer>().Single(part => part.name == "Cabinet");
            Assert.That(cabinet.bounds.size.y, Is.EqualTo(1.184f).Within(.005f));

            var input = new InputTestFixture();
            input.Setup();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            bool focused = GameCursor.ApplicationFocused;
            bool capture = Environment.GetEnvironmentVariable("BP_CAPTURE_HOME_MAILBOX") == "1";
            var follow = city.Camera.GetComponent<PlayerCameraFollow>();
            GameCursor.SetApplicationFocused(true);
            try
            {
                var door = entrance.GetComponent<PlayerDoorActionTarget>().Plan;
                city.Player.Motor.Teleport(door.EntryRootPosition);
                interactor.transform.rotation = door.EntryRotation;
                Physics.SyncTransforms();
                yield return WaitUntil(() => ReferenceEquals(interactor.ActiveInteractable, entrance),
                    "The street door was not selectable before collection.");
                yield return Tap(keyboard.eKey);
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                Assert.That(interactor.PromptView.GetBottomPromptKeyAt(Time.unscaledTime),
                    Is.EqualTo("interaction.home_mailbox.reminder"));

                Vector3 front = mailbox.transform.TransformPoint(0f, 1.4f, .56f);
                Assert.That(Physics.Raycast(front, Vector3.down, out RaycastHit ground, 2f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
                city.Player.Motor.Teleport(ground.point + Vector3.up * PlayerFactory.GroundedRootOffset);
                interactor.transform.rotation = Quaternion.LookRotation(-mailbox.transform.forward);
                Physics.SyncTransforms();
                yield return WaitUntil(() => ReferenceEquals(interactor.ActiveInteractable, mailbox) &&
                    !interactor.PromptView.IsFeedbackVisible, "The mailbox was not selectable from the walk.");

                if (capture) FrameMailbox("01-mail-waiting");
                yield return Tap(keyboard.eKey);
                yield return WaitUntil(() => screen.IsShowing, "The mailbox did not open the item screen.");
                Assert.That(Quaternion.Angle(closed, lid.localRotation), Is.EqualTo(99f).Within(1f));
                Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.HomeBills), Is.Zero);
                Assert.That(screen.DescriptionLabel, Does.Contain("Квартплата — $320").And
                    .Contain("Отопление — $146").And.Contain("Электричество — $82").And.Contain("Итого к оплате — $548"));
                if (capture) yield return CaptureGameView("02-bills-pickup");
                yield return Tap(keyboard.escapeKey);
                yield return WaitUntil(() => !screen.IsPresenting && interactor.InputEnabled, "Cancellation did not close the lid.");
                Assert.That(HomeMailbox.HasMail, Is.True);
                Assert.That(envelope.gameObject.activeInHierarchy, Is.True);
                Assert.That(Quaternion.Angle(closed, lid.localRotation), Is.LessThan(.1f));

                yield return Tap(keyboard.eKey);
                yield return WaitUntil(() => screen.IsShowing, "The envelope was not offered again.");
                yield return Tap(keyboard.eKey);
                yield return WaitUntil(() => !screen.IsPresenting && interactor.InputEnabled, "Taking the bills did not restore input.");
                Assert.That(HomeMailbox.HasMail, Is.False);
                Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.HomeBills), Is.EqualTo(1));
                Assert.That(envelope.gameObject.activeInHierarchy, Is.False);
                Assert.That(mailbox.CanInteract(interactor), Is.False);
                if (capture) FrameMailbox("03-empty");
                Assert.That(city.Inventory.Open(), Is.True);
                int index = Array.FindIndex(GameSessionState.InventoryItems.ToArray(),
                    stack => stack.ItemId == InventoryItemId.HomeBills);
                Assert.That(index, Is.GreaterThan(0));
                Assert.That(HomeBills.TotalLabel, Is.EqualTo("$548"));
                city.Inventory.SelectItem(index - 1);
                if (capture) yield return CaptureGameView("04-inventory");
                Assert.That(city.Inventory.SelectItem(index), Is.True);
                Assert.That(city.Inventory.ExamineSelected(), Is.True);
                if (capture) yield return CaptureGameView("05-bills-detail");
                Assert.That(city.Inventory.Close(), Is.True);
            }
            finally
            {
                GameCursor.SetApplicationFocused(focused);
                InputSystem.RemoveDevice(keyboard);
                input.TearDown();
            }

            IEnumerator Tap(KeyControl key)
            {
                input.Press(key, queueEventOnly: true);
                yield return null;
                input.Release(key, queueEventOnly: true);
                yield return null;
            }

            void FrameMailbox(string title)
            {
                Vector3 eye = mailbox.transform.TransformPoint(1.05f, 1.57f, 1.52f);
                Vector3 look = mailbox.transform.TransformPoint(0f, .91f, .06f);
                follow.SetFixedPose(eye, Quaternion.LookRotation(look - eye), 49f);
                try
                {
                    AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "HomeMailbox", title);
                }
                finally
                {
                    follow.ClearFixedPose();
                }
            }

            IEnumerator CaptureGameView(string title)
            {
                yield return new WaitForEndOfFrame();
                string folder = Path.Combine(Directory.GetCurrentDirectory(), "Captures", "HomeMailbox");
                Directory.CreateDirectory(folder);
                Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    File.WriteAllBytes(Path.Combine(folder, title + ".png"), frame.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.Destroy(frame);
                }
            }
        }

        [UnityTest]
        public IEnumerator SummitHome_BalconyAndApartmentDoorLookDownIntoTheCity()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
            GameSessionState.EnterHome();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            HomeInteriorRoot home = null;
            yield return LoadSceneAndWaitForRoot<HomeInteriorRoot>(SceneIds.HomeInterior, HomeRootName, root => home = root);
            yield return WaitUntil(() => home.IsInitialized, "Summit apartment did not finish loading.");
            Assert.That(home.ExteriorContext.Layout.HasSummitHome, Is.True);
            var room = home.Room;
            var balcony = home.BalconyLayout;
            Camera camera = Camera.main;
            var actor = home.Player.GameObject.transform;
            CityFogField fog = home.ExteriorAtmosphere.FogField;
            var viewRange = camera.GetComponent<CityStreetViewRange>();
            Assert.That(viewRange, Is.Not.Null);
            Assert.That(viewRange.enabled, Is.False);
            float roomFarPlane = camera.farClipPlane;
            var feet = new Vector3(balcony.BalconyBounds.xMax - .65f, PlayerFactory.GroundedRootOffset, balcony.DoorCenter.z);
            Vector3 insideDoor = new Vector3(balcony.DoorCenter.x - 1.1f, feet.y, feet.z);
            Assert.That(home.BalconyDoor.TrySetOpenFraction(1f), Is.True);
            home.Player.Motor.Teleport(room.TransformPoint(insideDoor));
            Physics.SyncTransforms();
            yield return CrossDoor(feet);
            yield return WaitUntil(() => home.ExteriorAtmosphere.IsBalconyVisibilityActive, "Balcony city visibility never activated.");
            for (int frame = 0; frame < 8; frame++) yield return null;
            Assert.That(viewRange.isActiveAndEnabled, Is.True);
            Assert.That(camera.farClipPlane, Is.EqualTo(RuntimeSceneSetup.CityFarClipPlane));
            Assert.That(RenderSettings.fogMode, Is.EqualTo(FogMode.ExponentialSquared));
            Assert.That(RenderSettings.fogDensity, Is.EqualTo(RuntimeSceneSetup.CityFogDensity));
            Assert.That(fog.LayerOpacityMultiplier, Is.EqualTo(RuntimeSceneSetup.CityFogLayerOpacity));
            Assert.That(fog.Player, Is.SameAs(actor));
            Assert.That(fog.FogRenderer.sharedMaterial, Is.SameAs(CityNightResources.StreetFogMaterial));
            Assert.That(fog.FogRenderer.renderMode, Is.EqualTo(ParticleSystemRenderMode.Mesh));
            Assert.That(fog.Particles.particleCount, Is.Positive);
            var chosen = new Pose(camera.transform.position, camera.transform.rotation);
            Assert.That(Vector3.Distance(chosen.position, room.TransformPoint(new Vector3(5.49f, 2.72f, 2.37f))), Is.LessThan(.005f));
            Assert.That(camera.fieldOfView, Is.EqualTo(62f).Within(.01f));
            Assert.That(Quaternion.Angle(chosen.rotation, room.rotation * Quaternion.Euler(25f, 139f, 0f)), Is.LessThan(.04f));
            Debug.Log($"Home balcony framing: position {chosen.position:F4}, rotation {chosen.rotation.eulerAngles:F6}, FOV {camera.fieldOfView:F2}.");
            var outward = room.TransformDirection(Vector3.right);
            Assert.That(RenderSettings.fog && camera.GetUniversalAdditionalCameraData().renderPostProcessing, Is.True);
            Assert.That(Vector3.Dot(camera.transform.forward, outward), Is.GreaterThan(.58f));
            var bridge = CityHillsideQuarterPlan.ForLayout(home.ExteriorContext.Layout).Bridges[1];
            foreach (Vector3 landmark in new[] { bridge.DeckCenterWorld, home.ExteriorContext.Layout.Park.Center })
            {
                Vector3 landmarkLocal = PlayerHomeBalconyGeometry.ToHomeLocal(home.ExteriorContext.PlayerHome, landmark);
                Vector3 screen = camera.WorldToViewportPoint(room.TransformPoint(landmarkLocal));
                Assert.That(screen.z, Is.Positive);
                Assert.That(screen.x, Is.InRange(.03f, .97f), "Landmark outside summit field of view at " + landmark);
                Assert.That(screen.y, Is.InRange(.03f, .97f));
            }
            Assert.That(home.ExteriorView.Find("Summit street from home/Upper ravine bridge"), Is.Not.Null);
            Transform retainedSites = home.ExteriorView.Find("Summit street from home/Residential terrace edges");
            Assert.That(retainedSites, Is.Not.Null);
            var homeDoor = home.ExteriorContext.PlayerHome.DoorPosition;
            const float radius = HomeExteriorContextPlanner.ViewRadius;
            var window = new Rect(homeDoor.x - radius, homeDoor.z - radius, radius * 2f, radius * 2f);
            CityLayout layout = home.ExteriorContext.Layout;
            RidgeParkingPlan parking = RidgeParkingPlan.ForLayout(layout);
            var expectedTrees = CityHillsideSiteDetails.ForLayout(layout)
                .Where(s => s.Part == CityHillsideSiteDetails.Kind.YardTree && window.Overlaps(s.Bounds) &&
                    (parking == null || !parking.Clears(s))).Select(s => s.Origin).ToArray();
            Assert.That(expectedTrees, Is.Not.Empty, "The balcony must retain the near yard trees.");
            var actualTrees = retainedSites.Cast<Transform>().Where(t => t.name == "RidgeYardTree").ToArray();
            Assert.That(actualTrees.Select(t => t.localPosition), Is.EquivalentTo(expectedTrees));
            Assert.That(actualTrees.Any(t => t.GetComponentsInChildren<Collider>(true).Any(c => c.enabled)), Is.False);
            if (Environment.GetEnvironmentVariable("BAR_PROMENADE_SUMMIT_HOME") == "1")
            {
                AreaCaptureFixture.CaptureCurrentCamera(camera, "SummitHome", "01-gameplay-balcony");
                Pose saved = new Pose(camera.transform.position, camera.transform.rotation);
                try
                {
                    // Stand just ahead of the hero's face at playable standing height, beside the rail.
                    Vector3 eye = feet + new Vector3(.24f, 1.59f, 0f);
                    camera.transform.SetPositionAndRotation(room.TransformPoint(eye), saved.rotation);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "SummitHome", "02-standing-balcony");
                    var inside = new Vector3(balcony.DoorCenter.x - .88f, 1.58f, balcony.DoorCenter.z + .12f);
                    camera.transform.SetPositionAndRotation(room.TransformPoint(inside),
                        saved.rotation);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "SummitHome", "03-apartment-door");
                }
                finally { camera.transform.SetPositionAndRotation(saved.position, saved.rotation); }
            }
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable("BARGAME_EXPORT_UPPER_MAP") == "1")
                Type.GetType("BarPromenade.Editor.CityMapArtReferenceExport, BarPromenade.Editor", true)
                    .GetMethod("ExportCurrent", Type.EmptyTypes).Invoke(null, null);
#endif
            Color daylightFog = RenderSettings.fogColor;
            GameSessionState.AdvanceGameTime((float)(720f / GameTimeState.GameMinutesPerRealSecond));
            home.DayNight.RefreshImmediate();
            Assert.That(RenderSettings.fogColor.grayscale, Is.LessThan(daylightFog.grayscale));
            Assert.That(camera.backgroundColor, Is.EqualTo(RenderSettings.fogColor));
            if (Environment.GetEnvironmentVariable("BAR_PROMENADE_SUMMIT_HOME") == "1")
                AreaCaptureFixture.CaptureCurrentCamera(camera, "SummitHome", "04-night-balcony");
            yield return CrossDoor(insideDoor);
            yield return WaitUntil(() => home.FixedCamera.ActiveShotKind != HomeCameraShotKind.Balcony, "Returning indoors kept the balcony camera.");
            yield return WaitUntil(() => !home.ExteriorAtmosphere.IsBalconyVisibilityActive, "Balcony fog remained active indoors.");
            Assert.That(viewRange.enabled || RenderSettings.fog, Is.False);
            Assert.That(fog.Particles.particleCount, Is.Zero);
            Assert.That(camera.farClipPlane, Is.EqualTo(roomFarPlane));
            yield return CrossDoor(feet);
            yield return WaitUntil(() => home.FixedCamera.ActiveShotKind == HomeCameraShotKind.Balcony, "Second entry did not select the balcony frame.");
            yield return WaitUntil(() => viewRange.isActiveAndEnabled && fog.Particles.particleCount > 0,
                "Street fog did not return on the second visit.");
            Assert.That(Vector3.Distance(camera.transform.position, chosen.position), Is.LessThan(.005f));
            Assert.That(Quaternion.Angle(camera.transform.rotation, chosen.rotation), Is.LessThan(.05f));

            IEnumerator CrossDoor(Vector3 target)
            {
                for (int i = 0; i < 150; i++)
                {
                    if (home.Player.Motor.MoveTowardsApproachWaypoint(room.TransformPoint(target), .012f, .04f))
                    {
                        home.Player.Motor.CancelInteractionPoseMove();
                        yield break;
                    }
                    yield return null;
                }
                Assert.Fail($"Could not walk through the folding door from {actor.position} to {target}.");
            }
        }

        internal static List<Vector3> SummitHomeStopWaypoints(CityGameRoot city)
        {
            var hill = city.Layout.SummitHome;
            var graph = city.PedestrianPlan;
            var stops = city.BusPlans[2].Stops;
            var stop = stops.Single(s => s.TargetKind == CityBusStopTargetKind.PlayerHome);
            Assert.That(stop.SequenceIndex, Is.EqualTo(3));
            Assert.That(city.LineWaitPlans[2].TryGetWaitPoint(stop.SequenceIndex, out var wait), Is.True);
            Assert.That(CityBusStopWaitPlanner.TryFindNearestNode(graph, hill.StreetContactWorld, out var first), Is.True);
            var world = city.Pedestrians.Residents;
            var route = world.BuildRoute(first, wait.PedestrianNodeIndex);
            Assert.That(route.Nodes.Last(), Is.EqualTo(wait.PedestrianNodeIndex));
            Assert.That(route.Length, Is.InRange(5f, 120f), "The local stop must be reachable from the upper street.");
            var lift = Vector3.up * PlayerFactory.GroundedRootOffset;
            var points = new List<Vector3> { hill.StreetContactWorld + lift, graph.Nodes[first].Position + lift };
            for (float along = 1f; along < route.Length; along += 1f)
            {
                Assert.That(world.SampleRoute(route, along, null, false, default, out var sample), Is.True);
                points.Add(sample.Position + lift);
            }
            points.Add(graph.Nodes[wait.PedestrianNodeIndex].Position + lift);
            return points;
        }

        private static IEnumerator WalkSummitWaypoints(CityGameRoot city, IEnumerable<Vector3> points)
        {
            PlayerMotor motor = city.Player.Motor;
            var capsule = motor.GetComponent<CharacterController>();
            foreach (var point in points)
            {
                bool reached = false;
                for (int i = 0; i < 120 && !reached; i++)
                {
                    var before = motor.transform.position;
                    reached = motor.MoveTowardsApproachWaypoint(point, .04f, .05f);
                    Assert.That(Vector3.Distance(before, motor.transform.position), Is.LessThan(.35f));
                    yield return null;
                }
                if (!reached)
                {
                    Vector3 at = motor.transform.position;
                    Vector3 direction = Vector3.ProjectOnPlane(point - at, Vector3.up).normalized;
                    Vector3 center = at + capsule.center;
                    Vector3 extent = Vector3.up * (capsule.height * .5f - capsule.radius - .08f);
                    var obstacles = Physics.CapsuleCastAll(center - extent, center + extent, capsule.radius, direction,
                        1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    var constrained = city.World.WalkableArea.Constrain(at, at + direction * .15f, capsule.radius);
                    Assert.Fail($"Blocked at {at:F3} toward {point:F3}; allowed {constrained:F3}, " +
                        string.Join(", ", obstacles.Where(h => h.collider != capsule)
                            .Select(h => h.collider.name + " at " + h.collider.bounds.center.ToString("F2"))));
                }
                Assert.That(city.World.WalkableArea.Contains(motor.transform.position, capsule.radius), Is.True);
                Assert.That(motor.transform.position.y, Is.EqualTo(point.y).Within(.20f));
            }
            motor.CancelInteractionPoseMove();
        }

        private static void AssertMapPointsOfInterest(
            CityGameRoot cityRoot,
            CityMapController map)
        {
            var requiredKinds = new[]
            {
                CityMapPointOfInterestKind.OldTownWaterworksCourt,
                CityMapPointOfInterestKind.ResidentialDryingYard,
                CityMapPointOfInterestKind.IndustrialCannery,
                CityMapPointOfInterestKind.NightlifeLastRouteIsland,
                CityMapPointOfInterestKind.Fair,
                CityMapPointOfInterestKind.EasternPost,
                CityMapPointOfInterestKind.Docks,
                CityMapPointOfInterestKind.ArchShelter,
                CityMapPointOfInterestKind.Church
            };
            var actualKinds =
                new HashSet<CityMapPointOfInterestKind>();
            var stableIds = new HashSet<string>(StringComparer.Ordinal);
            var teleportGround =
                new CityMapCityTeleportGround(cityRoot.Layout);

            for (int index = 0;
                 index < map.PointsOfInterest.Count;
                 index++)
            {
                var pointOfInterest = map.PointsOfInterest[index];
                actualKinds.Add(pointOfInterest.Kind);
                Assert.That(
                    pointOfInterest.StableId,
                    Is.Not.Null.And.Not.Empty);
                Assert.That(
                    stableIds.Add(pointOfInterest.StableId),
                    Is.True,
                    $"Duplicate map POI id '{pointOfInterest.StableId}'.");
                string label = map.GetPointOfInterestLabel(index);
                Assert.That(label, Is.Not.Null.And.Not.Empty);
                Assert.That(
                    label,
                    Does.Not.StartWith("map.poi."),
                    $"POI '{pointOfInterest.Kind}' was not localized.");

                if (pointOfInterest.HasLotCell)
                {
                    Assert.That(
                        cityRoot.Layout.TryGetDistrictPointOfInterest(
                            pointOfInterest.LotCell,
                            out CityDistrictPointOfInterestDescriptor descriptor),
                        Is.True,
                        $"Map POI '{pointOfInterest.StableId}' is absent " +
                        "from the city layout.");
                    Assert.That(
                        descriptor.Id,
                        Is.EqualTo(pointOfInterest.StableId));
                    Assert.That(
                        CityMapPointOfInterest.FromDistrictKind(descriptor.Kind),
                        Is.EqualTo(pointOfInterest.Kind));
                    Assert.That(
                        descriptor.District,
                        Is.EqualTo(pointOfInterest.District));

                    BuildingLot lot = null;
                    for (int lotIndex = 0;
                         lotIndex < cityRoot.Layout.BuildingLots.Count;
                         lotIndex++)
                    {
                        BuildingLot candidate =
                            cityRoot.Layout.BuildingLots[lotIndex];
                        if (candidate.Cell == pointOfInterest.LotCell)
                        {
                            lot = candidate;
                            break;
                        }
                    }

                    Assert.That(
                        lot,
                        Is.Not.Null,
                        $"Map POI '{pointOfInterest.StableId}' has no lot.");
                    Assert.That(lot.District, Is.EqualTo(pointOfInterest.District));
                    Assert.That(lot.IsDistrictPointOfInterest, Is.True);
                    Assert.That(lot.HasBuilding, Is.False);
                    Assert.That(
                        Vector3.Distance(
                            pointOfInterest.WorldPosition,
                            lot.Center),
                        Is.LessThan(0.001f),
                        $"Map POI '{pointOfInterest.StableId}' must use its " +
                        "lot center.");
                }
                else
                {
                    // A named place has no lot to vouch for it; the teleport
                    // ground certifies its position instead, and must land the
                    // hero where the marker says rather than nudge him aside.
                    Assert.That(
                        teleportGround.TryClampArrival(
                            pointOfInterest.WorldPosition,
                            out Vector3 arrival),
                        Is.True,
                        $"Map POI '{pointOfInterest.StableId}' is not " +
                        "standable ground.");
                    Assert.That(
                        Vector2.Distance(
                            new Vector2(arrival.x, arrival.z),
                            new Vector2(
                                pointOfInterest.WorldPosition.x,
                                pointOfInterest.WorldPosition.z)),
                        Is.LessThanOrEqualTo(0.01f),
                        $"Map POI '{pointOfInterest.StableId}' must stand " +
                        "where its marker is.");
                }
            }

            Assert.That(actualKinds, Is.SupersetOf(requiredKinds));
        }

        private static IEnumerator LoadSceneAndWaitForRoot<T>(
            string sceneName,
            string exactRootName,
            Action<T> capture)
            where T : Component
        {
            Assert.That(
                Application.CanStreamedLevelBeLoaded(sceneName),
                Is.True,
                $"Scene '{sceneName}' must be enabled in Build Settings.");

            AsyncOperation operation = SceneManager.LoadSceneAsync(
                sceneName,
                LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null);

            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!operation.isDone && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                operation.isDone,
                Is.True,
                $"Timed out loading scene '{sceneName}'.");

            deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                Scene scene = SceneManager.GetActiveScene();
                T root = FindExactRoot<T>(scene, exactRootName);
                if (scene.name == sceneName && root != null)
                {
                    capture(root);
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(
                $"Scene '{sceneName}' did not create exact root '{exactRootName}'.");
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, string failureMessage)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!predicate() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(predicate(), Is.True, failureMessage);
        }

        private static IEnumerator WaitForLoadedRoot<T>(
            string sceneName,
            string exactRootName,
            Action<T> capture)
            where T : Component
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                Scene scene = SceneManager.GetActiveScene();
                T root = FindExactRoot<T>(scene, exactRootName);
                if (scene.name == sceneName && root != null)
                {
                    capture(root);
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(
                $"Transition did not create root '{exactRootName}' in '{sceneName}'.");
        }

        private static T FindExactRoot<T>(Scene scene, string exactRootName)
            where T : Component
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == exactRootName)
                {
                    return roots[index].GetComponent<T>();
                }
            }

            return null;
        }

        private static int CountExactRoots(string sceneName, string exactRootName)
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return 0;
            }

            int count = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == exactRootName)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool TryFindOpening(
            RoadFencePlan plan,
            string barId,
            out RoadFenceOpeningDescriptor opening)
        {
            for (int index = 0;
                 index < plan.EntranceOpenings.Count;
                 index++)
            {
                RoadFenceOpeningDescriptor candidate =
                    plan.EntranceOpenings[index];
                if (candidate.BarId == barId)
                {
                    opening = candidate;
                    return true;
                }
            }

            opening = default;
            return false;
        }

        private static void AssertPlayerCanLeaveRoadAndBuildingBlocks(
            CityGameRoot cityRoot,
            CharacterController controller)
        {
            Transform player = controller.transform;
            Vector3 originalPosition = player.position;
            bool controllerWasEnabled = controller.enabled;
            bool pedestriansWereActive =
                cityRoot.Pedestrians != null &&
                cityRoot.Pedestrians.gameObject.activeSelf;
            if (pedestriansWereActive)
            {
                cityRoot.Pedestrians.gameObject.SetActive(false);
            }

            bool crossedIntoClearYard = false;
            try
            {
                for (int lotIndex = 0;
                     lotIndex < cityRoot.Layout.BuildingLots.Count;
                     lotIndex++)
                {
                    BuildingLot lot =
                        cityRoot.Layout.BuildingLots[lotIndex];
                    if (!lot.HasBuilding ||
                        !lot.HasRoadFrontage ||
                        lot.IsBar ||
                        lot.IsPlayerHome ||
                        lot.IsSupermarket)
                    {
                        continue;
                    }

                    Vector3 frontage = new Vector3(
                        lot.FrontageDirection.x,
                        0f,
                        lot.FrontageDirection.y);
                    Vector3 clearYardPoint =
                        lot.DoorPosition +
                        frontage * (controller.radius + 0.20f);
                    Vector3 roadPoint = lot.ReturnPosition;
                    var roadXZ = new Vector2(roadPoint.x, roadPoint.z);
                    var yardXZ = new Vector2(clearYardPoint.x, clearYardPoint.z);
                    if (!CityStreetSupportPlan.ForLayout(cityRoot.Layout).TrySampleTop(roadXZ, out float roadTop, out _) ||
                        !CityTerrainSurfacePlan.TrySampleGroundTop(cityRoot.Layout, yardXZ, out float yardTop, out _))
                    {
                        continue;
                    }
                    roadPoint.y = roadTop + PlayerFactory.GroundedRootOffset;
                    clearYardPoint.y = yardTop + PlayerFactory.GroundedRootOffset;
                    for (int sample = 0; sample <= 10; sample++)
                    {
                        Vector3 point = Vector3.Lerp(
                            roadPoint,
                            clearYardPoint,
                            sample / 10f);
                        Assert.That(
                            cityRoot.World.WalkableArea.Contains(
                                point,
                                controller.radius),
                            Is.True,
                            $"Road-to-yard traversal is masked at " +
                            $"lot {lot.Cell}, sample {sample}.");
                    }

                    controller.enabled = false;
                    player.position = roadPoint;
                    controller.enabled = true;
                    Physics.SyncTransforms();
                    controller.Move(clearYardPoint - player.position);
                    Vector3 clearError = clearYardPoint - player.position;
                    clearError.y = 0f;
                    if (clearError.magnitude > 0.08f)
                    {
                        continue;
                    }

                    Transform building =
                        cityRoot.World.Root.transform.Find(
                            $"Building {lot.Cell.x}-{lot.Cell.y}");
                    Assert.That(building, Is.Not.Null);
                    Assert.That(building.GetComponentsInChildren<Collider>().Any(body =>
                        body.enabled && !body.isTrigger && body.name.StartsWith(
                            CityBuildingPrototypeWorldBuilder.LogicalCollisionObjectName, System.StringComparison.Ordinal)),
                        Is.True, "The imported lot must have active wall collision.");

                    Vector3 beforeBlockingMove = player.position;
                    Vector3 requestedMove =
                        lot.Center - beforeBlockingMove;
                    requestedMove.y = 0f;
                    CollisionFlags flags = controller.Move(requestedMove);
                    Vector3 actualMove = player.position - beforeBlockingMove;
                    actualMove.y = 0f;
                    float forwardProgress = Vector3.Dot(
                        actualMove,
                        requestedMove.normalized);
                    Assert.That(
                        (flags & CollisionFlags.Sides) != 0,
                        Is.True,
                        $"Building at {lot.Cell} did not report a side hit.");
                    Assert.That(
                        forwardProgress,
                        Is.LessThan(
                            requestedMove.magnitude -
                            controller.radius),
                        $"Building mass at {lot.Cell} did not block the " +
                        "player capsule.");
                    crossedIntoClearYard = true;
                    break;
                }

                Assert.That(
                    crossedIntoClearYard,
                    Is.True,
                    "No clear ordinary yard could be entered from a road.");
            }
            finally
            {
                controller.enabled = false;
                player.position = originalPosition;
                controller.enabled = controllerWasEnabled;
                Physics.SyncTransforms();
                if (pedestriansWereActive)
                {
                    cityRoot.Pedestrians.gameObject.SetActive(true);
                }
            }
        }

        private static bool TryFindParkGateOpening(
            RoadFencePlan plan,
            string gateId,
            out RoadFenceOpeningDescriptor opening)
        {
            for (int index = 0;
                 index < plan.ParkGateOpenings.Count;
                 index++)
            {
                RoadFenceOpeningDescriptor candidate =
                    plan.ParkGateOpenings[index];
                if (candidate.ParkGateId == gateId)
                {
                    opening = candidate;
                    return true;
                }
            }

            opening = default;
            return false;
        }

        [UnityTest, Timeout(240000)]
        [PrebuildSetup(typeof(StairwellAuthoredAssetsSetup))]
        public IEnumerator StreetPassage_ColdExitEntryAndResidentExit()
        {
            bool capture = Environment.GetEnvironmentVariable("BP_STREET_FRAMES") == "1";
            float savedDelta = Time.captureDeltaTime;
            try
            {
                if (capture) Assert.That(AudioListener.volume, Is.Zero);
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.EnterHome();
                GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.StreetDoor);
                yield return SceneManager.LoadSceneAsync(SceneIds.StairwellInterior);
                CityGameRoot city = null;
                float gripError = 0f, slide = 0f;
                for (int trip = 0; trip < 3; ++trip)
                {
                    bool entering = trip == 1;
                    var stairs = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                    var actor = entering ? city.Player : stairs.Player;
                    Component target = entering ? city.World.PlayerHome : stairs.StreetExit;
                    PlacePlayerAtDoor(actor, target);
                    (entering ? city.Camera.GetComponent<PlayerCameraFollow>() : stairs.CameraFollow).Snap();
                    yield return null;
                    if (entering)
                    {
                        ((IInteractable)target).Interact(actor.Interactor);
                        Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                        Assert.That(GameSessionState.TryCollectWorldItem(HomeMailbox.SourceId, InventoryItemId.HomeBills), Is.True);
                    }
                    double previous = Time.realtimeSinceStartupAsDouble;
                    double wait = 0, worst = 0, crossing = 0, worstMove = 0;
                    int frames = 0, waitFrames = 0;
                    float lastSun = RenderSettings.sun ? RenderSettings.sun.intensity : 0f;
                    Color lastFill = SceneAmbientLight.ReferenceColor;
                    float sunJump = 0, fillJump = 0;
                    bool beforeGrip = false;
                    ((IInteractable)target).Interact(actor.Interactor);
                    Assert.That(SceneTransitionService.IsTransitioning, Is.True, $"trip {trip}");
                    var shot = UnityEngine.Object.FindAnyObjectByType<ApartmentPassage>();
                    int phase = 0;
                    float deadline = Time.realtimeSinceStartup + 120f;
                    float gap = 0f;
                    var probe = shot.gameObject.AddComponent<ApartmentStrideProbe>();
                    probe.Shot = shot;
                    probe.WaitRig = actor.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
                    if (!entering)
                    {
                        probe.WaitCamera = stairs.CameraFollow.Camera.transform;
                        probe.ListenForLanding(stairs);
                    }
                    bool profile = false, returningToGrip = false, mixed = false, pauseCaptured = false;
                    bool beforePark = false, afterPark = false;
                    float previousShadow = 0f, shadowJump = 0f;
                    float lastEyeHeight = 0f;
                    bool matchedEye = false;
                    bool shadowSampled = false;
                    CityGameRoot streetWorld = null;
                    StairwellAmbiencePlayer landingBed = null;
                    while (SceneTransitionService.IsTransitioning)
                    {
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        double dt = (now - previous) * 1000d;
                        previous = now;
                        if (phase == 0) { wait += dt; worst = Math.Max(worst, dt); ++waitFrames; }
                        else { crossing += dt; worstMove = Math.Max(worstMove, dt); ++frames; }
                        float sun = RenderSettings.sun ? RenderSettings.sun.intensity : 0f;
                        Color fill = SceneAmbientLight.ReferenceColor;
                        float ds = Mathf.Abs(sun - lastSun), df = Mathf.Abs(fill.grayscale - lastFill.grayscale);
                        sunJump = Mathf.Max(sunJump, ds);
                        fillJump = Mathf.Max(fillJump, df);
                        lastSun = sun;
                        lastFill = fill;
                        if (!profile && shot && shot.Listening && shot.GlanceArc > .99f)
                        {
                            profile = true;
                            if (capture)
                            {
                                shot.RefreshHandContact();
                                AreaCaptureFixture.CaptureCurrentCamera(stairs.CameraFollow.Camera,
                                    "StreetPassageReview", "trip0-7", 800, 450);
                                previous = Time.realtimeSinceStartupAsDouble;
                            }
                        }
                        if (capture && !pauseCaptured && shot && shot.Listening && probe.EyesClosed > .59f)
                        {
                            pauseCaptured = true;
                            shot.RefreshHandContact();
                            AreaCaptureFixture.CaptureCurrentCamera(stairs.CameraFollow.Camera,
                                "StreetPassageReview", "trip0-8", 800, 450);
                            previous = Time.realtimeSinceStartupAsDouble;
                        }
                        if (profile && !returningToGrip && shot && shot.GlanceArc < .99f)
                        {
                            returningToGrip = true;
                            var district = UnityEngine.Object.FindAnyObjectByType<CityGameRoot>();
                            Assert.That(district && district.IsInitialized, Is.True, "Camera returned before city was ready");
                        }
                        if (capture && !beforeGrip && trip < 2 && shot && shot.Framed && !shot.Joined)
                        {
                            beforeGrip = true;
                            AreaCaptureFixture.CaptureCurrentCamera(entering ? city.Camera : stairs.CameraFollow.Camera,
                                "StreetPassageReview", $"trip{trip}-5", 800, 450);
                            previous = Time.realtimeSinceStartupAsDouble;
                        }
                        Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"trip {trip} phase {phase}");
                        Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);
                        if (!shot || !shot.Joined || !SceneTransitionService.IsTransitioning) continue;
                        if (phase == 0)
                        {
                            var current = UnityEngine.Object.FindAnyObjectByType<CityGameRoot>();
                            Assert.That(current.IsInitialized && !current.IsDormant, Is.True);
                            Assert.That(GameTimeScaleRuntime.IsPaused, Is.False, "The loading clock must release the grip.");
                            Assert.That(shot.MovingLeaf.gameObject.activeInHierarchy, Is.True);
                            Assert.That(Camera.main, Is.SameAs(current.Camera));
                            probe.HandoffArc = shot.GlanceArc;
                            probe.View = current.Camera.transform;
                            probe.LeftElbow = CityPedestrianHandProps.FindSocket(
                                current.Player.GameObject.GetComponentInChildren<Player3DAssetRegistry>().ModelRoot, "forearm.L");
                            streetWorld = current;
                            landingBed = UnityEngine.Object.FindAnyObjectByType<StairwellAmbiencePlayer>();
                        }
                        if (!streetWorld.IsDormant && landingBed && shot.Swing > .35f &&
                            landingBed.Source.volume > .006f && streetWorld.Ambience.Source.volume > .005f)
                            mixed = true;
                        if (entering && phase == 5 && RenderSettings.sun)
                        {
                            if (!streetWorld.IsDormant)
                                lastEyeHeight = streetWorld.Camera.transform.position.y - streetWorld.Player.Motor.transform.position.y;
                            else if (!matchedEye)
                            {
                                var arrived = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                                float height = arrived.CameraFollow.Camera.transform.position.y - arrived.Player.Motor.transform.position.y;
                                Assert.That(height, Is.EqualTo(lastEyeHeight).Within(.025f), "Actor rose during camera handoff");
                                matchedEye = true;
                            }
                            float shadow = RenderSettings.sun.shadowStrength;
                            if (shadowSampled) shadowJump = Mathf.Max(shadowJump, Mathf.Abs(shadow - previousShadow));
                            previousShadow = shadow;
                            shadowSampled = true;
                        }
                        if (capture && entering && phase == 5 &&
                            (!beforePark && !streetWorld.IsDormant && shot.FinishingStride ||
                             !afterPark && streetWorld.IsDormant))
                        {
                            if (streetWorld.IsDormant) afterPark = true;
                            else beforePark = true;
                            var cam = Camera.main;
                            AreaCaptureFixture.CaptureCurrentCamera(cam, "StreetPassageReview",
                                afterPark ? "trip1-9" : "trip1-8", 800, 450);
                            previous = Time.realtimeSinceStartupAsDouble;
                        }
                        if (shot.ContactWeight >= .99f && shot.GripError > gap)
                        {
                            gap = shot.GripError;
                            if (capture && gap > .02f)
                                Debug.Log($"Street grip {gap:F4} trip {trip} close {shot.Closing} swing {shot.Swing:F3}");
                        }
                        bool sample = phase switch
                        {
                            0 => true,
                            1 => shot.Swing >= .45f,
                            2 => shot.Swing >= .98f,
                            3 => shot.Closing && shot.Swing <= .55f,
                            4 => shot.Closing && shot.Swing == 0f,
                            _ => false
                        };
                        if (!sample) continue;
                        if (capture && trip < 2)
                        {
                            shot.RefreshHandContact();
                            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "StreetPassageReview",
                                $"trip{trip}-{phase}", 800, 450);
                            previous = Time.realtimeSinceStartupAsDouble;
                        }
                        ++phase;
                    }
                    Debug.Log($"Street stats {trip} pre {wait:F0}ms/{waitFrames} peak {worst:F0}ms " +
                        $"move {crossing:F0}ms/{frames} peak {worstMove:F0}ms sunJump {sunJump:F3} fillJump {fillJump:F3}");
                    if (capture && trip < 2)
                        AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "StreetPassageReview", $"trip{trip}-6", 800, 450);
                    Assert.That(phase, Is.EqualTo(5), $"trip {trip}");
                    Assert.That(sunJump, Is.LessThan(.10f), $"Street {trip} directional light snapped");
                    Assert.That(fillJump, Is.LessThan(.05f), $"Street {trip} ambient light snapped");
                    Debug.Log($"Street passage {trip} grip {gap:F4} drift {probe.Drift:F4} plants {probe.Plants} " +
                        $"glance {probe.HeadTurn:F1} wait grip {probe.WaitGap:F4} feet {probe.WaitDrift:F4} " +
                        $"pan {probe.WaitPan:F1} gaze {probe.MinGaze:F1} arc {probe.HandoffArc:F3} " +
                        $"push {probe.PushSeconds:F2} brace {probe.Loaded}/{probe.OpenBrace:F2}/{probe.CloseBrace:F2} " +
                        $"profile {probe.ProfileSeconds:F2} blink {probe.EyesClosed:F2} " +
                        $"sigh {probe.ShoulderDrop:F3}m landing {probe.ClosedGain:F2}/{probe.OpenGain:F2}/{probe.LatchGain:F2} " +
                        $"theme {probe.ThemePeak:F2} deferred {probe.Deferred} " +
                        $"breath {probe.InhaleTime:F2}/{probe.ExhaleTime:F2}");
                    if (entering)
                    {
                        Assert.That(matchedEye && shadowSampled, Is.True);
                        Assert.That(shadowJump, Is.LessThan(.09f), "Shadow map switched at full strength");
                        Assert.That(RenderSettings.sun.shadowStrength,
                            Is.EqualTo(RuntimeSceneSetup.StairwellLighting.ShadowStrength).Within(.001f));
                        Assert.That(UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>().Ambience,
                            Is.SameAs(landingBed), "Stairwell ambience restarted on arrival");
                    }
                    else
                    {
                        Assert.That(streetWorld.RainSound.DoorGain, Is.EqualTo(1f));
                        Assert.That(probe.ClosedGain, Is.GreaterThan(.97f), "Landing went quiet before the swing");
                        Assert.That(probe.OpenGain, Is.InRange(.50f, .99f), "Lost the spatial loops at the sill");
                        Assert.That(probe.LatchGain, Is.LessThan(.06f), "Landing still audible outside");
                        Assert.That(probe.LostListener, Is.False, "Lost spatial sound during the pause");
                        Assert.That(probe.EarlyFade, Is.False, "Playing theme faded before the swing");
                        if (trip == 0) Assert.That(probe.ThemePeak, Is.GreaterThan(.1f), "Missing stairwell theme");
                    }
                    Assert.That(mixed, Is.True, "Both sides of the open street door must be audible");
                    Assert.That(probe.OpenFlex, Is.GreaterThan(6f), "Free elbow stayed locked on the push");
                    Assert.That(probe.CloseFlex, Is.GreaterThan(6f), "Free elbow stayed locked on the pull");
                    Assert.That(probe.Waited, Is.EqualTo(trip == 0), "Only a cold exit should hesitate");
                    if (probe.Waited)
                    {
                        Assert.That(probe.CheckedLoadingMix, Is.True, "Missed the city loading pause");
                        Assert.That(probe.MutedLanding, Is.False, "VHS silenced the live landing during city setup");
                        Assert.That(returningToGrip, Is.True, "Camera did not reach the left profile");
                        Assert.That(probe.HandoffArc, Is.GreaterThan(.12f), "Camera settled before the handle press");
                        Assert.That(probe.WaitPan, Is.LessThan(44f), "Camera rushed the hesitation");
                        Assert.That(probe.ProfileSeconds, Is.GreaterThan(2.6f), "Lens left the face too soon");
                        Assert.That(probe.EyesClosed, Is.InRange(.54f, .9f), "Missing or repeated long blink");
                        Assert.That(probe.ShoulderDrop, Is.GreaterThan(.018f), "No visible exhale after the inhale");
                        Assert.That(probe.InhaleTime, Is.InRange(.78f, .90f), "Inhale missed the rising shoulders");
                        Assert.That(probe.ExhaleTime, Is.InRange(.96f, 1.09f), "Exhale missed the closed blink");
                        Assert.That(probe.BreathReleased, Is.True, "Breath source survived the pause");
                        Assert.That(probe.MinGaze, Is.GreaterThan(30f), "Hero faced the lens");
                        Assert.That(probe.HeadTurn, Is.InRange(30f, 48f), "One restrained look to the side");
                        Assert.That(probe.WaitGap, Is.LessThan(.015f), "Hand left the closed handle");
                        Assert.That(probe.WaitDrift, Is.LessThan(.02f), "Feet moved during the pause");
                    }
                    gripError = Mathf.Max(gripError, gap);
                    slide = Mathf.Max(slide, probe.Drift);
                    Assert.That(probe.Loaded, Is.True, "Left hand joined after door started moving");
                    Assert.That(probe.OpenBrace, Is.GreaterThan(.40f), "Left palm missed the push");
                    Assert.That(probe.CloseBrace, Is.GreaterThan(.24f), "Left palm missed the closing edge");
                    Assert.That(probe.PushSeconds, Is.GreaterThan(entering ? 2.9f : 3.3f), "Rushed the threshold");
                    Assert.That(probe.Plants, Is.InRange(11, entering ? 15 : 23), "Street step cadence");
                    UnityEngine.Object.Destroy(probe);
                    Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(entering ? SceneIds.StairwellInterior : SceneIds.City));
                    Assert.That(GameSessionState.ReturnKind, Is.EqualTo(CityReturnKind.None));
                    if (entering)
                    {
                        Assert.That(city.IsDormant, Is.True);
                        var landing = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                        Assert.That(landing.Arrival, Is.EqualTo(StairwellArrivalKind.StreetDoor));
                        Assert.That(landing.World.StreetDoor.Find("Street Door Leaf").gameObject.activeInHierarchy, Is.True);
                        Assert.That(landing.Player.Interactor.InputEnabled, Is.True);
                    }
                    else
                    {
                        var current = UnityEngine.Object.FindAnyObjectByType<CityGameRoot>();
                        if (trip == 2) Assert.That(current, Is.SameAs(city));
                        city = current;
                        Assert.That(city.Player.Interactor.InputEnabled, Is.True);
                        Assert.That(city.Player.GameObject.GetComponent<CharacterController>().enabled, Is.True);
                        Assert.That(Vector3.ProjectOnPlane(city.Player.Motor.transform.position -
                            city.World.PlayerHome.ReturnPosition, Vector3.up).magnitude, Is.LessThan(.05f));
                    }
                }
                Assert.That(gripError, Is.LessThan(.025f), "Street door grip missed");
                Assert.That(slide, Is.LessThan(.025f), "Street pivot foot slid");
            }
            finally { Time.captureDeltaTime = savedDelta; }
        }

        private static void AssertApartmentPreset(HomeInteriorRoot home, int preset)
        {
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(preset));
            Assert.That(home.Room.GetComponent<HomeApartmentDressing>().AppliedDayNumber, Is.EqualTo(preset));
            int bottles = 0, stains = 0, papers = 0;
            foreach (Transform item in home.Room)
            {
                if (!item.gameObject.activeInHierarchy) continue;
                if (item.name.Contains(" Table Bottle ")) ++bottles;
                if (item.name.Contains(" Floor Tracked Grime ")) ++stains;
                if (item.name.Contains(" Floor Flattened Paper ")) ++papers;
            }
            var expected = preset switch
            {
                1 => (0, 0, 0),
                2 => (1, 0, 0),
                7 => (15, 6, 8),
                _ => throw new ArgumentOutOfRangeException(nameof(preset))
            };
            Assert.That((bottles, stains, papers), Is.EqualTo(expected), $"Home preset {preset}");
        }

        [UnityTest]
        [PrebuildSetup(typeof(StairwellAuthoredAssetsSetup))]
        public IEnumerator ApartmentPassage_OpensOntoLiveLanding()
        {
            bool capture = Environment.GetEnvironmentVariable("BP_APARTMENT_FRAMES") == "1";
            float savedDelta = Time.captureDeltaTime;
            try
            {
                if (capture) Assert.That(AudioListener.volume, Is.Zero);
                Time.captureDeltaTime = 1f / 30f;
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                AssertApartmentPreset(UnityEngine.Object.FindAnyObjectByType<HomeInteriorRoot>(), 1);
                float worstGrip = 0f, worstDrift = 0f, fastestPan = 0f, closestFeet = float.PositiveInfinity;
                for (int trip = 0; trip < 6; ++trip)
                {
                    bool inward = trip % 2 == 1;
                    if (trip == 3) Assert.That(GameSessionState.TrySetDebugGameDay(3), Is.True);
                    HomeInteriorRoot home = UnityEngine.Object.FindAnyObjectByType<HomeInteriorRoot>();
                    if (trip == 2 || trip == 4)
                    {
                        if (trip == 4) GameSessionState.CommitHomeSleepAppearance();
                        Assert.That(home.DebugWindow.Open(), Is.True);
                        if (trip == 2) Assert.That(home.DebugWindow.TrySetGameDayNumber(7), Is.True);
                        AssertApartmentPreset(home, trip == 2 ? 1 : 2);
                        Assert.That(home.DebugWindow.TrySetHomeAppearance(trip == 2 ? 2 : 7), Is.True);
                        Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(trip == 2 ? 7 : 3));
                        Assert.That(home.DebugWindow.Close(), Is.True);
                    }
                    StairwellInteriorRoot stairs = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                    var actor = inward ? stairs.Player : home.Player;
                    Component target = inward ? stairs.ApartmentEntrance : home.Exit;
                    var entry = inward ? null : home.Room.Find("Home Entry Household");
                    var hall = inward ? null : entry.GetComponentsInChildren<MeshRenderer>()
                        .Select(r => (mesh: r, centre: r.bounds.center - home.Room.Find("Home Entrance Door").position))
                        .ToArray();
                    if (!inward) Assert.That(hall, Is.Not.Empty);
                    bool ordinaryEntry = inward && !stairs.Layout.IsCorrupted;
                    var details = ordinaryEntry ? stairs.World.Root.Cast<Transform>()
                        .Where(p => p.name is "Walkup Ivory" or "Walkup Joinery" or "Walkup Grime" or "Walkup Steel"
                            or "Stairwell Dressing" || p.name == "Flat number" &&
                            Vector3.Distance(p.position, stairs.World.ApartmentDoor.position + 2.37f * Vector3.up) < .25f)
                        .Select(p => (part: p, relative: stairs.World.ApartmentDoor.InverseTransformPoint(p.position)))
                        .ToArray() : null;
                    if (ordinaryEntry) Assert.That(details, Has.Length.EqualTo(6));
                    var grade = ordinaryEntry ? stairs.Atmosphere.PostProcessVolume : null;
                    var tube = ordinaryEntry ? stairs.Atmosphere.PracticalLights[2] : null;
                    PlacePlayerAtDoor(actor, target);
                    (inward ? stairs.CameraFollow : home.CameraFollow).Snap();
                    yield return null;
                    long startBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    long peakBytes = startBytes;
                    float started = Time.realtimeSinceStartup, frame = started, longest = 0;
                    ((IInteractable)target).Interact(actor.Interactor);
                    Assert.That(SceneTransitionService.IsTransitioning, Is.True, $"trip {trip}");
                    var shot = UnityEngine.Object.FindAnyObjectByType<ApartmentPassage>();
                    Assert.That(shot, Is.Not.Null);
                    int phase = 0;
                    PlayerMotor crossing = null;
                    ApartmentStrideProbe stride = null;
                    float lastSwing = 0f, openingTravel = 0f, closingTravel = 0f;
                    Vector3 previousRoot = default;
                    float gripDistance = 0f;
                    Vector3 closedEye = default;
                    Color ambient = SceneAmbientLight.ReferenceColor;
                    Color sun = RenderSettings.sun.color;
                    float brightness = RenderSettings.sun.intensity;
                    float tubeIntensity = ordinaryEntry ? tube.intensity : 0f;
                    var hallLight = inward ? null : home.Atmosphere.EntryDoorLight;
                    var roomLight = inward ? null : home.Atmosphere.MainLight;
                    float hallIntensity = inward ? 0f : hallLight.intensity;
                    float roomIntensity = inward ? 0f : roomLight.intensity;
                    bool capturedGrip = false;
                    while (SceneTransitionService.IsTransitioning)
                    {
                        yield return null;
                        float now = Time.realtimeSinceStartup;
                        longest = Mathf.Max(longest, now - frame);
                        frame = now;
                        peakBytes = Math.Max(peakBytes, UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());
                        Assert.That(now - started, Is.LessThan(30f), $"trip {trip} phase {phase}");
                        Assert.That(SceneManager.GetSceneByName(SceneIds.DoorTransition).isLoaded, Is.False);
                        if (capture && trip == 1 && shot && !shot.Joined && shot.Framed && !capturedGrip &&
                            actor.GameObject.GetComponent<PlayerDoorActionController>().AtHandle)
                        {
                            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "ApartmentPassageReview",
                                "landing-grip", 800, 450);
                            capturedGrip = true;
                            frame = Time.realtimeSinceStartup;
                        }
                        if (!shot || !shot.Joined || !SceneTransitionService.IsTransitioning) continue;
                        Camera camera = Camera.main;
                        if (phase == 0)
                        {
                            if (inward) AssertApartmentPreset(UnityEngine.Object.FindAnyObjectByType<HomeInteriorRoot>(),
                                trip == 1 ? 1 : trip == 3 ? 2 : 7);
                            crossing = UnityEngine.Object.FindAnyObjectByType<PlayerMotor>();
                            stride = crossing.gameObject.AddComponent<ApartmentStrideProbe>();
                            stride.Shot = shot;
                            stride.View = camera.transform;
                        }
                        Vector3 boom = camera.transform.position - crossing.transform.position;
                        float distance = new Vector2(boom.x, boom.z).magnitude;
                        if (phase == 0) gripDistance = distance;
                        float travel = phase == 0 ? 0f : Vector3.Distance(previousRoot, crossing.transform.position);
                        previousRoot = crossing.transform.position;
                        if (shot.Swing > 0f)
                        {
                            Assert.That(shot.ContactWeight, Is.EqualTo(1f), $"Released before latch, trip {trip}");
                            if (shot.GripError > worstGrip)
                            {
                                worstGrip = shot.GripError;
                                if (capture) Debug.Log($"Apartment grip {worstGrip:F4} trip {trip} close {shot.Closing} swing {shot.Swing:F3}");
                            }
                        }
                        if (shot.Swing > lastSwing) openingTravel += travel;
                        if (shot.Swing < lastSwing) closingTravel += travel;
                        if (!inward && shot.Closing && shot.Swing > 0f)
                        {
                            Assert.That(hallLight.isActiveAndEnabled && roomLight.isActiveAndEnabled, Is.True);
                            Assert.That(hallLight.intensity, Is.EqualTo(hallIntensity).Within(.001f));
                            Assert.That(roomLight.intensity, Is.EqualTo(roomIntensity).Within(.001f));
                        }
                        lastSwing = shot.Swing;
                        if (shot.Through > .2f && shot.Through < .75f)
                        {
                            Assert.That(distance, Is.InRange(.55f, 1.03f), $"shoulder trip {trip}");
                            Assert.That(distance, Is.LessThan(gripDistance - .15f), $"push in trip {trip}");
                            Assert.That(boom.y, Is.InRange(1.45f, 1.72f));
                        }
                        if (!(phase == 0 || phase == 1 && shot.Swing > .35f ||
                            phase == 2 && shot.Swing > .80f || phase == 3 && shot.Through > .77f ||
                            phase == 4 && shot.Closing || phase == 5 && shot.Swing < .7f ||
                            phase == 6 && shot.Swing < .36f || phase == 7 && shot.Swing == 0f ||
                            phase == 8 && shot.ContactWeight == 0f)) continue;
                        Assert.That(UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude),
                            Has.Length.EqualTo(1));
                        Assert.That(UnityEngine.Object.FindObjectsByType<PlayerMotor>(FindObjectsInactive.Exclude),
                            Has.Length.EqualTo(1));
                        if (!inward && phase <= 7)
                        {
                            var outside = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                            Transform opening = shot.MovingLeaf.parent.parent;
                            foreach (var item in hall)
                            {
                                Assert.That(item.mesh && item.mesh.enabled && item.mesh.gameObject.activeInHierarchy, Is.True);
                                Assert.That(Vector3.Distance(item.mesh.bounds.center,
                                    opening.TransformPoint(item.centre)), Is.LessThan(.002f), item.mesh.name);
                            }
                            Transform landingDoor = outside.World.ApartmentDoor;
                            Assert.That(landingDoor.Find("Door Frame").gameObject.activeInHierarchy, Is.True);
                            Assert.That(landingDoor.Find("Apartment Door Leaf").gameObject.activeInHierarchy, Is.False);
                            Assert.That(landingDoor.Find("Apartment Door Hardware").gameObject.activeInHierarchy, Is.False);
                            Bounds lip = opening.Find("Home Entry Door Threshold").GetComponent<Renderer>().bounds;
                            Assert.That(lip.min.x, Is.LessThan(outside.Layout.ApartmentLandingBounds.xMax));
                            var trim = opening.Find("Home Entry Door Architraves").GetComponent<Renderer>();
                            Assert.That(trim.bounds.min.x, Is.LessThan(4.169f - .005f), "Trim clear of painted plaster");
                        }
                        if (!inward && phase == 8)
                        {
                            Assert.That(hallLight.intensity, Is.Zero);
                            Assert.That(roomLight.intensity, Is.Zero);
                        }
                        if (ordinaryEntry && phase <= 7)
                        {
                            Transform opening = shot.MovingLeaf.parent.parent;
                            foreach (var detail in details)
                            {
                                Assert.That(detail.part && detail.part.gameObject.activeInHierarchy, Is.True);
                                Assert.That(Vector3.Distance(detail.part.position, opening.TransformPoint(detail.relative)),
                                    Is.LessThan(.002f), detail.part.name);
                            }
                            var flatMood = UnityEngine.Object.FindAnyObjectByType<HomeInteriorRoot>().Atmosphere;
                            if (phase <= 1)
                            {
                                Assert.That(grade.isActiveAndEnabled, Is.True);
                                Assert.That(grade.weight, Is.EqualTo(1f).Within(.001f));
                                Assert.That(flatMood.PostProcessVolume.weight, Is.Zero);
                                Assert.That(SceneAmbientLight.ReferenceColor, Is.EqualTo(ambient));
                                Assert.That(RenderSettings.sun.color, Is.EqualTo(sun));
                                Assert.That(RenderSettings.sun.intensity, Is.EqualTo(brightness).Within(.001f));
                                Assert.That(tube.intensity, Is.EqualTo(tubeIntensity).Within(.001f));
                                if (phase == 0) Assert.That(flatMood.EntryDoorLight.intensity, Is.Zero);
                            }
                            if (phase >= 4)
                            {
                                Assert.That(flatMood.PostProcessVolume.weight, Is.EqualTo(1f));
                                Assert.That(grade.weight, Is.Zero);
                            }
                        }
                        if (inward && trip < 4)
                        {
                            Transform leaf = shot.MovingLeaf;
                            Transform peephole = leaf.Find("Apartment Door Peephole");
                            Assert.That(peephole && peephole.gameObject.activeInHierarchy, Is.True);
                            Vector3 mount = leaf.position + leaf.rotation * new Vector3(-.073f, .40f, 0);
                            Assert.That(Vector3.Distance(peephole.position, mount), Is.LessThan(.001f));
                            if (phase == 0) closedEye = peephole.position;
                            if (phase == 2)
                                Assert.That(Vector3.Distance(peephole.position, closedEye), Is.GreaterThan(.65f));
                        }
                        if (capture && trip / 2 != 1)
                        {
                            shot.RefreshHandContact();
                            AreaCaptureFixture.CaptureCurrentCamera(camera, "ApartmentPassageReview",
                                $"trip{trip}-{phase}", 800, 450);
                            frame = Time.realtimeSinceStartup;
                        }
                        ++phase;
                    }
                    Assert.That(phase, Is.EqualTo(9), $"trip {trip}");
                    Debug.Log($"Apartment stride {trip} plants {stride.Plants} drift {stride.Drift:F4}m " +
                        $"lift {stride.Lift:F3}m spacing {stride.Spacing:F3}m pan {stride.PeakPan:F1} deg/s " +
                        $"brace {stride.Loaded}/{stride.OpenBrace:F2}/{stride.CloseBrace:F2}");
                    Assert.That(stride.Loaded, Is.True, "Left palm did not load the apartment door");
                    Assert.That(stride.OpenBrace, Is.GreaterThan(.20f), "Left palm lost the opening leaf");
                    Assert.That(stride.CloseBrace, Is.GreaterThan(.15f), "Left palm missed the return push");
                    closestFeet = Mathf.Min(closestFeet, stride.Spacing);
                    worstDrift = Mathf.Max(worstDrift, stride.Drift);
                    fastestPan = Mathf.Max(fastestPan, stride.PeakPan);
                    Assert.That(stride.Plants, Is.GreaterThan(10));
                    Assert.That(stride.Lift, Is.GreaterThan(.045f));
                    UnityEngine.Object.Destroy(stride);
                    Assert.That(openingTravel, Is.GreaterThan(.15f), $"step while opening trip {trip}");
                    Assert.That(closingTravel, Is.GreaterThan(.15f), $"step while closing trip {trip}");
                    home = UnityEngine.Object.FindAnyObjectByType<HomeInteriorRoot>();
                    stairs = UnityEngine.Object.FindAnyObjectByType<StairwellInteriorRoot>();
                    Assert.That(inward ? home && home.IsInitialized : stairs && stairs.IsInitialized, Is.True);
                    if (!inward)
                    {
                        Assert.That(stairs.Layout.IsCorrupted, Is.EqualTo(trip == 4));
                        Assert.That(stairs.Arrival, Is.EqualTo(StairwellArrivalKind.ApartmentDoor));
                        Assert.That(stairs.World.ApartmentDoor.gameObject.activeInHierarchy, Is.True);
                        Assert.That(stairs.World.ApartmentDoor.Find("Apartment Door Leaf").gameObject.activeInHierarchy, Is.True);
                        Assert.That(stairs.World.ApartmentDoor.Find("Apartment Door Hardware").gameObject.activeInHierarchy, Is.True);
                        if (!stairs.Layout.IsCorrupted)
                        {
                            var grille = stairs.World.Root.Find("Walkup Locked grille").GetComponent<Renderer>();
                            Assert.That(grille.bounds.max.z, Is.EqualTo(stairs.Layout.UpperFlight.Start.y + stairs.Layout.UpperFlight.RunLength).Within(.04f));
                            if (capture && trip == 0)
                            {
                                Camera camera = stairs.CameraFollow.Camera;
                                var pose = new Pose(camera.transform.position, camera.transform.rotation);
                                try
                                {
                                    camera.transform.position = new Vector3(1.4f, 4.7f, -3.64f);
                                    camera.transform.LookAt(new Vector3(.12f, 4.64f, -1.65f));
                                    AreaCaptureFixture.CaptureCurrentCamera(camera, "ApartmentPassageReview",
                                        "grille", 960, 540);
                                }
                                finally { camera.transform.SetPositionAndRotation(pose.position, pose.rotation); }
                            }
                        }
                    }
                    else
                    {
                        AssertApartmentPreset(home, trip == 1 ? 1 : trip == 3 ? 2 : 7);
                        Assert.That(home.Room.Find("Home Entrance Door/Home Exit Door")
                            .GetComponent<BoxCollider>().enabled, Is.True);
                    }
                    Assert.That(SceneManager.GetSceneByName(inward ? SceneIds.StairwellInterior :
                        SceneIds.HomeInterior).isLoaded, Is.False);
                    var arrived = inward ? home.Player : stairs.Player;
                    Assert.That(arrived.Motor.InputEnabled && arrived.Interactor.InputEnabled, Is.True);
                    Assert.That(SessionCheckpointService.CheckpointScene, Is.EqualTo(inward ?
                        SceneIds.HomeInterior : SceneIds.StairwellInterior));
                    Vector3 end = arrived.GameObject.transform.position;
                    Vector3 expected = inward ? home.Layout.PlayerSpawn : stairs.Layout.PassageExit;
                    expected.y = PlayerFactory.GroundedRootOffset + (inward ? 0 : stairs.Layout.ApartmentElevation);
                    Debug.Log($"Apartment trip {trip} end {end} max frame {longest:F3}s allocated MB " +
                        $"{startBytes >> 20}/{peakBytes >> 20}/{UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20}");
                    Assert.That(Vector3.Distance(expected, end), Is.LessThan(.04f), $"trip {trip} end {end}");
                }
                Assert.That(worstGrip, Is.LessThan(.025f), "Palm missed the moving door");
                Assert.That(worstDrift, Is.LessThan(.025f), "Support foot slid during the pivot");
                Assert.That(closestFeet, Is.GreaterThan(.10f), "Ankles crossed during the turn");
                Assert.That(fastestPan, Is.LessThan(140f), "Camera turned too quickly");
            }
            finally { Time.captureDeltaTime = savedDelta; }
        }

        private static void PlacePlayerAtDoor(
            PlayerRuntime player,
            Component door)
        {
            PlayerDoorActionTarget action =
                door.GetComponent<PlayerDoorActionTarget>();
            Assert.That(action, Is.Not.Null, door.name);
            Assert.That(action.IsConfigured, Is.True, door.name);
            player.Motor.Teleport(action.Plan.EntryRootPosition);
            player.GameObject.transform.rotation =
                action.Plan.EntryRotation;
            Physics.SyncTransforms();
        }

        private static void ResetSessionState()
        {
            GameSessionState.BeginNewGame();
        }

        private static bool HasPlayerHomeExteriorPart(
            PlayerHomeExteriorAssetRegistry registry,
            string sourceName)
        {
            for (int index = 0; index < registry.Parts.Count; index++)
            {
                PlayerHomeExteriorPartBinding part = registry.Parts[index];
                if (part != null &&
                    part.Renderer != null &&
                    string.Equals(
                        part.SourceName,
                        sourceName,
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasSupermarketExteriorPart(
            SupermarketExteriorAssetRegistry registry,
            string sourceName)
        {
            for (int index = 0; index < registry.Parts.Count; index++)
            {
                SupermarketExteriorPartBinding part = registry.Parts[index];
                if (part != null &&
                    part.Renderer != null &&
                    string.Equals(
                        part.SourceName,
                        sourceName,
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Sample after the door contact pass and the tape driver's LateUpdate (1000).
    [DefaultExecutionOrder(1001)]
    internal sealed class ApartmentStrideProbe : MonoBehaviour
    {
        internal ApartmentPassage Shot;
        internal Transform View;
        internal Player3DAssetRegistry WaitRig;
        internal bool Waited;
        internal float HeadTurn, WaitGap, WaitDrift;
        internal Transform WaitCamera;
        internal float WaitPan, HandoffArc, MinGaze = 180f;
        internal bool Loaded;
        internal float PushSeconds, OpenBrace, CloseBrace, ProfileSeconds, EyesClosed;
        private Player3DCharacterPresentation face;
        private Transform nearShoulder;
        private AudioSource breath;
        private AudioClip inhale, exhale;
        internal float InhaleTime, ExhaleTime;
        internal bool BreathReleased;
        private float inhaleHeight;
        internal float ShoulderDrop;
        private AudioSource draft, hum, landingAmbience;
        private AudioListener ear;
        private StairwellMusicPlayer theme;
        private float draftLevel, humLevel;
        internal float ClosedGain = 1f, OpenGain, LatchGain = 1f;
        internal bool EarlyFade, LostListener, Deferred;
        internal bool CheckedLoadingMix, MutedLanding;
        internal float ThemePeak;

        internal void ListenForLanding(StairwellInteriorRoot stairs)
        {
            landingAmbience = stairs.Ambience.Source;
            draft = stairs.Soundscape.VentilationSource;
            hum = stairs.Soundscape.ElectricalSource;
            draftLevel = draft.volume;
            humLevel = hum.volume;
            ear = stairs.CameraFollow.Camera.GetComponent<AudioListener>();
            theme = stairs.Music;
            inhale = stairs.Audio.GetClip(RetroSfxId.HomeBedInhale);
            exhale = stairs.Audio.GetClip(RetroSfxId.HomeBedExhale);
        }

        private float previousYaw;
        internal Transform LeftElbow;
        internal float OpenFlex, CloseFlex;
        private Quaternion restElbow;
        private bool hasElbow, pulling;
        private Quaternion initialHead;
        private Vector3 leftPlant, rightPlant;
        internal float Drift, Lift, PeakPan;
        internal float Spacing = float.PositiveInfinity;
        internal int Plants;
        private Transform support, other;
        private Vector3 planted;
        private Quaternion previous;
        private bool sampled;

        private void LateUpdate()
        {
            if (!Shot) return;
            if (draft && hum)
            {
                float gain = Mathf.Min(draft.volume / draftLevel, humLevel > 0f ? hum.volume / humLevel : 1f);
                if (!Shot.Closing && Shot.Swing < .05f)
                {
                    ClosedGain = Mathf.Min(ClosedGain, gain);
                    // An immediate U-turn can cancel a silent theme still
                    // queued behind the previous four-second city tail.
                    if (theme)
                    {
                        Deferred |= theme.IsFadeInDeferred;
                        ThemePeak = Mathf.Max(ThemePeak, theme.NormalizedGain);
                        if (ThemePeak > 0f)
                            EarlyFade |= theme.IsSceneExitFadeRequested || !theme.Source.isPlaying;
                    }
                    if (Shot.Listening && (Shot.GlanceArc > .1f || AudioListener.pause))
                        LostListener |= !ear.enabled || !draft.ignoreListenerPause || !hum.ignoreListenerPause ||
                            !landingAmbience.ignoreListenerPause || !theme || !theme.Source.ignoreListenerPause;
                    if (Shot.Listening && AudioListener.pause)
                    {
                        CheckedLoadingMix |= CompositionDriver.IsComposing;
                        MutedLanding |= !GameAudioMixer.Mixer.GetFloat(IntoxicationAudioDriver.PausedParameter,
                            out float paused) || paused != 0f;
                    }
                }
                if (!Shot.Closing && Shot.Through > .36f && Shot.Through < .47f && draft.isPlaying)
                    OpenGain = gain;
                if (Shot.Closing) LatchGain = Mathf.Min(LatchGain, gain);
            }
            if (Waited && !Shot.Listening && WaitRig && !breath) BreathReleased = true;
            if (Shot.Listening && WaitRig)
            {
                var bones = WaitRig.Anchors;
                if (!Waited)
                {
                    Waited = true;
                    initialHead = bones.Head.rotation;
                    face = WaitRig.GetComponent<Player3DCharacterPresentation>();
                    nearShoulder = CityPedestrianHandProps.FindSocket(WaitRig.ModelRoot, "upper_arm.L");
                    breath = bones.Mouth.Find("Street sigh").GetComponent<AudioSource>();
                    previousYaw = WaitCamera.eulerAngles.y;
                    leftPlant = bones.LeftFoot.position;
                    rightPlant = bones.RightFoot.position;
                }
                if (breath && breath.isPlaying && breath.ignoreListenerPause && breath.volume > 0f &&
                    breath.outputAudioMixerGroup == GameAudioMixer.SfxGameplayGroup)
                {
                    if (breath.clip == inhale && Shot.GlanceArc > .95f && ProfileSeconds < .65f)
                        InhaleTime = inhale.length / breath.pitch;
                    if (breath.clip == exhale && face.CurrentFacialExpression == PlayerFacialExpression.ClosedBlink)
                        ExhaleTime = exhale.length / breath.pitch;
                }
                HeadTurn = Mathf.Max(HeadTurn, Quaternion.Angle(initialHead, bones.Head.rotation));
                if (face.TryGetSightline(out var gaze))
                    MinGaze = Mathf.Min(MinGaze, Vector3.Angle(gaze.direction, WaitCamera.position - gaze.origin));
                if (Shot.GlanceArc > .99f)
                {
                    ProfileSeconds += Time.unscaledDeltaTime;
                    if (EyesClosed == 0f) inhaleHeight = Mathf.Max(inhaleHeight, nearShoulder.position.y);
                    else ShoulderDrop = Mathf.Max(ShoulderDrop, inhaleHeight - nearShoulder.position.y);
                    if (face.CurrentFacialExpression == PlayerFacialExpression.ClosedBlink)
                        EyesClosed += Time.unscaledDeltaTime;
                }
                float yaw = WaitCamera.eulerAngles.y;
                if (Time.unscaledDeltaTime > 0f)
                    WaitPan = Mathf.Max(WaitPan, Mathf.Abs(Mathf.DeltaAngle(previousYaw, yaw)) / Time.unscaledDeltaTime);
                previousYaw = yaw;
                WaitGap = Mathf.Max(WaitGap, Shot.GripError);
                WaitDrift = Mathf.Max(WaitDrift, Mathf.Max(Vector3.Distance(leftPlant, bones.LeftFoot.position),
                    Vector3.Distance(rightPlant, bones.RightFoot.position)));
            }
            if (LeftElbow && Shot.ContactWeight > .99f)
            {
                if (!hasElbow || pulling != Shot.Closing)
                {
                    hasElbow = true;
                    pulling = Shot.Closing;
                    restElbow = LeftElbow.localRotation;
                }
                float flex = Quaternion.Angle(restElbow, LeftElbow.localRotation);
                if (pulling) CloseFlex = Mathf.Max(CloseFlex, flex);
                else OpenFlex = Mathf.Max(OpenFlex, flex);
            }
            if (!View) return;
            if (sampled && Time.deltaTime > 0f)
                PeakPan = Mathf.Max(PeakPan, Quaternion.Angle(previous, View.rotation) / Time.deltaTime);
            previous = View.rotation;
            sampled = true;

            if (Shot.Braced && !Shot.Closing && Shot.Swing == 0f) Loaded = true;
            Transform foot = Shot.SupportFoot;
            if (!foot) return;
            if (!Shot.Closing) PushSeconds += Time.deltaTime;
            if (Shot.Braced)
            {
                if (Shot.Closing) CloseBrace += Time.deltaTime;
                else OpenBrace += Time.deltaTime;
            }
            if (foot != support)
            {
                other = support;
                support = foot;
                planted = foot.position;
                Plants++;
            }
            Vector3 slide = foot.position - planted;
            slide.y = 0f;
            Drift = Mathf.Max(Drift, slide.magnitude);
            if (!other) return;
            Vector3 separation = other.position - foot.position;
            Lift = Mathf.Max(Lift, separation.y);
            separation.y = 0f;
            Spacing = Mathf.Min(Spacing, separation.magnitude);
        }
    }
}
