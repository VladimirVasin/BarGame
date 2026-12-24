using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>One pair of short-lived world-space effects for the entire lower district.</summary>
    internal sealed class CityCoastSpray : MonoBehaviour
    {
        private ParticleSystem spray, exhaust;
        private Transform eye;
        private CityPortController port;
        private CitySeacoastPlan plan;
        private CityWaterWaveProfile waves;
        private Vector3 cape, wreck;
        private Vector3 wreckAxis;
        private float next;

        internal void Initialize(CitySeacoastPlan coast, Transform observer, CityPortController harbour)
        {
            eye = observer;
            port = harbour;
            plan = coast;
            waves = CitySeaResources.CreateWaveProfile();
            var f = coast.Frame;
            cape = new Vector3(f.BeachRowBounds.xMin, f.SeaTopY, f.WaterlineZ);
            if (coast.TryGetPart("seacoast-barge-deck", out var deck))
            {
                wreck = new Vector3(deck.Center.x, f.SeaTopY, deck.Center.z);
                wreckAxis = deck.Rotation * Vector3.right;
            }
            spray = Create("Breaker spray", false);
            if (port) exhaust = Create("Trawler exhaust", true);
        }

        private ParticleSystem Create(string label, bool smoke)
        {
            var particles = new GameObject(label).AddComponent<ParticleSystem>();
            particles.transform.SetParent(transform, false);
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = smoke ? 16 : 60;
            main.gravityModifier = smoke ? 0f : .83f;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.Linear(0f, .48f, 1f, smoke ? 3.6f : 1.3f));
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .16f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var surface = particles.GetComponent<ParticleSystemRenderer>();
            surface.sharedMaterial = CityNightResources.AtmosphereMaterial;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            return particles;
        }

        private void LateUpdate()
        {
            if (!eye || Time.time < next || Time.deltaTime <= 0f || GameTimeScaleRuntime.IsPaused ||
                CompositionDriver.IsComposing) return;
            next = Time.time + .12f;
            var here = eye.position;
            bool west = (here - cape).sqrMagnitude < 49f * 49f;
            bool east = wreckAxis != Vector3.zero && (here - wreck).sqrMagnitude < 28f * 28f;
            bool harbour = port && port.isActiveAndEnabled && port.ShorePresentationActive;
            bool motor = port && port.isActiveAndEnabled && port.VesselPresentationActive && port.Snapshot.VesselPresent;
            Vector3 wall = plan.WallBreaker.GetValueOrDefault();
            bool cove = plan.WallBreaker.HasValue && (here - wall).sqrMagnitude < 30f * 30f;
            if (!west && !east && !harbour && !motor && !cove) return;
            var wind = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(), Time.time);
            var drift = wind.HorizontalDirection * wind.Strength01;
            float time = Time.timeSinceLevelLoad;
            if (west)
                for (int i = 1; i < CitySeacoastPlan.CapeRocks; i += 3)
                    Break(plan.CapeRock(i) + Vector3.right * 1.49f, Vector3.right);
            if (harbour)
                for (int i = 0; i < 24; i += 3)
                    Break(port.Plan.World(new Vector3(-26.76f, 0, 1.5f + i * 1.26f)), Vector3.left);
            if (east)
            {
                Break(wreck + wreckAxis * 5.76f, wreckAxis);
                Break(wreck - wreckAxis * 5.76f, -wreckAxis);
            }
            if (cove)
            {
                Break(wall + new Vector3(-.24f, 0, 1.3f), Vector3.left);
                Break(wall + new Vector3(.12f, 0, 7.1f), Vector3.left);
            }
            if (!motor) return;
            Vector3 vent = port.Vessel.TransformPoint(new Vector3(.7f, 5.32f, -8.215f));
            if ((here - vent).sqrMagnitude > 43f * 43f) return;
            float load = port.Snapshot.EngineLoad;
            exhaust.Emit(new ParticleSystem.EmitParams
            {
                position = vent,
                velocity = drift * 2.3f + Vector3.up * (.7f + .32f * load) - port.Vessel.forward * (.24f + load),
                startSize = .53f + load * .26f,
                startLifetime = 1.55f,
                startColor = new Color(.17f, .18f, .17f, .19f + .16f * load)
            }, 1);

            void Break(Vector3 foot, Vector3 outward)
            {
                if ((foot - here).sqrMagnitude > 24f * 24f) return;
                float height = CityWaterWaveModel.SampleHeight(waves, foot.x, foot.z, time);
                if (height < .102f - .05f * wind.Strength01 ||
                    height <= CityWaterWaveModel.SampleHeight(waves, foot.x, foot.z, time - .22f)) return;
                foot.y += height;
                float energy = Mathf.Clamp01(height * 3f + wind.Strength01 * .55f);
                float shade = .82f - .57f * CityNightGlowRegistry.NightFactor;
                if (energy > .56f)
                    CityContactAir.Mist(foot + Vector3.up * .21f, drift * 1.3f + Vector3.up * .87f + outward * .28f,
                        .65f * energy, .19f * shade);
                for (int i = 0; i < 3; i++)
                {
                    float spread = Mathf.Sin(time * 13f + foot.z + i * 2.1f);
                    spray.Emit(new ParticleSystem.EmitParams
                    {
                        position = foot,
                        velocity = Vector3.up * (1.65f + energy + .46f * spread) + drift * .94f +
                            outward * .58f + Vector3.Cross(Vector3.up, outward) * spread,
                        startColor = new Color(shade * .9f, shade, shade * .97f, .5f),
                        startSize = .16f + energy * .24f + spread * .08f,
                        startLifetime = .52f + .13f * spread
                    }, 1);
                }
            }
        }

        private void OnDisable()
        {
            if (spray) spray.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (exhaust) exhaust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            next = 0f;
        }
    }
}
