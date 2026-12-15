using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    internal static class RidgePassageWorld
    {
        internal static GameObject Load(string name) => Resources.Load<GameObject>("City/Hillside/" + name)
            ?? throw new InvalidOperationException("Missing Ridge model " + name);

        internal static Vector3 Bench(CityHillsideShortcut stair) =>
            stair.Floors[2].Center + Vector3.back * 2.31f;

        internal static void Dress(Transform owner, CityHillsideAccessPlan access, CityHillsideShortcut stair, bool live)
        {
            bool house = stair.Id == RidgePassagePlan.House;
            var origin = house ? stair.RouteWorld[0] + Vector3.back * 8f : stair.Floors[2].Center;
            var frame = new GameObject(house ? "Through house" : "Laundry gallery").transform;
            frame.SetParent(owner, false);
            frame.localPosition = origin;
            var model = UnityEngine.Object.Instantiate(Load(house ? "ThroughHouse" : "EastLaundry"), frame, false);
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                int split = renderer.name.LastIndexOf("__", StringComparison.Ordinal);
                string role = renderer.name.Substring(split + 2).Split('.')[0];
                if (role == "LandingGlass") renderer.sharedMaterial = HomeBalconyResources.GlassMaterial;
                else if (role == "Brick") BarExteriorSurfaceAppearance.Apply(renderer, BarExteriorSurfaceKind.Brick,
                    new Color(.46f, .37f, .32f));
                else if (role == "Lens") Lamp(frame, renderer, renderer.name.Substring(0, split), live);
                else renderer.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(role);
            }
            if (house)
            {
                foreach (var wall in access.PassageWalls)
                    Solid("House wing", new Vector3(wall.center.x - origin.x, 5.53f, 0),
                        new Vector3(wall.width, 13.46f, wall.height));
                Solid("Upper flats", new Vector3(0, 9.45f, -1.12f), new Vector3(2.6f, 5.60f, 9.5f));
                Solid("Entry soffit", new Vector3(0, 4.52f, 4.32f), new Vector3(2.6f, .24f, 2.71f));
                Solid("Postboxes", new Vector3(-1.18f, 1.32f, 5.15f), new Vector3(.21f, .78f, 1.15f));
                Solid("Fuse cabinet", new Vector3(1.17f, 1.39f, 5.34f), new Vector3(.22f, 1.21f, .79f));
                Shelter(new Vector3(0, 3.28f, 0), new Vector3(2.61f, 6.80f, 14.94f));
                for (int side = -1; side <= 1; side += 2)
                {
                    float baseY = side == 1 ? 0f : 3.594f;
                    Solid("Entrance canopy", new Vector3(0, baseY + 3.12f, side * 6f), new Vector3(2.96f, .24f, 2.9f));
                    CityRainRunoffSite.AddLocalOutlet(frame, new Vector3(1.43f, baseY + .19f, side * 6.51f),
                        new Vector3(0, -.6f, side), .04f);
                }
                FootstepGround.Stamp(owner.gameObject, FootstepGroundKind.Concrete);
                return;
            }
            var bench = CityResidentialCourtyardAssetProvider.Create(owner,
                CityResidentialCourtyardPropKind.Bench, Bench(stair), Quaternion.identity);
            var bounds = CityResidentialCourtyardAssetProvider.GetLocalBounds(CityResidentialCourtyardPropKind.Bench);
            var seat = bench.AddComponent<BoxCollider>();
            seat.center = bounds.center;
            seat.size = bounds.size;
            for (int i = 0; i < 3; i++)
            {
                var landing = stair.Floors[i + 1];
                Vector3 local = landing.Center - origin;
                Vector3 eaves = local - Vector3.right * ((i - 1) * 1.01f);
                var cover = new Vector3(i == 1 ? 4.56f : 4.22f, .10f, i == 1 ? 6.61f : 3.04f);
                Solid("Folded metal roof", eaves + Vector3.up * 3.22f, cover);
                Shelter(eaves + Vector3.up * 1.29f, new Vector3(cover.x, 3.8f, cover.z));
                for (int side = -1; side <= 1; side += 2)
                for (int end = -1; end <= 1; end += 2)
                    Solid("Balcony upright", local + new Vector3(side * 1.204f, 1.57f, end * (i == 1 ? 2.99f : 1.22f)),
                        new Vector3(.106f, 3.18f, .106f));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                CityRainRunoffSite.AddLocalOutlet(frame, new Vector3(side * 1.12f, .12f, 3.27f),
                    new Vector3(0, -.41f, 1), .034f);
                Color tint = side == 1 ? new Color(.57f, .57f, .49f) : new Color(.35f, .45f, .45f);
                float height = side == 1 ? .76f : 1.03f;
                var cloth = ClothPanelFactory.CreateHangingRag("Drying towel", frame,
                    new Vector3(side * .50f, 2.08f, -2.99f), 0, .82f, height, tint, 0, 7, 7);
                CityPointOfInterestSurfaceAppearance.ApplyClothPanel(cloth.GetComponent<SkinnedMeshRenderer>(),
                    tint, .82f, height);
                CityClothWindRegistry.Register(cloth.GetComponent<Cloth>());
            }
            if (live && RidgePassagePlan.EastRest(access.Layout, out var foot, out var facing, out var top))
                RidgeRailInteraction.Place(owner, foot, facing, top);

            BoxCollider Solid(string name, Vector3 center, Vector3 size) =>
                CityTerracePilotWorld.Box(frame, name, center, size, Quaternion.identity);

            void Shelter(Vector3 center, Vector3 size)
            {
                var volume = Solid("Covered stair", center, size);
                volume.gameObject.layer = 2;
                volume.isTrigger = true;
                volume.gameObject.AddComponent<CityTerraceWorldAnchors>().Initialize(volume);
                if (!house) volume.gameObject.AddComponent<CityRainSoundMaterial>().Contact = RetroSfxId.RainOnSheet;
                if (live) volume.gameObject.AddComponent<RidgeCoveredWalk>().Bind(volume, house);
            }
        }

        private static void Lamp(Transform frame, Renderer lens, string name, bool live)
        {
            var color = new Color(.77f, .88f, .84f);
            lens.sharedMaterial = CityNightResources.EmissiveMaterial;
            lens.shadowCastingMode = ShadowCastingMode.Off;
            CityNightGlowRegistry.Register(lens, color * 2.1f);
            if (!live) return;
            var anchor = CityResidentialCourtyardAssetProvider.FindPart(frame, "ANCHOR_" + name);
            var light = new GameObject("Stair light " + name).AddComponent<Light>();
            light.transform.SetParent(frame, false);
            light.transform.position = anchor.position;
            light.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            light.type = LightType.Spot;
            light.spotAngle = 118f;
            light.innerSpotAngle = 64f;
            light.color = color;
            light.range = name == "Middle" ? 6.6f : 5.2f;
            light.shadows = LightShadows.Soft;
            light.shadowNearPlane = .06f;
            var settings = light.GetUniversalAdditionalLightData();
            settings.usePipelineSettings = false;
            if (Application.isPlaying)
                settings.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            var halo = CityLightHalo.CreateAlwaysBurning(light.transform, Vector3.zero, .11f, .48f,
                new Color(.77f, .88f, .84f, .14f), new Color(.77f, .88f, .84f, .03f));
            CityNightSiteLightRegistry.Register(light, name == "Middle" ? 6f : 3.4f, halo);
        }
    }
}
