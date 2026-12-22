using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>Owns each bank's geometry and local scenery over the common routes.</summary>
    internal sealed class CityBankStreaming : IDisposable
    {
        private const float ViewMargin = 12f;
        internal const double FrameBudgetMilliseconds = 2d;
        private static int sceneSequence;

        private readonly CityLayout layout;
        private readonly CityDistrictStreamingPlan plan;
        private readonly bool ridge;
        internal bool IsRidge => ridge;
        private readonly Bank west, east;
        private readonly Action<Vector3Int, bool> detailVisibility;

#if UNITY_EDITOR
        internal Dictionary<Transform, Vector3Int> ExportSectorOwners()
        {
            var result = new Dictionary<Transform, Vector3Int>();
            foreach (Bank bank in new[] { west, east })
                foreach (var entry in bank.Sectors) result.Add(entry.Value.Root, entry.Value.Key);
            return result;
        }
#endif
        private CityStreetSurfacePlan streets;
        private CityLitterInstancer litter;
        private readonly Vector3[] frustum = new Vector3[4];
        private bool suspended;
        private bool geometryPublished;
        private Sector reading;
        private TerrainPiece pending;

        internal CityBankStreaming(CityLayout layout, CityDistrictStreamingPlan plan, bool ridge, Action<Vector3Int, bool> detailVisibility = null)
        {
            this.layout = layout;
            this.plan = plan;
            this.ridge = ridge;
            this.detailVisibility = detailVisibility;
            west = new Bank(ridge ? "Ridge West" : "City West", 0, this);
            east = new Bank(ridge ? "Ridge East" : "City East", 1, this);
        }

        internal void AddLitter(Transform world, CityLitterPart part)
        {
            var sector = GetSector(world, part.Footprint, out _);
            sector.Scenery.Add(root => CityLitterWorldBuilder.Place(root, layout, streets, litter, part));
        }

        internal void SetLitterResources(CityStreetSurfacePlan streetPlan, CityLitterInstancer instancer,
            Transform paletteRoot)
        {
            streets = streetPlan;
            litter = instancer;
            litter.SharePalette(paletteRoot);
        }

        internal void AddPlant(Transform world, CityRidgeVegetationPlan.Plant plant)
        {
            var sector = GetSector(world, plant.Bounds, out _);
            sector.Scenery.Add(root => CityRidgeVegetationPlan.Place(root, plant));
        }

        internal Transform GeometryParent(Transform districtWorld, Bounds bounds) =>
            GeometryParent(districtWorld, Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z));

        internal Transform GeometryParent(Transform districtWorld, Rect footprint) =>
            GetSector(districtWorld, footprint, out _).Root;

        private Sector GetSector(Transform districtWorld, Rect footprint, out Bank bank)
        {
            bank = BankAt(new Vector3(footprint.center.x, 0f, footprint.center.y));
            if (bank.Geometry == null)
            {
                bank.Geometry = new GameObject(bank.Name + " Geometry").transform;
                bank.Geometry.SetParent(districtWorld, false);
            }
            bank.Include(footprint);
            return bank.SectorFor(footprint);
        }

        internal void OwnTerrain(Transform districtWorld, GameObject terrain, Bounds bounds, Transform separateCollider = null)
        {
            // A sector straddling the river or saddle serves both banks.
            if (plan.IsWestBank(bounds.min, ridge) != plan.IsWestBank(bounds.max, ridge)) return;
            Transform parent = GeometryParent(districtWorld, bounds);
            terrain.transform.SetParent(parent, true);
            if (separateCollider != null) separateCollider.SetParent(parent, true);
        }

        // The fitted triangle boundaries are shared with the road, including triangles
        // which extend outside their centroid cell. Queue by the actual mesh extent.
        internal bool QueueTerrain(Transform world, Rect bounds, Action<Transform> construct, Func<Task> prepare = null)
        {
            Vector3 westCorner = new Vector3(bounds.xMin, 0, bounds.yMin);
            Vector3 eastCorner = new Vector3(bounds.xMax, 0, bounds.yMax);
            if (plan.IsWestBank(westCorner, ridge) != plan.IsWestBank(eastCorner, ridge)) return false;
            Sector sector = GetSector(world, bounds, out Bank bank);
            sector.Construction.Add(new TerrainPiece(prepare, () =>
            {
                construct(sector.Root);
                bank.GeometryChanged(sector);
            }));
            PendingTerrainCount++;
            return true;
        }

        internal int PendingTerrainCount { get; private set; }
        internal IReadOnlyDictionary<Transform, int> RainSectors(bool western) => (western ? west : east).RainSectors;
        internal int GeometryRevision(bool western) => (western ? west : east).GeometryRevision;

        // farClipPlane measures depth along the view axis. Its far corners can see
        // past that distance, especially in widescreen and on a pitched camera.
        internal float ViewReach(Camera view)
        {
            if (view == null) return CityDistrictStreamingPlan.PreloadDistance;
            view.CalculateFrustumCorners(new Rect(0, 0, 1, 1), view.farClipPlane,
                Camera.MonoOrStereoscopicEye.Mono, frustum);
            float radiusSquared = 0;
            foreach (var corner in frustum) radiusSquared = Mathf.Max(radiusSquared, corner.sqrMagnitude);
            return Mathf.Sqrt(radiusSquared);
        }

        internal void PublishGeometry(Vector3 arrival, Camera view)
        {
            float reach = ViewReach(view) + ViewMargin;
            Vector3 camera = view != null ? view.transform.position : arrival;
            geometryPublished = true;
            Publish(west);
            Publish(east);

            void Publish(Bank bank)
            {
                if (bank.Geometry == null) return;
                foreach (Sector sector in bank.Sectors.Values)
                {
                    bool needed = sector.Distance(arrival, camera) <= reach * reach;
                    if (needed) CompleteSector(bank, sector);
                    sector.SetVisible(needed, publish: true);
                }
                bank.CacheScene = bank.Geometry.gameObject.scene;
                if (bank.Root != null ||
                    bank.DistanceSquared(arrival, camera) <= reach * reach)
                    Open(bank);
                else
                    bank.ParkGeometry();
            }
        }

        // Only the rain snapshot may inspect unpublished parents, to exclude
        // them from the permanent world tree before moving them into bank scenes.
        internal bool OwnsUnpublishedGeometry(Transform part) =>
            (west.Geometry != null && part.IsChildOf(west.Geometry)) ||
            (east.Geometry != null && part.IsChildOf(east.Geometry));

        internal Transform GeometryRoot(bool western)
        {
            if (!geometryPublished) return null;
            return (western ? west : east).Geometry;
        }

        internal Scene ReadySceneAt(Vector3 point)
        {
            Bank bank = BankAt(point);
            return bank.Root != null ? bank.Scene : default;
        }

        private Bank BankAt(Vector3 point) => plan.IsWestBank(point, ridge) ? west : east;

        private enum Preparation { Arrival, Publish, Background }

        private float ArrivalReach(Camera view) =>
            Mathf.Max(CityDistrictStreamingPlan.PreloadDistance, ViewReach(view) + ViewMargin);

        internal IEnumerator PrepareArrivalSteps(Vector3 arrival, Camera view = null) =>
            PrepareSectors(arrival, arrival, ArrivalReach(view), Preparation.Arrival);

        // Cover the entire landing search without opening a bank scene or
        // changing visibility while a different location owns the camera.
        internal IEnumerator PreloadArrivalSteps(Vector3 origin, Camera view, float searchRadius) =>
            PrepareSectors(origin, origin, ArrivalReach(view) + searchRadius, Preparation.Background);

        // Prepare the same footprint as PublishGeometry, without announcing
        // visibility yet. Publication rechecks the live camera and hero in
        // case they moved while the adjacent district was streaming.
        internal IEnumerator PrepareVisibleSteps(Vector3 arrival, Camera view) =>
            PrepareSectors(arrival, view != null ? view.transform.position : arrival,
                ViewReach(view) + ViewMargin, Preparation.Publish);

        private IEnumerator PrepareSectors(Vector3 arrival, Vector3 camera, float preload, Preparation mode)
        {
            var banks = new[] { west, east };
            foreach (Bank bank in banks)
            {
                if (bank.DistanceSquared(arrival, camera) > preload * preload) continue;
                if (mode != Preparation.Background && geometryPublished && bank.Geometry != null) Open(bank);
                foreach (Sector sector in bank.Sectors.Values)
                {
                    if (sector.Distance(arrival, camera) > preload * preload) continue;
                    // A loading screen, teleport or adjacent district may be
                    // preparing many sectors. Await each part before publishing
                    // it. Do not eagerly inflate the entire destination.
                    while (sector.Next != null)
                    {
                        TerrainPiece piece = sector.Next;
                        yield return piece.Start();
                        if (sector.Next != piece) continue; // Live traversal took it.
                        sector.BuildTerrain();
                        yield return new CompositionStep(mode == Preparation.Publish
                            ? "district_visible_sector" : "city_ground_sector", .99f);
                    }
                    while (BuildScenery(bank, sector)) yield return new CompositionStep("city_bank_scenery", .99f);
                    if (mode == Preparation.Arrival) sector.SetVisible(true);
                }
            }
        }

        internal void Update(Vector3 hero, Camera view, Vector3 ahead, bool aboard, long deadline)
        {
            if (suspended) return;
            float preload = aboard ? CityDistrictStreamingPlan.PassengerPreloadDistance : CityDistrictStreamingPlan.PreloadDistance;
            float release = aboard ? CityDistrictStreamingPlan.PassengerReleaseDistance : CityDistrictStreamingPlan.ReleaseDistance;
            float visible = ViewReach(view) + ViewMargin;
            preload = Mathf.Max(preload, visible + (aboard ? CityDistrictStreamingPlan.PassengerPreloadDistance -
                CityDistrictStreamingPlan.PreloadDistance : ViewMargin));
            release = Mathf.Max(release, preload + ViewMargin);

            Vector3 camera = view.transform.position;
            float westDistance = Mathf.Min(west.DistanceSquared(hero, camera), west.DistanceSquared(ahead, camera));
            float eastDistance = Mathf.Min(east.DistanceSquared(hero, camera), east.DistanceSquared(ahead, camera));
            float releaseSquared = release * release;
            if (westDistance > releaseSquared) west.Release();
            if (eastDistance > releaseSquared) east.Release();
            float preloadSquared = preload * preload;
            // The read slot includes the waiting upload. A free worker
            // alone is not permission to inflate more terrain. The bus can
            // expose a whole bank in a frame, even with a placement deadline.
            if (pending != null && (reading.Next != pending || pending.Ready && Stopwatch.GetTimestamp() < deadline))
            {
                if (reading.Next == pending) reading.BuildTerrain();
                reading = null;
                pending = null;
            }
            if (pending == null && PendingTerrainCount > 0)
            {
                float best = float.PositiveInfinity;
                if (westDistance <= preloadSquared) Consider(west);
                if (eastDistance <= preloadSquared) Consider(east);
                if (reading != null)
                {
                    pending = reading.Next;
                    pending.Start();
                }

                void Consider(Bank bank)
                {
                    foreach (Sector candidate in bank.Sectors.Values)
                    {
                        if (candidate.Next == null) continue;
                        float near = candidate.Distance(hero, camera);
                        float distance = ahead == hero ? near : Mathf.Min(near, SquaredDistance(candidate.Bounds, ahead));
                        if (distance > preloadSquared) continue;
                        // A sector in view always wins over speculative work.
                        float priority = near <= visible * visible ? near : visible * visible + distance;
                        if (priority >= best) continue;
                        best = priority;
                        reading = candidate;
                    }
                }
            }
            if (westDistance <= eastDistance)
            {
                Advance(west, westDistance);
                Advance(east, eastDistance);
            }
            else
            {
                Advance(east, eastDistance);
                Advance(west, westDistance);
            }

            void Advance(Bank bank, float distance)
            {
                if (distance > preloadSquared) return;
                if (bank.Geometry != null && bank.Root == null) Open(bank);
                foreach (Sector sector in bank.Sectors.Values)
                {
                    float separation = sector.Distance(hero, camera);
                    if (separation <= visible * visible)
                    {
                        if (sector.Construction.Count != 0 && sector.Distance(hero, hero) < ViewMargin * ViewMargin)
                            while (sector.BuildTerrain()) { }
                        if (sector.Construction.Count != 0) continue;
                        sector.SetVisible(true);
                        while (Stopwatch.GetTimestamp() < deadline && BuildScenery(bank, sector)) { }
                    }
                    else if (Mathf.Min(separation, sector.Distance(ahead, camera)) <= preloadSquared)
                    {
                        if (sector.Next != null) continue;
                        while (Stopwatch.GetTimestamp() < deadline && BuildScenery(bank, sector)) { }
                        sector.SetVisible(true);
                    }
                    else if (separation > releaseSquared) sector.SetVisible(false);
                }
            }
        }

        private void Open(Bank bank)
        {
            if (bank.Root == null)
            {
                bank.Scene = SceneManager.CreateScene(bank.Name + " " + ++sceneSequence);
                bank.Root = new GameObject(bank.Name);
                SceneManager.MoveGameObjectToScene(bank.Root, bank.Scene);
                bank.Root.SetActive(!suspended);
            }
            if (!geometryPublished || bank.Geometry == null || bank.Geometry.parent == bank.Root.transform) return;
            bank.Geometry.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(bank.Geometry.gameObject, bank.Scene);
            bank.Geometry.SetParent(bank.Root.transform, true);
            bank.Geometry.gameObject.SetActive(true);
        }

        private void CompleteSector(Bank bank, Sector sector)
        {
            while (sector.BuildTerrain()) { }
            while (BuildScenery(bank, sector)) { }
        }

        private bool BuildScenery(Bank bank, Sector sector)
        {
            if (sector.Built >= sector.Scenery.Count) return false;
            if (sector.SceneryRoot == null)
            {
                string name = ridge ? CityRidgeVegetationPlan.RootName : CityLitterWorldBuilder.RootName;
                sector.SceneryRoot = new GameObject(name).transform;
                sector.SceneryRoot.SetParent(sector.Root, false);
            }
            sector.Scenery[sector.Built](sector.SceneryRoot);
            sector.Built++;
            bank.GeometryChanged(sector);
            return true;
        }

        internal void SetSuspended(bool value)
        {
            suspended = value;
            west.ApplyVisibility(value);
            east.ApplyVisibility(value);
        }

        public void Dispose()
        {
            pending = null;
            reading = null;
            west.Release(disposing: true);
            east.Release(disposing: true);
        }

        // Readiness queries must never launch work. Urgent physical
        // arrivals can bypass the queue and synchronously place a single
        // part, joining an existing read if it has already started.
        internal sealed class TerrainPiece
        {
            private readonly Func<Task> prepare;
            private readonly Action place;
            private Task read;
            internal TerrainPiece(Func<Task> prepare, Action place)
            {
                this.prepare = prepare;
                this.place = place;
            }

            internal bool Ready => prepare == null || read != null && read.IsCompleted;
            internal Task Start() => read ??= prepare?.Invoke() ?? Task.CompletedTask;

            internal void Place()
            {
                read?.GetAwaiter().GetResult();
                place();
            }
        }

        private sealed class Sector
        {
            internal Rect Bounds;
            internal readonly List<TerrainPiece> Construction = new();
            internal TerrainPiece Next => Construction.Count == 0 ? null : Construction[Construction.Count - 1];
            internal readonly List<Action<Transform>> Scenery = new();
            internal int Built;
            internal Transform SceneryRoot;
            internal readonly Transform Root;
            internal readonly Vector3Int Key;
            private readonly CityBankStreaming owner;
            internal Sector(Vector2Int key, Rect bounds, Transform parent, Bank bank)
            {
                Bounds = bounds;
                Key = new Vector3Int(key.x, key.y, bank.Side);
                owner = bank.Owner;
                Root = new GameObject("City sector " + key).transform;
                Root.SetParent(parent, false);
            }

            internal float Distance(Vector3 hero, Vector3 camera) =>
                Mathf.Min(SquaredDistance(Bounds, hero), SquaredDistance(Bounds, camera));

            internal bool BuildTerrain()
            {
                int index = Construction.Count - 1;
                if (index < 0) return false;
                Construction[index].Place();
                Construction.RemoveAt(index);
                owner.PendingTerrainCount--;
                return true;
            }

            internal void SetVisible(bool visible, bool publish = false)
            {
                if (Root.gameObject.activeSelf != visible || publish)
                {
                    Root.gameObject.SetActive(visible);
                    if (owner.geometryPublished) owner.detailVisibility?.Invoke(Key, visible);
                }
                if (!visible && SceneryRoot != null)
                {
                    SceneryRoot.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(SceneryRoot.gameObject);
                    SceneryRoot = null;
                    Built = 0;
                }
            }
        }

        private static float SquaredDistance(Rect bounds, Vector3 point)
        {
            float dx = point.x - Mathf.Clamp(point.x, bounds.xMin, bounds.xMax);
            float dz = point.z - Mathf.Clamp(point.z, bounds.yMin, bounds.yMax);
            return dx * dx + dz * dz;
        }

        private sealed class Bank
        {
            internal readonly string Name;
            internal readonly int Side;
            internal readonly CityBankStreaming Owner;
            internal readonly Dictionary<Vector2Int, Sector> Sectors = new();
            internal int GeometryRevision;
            internal Sector SectorFor(Rect footprint)
            {
                Vector2 middle = footprint.center / CityGroundSurfaceSystem.SectorSize;
                var key = new Vector2Int(Mathf.FloorToInt(middle.x), Mathf.FloorToInt(middle.y));
                if (!Sectors.TryGetValue(key, out Sector sector))
                {
                    sector = new Sector(key, footprint, Geometry, this);
                    Sectors.Add(key, sector);
                    RainSectors.Add(sector.Root, 0);
                }
                else
                    sector.Bounds = Rect.MinMaxRect(Mathf.Min(sector.Bounds.xMin, footprint.xMin),
                        Mathf.Min(sector.Bounds.yMin, footprint.yMin), Mathf.Max(sector.Bounds.xMax, footprint.xMax),
                        Mathf.Max(sector.Bounds.yMax, footprint.yMax));
                return sector;
            }
            internal readonly Dictionary<Transform, int> RainSectors = new();
            internal void GeometryChanged(Sector sector) => RainSectors[sector.Root] = ++GeometryRevision;

            internal Scene Scene, CacheScene;
            internal GameObject Root;
            internal Transform Geometry;
            private Rect bounds;
            private bool hasBounds;

            internal Bank(string name, int side, CityBankStreaming owner)
            { Name = name; Side = side; Owner = owner; }

            internal void Include(Rect footprint)
            {
                bounds = hasBounds
                    ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, footprint.xMin), Mathf.Min(bounds.yMin, footprint.yMin),
                        Mathf.Max(bounds.xMax, footprint.xMax), Mathf.Max(bounds.yMax, footprint.yMax))
                    : footprint;
                hasBounds = true;
            }

            internal float DistanceSquared(Vector3 hero, Vector3 camera) => hasBounds
                ? Mathf.Min(SquaredDistance(bounds, hero), SquaredDistance(bounds, camera))
                : float.PositiveInfinity;

            internal void ApplyVisibility(bool suspended)
            {
                if (Root != null) Root.SetActive(!suspended);
            }

            internal void ParkGeometry()
            {
                // Keep the fitted geometry and its light bindings for this
                // district's lifetime. The additive scene owns it while active.
                foreach (Sector sector in Sectors.Values) sector.SetVisible(false);
                Geometry.gameObject.SetActive(false);
                Geometry.SetParent(null, true);
                if (Geometry.gameObject.scene != CacheScene)
                    SceneManager.MoveGameObjectToScene(Geometry.gameObject, CacheScene);
            }

            internal void Release(bool disposing = false)
            {
                if (Geometry != null)
                {
                    if (disposing)
                    {
                        Geometry.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(Geometry.gameObject);
                        Geometry = null;
                    }
                    else if (Root != null && Geometry.parent == Root.transform)
                        ParkGeometry();
                }
                if (Root != null) Root.SetActive(false);
                if (Scene.IsValid() && Scene.isLoaded && Scene != SceneManager.GetActiveScene())
                    SceneManager.UnloadSceneAsync(Scene);
                Scene = default;
                Root = null;
            }
        }
    }
}
