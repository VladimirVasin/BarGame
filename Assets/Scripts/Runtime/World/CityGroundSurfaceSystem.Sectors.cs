using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;
using Triangle = BarPromenade.GroundSurfacePartitioner.Triangle;

namespace BarPromenade
{
    internal sealed partial class CityGroundSurfaceSystem
    {
        private static readonly SemaphoreSlim SectorReaders = new(4);
        private BakedGround bakedGround;
        private Task<BakedGround> indexRead;
        internal void ReadSectorIndex(CityBankStreaming banks)
        {
            if (banks != null && CitySectorArchive.CanRead(talusLayout))
                indexRead = Task.Run(() => BakedGround.Read(banks.IsRidge ? "ridge" : "city"));
        }
        private int bakeBaseStyles;

        private struct Coating
        {
            internal int Style, Kind;
            internal bool Playground, Sheltered;
        }

        private sealed class MeshPart
        {
            internal Vector2Int Cell;
            internal bool Road, Shared;
            internal Rect Bounds;
            internal int[] Slots;
            internal long Offset;
            internal string Name => "Ground sector " + Cell + (Road ? " roadway" : Shared ? " footway" : "");
        }

        private struct PaintBinding
        {
            internal int Paint, Result;
            internal FootstepGroundKind Kind;
            internal bool Road, Shared;
        }

        private sealed class BakedGround
        {
            internal int BaseStyles, TriangleCount, PerimeterCount, CourtyardCount;
            internal int CapturedStyles;
            internal PaintBinding[] Brushes;
            internal Triangle[][] DynamicCoatings;
            internal CityGrassSurface.PlantingIndex Grass;
            internal ulong[] WindowMasks;
            internal int[] Profiles;
            internal CityGroundJointField.Edge[] Edges;
            internal Triangle[][] Neighbours;
            internal Coating[] Coatings;
            internal MeshPart[] Parts;
            internal bool Matches(int styles, int regions) => styles == CapturedStyles && regions == Neighbours.Length;

            internal static BakedGround Read(string prefix)
            {
                using var r = CitySectorArchive.Open(prefix + ".index");
                var b = new BakedGround
                {
                    BaseStyles = r.ReadInt32(), TriangleCount = r.ReadInt32(), PerimeterCount = r.ReadInt32(),
                    CourtyardCount = r.ReadInt32(), Coatings = r.ReadArray<Coating>(), Grass = CityGrassSurface.PlantingIndex.Read(r),
                    WindowMasks = r.ReadArray<ulong>(), Profiles = r.ReadArray<int>(), Edges = r.ReadArray<CityGroundJointField.Edge>()
                };
                b.Neighbours = new Triangle[r.ReadInt32()][];
                for (int i = 0; i < b.Neighbours.Length; i++) b.Neighbours[i] = r.ReadArray<Triangle>();
                b.Parts = new MeshPart[r.ReadInt32()];
                for (int i = 0; i < b.Parts.Length; i++)
                    b.Parts[i] = new MeshPart { Cell = r.ReadValue<Vector2Int>(), Road = r.ReadBoolean(), Shared = r.ReadBoolean(),
                        Bounds = r.ReadValue<Rect>(), Offset = r.ReadInt64(), Slots = r.ReadArray<int>() };
                b.CapturedStyles = r.ReadInt32();
                b.Brushes = r.ReadArray<PaintBinding>();
                b.DynamicCoatings = new Triangle[b.Neighbours.Length][];
                for (int i = 0; i < b.DynamicCoatings.Length; i++) b.DynamicCoatings[i] = r.ReadArray<Triangle>();
                return b;
            }
        }

        private IEnumerator OpenSectorArchive(CityBankStreaming banks)
        {
            if (banks == null || talusLayout == null || !talusLayout.UsesBakedSectors) yield break;
            string prefix = banks.IsRidge ? "ridge" : "city";
#if UNITY_EDITOR
            if (CitySectorArchive.OutputDirectory != null)
            {
                bakingGround = new GroundWriter(prefix);
                yield break;
            }
#endif
            var load = indexRead;
            indexRead = null;
            if (load == null) yield break;
            foreach (var source in sources)
                if (source.Dynamic && source.Renderer.GetComponentInParent<CityCemeteryGroundExcavation>(true) is { } dig &&
                    dig.Cuts.Count > 0) yield break;
            yield return load;
            bakedGround = load.GetAwaiter().GetResult();
        }

        private void RestoreCoatingStyles(BakedGround bake)
        {
            if (buildingPerimeters != null)
                perimeterStyle = FindStyle(new Style(CityExteriorAppearance.CreateBuildingPerimeterProperties()));
            foreach (Coating c in bake.Coatings)
            {
                int index = c.Playground ? PlaygroundStyle((CityPlaygroundLandscapePlan.Finish)c.Kind) :
                    CourtyardStyle((CityResidentialCourtyardSurfaceKind)c.Kind, c.Sheltered);
                if (index != c.Style) throw new InvalidDataException("City sector coating order differs from baked inputs.");
            }
            BuildingPerimeterTriangleCount = bake.PerimeterCount;
            ResidentialCourtyardTriangleCount = bake.CourtyardCount;
        }

