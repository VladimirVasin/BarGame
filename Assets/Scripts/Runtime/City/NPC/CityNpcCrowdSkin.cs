using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Animation data shared by instances of the same set of worn surfaces.
    /// No pose or body selection is part of the geometry key. Each vertex
    /// references up to four joints and a sparse run of authored morphs.
    /// </summary>
    internal sealed class CityNpcCrowdSkin
    {
        internal readonly struct Surface
        {
            internal readonly SkinnedMeshRenderer Source;
            internal readonly Mesh Geometry;
            internal readonly Vector4 Pigment;

            internal Surface(SkinnedMeshRenderer source, Vector4 pigment, Mesh geometry = null)
            {
                Source = source;
                Geometry = geometry ? geometry : source.sharedMesh;
                Pigment = pigment;
            }
        }

        internal readonly struct Delta
        {
            internal readonly Vector4 Position, Normal, Tangent;
            internal Delta(Vector3 p, Vector3 n, Vector3 t, int shape)
            {
                Position = new Vector4(p.x, p.y, p.z, shape);
                Normal = n;
                Tangent = t;
            }
        }

        private readonly (int part, int index, Matrix4x4 bind)[] joints;
        private readonly (int part, int index, float inverse)[] shapes;
        internal readonly Mesh Geometry;
        private List<Delta> deltas;
        internal IReadOnlyList<Delta> Deltas => deltas;
        internal GraphicsBuffer Morphs { get; private set; }
        internal int WeightOffset => 1 + 3 * joints.Length;
        internal int Stride => WeightOffset + (shapes.Length + 3) / 4;
        internal int SavedBones { get; }

        // Construction runs serially on the main thread. Mesh.Set* copies
        // its slice, so the next section can reuse the same staging channels.
        private sealed class Scratch
        {
            internal Vector3[] Points, Normals;
            internal Vector4[] Tangent, Joint, Influence;
            internal Vector2[] Uv, Morph;
            internal Color[] Tint;
            internal int[] Triangles, Remap;
            internal List<Delta> Available;

            internal void Prepare(int count, int indices)
            {
                if (Points == null || Points.Length < count)
                {
                    int capacity = Mathf.NextPowerOfTwo(count);
                    Points = new Vector3[capacity];
                    Normals = new Vector3[capacity];
                    Tangent = new Vector4[capacity];
                    Joint = new Vector4[capacity];
                    Influence = new Vector4[capacity];
                    Uv = new Vector2[capacity];
                    Morph = new Vector2[capacity];
                    Tint = new Color[capacity];
                }
                else
                {
                    Array.Clear(Joint, 0, count);
                    Array.Clear(Influence, 0, count);
                    Array.Clear(Morph, 0, count);
                }
                if (Triangles == null || Triangles.Length < indices)
                    Triangles = new int[Mathf.NextPowerOfTwo(indices)];
            }
        }

        private static Scratch scratch;
        internal static void ClearScratch() => scratch = null;

        internal CityNpcCrowdSkin(List<Surface> surfaces)
        {
            int count = 0, indices = 0;
            foreach (var surface in surfaces)
            {
                count += surface.Geometry.vertexCount;
                indices += (int)surface.Geometry.GetIndexCount(0);
            }

            var bones = new List<(int, int, Matrix4x4)>();
            var palette = new CityNpcLod.Palette<Transform>();
            int unmerged = 0;
            var weights = new List<(int, int, float)>();
            var buffer = scratch ??= new Scratch();
            buffer.Prepare(count, indices);
            deltas = buffer.Available ?? new List<Delta>(count * 2);
            buffer.Available = null;
            deltas.Clear();
            if (deltas.Capacity < count * 2) deltas.Capacity = count * 2;
            var points = buffer.Points;
            var normals = buffer.Normals;
            var tangents = buffer.Tangent;
            var uv = buffer.Uv;
            var tint = buffer.Tint;
            var joint = buffer.Joint;
            var influence = buffer.Influence;
            var morph = buffer.Morph;
            var triangles = buffer.Triangles;
            int vertex = 0, index = 0;

            for (int part = 0; part < surfaces.Count; part++)
            {
                var surface = surfaces[part];
                var source = CityNpcLod.Read(surface.Geometry);
                int length = source.Points.Length;
                source.Points.CopyTo(points, vertex);
                source.Normals.CopyTo(normals, vertex);
                if (source.Tangents != null) source.Tangents.CopyTo(tangents, vertex);
                else Array.Clear(tangents, vertex, length);
                source.Uv.CopyTo(uv, vertex);
                foreach (int i in source.Triangles) triangles[index++] = vertex + i;

                var poses = source.Bind;
                if (buffer.Remap == null || buffer.Remap.Length < poses.Length)
                    buffer.Remap = new int[poses.Length];
                else Array.Clear(buffer.Remap, 0, poses.Length);
                var rows = buffer.Remap;
                var counts = source.Counts;
                var entries = source.Weights;
                var rig = surface.Source.bones;
                Vector3 origin = default;
                foreach (int bone in source.UsedBones)
                    if (rig[bone] && palette.TryOffset(rig[bone], poses[bone], out origin)) break;
                int cursor = 0;
                for (int i = 0; i < length; i++)
                {
                    int dst = vertex + i;
                    points[dst] += origin;
                    tint[dst] = surface.Pigment;
                    for (int k = 0; k < counts[i]; k++)
                    {
                        var entry = entries[cursor++];
                        int bone = entry.boneIndex;
                        if (rows[bone] == 0)
                        {
                            unmerged++;
                            int row = palette.Add(rig[bone], poses[bone], origin, out var pose);
                            rows[bone] = 1 + row * 3;
                            if (row == bones.Count) bones.Add((part, bone, pose));
                        }
                        joint[dst][k] = rows[bone];
                        influence[dst][k] = entry.weight;
                    }
                }

                if (source.Shapes.Length > 0)
                {
                    // Transpose one source at a time, without a managed list
                    // and backing array for every vertex of a new outfit.
                    int channels = source.Shapes.Length;
                    int first = weights.Count;
                    for (int shape = 0; shape < channels; shape++)
                        weights.Add((part, shape, 1f / source.Shapes[shape].Weight));
                    for (int i = 0; i < length; i++)
                    {
                        int start = deltas.Count;
                        for (int shape = 0; shape < channels; shape++)
                        {
                            var frame = source.Shapes[shape];
                            Vector3 p = frame.Point[i], n = frame.Normal[i], t = frame.Tangent?[i] ?? default;
                            if (p.sqrMagnitude + n.sqrMagnitude + t.sqrMagnitude > 0f)
                                deltas.Add(new Delta(p, n, t, first + shape));
                        }
                        morph[vertex + i] = new Vector2(start, deltas.Count - start);
                    }
                }
                vertex += length;
            }
            joints = bones.ToArray();
            SavedBones = unmerged - joints.Length;
            shapes = weights.ToArray();
            Geometry = new Mesh { name = "Street skin template" };
            Geometry.SetVertices(points, 0, count);
            Geometry.SetNormals(normals, 0, count);
            Geometry.SetTangents(tangents, 0, count);
            Geometry.SetColors(tint, 0, count);
            Geometry.SetUVs(0, uv, 0, count);
            Geometry.SetUVs(1, joint, 0, count);
            Geometry.SetUVs(2, influence, 0, count);
            Geometry.SetUVs(3, morph, 0, count);
            Geometry.SetTriangles(triangles, 0, indices, 0, true, 0);
        }

        internal void Upload()
        {
            Geometry.UploadMeshData(true);
            // Metal requires a valid binding even for rigid surfaces.
            if (deltas.Count == 0) deltas.Add(default);
            Morphs = new GraphicsBuffer(GraphicsBuffer.Target.Structured, deltas.Count, 12 * sizeof(float));
            Morphs.SetData(deltas);
            if (scratch != null && deltas.Capacity <= 131072) scratch.Available = deltas;
            deltas = null;
        }

        /// <summary>Bindings are instance-local. Every template uses the exact
        /// joint transforms, body, face, grips and corrective weights of its wearer.</summary>
        internal sealed class Pose
        {
            private readonly CityNpcCrowdSkin template;
            private readonly Transform[] bones;
            private readonly SkinnedMeshRenderer[] sources;
            internal readonly Vector4[] Rows;
            internal int Revision { get; private set; }

            internal Pose(CityNpcCrowdSkin template, List<Surface> parts)
            {
                this.template = template;
                Rows = new Vector4[template.Stride];
                sources = new SkinnedMeshRenderer[parts.Count];
                for (int i = 0; i < parts.Count; i++) sources[i] = parts[i].Source;
                bones = new Transform[template.joints.Length];
                int previous = -1;
                Transform[] rig = null;
                for (int i = 0; i < bones.Length; i++)
                {
                    var joint = template.joints[i];
                    if (previous != joint.part)
                    {
                        previous = joint.part;
                        rig = sources[previous].bones;
                    }
                    bones[i] = rig[joint.index];
                }
            }

            internal void Sample(Matrix4x4 worldToLocal, Vector4 tile)
            {
                bool changed = Write(0, tile);
                for (int i = 0; i < bones.Length; i++)
                {
                    Matrix4x4 matrix = worldToLocal * bones[i].localToWorldMatrix * template.joints[i].bind;
                    changed |= Write(i * 3 + 1, matrix.GetRow(0));
                    changed |= Write(i * 3 + 2, matrix.GetRow(1));
                    changed |= Write(i * 3 + 3, matrix.GetRow(2));
                }
                for (int i = 0; i < template.shapes.Length; i += 4)
                {
                    Vector4 weights = default;
                    for (int j = 0; j < 4 && i + j < template.shapes.Length; j++)
                    {
                        var shape = template.shapes[i + j];
                        weights[j] = sources[shape.part].GetBlendShapeWeight(shape.index) * shape.inverse;
                    }
                    changed |= Write(template.WeightOffset + i / 4, weights);
                }
                if (changed) Revision++;
            }

            private bool Write(int index, Vector4 value)
            {
                if (Rows[index].Equals(value)) return false;
                Rows[index] = value;
                return true;
            }
        }
    }
}
