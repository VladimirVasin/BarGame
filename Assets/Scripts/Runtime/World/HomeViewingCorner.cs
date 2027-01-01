using System;
using UnityEngine;
using Surface = BarPromenade.HomeSurfaceKind;

namespace BarPromenade
{
    // One set of metre UVs for the room. The film uses the same finish recipes
    // without taking any dependency on calendar state or living-room physics.
    internal static class HomeViewingCorner
    {
        internal static void Build(HomeApartmentDressing dressing, Transform bedding,
            HomeOcclusionRegistry occlusion, bool includeBalcony)
        {
            BuildModel(dressing, "ViewingCorner", "Home Viewing Corner", null, null, false);
            BuildModel(dressing, "Household", "Home Household", bedding, occlusion, includeBalcony);
        }

        private static void BuildModel(HomeApartmentDressing dressing, string asset, string title,
            Transform bedding, HomeOcclusionRegistry occlusion, bool includeBalcony)
        {
            var model = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Home/" + asset),
                dressing.transform, false);
            model.name = title;
            // The doorway shot can take the actual day-specific hall meshes
            // with it, without keeping the kitchen, bed or balcony alive.
            Transform entry = null;
            Transform fridge = bedding ? dressing.GetComponentInChildren<HomeRefrigeratorView>(true).DoorLeaf : null;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = renderer.name;
                int day = name[1] - '0';
                // Film furniture D<first>_Finish and household D<first><last>Zone_Finish.
                int split = name.IndexOf('_');
                int last = split == 2 ? 7 : name[2] - '0';
                if (day < 1 || day > last || last > 7)
                    throw new InvalidOperationException("Invalid apartment calendar mesh " + name);
                string zone = split == 2 ? "" : name.Substring(3, split - 3);
                string key = name.Substring(split + 1, name.IndexOf("__", StringComparison.Ordinal) - split - 1);
                if (zone == "Balcony" && !includeBalcony)
                {
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                // Mesh vertices are in room metres. Preserve the closed pose as
                // magnets join the moving leaf and linen joins the sleep group.
                string group = null;
                if (zone == "Entry")
                {
                    if (!entry)
                    {
                        entry = new GameObject("Home Entry Household").transform;
                        entry.SetParent(dressing.transform, false);
                    }
                    renderer.transform.SetParent(entry, true);
                }
                else if (zone is "LeftSlipper" or "RightSlipper")
                {
                    renderer.transform.SetParent(SlipperRoot(dressing.transform, zone), true);
                }
                else if (zone == "Fridge")
                {
                    renderer.transform.SetParent(fridge, true);
                    group = HomeInteriorWorldBuilder.RefrigeratorOccluderId;
                }
                else if (zone == "Bed")
                {
                    renderer.transform.SetParent(bedding, true);
                    group = HomeInteriorWorldBuilder.BedOccluderId;
                }
                else if (zone == "Table") group = HomeInteriorWorldBuilder.TableOccluderId;
                if (group != null && occlusion != null && occlusion.TryGetGroup(group, out _))
                    occlusion.AddRenderers(group, renderer);
                if (zone == "Room" && key == "Kilim")
                {
                    Bounds rug = renderer.bounds;
                    renderer.gameObject.AddComponent<FootstepGroundOverlay>().Initialize(
                        FootstepGroundKind.Carpet, new[] { new RuntimeOrientedBox(
                            rug.center, Quaternion.identity, rug.size) });
                }
                var (kind, chart) = ApplyFinish(renderer, key, block);
                if (zone == "BedsideLamp")
                    dressing.BedsideShade = renderer;
                else if (key is not ("Green" or "Amber" or "Glass" or "Brass"))
                    dressing.RegisterSurface(renderer, kind, split != 2 || day == 1, chart);
                dressing.RegisterRange(renderer.gameObject, day, last);
            }
        }

        // The household FBX stores each sole, footbed and strap in sole-local
        // metres. Instantiate only those pieces when leaving home in slippers.
        internal static Transform CreateWornSlippers(Transform player)
        {
            var pair = new GameObject("Worn Slippers").transform;
            pair.SetParent(player, false);
            var block = new MaterialPropertyBlock();
            var household = Resources.Load<GameObject>("Home/Household");
            foreach (var part in household.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = part.name;
                if (!name.StartsWith("D17LeftSlipper_", StringComparison.Ordinal) &&
                    !name.StartsWith("D17RightSlipper_", StringComparison.Ordinal)) continue;
                int split = name.IndexOf('_');
                string zone = name.Substring(3, split - 3);
                var copy = UnityEngine.Object.Instantiate(part, SlipperRoot(pair, zone), false);
                // As at home, bake the imported parent axes into each part before
                // rotating the sole. The resource itself lives at world origin.
                copy.transform.SetLocalPositionAndRotation(part.transform.position, part.transform.rotation);
                copy.transform.localScale = part.transform.lossyScale;
                string key = name.Substring(split + 1, name.IndexOf("__", StringComparison.Ordinal) - split - 1);
                ApplyFinish(copy, key, block);
            }
            return pair;
        }

