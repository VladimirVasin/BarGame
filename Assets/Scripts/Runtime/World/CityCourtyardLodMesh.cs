using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal static class CityCourtyardLodMesh
    {
        // The Blender kit's chamfered_box has a horizontal cap inset by the
        // same distance on both axes. Its outer ring is one inset lower/higher.
        // Collapse just those corner pairs, never neighbouring planks or bars.
        internal static Mesh Reduce(Mesh source, Transform part, Dictionary<(Mesh, int, Vector3), Mesh> cache)
        {
            Vector3 up = part.InverseTransformDirection(Vector3.up);
            int axis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? 0 : 1;
            if (Mathf.Abs(up.z) > Mathf.Abs(up[axis])) axis = 2;
            Vector3 scale = part.lossyScale;
            var key = (source, axis, scale);
            if (!cache.TryGetValue(key, out var result))
            {
                result = CollapseRims(source, axis, scale);
                cache.Add(key, result);
            }
            return result;
        }

        private static Mesh CollapseRims(Mesh source, int up, Vector3 scale)
        {
            Vector3[] vertices = source.vertices;
            int[] indices = source.triangles;
            // FBX corners are split by normal and UV. Move all copies together,
            // retaining the original face attributes and the two support planes.
            var ends = new HashSet<Vector3>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                if (Mathf.Abs((a[up] - b[up]) * scale[up]) > .00001f ||
                    Mathf.Abs((b[up] - c[up]) * scale[up]) > .00001f) continue;
                ends.Add(a);
                ends.Add(b);
                ends.Add(c);
            }
            if (ends.Count == 0) return source;
            var replacements = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                Check(a, b);
                Check(b, c);
                Check(c, a);
            }
            if (replacements.Count == 0) return source;
            for (int i = 0; i < vertices.Length; i++)
                if (replacements.TryGetValue(vertices[i], out var corner)) vertices[i] = corner;
            int count = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (vertices[a].Equals(vertices[b]) || vertices[b].Equals(vertices[c]) ||
                    vertices[c].Equals(vertices[a])) continue;
                indices[count++] = a;
                indices[count++] = b;
                indices[count++] = c;
            }
            if (count == 0 || count >= indices.Length) return source;
            Mesh result = Object.Instantiate(source);
            result.vertices = vertices;
            result.SetTriangles(indices, 0, count, 0);
            return result;

            void Check(Vector3 first, Vector3 second)
            {
                Vector3 delta = Vector3.Scale(first - second, scale);
                float inset = Mathf.Abs(delta[up]);
                if (inset < .0005f || inset > .0181f ||
                    Mathf.Abs(Mathf.Abs(delta[(up + 1) % 3]) - inset) > .00001f ||
                    Mathf.Abs(Mathf.Abs(delta[(up + 2) % 3]) - inset) > .00001f) return;
                bool cap = ends.Contains(first);
                if (cap == ends.Contains(second)) return;
                Vector3 corner = cap ? second : first;
                corner[up] = cap ? first[up] : second[up];
                replacements[first] = replacements[second] = corner;
            }
        }
    }
}
