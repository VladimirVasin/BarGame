using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    public sealed class CemeteryEngravingWorkshop
    {
        public const string StableId = "cemetery-engraver";
        public const string ResourcePath = "City/Engraver/Workshop";
        public Vector3 Origin { get; }
        public Quaternion Rotation { get; }
        public Rect Footprint { get; }
        public Rect Reservation { get; }
        public Rect OutsideRack { get; }
        public Vector3 Approach => Origin + Rotation * new Vector3(0f, 0f, -3.25f);

        internal CemeteryEngravingWorkshop(Vector3 origin, Quaternion rotation)
        {
            Origin = origin;
            Rotation = rotation;
            Footprint = Ground(-2.25f, 2.25f, -1.9f, 1.9f);
            Reservation = Ground(-2.6f, 2.6f, -4.15f, 2.25f);
            OutsideRack = Ground(1.04f, 1.92f, -2.88f, -2.08f);
        }

        // The gate frame is always cardinal.
        private Rect Ground(float left, float right, float front, float back)
        {
            Vector3 a = Origin + Rotation * new Vector3(left, 0f, front);
            Vector3 b = Origin + Rotation * new Vector3(right, 0f, back);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z),
                Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }

        private static readonly ConditionalWeakTable<CityLayout, CemeteryEngravingWorkshop> Sites = new();
        public static CemeteryEngravingWorkshop ForLayout(CityLayout layout) =>
            Sites.GetValue(layout, city => CityCemeteryPlanner.Create(city)?.Workshop);

        // The film needs the same visible surfaces, without the city's physics
        // or night-light registrations. COL_ proxies share faces with the art.
        internal static Transform CreateShell(Transform parent, bool gameplay)
        {
            var shell = UnityEngine.Object.Instantiate(Resources.Load<GameObject>(ResourcePath), parent, false);
            var surface = Resources.Load<Material>(ResourcePath);
            var glass = Resources.Load<Material>("Pawnshop/Materials/PawnshopGlass");
            if (!surface || !glass) throw new InvalidOperationException("Missing engraver surface or glass.");
            foreach (var renderer in shell.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name.StartsWith("COL_", StringComparison.Ordinal))
                {
                    renderer.enabled = false;
                    if (!gameplay) continue;
                    var bounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var box = renderer.gameObject.AddComponent<BoxCollider>();
                    box.center = bounds.center;
                    box.size = bounds.size;
                    if (renderer.name == "COL_Floor")
                        FootstepGround.Stamp(box.gameObject, FootstepGroundKind.Concrete);
                }
                else if (renderer.name == "Glass")
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.sharedMaterial = glass;
                }
                else if (renderer.name == "Lens")
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                    if (gameplay) CityNightGlowRegistry.Register(renderer, new Color(.76f, .84f, .85f));
                }
                else renderer.sharedMaterial = surface;
            }

            return shell.transform;
        }

        internal void Build(Transform parent)
        {
            var site = new GameObject(StableId).transform;
            site.SetParent(parent, false);
            site.SetLocalPositionAndRotation(Origin, Rotation);
            var shell = CreateShell(site, gameplay: true);
            var source = CityPedestrianHandProps.FindSocket(shell, "ANCHOR_Lamp");
            var aim = CityPedestrianHandProps.FindSocket(shell, "ANCHOR_Needle");
            var fixture = new GameObject("Engraver Task Light").transform;
            fixture.SetParent(site, false);
            fixture.SetPositionAndRotation(source.position, Quaternion.LookRotation(aim.position - source.position));
            var light = fixture.gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(.82f, .92f, .97f);
            light.range = 1.83f;
            light.spotAngle = 114f;
            light.innerSpotAngle = 68f;
            light.shadows = LightShadows.None;
            var halo = fixture.gameObject.AddComponent<CityLightHalo>();
            halo.Initialize(CityNightResources.AtmosphereMaterial, .042f, .12f,
                new Color(.72f, .84f, .92f, .15f), new Color(.7f, .82f, .86f, .04f));
            CityNightSiteLightRegistry.Register(light, .36f, .24f, halo);
            site.gameObject.AddComponent<CemeteryEngraver>().Configure(shell);
        }
    }
}
