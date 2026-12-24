using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BarPromenade
{
    // Fixed-metre FBX assemblies. Mesh scale includes the importer's root correction.
    internal static class CityWatchKit
    {
        private static GameObject model;
        private static Transform[] groups;
        private static readonly string[] Orders =
        {
            "ПОРЯДОК НАЧИНАЕТСЯ\nС ТЕБЯ",
            "ОКНА НА НОЧЬ\nЗАКРЫВАТЬ",
            "ПОСТОРОННИХ В ДОМ\nНЕ ВПУСКАТЬ",
            "О НАРУШЕНИЯХ\nСООБЩАТЬ В УПРАВЛЕНИЕ",
            "МЫ ЗНАЕМ\nСВОИХ СОСЕДЕЙ"
        };

        internal static Transform Place(Transform parent, string group)
        {
            if (!model)
            {
                model = Resources.Load<GameObject>("City/EastExit/CityWatchKit3D");
                groups = model.GetComponentsInChildren<Transform>(true);
            }
            Transform source = Array.Find(groups, t => t.name == group);
            if (!source) throw new InvalidOperationException("Missing watch kit part " + group);
            Transform part = UnityEngine.Object.Instantiate(source, parent, false);
            part.name = group;
            part.SetLocalPositionAndRotation(Vector3.zero, source.rotation);
            part.localScale = source.lossyScale;
            foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>())
            {
                string role = renderer.name.Substring(renderer.name.LastIndexOf('_') + 1);
                if (role is "Ink" or "Crimson" or "Paper" or "Shade" or "Glow")
                {
                    renderer.sharedMaterial = role == "Glow" ? CityNightResources.EmissiveMaterial :
                        CityPortAssetProvider.GetSurfaceMaterial("Plaster");
                    var block = new MaterialPropertyBlock();
                    Color pigment = role switch
                    {
                        "Ink" => new Color32(48,42,36,255),
                        "Crimson" => new Color32(164,64,54,255),
                        "Paper" => new Color32(244,224,185,255),
                        "Shade" => new Color32(175,138,99,255),
                        _ => new Color(.83f,.89f,.78f) * 1.8f
                    };
                    block.SetColor("_BaseColor",pigment.linear);
                    block.SetColor("_Color",pigment.linear);
                    renderer.SetPropertyBlock(block);
                    if (group == "Booth" && role == "Glow")
                        CityNightGlowRegistry.Register(renderer, pigment.linear);
                    continue;
                }
                renderer.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(role);
                if (role.StartsWith("Steel",StringComparison.Ordinal) || role == "Roof")
                    CityWetSurfaceRegistry.Register(renderer,CityWetSurfaceKind.PaintedSteel);
            }
            return part;
        }

        internal static Transform Mount(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var mount = new GameObject(name).transform;
            mount.SetParent(parent,false);
            mount.SetLocalPositionAndRotation(position,rotation);
            return mount;
        }

        internal static IEnumerator Build(Transform owner, CityGameRoot city, bool ridge)
        {
            var root = Mount(owner,"Municipal watch",Vector3.zero, Quaternion.identity);
            var plan = CityWatchPlan.ForLayout(city.Layout);
            var sites = Array.FindAll(plan.Towers, s => s.Ridge == ridge);
            if (sites.Length != 0)
                yield return root.gameObject.AddComponent<CityEastWatch>().BuildStreet(city,sites);
            var posts = new List<CityMilitaryPost>();
            foreach (var site in plan.Posts)
            {
                if (site.Ridge != ridge) continue;
                var station = Mount(root, "Guard post " + site.Index,site.Position,site.Facing);
                var booth = Place(station,"Booth");
                Box(0,-.128f,0,2.26f,.256f,2.06f);
                Box(0,1.2f,-.95f,2.20f,2.4f,.10f);
                Box(0,2.48f,.15f,2.50f,.16f,2.60f);
                Box(0,2.25f,.95f,2.2f,.30f,.10f);
                Box(0,.4f,-.70f,1.98f,.8f,.4f);
                Box(-.79f,.26f,-.32f,.36f,.52f,.36f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Box(s*.825f,1.05f,.99f,.55f,2.10f,.18f);
                    Box(s*1.05f,.625f,0,.10f,1.25f,1.80f);
                    Box(s*1.05f,2.145f,0,.10f,.51f,1.80f);
                    Box(s*1.05f,1.57f,-.18f,.075f,.64f,.049f);
                    foreach (float edge in new[]{-.785f,.785f})
                        Box(s*1.05f,1.57f,edge,.10f,.64f,.23f);
                }
                var lamp = booth.Find("Bulb").gameObject.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.color = new Color(.79f,.88f,.8f);
                lamp.range = 3.6f;
                lamp.intensity = 1.5f;
                CityNightSiteLightRegistry.Register(lamp, 1.5f, 1.5f, null);
                lamp.shadows = LightShadows.None;
                posts.Add(new CityMilitaryPost(site.Index,booth.Find("Door").position,site.Facing));
                yield return new CompositionStep("guard_post", .923f);

                void Box(float x,float y,float z,float width,float height,float depth)
                {
                    var box = station.gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(x,y,z);
                    box.size = new Vector3(width,height,depth);
                }
            }
            yield return root.gameObject.AddComponent<CityMilitaryDuty>().Build(city,ridge,posts.ToArray());
        }

        internal static void BuildOutlook(Transform frame, CityLayout layout, Rect window)
        {
            if (!CityWatchPlan.Applies(layout)) return;
            var plan = CityWatchPlan.ForLayout(layout);
            var sites = Array.FindAll(plan.Towers, s => s.Ridge && window.Overlaps(s.Bounds));
            var root = Mount(frame,"Summit watch",Vector3.zero,Quaternion.identity);
            if (sites.Length != 0)
                RuntimeComposition.RunSynchronously(root.gameObject.AddComponent<CityEastWatch>().BuildStreet(null, sites));
            foreach (var site in plan.Posts)
                if (site.Ridge && window.Overlaps(site.Bounds))
                    Place(Mount(root,"Guard post " + site.Index,site.Position,site.Facing),"Booth");
        }

        internal static bool HasHorn(Vector2Int cell) => (cell.x, cell.y) is
            (0,2) or (4,3) or (3,9) or (7,8) or (9,6) or (11,0) or (12,8)
            or (1,5) or (3,6) or (2,11) or (8,11) or (8,2) or (12,5)
            or (-23,-2) or (-21,-5) or (-23,-8) or (22,-2) or (21,-8) or (22,-5) or (40,-21);

        // The panel gables have a sealed opening and a downpipe on the centreline.
        // Reserve the same clear vertical strip for the box, cable and horn.
        internal static Vector3 HornMount(Vector2Int cell, Bounds wall, out bool shortFeed)
        {
            // Keep the complete assembly between bands on panels, above ducts on factories.
            var (height, offset, compact) = (cell.x, cell.y) switch
            {
                (11,0) or (8,2) or (12,5) or (9,6) or (7,8) or (12,8) or (8,11) => (4.94f, 1.85f, true),
                (4,3) or (1,5) or (3,6) => (5.46f, 0f, true),
                (-23,-2) or (-23,-8) => (4.94f, 0f, false), // exposed pipes at plinth height
                _ => (4.24f, 0f, false)
            };
            shortFeed = compact;
            return new Vector3(wall.max.x, height, wall.center.z + offset);
        }

        // Back sheet of the cabin, outboard of the ladder and opposite the rotating lamp.
        internal static readonly Vector3 TowerPlate = new(.96f, 10.51f, -1.53f);
        internal static bool TowerHorn(CityWatchPlan.Site site) => site.Index is 3 or 4;

        // The blank gable is the right-hand wall of the authored prototype.
        // Select individual lots. Avoid shopfronts, landmarks, house doors and balcony windows.
        internal static void Dress(CityBuildingAssetRegistry registry, CityLayout layout, BuildingLot lot)
        {
            if (!CityWatchPlan.Applies(layout)) return;
            var cell = lot.Cell;
            int use = (cell.x,cell.y) switch
            {
                (0,8) or (2,3) or (4,8) or (8,3) or (10,9) or (12,6) or (-21,-4) or (21,-5) => 1,
                (1,11) or (2,6) or (5,9) or (8,10) or (11,6) or (10,1) or (12,2)
                    or (-21,-3) or (21,-6) or (23,-8) => 2,
                _ when HasHorn(cell) => 3,
                (0,6) or (3,0) or (5,8) or (9,5) or (12,1) or (10,10) or (11,3)
                    or (-21,-6) or (23,-6) => 4,
                _ => 0
            };
            if (use == 0) return;
            foreach (var face in registry.FacadeAttachments)
            {
                if (face.Side != "Right") continue;
                Bounds wall = face.LocalBounds;
                Transform At(string label, float y, float along = 0) =>
                    Mount(registry.transform,label,new Vector3(wall.max.x,y,wall.center.z + along), Quaternion.Euler(0,90,0));
                int seed = Mathf.Abs(cell.x * 13 + cell.y * 7);
                if (use <= 2)
                {
                    bool large = use == 1;
                    var print = At("Municipal print",large ? Mathf.Min(wall.max.y-2.2f,5.2f) : 1.74f);
                    Caption(print,large,seed);
                    if (!large) Place(At("Petitions",1.26f, .89f),"Mailbox");
                    Place(At("Overpaint",1.48f,-1.77f),"Patch");
                }
                else
                {
                    bool shortFeed = false;
                    Vector3 point = use == 3 ? HornMount(cell, wall, out shortFeed)
                        : new Vector3(wall.max.x, 4.24f, wall.center.z);
                    Place(At("Supply", point.y - (shortFeed ? 1.5f : 3.6f), point.z - wall.center.z),
                        shortFeed ? "ShortConduit" : "Conduit");
                    var mount = Mount(registry.transform,"Street fixture",point,Quaternion.Euler(0,90,0));
                    if (use == 3) Place(mount,"Horn");
                    else
                    {
                        var bracket = Place(mount,"CameraMount");
                        var pivot = Mount(mount,"Slew",mount.InverseTransformPoint(bracket.Find("Pivot").position),Quaternion.identity);
                        Place(pivot,"CameraHead");
                        pivot.gameObject.AddComponent<CityWatchCamera>().Initialize(seed);
                    }
                }
                break;
            }
            if (use != 2 || lot.District != CityDistrictKind.Residential) return;
            foreach (var pane in registry.WindowSlots)
                if (pane.Side == "Rear" && pane.LocalCenter.y < 3 && pane.OpeningKind == CityBuildingOpeningKind.Window)
                {
                    var location = pane.LocalCenter;
                    foreach (var face in registry.FacadeAttachments)
                        if (face.Side == "Rear") location.z = face.LocalBounds.min.z;
                    Place(Mount(registry.transform,"Window grille",location,Quaternion.Euler(0,180,0)),"Bars");
                    break;
                }
        }

        private static void Caption(Transform host, bool large, int seed)
        {
            string group = large ? "Portrait" : "Poster";
            var panel = Place(host,group);
            var anchor = panel.Find(group + "Caption");
            var text = Mount(host,"Notice",host.InverseTransformPoint(anchor.position),Quaternion.Euler(0,180,0))
                .gameObject.AddComponent<TextMeshPro>();
            text.font = CemeteryPlaqueFont.Get();
            text.color = new Color32(42,32,29,255);
            text.text = Orders[large ? seed % 2 * 4 : 1 + seed % 3];
            text.alignment = TextAlignmentOptions.Center;
            text.fontStyle = FontStyles.Bold;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta = large ? new Vector2(2.52f,.76f) : new Vector2(.71f,.21f);
            text.fontSize = 1;
            var size = text.GetPreferredValues();
            var bounds = text.rectTransform.sizeDelta;
            text.fontSize = .94f * Mathf.Min(bounds.x / size.x,bounds.y / size.y);
        }
    }
}
