using System;
using UnityEngine;

namespace BarPromenade
{
    // The direction enum remains the audio/logging contract. Several distinct
    // thresholds share a direction, including the apartment and the warehouse.
    internal enum DoorView
    {
        BarIn, BarOut, MarketIn, MarketOut, StreetIn, StreetOut, FlatIn, FlatOut,
        ChurchIn, ChurchOut, MotherIn, MotherOut, PawnIn, PawnOut, HallIn, HallOut,
        TheaterIn, TheaterOut, WarehouseIn
    }

    [Serializable]
    internal sealed class DoorShot
    {
        [Serializable] private sealed class Catalog { public DoorShot[] shots = null; }
        private static DoorShot[] views;
        public string id, motion;
        public Vector3 grip;
        public float height, width, hinge, spindle, swing, finish, eye, lens, roll;
        public int triangles;
        internal string Resource => "DoorShots/" + id;

        internal static DoorShot Get(DoorView view)
        {
            if (views == null)
            {
                var catalog = JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("DoorShots/Catalog").text);
                var ordered = new DoorShot[Enum.GetValues(typeof(DoorView)).Length];
                foreach (DoorShot shot in catalog.shots)
                {
                    int index = (int)Enum.Parse<DoorView>(shot.id);
                    if (ordered[index] != null || shot.grip.y <= 0f || shot.grip.z <= 0f ||
                        shot.height <= shot.grip.y || Mathf.Abs(shot.grip.x) >= shot.width * .5f ||
                        shot.finish <= DoorTransitionTimeline.DoorOpenStartTime ||
                        shot.finish >= DoorTransitionTimeline.FadeOutStartTime)
                        throw new InvalidOperationException("Invalid doorway " + shot.id);
                    ordered[index] = shot;
                }
                if (Array.IndexOf(ordered, null) >= 0) throw new InvalidOperationException("Incomplete door catalog");
                views = ordered;
            }
            return views[(int)view];
        }

        internal static DoorView Route(string source, string destination, DoorTransitionDirection direction)
        {
            // Map entry and diagnostic travel may have no physical source.
            return destination switch
            {
                SceneIds.BarInterior => DoorView.BarIn,
                SceneIds.SupermarketInterior => DoorView.MarketIn,
                SceneIds.StairwellInterior => direction == DoorTransitionDirection.ExitApartment
                    ? DoorView.FlatOut : DoorView.StreetIn,
                SceneIds.HomeInterior => DoorView.FlatIn,
                SceneIds.ChurchInterior => DoorView.ChurchIn,
                SceneIds.MothersHouseInterior => DoorView.MotherIn,
                SceneIds.AlpineVillage => DoorView.MotherOut,
                SceneIds.PawnshopInterior => DoorView.PawnIn,
                SceneIds.CityHallInterior => DoorView.HallIn,
                SceneIds.TheaterInterior => DoorView.TheaterIn,
                SceneIds.CombatTest => DoorView.WarehouseIn,
                SceneIds.City => source switch
                {
                    SceneIds.BarInterior => DoorView.BarOut,
                    SceneIds.SupermarketInterior => DoorView.MarketOut,
                    SceneIds.StairwellInterior => DoorView.StreetOut,
                    SceneIds.ChurchInterior => DoorView.ChurchOut,
                    SceneIds.PawnshopInterior => DoorView.PawnOut,
                    SceneIds.CityHallInterior => DoorView.HallOut,
                    SceneIds.TheaterInterior => DoorView.TheaterOut,
                    _ => Preview(direction)
                },
                _ => throw new ArgumentException("Unregistered door to " + destination)
            };
        }

