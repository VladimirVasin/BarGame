using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Builds the single-sided, subdivided sheet a water shader displaces.
    ///
    /// The river used to be a stretched <see cref="PrimitiveType.Cube"/>,
    /// which is eight vertices: there is nowhere for a wave to go. This
    /// emits a grid instead, at a metre pitch coarse enough to stay cheap
    /// and fine enough that a two-metre wave reads as a curve rather than
    /// a fold.
    ///
    /// Only the top face is emitted. The old box's sides and underside
    /// were never visible - the quay walls cover the sides and nothing
    /// ever looks up through a river - and a transparent surface that
    /// carries its own back faces sorts against itself for nothing.
    ///
    /// Vertices carry no UVs. The water shader derives them from world
    /// position, which is what keeps a segment boundary invisible: two
    /// adjacent sheets agree on the wave and on the ripple because both
    /// are functions of where they are, not of how they were cut. It is
    /// also why this factory serves the sea as well as the river,
    /// though their footprints are nothing alike.
    ///
    /// No property block is written, for the same reason
    /// <see cref="RuntimePrimitiveFactory.CreateMaterialBox"/> writes
    /// none: the material is shared and driven whole, by night factor and
    /// rain intensity, and a block would shadow that.
    /// </summary>
    internal static class CityWaterSurfaceFactory
    {
        /// <summary>
        /// The grid pitch, in metres. At the default `10 m` channel this
        /// is ten quads across - enough for the wave, and small enough
        /// that a segment costs a few hundred triangles rather than a few
        /// thousand. The `640x360` composite cannot resolve better.
        /// </summary>
        internal const float SurfacePitch = 1.0f;

        /// <summary>
        /// Headroom the renderer bounds reserve above and below the flat
        /// sheet for the shader's vertical displacement. Kept a good
        /// margin above the shader's authored wave height so tuning the
        /// wave never silently reintroduces culling pops. Raised from
        /// `0.25` when the sea got its real swell: the tallest summed
        /// crest is now `0.20 * 1.73 = 0.346 m`, and the clearances
        /// that actually cap it are the pier deck's underside
        /// (`SeaTopY + 0.60`) above and the shore shelf (`0.15` under
        /// the surface, protected by the shader's shore fade) below.
        /// </summary>
        internal const float CrestAllowance = 0.45f;

        private const int MinimumSpans = 1;

        /// <summary>
        /// One sloped water sheet spanning <paramref name="bounds"/>,
        /// its top running from <paramref name="southTopY"/> at
        /// <c>bounds.yMin</c> to <paramref name="northTopY"/> at
        /// <c>bounds.yMax</c>.
        /// </summary>
        internal static GameObject CreateSlopedSurface(
            string name,
            Transform parent,
            Rect bounds,
            float southTopY,
            float northTopY,
            Material sharedMaterial,
            Func<Vector2, float> sampleTop = null,
            float surfacePitch = SurfacePitch,
            Func<float, float> shoreOffset = null,
            bool shiftNorth = false)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (sharedMaterial == null)
            {
                throw new ArgumentNullException(nameof(sharedMaterial));
            }

            if (!(bounds.width > 0f) || !(bounds.height > 0f))
            {
                throw new ArgumentException(
                    "A water surface needs a positive footprint.",
                    nameof(bounds));
            }

            if (!(surfacePitch > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(surfacePitch));
            }

            int columns = Mathf.Max(MinimumSpans,
                Mathf.RoundToInt(bounds.width / surfacePitch));
            int rows = Mathf.Max(MinimumSpans,
                Mathf.RoundToInt(bounds.height / surfacePitch));
            GameLog.Debug(
                "city",
                "water_surface",
                GameLog.Field("name", name),
                GameLog.Field("columns", columns),
                GameLog.Field("rows", rows));
            var vertices = new Vector3[(columns + 1) * (rows + 1)];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[columns * rows * 6];
            Vector2[] shoreUvs = shoreOffset == null ? null : new Vector2[vertices.Length];
            var profile = shoreOffset == null ? null : new Vector2[columns + 1];
            if (profile != null)
                for (int i = 0; i <= columns; i++)
                {
                    float x = Mathf.Lerp(bounds.xMin, bounds.xMax, (float)i / columns);
                    profile[i] = new Vector2(shoreOffset(x), (shoreOffset(x + .05f) - shoreOffset(x - .05f)) / .1f);
                }

            // Local space is centred on the footprint so the renderer's
            // bounds stay symmetric and the transform reads as the patch
            // it is. World position - which the shader wants - comes back
            // out through the object-to-world matrix.
            Vector3 origin = new Vector3(
                bounds.center.x,
                (southTopY + northTopY) * 0.5f,
                bounds.center.y);
            for (int row = 0; row <= rows; row++)
            {
                float alongZ = (float)row / rows;
                float z = Mathf.Lerp(bounds.yMin, bounds.yMax, alongZ);
                float topY = Mathf.Lerp(southTopY, northTopY, alongZ);
                for (int column = 0; column <= columns; column++)
                {
                    float x = Mathf.Lerp(
                        bounds.xMin,
                        bounds.xMax,
                        (float)column / columns);
                    int index = row * (columns + 1) + column;
                    float worldZ = z;
                    if (profile != null)
                    {
                        shoreUvs[index] = profile[column];
                        worldZ += profile[column].x * (shiftNorth ? 1f : 1f - alongZ);
                    }
                    float sampledTop = sampleTop != null
                        ? sampleTop(new Vector2(x, worldZ))
                        : topY;
                    vertices[index] = new Vector3(x, sampledTop, worldZ) - origin;

                    // Flat up, not the slope's true normal. The shader
                    // replaces this wholesale with the analytic wave
                    // normal; what matters here is only that the sheet
                    // faces the sky, and a fall of a couple of metres
                    // over the whole river is not a tilt anybody sees.
                    normals[index] = Vector3.up;
                }
            }

            int triangle = 0;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int southWest = row * (columns + 1) + column;
                    int southEast = southWest + 1;
                    int northWest = southWest + columns + 1;
                    int northEast = northWest + 1;
                    triangles[triangle++] = southWest;
                    triangles[triangle++] = northWest;
                    triangles[triangle++] = southEast;
                    triangles[triangle++] = southEast;
                    triangles[triangle++] = northWest;
                    triangles[triangle++] = northEast;
                }
            }

            GameObject sheet = CreateSheet(name, parent, origin, vertices, normals, triangles, sharedMaterial, shoreUvs);
            sheet.AddComponent<WorldWaterSurface>().Configure(bounds, southTopY, northTopY, sampleTop, shoreOffset, shiftNorth);
            return sheet;
        }

        /// <summary>
        /// One flat, round water sheet: a fountain basin, not a
        /// rectangle. The contract is <see cref="CreateSlopedSurface"/>'s
        /// - TOP FACE ONLY, normals flat up because the shader replaces
        /// them with the analytic wave normal, and NO UVS AT ALL, because
        /// every pattern in the water shader is a function of world XZ -
        /// so a disc and a grid are the same water with different edges.
        ///
        /// It exists because a round basin cannot be filled by a square.
        /// The park fountain was drawn as boxes when its water was
        /// authored and became a twenty-sided stone ring when the
        /// scenery moved to Blender; the square sheet stayed, and its
        /// four corners hung a third of a metre outside the rim, over
        /// the grass.
        ///
        /// <paramref name="radius"/> is the sheet's OUTER radius, so pass
        /// the circumradius of the wall the water meets: a disc drawn to
        /// it is buried in the stone between the wall's own corners
        /// instead of leaving a ring of dry basin floor showing.
        /// </summary>
        internal static GameObject CreateDiscSurface(
            string name,
            Transform parent,
            Vector3 centre,
            float radius,
            int sides,
            Material sharedMaterial,
            float surfacePitch = SurfacePitch)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (sharedMaterial == null)
            {
                throw new ArgumentNullException(nameof(sharedMaterial));
            }

            if (!(radius > 0f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(radius),
                    "A water disc needs a positive radius.");
            }

            if (sides < 3)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sides),
                    "A water disc needs at least three sides.");
            }

            if (!(surfacePitch > 0f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(surfacePitch));
            }

            int rings = Mathf.Max(
                MinimumSpans,
                Mathf.RoundToInt(radius / surfacePitch));
            var vertices = new Vector3[1 + rings * sides];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[sides * 3 + (rings - 1) * sides * 6];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            for (int ring = 1; ring <= rings; ring++)
            {
                float ringRadius = radius * ring / rings;
                for (int side = 0; side < sides; side++)
                {
                    float angle = 2f * Mathf.PI * side / sides;
                    int index = 1 + (ring - 1) * sides + side;
                    vertices[index] = new Vector3(
                        Mathf.Cos(angle) * ringRadius,
                        0f,
                        Mathf.Sin(angle) * ringRadius);
                    normals[index] = Vector3.up;
                }
            }

            int triangle = 0;
            for (int side = 0; side < sides; side++)
            {
                triangles[triangle++] = 0;
                triangles[triangle++] = 1 + (side + 1) % sides;
                triangles[triangle++] = 1 + side;
            }

            for (int ring = 1; ring < rings; ring++)
            {
                int inner = 1 + (ring - 1) * sides;
                int outer = 1 + ring * sides;
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides;
                    triangles[triangle++] = inner + side;
                    triangles[triangle++] = inner + next;
                    triangles[triangle++] = outer + side;
                    triangles[triangle++] = inner + next;
                    triangles[triangle++] = outer + next;
                    triangles[triangle++] = outer + side;
                }
            }

            GameObject disc = CreateSheet(
                name,
                parent,
                centre,
                vertices,
                normals,
                triangles,
                sharedMaterial);
            if (sharedMaterial.shader.name == CityRainSurfaceIndex.WaterShaderName)
                disc.AddComponent<CityRainWaterReceiver>().SetDisc(radius);
            return disc;
        }

        /// <summary>
        /// One water sheet swept along a polyline: a brook, not a rectangle.
        ///
        /// <see cref="CreateSlopedSurface"/> takes a <see cref="Rect"/> and a
        /// fall along Z, which is everything the river and the sea need and
        /// nothing a stream down a hillside can use. This sweeps the same
        /// kind of sheet through a centreline instead - the geometry is a
        /// ribbon, the contract is identical: TOP FACE ONLY, normals flat up
        /// because the shader replaces them with the analytic wave normal,
        /// and NO UVS AT ALL, because every pattern in the water shader is a
        /// function of world XZ. That last one is why this can exist at all:
        /// a ribbon and a grid meeting end to end agree on the wave and the
        /// ripple without either knowing about the other.
        ///
        /// <paramref name="crossSteps"/> is not decoration. The lane skin
        /// learned it the expensive way - two vertices cannot follow a curve,
        /// and a two-vertex strip over sampled ground left 423 of 2490 probes
        /// standing proud, the worst by 0.44 m.
        /// </summary>
        internal static GameObject CreateRibbonSurface(
            string name,
            Transform parent,
            IReadOnlyList<Vector3> centres,
            IReadOnlyList<Vector3> rights,
            IReadOnlyList<float> halfWidths,
            int crossSteps,
            Material sharedMaterial)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (sharedMaterial == null)
            {
                throw new ArgumentNullException(nameof(sharedMaterial));
            }

            if (centres == null || rights == null || halfWidths == null)
            {
                throw new ArgumentNullException(nameof(centres));
            }

            if (centres.Count < 2 ||
                rights.Count != centres.Count ||
                halfWidths.Count != centres.Count)
            {
                throw new ArgumentException(
                    "A water ribbon needs at least two matched sections.",
                    nameof(centres));
            }

            int across = Mathf.Max(1, crossSteps) + 1;
            var vertices = new Vector3[centres.Count * across];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[(centres.Count - 1) * (across - 1) * 6];

            Vector3 origin = centres[centres.Count / 2];

            for (int index = 0; index < centres.Count; index++)
            {
                Vector3 centre = centres[index];
                Vector3 right = rights[index];
                right.y = 0f;
                right = right.sqrMagnitude <= 0.000001f
                    ? Vector3.right
                    : right.normalized;

                for (int step = 0; step < across; step++)
                {
                    float side = Mathf.Lerp(
                        -halfWidths[index],
                        halfWidths[index],
                        step / (float)(across - 1));
                    int vertex = index * across + step;
                    vertices[vertex] = centre + right * side - origin;
                    normals[vertex] = Vector3.up;
                }
            }

            int triangle = 0;
            for (int index = 0; index < centres.Count - 1; index++)
            {
                for (int step = 0; step < across - 1; step++)
                {
                    int here = index * across + step;
                    int ahead = here + across;
                    triangles[triangle++] = here;
                    triangles[triangle++] = ahead;
                    triangles[triangle++] = here + 1;
                    triangles[triangle++] = here + 1;
                    triangles[triangle++] = ahead;
                    triangles[triangle++] = ahead + 1;
                }
            }

            return CreateSheet(
                name,
                parent,
                origin,
                vertices,
                normals,
                triangles,
                sharedMaterial);
        }

        private static GameObject CreateSheet(
            string name,
            Transform parent,
            Vector3 origin,
            Vector3[] vertices,
            Vector3[] normals,
            int[] triangles,
            Material sharedMaterial,
            Vector2[] shoreUvs = null)
        {
            var mesh = new Mesh
            {
                name = $"{name} Water Mesh",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Length > ushort.MaxValue
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            if (shoreUvs != null) mesh.SetUVs(0, shoreUvs);
            mesh.SetTriangles(triangles, 0, true);

            // The wave displaces vertices the bounds know nothing about,
            // so the sheet would cull itself at a grazing angle from the
            // promenade. Growing the bounds by the crest height is
            // cheaper than making the shader clamp.
            Bounds meshBounds = mesh.bounds;
            meshBounds.Expand(new Vector3(0f, CrestAllowance * 2f, 0f));
            mesh.bounds = meshBounds;

            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            result.transform.localPosition = origin;
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            result.AddComponent<MeshRenderer>().sharedMaterial =
                sharedMaterial;
            result.AddComponent<RuntimeGeneratedMeshOwner>()
                .Initialize(mesh);
            mesh.UploadMeshData(true);
            return result;
        }

        private static int ResolveSpans(float extent)
        {
            return Mathf.Max(
                MinimumSpans,
                Mathf.RoundToInt(extent / SurfacePitch));
        }
    }
}
