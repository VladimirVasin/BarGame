using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>One lower-district clock for the seven searchlights and their operators.</summary>
    [DefaultExecutionOrder(120)]
    internal sealed class CityEastWatch : MonoBehaviour
    {
        internal const string LightName = "East Wall Searchlight";
        private const float HalfAngle = 5.75f, CoreAngle = 3.6f;
        private static readonly float Outer = Mathf.Cos(HalfAngle * Mathf.Deg2Rad);
        private static readonly float Inner = Mathf.Cos(CoreAngle * Mathf.Deg2Rad);
        private static readonly Color LightTint = new Color(1f, .975f, .87f);
        private readonly Tower[] towers = new Tower[CityEastWatchPlan.Count];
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
            internal float NextPose, Distance;
            internal bool Lit;
        }

        internal IEnumerator Build(CityGameRoot root, CityEastExitPlan exit)
        {
            city = root;
            lensColor = new MaterialPropertyBlock();
            hero = city.Player.GameObject.transform;
            body = city.Player.Visual as Player3DCharacterPresentation;
            plan = new CityEastWatchPlan(exit);
            var model = Resources.Load<GameObject>("City/EastExit/CityEastTower3D");
            if (!model) throw new InvalidOperationException("Missing east watch kit.");
            var parts = model.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < towers.Length; i++)
            {
                var station = plan.Stations[i];
                var tower = new Tower { Mount = Child(transform, "Watchtower " + (i + 1)) };
                towers[i] = tower;
                tower.Mount.SetPositionAndRotation(station.Base, station.Facing);
                Transform watch = Place(tower.Mount, "Watch");
                if (i == towers.Length - 1) Place(tower.Mount, "Return");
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
                var guard = tower.Guard = DefaultNpcFactory.CreateForCharacter(tower.Mount, DefaultNpcPopulation.EastWatchId(i));
                guard.name = "Wall sentry " + (i + 1);
                guard.transform.SetPositionAndRotation(watch.Find("Deck").position, station.Facing);
                CityPortCrew.AlignWorkerModelWithPlacement(guard);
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
            tower.Halo.SetIntensityFactor(lit ? 1f : 0f);
            Color tint = lit ? LightTint * 5f : new Color(.18f,.22f,.21f);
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
            if (!city || !city.IsInitialized || towers[towers.Length - 1]?.Guard == null ||
                !isActiveAndEnabled || city.IsDormant ||
                !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused || dt <= 0f) return;
            dt = Mathf.Min(dt, .1f);
            seconds += dt;
            bool night = GameTimeDayNightRules.IsNight(GameSessionState.GameTimeOfDayMinutes);
            Transform view = city.Camera.transform;
            Vector3 eyes = default, face = default;
            if (night)
            {
                sweepSeconds += dt;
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
                if (!night) continue;
                if (first < 0 || tower.Distance < towers[first].Distance)
                { second = first; first = i; }
                else if (second < 0 || tower.Distance < towers[second].Distance) second = i;
            }
            float strongest = 0f, glare = 0f, side = 0f;
            for (int i = 0; i < towers.Length; i++)
            {
                Tower tower = towers[i];
                if (tower.Lit != night) SetLit(tower, night);
                Light lamp = tower.Light;
                bool lit = night && lamp.isActiveAndEnabled;
                bool far = tower.Distance > 150f && i != Focus;
                if (lit && (!far || seconds >= tower.NextPose))
                {
                    Vector3 target = i == Focus ? lastAim - tower.Yaw.position : plan.Stations[i].Sweep(sweepSeconds);
                    Aim(i, target, dt, far);
                }
                if (seconds >= tower.NextPose) PoseGuard(i);
                if (!lit) continue;
                bool shadows = (i == first || i == second) && tower.Distance < 65f;
                LightShadows mode = shadows ? LightShadows.Soft : LightShadows.None;
                if (lamp.shadows != mode) lamp.shadows = mode;
                if (far) continue;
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
            tower.Light.intensity = power * throwMetres * throwMetres;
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
            Exposure = Glare = shield = 0;
            if (body != null) body.WatchGlare = body.WatchGlareSide = 0;
            foreach (Tower tower in towers)
                if (tower?.Light != null && tower.Halo && tower.Glass) SetLit(tower, false);
        }
    }
}
