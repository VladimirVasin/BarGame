using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Editor
{
    internal static class CityBackdropBake
    {
        // Weld the exact contact vertices. Only the far visual model is clustered;
        // both banks quantize against the same world-space grid.
        private sealed class Batch
        {
            private readonly Dictionary<Vector3, int> map = new();
            private readonly List<Vector3> positions = new();
            private readonly List<int> indices = new();
            private readonly HashSet<(int, int, int)> triangles = new();
            internal void Add(Vector3 a, Vector3 b, Vector3 c)
            {
                if (a.Equals(b) || a.Equals(c) || b.Equals(c)) return;
                int first = Index(a), second = Index(b), last = Index(c);
                if (!triangles.Add((first, second, last))) return;
                indices.Add(first); indices.Add(second); indices.Add(last);
            }
            private int Index(Vector3 p)
            {
                if (map.TryGetValue(p, out int index)) return index;
                index = positions.Count; map.Add(p, index); positions.Add(p); return index;
            }
            internal void Write(BinaryWriter w, CityDistrictBackdrop.Finish finish = CityDistrictBackdrop.Finish.Tint)
            {
                var mesh = new Mesh { indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                try
                {
                    mesh.SetVertices(positions); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals();
                    if (finish == CityDistrictBackdrop.Finish.Soil)
                        RuntimePrimitiveFactory.ApplyWorldUvs(mesh, CityExteriorAppearance.GroundTextureTileSize,
                            RuntimeWorldUvMode.XZPlanar, Vector3.zero);
                    else if (finish == CityDistrictBackdrop.Finish.Rock)
                        RuntimePrimitiveFactory.ApplyWorldUvs(mesh, CityMountainSurfaceAppearance.MetersPerTile,
                            RuntimeWorldUvMode.BoxProjected, Vector3.zero);
                    CitySectorMesh.Write(w, mesh);
                }
                finally { UnityEngine.Object.Destroy(mesh); }
            }
        }

        internal static void Write(CityWorldResult world, CityBankStreaming banks, string file)
        {
            var road = new Batch(); var pavement = new Batch();
            var scenery = new Dictionary<(Vector3Int sector, Color32 tint, CityDistrictBackdrop.Finish finish), Batch>();
            var owners = banks.ExportSectorOwners();
            var properties = new MaterialPropertyBlock();
            foreach (var renderer in world.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                bool ground = renderer.name.StartsWith("Ground sector ", StringComparison.Ordinal);
                bool building = renderer.bounds.size.y >= 3f && renderer.GetComponentInParent<CityBuildingAssetRegistry>(true) != null;
                bool river = world.RiverRoot != null && renderer.transform.IsChildOf(world.RiverRoot.transform);
                bool slope = renderer.name == "Terraced ground and courts" || renderer.name == "Shared residential hillside";
                bool cemeteryRock = renderer.name.StartsWith(CityMountainBoundaryDefinition.CemeteryRim + " Chunk ",
                    StringComparison.Ordinal);
                if (!ground && !building && !river && !slope && !cemeteryRock) continue;
                var contact = ground && renderer.name.EndsWith(" roadway", StringComparison.Ordinal) ? road :
                    ground && renderer.name.EndsWith(" footway", StringComparison.Ordinal) ? pavement : null;
                Vector3Int sector = CityDistrictBackdrop.Shared;
                for (var node = renderer.transform; node != null; node = node.parent)
                    if (owners.TryGetValue(node, out var key)) { sector = key; break; }
                var points = mesh.vertices;
                var coarse = new Vector3[points.Length];
                var matrix = renderer.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector3 p = points[i] = matrix.MultiplyPoint3x4(points[i]);
                    coarse[i] = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y * 2f) * .5f, Mathf.Round(p.z));
                }
                Material[] materials = renderer.sharedMaterials;
                for (int slot = 0; slot < mesh.subMeshCount && slot < materials.Length; slot++)
                {
                    var material = materials[slot]; if (material == null) continue;
                    renderer.GetPropertyBlock(properties, slot);
                    if (properties.isEmpty) renderer.GetPropertyBlock(properties);
                    Color tint = properties.HasColor("_BaseColor") ? properties.GetColor("_BaseColor") :
                        material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.gray;
                    var finish = cemeteryRock ? CityDistrictBackdrop.Finish.Rock :
                        slope && slot == 0 ? CityDistrictBackdrop.Finish.Soil : CityDistrictBackdrop.Finish.Tint;
                    Color32 key = new Color(Mathf.Round(tint.r * 7) / 7f, Mathf.Round(tint.g * 7) / 7f,
                        Mathf.Round(tint.b * 7) / 7f, 1f);
                    if (!scenery.TryGetValue((sector, key, finish), out var batch))
                        scenery.Add((sector, key, finish), batch = new Batch());
                    var indices = mesh.GetTriangles(slot);
                    for (int j = 0; j < indices.Length; j += 3)
                    {
                        int a = indices[j], b = indices[j + 1], c = indices[j + 2];
                        batch.Add(coarse[a], coarse[b], coarse[c]); contact?.Add(points[a], points[b], points[c]);
                    }
                }
            }
            using var output = File.Create(file);
            CitySectorArchive.WriteRecord(output, w =>
            {
                w.Write(CityDistrictBackdrop.TexturedFormat);
                w.Write(scenery.Count + 2);
                WriteBatch(road, CityDistrictBackdrop.Shared, Color.gray, CityDistrictBackdrop.Finish.Tint);
                WriteBatch(pavement, CityDistrictBackdrop.Shared, Color.gray, CityDistrictBackdrop.Finish.Tint);
                foreach (var pair in scenery)
                    WriteBatch(pair.Value, pair.Key.sector, pair.Key.tint, pair.Key.finish);

                void WriteBatch(Batch batch, Vector3Int sector, Color tint, CityDistrictBackdrop.Finish finish)
                {
                    w.WriteValue(sector);
                    w.WriteValue(tint);
                    w.Write((byte)finish);
                    batch.Write(w, finish);
                }
            });
        }
    }
}
