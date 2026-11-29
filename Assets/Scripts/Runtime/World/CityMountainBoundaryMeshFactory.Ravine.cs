using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal static partial class CityMountainBoundaryMeshFactory
    {
        internal static void CreateCemeteryRavine(Transform parent, CityCemeteryRavinePlan plan,
            CityBankStreaming banks, Transform districtWorld)
        {
            var vertices = new List<Vector3>(plan.Columns * CityCemeteryRavinePlan.Rows);
            var distances = new List<Vector4>(vertices.Capacity);
            var triangles = new List<int>((plan.Columns - 1) * (CityCemeteryRavinePlan.Rows - 1) * 6);
            var rimTriangles = new List<int>((plan.Columns - 1) * 6);
            for (int i = 0; i < plan.Columns; i++)
            for (int row = 0; row < CityCemeteryRavinePlan.Rows; row++)
            {
                Vector2 p = plan.SectionPoint(i, row);
                int index = vertices.Count;
                vertices.Add(new Vector3(p.x, plan.SampleTop(p), p.y));
                float distance = row <= 1 ? plan.CemeterySoilDistance(p) : plan.SiltDistance(p);
                distances.Add(new Vector4(distance, 0f, 0f, 0f));
                if (row == 0 || i == 0) continue;
                int last = index - CityCemeteryRavinePlan.Rows;
                var faces = row == 1 ? rimTriangles : triangles;
                faces.Add(last - 1);
                faces.Add(index - 1);
                faces.Add(last);
                faces.Add(last);
                faces.Add(index - 1);
                faces.Add(index);
            }

            // The fence already defines walking here. This off-route catchment has its own
            // continuous collider and lies outside the playable soil/grass compositor.
            int bedIndexCount = triangles.Count;
            triangles.AddRange(rimTriangles);
            GameObject ground = CreateCornerGround(parent, "Cemetery dry ravine", vertices, triangles,
                Finish, composeGround: false);
            banks?.OwnTerrain(districtWorld, ground, ground.GetComponent<Renderer>().bounds);
            BuildRockfall();

            void Finish(Mesh mesh, MeshRenderer renderer)
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(triangles, 0, bedIndexCount, 0);
                mesh.SetTriangles(rimTriangles, 1);
                Material shared = renderer.sharedMaterial;
                renderer.sharedMaterials = new[] { shared, shared };
                mesh.SetUVs(GroundSurfaceCoordinates.Channel, distances);
                const CityRiverSurfaceKind bed = CityRiverSurfaceKind.Bed;
                if (!CitySurfaceLibrary.TryGroundJointMaps(CityRiverSurfaceAppearance.GetTexture(bed),
                        out Texture2D pigment, out Texture2D response))
                    throw new System.InvalidOperationException("Missing dry riverbed ground sheets.");
                GroundSurfaceAppearance.BlendShoulders(renderer, .65f, pigment,
                    CityRiverSurfaceAppearance.CreateDisplayTint(new Color(.21f, .205f, .165f), bed),
                    CityRiverSurfaceAppearance.GetRecipe(bed), response: response, useContourDistance: true);

                const CityCemeterySurfaceKind cemeterySoil = CityCemeterySurfaceKind.Soil;
                if (!CitySurfaceLibrary.TryGroundJointMaps(CityCemeterySurfaceAppearance.GetTexture(cemeterySoil),
                        out Texture2D soil, out Texture2D soilResponse))
                    throw new System.InvalidOperationException("Missing cemetery soil ground sheets.");
                CityFringeYardSurfaceAppearance.ApplyCombined(renderer, CityFringeYardSurfaceKind.ForefieldGround,
                    CityExteriorAppearance.YardGround, 1);
                HomeSurfaceRecipe soilRecipe = CityCemeterySurfaceAppearance.GetRecipe(cemeterySoil);
                GroundSurfaceAppearance.BlendShoulders(renderer, .8f, soil,
                    SurfaceAppearanceCore.CreateDisplayTint(CityExteriorAppearance.CemeteryGround, soilRecipe.AlbedoCompensation),
                    soilRecipe, 1, soilResponse, useContourDistance: true);
            }

            void BuildRockfall()
            {
                var placements = new List<RuntimeMeshPlacement>();
                // Broken pockets of scree across the channel follow the uphill face.
                // Seat each imported mass into the lowest of its terrain contacts.
                int[] stations = { 6, 8, 11, 17, 19, 25 };
                for (int i = 0; i < stations.Length && stations[i] < plan.Columns; i++)
                {
                    Vector2 p = plan.SectionPoint(stations[i], 10 + i % 2);
                    Vector3 size = new Vector3(2.4f + i % 3, 1.35f + .18f * (i % 3), 1.8f);
                    Quaternion orientation = Quaternion.Euler(0f, 160f + 12f * (i % 4), 0f);
                    float seat = vertices[stations[i] * CityCemeteryRavinePlan.Rows + 10 + i % 2].y;
                    for (int a = -1; a <= 1; a += 2)
                    for (int b = -1; b <= 1; b += 2)
                    {
                        Vector3 corner = orientation * new Vector3(a * size.x * .5f, 0f, b * size.z * .5f);
                        var probe = new Ray(new Vector3(p.x + corner.x, seat + 12f, p.y + corner.z), Vector3.down);
                        int first = Mathf.Max(0, stations[i] - 3) * CityCemeteryRavinePlan.Rows;
                        int last = Mathf.Min(plan.Columns - 1, stations[i] + 3) * CityCemeteryRavinePlan.Rows;
                        for (int k = first; k < last; k++)
                        {
                            if (k % CityCemeteryRavinePlan.Rows == 0) continue;
                            int next = k + CityCemeteryRavinePlan.Rows;
                            if (CityRainMesh.TryTriangle(probe, vertices[k - 1], vertices[next - 1], vertices[k],
                                    24f, out float hit, out _) ||
                                CityRainMesh.TryTriangle(probe, vertices[k], vertices[next - 1], vertices[next],
                                    24f, out hit, out _))
                            {
                                seat = Mathf.Min(seat, probe.origin.y - hit);
                                break;
                            }
                        }
                    }
                    placements.Add(new RuntimeMeshPlacement(CityRockfallAssetProvider.GetMesh(i % CityRockfallAssetProvider.VariantCount),
                        new Vector3(p.x, seat + size.y * .5f - .20f, p.y), orientation, size));
                }
                Color tint = CityMountainBoundaryWorldBuilder.ForeRock;
                GameObject stones = RuntimePrimitiveFactory.CreateCombinedMeshes("Cemetery ravine scree", parent,
                    placements, tint, true, CityMountainSurfaceAppearance.MetersPerTile, RuntimeWorldUvMode.BoxProjected);
                var renderer = stones.GetComponent<Renderer>();
                CityMountainSurfaceAppearance.ApplyCombined(renderer, tint);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                FootstepGround.Stamp(stones, FootstepGroundKind.Stone);
                banks?.OwnTerrain(districtWorld, stones, renderer.bounds);
            }
        }
    }
}
