using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed class CityDistrictBackdrop
    {
        internal enum Finish : byte { Tint, Soil, Rock }
        internal const int TexturedFormat = -2;
        internal static readonly Vector3Int Shared = new(0, 0, -1);
        private readonly Dictionary<Vector3Int, GameObject>[] visuals = { new(), new() };
        private readonly MeshCollider[,] supports = new MeshCollider[2, 2];

        internal System.Collections.IEnumerator Load(Transform city)
        {
            foreach (bool ridge in new[] { false, true })
            {
                var root = new GameObject(ridge ? "Distant Ridge" : "Distant City");
                root.transform.SetParent(city, false);
                int district = ridge ? 1 : 0;
                var groups = visuals[district];
                string file = (ridge ? "ridge" : "city") + ".backdrop";
                var load = Task.Run(() =>
                {
                    using var r = CitySectorArchive.Open(file);
                    int header = r.ReadInt32();
                    bool textured = header == TexturedFormat;
                    var meshes = new CitySectorMesh[textured ? r.ReadInt32() : header];
                    var tints = new Color[meshes.Length];
                    var finishes = new Finish[meshes.Length];
                    var owners = new Vector3Int[meshes.Length];
                    for (int i = 0; i < meshes.Length; i++)
                    {
                        owners[i] = r.ReadValue<Vector3Int>();
                        tints[i] = r.ReadValue<Color>();
                        if (textured) finishes[i] = (Finish)r.ReadByte();
                        meshes[i] = CitySectorMesh.Read(r);
                    }
                    return (meshes, tints, owners, finishes);
                });
                yield return load;
                var (meshes, tints, owners, finishes) = load.GetAwaiter().GetResult();
                for (int i = 0; i < meshes.Length; i++)
                {
                    string name = i == 0 ? "Road support" : i == 1 ? "Pavement support" : "Distant scenery";
                    var host = new GameObject(name);
                    if (!groups.TryGetValue(owners[i], out var group))
                    {
                        group = new GameObject(owners[i] == Shared ? "Shared routes and skyline" : "Sector " + owners[i]);
                        group.transform.SetParent(root.transform, false);
                        groups.Add(owners[i], group);
                    }
                    host.transform.SetParent(group.transform, false);
                    var mesh = meshes[i].Create(name);
                    host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
                    if (i <= 1)
                    {
                        var collider = host.AddComponent<MeshCollider>();
                        collider.sharedMesh = mesh;
                        supports[district, i] = collider;
                        if (i == 0) host.AddComponent<CityTrafficRoadSurface>();
                        FootstepGround.Stamp(host, i == 0 ? FootstepGroundKind.Concrete : FootstepGroundKind.Stone);
                    }
                    else
                    {
                        host.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var renderer = host.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
                        switch (finishes[i])
                        {
                            case Finish.Soil:
                                CityExteriorAppearance.ApplyGroundSurface(renderer, CityHillsidePerimeterSurface.ResidentialSoil);
                                break;
                            case Finish.Rock:
                                CityMountainSurfaceAppearance.ApplyPhysicalRidge(renderer, CityMountainBoundaryWorldBuilder.MidRock);
                                break;
                            default:
                                RuntimePrimitiveFactory.SetColor(renderer, tints[i]);
                                break;
                        }
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    yield return new CompositionStep("city_distant_surface", .1f);
                }
            }
        }

        internal void SectorReady(bool ridge, Vector3Int key, bool ready)
        {
            if (visuals[ridge ? 1 : 0].TryGetValue(key, out var group)) group.SetActive(!ready);
        }

        internal void DetailReady(bool ridge, bool ready)
        {
            if (ready) SectorReady(ridge, Shared, true);
            else foreach (var group in visuals[ridge ? 1 : 0].Values) group.SetActive(true);
        }

        internal bool HasRoadContact(bool ridge, Vector3 position, float radius)
        {
            int district = ridge ? 1 : 0;
            return Contact(position) && (radius <= 0f || Contact(position + Vector3.right * radius) &&
                Contact(position - Vector3.right * radius) && Contact(position + Vector3.forward * radius) &&
                Contact(position - Vector3.forward * radius));

            // A ray exactly on a triangle edge can miss in PhysX. Require support
            // on both sides of that edge at millimetre scale before advancing.
            bool Contact(Vector3 foot) => RayAt(foot) ||
                RayAt(foot - Vector3.right * .001f) && RayAt(foot + Vector3.right * .001f) ||
                RayAt(foot - Vector3.forward * .001f) && RayAt(foot + Vector3.forward * .001f);

            bool RayAt(Vector3 foot)
            {
                var ray = new Ray(foot + Vector3.up * 1.1f, Vector3.down);
                for (int i = 0; i < 2; i++)
                    if (supports[district, i] is { } mesh && mesh.Raycast(ray, out _, 2.5f)) return true;
                return false;
            }
        }
    }
}
