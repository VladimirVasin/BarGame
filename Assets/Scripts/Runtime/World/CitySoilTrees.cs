using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Seeded planting stations shared by the city floor and Ridge earth cells.</summary>
    internal static class CitySoilTrees
    {
        private const float Spacing = 13.5f;
        internal const string RootName = "Open-ground trees";
        private static readonly ConditionalWeakTable<CityLayout, Survey> Surveys = new();

        private readonly struct Plant
        {
            internal readonly Vector3 Root;
            internal readonly CityTreeForm Form;
            internal readonly CityLeafHabitat Habitat;
            internal Plant(Vector3 root, CityTreeForm form, CityLeafHabitat habitat)
            { Root = root; Form = form; Habitat = habitat; }
        }

        private sealed class Survey
        {
            internal readonly List<Plant> Plants = new();
            internal readonly Dictionary<Vector2Int, Plant> Cells = new();
        }

        private static Vector2Int Cell(Vector2 p) =>
            new(Mathf.FloorToInt(p.x / Spacing), Mathf.FloorToInt(p.y / Spacing));

        private static Vector2 Station(int seed, int x, int z, uint salt)
        {
            uint h = CityGrassPlan.Hash(seed, x, z, salt);
            return new Vector2(x + .18f + .64f * CityGrassPlan.Unit(h), z + .18f + .64f * CityGrassPlan.Unit(h >> 16)) * Spacing;
        }

        internal static IEnumerable<Vector2> Candidates(Rect area, int seed, uint salt = 2309)
        {
            Vector2Int lo = Cell(area.min), hi = Cell(area.max);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                Vector2 p = Station(seed, x, z, salt);
                if (area.Contains(p)) yield return p;
            }
        }

        internal static IEnumerator BuildLowerSteps(Transform parent, CityLayout city, CityGrassSurface surface,
            List<CityLeafSite> sites, RoadWalkableArea walkable)
        {
            bool replay = surface.Home != null;
            if (!Surveys.TryGetValue(city, out var survey))
            {
                // Arrival lookups must never see a partly surveyed layout. Keep
                // the seeded passes in order, including across frame boundaries.
                var pending = new Survey();
                yield return SurveySoilSteps(city, surface, sites, pending);
                survey = replay ? pending : Surveys.GetValue(city, _ => pending);
                yield return new CompositionStep("soil_tree_survey", .99f);
            }
            var trees = new GameObject(RootName).transform;
            trees.SetParent(parent, false);
            var trunks = new List<Vector2[]>(replay ? 0 : survey.Plants.Count);
            MeshFilter grate = null;
            Material cast = null;
            foreach (Plant plant in survey.Plants)
            {
                if (replay && (plant.Root - surface.Home.PlayerHome.DoorPosition).sqrMagnitude >
                    HomeExteriorContextPlanner.ViewRadius * HomeExteriorContextPlanner.ViewRadius) continue;
                CityTreeForm form = plant.Form;
                var frame = new GameObject("Soil tree").transform;
                frame.SetParent(trees, false);
                frame.SetPositionAndRotation(surface.FromCity(plant.Root), surface.FromCityRotation * form.Rotation);
                CityHillsideSiteDetails.BuildPlant(frame, CityMiscKind.ParkTree, form.Variant, !replay, form);
                if (city.SpatialPlan.IsCompactCoastal && plant.Root.x > 30f && plant.Root.x < 178f &&
                    Mathf.Abs(plant.Root.z) < 151f && plant.Habitat != CityLeafHabitat.Paving)
                {
                    CityResidentialBank.Place(frame, "Roots", Vector3.zero, Quaternion.identity);
                    if (Mathf.FloorToInt(plant.Root.z) % 3 == 0)
                        CityResidentialBank.Place(frame, "Lilac", new Vector3(.36f,0f,.18f), Quaternion.identity);
                }
                if (plant.Habitat == CityLeafHabitat.Paving)
                {
                    if (!grate)
                    {
                        grate = System.Array.Find(Resources.Load<GameObject>("City/RiverQuays")
                            .GetComponentsInChildren<MeshFilter>(true), f => f.name == "IronRoot");
                        cast = Resources.Load<Material>(CityWorksBridgeArt.FinishPath);
                    }
                    var plate = new GameObject("Quay tree well").transform;
                    plate.SetParent(frame, false);
                    plate.localPosition = Vector3.up * .015f;
                    plate.localRotation = Quaternion.Inverse(form.Rotation) * grate.transform.rotation;
                    plate.localScale = grate.transform.lossyScale;
                    plate.gameObject.AddComponent<MeshFilter>().sharedMesh = grate.sharedMesh;
                    var metal = plate.gameObject.AddComponent<MeshRenderer>();
                    metal.sharedMaterial = cast;
                    CityWetSurfaceRegistry.Register(metal, CityWetSurfaceKind.PaintedSteel, Color.white);
                }
                sites.Add(new CityLeafSite(plant.Root, form.LeafHeight, plant.Habitat, city.Seed));
                if (!replay) trunks.Add(CityHillsideSiteDetails.TrunkFootprint(plant.Root, form.Rotation, form.Wood.x));
                if (!replay && trunks.Count % 12 == 0)
                    yield return new CompositionStep("soil_tree_placement", .99f);
            }
            if (city.SpatialPlan.IsCompactCoastal && !replay)
                CityResidentialBank.Ground(trees,city,surface,trunks);
            walkable?.ExcludePolygons(trunks);
        }

        private static IEnumerator SurveySoilSteps(CityLayout city, CityGrassSurface surface,
            List<CityLeafSite> existing, Survey result)
        {
            int candidates = 0;
            var homeYard = HomeYardSitePlanner.Create(city);
            var district = new CityDistrictStreamingPlan(city);
            var spans = CityCoastalInfrastructurePlan.ForLayout(city).CableSpans;
            var east = CityWorldPlans.GetOrCreate(city).EastExit;
            // Reserve only the waterside margin. The through lane and the NPC
            // rail approaches must survive even with the broadest rotated trunk.
            if (city.River.IsEnabled)
            {
                var lamps = CityRiverWorldBuilder.CreatePromenadeLampPositions(city);
                var rests = CityRailRestSpot.AlongQuays(city);
                foreach (var bank in city.River.Promenades)
                foreach (var span in CityRiverWorldBuilder.QuayRailSpans(city.River, bank))
                {
                    float rail = CityRiverWorldBuilder.QuayRailX(city.River, bank);
                    float x = rail + (bank.WestBank ? -.91f : .91f);
                    if (Mathf.Abs(x-bank.Bounds.center.x) < 1.07f) continue;
                    float offset = bank.WestBank ? 9.3f : 15.2f;
                    for (float z=span.Minimum+offset; z<span.Maximum-7f; z+=19.5f)
                    {
                        bool park = false;
                        foreach (var half in city.Park.Regions)
                            if (z>half.WalkableBounds.yMin && z<half.WalkableBounds.yMax) park = true;
                        if (!park && bank.WestBank) continue;
                        Vector3 root = new(x,bank.SampleTop(z)-.017f,z);
                        Vector2 point = new(x,z);
                        var cell = Cell(point);
                        if (result.Cells.ContainsKey(cell)) continue;
                        var tree = new CityTreeForm(city.Seed, root, park ? 2 : 1);
                        if (tree.TrunkRadius>.396f || tree.Wood.y<.82f) continue;
                        bool blocked = false;
                        foreach (Vector3 lamp in lamps)
                            if ((lamp-root).sqrMagnitude<16f) blocked = true;
                        foreach (var rest in rests)
                            if ((rest.Feet-root).sqrMagnitude<6.25f) blocked = true;
                        foreach (var spanWire in spans)
                            if (CityRidgeVegetationPlan.TouchesCable(spanWire, point, root.y+tree.Height,
                                tree.Radius+CityWindField.MaximumTreeTravel)) { blocked = true; break; }
                        if (blocked) continue;
                        var plant = new Plant(root,tree,CityLeafHabitat.Paving);
                        result.Plants.Add(plant);
                        result.Cells.Add(cell,plant);
                    }
                }
            }
            // Alternate stations find the broken-up strips of exposed dirt between the pavement
            // and buildings. One accepted tree per cell, with space across neighbouring cells.
            for (uint pass = 0; pass < 8; pass++)
            foreach (Vector2 p in Candidates(surface.Bounds, city.Seed, 2309 + pass))
            {
                if (++candidates % 2048 == 0)
                    yield return new CompositionStep("soil_tree_survey", .99f);
                if (homeYard.HasValue && homeYard.Value.GroundBounds.Contains(p)) continue;
                var cell = Cell(p);
                if (result.Cells.ContainsKey(cell)) continue;
                if (east != null && east.IsEnabled && (east.YardBounds.Contains(p) || east.NorthYardBounds.Contains(p))) continue;
                if (!surface.TrySample(p, out var root, out var normal, out var habitat) ||
                    normal.y < .88f || !district.IsLower(root) || surface.LeafWater(surface.FromCity(root)) ||
                    habitat is CityGrassHabitat.Beach or CityGrassHabitat.Cemetery or CityGrassHabitat.Garden or CityGrassHabitat.PlaygroundEdge) continue;
                uint h = CityGrassPlan.Hash(city.Seed, cell.x, cell.y, 1629);
                if (habitat == CityGrassHabitat.Industrial && (h & 1) == 0) continue;
                var form = new CityTreeForm(city.Seed, root, (int)(h % 4));
                float clearance = form.Radius + CityWindField.MaximumTreeTravel + .35f;
                bool blocked = false;
                foreach (var source in existing)
                {
                    if (source.CrownHeight <= 0f) continue;
                    float gap = clearance + Mathf.Clamp(source.CrownHeight * .35f, 1.3f, 3.5f);
                    if ((source.Position - root).sqrMagnitude < gap * gap) { blocked = true; break; }
                }
                if (blocked) continue;
                for (int z = cell.y - 1; z <= cell.y + 1 && !blocked; z++)
                for (int x = cell.x - 1; x <= cell.x + 1; x++)
                    if (result.Cells.TryGetValue(new Vector2Int(x, z), out var neighbour) &&
                        (neighbour.Root - root).sqrMagnitude < Mathf.Pow(clearance + neighbour.Form.Radius, 2f))
                    { blocked = true; break; }
                if (blocked) continue;
                float rootY = root.y;
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI * .25f;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    if (!surface.TrySampleFootprint(p + direction * clearance, out var edge) ||
                        Mathf.Abs(edge.y - root.y) > clearance * .48f ||
                        !surface.TrySampleFootprint(p + direction * form.TrunkRadius, out var foot))
                    { blocked = true; break; }
                    rootY = Mathf.Min(rootY, foot.y);
                }
                if (blocked) continue;
                foreach (var span in spans)
                    if (CityRidgeVegetationPlan.TouchesCable(span, p, rootY + form.Height, clearance))
                    { blocked = true; break; }
                if (blocked) continue;
                root.y = rootY;
                var plant = new Plant(root, form, habitat == CityGrassHabitat.Park ? CityLeafHabitat.Park : CityLeafHabitat.OpenGround);
                result.Plants.Add(plant);
                result.Cells.Add(cell, plant);
            }
        }

        internal static bool BlocksArrival(CityLayout city, Vector2 p, float radius)
        {
            var cell = Cell(p);
            // Cold travel resolves its destination again after City composition in ResolveAreaSpawn.
            if (!Surveys.TryGetValue(city, out var survey) || !survey.Cells.TryGetValue(cell, out var plant)) return false;
            Vector3 offset = Quaternion.Inverse(plant.Form.Rotation) * new Vector3(p.x - plant.Root.x, 0, p.y - plant.Root.z);
            float half = plant.Form.TrunkRadius + radius;
            return Mathf.Abs(offset.x) < half && Mathf.Abs(offset.z) < half;
        }
    }
}
