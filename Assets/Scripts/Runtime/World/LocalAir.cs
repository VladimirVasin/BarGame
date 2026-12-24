using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // Each gameplay root owns its batches. Only the active scene can submit.
    [DefaultExecutionOrder(480)]
    internal sealed class LocalAir : MonoBehaviour
    {
        private struct Gust
        {
            internal Vector3 Point, Velocity;
            internal float RadiusSquared, Start;
        }

        private readonly Gust[] gusts = new Gust[8];
        private int cursor, sequence;
        private static LocalAir active;
        private Camera eye;
        private PlayerMotor motor;
        private Player3DAssetRegistry rig;
        private ContactMotes haze, grains, flakes, down;
        internal enum Shape { Speck, Flake, Down }
        private float nextDrip;
        private ParticleSystem rings;
        private readonly ParticleSystem.Particle[] circles = new ParticleSystem.Particle[6];
        private struct Wave
        {
            internal Vector3 Point;
            internal float Start, Diameter;
            internal Transform Float;
        }
        private readonly Wave[] waves = new Wave[6];
        private int ringHead;
        private float entryDelay = -1f;
        private void OnEnable() => entryDelay = .34f;
        private bool city;
        private static readonly int WindId = Shader.PropertyToID("_CityWind");
        private Vector3 breeze;
        internal static readonly Color Snow = new(.69f, .74f, .77f, .89f);
        internal static readonly Color Water = new(.62f, .77f, .86f, .78f);
        internal static readonly Color Lint = new(.64f, .55f, .42f, .58f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetField() => active = null;

        internal static void Install(PlayerMotor motor, Camera camera, Player3DAssetRegistry rig)
        {
            if (!Application.isPlaying || !camera) return;
            var field = motor.gameObject.AddComponent<LocalAir>();
            field.eye = camera;
            field.motor = motor;
            field.rig = rig;
            var scene = motor.gameObject.scene;
            field.city = scene.name == SceneIds.City;
            if (field.city || scene.name is SceneIds.AlpineVillage or SceneIds.MothersHouseInterior)
                field.flakes = new ContactMotes(field.transform, "Windblown flakes", CityNightResources.Flakes, 56, .04f);
            if (field.city)
            {
                field.down = new ContactMotes(field.transform, "Loft down", CityNightResources.Down, 8, .048f);
                var host = new GameObject("Surface rings");
                host.transform.SetParent(field.transform, false);
                field.rings = CityNightResources.ManualBillboards(host, field.circles.Length, CityNightResources.Ripple, .7f);
                host.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            }
            field.haze = new ContactMotes(field.transform, "Air in motion", CityNightResources.Steam, 64, .19f);
            field.grains = new ContactMotes(field.transform, "Loose grains", CityNightResources.Motes, 112, .036f);
        }

        private void OnDisable() => Retire();

        private void Retire()
        {
            if (active == this) active = null;
            grains?.Clear();
            down?.Clear();
            flakes?.Clear();
            if (rings) rings.Clear(false);
            System.Array.Clear(waves, 0, waves.Length);
            haze?.Clear();
            System.Array.Clear(gusts, 0, gusts.Length);
            breeze = default;
        }

        internal static bool Near(Vector3 point, float range = 12f) =>
            active && active.eye && !GameTimeScaleRuntime.IsPaused &&
            (active.eye.transform.position - point).sqrMagnitude < range * range;

        internal static void Push(Vector3 point, Vector3 velocity, float radius)
        {
            if (!Near(point, 14f) || velocity.sqrMagnitude < .002f) return;
            var a = active;
            a.gusts[a.cursor] = new Gust { Point = point, Velocity = velocity, Start = Time.time, RadiusSquared = radius * radius };
            a.cursor = (a.cursor + 1) % a.gusts.Length;
        }

        internal static Vector3 Flow(Vector3 point)
        {
            var a = active;
            if (!a || !a.motor || GameTimeScaleRuntime.IsPaused) return Vector3.zero;
            var delta = point - (a.transform.position + Vector3.up * 1.1f);
            delta.y *= .65f;
            float influence = Mathf.Clamp01(1f - delta.sqrMagnitude * .83f);
            var velocity = a.motor.PlanarVelocity;
            var drift = influence * (.28f * velocity + .34f * delta * Mathf.Min(3f, velocity.magnitude));
            float now = Time.time;
            for (int i = 0; i < a.gusts.Length; ++i)
            {
                ref Gust g = ref a.gusts[i];
                float age = (now - g.Start) * 1.85f;
                if (age >= 1f || g.RadiusSquared <= 0f) continue;
                float dist = (point - g.Point).sqrMagnitude;
                if (dist < g.RadiusSquared) drift += g.Velocity * ((1f - age) * (1f - dist / g.RadiusSquared));
            }
            return Vector3.ClampMagnitude(drift, 1.65f);
        }

        internal static void Plume(Vector3 point, Vector3 velocity, Color tint, float size, float life, bool open = false)
        {
            if (!Near(point, 18f)) return;
            var a = active;
            a.haze.Launch(point, velocity + (open ? a.breeze : Vector3.zero), tint, size, life, .06f, 1.9f);
        }

        internal static void Scatter(Vector3 point, Vector3 velocity, Color color, int count,
            float size, float spread, float life, float gravity = 9.81f, Shape shape = Shape.Speck)
        {
            if (!Near(point, 16f)) return;
            var a = active;
            var batch = shape == Shape.Flake ? a.flakes : shape == Shape.Down ? a.down : a.grains;
            if (batch == null) return;
            for (int i = 0; i < count; i++)
            {
                float angle = (a.sequence++ % 4096) * 2.4f;
                Vector3 radial = new Vector3(Mathf.Cos(angle), .72f * Mathf.Sin(angle * 2.1f), Mathf.Sin(angle));
                batch.Launch(point + radial * Mathf.Min(.04f, spread * .08f),
                    velocity + spread * radial * (.72f + .26f * Mathf.Cos(3f * angle)),
                    color, size * (1f + .36f * Mathf.Sin(angle)), life * (.92f + .08f * Mathf.Cos(angle)), gravity);
            }
        }

        internal static void Door(Vector3 handle, Vector3 normal, float before, float after)
        {
            if (before < .29f && after >= .29f || before > .71f && after <= .71f)
            {
                Vector3 push = normal * (after > before ? 1.12f : -1.12f);
                Push(handle, push, 1.85f);
                Scatter(handle - Vector3.up * .72f, push * .36f + Vector3.up * .18f,
                    Lint, 8, .024f, .2f, .84f, .43f);
            }
        }

        internal static void ShedSnow(PlayerRuntime player)
        {
            var a = active;
            if (!a || a.motor != player.Motor || !a.rig) return;
            var bones = a.rig.Anchors;
            Scatter(bones.Chest.position - a.transform.forward * .18f, -a.transform.forward * .23f,
                Snow, 9, .033f, .31f, .49f, shape: Shape.Flake);
            Scatter(bones.LeftFoot.position + Vector3.up * .04f, a.transform.right * -.28f, Snow, 5, .027f, .28f, .14f, shape: Shape.Flake);
            Scatter(bones.RightFoot.position + Vector3.up * .04f, a.transform.right * .28f, Snow, 5, .027f, .28f, .14f, shape: Shape.Flake);
        }

        internal static void Snowfall(Vector3 point, Vector3 drift)
        {
            if (!Near(point, 16f)) return;
            Scatter(point, drift, Snow, 15, .036f, .62f, .76f, 4.9f, Shape.Flake);
            Plume(point, drift * .58f, new Color(.72f, .8f, .84f, .32f), .24f, 1.05f);
        }

        internal static void Ripple(Vector3 surface, float diameter, Transform bobber = null)
        {
            if (!Near(surface, 18f) || !active.rings) return;
            var a = active;
            int i = a.ringHead;
            a.ringHead = (i + 1) % a.circles.Length;
            a.waves[i] = new Wave { Point = surface, Diameter = diameter, Start = Time.time, Float = bobber };
        }

        private void DrawRings()
        {
            int count = 0;
            for (int i = 0; i < waves.Length; i++)
            {
                ref Wave wave = ref waves[i];
                if (wave.Diameter <= 0f) continue;
                float age = (Time.time - wave.Start) * 1.5f;
                if (age >= 1f)
                {
                    wave = default;
                    continue;
                }
                if (wave.Float) wave.Point.y = wave.Float.position.y;
                circles[count++] = new ParticleSystem.Particle
                {
                    position = wave.Point + Vector3.up * .009f,
                    startLifetime = 1f, remainingLifetime = 1f,
                    startSize = wave.Diameter * (.1f + age * .9f),
                    startColor = new Color(.61f, .76f, .8f, .56f * (1f - age))
                };
            }
            if (count > 0 || rings.particleCount != 0) rings.SetParticles(circles, count);
        }

        internal static void Wind(Vector3 value)
        {
            if (active) active.breeze = value;
        }

        private void LateUpdate()
        {
            if (!eye || gameObject.scene != SceneManager.GetActiveScene() || !motor)
            {
                if (active == this) Retire();
                return;
            }
            active = this;
            if (GameTimeScaleRuntime.IsPaused || Time.deltaTime <= 0f) return;
            if (entryDelay >= 0f)
            {
                entryDelay -= Time.deltaTime;
                if (entryDelay < 0f && gameObject.scene.name == SceneIds.MothersHouseInterior &&
                    AlpineColdExposure.FrostAmount > .01f)
                {
                    var house = GetComponentInParent<MothersHouseInteriorRoot>();
                    if (house && house.IsInitialized) ShedSnow(house.Player);
                }
                if (entryDelay < 0f && gameObject.scene.name == SceneIds.StairwellInterior)
                {
                    var stair = GetComponentInParent<StairwellInteriorRoot>();
                    if (stair && stair.Arrival == StairwellArrivalKind.StreetDoor && stair.World.StreetDoor)
                    {
                        var door = stair.World.StreetDoor;
                        Door(door.position + Vector3.up, door.forward, 1f, 0f);
                    }
                }
            }
            if (city)
            {
                Vector4 wind = Shader.GetGlobalVector(WindId);
                breeze = new Vector3(wind.x, 0f, wind.y) * (.7f * wind.z);
            }
            if (rig && Time.time >= nextDrip && HeroRain.State.x > .32f)
            {
                nextDrip = Time.time + Mathf.Lerp(.59f, .17f, HeroRain.State.x);
                var grip = (sequence & 1) == 0 ? rig.Anchors.LeftGrip : rig.Anchors.RightGrip;
                if (grip && grip.position.y > transform.position.y + .44f)
                    Scatter(grip.position, motor.PlanarVelocity * .24f, Water, 1, .022f, .06f, .30f);
            }
            if (rings) DrawRings();
            haze.Draw();
            grains.Draw();
            down?.Draw();
            flakes?.Draw();
        }
    }
}