        internal static DoorView Preview(DoorTransitionDirection direction) => direction switch
        {
            DoorTransitionDirection.EnterBar => DoorView.BarIn,
            DoorTransitionDirection.ExitBar => DoorView.BarOut,
            DoorTransitionDirection.EnterBuilding => DoorView.StreetIn,
            DoorTransitionDirection.ExitBuilding => DoorView.StreetOut,
            DoorTransitionDirection.EnterApartment => DoorView.FlatIn,
            DoorTransitionDirection.ExitApartment => DoorView.FlatOut,
            DoorTransitionDirection.EnterChurch => DoorView.ChurchIn,
            DoorTransitionDirection.ExitChurch => DoorView.ChurchOut,
            DoorTransitionDirection.EnterPawnshop => DoorView.PawnIn,
            DoorTransitionDirection.ExitPawnshop => DoorView.PawnOut,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };

        // These two existing facades lack a projecting grip. Use the exact
        // moving hardware from the insert, retaining the FBX unit conversion.
        internal void MountGrip(Transform parent, Vector3 sill, Quaternion outward)
        {
            var host = new GameObject(id + " Hardware").transform;
            host.SetParent(parent, false);
            host.SetPositionAndRotation(sill, outward);
            var template = Resources.Load<GameObject>(Resource);
            var properties = new MaterialPropertyBlock();
            foreach (var source in template.GetComponentsInChildren<MeshRenderer>())
            {
                if (!source.name.StartsWith("Grip_", StringComparison.Ordinal)) continue;
                var gripPart = UnityEngine.Object.Instantiate(source, host, false);
                gripPart.name = source.name;
                gripPart.transform.localScale = source.transform.lossyScale;
                gripPart.transform.localRotation = source.transform.rotation;
                gripPart.transform.localPosition = source.transform.position;
                Finish(gripPart, properties, host);
            }
            if (host.childCount == 0) throw new InvalidOperationException("Missing grip " + id);
        }

        internal void Build(Transform parent, out Transform leaf, out Transform handle, GameObject template = null)
        {
            template ??= Resources.Load<GameObject>(Resource);
            if (!template) throw new InvalidOperationException("Missing door " + id);
            var model = UnityEngine.Object.Instantiate(template, parent, false);
            leaf = new GameObject("Door Pivot").transform;
            leaf.SetParent(parent, false);
            leaf.localPosition = new Vector3(hinge, 0f, 0f);
            handle = new GameObject("Handle Pivot").transform;
            handle.SetParent(leaf, false);
            handle.localPosition = new Vector3(spindle - hinge, grip.y, grip.z);
            var block = new MaterialPropertyBlock();
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (part.name.StartsWith("Grip_", StringComparison.Ordinal)) part.transform.SetParent(handle, true);
                else if (part.name.StartsWith("Leaf_", StringComparison.Ordinal)) part.transform.SetParent(leaf, true);
                Finish(part, block, parent);
            }
            if (leaf.childCount < 2 || handle.childCount == 0)
                throw new InvalidOperationException("Missing moving door parts " + id);
        }

        private void Finish(Renderer part, MaterialPropertyBlock block, Transform frame)
        {
            string[] tokens = part.name.Split('_');
            if (tokens.Length != 3 || !ColorUtility.TryParseHtmlString("#" + tokens[2], out Color tint))
                throw new InvalidOperationException("Invalid door finish " + part.name);
            part.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            block.Clear();
            bool metal = tokens[1] == "Metal", glass = tokens[1] == "Pane";
            if (!glass)
            {
                var kind = metal ? StairwellSurfaceKind.DoorPaint : StairwellSurfaceKind.DirtyWood;
                block.SetTexture("_BaseMap", StairwellSurfaceAppearance.GetTexture(kind));
                block.SetVector("_BaseMap_ST", new Vector4(.78f, .78f, 0f, 0f));
                tint *= metal ? 1.48f : 1.8f;
                tint.a = 1f;
            }
            block.SetColor("_BaseColor", tint);
            block.SetColor("_Color", tint);
            block.SetFloat("_Smoothness", glass ? .65f : metal ? .43f : .22f);
            block.SetFloat("_Metallic", metal ? .35f : 0f);
            if (tokens[0] == "Grip") HandContactFinish.Grip(part, block, frame, grip, motion);
            part.SetPropertyBlock(block);
        }
    }
}