        private IEnumerator LoadBakedSectors(Transform shared, CityBankStreaming banks)
        {
            string payload = (banks.IsRidge ? "ridge" : "city") + ".meshes";
            SectorCount = bakedGround.Parts.Length;
            var pending = new Queue<(Task read, Action place)>();
            foreach (MeshPart part in bakedGround.Parts)
            {
                Task<CitySectorMesh> load = null;
                CityGroundShadow[] depth = null;
                bool placed = false;
                Task Prepare() => placed ? Task.CompletedTask : load ??= ReadAsync();
                async Task<CitySectorMesh> ReadAsync()
                {
                    await SectorReaders.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        return await Task.Run(() =>
                        {
                            var sector = ReadMesh(payload, part.Offset);
                            depth = sector.PrepareGroundShadows();
                            return sector;
                        }).ConfigureAwait(false);
                    }
                    finally { SectorReaders.Release(); }
                }
                if (!part.Shared && !part.Road && banks.QueueTerrain(transform, part.Bounds, Place, Prepare)) continue;
                pending.Enqueue((Prepare(), () => Place(shared)));
                if (pending.Count == 4)
                {
                    var next = pending.Dequeue();
                    yield return next.read;
                    next.place();
                    yield return new CompositionStep("city_shared_surface", .99f);
                }

                void Place(Transform owner)
                {
                    var data = load == null ? ReadMesh(payload, part.Offset) : load.GetAwaiter().GetResult();
                    load = null;
                    placed = true;
                    var materials = new Material[part.Slots.Length];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var material = styles[part.Slots[i]].Material;
                        materials[i] = staticJointField != null && material == GroundSurfaceAppearance.SharedMaterial
                            ? JointMaterial : material;
                    }
                    var host = AttachGroundMesh(data.Create(part.Name), owner, part.Slots, materials, buildCollision, staticJointField);
                    CityGroundShadow.Attach(host.GetComponent<MeshRenderer>(), materials, depth);
                    depth = null;
                    if (part.Road) host.AddComponent<CityTrafficRoadSurface>();
                }
            }
            while (pending.Count > 0)
            {
                var next = pending.Dequeue();
                yield return next.read;
                next.place();
                yield return new CompositionStep("city_shared_surface", .99f);
            }
            GameLog.Debug("city", "baked_ground_loaded", GameLog.Field("district", payload),
                GameLog.Field("sectors", SectorCount), GameLog.Field("deferred", banks.PendingTerrainCount));
        }

        private static CitySectorMesh ReadMesh(string file, long offset)
        {
            using var reader = CitySectorArchive.Open(file, offset);
            return CitySectorMesh.Read(reader, transient: true);
        }

#if UNITY_EDITOR
        private GroundWriter bakingGround;
        private sealed class GroundWriter
        {
            internal int CapturedStyles;
            internal readonly string Prefix;
            internal readonly List<MeshPart> Parts = new();
            internal byte[] Grass;
            internal readonly List<int> Profiles = new();
            internal ulong[] WindowMasks = Array.Empty<ulong>();
            internal CityGroundJointField.Edge[] Edges = Array.Empty<CityGroundJointField.Edge>();
            internal GroundWriter(string prefix)
            {
                Prefix = Path.Combine(CitySectorArchive.OutputDirectory, prefix);
                using var output = File.Create(Prefix + ".meshes");
            }
        }

        private void WriteSector(Vector2Int cell, bool road, bool shared, Mesh mesh, List<int> slots)
        {
            using var file = new FileStream(bakingGround.Prefix + ".meshes", FileMode.Append, FileAccess.Write);
            var bounds = mesh.bounds;
            var part = new MeshPart { Cell = cell, Road = road, Shared = shared, Slots = slots.ToArray(), Offset = file.Position,
                Bounds = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z) };
            CitySectorArchive.WriteRecord(file, w => CitySectorMesh.Write(w, mesh));
            bakingGround.Parts.Add(part);
        }

        private void SaveBakeIndex()
        {
            using var file = File.Create(bakingGround.Prefix + ".index");
            CitySectorArchive.WriteRecord(file, w =>
            {
                w.Write(bakeBaseStyles); w.Write(SurfaceTriangleCount); w.Write(BuildingPerimeterTriangleCount);
                w.Write(ResidentialCourtyardTriangleCount);
                var coatings = courtyardStyles.Select(pair => new Coating { Style = pair.Value, Kind = (int)pair.Key.Item1,
                    Sheltered = pair.Key.Item2 }).Concat(playgroundStyles.Select(pair => new Coating {
                    Style = pair.Value, Kind = (int)pair.Key, Playground = true })).OrderBy(c => c.Style);
                w.WriteArray(coatings.ToArray()); w.Write(bakingGround.Grass);
                w.WriteArray(bakingGround.WindowMasks); w.WriteArray(bakingGround.Profiles.ToArray()); w.WriteArray(bakingGround.Edges);
                w.Write(dynamicRegions.Count);
                foreach (var region in dynamicRegions) w.WriteArray(region.JointNeighbours?.ToArray() ?? Array.Empty<Triangle>());
                w.Write(bakingGround.Parts.Count);
                foreach (var p in bakingGround.Parts)
                {
                    w.WriteValue(p.Cell); w.Write(p.Road); w.Write(p.Shared); w.WriteValue(p.Bounds);
                    w.Write(p.Offset); w.WriteArray(p.Slots);
                }
                w.Write(bakingGround.CapturedStyles);
                w.WriteArray(projectedStyles.OrderBy(p => p.Value).Select(p => new PaintBinding
                {
                    Paint = p.Key.Item1, Kind = p.Key.Item2, Road = p.Key.Item3,
                    Shared = p.Key.Item4, Result = p.Value
                }).ToArray());
                foreach (var region in dynamicRegions) w.WriteArray(region.Coatings.ToArray());
            });
            bakingGround = null;
        }
#endif
    }
}
