using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Authored, UV-mapped assets placed on the coastal plan's original anchors.</summary>
    internal sealed class CityBoatRentalArt
    {
        private readonly CityImportedMeshKit kit = new("City/BoatRental", "Hut");
        private readonly Material finish;
        private readonly List<RuntimeMeshPlacement> pier = new();
        private readonly List<RuntimeMeshPlacement> slip = new();
        private readonly Transform parent;

        private readonly CityLayout layout;
        internal CityBoatRentalArt(Transform parent, CityLayout layout)
        {
            this.parent = parent;
            this.layout = layout;
            finish = Resources.Load<Material>("City/Surfaces/BoatRental");
            if (!finish) throw new InvalidOperationException("Missing boat rental station finish.");
        }

        private void Draw(string name, List<RuntimeMeshPlacement> placements, CityWetSurfaceKind response)
        {
            if (placements.Count == 0) return;
            GameObject host = RuntimePrimitiveFactory.CreateCombinedMeshes("Boat Rental " + name, parent, placements, Color.white);
            Renderer surface = host.GetComponent<Renderer>();
            surface.sharedMaterial = finish;
            CityWetSurfaceRegistry.Register(surface, response, Color.white);
        }

        // Whole imported objects can share their original GPU mesh, including repeated hull variants.
        private GameObject Single(string name, RuntimeMeshPlacement part, CityWetSurfaceKind response)
        {
            Renderer surface = Instance("Boat Rental " + name, parent, part, finish);
            CityWetSurfaceRegistry.Register(surface, response, Color.white);
            return surface.gameObject;
        }

        private static Renderer Instance(string name, Transform parent, RuntimeMeshPlacement part, Material material)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.transform.SetLocalPositionAndRotation(part.Center, part.Rotation);
            host.transform.localScale = part.Scale;
            host.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            var surface = host.AddComponent<MeshRenderer>();
            surface.sharedMaterial = material;
            return surface;
        }

        internal void Hut(Vector3 ground) => Single("Hut", kit.Place("Hut", ground, Quaternion.identity, Vector3.one), CityWetSurfaceKind.WeatheredTimber);

        internal void Hull(int ordinal, CitySeacoastBoatVariant variant, Vector3 ground, Quaternion facing)
        {
            var hull = kit.Place("Hull" + (int)variant, ground, facing, Vector3.one);
            var host = Single("Hull " + ordinal, hull, CityWetSurfaceKind.WeatheredTimber);
            host.AddComponent<MeshCollider>().sharedMesh = hull.Mesh;
            FootstepGround.Stamp(host.transform, FootstepGroundKind.Wood);
        }

        internal void Oar(Vector3 ground, Quaternion facing) =>
            Single("Oar", kit.Place("Oar", ground, facing, Vector3.one), CityWetSurfaceKind.WeatheredTimber);

        internal Renderer Bulb(Transform assembly, Vector3 at)
        {
            var bulb = kit.Place("Bulb", at, Quaternion.identity, Vector3.one);
            return Instance("Hut Lamp Bulb", assembly, bulb, CityNightResources.EmissiveMaterial);
        }

        // Only extend the hidden end into the surveyed sand. The existing top,
        // collision frame and navigable geometry stay at their planned coordinates.
        private float PileFoot(Vector3 centre, float bottom)
        {
            foreach (var beach in layout.Surfaces)
            {
                if (beach.Kind != CitySurfaceKind.Beach || centre.x < beach.WorldBounds.xMin ||
                    centre.x > beach.WorldBounds.xMax) continue;
                float bed = CitySeacoastSeaLayout.SampleSeabedTop(layout, beach, new Vector2(centre.x, centre.z));
                return Mathf.Min(bottom, bed - .30f);
            }
            return bottom;
        }

        internal static bool UsesShoreProfile(CitySeacoastPartDescriptor part) => part.Kind switch
        {
            CitySeacoastPartKind.Bench or CitySeacoastPartKind.PierBeam or CitySeacoastPartKind.FootbridgeRail
                or CitySeacoastPartKind.FootbridgeDeck or CitySeacoastPartKind.FootbridgePile
                or CitySeacoastPartKind.MouthBank or CitySeacoastPartKind.RottenPile => true,
            CitySeacoastPartKind.PierRail => part.StableId != "seacoast-pier-rail",
            CitySeacoastPartKind.Debris => part.StableId.StartsWith("seacoast-wrack-", StringComparison.Ordinal),
            _ => false
        };

        // Keep the same spatial batch, tint and surface response as each source part.
        internal void AppendShoreProfile(CitySeacoastPartDescriptor p, List<RuntimeMeshPlacement> pieces)
        {
            if (p.Kind == CitySeacoastPartKind.Debris)
            {
                // Broken tangles straddle the wrack line. Each fragment takes its
                // own footing on the sand instead of bridging hollows with a slab.
                for (int i = 0; i < 6; i++)
                {
                    float phase = p.Center.x * .81f + i * 2.4f;
                    float spread = Mathf.Sin(phase);
                    var centre = p.Center + p.Rotation * new Vector3(p.Size.x * (i - 2.5f) / 6f, 0,
                        spread * p.Size.z * .26f);
                    centre.y = CitySeacoastPlanner.SampleSandTop(layout, centre.x, centre.z) - .044f;
                    var size = new Vector3(p.Size.x * (.21f + .064f * spread), .20f,
                        p.Size.z * (.24f + .13f * Mathf.Cos(phase)));
                    pieces.Add(kit.Place("Ledge", centre, p.Rotation * Quaternion.Euler(0, spread * 27f, 0), size));
                }
                return;
            }
            if (p.Kind == CitySeacoastPartKind.RottenPile)
            {
                Vector3 up = p.Rotation * Vector3.up;
                float bottom = p.Center.y - up.y * p.Size.y * .5f;
                float extra = (bottom - PileFoot(p.Center, bottom)) / up.y;
                pieces.Add(kit.Place("SplitPile", p.Center - up * (extra * .5f), p.Rotation,
                    p.Size + Vector3.up * extra));
                return;
            }
            if (p.Kind == CitySeacoastPartKind.MouthBank)
            {
                pieces.Add(kit.Place("Revetment", p.Center, p.Rotation, p.Size));
                return;
            }
            if (p.Kind != CitySeacoastPartKind.Bench)
            {
                Add(Vector3.zero, p.Size);
                return;
            }
            if (p.Style == CitySeacoastStyle.Iron)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (p.Size.x * .5f - .065f);
                    Add(new Vector3(x, 0, 0), new Vector3(.085f, p.Size.y, .115f));
                    Add(new Vector3(x, -.175f, 0), new Vector3(.13f, .05f, p.Size.z));
                    Add(new Vector3(x, .15f, 0), new Vector3(.11f, .055f, p.Size.z + .05f));
                    Add(new Vector3(x, .30f, -.277f), new Vector3(.065f, .70f, .065f));
                    Add(new Vector3(x, .12f, -.15f), new Vector3(.065f, .07f, .27f));
                }
                return;
            }
            bool seat = p.Size.z > p.Size.y;
            Vector3 axis = seat ? Vector3.forward : Vector3.up;
            float pitch = Vector3.Dot(axis, p.Size) / 3f;
            for (int i = -1; i <= 1; i++)
                Add(axis * (i * pitch), p.Size - axis * (pitch * 2f + .012f));

            void Add(Vector3 offset, Vector3 size) =>
                pieces.Add(kit.Place("Coping", p.Center + p.Rotation * offset, p.Rotation, size));
        }

        internal bool Append(CitySeacoastPartDescriptor part, float sea)
        {
            Vector3 at = part.Center;
            Vector3 size = part.Size;
            switch (part.Kind)
            {
                case CitySeacoastPartKind.HutSign:
                    Single("Printed Sign", kit.Place("Sign", at, part.Rotation, size), CityWetSurfaceKind.PaintedSteel);
                    return true;
                case CitySeacoastPartKind.PierDeck:
                    pier.Add(kit.Place("Deck", at, part.Rotation, new Vector3(size.x/2.2f, size.y/.12f, size.z)));
                    return true;
                case CitySeacoastPartKind.PierPile:
                    float bottom = at.y - size.y*.5f, top = at.y + size.y*.5f;
                    bottom = PileFoot(at, bottom);
                    float tide = Mathf.Clamp(sea + .10f, bottom, top);
                    Pile("WetPile", bottom, tide);
                    Pile("Pile", tide, top);
                    if (part.StableId.EndsWith("-0", StringComparison.Ordinal))
                        pier.Add(kit.Place("Trestle", new Vector3(at.x + .96f, top - .295f, at.z),
                            Quaternion.identity, Vector3.one));
                    return true;
                case CitySeacoastPartKind.PierRail when part.StableId == "seacoast-pier-rail":
                    int bays = Mathf.Max(1, Mathf.FloorToInt((size.z + .7f)/2.4f));
                    float pitch = size.z / bays;
                    for (int bay = 0; bay < bays; bay++)
                    {
                        Vector3 midpoint = at + part.Rotation * Vector3.forward * ((bay+.5f)*pitch-size.z*.5f);
                        pier.Add(kit.Place("Rail", midpoint, part.Rotation, new Vector3(size.x/.08f, size.y/.10f, pitch-.006f)));
                    }
                    return true;
                case CitySeacoastPartKind.Slipway:
                    slip.Add(kit.Place("Slipway", at, part.Rotation, new Vector3(size.x/4f, size.y/.18f, size.z/1.70f)));
                    return true;
                default:
                    return false;
            }

            void Pile(string name, float low, float high)
            {
                if (high <= low) return;
                var centre = new Vector3(at.x,(low+high)*.5f,at.z);
                pier.Add(kit.Place(name, centre, part.Rotation, new Vector3(size.x/.26f, high-low, size.z/.26f)));
            }
        }

        // Shore solids stay plan-owned. These batches replace the corresponding
        // visible boxes and leave the original collision and navigation in place.
        internal void Shore(CitySeacoastPlan plan, ISet<string> replaced)
        {
            var frame = plan.Frame;
            if (plan.TryGetPart("seacoast-barge-deck", out var p))
            {
                foreach (var part in plan.Parts)
                    if (part.Kind == CitySeacoastPartKind.Barge) replaced.Add(part.StableId);
                var datum = new Vector3(p.Center.x, frame.SeaTopY, p.Center.z);
                var plates = Instance("Stranded plates", parent, kit.Place("BargePlate", datum, p.Rotation, Vector3.one),
                    RuntimePrimitiveFactory.DefaultMaterial);
                var ribs = Instance("Stranded frames", parent, kit.Place("BargeFrames", datum, p.Rotation, Vector3.one),
                    RuntimePrimitiveFactory.DefaultMaterial);
                RuntimePrimitiveFactory.SetColor(plates, CitySeacoastWorldBuilder.RustIron);
                RuntimePrimitiveFactory.SetColor(ribs, CitySeacoastWorldBuilder.Iron);
                // Shelving rock under the keel, sunk into the actual sea bed.
                var bed = new List<RuntimeMeshPlacement>();
                for (int n = -2; n <= 2; n++)
                    bed.Add(kit.Place("Ledge", datum + p.Rotation * new Vector3(n*2f,-2.57f,0),
                        p.Rotation, new Vector3(3.95f,3.78f,3.3f)));
                Stone("Barge shoal", bed);
            }

            if (layout.EastCove is not { } inlet) return;
            var ledges = new List<RuntimeMeshPlacement>();
            // All placements lie outside the walkable sand and shipping lanes.
            for (int i = 0; i < CitySeacoastPlan.CapeRocks; i++)
            {
                var foot = plan.CapeRock(i);
                Rock(foot.x, foot.z, foot.y, i, 1.1f);
                if (i % 3 != 0)
                    Rock(foot.x + 1.03f, foot.z + .56f, foot.y, i + 4, .61f);
            }
            Stone("Cape strata", ledges);
            ledges.Clear();
            for (int i = 0; i < 28; i++)
            {
                float x = inlet.Bounds.xMin + 32f + i * 1.54f;
                float z = inlet.ShoreZ(x) - .91f + Mathf.Cos(i * 1.64f) * 1.8f;
                Rock(x, z, inlet.SampleHeight(new Vector2(x,z)), i, .83f);
            }
            Stone("Cove strata", ledges);
            ledges.Clear();
            if (plan.Port is { } port)
            {
                for (int i = 0; i < 24; i++)
                    Rock(port.Origin.x - 25.87f, port.Origin.z + 1.5f + i*1.26f, port.Origin.y, i, .74f);
                Stone("Mole armour", ledges);
            }

            void Rock(float x, float z, float y, int i, float weight)
            {
                float span = weight * (2.58f + .87f*Mathf.Sin(i*1.77f));
                float high = weight * (.58f + .44f*Mathf.Cos(i*.81f));
                var centre = new Vector3(x, y + high - 2.15f, z);
                ledges.Add(kit.Place("Ledge", centre,
                    Quaternion.Euler(0f, i*71f, 0f), new Vector3(span, 5.1f, span*.93f)));
            }
        }

        private void Stone(string name, List<RuntimeMeshPlacement> pieces)
        {
            var tint = CityMountainBoundaryWorldBuilder.ForeRock;
            var host = RuntimePrimitiveFactory.CreateCombinedMeshes(name, parent, pieces, tint, false,
                CityMountainSurfaceAppearance.MetersPerTile, RuntimeWorldUvMode.BoxProjected);
            CityMountainSurfaceAppearance.ApplyCombined(host.GetComponent<Renderer>(), tint);
        }

        internal void FinishPier()
        {
            Draw("Pier", pier, CityWetSurfaceKind.WeatheredTimber);
            Draw("Slipway", slip, CityWetSurfaceKind.Sidewalk);
        }
    }
}
