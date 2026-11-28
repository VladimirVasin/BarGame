using System;
using System.Collections;
using System.Collections.Generic;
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
        private readonly Bank west, east;
        private CityStreetSurfacePlan streets;
        private CityLitterInstancer litter;
        private bool suspended;
        private bool geometryPublished;

        internal CityBankStreaming(CityLayout layout, CityDistrictStreamingPlan plan, bool ridge)
        {
            this.layout = layout;
            this.plan = plan;
            this.ridge = ridge;
            west = new Bank(ridge ? "Ridge West" : "City West");
            east = new Bank(ridge ? "Ridge East" : "City East");
        }

        internal void AddLitter(CityLitterPart part)
        {
            Bank bank = BankAt(part.Position);
            bank.Litter.Add(part);
            bank.Include(part.Footprint);
        }

        internal void SetLitterResources(CityStreetSurfacePlan streetPlan, CityLitterInstancer instancer,
            Transform paletteRoot)
        {
            streets = streetPlan;
            litter = instancer;
            litter.SharePalette(paletteRoot);
        }

        internal void AddPlant(CityRidgeVegetationPlan.Plant plant)
        {
            Bank bank = BankAt(plant.Origin);
            bank.Plants.Add(plant);
            bank.Include(plant.Bounds);
        }

        internal Transform GeometryParent(Transform districtWorld, Bounds bounds) =>
            GeometryParent(districtWorld, Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z));

        internal Transform GeometryParent(Transform districtWorld, Rect footprint)
        {
            var bank = BankAt(new Vector3(footprint.center.x, 0f, footprint.center.y));
            if (bank.Geometry == null)
            {
                bank.Geometry = new GameObject(bank.Name + " Geometry").transform;
                bank.Geometry.SetParent(districtWorld, false);
            }
            bank.Include(footprint);
            return bank.Geometry;
        }

        internal void OwnTerrain(Transform districtWorld, GameObject terrain, Bounds bounds, Transform separateCollider = null)
        {
            // A sector straddling the river or saddle serves both banks.
            if (plan.IsWestBank(bounds.min, ridge) != plan.IsWestBank(bounds.max, ridge)) return;
            Transform parent = GeometryParent(districtWorld, bounds);
            terrain.transform.SetParent(parent, true);
            if (separateCollider != null) separateCollider.SetParent(parent, true);
        }

        internal void PublishGeometry(Vector3 arrival)
        {
            geometryPublished = true;
            Publish(west);
            Publish(east);

            void Publish(Bank bank)
            {
                if (bank.Geometry == null) return;
                bank.CacheScene = bank.Geometry.gameObject.scene;
                if (bank.Root != null ||
                    bank.DistanceSquared(arrival, arrival) <=
                    CityDistrictStreamingPlan.PreloadDistance * CityDistrictStreamingPlan.PreloadDistance)
                    Open(bank);
                else
                    bank.ParkGeometry();
            }
        }

        internal Transform GeometryRoot(bool western)
        {
            if (!geometryPublished) return null;
            return (western ? west : east).Geometry;
        }

        internal Scene ReadySceneAt(Vector3 point)
        {
            Bank bank = BankAt(point);
            return bank.Ready ? bank.Scene : default;
        }

        internal Transform ReadyRoot(bool western)
        {
            Bank bank = western ? west : east;
            return bank.Ready ? bank.Scenery : null;
        }

        private Bank BankAt(Vector3 point) => plan.IsWestBank(point, ridge) ? west : east;

        internal IEnumerator PrepareArrivalSteps(Vector3 arrival)
        {
            float preload = CityDistrictStreamingPlan.PreloadDistance;
            foreach (Bank bank in new[] { west, east })
            {
                if (bank.DistanceSquared(arrival, arrival) > preload * preload) continue;
                if (geometryPublished && bank.Geometry != null) Open(bank);
                while (bank.NeedsWork)
                {
                    BuildNext(bank);
                    yield return new CompositionStep("city_bank_scenery", .99f);
                }
            }
        }

        internal void Update(Vector3 hero, Camera view, bool aboard, long deadline)
        {
            if (suspended) return;
            float preload = aboard ? CityDistrictStreamingPlan.PassengerPreloadDistance : CityDistrictStreamingPlan.PreloadDistance;
            float release = aboard ? CityDistrictStreamingPlan.PassengerReleaseDistance : CityDistrictStreamingPlan.ReleaseDistance;
            preload = Mathf.Max(preload, view.farClipPlane + ViewMargin);
            release = Mathf.Max(release, preload + ViewMargin);

            Vector3 camera = view.transform.position;
            float westDistance = west.DistanceSquared(hero, camera);
            float eastDistance = east.DistanceSquared(hero, camera);
            float releaseSquared = release * release;
            if (westDistance > releaseSquared) west.Release();
            if (eastDistance > releaseSquared) east.Release();
            float preloadSquared = preload * preload;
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
                while (bank.NeedsWork && Stopwatch.GetTimestamp() < deadline) BuildNext(bank);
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

        private void BuildNext(Bank bank)
        {
            Open(bank);
            if (bank.Scenery == null)
            {
                bank.Scenery = new GameObject(ridge ? CityRidgeVegetationPlan.RootName : CityLitterWorldBuilder.RootName).transform;
                bank.Scenery.gameObject.SetActive(false);
                bank.Scenery.SetParent(bank.Root.transform, false);
            }
            int index = bank.Built;
            if (index < bank.Litter.Count)
                CityLitterWorldBuilder.Place(bank.Scenery, layout, streets, litter, bank.Litter[index]);
            else
                CityRidgeVegetationPlan.Place(bank.Scenery, bank.Plants[index - bank.Litter.Count]);
            bank.Built++;
            if (bank.Ready) bank.Scenery.gameObject.SetActive(true);
        }

        internal void SetSuspended(bool value)
        {
            suspended = value;
            west.ApplyVisibility(value);
            east.ApplyVisibility(value);
        }

        public void Dispose()
        {
            west.Release(disposing: true);
            east.Release(disposing: true);
        }

        private sealed class Bank
        {
            internal readonly string Name;
            internal readonly List<CityLitterPart> Litter = new();
            internal readonly List<CityRidgeVegetationPlan.Plant> Plants = new();
            internal Scene Scene, CacheScene;
            internal GameObject Root;
            internal Transform Geometry, Scenery;
            internal int Built;
            private Rect bounds;
            private bool hasBounds;

            internal Bank(string name) => Name = name;
            private int Count => Litter.Count + Plants.Count;
            internal bool NeedsWork => Built < Count;
            internal bool Ready => Root != null && !NeedsWork;

            internal void Include(Rect footprint)
            {
                bounds = hasBounds
                    ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, footprint.xMin), Mathf.Min(bounds.yMin, footprint.yMin),
                        Mathf.Max(bounds.xMax, footprint.xMax), Mathf.Max(bounds.yMax, footprint.yMax))
                    : footprint;
                hasBounds = true;
            }

            internal float DistanceSquared(Vector3 hero, Vector3 camera) => hasBounds
                ? Mathf.Min(SquaredDistance(hero), SquaredDistance(camera))
                : float.PositiveInfinity;

            private float SquaredDistance(Vector3 point)
            {
                float dx = point.x - Mathf.Clamp(point.x, bounds.xMin, bounds.xMax);
                float dz = point.z - Mathf.Clamp(point.z, bounds.yMin, bounds.yMax);
                return dx * dx + dz * dz;
            }

            internal void ApplyVisibility(bool suspended)
            {
                if (Root != null) Root.SetActive(!suspended);
            }

            internal void ParkGeometry()
            {
                // Keep the fitted geometry and its light bindings for this
                // district's lifetime. The additive scene owns it while active.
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
                Scenery = null;
                Built = 0;
            }
        }
    }
}
