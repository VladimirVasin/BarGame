using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BarPromenade
{
    internal enum CityGrassSpecies { Lawn, Soft, Broad, Tussock, Tall, Dry, Sedge, Reed }
    internal enum CityGrassHabitat { Park, Courtyard, Ridge, Industrial, OldStreet, River, Beach, Cemetery, Garden, Fringe, PlaygroundEdge }

    /// <summary>Pure seeded ecology. Grid coordinates belong to City, including the Home view.</summary>
    internal static class CityGrassPlan
    {
        internal const float Spacing = .30f;
        internal const int CellsPerChunk = 32;
        internal const float ChunkSize = Spacing * CellsPerChunk;

        internal static uint Hash(int seed, int x, int z, uint salt = 0)
        {
            unchecked
            {
                uint h = (uint)seed ^ (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu ^ salt;
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu;
                return h ^ (h >> 16);
            }
        }
        internal static float Unit(uint hash) => (hash & 0xffff) / 65535f;
        internal static Vector2 Root(int seed, int x, int z)
        {
            uint h = Hash(seed, x, z);
            return new Vector2((x + .18f + Unit(h) * .64f) * Spacing,
                (z + .18f + Unit(h >> 16) * .64f) * Spacing);
        }
        internal static float Field(int seed, Vector2 p, float size, uint salt)
        {
            Vector2 cell = p / size;
            int x = Mathf.FloorToInt(cell.x), z = Mathf.FloorToInt(cell.y);
            float u = Mathf.SmoothStep(0, 1, cell.x - x), v = Mathf.SmoothStep(0, 1, cell.y - z);
            return Mathf.Lerp(Mathf.Lerp(Unit(Hash(seed,x,z,salt)), Unit(Hash(seed,x+1,z,salt)),u),
                Mathf.Lerp(Unit(Hash(seed,x,z+1,salt)), Unit(Hash(seed,x+1,z+1,salt)),u),v);
        }
        internal static bool Plant(int seed, int x, int z, CityGrassHabitat habitat,
            out CityGrassSpecies species, out float scale, out int variant)
        {
            Vector2 p = Root(seed, x, z);
            uint h = Hash(seed, x, z, 0x12345678);
            float pick = Unit(h), patch = Field(seed, p, 5f, 3741);
            float density = habitat switch
            {
                CityGrassHabitat.Beach => patch > .48f ? .75f : patch > .35f ? .20f : 0,
                CityGrassHabitat.Cemetery => .30f,
                CityGrassHabitat.Fringe => .09f + .15f * patch,
                CityGrassHabitat.OldStreet => .64f,
                _ => .88f + .10f * patch
            };
            scale = .78f + Unit(Hash(seed,x,z,934)) * .44f;
            variant = (int)((h >> 16) % 3);
            species = habitat switch
            {
                CityGrassHabitat.Park => pick < .64f ? CityGrassSpecies.Lawn : pick < .93f ? CityGrassSpecies.Soft : CityGrassSpecies.Tall,
                CityGrassHabitat.Courtyard => pick < .42f ? CityGrassSpecies.Lawn : pick < .73f ? CityGrassSpecies.Broad : pick < .94f ? CityGrassSpecies.Soft : CityGrassSpecies.Tall,
                CityGrassHabitat.Ridge => pick < .40f ? CityGrassSpecies.Tussock : pick < .64f ? CityGrassSpecies.Soft :
                    pick < .80f ? CityGrassSpecies.Sedge : pick < .93f ? CityGrassSpecies.Tall : CityGrassSpecies.Dry,
                CityGrassHabitat.Industrial => pick < .48f ? CityGrassSpecies.Tall : pick < .77f ? CityGrassSpecies.Dry : CityGrassSpecies.Broad,
                CityGrassHabitat.OldStreet => pick < .75f ? CityGrassSpecies.Lawn : CityGrassSpecies.Broad,
                CityGrassHabitat.River => pick < .65f ? CityGrassSpecies.Sedge : CityGrassSpecies.Soft,
                CityGrassHabitat.Beach => patch > .56f && pick > .25f ? CityGrassSpecies.Reed : CityGrassSpecies.Tussock,
                CityGrassHabitat.Cemetery => pick < .75f ? CityGrassSpecies.Lawn : CityGrassSpecies.Soft,
                CityGrassHabitat.Garden or CityGrassHabitat.PlaygroundEdge => CityGrassSpecies.Lawn,
                _ => pick < .65f ? CityGrassSpecies.Dry : CityGrassSpecies.Tussock
            };
            if (habitat == CityGrassHabitat.Garden) scale *= .55f;
            if (habitat == CityGrassHabitat.PlaygroundEdge) scale *= .72f;
            if (habitat == CityGrassHabitat.Cemetery) scale *= .65f;
            // The composition varies in broad patches as well as individual leaves.
            scale *= .78f + .40f * patch;
            return Unit(Hash(seed,x,z,5623)) < density;
        }
    }

    /// <summary>Compact immutable index of final ground, not an approximation of source slabs.</summary>
    internal sealed class CityGrassSurface
    {
        private const float BucketSize = 1f;
        private const float PathMargin = .27f;
        private readonly List<Face> faces = new List<Face>();
        private readonly Dictionary<Vector2Int,List<int>> buckets = new Dictionary<Vector2Int,List<int>>();
        private readonly Dictionary<Vector2Int,List<Obstacle>> obstacles = new Dictionary<Vector2Int,List<Obstacle>>();
        private readonly List<int>[] habitatFaces = new List<int>[(int)CityGrassHabitat.PlaygroundEdge + 1];
        private const float GroomedMargin = .92f;
        private readonly CityLayout layout;
        private readonly CitySeacoastPlan coast;
        private readonly Rect garden;
        private readonly List<Rect> ridge = new List<Rect>();
        private CityCemeteryGroundExcavation excavation;
        private Rect cemetery;
        internal readonly HomeExteriorContextPlan Home;
        private PlantingIndex resident;
        // The streamed planting index predates street equipment. Apply the clearings
        // in city coordinates after loading it, including the home balcony projection.
        private readonly List<Rect> watchClearings = new();
        private Rect watchChunk;

        private bool IsWatchClearing(Vector2 p)
        {
            if (!watchChunk.Contains(p))
            {
                const float size = CityGrassPlan.ChunkSize;
                watchChunk = new Rect(Mathf.Floor(p.x / size) * size, Mathf.Floor(p.y / size) * size, size, size);
                watchClearings.Clear();
                foreach (var area in CityWatchPlan.ForLayout(layout).ClearGround)
                    if (area.Overlaps(watchChunk)) watchClearings.Add(area);
            }
            foreach (var area in watchClearings)
                if (area.Contains(p)) return true;
            return false;
        }

        internal int FaceCount => (resident?.Faces.Length ?? 0) + faces.Count;
        private Face GetFace(int index) => resident == null ? faces[index] :
            index < resident.Faces.Length ? resident.Faces[index] : faces[index - resident.Faces.Length];

        internal void UseIndex(PlantingIndex index)
        {
            resident = index;
            Bounds = index.Bounds;
            for (int i = 0; i < habitatFaces.Length; i++)
                if (index.Habitats[i].Length != 0) habitatFaces[i] = new List<int>(index.Habitats[i]);
        }

        internal sealed class PlantingIndex
        {
            internal Rect Bounds;
            internal Face[] Faces;
            internal Vector2Int Origin, Size;
            internal int[] Offsets, Indices;
            internal int[][] Habitats;
            internal static PlantingIndex Read(BinaryReader r)
            {
                var index = new PlantingIndex { Bounds = r.ReadValue<Rect>(), Faces = r.ReadArray<Face>(),
                    Origin = r.ReadValue<Vector2Int>(), Size = r.ReadValue<Vector2Int>(),
                    Offsets = r.ReadArray<int>(), Indices = r.ReadArray<int>(), Habitats = new int[r.ReadInt32()][] };
                for (int i = 0; i < index.Habitats.Length; i++) index.Habitats[i] = r.ReadArray<int>();
                return index;
            }
        }

#if UNITY_EDITOR
        internal void WritePlantingIndex(BinaryWriter w)
        {
            w.WriteValue(Bounds);
            w.WriteArray(faces.ToArray());
            var origin = new Vector2Int(Bucket(Bounds.xMin), Bucket(Bounds.yMin));
            var size = new Vector2Int(Bucket(Bounds.xMax) - origin.x + 1, Bucket(Bounds.yMax) - origin.y + 1);
            w.WriteValue(origin);
            w.WriteValue(size);
            var offsets = new int[size.x * size.y + 1];
            var indices = new List<int>();
            for (int cell = 0; cell < offsets.Length - 1; cell++)
            {
                if (buckets.TryGetValue(origin + new Vector2Int(cell % size.x, cell / size.x), out var bucket))
                    indices.AddRange(bucket);
                offsets[cell + 1] = indices.Count;
            }
            w.WriteArray(offsets);
            w.WriteArray(indices.ToArray());
            w.Write(habitatFaces.Length);
            foreach (var habitat in habitatFaces) w.WriteArray(habitat?.ToArray() ?? Array.Empty<int>());
        }
#endif
        internal Bounds LastBlocker {get;private set;}
        internal string DescribeHabitat(CityGrassHabitat habitat)
        {
            var list=habitatFaces[(int)habitat];
            if(list==null)return habitat+": no final-ground faces";
            Face f=GetFace(list[0]);Vector3 p=(f.A+f.B+f.C)/3;
            Sample(new Vector2(p.x,p.z),out var actual,out float top);
            return $"{habitat}: faces={list.Count}; centre={p}; kind={f.Kind}; top={top}/{actual.Kind}; blocker={LastBlocker}";
        }
        internal Rect Bounds { get; private set; }
        internal CityGrassSurface(CityLayout city, HomeExteriorContextPlan home = null, CitySeacoastPlan shore = null,
            IReadOnlyList<CityDecorationDescriptor> decorations = null, CityPlaygroundLandscapePlan playgrounds = null)
        {
            layout = city; Home = home; coast = shore;
            garden=CityWorldPlans.GetOrCreate(city).Church?.Grounds??default;
            foreach(var road in CityHillsideStreetPlan.ForLayout(city).Routes)
                ridge.Add(CityHillsideNeighborhoodPlan.TerrainBounds(road));
            ridge.Add(CityHillsideQuarterPlan.ForLayout(city).TerrainBounds);
            ReserveWalkways(city, decorations ?? home?.NearbyDecorations, playgrounds);
        }
        internal void SetExcavation(CityCemeteryGroundExcavation owner,Rect bounds)
        {excavation=owner;cemetery=bounds;}

        internal Vector3 ToCity(Vector3 p) => Home == null ? p : PlayerHomeBalconyGeometry.ToCityWorld(Home.PlayerHome,p);
        internal Vector3 FromCity(Vector3 p) => Home == null ? p : PlayerHomeBalconyGeometry.ToHomeLocal(Home.PlayerHome,p);
        internal Quaternion FromCityRotation => Home == null ? Quaternion.identity :
            Quaternion.LookRotation(FromCity(Vector3.forward)-FromCity(Vector3.zero),Vector3.up);

        internal bool TryFindPlant(CityGrassHabitat habitat, out Vector3 root, out Vector3 tip)
        {
            var candidates=habitatFaces[(int)habitat];
            if(candidates==null){root=tip=default;return false;}
            for(int pass=0;pass<(habitat==CityGrassHabitat.Park?2:1);pass++)
            foreach (int index in candidates)
            {
                Face face=GetFace(index);
                if(habitat==CityGrassHabitat.Park && (face.Kind==FootstepGroundKind.Grass)!=(pass==0))continue;
                if (!Eligible(face.Kind)) continue;
                Vector3 centre=(face.A+face.B+face.C)/3;
                int gx=Mathf.FloorToInt(centre.x/CityGrassPlan.Spacing),gz=Mathf.FloorToInt(centre.z/CityGrassPlan.Spacing);
                for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)
                {
                    Vector2 p=CityGrassPlan.Root(layout.Seed,gx+x,gz+z);
                    if(!TrySample(p,out Vector3 r,out _,out var kind)||kind!=habitat||
                        !CityGrassPlan.Plant(layout.Seed,gx+x,gz+z,kind,out var species,out float scale,out _))continue;
                    if(habitat==CityGrassHabitat.Beach&&species!=CityGrassSpecies.Reed)continue;
                    root=FromCity(r);
                    float h=species switch {CityGrassSpecies.Lawn=>.16f,CityGrassSpecies.Soft=>.32f,CityGrassSpecies.Broad=>.34f,
                        CityGrassSpecies.Tussock=>.40f,CityGrassSpecies.Tall=>.72f,CityGrassSpecies.Dry=>.47f,CityGrassSpecies.Sedge=>.57f,_=>1.30f};
                    tip=root+Vector3.up*h*scale;return true;
                }
            }
            root=tip=default;return false;
        }

        internal void Add(Vector3 a, Vector3 b, Vector3 c, FootstepGroundKind kind)
        {
            Vector3 normal = Vector3.Cross(b-a,c-a).normalized;
            if (Mathf.Abs(normal.y) < .01f) return;
            if (Mathf.Abs(normal.y) < .65f) kind = FootstepGroundKind.None;
            if (normal.y < 0) normal = -normal;
            var face = new Face(a,b,c,normal,kind);
            int id = FaceCount; faces.Add(face);
            if(Eligible(kind))
            {
                int habitat=(int)Habitat((a+b+c)/3,kind);
                if(habitatFaces[habitat]==null)habitatFaces[habitat]=new List<int>();
                habitatFaces[habitat].Add(id);
            }
            Rect rect = face.Rect;
            Bounds = id == 0 ? rect : Rect.MinMaxRect(Mathf.Min(Bounds.xMin,rect.xMin),Mathf.Min(Bounds.yMin,rect.yMin),
                Mathf.Max(Bounds.xMax,rect.xMax),Mathf.Max(Bounds.yMax,rect.yMax));
            for(int z=Bucket(rect.yMin);z<=Bucket(rect.yMax);z++)
            for(int x=Bucket(rect.xMin);x<=Bucket(rect.xMax);x++)
            {
                var key = new Vector2Int(x,z);
                if(!buckets.TryGetValue(key,out var list)) buckets.Add(key,list=new List<int>());
                list.Add(id);
            }
        }
        internal void AddObstacle(Bounds bounds,Collider preciseShape=null)
        {
            bounds.Expand(new Vector3(.28f,0,.28f));
            IndexObstacle(new Obstacle(bounds, preciseShape));
        }

        private void ReserveWalkways(CityLayout city, IReadOnlyList<CityDecorationDescriptor> decorations,
            CityPlaygroundLandscapePlan playgrounds)
        {
            if (decorations != null)
                foreach (var gazebo in decorations)
                {
                    if (gazebo.Kind != CityDecorationKind.ParkBandstand) continue;
                    var ring = new Vector2[12];
                    for (int i = 0; i < ring.Length; i++)
                    {
                        float a = i * (2f * Mathf.PI / ring.Length);
                        Vector3 p = CityParkGazeboGeometry.ToWorld(gazebo, new Vector3(
                            CityParkGazeboGeometry.PlinthRadiusX*Mathf.Cos(a), 0f,
                            CityParkGazeboGeometry.PlinthRadiusZ*Mathf.Sin(a)));
                        ring[i] = new Vector2(p.x, p.z);
                    }
                    Reserve(ring);
                    var steps = new Vector2[4];
                    for (int i = 0; i < steps.Length; i++)
                    {
                        Vector3 p = CityParkGazeboGeometry.ToWorld(gazebo, new Vector3(
                            i == 0 || i == 3 ? -1.2f : 1.2f, 0f, i < 2 ? 3.4f : 4.90f));
                        steps[i] = new Vector2(p.x,p.z);
                    }
                    Reserve(steps);
                    break;
                }
            if (HomeYardSitePlanner.Create(city) is { } barYard)
            {
                const int segments = 32;
                const float margin = YardWheelchairMotion.WheelHalfTrack + YardWheelchairMotion.RadiusWander + .12f;
                Vector2 Point(int index, float offset)
                {
                    float angle = index * (Mathf.PI * 2 / segments);
                    return barYard.GroundBounds.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) *
                        (barYard.RingRadius + offset);
                }
                for (int i = 0; i < segments; i++)
                    Reserve(new[] { Point(i, -margin), Point(i, margin), Point(i+1, margin), Point(i+1, -margin) }, exact: true);
            }
            var fair = CityFairGroundSitePlan.ForLayout(city);
            if (fair.IsEnabled) ReserveRect(fair.Bounds);
            var dogYard = CityDogParkPlan.ForLayout(city);
            if (dogYard.IsEnabled)
            {
                ReserveRect(dogYard.Footprint);
                ReserveRect(dogYard.ApproachBounds);
            }
            if (RidgeRavinePlan.ForLayout(city) is { } ruin) ReserveRect(ruin.Bounds);
            if (TheaterPlan.ForLayout(city) is { } theater) ReserveRect(theater.Reservation);
            if (RidgeMotelPlan.ForLayout(city) is { } motel) ReserveRect(motel.Court);
            foreach (var bend in CityHillsideStreetPlan.ForLayout(city).SidewalkExtensions)
                foreach (var piece in bend.Pieces) Reserve(piece.Points, exact: true);
            if (RidgeCellarPlan.ForLayout(city) is { } cellars)
            {
                foreach (var part in cellars.MapFootprints) Reserve(part, exact: true);
                foreach (var part in cellars.BendSidewalk) Reserve(part, exact: true);
                foreach (var part in cellars.DrainSurface) Reserve(part);
            }
            if (RidgeGaragePlan.ForLayout(city) is { } garage) ReserveRect(garage.Bounds);
            if (RidgeParkingPlan.ForLayout(city) is { } parking) ReserveRect(parking.SurfaceBounds);
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(city))
                foreach (Rect floor in site.Surfaces)
                    ReserveRect(floor);
            // Some path tops are separate models, and Home omits their
            // collision entirely. Reserve their same contours in City space.
            foreach (var site in CityKioskSites.ForLayout(city).Sites)
            {
                Reserve(site.Footprint);
                foreach (var apron in site.ApronPolygons) Reserve(apron);
                if (site.DistrictCourt is { } districtCourt)
                    foreach (var floor in districtCourt.Floors) Reserve(floor);
                if (site is RidgeKioskSitePlan { Court: { } court })
                    foreach (Rect area in court.Reservations) ReserveRect(area);
            }
            foreach (var path in city.CourtyardPaths)
                foreach (var strip in path.Ribbon(1.5f)) Reserve(strip);
            var terrace = CityTerraceDistrictPlan.ForLayout(city);
            if (terrace.IsEnabled)
            {
                ReserveRect(terrace.LowerCourtEntryBounds);
                foreach (Rect passage in terrace.PassageFootprints) ReserveRect(passage);
            }
            foreach (var house in CityHillsideNeighborhoodPlan.ForLayout(city).AllBuildings)
            {
                ReserveRect(house.CourtBounds);
                ReserveRect(house.ApproachBounds);
            }
            if (playgrounds != null)
                foreach (CityPlaygroundLandscapePlan.Site playground in playgrounds.Sites)
                {
                    Reserve(playground.Pad, groomed: true);
                    Reserve(playground.Connector, groomed: true);
                    Reserve(playground.BalancePad, groomed: true);
                    Reserve(playground.BalanceConnector, groomed: true);
                }
            var decoration = CityWorldPlans.GetOrCreate(city).GetDecoration(CityLayoutCache.GetOrCreateNightPlan(city));
            foreach (var dock in CityStreetUtilityDock.CreateAll(city, decoration))
            {
                bool phone = dock.Kind == CityStreetUtilityKind.PhoneBooth;
                Vector2 facing = CityStreetUtilitySites.XZ(dock.Facing);
                Vector2 stand = CityStreetUtilitySites.XZ(dock.StandPosition);
                Vector2 centre = stand + facing * (phone ? CityStreetUtilityModel.Outside : CityStreetUtilityModel.BinStand);
                Vector2 side = new Vector2(-facing.y, facing.x) * (phone ? .76f : 1.03f);
                Vector2 rear = centre + facing * .63f, front = centre - facing * .93f;
                Reserve(new[] { rear - side, rear + side, front + side, front - side });
                Vector2 approach = CityStreetUtilitySites.XZ(dock.Approach);
                Vector2 path = (stand - approach).normalized;
                Vector2 shoulder = new Vector2(-path.y, path.x) * .50f;
                Reserve(new[] { approach - shoulder, approach + shoulder, stand + shoulder, stand - shoulder });
            }
            foreach (var yard in CityWorldPlans.GetOrCreate(city).FringeYard.Yards)
                if (yard.Kind == CityFringeYardKind.SouthTunnelForecourt)
                    foreach (var part in yard.Parts)
                        if (part.Kind == CityFringeYardPartKind.DrainCover || part.Kind == CityFringeYardPartKind.WheelRut)
                            ReserveRect(part.Footprint);
            foreach (var walk in RidgeFootPlan.For(city))
                foreach (var patch in walk.Paving) Reserve(patch, exact: true);
            foreach (Rect wall in CityHillsideAccessPlan.ForLayout(city).PassageWalls) ReserveRect(wall);
            foreach (var stair in CityHillsideAccessPlan.ForLayout(city).MappedStairs)
                foreach (Rect piece in stair.WalkableBounds) ReserveRect(piece);
            foreach (var pocket in CityHillsideBenchPocketPlan.ForLayout(city).Pockets)
                foreach (var piece in pocket.SurfacePolygons) Reserve(piece);
            foreach (var piece in CityPawnshopBenchTerracePlan.ForLayout(city).Footprints) Reserve(piece);
            foreach (var piece in CityPawnshopDescentPlan.ForLayout(city).Footprints) Reserve(piece);
            if (CityPawnshopPlan.TryCreate(city, out var pawnshop)) Reserve(pawnshop.ApproachFootprint);
            if (RidgeBasketballPlan.ForLayout(city) is { } basketball)
                Reserve(CityRoadPolygon.Rectangle(basketball.Asphalt));
            var returnSite = CityGlassReturnSitePlan.ForLayout(city);
            Reserve(returnSite.Footprint);
            Reserve(returnSite.YardFootprint);
            var glassPaving = CityGlassReturnSitePlan.PavingForLayout(city);
            foreach (var piece in glassPaving.Path) Reserve(piece);
            foreach (var piece in glassPaving.Asphalt) Reserve(piece);
            foreach (Rect approach in CityBusNetworkFurniture.Reservations(CityDistrictBusPlanner.CreateRoadRouting(city), city))
                ReserveRect(approach);
            foreach (var trunk in CityRidgeVegetationPlan.ForLayout(city).Trunks) Reserve(trunk);
            var pigeonYard = CityPigeonLoftPlan.ForLayout(city).Courtyard;
            if (pigeonYard != null) Reserve(pigeonYard.Enclosure, exact: true);

            void ReserveRect(Rect rect)
            {
                if (rect.width > 0f && rect.height > 0f) Reserve(CityRoadPolygon.Rectangle(rect));
            }

            void Reserve(Vector2[] outline, bool exact = false, bool groomed = false)
            {
                if (outline.Length < 3) return;
                Rect rect = CityRoadPolygon.Bounds(outline);
                float padding = exact ? 0f : 2f * (groomed ? GroomedMargin : PathMargin);
                var bounds = new Bounds(new Vector3(rect.center.x, 0f, rect.center.y),
                    new Vector3(rect.width + padding, 0f, rect.height + padding));
                IndexObstacle(new Obstacle(bounds, null, outline, exact, groomed));
            }
        }

        private void IndexObstacle(Obstacle obstacle)
        {
            Bounds bounds = obstacle.Bounds;
            for(int z=Bucket(bounds.min.z);z<=Bucket(bounds.max.z);z++)
            for(int x=Bucket(bounds.min.x);x<=Bucket(bounds.max.x);x++)
            {
                var key = new Vector2Int(x,z);
                if(!obstacles.TryGetValue(key,out var list)) obstacles.Add(key,list=new List<Obstacle>());
                list.Add(obstacle);
            }
        }
        // Tree clearance probes use the same surface and exclusion rules as
        // roots, but only the central root needs a planting habitat.
        internal bool TrySampleFootprint(Vector2 p, out Vector3 root) =>
            TrySample(p, out root, out _, out _, classify: false);

        internal bool TrySample(Vector2 p, out Vector3 root, out Vector3 normal, out CityGrassHabitat habitat) =>
            TrySample(p, out root, out normal, out habitat, classify: true);

        private bool TrySample(Vector2 p, out Vector3 root, out Vector3 normal, out CityGrassHabitat habitat,
            bool classify)
        {
            root=default; normal=Vector3.up; habitat=CityGrassHabitat.Fringe;
            if (classify && IsWatchClearing(p)) return false;
            if(!Sample(p,out Face face,out float height) || !Eligible(face.Kind)) return false;
            if(excavation!=null)foreach(Rect mouth in excavation.Cuts)
            {
                Rect cut=mouth;cut.xMin-=.25f;cut.xMax+=.25f;cut.yMin-=.25f;cut.yMax+=.25f;
                if(cut.Contains(p))return false;
            }
            // Raised decks can cover soil below without belonging to the ground
            // compositor. Their complete physical spans remain plant-free.
            foreach(var bridge in layout.River.Bridges)
            {
                Rect span=bridge.SpanBounds;
                span.xMin-=.25f;span.xMax+=.25f;span.yMin-=.25f;span.yMax+=.25f;
                if(span.Contains(p))return false;
            }
            root=new Vector3(p.x,height-.008f,p.y); normal=face.Normal;
            // Keep the full old minimum clearance. A seeded outer margin
            // thins a straight row gradually without growing onto the paving.
            foreach (Vector2 offset in EdgeOffsets)
                if (!Sample(p + offset, out Face edge, out float edgeY) || !Eligible(edge.Kind) ||
                    Mathf.Abs(edgeY - height) > .22f) return false;
            uint marginSeed = CityGrassPlan.Hash(layout.Seed,
                Mathf.FloorToInt(p.x * 4f), Mathf.FloorToInt(p.y * 4f), 1471);
            Vector2 outer = EdgeOffsets[(int)(marginSeed >> 16 & 3u)] *
                Mathf.Lerp(1f, 1.55f, CityGrassPlan.Unit(marginSeed));
            if (!Sample(p + outer, out Face margin, out float marginY) || !Eligible(margin.Kind) ||
                Mathf.Abs(marginY - height) > .22f) return false;
            bool groomed = false;
            if(obstacles.TryGetValue(new Vector2Int(Bucket(p.x),Bucket(p.y)),out var blocks))
                foreach(var obstacle in blocks)
                {
                    Bounds block=obstacle.Bounds;
                    if(p.x<block.min.x || p.x>block.max.x || p.y<block.min.z || p.y>block.max.z)continue;
                    if (obstacle.Path != null)
                    {
                        float clearance = Mathf.Lerp(.18f, PathMargin, CityGrassPlan.Unit(marginSeed));
                        if (obstacle.Exact ? CityRoadPolygon.Contains(obstacle.Path, p) :
                            NearPath(obstacle.Path, p, clearance))
                        {
                            LastBlocker = block;
                            return false;
                        }
                        if (classify && obstacle.Groomed && !groomed) groomed = NearPath(obstacle.Path, p, GroomedMargin);
                        continue;
                    }
                    if(height<block.min.y-.25f || height>=block.max.y-.08f)continue;
                    // A combined collision mesh can span the entire city with
                    // empty space between its pieces. Its AABB is only a broad
                    // phase; the exact vertical shape decides occupancy.
                    if(obstacle.Shape!=null)
                    {
                        Vector3 origin=FromCity(new Vector3(p.x,block.max.y+.1f,p.y));
                        if(!obstacle.Shape.Raycast(new Ray(origin,Vector3.down),out var hit,block.max.y-height+.2f)||
                            ToCity(hit.point).y<=height+.08f)continue;
                    }
                    LastBlocker=block;return false;
                }
            if(face.Kind==FootstepGroundKind.Sand)
            {
                if(coast==null || !coast.Frame.EastZone.Contains(p) ||
                    p.y < coast.Frame.BeachRowBounds.yMin+2f || p.y > coast.Frame.BeachRowBounds.yMax-10f) return false;
                habitat=CityGrassHabitat.Beach; return true;
            }
            if (classify) habitat=groomed ? CityGrassHabitat.PlaygroundEdge : Habitat(root,face.Kind);
            return true;
        }

        internal bool LeafWater(Vector3 world)
        {
            var p = ToCity(world);
            return layout.River.ContainsWater(p) ||
                (coast != null && coast.Frame.SeaRowBounds.Contains(new Vector2(p.x, p.z)));
        }

        // The retained view has no physics. Read its indexed final surfaces in the same City frame as its trees.
        internal bool TryLeafFloor(Vector3 world, out float y, out Vector3 normal, out FootstepGroundKind kind)
        {
            Vector3 city = ToCity(world);
            var p = new Vector2(city.x, city.z);
            kind = FootstepGroundKind.None;
            y = 0f;
            normal = Vector3.up;
            if (!Sample(p, out Face face, out float top) || face.Normal.y < .65f) return false;
            if (obstacles.TryGetValue(new Vector2Int(Bucket(p.x), Bucket(p.y)), out var blockers))
                foreach (var block in blockers)
                {
                    // Walkway reservations are for rooted grass only. The tall plan-owned bodies
                    // are the exterior wall footprints, including collisionless retained houses.
                    if (block.Path == null && block.Bounds.size.y >= 999f &&
                        block.Bounds.Contains(new Vector3(p.x, top, p.y))) return false;
                }
            y = FromCity(new Vector3(p.x, top, p.y)).y;
            kind = face.Kind;
            normal = FromCityRotation * face.Normal;
            return true;
        }

        private static bool NearPath(Vector2[] outline, Vector2 point, float clearance)
        {
            if (CityRoadPolygon.Contains(outline, point)) return true;
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 from = outline[i];
                Vector2 edge = outline[(i + 1) % outline.Length] - from;
                float t = Mathf.Clamp01(Vector2.Dot(point - from, edge) / Mathf.Max(edge.sqrMagnitude, 1e-6f));
                if ((point - (from + edge * t)).sqrMagnitude <= clearance * clearance) return true;
            }
            return false;
        }
        private CityGrassHabitat Habitat(Vector3 root,FootstepGroundKind kind)
        {
            if(kind==FootstepGroundKind.Sand)return CityGrassHabitat.Beach;
            Vector2 p=new Vector2(root.x,root.z);
            if(garden.Contains(p))return CityGrassHabitat.Garden;
            if(cemetery.Contains(p))return CityGrassHabitat.Cemetery;
            foreach(Rect bounds in ridge)if(bounds.Contains(p))return CityGrassHabitat.Ridge;
            CityGrassHabitat habitat=CityGrassHabitat.Fringe;
            Vector2 grid=layout.GetWorldGridCoordinate(root);
            var cell=new Vector2Int(Mathf.FloorToInt(grid.x),Mathf.FloorToInt(grid.y));
            if(layout.TryGetArea(cell,out var area))
                habitat=area.Archetype switch
                {
                    CityDistrictKind.CentralPark=>CityGrassHabitat.Park,
                    CityDistrictKind.Cemetery=>CityGrassHabitat.Cemetery,
                    CityDistrictKind.Church=>CityGrassHabitat.Garden,
                    CityDistrictKind.Industrial=>CityGrassHabitat.Industrial,
                    CityDistrictKind.OldTown=>CityGrassHabitat.OldStreet,
                    CityDistrictKind.Residential or CityDistrictKind.Nightlife=>CityGrassHabitat.Courtyard,
                    _=>CityGrassHabitat.Fringe
                };
            if(habitat==CityGrassHabitat.Courtyard && root.y>layout.WorldOrigin.y+4f) habitat=CityGrassHabitat.Ridge;
            if(habitat is CityGrassHabitat.Courtyard or CityGrassHabitat.Industrial or CityGrassHabitat.Fringe)
            {
                // River water uses the authoritative plan; only unpaved banks can reach here.
                foreach(Vector2 offset in RiverOffsets)
                    if(layout.IsWater(root+new Vector3(offset.x,0,offset.y))) { habitat=CityGrassHabitat.River; break; }
            }
            return habitat;
        }
        private static readonly Vector2[] EdgeOffsets={new Vector2(.18f,0),new Vector2(-.18f,0),new Vector2(0,.18f),new Vector2(0,-.18f)};
        private static readonly Vector2[] RiverOffsets={new Vector2(2,0),new Vector2(-2,0),new Vector2(0,2),new Vector2(0,-2)};
        private static bool Eligible(FootstepGroundKind k)=> k is FootstepGroundKind.Grass or FootstepGroundKind.Soil or FootstepGroundKind.Sand;
        private static int Bucket(float value)=>Mathf.FloorToInt(value/BucketSize);
        // Both the archive and live composition index the final triangles in city space.
        // Stay on the authored storey and leave a missing contact visible to the placement audit.
        internal float SupportY(Vector3 point) =>
            Sample(new Vector2(point.x, point.z), out var face, out float top) &&
            face.Normal.y >= .65f && Mathf.Abs(top - point.y) < 1.25f ? top : point.y;

        private bool Sample(Vector2 p,out Face face,out float height)
        {
            Face best = default;
            float top = float.NegativeInfinity;
            var key = new Vector2Int(Bucket(p.x), Bucket(p.y));
            if (resident != null)
            {
                Vector2Int cell = key - resident.Origin;
                if ((uint)cell.x < resident.Size.x && (uint)cell.y < resident.Size.y)
                {
                    int offset = cell.y * resident.Size.x + cell.x;
                    for (int i = resident.Offsets[offset]; i < resident.Offsets[offset + 1]; i++)
                        Consider(resident.Faces[resident.Indices[i]]);
                }
            }
            if (buckets.TryGetValue(key, out var list))
                foreach (int index in list) Consider(GetFace(index));
            height = top;
            face = best;
            return !float.IsNegativeInfinity(top);

            void Consider(in Face f)
            {
                if(!f.Rect.Contains(p))return;
                Vector2 a=new Vector2(f.A.x,f.A.z),b=new Vector2(f.B.x,f.B.z),c=new Vector2(f.C.x,f.C.z);
                float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);
                if(Mathf.Abs(det)<1e-8f)return;
                float u=((b.y-c.y)*(p.x-c.x)+(c.x-b.x)*(p.y-c.y))/det;
                float v=((c.y-a.y)*(p.x-c.x)+(a.x-c.x)*(p.y-c.y))/det;
                if(u<-.0001f||v<-.0001f||u+v>1.0001f)return;
                float y=u*f.A.y+v*f.B.y+(1-u-v)*f.C.y;
                if(y<=top)return;
                top=y;best=f;
            }
        }
        internal readonly struct Face
        {
            internal readonly Vector3 A,B,C,Normal; internal readonly FootstepGroundKind Kind; internal readonly Rect Rect;
            internal Face(Vector3 a,Vector3 b,Vector3 c,Vector3 n,FootstepGroundKind k)
            { A=a;B=b;C=c;Normal=n;Kind=k;Rect=UnityEngine.Rect.MinMaxRect(Mathf.Min(a.x,Mathf.Min(b.x,c.x)),
                Mathf.Min(a.z,Mathf.Min(b.z,c.z)),Mathf.Max(a.x,Mathf.Max(b.x,c.x)),Mathf.Max(a.z,Mathf.Max(b.z,c.z))); }
        }
        private readonly struct Obstacle
        {
            internal readonly Bounds Bounds;
            internal readonly Collider Shape;
            internal readonly Vector2[] Path;
            internal readonly bool Exact;
            internal readonly bool Groomed;
            internal Obstacle(Bounds bounds, Collider shape, Vector2[] path = null, bool exact = false, bool groomed = false)
            { Bounds=bounds; Shape=shape; Path=path; Exact=exact; Groomed=groomed; }
        }
    }
}
