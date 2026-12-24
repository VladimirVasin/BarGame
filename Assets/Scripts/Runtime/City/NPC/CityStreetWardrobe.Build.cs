using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed partial class CityStreetWardrobe
    {
        // Both street skins consume the same immutable import. Read the FBX
        // channels once while loading. Body proportions and colours belong
        // to each wearer and never enter this cache.
        internal sealed class Part
        {
            internal readonly Vector3[] Points, Normals;
            internal readonly Vector4[] Tangents;
            internal readonly Vector2[] Uv;
            internal readonly int[] Triangles, UsedBones;
            internal readonly Matrix4x4[] Bind;
            internal readonly byte[] Counts;
            internal readonly BoneWeight1[] Weights;
            internal readonly Shape[] Shapes;

            internal sealed class Shape
            {
                internal readonly Vector3[] Point, Normal, Tangent;
                internal readonly bool Fixed;
                internal readonly float Weight;

                internal Shape(Mesh mesh, int index, bool tangent)
                {
                    string name = mesh.GetBlendShapeName(index);
                    Fixed = name.EndsWith(DefaultNpcBodyShape.SlimShapeName, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcBodyShape.ChubbyShapeName, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcBodyShape.BroadShapeName, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.AngularShape, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.FullShape, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.TransitShape, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.WhiskersShape, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.BeardShape, StringComparison.Ordinal) ||
                        name.EndsWith(DefaultNpcAppearance.StubbleShape, StringComparison.Ordinal);
                    Weight = mesh.GetBlendShapeFrameWeight(index, 0);
                    Point = new Vector3[mesh.vertexCount];
                    Normal = new Vector3[mesh.vertexCount];
                    Tangent = tangent ? new Vector3[mesh.vertexCount] : null;
                    mesh.GetBlendShapeFrameVertices(index, 0, Point, Normal, Tangent);
                }
            }

            internal Part(Mesh mesh)
            {
                Points = mesh.vertices;
                Normals = mesh.normals;
                Tangents = mesh.HasVertexAttribute(VertexAttribute.Tangent) ? mesh.tangents : null;
                Uv = mesh.uv;
                Triangles = mesh.triangles;
                Bind = mesh.bindposes;
                using var counts = mesh.GetBonesPerVertex();
                using var influences = mesh.GetAllBoneWeights();
                Counts = counts.ToArray();
                Weights = influences.ToArray();
                // First use order keeps the palette and offset deterministic.
                var used = new List<int>(Bind.Length);
                var seen = new bool[Bind.Length];
                foreach (var entry in Weights)
                {
                    int bone = entry.boneIndex;
                    if ((uint)bone >= (uint)Bind.Length) return;
                    if (seen[bone]) continue;
                    seen[bone] = true;
                    used.Add(bone);
                }
                UsedBones = used.ToArray();
                Shapes = new Shape[mesh.blendShapeCount];
                for (int i = 0; i < Shapes.Length; i++) Shapes[i] = new Shape(mesh, i, Tangents != null);
            }

            // Conservatively charge all three delta streams and array headers.
            internal long Bytes => 512L + Bind.Length * 68L + Triangles.Length * 4L + Points.Length * 49L +
                Weights.Length * 8L + (Shapes?.Length ?? 0) * (192L + Points.Length * 36L);
        }

        // One reusable assembly area per city, never accessed concurrently.
        // Capture and Publish run on Unity's thread. Assemble touches only
        // numeric buffers and joint indices, even if the wearer is recycled.
        internal sealed class Builder
        {
            private readonly List<(Part part, int jointStart, int shapeStart)> pieces = new();
            private readonly List<float> shapeWeights = new();
            private readonly List<int> jointIds = new(), ends = new(), rig = new();
            private readonly List<Matrix4x4> bind = new();
            private readonly Dictionary<(int, Matrix4x4), int> lookup = new();
            private readonly CityNpcLod.Palette<int> palette = new();
            private readonly Dictionary<Transform, int> ids = new();
            private readonly List<Transform> bones = new();
            private readonly List<(SkinnedMeshRenderer skin, int shape, Part.Shape channel, int start)> moving = new();
            private Vector3[] points, normals;
            private Vector4[] tangent;
            private Vector2[] uv;
            private byte[] counts;
            private BoneWeight1[] weights;
            private int[] indices, remap;
            private int vertices, influenceCount, saved, savedBones;
            private bool far, tangents;

            internal void Clear()
            {
                pieces.Clear();
                shapeWeights.Clear();
                jointIds.Clear();
                ends.Clear();
                ids.Clear();
                bones.Clear();
                moving.Clear();
            }

            internal bool Capture(CityStreetWardrobe model, bool distant)
            {
                Clear();
                far = distant;
                int total = 0;
                saved = savedBones = vertices = influenceCount = 0;
                foreach (var group in model.groups)
                {
                    foreach (var skin in group)
                    {
                        Mesh original = skin.sharedMesh;
                        var source = CityNpcLod.Read(distant ? CityNpcLod.Geometry(skin) : original);
                        var joints = skin.bones;
                        if (source.UsedBones == null || source.Counts.Length != source.Points.Length ||
                            joints.Length != source.Bind.Length) return false;
                        pieces.Add((source, jointIds.Count, shapeWeights.Count));
                        int first = jointIds.Count;
                        for (int i = 0; i < joints.Length; i++) jointIds.Add(0);
                        foreach (int index in source.UsedBones)
                        {
                            var joint = joints[index];
                            if (!joint) return false;
                            if (!ids.TryGetValue(joint, out int id))
                            {
                                id = bones.Count;
                                ids.Add(joint, id);
                                bones.Add(joint);
                            }
                            jointIds[first + index] = id;
                        }
                        for (int i = 0; i < source.Shapes.Length; i++)
                        {
                            var shape = source.Shapes[i];
                            if (!shape.Fixed) moving.Add((skin, i, shape, vertices));
                            shapeWeights.Add(shape.Fixed ? skin.GetBlendShapeWeight(i) / shape.Weight : 0f);
                        }
                        Grow(ref remap, joints.Length);
                        vertices += source.Points.Length;
                        if (vertices > ushort.MaxValue) return false;
                        total += source.Triangles.Length;
                        influenceCount += source.Weights.Length;
                        saved += original.vertexCount - source.Points.Length;
                    }
                    ends.Add(total);
                }
                if (influenceCount == 0) return false;
                tangents = pieces[0].part.Tangents != null;
                Grow(ref points, vertices);
                Grow(ref normals, vertices);
                if (tangents) Grow(ref tangent, vertices);
                Grow(ref uv, vertices);
                Grow(ref counts, vertices);
                Grow(ref weights, influenceCount);
                Grow(ref indices, total);
                return true;
            }

            private static void Grow<T>(ref T[] buffer, int size)
            {
                if (buffer == null || buffer.Length < size) buffer = new T[Mathf.NextPowerOfTwo(size)];
            }

            internal void Assemble()
            {
                Pack(far);
                // Some unusual origins share exact poses before translation.
                // Never expand their palette to force a merge.
                if (far && palette.Expanded) Pack(false);
            }

            private void Pack(bool merge)
            {
                rig.Clear();
                bind.Clear();
                lookup.Clear();
                palette.Clear();
                int vertex = 0, index = 0, weight = 0;
                foreach (var (part, jointStart, shapeStart) in pieces)
                {
                    Vector3 offset = default;
                    if (merge)
                        foreach (int i in part.UsedBones)
                            if (palette.TryOffset(jointIds[jointStart + i], part.Bind[i], out offset)) break;
                    foreach (int i in part.UsedBones)
                    {
                        int joint = jointIds[jointStart + i];
                        var pose = part.Bind[i];
                        int bone;
                        if (merge) bone = palette.Add(joint, pose, offset, out pose);
                        else if (!lookup.TryGetValue((joint, pose), out bone))
                        {
                            bone = rig.Count;
                            lookup.Add((joint, pose), bone);
                        }
                        if (bone == rig.Count)
                        {
                            rig.Add(joint);
                            bind.Add(pose);
                        }
                        remap[i] = bone;
                    }

                    part.Points.CopyTo(points, vertex);
                    part.Normals.CopyTo(normals, vertex);
                    if (tangents) part.Tangents.CopyTo(tangent, vertex);
                    part.Uv.CopyTo(uv, vertex);
                    part.Counts.CopyTo(counts, vertex);
                    for (int i = 0; i < part.Shapes.Length; i++)
                    {
                        float fraction = shapeWeights[shapeStart + i];
                        if (fraction == 0f) continue;
                        var shape = part.Shapes[i];
                        for (int j = 0; j < part.Points.Length; j++)
                        {
                            points[vertex + j] += fraction * shape.Point[j];
                            normals[vertex + j] += fraction * shape.Normal[j];
                            if (tangents) tangent[vertex + j] += (Vector4)(fraction * shape.Tangent[j]);
                        }
                    }
                    if (!offset.Equals(Vector3.zero))
                        for (int j = 0; j < part.Points.Length; j++) points[vertex + j] += offset;
                    foreach (int i in part.Triangles) indices[index++] = vertex + i;
                    foreach (var source in part.Weights)
                    {
                        var value = source;
                        value.boneIndex = remap[source.boneIndex];
                        weights[weight++] = value;
                    }
                    vertex += part.Points.Length;
                }
                savedBones = merge ? palette.Saved : 0;
            }

            internal void Publish(CityStreetWardrobe model)
            {
                var joints = new Transform[rig.Count];
                for (int i = 0; i < rig.Count; i++) joints[i] = bones[rig[i]];
                var mesh = new Mesh { name = far ? "Street body LOD" : "Street body" };
                mesh.SetVertices(points, 0, vertices);
                mesh.SetNormals(normals, 0, vertices);
                if (tangents) mesh.SetTangents(tangent, 0, vertices);
                mesh.SetUVs(0, uv, 0, vertices);
                mesh.bindposes = bind.ToArray();
                mesh.subMeshCount = ends.Count;
                int start = 0;
                for (int i = 0; i < ends.Count; i++)
                {
                    mesh.SetTriangles(indices, start, ends[i] - start, i, false);
                    start = ends[i];
                }
                using var sizes = new NativeArray<byte>(vertices, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                using var entries = new NativeArray<BoneWeight1>(influenceCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                NativeArray<byte>.Copy(counts, sizes, vertices);
                NativeArray<BoneWeight1>.Copy(weights, entries, influenceCount);
                mesh.SetBoneWeights(sizes, entries);
                mesh.RecalculateBounds();
                model.movingShapes.Clear();
                if (moving.Count > 0)
                {
                    var dp = new Vector3[vertices];
                    var dn = new Vector3[vertices];
                    var dt = tangents ? new Vector3[vertices] : null;
                    foreach (var (skin, index, channel, first) in moving)
                    {
                        int n = channel.Point.Length;
                        channel.Point.CopyTo(dp, first);
                        channel.Normal.CopyTo(dn, first);
                        channel.Tangent?.CopyTo(dt, first);
                        mesh.AddBlendShapeFrame("Part" + model.movingShapes.Count, channel.Weight, dp, dn, dt);
                        model.movingShapes.Add((skin, index));
                        Array.Clear(dp, first, n);
                        Array.Clear(dn, first, n);
                        if (dt != null) Array.Clear(dt, first, n);
                    }
                }
                if (far)
                {
                    model.reduced = mesh;
                    model.reducedBones = joints;
                    model.SavedVertices = saved;
                    model.SavedBones = savedBones;
                    model.PrepareSnapshot();
                }
                else
                {
                    model.full = mesh;
                    model.fullBones = joints;
                }
                if (!model.bound) model.Select(far);
            }
        }
    }
}
