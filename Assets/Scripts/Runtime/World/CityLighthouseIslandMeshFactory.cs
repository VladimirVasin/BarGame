using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Bakes the island plan into meshes for the unlit silhouette
    /// material. The island cannot use the shared combined-box
    /// factory: that one hard-wires the lit default material, and at
    /// the island's distance the scene's Exp2 fog would erase it —
    /// so the meshes are baked here with their light already painted
    /// in as vertex colour, one fixed key from above and the south,
    /// the way the mountain backdrop paints its ridges.
    /// </summary>
    internal static class CityLighthouseIslandMeshFactory
    {
        // Geometry comes from the same Blender survey as the near shore. Read
        // each imported mesh once, then batch the whole island with its own haze.
        private sealed class Profile
        {
            internal readonly Vector3[] Points;
            internal readonly int[] Indices;
            internal readonly float[] Shade;

            internal Profile(CityImportedMeshKit kit, string name)
            {
                var p = kit.Place(name, Vector3.zero, Quaternion.identity, Vector3.one);
                Points = p.Mesh.vertices;
                Indices = p.Mesh.triangles;
                var normals = p.Mesh.normals;
                Shade = new float[Points.Length];
                for (int i = 0; i < Points.Length; i++)
                {
                    Points[i] = p.Rotation * Vector3.Scale(Points[i], p.Scale);
                    Vector3 n = p.Rotation * normals[i];
                    Shade[i] = .90f + n.y * .17f - n.z * .12f - n.x * .08f;
                }
            }
        }

        public static Mesh CreateIslandMesh(
            string name,
            IReadOnlyList<CityLighthouseIslandPartDescriptor> parts,
            IReadOnlyList<Color> partColors)
        {
            if (parts == null)
            {
                throw new ArgumentNullException(nameof(parts));
            }

            if (partColors == null || partColors.Count != parts.Count)
            {
                throw new ArgumentException(
                    "One colour per part.",
                    nameof(partColors));
            }

            var vertices = new List<Vector3>(parts.Count * 24);
            var colors = new List<Color>(parts.Count * 24);
            var triangles = new List<int>(parts.Count * 36);

            var kit = new CityImportedMeshKit("City/BoatRental", "Hut");
            var rock = new Profile(kit, "Ledge");
            var course = new Profile(kit, "TowerCourse");
            var trim = new Profile(kit, "Coping");
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                bool outcrop = part.Kind == CityLighthouseIslandPartKind.Rock &&
                    !part.StableId.StartsWith("island-rock-deck", StringComparison.Ordinal);
                var profile = outcrop ? rock :
                    part.Kind == CityLighthouseIslandPartKind.TowerShaft ? course : trim;
                int offset = vertices.Count;
                for (int j = 0; j < profile.Points.Length; j++)
                {
                    Vector3 local = profile.Points[j];
                    vertices.Add(part.Center + part.Rotation * Vector3.Scale(part.Size, local));
                    float shade = profile.Shade[j] * part.Shade;
                    if (outcrop) shade *= Mathf.Lerp(.53f, 1f, Mathf.InverseLerp(-.25f,.26f,local.y));
                    var color = partColors[i] * shade;
                    color.a = 1;
                    colors.Add(color);
                }
                foreach (int index in profile.Indices) triangles.Add(offset + index);
            }

            var mesh = new Mesh
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (vertices.Count > ushort.MaxValue)
            {
                mesh.indexFormat =
                    UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// An open cone shell for a light beam: apex ring at the
        /// local origin, mouth at +Z. uv.x runs 0 at the lantern to
        /// 1 at the mouth so the beam shader can fade the light out
        /// along its own length.
        /// </summary>
        public static Mesh CreateBeamCone(
            string name,
            float length,
            float startRadius,
            float endRadius,
            int segments)
        {
            if (segments < 3)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(segments),
                    "A cone needs at least three segments.");
            }

            int ringVertexCount = segments + 1;
            var vertices = new List<Vector3>(ringVertexCount * 2);
            var normals = new List<Vector3>(ringVertexCount * 2);
            var uvs = new List<Vector2>(ringVertexCount * 2);
            var triangles = new List<int>(segments * 6);

            for (int ring = 0; ring < 2; ring++)
            {
                float z = ring == 0 ? 0f : length;
                float radius = ring == 0 ? startRadius : endRadius;
                for (int step = 0; step <= segments; step++)
                {
                    float angle =
                        step / (float)segments * Mathf.PI * 2f;
                    vertices.Add(new Vector3(
                        Mathf.Cos(angle) * radius,
                        Mathf.Sin(angle) * radius,
                        z));
                    normals.Add(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle),
                        (startRadius-endRadius)/length).normalized);
                    uvs.Add(new Vector2(
                        ring,
                        step / (float)segments));
                }
            }

            for (int step = 0; step < segments; step++)
            {
                int near = step;
                int far = ringVertexCount + step;
                triangles.Add(near);
                triangles.Add(far);
                triangles.Add(near + 1);
                triangles.Add(near + 1);
                triangles.Add(far);
                triangles.Add(far + 1);
            }

            var mesh = new Mesh
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
