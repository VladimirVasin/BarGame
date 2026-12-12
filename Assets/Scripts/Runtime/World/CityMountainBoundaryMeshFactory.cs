using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Materializes the close-range part of one planned mountain ridge.
    /// The geometry is deliberately faceted: every triangle owns its
    /// vertices and therefore its normal, which keeps the mountain readable
    /// through distance, lighting and haze.
    /// </summary>
    internal static partial class CityMountainBoundaryMeshFactory
    {
        private const float MaximumChunkLength = 48f;
        internal const float ToeGroundOverlap = 0.08f;
        internal const float ToeGroundBurial = 0.04f;
        private const float FootInset = 0.35f;
        private const float ShoulderDepthRatio = 0.20f;
        private const float CrestDepthRatio = 0.52f;
        private const float ShoulderHeightRatio = 0.34f;
        private const float BackHeightRatio = 0f;

        internal static IEnumerable<CompositionStep> CreateRidgeSteps(
            Transform parent,
            CityMountainRidgeDescriptor ridge,
            CityLayout layout,
            Predicate<Vector3> include,
            float progress,
            CityBankStreaming banks = null,
            Transform districtWorld = null)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (ridge == null)
            {
                throw new ArgumentNullException(nameof(ridge));
            }

            if (ridge.Stations.Count < 2)
            {
                throw new ArgumentException(
                    "A mountain ridge needs at least two stations.",
                    nameof(ridge));
            }

            Transform root = null;
            float[] distances = CreateStationDistances(ridge.Stations);
            int first = 0;
            int chunkIndex = 0;
            while (first < ridge.Stations.Count - 1)
            {
                int last = first + 1;
                while (last + 1 < ridge.Stations.Count &&
                       distances[last + 1] - distances[first] <=
                       MaximumChunkLength)
                {
                    last++;
                }

                // Assign the existing chunk as a unit so its faces and collider
                // load together. The index and UV distances span the whole strip.
                Vector3 midpoint = (ridge.Stations[first].Toe + ridge.Stations[last].Toe) * .5f;
                if (include == null || include(midpoint))
                {
                    if (root == null)
                    {
                        root = new GameObject(ridge.StableId).transform;
                        root.SetParent(parent, false);
                    }
                    CreateChunk(root, ridge, first, last, distances, chunkIndex, layout, banks, districtWorld);
                    if (include != null) yield return new CompositionStep("mountain_ridges", progress);
                }
                first = last;
                chunkIndex++;
            }
        }

        internal static GameObject CreateCornerClosure(
            Transform parent,
            CityMountainCornerClosureDescriptor closure)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (closure == null)
            {
                throw new ArgumentNullException(nameof(closure));
            }

            return CreateCornerGround(parent, closure.StableId, new List<Vector3>(closure.Vertices),
                new List<int>(closure.TriangleIndices));
        }

        internal static void CreateHeadlandVerge(Transform parent, CityLayout layout, CitySurfaceDescriptor beach,
            List<Vector3> vertices)
        {
            var triangles = new List<int>((vertices.Count - 2) * 3);
            for (int i = 1; i + 1 < vertices.Count; i++)
            {
                triangles.Add(0);
                triangles.Add(i);
                triangles.Add(i + 1);
            }
            CreateCornerGround(parent, "West Cape Verge", vertices, triangles, FinishSandEdge);

            void FinishSandEdge(Mesh mesh, MeshRenderer renderer)
            {
                // Reach pure sand before the contact. Blend the lighting
                // normal into the compacted beach slope along the same rim.
                float edgeX = beach.WorldBounds.xMin;
                var distances = new List<Vector4>(vertices.Count);
                var normals = mesh.normals;
                for (int i = 0; i < vertices.Count; i++)
                {
                    Vector3 point = vertices[i];
                    float inland = edgeX - point.x;
                    distances.Add(new Vector4(inland - CityBeachSandPlan.CapeBlendInset, 0f, 0f, 0f));
                    float match = 1f - Mathf.SmoothStep(0f, 1f, inland / 2f);
                    if (match <= 0f) continue;
                    var rim = new Vector2(edgeX, Mathf.Clamp(point.z, beach.WorldBounds.yMin, beach.WorldBounds.yMax));
                    normals[i] = Vector3.Lerp(normals[i], CityTerrainSurfacePlan.SampleNormal(layout, beach, rim), match).normalized;
                }
                mesh.SetUVs(GroundSurfaceCoordinates.Channel, distances);
                mesh.SetNormals(normals);
                const CitySeacoastSurfaceKind sand = CitySeacoastSurfaceKind.Sand;
                HomeSurfaceRecipe recipe = CitySeacoastSurfaceAppearance.GetRecipe(sand);
                if (!CitySurfaceLibrary.TryGroundJointMaps(CitySeacoastSurfaceAppearance.GetTexture(sand),
                    out Texture2D pigment, out Texture2D response))
                    throw new InvalidOperationException("Missing City beach sand maps for the cape verge.");
                GroundSurfaceAppearance.BlendShoulders(renderer, CityBeachSandPlan.CapeBlendWidth, pigment,
                    SurfaceAppearanceCore.CreateDisplayTint(CityExteriorAppearance.BeachSand, recipe.AlbedoCompensation),
                    recipe, response: response, useContourDistance: true);
            }
        }

        internal static List<Vector3> CreateHeadlandContactRim(CityLayout layout,
            CityMountainRidgeDescriptor ridge, CitySurfaceDescriptor beach)
        {
            // The survey includes a buried margin. The compositor cuts that margin
            // in XZ, so its sunken height cannot serve as the visible edge.
            Vector2 yardEnd = ridge.Stations[ridge.LandStationCount - 1].WorldXZ;
            Vector3 node = layout.GetNodeWorldPosition(beach.Cell);
            float pavedX = node.x - layout.RoadWidth * .5f;
            Rect sand = beach.WorldBounds;
            var corner = new Vector2(pavedX, sand.yMin);
            if (!CityStreetSupportPlan.ForLayout(layout).TrySampleTop(corner, out float pavedY, out _))
                throw new InvalidOperationException("Missing pavement at the west cape corner.");
            var rim = new List<Vector3> { new Vector3(pavedX, pavedY, sand.yMin) };

            // Use the terrain builder's actual edge vertices. Its grade breaks,
            // talus and beach grid need not coincide with the survey samples.
            // Axis anchors depend on the whole terrain cell. Clipping its extent
            // before tessellation would introduce different chords on this edge.
            Rect yardCell = default;
            foreach (var surface in layout.Surfaces)
                if (surface.AreaId == ridge.SourceAreaId && surface.WorldBounds.Contains(
                    new Vector2((yardEnd.x + pavedX) * .5f, yardEnd.y - .01f)))
                {
                    yardCell = surface.WorldBounds;
                    break;
                }
            var yard = EdgeVertices(CitySurfaceKind.OpenGround, yardCell, true);
            rim.AddRange(yard.Values);
            var shore = EdgeVertices(CitySurfaceKind.Beach, sand, false);

            int root = ridge.LandStationCount - 1;
            for (int i = root; i < root + 3; i++) rim.Add(ridge.Stations[i].HeadlandVergeContact);
            // The last toe crosses into the beach. End the fan on an actual
            // beach vertex under the rock, then follow its edge to the pavement.
            float lastToeZ = ridge.Stations[root + 3].HeadlandVergeContact.z;
            foreach (Vector3 point in shore.Values)
                if (point.z <= lastToeZ) rim.Add(point);
            return rim;

            SortedDictionary<float, Vector3> EdgeVertices(CitySurfaceKind kind, Rect cell, bool alongX)
            {
                var edge = new SortedDictionary<float, Vector3>();
                var source = CityTerrainSurfaceWorldBuilder.CreateMeshSource(layout, kind, 1f, null, null,
                    false, CityBeachSandPlan.MeshPitch, cell);
                for (int i = 0; i < source.Triangles.Count; i += 3)
                {
                    Vector3 a = source.Vertices[source.Triangles[i]], b = source.Vertices[source.Triangles[i + 1]],
                        c = source.Vertices[source.Triangles[i + 2]];
                    if (Vector3.Cross(b - a, c - a).y <= 0f) continue;
                    AddEdge(a, b);
                    AddEdge(b, c);
                    AddEdge(c, a);
                }
                if (edge.Count < 2) throw new InvalidOperationException($"Missing {kind} edge at the west cape.");
                return edge;

                void AddEdge(Vector3 a, Vector3 b)
                {
                    bool OnRim(Vector3 v) => alongX ? Mathf.Abs(v.z - cell.yMax) < .0001f :
                        Mathf.Abs(v.x - cell.xMin) < .0001f;
                    if (!OnRim(a) || !OnRim(b)) return;
                    edge[alongX ? -a.x : -a.z] = a;
                    edge[alongX ? -b.x : -b.z] = b;
                }
            }
        }

        private static GameObject CreateCornerGround(Transform parent, string name, List<Vector3> vertices,
            List<int> triangles, Action<Mesh, MeshRenderer> finish = null, bool composeGround = true)
        {
            float metersPerTile = CityFringeYardSurfaceAppearance
                .GetRecipe(CityFringeYardSurfaceKind.ForefieldGround).MetersPerTile;
            var uvs = new List<Vector2>(vertices.Count);
            foreach (Vector3 vertex in vertices)
                uvs.Add(new Vector2(vertex.x, vertex.z) / metersPerTile);
            var mesh = new Mesh
            {
                name = $"{name} Mesh",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Count > ushort.MaxValue
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = result.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            CityFringeYardSurfaceAppearance.ApplyCombined(
                renderer,
                CityFringeYardSurfaceKind.ForefieldGround,
                CityExteriorAppearance.YardGround);
            finish?.Invoke(mesh, renderer);
            result.AddComponent<MeshCollider>().sharedMesh = mesh;
            result.AddComponent<RuntimeGeneratedMeshOwner>()
                .Initialize(mesh);
            FootstepGround.Stamp(result, FootstepGroundKind.Soil);
            if (composeGround) CityGroundSurfaceSystem.Register(result, 0);
            mesh.UploadMeshData(false);
            return result;
        }

        internal static GameObject CreatePortalFrame(
            Transform parent,
            CityMountainTunnelDescriptor tunnel)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            Vector3 axis = Flatten(tunnel.Axis);
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            float innerRadius = tunnel.OpeningWidth * 0.5f;
            float springY = tunnel.OpeningHeight - innerRadius;
            const float ringThickness = 1.15f;
            const float frameDepth = 1.25f;
            const int arcSegments = 8;

            var inner = new List<Vector2>(arcSegments + 3)
            {
                new Vector2(-innerRadius, 0f),
                new Vector2(-innerRadius, springY)
            };
            var outer = new List<Vector2>(arcSegments + 3)
            {
                new Vector2(-innerRadius - ringThickness, 0f),
                new Vector2(-innerRadius - ringThickness, springY)
            };
            for (int index = 1; index <= arcSegments; index++)
            {
                float angle = Mathf.Lerp(
                    Mathf.PI,
                    0f,
                    index / (float)arcSegments);
                inner.Add(new Vector2(
                    Mathf.Cos(angle) * innerRadius,
                    springY + Mathf.Sin(angle) * innerRadius));
                outer.Add(new Vector2(
                    Mathf.Cos(angle) *
                    (innerRadius + ringThickness),
                    springY + Mathf.Sin(angle) *
                    (innerRadius + ringThickness)));
            }

            inner.Add(new Vector2(innerRadius, 0f));
            outer.Add(new Vector2(innerRadius + ringThickness, 0f));

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector3 frontOffset = -axis * (frameDepth * 0.5f);
            Vector3 backOffset = axis * (frameDepth * 0.5f);
            Vector3 desiredFront = -axis;
            Vector3 desiredBack = axis;
            for (int index = 0; index < inner.Count - 1; index++)
            {
                Vector3 innerA = ToWorld(
                    tunnel.PortalGroundCenter,
                    right,
                    inner[index]);
                Vector3 innerB = ToWorld(
                    tunnel.PortalGroundCenter,
                    right,
                    inner[index + 1]);
                Vector3 outerA = ToWorld(
                    tunnel.PortalGroundCenter,
                    right,
                    outer[index]);
                Vector3 outerB = ToWorld(
                    tunnel.PortalGroundCenter,
                    right,
                    outer[index + 1]);

                AddQuad(
                    vertices,
                    uvs,
                    triangles,
                    innerA + frontOffset,
                    innerB + frontOffset,
                    outerA + frontOffset,
                    outerB + frontOffset,
                    desiredFront);
                AddQuad(
                    vertices,
                    uvs,
                    triangles,
                    innerA + backOffset,
                    outerA + backOffset,
                    innerB + backOffset,
                    outerB + backOffset,
                    desiredBack);
                AddQuad(
                    vertices,
                    uvs,
                    triangles,
                    outerA + frontOffset,
                    outerA + backOffset,
                    outerB + frontOffset,
                    outerB + backOffset,
                    (outerA - tunnel.PortalGroundCenter).normalized);
                AddQuad(
                    vertices,
                    uvs,
                    triangles,
                    innerA + frontOffset,
                    innerB + frontOffset,
                    innerA + backOffset,
                    innerB + backOffset,
                    (tunnel.PortalGroundCenter - innerA).normalized);
            }

            return CreateMeshObject(
                "Mountain Tunnel Portal",
                parent,
                vertices,
                uvs,
                triangles,
                CityMountainBoundaryWorldBuilder.MidRock,
                true,
                false);
        }

        private static void CreateChunk(
            Transform parent,
            CityMountainRidgeDescriptor ridge,
            int first,
            int last,
            IReadOnlyList<float> distances,
            int chunkIndex,
            CityLayout layout,
            CityBankStreaming banks,
            Transform districtWorld)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int stationIndex = first;
                 stationIndex < last;
                 stationIndex++)
            {
                CityMountainRidgeStation current =
                    ridge.Stations[stationIndex];
                CityMountainRidgeStation next =
                    ridge.Stations[stationIndex + 1];
                Vector3[] currentCross = CreateTalusCrossSection(current, layout, ridge.IsSouthWestJoin);
                Vector3[] nextCross = CreateTalusCrossSection(next, layout, ridge.IsSouthWestJoin);
                Vector3 inward = -Flatten(
                    current.OutwardNormal + next.OutwardNormal);
                for (int band = 0; band < currentCross.Length - 1; band++)
                {
                    if (band == 2 || band == 3)
                    {
                        AppendRockface(vertices, uvs, triangles, current, next,
                            currentCross, nextCross, band,
                            distances[stationIndex], distances[stationIndex + 1]);
                        continue;
                    }
                    Vector3 faceDirection =
                        band < currentCross.Length - 2
                            ? inward
                            : -inward;
                    Vector3 desired =
                        (faceDirection * 0.72f +
                         Vector3.up * 0.28f).normalized;
                    AddQuad(
                        vertices,
                        uvs,
                        triangles,
                        currentCross[band],
                        currentCross[band + 1],
                        nextCross[band],
                        nextCross[band + 1],
                        desired,
                        distances[stationIndex],
                        distances[stationIndex + 1]);
                }
            }

            AddEndCap(
                vertices,
                uvs,
                triangles,
                CreateTalusCrossSection(ridge.Stations[first], layout, ridge.IsSouthWestJoin),
                ridge.Stations[first].WorldXZ -
                ridge.Stations[first + 1].WorldXZ);
            AddEndCap(
                vertices,
                uvs,
                triangles,
                CreateTalusCrossSection(ridge.Stations[last], layout, ridge.IsSouthWestJoin),
                ridge.Stations[last].WorldXZ -
                ridge.Stations[last - 1].WorldXZ);

            Color tint = CreateChunkTint(
                ridge.Stations[first].Seed,
                chunkIndex);
            GameObject visible = CreateMeshObject(
                $"{ridge.StableId} Chunk {chunkIndex + 1}",
                parent,
                vertices,
                uvs,
                triangles,
                tint,
                false,
                true,
                keepReadable: true);
            Mesh rockMesh = visible.GetComponent<MeshFilter>().sharedMesh;
            CityMountainTalusAppearance.BakeRidge(rockMesh, ridge.Stations, first, last);
            CityMountainTalusAppearance.ApplyRidge(visible.GetComponent<Renderer>(),
                ridge.HeadlandVerge != null && last >= ridge.LandStationCount
                    ? CityBeachSandPlan.GetWestCapeBeach(layout).WorldBounds : (Rect?)null);
            // The same facets that can approach the camera also stop the body.
            // A single shared mesh avoids a second copy of the rock surface.
            var collision = new GameObject($"{ridge.StableId} Toe Collider {chunkIndex + 1}");
            collision.transform.SetParent(parent, false);
            collision.AddComponent<MeshCollider>().sharedMesh = visible.GetComponent<MeshFilter>().sharedMesh;
            banks?.OwnTerrain(districtWorld, visible, visible.GetComponent<Renderer>().bounds, collision.transform);
        }

        private static GameObject CreateMeshObject(
            string name,
            Transform parent,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            Color tint,
            bool collider,
            bool usePhysicalRidgeMaterial,
            bool keepReadable = false)
        {
            var mesh = new Mesh
            {
                name = $"{name} Mesh",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Count > ushort.MaxValue
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = result.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (usePhysicalRidgeMaterial)
            {
                CityMountainSurfaceAppearance.ApplyPhysicalRidge(
                    renderer,
                    tint);
            }
            else
            {
                CityMountainSurfaceAppearance.ApplyCombined(renderer, tint);
            }
            if (collider)
            {
                result.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            result.AddComponent<RuntimeGeneratedMeshOwner>()
                .Initialize(mesh);
            mesh.UploadMeshData(!collider && !keepReadable);
            return result;
        }

        private static Vector3[] CreateTalusCrossSection(CityMountainRidgeStation station,
            CityLayout layout, bool cornerJoin)
        {
            Vector3[] cross = CreateCrossSection(station);
            if (layout == null) return cross;
            // The corner apron falls across the overlap at the two joins.
            // Sink only the buried edge so that it remains below either apron.
            if (cornerJoin) cross[0] += Vector3.down * .05f;
            float lift = CityMountainTalusPlan.ForLayout(layout).ApplyHeight(station.WorldXZ, station.BaseY) - station.BaseY;
            // The buried lip closes local notches where a reserved approach
            // lowers the apron between two ridge stations.
            for (int i = 1; i < 3; i++) cross[i] += Vector3.up * lift;
            return cross;
        }

        internal static Vector3[] CreateCrossSection(
            CityMountainRidgeStation station)
        {
            Vector3 outward = Flatten(station.OutwardNormal);
            Vector3 anchor = new Vector3(
                station.WorldXZ.x,
                station.BaseY,
                station.WorldXZ.y);
            float height = station.PeakY - station.BaseY;
            return new[]
            {
                anchor - outward * ToeGroundOverlap +
                Vector3.down * ToeGroundBurial,
                anchor,
                anchor + outward * FootInset + Vector3.down * 0.12f,
                anchor + outward *
                (station.Depth * ShoulderDepthRatio) +
                Vector3.up * (height * ShoulderHeightRatio),
                anchor + outward *
                (station.Depth * CrestDepthRatio) +
                Vector3.up * height,
                anchor + outward * station.Depth +
                Vector3.up * (height * BackHeightRatio)
            };
        }

        private static void AddEndCap(
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            IReadOnlyList<Vector3> cross,
            Vector2 direction)
        {
            Vector3 desired = new Vector3(
                direction.x,
                0f,
                direction.y).normalized;
            for (int index = 1; index < cross.Count - 1; index++)
            {
                AddTriangle(
                    vertices,
                    uvs,
                    triangles,
                    cross[0],
                    cross[index],
                    cross[index + 1],
                    desired);
            }
        }

        private static void AddQuad(
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 desiredNormal,
            float? uA = null,
            float? uB = null)
        {
            AddTriangle(
                vertices,
                uvs,
                triangles,
                a,
                b,
                c,
                desiredNormal,
                uA,
                uA,
                uB);
            AddTriangle(
                vertices,
                uvs,
                triangles,
                c,
                b,
                d,
                desiredNormal,
                uB,
                uA,
                uB);
        }

        private static void AddTriangle(
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 desiredNormal,
            float? alongA = null,
            float? alongB = null,
            float? alongC = null)
        {
            if (Vector3.Dot(
                    Vector3.Cross(b - a, c - a),
                    desiredNormal) < 0f)
            {
                (b, c) = (c, b);
                (alongB, alongC) = (alongC, alongB);
            }

            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            float pitch = CityMountainSurfaceAppearance.MetersPerTile;
            uvs.Add(CreateUv(a, alongA ?? a.x + a.z, pitch));
            uvs.Add(CreateUv(b, alongB ?? b.x + b.z, pitch));
            uvs.Add(CreateUv(c, alongC ?? c.x + c.z, pitch));
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        private static Vector2 CreateUv(
            Vector3 point,
            float along,
            float pitch)
        {
            return new Vector2(along / pitch, point.y / pitch);
        }

        private static float[] CreateStationDistances(
            IReadOnlyList<CityMountainRidgeStation> stations)
        {
            var result = new float[stations.Count];
            for (int index = 1; index < stations.Count; index++)
            {
                result[index] = result[index - 1] + Vector2.Distance(
                    stations[index - 1].WorldXZ,
                    stations[index].WorldXZ);
            }

            return result;
        }

        private static Color CreateChunkTint(int seed, int chunkIndex)
        {
            unchecked
            {
                uint hash = (uint)(seed * 397 ^ chunkIndex * 7919);
                hash ^= hash >> 16;
                float amount = (hash & 255u) / 255f;
                return amount < 0.5f
                    ? Color.Lerp(
                        CityMountainBoundaryWorldBuilder.ForeRock,
                        CityMountainBoundaryWorldBuilder.MidRock,
                        amount * 2f)
                    : Color.Lerp(
                        CityMountainBoundaryWorldBuilder.MidRock,
                        CityMountainBoundaryWorldBuilder.HighRock,
                        (amount - 0.5f) * 2f);
            }
        }

        private static Vector3 ToWorld(
            Vector3 origin,
            Vector3 right,
            Vector2 point)
        {
            return origin + right * point.x + Vector3.up * point.y;
        }

        private static Vector3 Flatten(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                throw new ArgumentException(
                    "A mountain direction must have an XZ component.",
                    nameof(direction));
            }

            return direction.normalized;
        }
    }
}
