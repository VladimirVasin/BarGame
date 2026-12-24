using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>One clock per loaded watch. Only the original seven can follow the player.</summary>
    [DefaultExecutionOrder(120)]
    internal sealed class CityEastWatch : MonoBehaviour
    {
        internal const string LightName = "East Wall Searchlight";
        private const float HalfAngle = 5.75f, CoreAngle = 3.6f;
        private static readonly float Outer = Mathf.Cos(HalfAngle * Mathf.Deg2Rad);
        private static readonly float Inner = Mathf.Cos(CoreAngle * Mathf.Deg2Rad);
        private static readonly Color LightTint = new Color(1f, .975f, .87f);
        private Tower[] towers = Array.Empty<Tower>();
        private CityEastWatchPlan.Station[] stations;
        private bool balcony;
        private Camera homeCamera;
        private int drapeId;
        private float nextHit, drawnUntil;
        private Vector3 lastWindow;
        private MaterialPropertyBlock lensColor;
        private CityGameRoot city;
        private Transform hero;
        private Player3DCharacterPresentation body;
        private CityEastWatchPlan plan;
        private float seconds, sweepSeconds, hold, shield;
        private Vector3 lastAim;
        private bool pursuing;
        internal int Focus { get; private set; } = -1;
        internal float Glare { get; private set; }
        internal float Exposure { get; private set; }
        internal bool AutoAdvance { get; set; } = true;
        internal Light Lamp(int index) => towers[index].Light;

        private sealed class Tower
        {
            internal Transform Mount, Yaw, Pitch;
            internal VillageResidentPresentation Guard;
            internal Renderer Glass;
            internal CityLightHalo Halo;
            internal Light Light;
            internal float NextPose, Distance, Voltage = 1;
            internal CityPetrolGenerator Generator;
            internal bool Lit;
        }

        internal IEnumerator Build(CityGameRoot root, CityEastExitPlan exit)
        {
            city = root;
            lensColor = new MaterialPropertyBlock();
            hero = city.Player.GameObject.transform;
            body = city.Player.Visual as Player3DCharacterPresentation;
            plan = new CityEastWatchPlan(exit);
            return BuildStations(plan.Stations, null);
        }

        internal IEnumerator BuildStreet(CityGameRoot root, CityWatchPlan.Site[] sites)
        {
            city = root;
            balcony = root == null;
            lensColor = new MaterialPropertyBlock();
            var sweep = new CityEastWatchPlan.Station[sites.Length];
            for (int i = 0; i < sites.Length; i++)
            {
                var site = sites[i];
                sweep[i] = new CityEastWatchPlan.Station(site.Position, site.Facing * Vector3.forward,
                    site.Index + CityEastWatchPlan.Count);
            }
            drapeId = Shader.PropertyToID(sites[0].Ridge ? "_WatchUpper" : "_WatchLower");
            return BuildStations(sweep, sites);
        }

        private IEnumerator BuildStations(CityEastWatchPlan.Station[] list, CityWatchPlan.Site[] sites)
        {
            stations = list;
            towers = new Tower[list.Length];
            var model = Resources.Load<GameObject>("City/EastExit/CityEastTower3D");
            if (!model) throw new InvalidOperationException("Missing east watch kit.");
            var parts = model.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < towers.Length; i++)
            {
                var station = stations[i];
                var tower = new Tower { Mount = Child(transform, "Watchtower " + (i + 1)) };
                towers[i] = tower;
                tower.Mount.SetPositionAndRotation(station.Base, station.Facing);
                Transform watch = Place(tower.Mount, "Watch");
                if (sites == null && i == towers.Length - 1)
                {
                    // The outboard wall has no terrain behind it. Extend its stone corbel
                    // to the ladder landing and below all four pier toes, keyed into the wall.
                    var landing = Child(tower.Mount, "Cemetery landing");
                    landing.localScale = new Vector3(1.5f, 2.1f, 1.8f);
                    landing.localPosition = new Vector3(0, -1.03f, -2.66f);
                    Place(landing, "Return");
                }
                // The urban towers share the same local feed through the front left leg
                // in City, Ridge and the apartment view. Wall towers keep the original assembly.
                if (sites != null)
                {
                    var set = CityWatchKit.Place(tower.Mount, "Generator");
                    tower.Generator = set.gameObject.AddComponent<CityPetrolGenerator>();
                    tower.Generator.Prepare(tower.Mount, sites[i].Index);
                    if (CityWatchKit.TowerHorn(sites[i]))
                    {
                        var plate = CityWatchKit.Mount(tower.Mount, "Tower speaker",
                            CityWatchKit.TowerPlate, Quaternion.Euler(0, 180, 0));
                        CityWatchKit.Place(plate, "Horn");
                    }
                }
                if (sites != null && !balcony)
                {
                    var pad = tower.Mount.gameObject.AddComponent<BoxCollider>();
                    pad.center = CityWatchPlan.Site.PadCenter;
                    pad.size = CityWatchPlan.Site.PadSize;
                    var set = tower.Mount.gameObject.AddComponent<BoxCollider>();
                    set.center = new Vector3(-.36f, .49f, 1.91f);
                    set.size = new Vector3(1.04f, .78f, .68f);
                    // Cross-bracing closes the four bays. Keep the ladder on the rear face.
                    var box = tower.Mount.gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(0, 4.3f, 0);
                    box.size = new Vector3(2.93f, 9.6f, 2.93f);
                    var ladder = tower.Mount.gameObject.AddComponent<BoxCollider>();
                    ladder.center = new Vector3(0, 5.02f, -1.68f);
                    ladder.size = new Vector3(.7f, 10.15f, .43f);
                    for (int x = -1; x <= 1; x += 2)
                        for (int z = -1; z <= 1; z += 2)
                        {
                            var footing = tower.Mount.gameObject.AddComponent<BoxCollider>();
                            footing.center = new Vector3(1.34f*x, -.48f, 1.34f*z);
                            footing.size = new Vector3(.65f, 2.18f, .65f);
                        }
                }
                tower.Yaw = Child(tower.Mount, "Pendant");
                tower.Yaw.position = watch.Find("Swivel").position;
                Place(tower.Yaw, "Fork");
                tower.Pitch = Child(tower.Yaw, "Elevation");
                Transform drum = Place(tower.Pitch, "Drum");
                tower.Glass = drum.Find("EEX_Drum_Glow").GetComponent<Renderer>();
                tower.Glass.shadowCastingMode = ShadowCastingMode.Off;
                tower.Glass.sharedMaterial = CityNightResources.EmissiveMaterial;
                Transform source = Child(tower.Pitch, LightName);
                source.position = drum.Find("Lens").position;
                if (Mathf.Abs(tower.Yaw.localPosition.y - 10.77f) > .01f ||
                    Mathf.Abs(source.localPosition.z - .54f) > .01f)
                    throw new InvalidOperationException("Watchtower anchors lost their metre basis.");
                Light light = tower.Light = source.gameObject.AddComponent<Light>();
                light.type = LightType.Spot;
                light.range = CityEastWatchPlan.Reach;
                light.spotAngle = HalfAngle * 2;
                light.innerSpotAngle = CoreAngle * 2;
                light.color = LightTint;
                light.shadowNearPlane = .11f;
                light.shadowStrength = 1f;
                light.shadowBias = .024f;
                light.shadowNormalBias = .09f;
                light.shadowCustomResolution = 512;
                tower.Halo = CityLightHalo.CreateAlwaysBurning(source, Vector3.zero, .78f, 2.5f,
                    new Color(1f,.96f,.83f,.38f), new Color(1f,.98f,.88f,.08f));
                SetLit(tower, false);
                var guard = tower.Guard = DefaultNpcFactory.CreateForCharacter(tower.Mount,
                    sites == null ? DefaultNpcPopulation.EastWatchId(i) : DefaultNpcPopulation.CityTowerId(sites[i].Index));
                guard.name = "Wall sentry " + (i + 1);
                guard.transform.SetPositionAndRotation(watch.Find("Deck").position, station.Facing);
                CityPortCrew.AlignWorkerModelWithPlacement(guard);
                CityDutyLamp.Fit(guard);
                NpcFootstepSources.Unregister(guard.transform);
                Aim(i, station.Sweep(0), 0f, true);
                PoseGuard(i);
                yield return new CompositionStep("east_watch", .931f);
            }

            Transform Place(Transform parent, string group)
            {
                Transform template = Array.Find(parts, part => part.name == group);
                Transform placed = Instantiate(template, parent, false);
                placed.name = group;
                placed.SetLocalPositionAndRotation(Vector3.zero, template.rotation);
                placed.localScale = template.lossyScale;
                foreach (var surface in placed.GetComponentsInChildren<MeshRenderer>())
                {
                    string role = surface.name.Substring(surface.name.LastIndexOf('_') + 1);
                    if (role == "Glow") continue;
                    if (role == "Stone")
                    {
                        surface.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
                        CityFringeYardSurfaceAppearance.ApplyCombined(surface, CityFringeYardSurfaceKind.Concrete,
                            new Color(.38f, .40f, .34f));
                        continue;
                    }
                    surface.name = group + "__" + role;
                    surface.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(role);
                    CityWetSurfaceRegistry.Register(surface, CityWetSurfaceKind.PaintedSteel);
                }
                return placed;
            }
        }

        private static Transform Child(Transform parent, string label)
        {
            var child = new GameObject(label).transform;
            child.SetParent(parent, false);
            return child;
        }

        private void SetLit(Tower tower, bool lit)
        {
            tower.Light.enabled = tower.Lit = lit;
            tower.Halo.SetIntensityFactor(lit ? tower.Voltage : 0f);
            Color tint = lit ? LightTint * (5f * tower.Voltage) : new Color(.18f,.22f,.21f);
            lensColor.SetColor("_BaseColor", tint);
            lensColor.SetColor("_Color", tint);
            tower.Glass.SetPropertyBlock(lensColor);
        }

        private void LateUpdate()
        {
            if (AutoAdvance) Advance(Time.deltaTime);
        }

        internal void Advance(float dt)
        {
            if ((!balcony && (!city || !city.IsInitialized || city.IsDormant)) ||
                towers.Length == 0 || towers[towers.Length - 1]?.Guard == null || !isActiveAndEnabled ||
                !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused || dt <= 0f) return;
            dt = Mathf.Min(dt, .1f);
            seconds += dt;
            bool night = GameTimeDayNightRules.IsNight(GameSessionState.GameTimeOfDayMinutes);
            if (balcony && !homeCamera) homeCamera = Camera.main;
            if (balcony && !homeCamera) return;
            Transform view = balcony ? homeCamera.transform : city.Camera.transform;
            Vector3 eyes = default, face = default;
            if (night) sweepSeconds += dt;
            if (night && plan != null)
            {
                if (body != null && body.TryGetSightline(out Ray gaze))
                {
                    face = gaze.direction;
                    eyes = gaze.origin + Vector3.up * .11f + face * .09f;
                }
                else
                {
                    face = hero.forward;
                    eyes = hero.position + Vector3.up * 1.6f;
                }
                Track(eyes, dt);
            }
            else ClearFocus();

            int first = -1, second = -1;
            for (int i = 0; i < towers.Length; i++)
            {
                Tower tower = towers[i];
                tower.Distance = Vector3.Distance(tower.Yaw.position, view.position);
                if (!night || tower.Generator && tower.Generator.Output <= .001f) continue;
                if (first < 0 || tower.Distance < towers[first].Distance)
                { second = first; first = i; }
                else if (second < 0 || tower.Distance < towers[second].Distance) second = i;
            }
            float strongest = 0f, glare = 0f, side = 0f;
            for (int i = 0; i < towers.Length; i++)
            {
                Tower tower = towers[i];
                float voltage = tower.Generator ? tower.Generator.Output : 1f;
                bool available = night && voltage > .001f;
                if (tower.Lit != available || tower.Voltage != voltage)
                {
                    tower.Voltage = voltage;
                    SetLit(tower, available);
                }
                Light lamp = tower.Light;
                bool lit = night && lamp.isActiveAndEnabled;
                bool far = tower.Distance > 150f && i != Focus;
                if (lit && (!far || seconds >= tower.NextPose))
                {
                    Vector3 target = i == Focus ? lastAim - tower.Yaw.position : stations[i].Sweep(sweepSeconds);
                    if (plan == null)
                    {
                        // Sweep a street and the lower windows opposite it, never acquire a target.
                        target = tower.Mount.rotation * Quaternion.Inverse(stations[i].Facing) * target;
                        target.y += 2.9f + 2.7f * Mathf.Sin(sweepSeconds * .23f + stations[i].Phase * 6.28f);
                    }
                    Aim(i, target, dt, far);
                }
                if (seconds >= tower.NextPose) PoseGuard(i);
                if (!lit) continue;
                bool shadows = (i == first || (plan != null && i == second)) && tower.Distance < 65f;
                LightShadows mode = shadows ? LightShadows.Soft : LightShadows.None;
                if (lamp.shadows != mode) lamp.shadows = mode;
                if (far || plan == null) continue;
                Vector3 toLens = lamp.transform.position - eyes;
                float distance = toLens.magnitude;
                if (distance >= lamp.range || distance < .01f) continue;
                Vector3 toward = toLens / distance;
                float hit = Mathf.InverseLerp(Outer, Inner, -Vector3.Dot(toward, lamp.transform.forward));
                if (hit <= 0 || Vector3.Dot(face, toward) <= 0f) continue;
                // A steep beam can still reach the eyes. Judge the side angle
                // separately, using the animated face even when the camera orbits.
                float front = Vector2.Dot(new Vector2(face.x, face.z).normalized,
                    new Vector2(toward.x, toward.z).normalized);
                hit *= Mathf.InverseLerp(.45f, .85f, front);
                if (hit <= 0f || NpcGlareSource.Blocked(eyes, toward, distance, hero, tower.Mount)) continue;
                hit *= Mathf.InverseLerp(lamp.range, lamp.range * .76f, distance);
                Vector3 cameraRay = lamp.transform.position - view.position;
                // Preserve a peripheral veil, but concentrate the white core near the lens.
                float look = Mathf.InverseLerp(.7f, .985f, Vector3.Dot(view.forward, cameraRay.normalized));
                if (look > 0 && NpcGlareSource.Blocked(view.position, cameraRay.normalized, cameraRay.magnitude, hero, tower.Mount))
                    look = 0;
                glare = Mathf.Max(glare, hit * (.025f + .30f * look * look));
                if (hit > strongest) { strongest = hit; side = Vector3.Dot(hero.right, toward); }
            }
            if (plan == null)
            {
                UpdateCurtain(first);
                return;
            }
            Exposure = strongest;
            Glare = Mathf.MoveTowards(Glare, glare, dt * (glare > Glare ? 1.35f : 2.4f));
            // Even a glancing pass should finish lifting the hand once the
            // eyes are lit. Turning away clears the veil before the arm drops.
            float cover = Mathf.InverseLerp(.04f, .45f, strongest);
            shield = Mathf.MoveTowards(shield, cover, dt * (cover > shield ? 3.6f : 2f));
            if (body != null)
            {
                body.WatchGlare = shield;
                body.WatchGlareSide = Mathf.MoveTowards(body.WatchGlareSide, side, dt * 4f);
            }
        }

        // At most one local curtain per district. One occluded beam sample, no per-window updates.
        private void UpdateCurtain(int nearest)
        {
            if (!balcony && nearest >= 0 && seconds >= nextHit && towers[nearest].Distance < 58f)
            {
                nextHit = seconds + .35f;
                Transform lens = towers[nearest].Light.transform;
                if (Physics.Raycast(lens.position, lens.forward, out var hit, 44f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < .12f)
                {
                    lastWindow = hit.point;
                    drawnUntil = seconds + 11f;
                    nextHit = drawnUntil + 3f;
                }
            }
            float left = drawnUntil - seconds;
            float weight = nearest < 0 ? 0 : Mathf.SmoothStep(0, 1, Mathf.Min(left, 11f-left) * .7f);
            Shader.SetGlobalVector(drapeId, new Vector4(lastWindow.x, lastWindow.y, lastWindow.z, weight));
        }

        private void Track(Vector3 eyes, float dt)
        {
            float gap = plan.DistanceSquared(hero.position);
            float threshold = pursuing ? CityEastWatchPlan.Release : CityEastWatchPlan.Acquire;
            int best = -1;
            float score = CityEastWatchPlan.Reach;
            if (gap <= threshold * threshold)
            {
                for (int i = 0; i < towers.Length; i++)
                {
                    Tower tower = towers[i];
                    Vector3 ray = tower.Yaw.position - eyes;
                    float distance = ray.magnitude;
                    float cost = distance - (i == Focus ? 2f : 0f);
                    if (distance >= CityEastWatchPlan.Reach || cost >= score ||
                        NpcGlareSource.Blocked(eyes, ray.normalized, distance, hero, tower.Mount)) continue;
                    best = i;
                    score = cost;
                }
            }
            pursuing = best >= 0;
            if (pursuing)
            {
                Focus = best;
                lastAim = eyes;
                hold = 2f;
            }
            else if (Focus >= 0 && (hold -= dt) <= 0f) ClearFocus();
        }

        private void ClearFocus()
        {
            Focus = -1;
            pursuing = false;
            hold = 0;
        }

        private void Aim(int index, Vector3 delta, float dt, bool snap)
        {
            Tower tower = towers[index];
            Vector3 local = tower.Mount.InverseTransformDirection(delta);
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(-local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            Quaternion pan = Quaternion.Euler(0, yaw, 0);
            Quaternion tilt = Quaternion.Euler(pitch, 0, 0);
            float rate = index == Focus ? 34f : 14f;
            tower.Yaw.localRotation = snap ? pan : Quaternion.RotateTowards(tower.Yaw.localRotation, pan, rate * dt);
            tower.Pitch.localRotation = snap ? tilt : Quaternion.RotateTowards(tower.Pitch.localRotation, tilt, rate * dt);
            // Keep steep, close passes from bleaching the entire patch of ground.
            float throwMetres = Mathf.Clamp(10.77f / Mathf.Max(.2f, -tower.Pitch.forward.y), 9f, 48f);
            float power = Mathf.Lerp(2.2f, 5.2f, Mathf.InverseLerp(14f, 30f, throwMetres));
            tower.Light.intensity = tower.Voltage * power * throwMetres * throwMetres;
        }

        private void PoseGuard(int index)
        {
            Tower tower = towers[index];
            tower.NextPose = seconds + (tower.Distance < 38f ? .05f : tower.Distance < 96f ? .18f : 1f);
            Vector3 glance = tower.Yaw.position + tower.Pitch.forward * 16f;
            tower.Guard.ApplyIdleVariation(seconds + index * 3.7f, true, 0f, glance);
        }

        private void OnDisable()
        {
            ClearFocus();
            if (drapeId != 0) Shader.SetGlobalVector(drapeId, Vector4.zero);
            Exposure = Glare = shield = 0;
            if (body != null) body.WatchGlare = body.WatchGlareSide = 0;
            foreach (Tower tower in towers)
                if (tower?.Light != null && tower.Halo && tower.Glass) SetLit(tower, false);
        }
    }
}
