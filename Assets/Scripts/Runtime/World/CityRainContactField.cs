using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>One small batch of near rain strokes and their surface responses.</summary>
    [DefaultExecutionOrder(410), DisallowMultipleComponent]
    internal sealed partial class CityRainContactField : MonoBehaviour
    {
        internal const int MaximumDrops = 128;
        internal const int MaximumWaterRings = 20;
        private const int MaximumGrassContacts = 12;
        internal const float DetailRadius = 12f;
        private const int MaximumSpawnsPerFrame = 8;
        private const int MaximumQuads = 3 * MaximumDrops + RunoffQuadBudget + SprayQuadBudget + WalkerDripBudget + 2 * TrackCapacity;
        private const float MaximumViewDistance = 26f;
#if BP_GRAPHICS_BENCH
        private static readonly Unity.Profiling.ProfilerMarker ContactQueryMarker = new("City.RainContactQueries");
#endif
        private static readonly int WaterHitsId = Shader.PropertyToID("_CityRainWaterHits");
        private static readonly int WaterCountId = Shader.PropertyToID("_CityRainWaterHitCount");
        private static readonly int GrassHitsId = Shader.PropertyToID("_CityRainGrassHits");
        private static readonly int GrassCountId = Shader.PropertyToID("_CityRainGrassHitCount");
        private static readonly int ViewId = Shader.PropertyToID("_CityRainView");
        private static readonly List<CityRainContactField> Fields = new List<CityRainContactField>(2);

        private static readonly Color32 FallingTint = new Color32(183, 198, 207, 104);
        private static readonly Color32 StoneTint = new Color32(161, 178, 183, 130);
        private static readonly Color32 MetalTint = new Color32(190, 199, 199, 155);
        private static readonly Color32 TimberTint = new Color32(147, 156, 152, 106);
        private static readonly Color32 LeafTint = new Color32(152, 175, 153, 108);
        private static readonly Color32 DarkTint = new Color32(18, 22, 21, 87);

        private struct Drop
        {
            internal CityRainSurfaceIndex.Contact Hit;
            internal Vector3 OriginalPoint, Direction;
            internal float Elapsed, TravelTime, Speed, Variation, Opacity;
            internal bool HasLanded;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            internal Vector3 Position;
            internal Color32 Color;
            internal Vector2 UV;
        }

        private readonly Drop[] drops = new Drop[MaximumDrops];
        private readonly Vertex[] vertices = new Vertex[MaximumQuads * 4];
        private readonly Vector4[] waterHits = new Vector4[MaximumWaterRings];
        private readonly Vector4[] grassHits = new Vector4[MaximumGrassContacts];
        private CityRainSurfaceIndex surfaces;
        private CityRainField rain;
        private Camera view;
        private Transform world, additionalGeometry, hero, truck, car;
        private Collider homeShelter;
        private CityBusDirector[] buses;
        private CityAmbientTraffic ambientTraffic;
        internal void BindAmbient(CityAmbientTraffic traffic) => ambientTraffic = traffic;
        internal void BindFerryman(Transform movingCar) => car = movingCar;
        private readonly Transform[] bankGeometry = new Transform[4];
        private readonly Scene[] movingBankScenes = new Scene[4];
        private readonly int[] bankRevisions = new int[4];
        private readonly IReadOnlyDictionary<Transform, int>[] bankSectors = new IReadOnlyDictionary<Transform, int>[4];
        internal void BindBankGeometry(int index, Transform root, int revision, IReadOnlyDictionary<Transform, int> sectors)
        {
            bankRevisions[index] = revision;
            bankSectors[index] = sectors;
            if (ReferenceEquals(bankGeometry[index], root)) return;
            bankGeometry[index] = root;
            dirty = true;
        }

        private int geometryRevision;

        internal System.Collections.IEnumerator PrepareBankSteps(CityBankStreaming banks,
            Transform extra, CityRainSurfaceIndex.PreparedDistrict snapshot)
        {
            snapshot.Revision = geometryRevision;
            snapshot.Extra = extra;
            foreach (var step in surfaces.PrepareBank(snapshot.West, banks.RainSectors(true))) yield return step;
            foreach (var step in surfaces.PrepareBank(snapshot.East, banks.RainSectors(false))) yield return step;
            foreach (var step in surfaces.PrepareStatic(snapshot, world, banks)) yield return step;
        }

        internal void InstallDistrict(CityRainSurfaceIndex.PreparedDistrict snapshot, int first)
        {
            if (!isActiveAndEnabled || snapshot.Revision != geometryRevision ||
                !ReferenceEquals(snapshot.Extra, additionalGeometry)) return;
            surfaces.InstallBank(first, bankGeometry[first], snapshot.West);
            surfaces.InstallBank(first + 1, bankGeometry[first + 1], snapshot.East);
            surfaces.InstallStatic(snapshot);
            RebuildRunoff();
        }

        private void PrepareSurfaces()
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.RainSurfaces);
#endif
            if (dirty) RebuildGeometry();
            for (int i = 0; i < bankGeometry.Length; i++)
                surfaces.BindBank(i, bankGeometry[i], bankRevisions[i], bankSectors[i]);
            surfaces.BeginFrame();
        }
        internal void BindDistrict(Transform additional, Transform movingTruck,
            CityRainDripEdge[] lowerEdges, CityRainDripEdge[] ridgeEdges)
        {
            // Stops are created after the rain field and can live in a separate scene.
            edges.Clear();
            if (lowerEdges != null) edges.AddRange(lowerEdges);
            if (ridgeEdges != null) edges.AddRange(ridgeEdges);
            additionalGeometry = additional;
            truck = movingTruck;
            dirty = true;
            hasFocus = false;
        }
        private readonly List<CityRainDripEdge> edges = new();
        internal IReadOnlyList<CityRainDripEdge> DripEdges => edges;
        private Material material;
        private Mesh mesh;
        private Bounds batchBounds;
        private uint random;
        private float spawnCredit;
        private float nextDrip;
        private int active, quads, waterCount, grassCount;
        private bool dirty = true;
        private bool attemptedBatch;
        private bool hasFocus;
        private Vector3 lastFocus;

        internal int ActiveDropCount => active;
        internal int VisibleQuadCount => quads;
        internal int WaterRingCount => waterCount;

        private void Awake() => surfaces = new CityRainSurfaceIndex();

        internal void Initialize(CityRainField field, Camera camera, Transform geometry,
            int seed, Transform player, CityBusDirector[] transit, Transform movingTruck,
            Transform movingCar, Transform balcony, Collider shelteredInterior)
        {
            rain = field;
            view = camera;
            world = geometry;
            hero = player;
            buses = transit;
            truck = movingTruck;
            car = movingCar;
            additionalGeometry = balcony;
            homeShelter = shelteredInterior;
            random = unchecked((uint)seed) ^ 0x91CB983Bu;
            if (random == 0) random = 1;
            world.GetComponentsInChildren(true, edges);
        }

        internal static void InvalidateGeometry(Scene scene)
        {
            foreach (CityRainContactField field in Fields)
                if (field.gameObject.scene == scene)
                {
                    field.geometryRevision++;
                    field.dirty = true;
                }
        }

        private void OnEnable()
        {
            Fields.Add(this);
            RenderPipelineManager.beginCameraRendering += BindSurfaceContacts;
            RenderPipelineManager.endCameraRendering += UnbindSurfaceContacts;
        }

        private void OnDisable()
        {
            stepCursor = stepCount = 0;
            trackCount = trackCursor = 0;
            CityStreetWake.End(this);
            Fields.Remove(this);
            RenderPipelineManager.beginCameraRendering -= BindSurfaceContacts;
            RenderPipelineManager.endCameraRendering -= UnbindSurfaceContacts;
            Shader.SetGlobalInt(WaterCountId, 0);
            Shader.SetGlobalInt(GrassCountId, 0);
            Clear();
            runoffCells.Clear();
            geometryRevision++;
            dirty = true;
            if (rain != null) rain.SetContactFade(Vector4.zero);
        }

        private void OnDestroy()
        {
            surfaces?.Dispose();
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }

        private void Clear()
        {
            Array.Clear(drops, 0, active);
            active = quads = waterCount = grassCount = 0;
            spawnCredit = 0f;
            nextDrip = 0f;
            hasFocus = false;
            ResetRunoff();
        }

        private float afterRain, nextResidual;
        private int edgeCursor;

        private void ResidualDrops()
        {
            if (!rain || !rain.isActiveAndEnabled || !view || GameTimeScaleRuntime.IsPaused) return;
            if (rain.Intensity > .08f) afterRain = Mathf.Max(afterRain, rain.Intensity);
            if (rain.Intensity > .005f || afterRain <= 0f) return;
            afterRain = Mathf.Max(0f, afterRain - Time.deltaTime * .034f);
            if (Time.time < nextResidual || edges.Count == 0) return;
            nextResidual = Time.time + Mathf.Lerp(.51f, .085f, afterRain);
            for (int i = 0; i < Mathf.Min(24, edges.Count); i++)
            {
                edgeCursor = (edgeCursor + 1) % edges.Count;
                var edge = edges[edgeCursor];
                if (!edge || !edge.isActiveAndEnabled) continue;
                Vector3 point = edge.Sample(Mathf.Repeat(Time.time * .69f, 1f));
                if (!LocalAir.Near(point, 9f)) continue;
                LocalAir.Scatter(point, Vector3.down * .16f, LocalAir.Water, 2, .027f, .066f, .48f);
                break;
            }
        }

        private void LateUpdate()
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.Rain);
#endif
            ResidualDrops();
            if (rain == null || !rain.isActiveAndEnabled || rain.RainRenderer == null ||
                !rain.RainRenderer.enabled || rain.FollowTarget == null || view == null ||
                !view.isActiveAndEnabled || rain.Intensity <= .005f)
            {
                if (active != 0 || hasFocus) Clear();
                if (rain != null) rain.SetContactFade(Vector4.zero);
                return;
            }

            Vector3 focus = rain.FollowTarget.position;
            if (hasFocus && (focus - lastFocus).sqrMagnitude > 144f) Clear();
            lastFocus = focus;
            hasFocus = true;
            if (!attemptedBatch)
            {
                attemptedBatch = true;
                CreateBatch();
            }
            if (mesh == null) return;
            rain.SetContactFade(new Vector4(focus.x, focus.y, focus.z, DetailRadius));
            if (!GameTimeScaleRuntime.IsPaused)
                Advance(focus, Mathf.Min(Time.deltaTime, .075f), rain.Intensity);
            Draw(focus);
        }

        private void Advance(Vector3 focus, float deltaTime, float intensity)
        {
            PrepareSurfaces();
            AdvanceRunoff(focus, deltaTime, intensity);
            Vector3 observer = view.transform.position;

            for (int i = active - 1; i >= 0; i--)
            {
                ref Drop drop = ref drops[i];
                if (!drop.Hit.IsVisible)
                {
                    Remove(i);
                    continue;
                }
                drop.Elapsed += deltaTime;
                if (drop.Elapsed < drop.TravelTime) continue;
                if (!drop.HasLanded)
                {
                    drop.HasLanded = true;
                    // The existing rain trace has already rejected sheltered surfaces.
                    if (drop.Hit.Vehicle && drop.Hit.Normal.y > .67f &&
                        (drop.Hit.Point - observer).sqrMagnitude < 64f)
                        LocalAir.Scatter(drop.Hit.Point, drop.Hit.Normal * .58f, LocalAir.Water, 4, .023f, .35f, .14f);
                    else if ((drop.Hit.Kind == CityRainSurfaceKind.Metal || drop.Hit.Kind == CityRainSurfaceKind.Stone) &&
                        drop.Hit.Normal.y > .72f && drop.Hit.Point.y > observer.y - .85f &&
                        (drop.Hit.Point - observer).sqrMagnitude < 49f)
                        CityContactAir.Water(drop.Hit.Point, drop.Hit.Normal, .27f + .23f * intensity, 3);
                    if (drop.Hit.Kind == CityRainSurfaceKind.Glass && drop.Hit.Bus != null &&
                        drop.Hit.Bus.RecordRainHit(drop.Hit.Renderer, drop.Hit.Point))
                    {
                        Remove(i);
                        continue;
                    }
                }
                if (drop.Elapsed - drop.TravelTime >= Lifetime(drop.Hit.Kind)) Remove(i);
            }

            spawnCredit = Mathf.Min(MaximumSpawnsPerFrame, spawnCredit + Mathf.Lerp(12f, 178f, intensity) * deltaTime);
            nextDrip -= deltaTime;
            if (spawnCredit < 1f && nextDrip > 0f) return;
#if BP_GRAPHICS_BENCH
            using var measured = ContactQueryMarker.Auto();
#endif
            PrepareMovingSurfaces(focus);
            view.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion rotation);
            Vector3 forward = rotation * Vector3.forward;
            while (spawnCredit >= 1f)
            {
                spawnCredit -= 1f;
                SpawnRain(focus, intensity, eye, forward);
            }
            if (nextDrip <= 0f)
            {
                nextDrip = Mathf.Lerp(1.75f, .21f, Mathf.Max(intensity, deliveredRain)) * Mathf.Lerp(.7f, 1.3f, Unit());
                SpawnDrip(intensity, eye, forward);
            }
        }

        private void PrepareMovingSurfaces(Vector3 focus)
        {
            surfaces.AddMoving(hero, focus, 4f);
            if (buses != null)
                foreach (CityBusDirector director in buses)
                {
                    CityBusPresentation bus = director != null ? director.Actor?.Presentation : null;
                    if (bus != null) surfaces.AddMoving(bus.transform, focus, 12f, bus);
                }
            surfaces.AddMoving(truck, focus, 15f, vehicle: true);
            surfaces.AddMoving(car, focus, 7f, vehicle: true);
            for (int i = 0; ambientTraffic != null && ambientTraffic.isActiveAndEnabled && i < ambientTraffic.Count; i++)
                surfaces.AddMoving(ambientTraffic.GetCar(i).Driver.transform, focus, 7f, vehicle: true);
            IReadOnlyList<Transform> bodies = NpcFootstepSources.Prune();
            Scene ownScene = gameObject.scene;
            int banks = 0;
            foreach (Transform bank in bankGeometry)
                if (bank != null) movingBankScenes[banks++] = bank.gameObject.scene;
            for (int i = 0; i < bodies.Count; i++)
            {
                Transform body = bodies[i];
                Scene scene = body.gameObject.scene;
                if (scene != ownScene)
                {
                    int bank = 0;
                    while (bank < banks && movingBankScenes[bank] != scene) bank++;
                    if (bank == banks) continue;
                }
                surfaces.AddMoving(body, focus, 4f);
            }
        }

        // The entire visible part of a rain ray must lie within the camera's
        // distance sphere. Only reject when even its most forward point fails
        // NearView. A slanted gust can still carry a drop across the eye plane.
        internal static bool MayLandInView(Ray ray, float limit, Vector3 eye, Vector3 forward)
        {
            const float radius = MaximumViewDistance + .01f;
            Vector3 origin = ray.origin - eye;
            float along = -Vector3.Dot(origin, ray.direction);
            float span2 = radius * radius - (origin + ray.direction * along).sqrMagnitude;
            if (span2 < 0f) return false;
            float half = Mathf.Sqrt(span2);
            float first = Mathf.Max(0f, along - half);
            float last = Mathf.Min(limit, along + half);
            if (last < first) return false;
            float slope = Vector3.Dot(ray.direction, forward);
            return Vector3.Dot(origin, forward) + slope * (slope >= 0f ? last : first) > .14f;
        }

        private void SpawnRain(Vector3 focus, float intensity, Vector3 eye, Vector3 forward)
        {
            Vector2 wind = rain.AppliedWindDrift;
            float speed = Mathf.Lerp(12.5f, 16.5f, Unit());
            float drift = Mathf.Lerp(.55f, 1.05f, Unit());
            Vector3 velocity = new Vector3(wind.x * drift, -speed, wind.y * drift);
            Vector3 direction = velocity.normalized;
            float angle = Unit() * Mathf.PI * 2f;
            bool foreground = homeShelter == null && Unit() < .52f;
            float radius = Mathf.Sqrt(Unit()) * (foreground ? 5f : DetailRadius);
            Vector3 point = focus + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            if (foreground)
            {
                Vector3 flat = forward;
                flat.y = 0f;
                point += flat.normalized * 3.5f;
            }
            var ray = new Ray(point - direction * (55f / -direction.y), direction);
            float range = 79f / -direction.y;
            if (!MayLandInView(ray, range, eye, forward) || !TryHit(ray, range, out var hit, true)) return;
            Vector3 landing = hit.Point;
            if (!NearView(landing, eye, forward)) return;

            float length = Mathf.Lerp(1.25f, 3.1f, Unit());
            // A ray can graze the edge of a face. The short rendered tail
            // lies entirely on the incoming side of its first contact.
            AddDrop(hit, direction, velocity.magnitude, length, Mathf.Lerp(.8f, 1.1f, intensity));
        }

        private void SpawnDrip(float intensity, Vector3 eye, Vector3 forward)
        {
            CityRainDripEdge nearest = null;
            float best = 9f * 9f;
            foreach (CityRainDripEdge edge in edges)
            {
                if (edge == null || !edge.isActiveAndEnabled) continue;
                Vector3 midpoint = edge.Sample(.5f);
                float distance = (midpoint - eye).sqrMagnitude;
                if (distance >= best || !NearView(midpoint, eye, forward)) continue;
                nearest = edge;
                best = distance;
            }
            if (nearest == null) return;
            Vector3 origin = nearest.Sample(Unit());
            Vector2 wind = rain.AppliedWindDrift * .12f;
            Vector3 direction = new Vector3(wind.x, -6f, wind.y).normalized;
            if (!TryHit(new Ray(origin, direction), 5f, out var hit, true)) return;
            float length = Vector3.Distance(origin, hit.Point);
            if (length > .23f) AddDrop(hit, direction, 6f, length, Mathf.Lerp(.83f, 1.1f, intensity));
        }

        private static bool NearView(Vector3 point, Vector3 eye, Vector3 forward)
        {
            Vector3 offset = point - eye;
            return offset.sqrMagnitude < MaximumViewDistance * MaximumViewDistance &&
                Vector3.Dot(forward, offset) > .15f;
        }

        private bool TryHit(Ray ray, float limit, out CityRainSurfaceIndex.Contact hit, bool spawning = false)
        {
            // The apartment's own mass is absent from its passive street
            // reconstruction. Its existing shelter still stops outside rain.
            if (homeShelter != null && homeShelter.Raycast(ray, out RaycastHit roof, limit))
                limit = roof.distance;
            return surfaces.Trace(ray, limit, out hit, spawning) && hit.Kind != CityRainSurfaceKind.Cover;
        }

        // Audio reads the last prepared spatial index. It never rebuilds render
        // geometry or collects moving bodies because a raindrop is due.
        internal bool ProbeSoundSurface(Ray ray, float distance, out CityRainSurfaceIndex.Contact hit)
        {
            hit = default;
            return !dirty && hasFocus && TryHit(ray, distance, out hit);
        }

        internal bool ProbeSurface(Ray ray, float distance, out CityRainSurfaceIndex.Contact hit)
        {
            PrepareSurfaces();
            PrepareMovingSurfaces(rain.FollowTarget.position);
            return TryHit(ray, distance, out hit);
        }

        private void AddDrop(CityRainSurfaceIndex.Contact hit, Vector3 direction, float speed, float length, float opacity)
        {
            if (active == MaximumDrops) return;
            drops[active++] = new Drop
            {
                Hit = hit, OriginalPoint = hit.Point, Direction = direction, TravelTime = length / speed,
                Speed = speed, Variation = Unit(), Opacity = opacity
            };
        }

        private void Remove(int index)
        {
            drops[index] = drops[--active];
            drops[active] = default;
        }

        private static float Lifetime(CityRainSurfaceKind kind) => kind switch
        {
            CityRainSurfaceKind.Water or CityRainSurfaceKind.Puddle => .64f,
            CityRainSurfaceKind.Soil => .42f,
            CityRainSurfaceKind.Glass => .76f,
            CityRainSurfaceKind.Timber => .29f,
            CityRainSurfaceKind.Fabric or CityRainSurfaceKind.Leaves => .19f,
            _ => .18f
        };

        private float Unit()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (random >> 8) * (1f / 16777216f);
        }

        private void Draw(Vector3 focus)
        {
            quads = waterCount = grassCount = 0;
            Vector3 eye = view.transform.position;
            for (int i = 0; i < active; i++)
            {
                ref Drop drop = ref drops[i];
                if (!drop.Hit.IsVisible) continue;
                Vector3 point = drop.Hit.Point;
                float distance = Vector3.Distance(point, eye);
                float fade = (1f - Mathf.InverseLerp(14f, MaximumViewDistance, distance)) * drop.Opacity;
                if (fade <= 0f) continue;
                float age = drop.Elapsed - drop.TravelTime;
                if (age < 0f)
                {
                    float progress = drop.Elapsed / drop.TravelTime;
                    Vector3 tip = Vector3.Lerp(drop.OriginalPoint, point, progress) + drop.Direction * (age * drop.Speed);
                    float tail = Mathf.Min(Mathf.Lerp(.13f, .25f, drop.Variation), drop.Elapsed * drop.Speed);
                    Streak(tip, drop.Direction, tail, Mathf.Lerp(.006f, .014f, drop.Variation), eye, FallingTint, fade);
                    continue;
                }
                DrawHit(drop, point, age / Lifetime(drop.Hit.Kind), eye, fade);
            }
            DrawRunoff(eye);
            DrawTyreSpray(eye);
            DrawWalkerDrips(eye);

            if (quads == 0) return;
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            mesh.SetVertexBufferData(vertices, 0, 0, quads * 4, 0, flags);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, quads * 6) { vertexCount = quads * 4 }, flags);
            batchBounds = new Bounds(focus, new Vector3(80f, 64f, 80f));
            mesh.bounds = batchBounds;
        }

        private void DrawHit(Drop drop, Vector3 point, float age, Vector3 eye, float fade)
        {
            CityRainSurfaceKind kind = drop.Hit.Kind;
            if (kind == CityRainSurfaceKind.Water || kind == CityRainSurfaceKind.Puddle)
            {
                if (waterCount < MaximumWaterRings)
                    waterHits[waterCount++] = new Vector4(point.x, point.z, point.y,
                        kind == CityRainSurfaceKind.Puddle ? age : 1f + age);
                return;
            }
            if ((kind == CityRainSurfaceKind.Leaves || kind == CityRainSurfaceKind.Soil) &&
                grassCount < MaximumGrassContacts && (point - eye).sqrMagnitude < 121f)
                grassHits[grassCount++] = new Vector4(point.x, point.y, point.z, age);
            Vector3 normal = drop.Hit.Normal;
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, normal);
            Vector3 right = Vector3.Cross(normal, down).normalized;
            if (right.sqrMagnitude < .1f) right = Vector3.Cross(normal, Vector3.forward).normalized;
            Vector3 tangent = Vector3.Cross(normal, right).normalized;
            point += normal * .003f;
            fade *= 1f - Mathf.Clamp01(age);

            if (kind == CityRainSurfaceKind.Soil || kind == CityRainSurfaceKind.Fabric)
            {
                float size = Mathf.Lerp(.016f, .032f, drop.Variation) * Mathf.Lerp(.75f, 1.25f, age);
                Quad(point, right * size, tangent * (size * .72f), DarkTint, fade);
                return;
            }
            if (kind == CityRainSurfaceKind.Glass)
            {
                float run = Mathf.InverseLerp(.29f, .89f, rain.Intensity) * (.62f + .38f * drop.Variation);
                float length = .012f + run * age * .033f;
                point += down * (run * age * age * .085f);
                if ((point - drop.Hit.Renderer.bounds.ClosestPoint(point)).sqrMagnitude < .00022f)
                    Quad(point, right * .011f, tangent * length, FallingTint, fade);
                return;
            }
            if (kind == CityRainSurfaceKind.Timber && down.sqrMagnitude > .06f && age > .52f)
            {
                float runoff = Mathf.InverseLerp(.52f, 1f, age);
                point += down * (.08f * runoff * runoff);
                if ((point - drop.Hit.Renderer.bounds.ClosestPoint(point)).sqrMagnitude < .0001f)
                    Quad(point, right * .008f, tangent * .016f, TimberTint, fade);
                return;
            }

            Color32 tint = kind == CityRainSurfaceKind.Metal ? MetalTint : kind == CityRainSurfaceKind.Timber
                ? TimberTint : kind == CityRainSurfaceKind.Leaves ? LeafTint : StoneTint;
            float reach = kind == CityRainSurfaceKind.Metal ? .081f : kind == CityRainSurfaceKind.Leaves ? .038f : .054f;
            if (kind == CityRainSurfaceKind.Leaves) point += down * (.026f * age * age);
            int count = kind == CityRainSurfaceKind.Leaves || kind == CityRainSurfaceKind.Timber ? 2 : 3;
            for (int i = 0; i < count; i++)
            {
                float angle = (drop.Variation + i / 3f) * (Mathf.PI * 2f);
                Vector3 across = right * Mathf.Cos(angle) + tangent * Mathf.Sin(angle);
                float lift = 4f * age * (1f - age) * reach * .56f;
                Vector3 chip = point + across * (age * reach) + normal * lift;
                Vector3 motion = (across + normal * (1f - age * 2f)).normalized;
                Streak(chip, motion, .018f + drop.Variation * .016f, .009f, eye, tint, fade);
            }
        }

        private void Streak(Vector3 tip, Vector3 direction, float length, float width, Vector3 eye, Color32 color, float alpha)
        {
            Vector3 side = Vector3.Cross(direction, eye - tip).normalized;
            if (side.sqrMagnitude < .1f) side = view.transform.right;
            Vector3 halfLength = direction * (length * .5f);
            Quad(tip - halfLength, side * width, halfLength, color, alpha);
        }

        private void Quad(Vector3 centre, Vector3 right, Vector3 up, Color32 color, float alpha)
        {
            AddQuad(centre - right - up, centre + right - up, centre + right + up,
                centre - right + up, color, alpha, 1f);
        }

        private void CreateBatch()
        {
            Shader shader = Resources.Load<Shader>("Shaders/CityRainContact");
            if (shader == null || !shader.isSupported) return;
            material = new Material(shader) { name = "City rain contacts", hideFlags = HideFlags.HideAndDontSave };
            mesh = new Mesh { name = "City rain contact batch", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(vertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var indices = new ushort[MaximumQuads * 6];
            for (int i = 0; i < MaximumQuads; i++)
            {
                int start = i * 6;
                int vertex = i * 4;
                indices[start] = (ushort)vertex;
                indices[start + 1] = (ushort)(vertex + 1);
                indices[start + 2] = (ushort)(vertex + 2);
                indices[start + 3] = (ushort)vertex;
                indices[start + 4] = (ushort)(vertex + 2);
                indices[start + 5] = (ushort)(vertex + 3);
            }
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
            mesh.subMeshCount = 1;
        }

        // Keep foot contacts alive on the drying film even after rain stops.
        private readonly Vector4[] steps = new Vector4[6];
        private readonly Vector4[] mergedHits = new Vector4[MaximumWaterRings];
        private int stepCursor, stepCount;

        internal void FootRing(Vector3 point)
        {
            steps[stepCursor] = new Vector4(point.x, point.z, point.y, Time.time);
            stepCursor = (stepCursor + 1) % steps.Length;
            stepCount = Mathf.Min(stepCount + 1, steps.Length);
        }

        private int CombineContacts()
        {
            int count = 0;
            for (int i = 0; i < stepCount; i++)
            {
                var step = steps[(stepCursor + steps.Length - i - 1) % steps.Length];
                float age = (Time.time - step.w) / .57f;
                if (age >= .999f) break;
                step.w = 2f + age;
                mergedHits[count++] = step;
            }
            stepCount = count;
            int rainHits = Mathf.Min(waterCount, MaximumWaterRings - count);
            if (rainHits > 0) Array.Copy(waterHits, 0, mergedHits, count, rainHits);
            return count + rainHits;
        }

        private void BindSurfaceContacts(ScriptableRenderContext context, Camera camera)
        {
            if (camera != view) return;
            // The camera owns submission just as it does for instanced grass.
            // A manual render of this camera gets the same prepared geometry.
            if (quads != 0 && mesh != null)
            {
                var parameters = new RenderParams(material)
                {
                    camera = camera, worldBounds = batchBounds, shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false, lightProbeUsage = LightProbeUsage.Off,
                    motionVectorMode = MotionVectorGenerationMode.ForceNoMotion
                };
                Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.identity);
            }
            int hits = CombineContacts();
            Shader.SetGlobalInt(WaterCountId, hits);
            Shader.SetGlobalInt(GrassCountId, grassCount);
            if (hits + grassCount == 0) return;
            Shader.SetGlobalVector(ViewId, camera.transform.position);
            if (hits != 0) Shader.SetGlobalVectorArray(WaterHitsId, mergedHits);
            if (grassCount != 0) Shader.SetGlobalVectorArray(GrassHitsId, grassHits);
        }

        private void UnbindSurfaceContacts(ScriptableRenderContext context, Camera camera)
        {
            if (camera != view) return;
            Shader.SetGlobalInt(WaterCountId, 0);
            Shader.SetGlobalInt(GrassCountId, 0);
        }
    }
}
