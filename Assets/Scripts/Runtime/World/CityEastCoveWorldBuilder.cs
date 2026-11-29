using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal static class CityEastCoveWorldBuilder
    {
        internal static void Build(Transform sea, CityEastCovePlan cove, CitySeacoastFrame frame)
        {
            float rim = cove.Bounds.xMin;
            float west = rim;
            // Fine at the playable sand seam, broader sections on the opposite bank.
            float outerRow = frame.SeaRowBounds.yMax + CitySeacoastSeaLayout.ApronReach;
            foreach (float end in new[] { 8f, 24f, 48f, 72f, 104f, cove.Bounds.width })
            {
                float east = rim + end;
                BuildBank(sea, cove, west, east, west < cove.WalkableEndX);
                var water = Rect.MinMaxRect(west, frame.WaterlineZ, east, outerRow);
                CityWaterSurfaceFactory.CreateSlopedSurface("East Cove Water", sea, water, frame.SeaTopY,
                    frame.SeaTopY, CitySeaResources.WaterMaterial, shoreOffset: cove.ShoreOffset);
                var film = Rect.MinMaxRect(west, frame.WaterlineZ - CitySeaResources.SwashMeshReach,
                    east, frame.WaterlineZ + CitySeaResources.SwashSeaReach);
                CityWaterSurfaceFactory.CreateSlopedSurface("East Cove Swash", sea, film, frame.BeachEdgeTopY,
                    frame.SeaTopY, CitySeaResources.SwashMaterial, FilmTop, west < cove.WalkableEndX ? .30f : .60f,
                    cove.ShoreOffset, shiftNorth: true);
                west = east;
            }

            // The main sea row already covers the water north of the old beach.
            // Carry its horizon and the cove's together beyond the 96 m City lens,
            // including oblique views. Broad grids suffice in the fog.
            const float patch = CitySeacoastSeaLayout.MaximumSheetWidth;
            for (float x = rim - 3f * patch; x < cove.Bounds.xMax; x += patch)
            for (float z = outerRow; z < cove.Bounds.yMax; z += patch)
            {
                var apron = Rect.MinMaxRect(x, z, Mathf.Min(x + patch, cove.Bounds.xMax),
                    Mathf.Min(z + patch, cove.Bounds.yMax));
                CityWaterSurfaceFactory.CreateSlopedSurface("East Cove Open Sea", sea, apron, frame.SeaTopY,
                    frame.SeaTopY, CitySeaResources.WaterMaterial, surfacePitch: 2f);
            }

            float FilmTop(Vector2 point)
            {
                float shore = cove.ShoreZ(point.x);
                float seaward = Mathf.SmoothStep(0f, 1f, (point.y - shore) / CitySeaResources.SwashSeaReach);
                point.y = Mathf.Min(point.y, shore);
                return Mathf.Lerp(cove.SampleHeight(point) + .018f, frame.SeaTopY, seaward);
            }
        }

        private static void BuildBank(Transform parent, CityEastCovePlan cove,
            float west, float east, bool playable)
        {
            float pitch = playable ? .6f : 1.5f;
            int columns = Mathf.CeilToInt((east - west) / pitch);
            float waterline = cove.Beach.WorldBounds.yMax;
            // Include the exact upper and lower beach joint rows at the old shoreline.
            float[] levels = { cove.Bounds.yMin, cove.WalkableSouthZ - 4f, cove.WalkableSouthZ,
                waterline, waterline + CitySeacoastSeaLayout.SeabedReach };
            var rows = new List<float> { levels[0] };
            for (int band = 1; band < levels.Length; band++)
            {
                // The steepest bit backs the narrow beach at the fence. Rows
                // cross it at fixed Z so long diagonal triangles cannot pleat it.
                // Every neighbouring chunk has the same joint vertices.
                float step = band == 1 ? 1.25f : .50f;
                int intervals = Mathf.CeilToInt((levels[band] - levels[band - 1]) / step);
                for (int row = 1; row <= intervals; row++)
                    rows.Add(Mathf.Lerp(levels[band - 1], levels[band], (float)row / intervals));
            }

            var vertices = new Vector3[(columns + 1) * rows.Count];
            var uv = new Vector2[vertices.Length];
            var indices = new int[columns * (rows.Count - 1) * 6];
            float tile = CitySeacoastSurfaceAppearance.GetRecipe(CitySeacoastSurfaceKind.Sand).MetersPerTile;
            for (int column = 0; column <= columns; column++)
            {
                float x = Mathf.Lerp(west, east, (float)column / columns);
                float shift = Mathf.SmoothStep(0f, 1f, (x - cove.Bounds.xMin) / 5f);
                for (int row = 0; row < rows.Count; row++)
                {
                    float z = rows[row];
                    var xz = new Vector2(x, z);
                    int index = row * (columns + 1) + column;
                    vertices[index] = new Vector3(x, cove.SampleHeight(xz), z);
                    // Wind scours and the slope gently alter texture phase. UVs
                    // match the neighbouring beach exactly at the old survey line.
                    var drift = new Vector2(
                        .69f * Mathf.Sin(.23f * x + .17f * z) + 1.27f * Mathf.Sin(.08f * x - .07f * z),
                        .57f * Mathf.Sin(.19f * z - .16f * x) + 1.05f * Mathf.Sin(.13f * x + .08f * z));
                    uv[index] = xz / tile + shift * (drift - Vector2.up * (.36f * vertices[index].y / tile));
                    if (row == rows.Count - 1 || column == columns) continue;
                    int north = index + columns + 1;
                    int triangle = (row * columns + column) * 6;
                    indices[triangle] = index;
                    indices[triangle + 1] = north;
                    indices[triangle + 2] = index + 1;
                    indices[triangle + 3] = index + 1;
                    indices[triangle + 4] = north;
                    indices[triangle + 5] = north + 1;
                }
            }

            var mesh = new Mesh { name = "East Cove Sand and Shelf", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            var ground = new GameObject(playable ? "East Cove Beach" : "East Cove Outer Bank");
            ground.transform.SetParent(parent, false);
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = ground.AddComponent<MeshRenderer>();
            CitySeacoastSurfaceAppearance.ApplyCombined(renderer, CitySeacoastSurfaceKind.Sand,
                CityExteriorAppearance.BeachSand);
            var finish = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(finish);
            finish.SetVector("_GroundCoveSand", new Vector4(1f, cove.Bounds.xMin, 0f, 0f));
            renderer.SetPropertyBlock(finish);
            if (playable)
            {
                ground.AddComponent<MeshCollider>().sharedMesh = mesh;
                FootstepGround.Stamp(ground, FootstepGroundKind.Sand);
            }
            mesh.UploadMeshData(!playable);
        }
    }
}
