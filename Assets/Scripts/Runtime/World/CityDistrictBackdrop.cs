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

        internal System.Collections.IEnumerator Load(Transform city, CityLayout layout)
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
                            // In the existing archive the unpainted shared lower-city batch
                            // combines road and footway. Keep the exact contact meshes separate.
                            case Finish.Tint when !ridge && owners[i] == Shared && tints[i] == Color.white:
                                RuntimePrimitiveFactory.ApplyWorldUvs(mesh, CityExteriorAppearance.RoadTextureTileSize,
                                    RuntimeWorldUvMode.XZPlanar, Vector3.zero);
                                CityExteriorAppearance.ApplyRoadSurface(renderer);
                                break;
                            default:
                                RuntimePrimitiveFactory.SetColor(renderer, tints[i]);
                                break;
                        }
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    yield return new CompositionStep("city_distant_surface", .1f);
                }
                if (!ridge)
                {
                    BuildSkyline(groups[Shared].transform, layout);
                    yield return new CompositionStep("city_distant_skyline", .1f);
                }
            }
        }

        // The backdrop bake only sees readable meshes. Keep the imported walls behind its
        // window bands until the lower city takes over, without loading any building prefabs.
        private static void BuildSkyline(Transform parent, CityLayout layout)
        {
            var lots = layout.BuildingMasses;
            var vertices = new List<Vector3>(lots.Count * 80);
            var indices = new List<int>(lots.Count * 128);
            var rim = new Vector3[8];
            var cap = new Vector3[8];
            foreach (BuildingLot lot in lots)
            {
                if (!lot.IsOrdinaryBuilding) continue;
                var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                foreach (var part in CityBuildingAssetProvider.GetSilhouetteBounds(lot.District, lot.BuildingVariant))
                {
                    var center = pose.TransformPoint(part.center);
                    float top = center.y + part.extents.y;
                    float bottom = center.y - part.extents.y - (part.min.y < .1f ? .8f : 0f);
                    float bevel = Mathf.Min(.16f, Mathf.Min(part.extents.x, part.extents.z) * .25f);
                    var right = pose.Rotation * Vector3.right;
                    var forward = pose.Rotation * Vector3.forward;
                    center.y = top - bevel;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        var x = corner == 0 || corner == 3 ? -right : right;
                        var z = corner < 2 ? -forward : forward;
                        var edge = center + x * part.extents.x + z * part.extents.z;
                        int k = corner * 2;
                        rim[k] = edge - (corner % 2 == 0 ? z : x) * bevel;
                        rim[k + 1] = edge - (corner % 2 == 0 ? x : z) * bevel;
                        var inset = (Vector3.up - x - z) * bevel;
                        cap[k] = rim[k] + inset;
                        cap[k + 1] = rim[k + 1] + inset;
                    }
                    var down = Vector3.down * (center.y - bottom);
                    for (int i = 0; i < rim.Length; i++)
                    {
                        int j = (i + 1) % rim.Length;
                        Quad(rim[i] + down, rim[i], rim[j], rim[j] + down);
                        Quad(rim[i], cap[i], cap[j], rim[j]);
                    }
                    int start = vertices.Count;
                    vertices.AddRange(cap);
                    for (int i = 2; i < cap.Length; i++)
                    {
                        indices.Add(start); indices.Add(start + i); indices.Add(start + i - 1);
                    }
                }
            }
            if (vertices.Count == 0) return;
            var host = new GameObject("Distant building masses");
            host.transform.SetParent(parent, false);
            var mesh = new Mesh { name = host.name };
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            const CityFringeYardSurfaceKind masonry = CityFringeYardSurfaceKind.Masonry;
            RuntimePrimitiveFactory.ApplyWorldUvs(mesh, CityFringeYardSurfaceAppearance.GetRecipe(masonry).MetersPerTile,
                RuntimeWorldUvMode.BoxProjected, Vector3.zero);
            mesh.UploadMeshData(true);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            CityFringeYardSurfaceAppearance.ApplyCombined(renderer, masonry, new Color(.46f, .44f, .40f));

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
                indices.Add(n); indices.Add(n + 2); indices.Add(n + 3);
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