        private static Transform SlipperRoot(Transform parent, string zone)
        {
            Transform shoe = parent.Find(zone);
            if (shoe) return shoe;
            shoe = new GameObject(zone).transform;
            shoe.SetParent(parent, false);
            return shoe;
        }

        private static (Surface, string) ApplyFinish(MeshRenderer renderer, string key, MaterialPropertyBlock block)
        {
            var (kind, tint, chart) = Finish(key);
            // The film exposes these finishes to an active CRT. At home they
            // are seen in grazing window light even on the darkest day.
            if (key is "Velour" or "Seat" or "Veneer" or "WalnutCase" or "Paper")
                tint = new Color(tint.r * 1.23f, tint.g * 1.23f, tint.b * 1.23f);
            HomeSurfaceAppearance.Apply(renderer, kind, SurfaceProjection.BoxXY, tint);
            renderer.GetPropertyBlock(block);
            float scale = 1f / HomeSurfaceAppearance.GetRecipe(kind).MetersPerTile;
            block.SetVector("_BaseMap_ST", new Vector4(scale, scale, 0f, 0f));
            if (key is "Green" or "Amber" or "Glass")
                block.SetFloat("_Smoothness", key == "Glass" ? .76f : .61f);
            renderer.SetPropertyBlock(block);
            return (kind, chart);
        }

        internal static (Surface, Color, string) Finish(string key) => key switch
        {
            "Kilim" => (Surface.Rug, new Color(.501f, .216f, .156f), null),
            "Oilcloth" => (Surface.RoomLaminate, new Color(.60f, .55f, .379f), null),
            "Glaze" => (Surface.Enamel, new Color(.226f, .393f, .377f), null),
            "Tin" => (Surface.PaintedMetal, new Color(.215f, .352f, .337f), null),
            "Ivory" => (Surface.Enamel, new Color(.714f, .676f, .544f), null),
            "Terra" => (Surface.Enamel, new Color(.529f, .248f, .141f), null),
            "Leaf" => (Surface.Concrete, new Color(.264f, .397f, .173f), null),
            "Moss" => (Surface.RoomUpholstery, new Color(.29f, .305f, .173f), null),
            "Ochre" => (Surface.BedLinen, new Color(.63f, .432f, .224f), null),
            "Teal" => (Surface.BedLinen, new Color(.261f, .415f, .394f), null),
            "Curtain" => (Surface.BedLinen, new Color(.65f, .604f, .47f), null),
            "Glass" => (Surface.Enamel, new Color(.219f, .267f, .265f), null),
            "Graphite" => (Surface.PaintedMetal, new Color(.168f, .162f, .142f), null),
            "Vent" => (Surface.PaintedMetal, new Color(.076f, .071f, .061f), null),
            "Deck" => (Surface.PaintedMetal, new Color(.368f, .354f, .312f), null),
            "LampRecord" => (Surface.Enamel, new Color(.255f, .08f, .061f), null),
            "WalnutCase" => (Surface.RoomWood, new Color(.334f, .195f, .126f), null),
            "Leak" => (Surface.Concrete, new Color(.143f, .13f, .084f), null),
            "Plaster" => (Surface.Concrete, new Color(.276f, .247f, .202f), null),
            "Oak" => (Surface.DarkWood, new Color(.246f, .161f, .111f), null),
            "Veneer" => (Surface.RoomWood, new Color(.384f, .236f, .149f), null),
            "Shadow" => (Surface.DarkWood, new Color(.104f, .09f, .076f), null),
            "Seat" => (Surface.Upholstery, new Color(.39f, .238f, .197f), "Home Sofa Sunken Cushion"),
            "Velour" => (Surface.RoomUpholstery, new Color(.345f, .184f, .165f), null),
            "Braid" => (Surface.RoomUpholstery, new Color(.24f, .124f, .083f), null),
            "Linen" => (Surface.BedLinen, new Color(.341f, .334f, .256f), null),
            "Paper" => (Surface.CeilingPlaster, new Color(.584f, .527f, .411f), null),
            "Brass" => (Surface.PaintedMetal, new Color(.431f, .311f, .19f), null),
            "Iron" => (Surface.PaintedMetal, new Color(.437f, .421f, .349f), null),
            "Oxide" => (Surface.PaintedMetal, new Color(.224f, .173f, .117f), null),
            "Bin" => (Surface.Enamel, new Color(.11f, .123f, .114f), null),
            "Green" => (Surface.Enamel, new Color(.091f, .263f, .178f), null),
            "Amber" => (Surface.Enamel, new Color(.269f, .154f, .074f), null),
            _ => throw new InvalidOperationException("Unknown apartment finish " + key)
        };
    }
}
