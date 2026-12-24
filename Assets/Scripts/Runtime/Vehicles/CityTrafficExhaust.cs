using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // Released gas stays on the road, even when a model returns to its pool.
    // One local batch for the whole fleet, sampled at 10 Hz without catch-up.
    internal sealed class CityTrafficExhaust
    {
        private static readonly int Wind = Shader.PropertyToID("_CityWind");
        private readonly ParticleSystem system;
        private float untilPulse;
        private int pulse;

        internal CityTrafficExhaust(Transform parent)
        {
            var host = new GameObject("Traffic exhaust");
            host.transform.SetParent(parent, false);
            system = host.AddComponent<ParticleSystem>();
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 64;
            main.startSpeed = 0;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var swelling = system.sizeOverLifetime;
            swelling.enabled = true;
            swelling.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .18f, 1, 1));
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var envelope = new Gradient();
            envelope.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f),
                    new GradientAlphaKey(.52f, .45f), new GradientAlphaKey(0, 1) });
            fade.color = envelope;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = CityNightResources.Smoke;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = .36f;
        }

        internal void Clear()
        {
            if (system) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            untilPulse = 0f;
        }

        internal void Advance(CityGameRoot city, CityAmbientTraffic traffic, Vector3 eye, float step)
        {
            untilPulse -= step;
            if (untilPulse > 0) return;
            untilPulse = Mathf.Max(.05f, untilPulse + .1f);
            pulse = (pulse + 1) % 4096;
            Vector4 wind = Shader.GetGlobalVector(Wind);
            Vector3 drift = new Vector3(wind.x, 0f, wind.y) * (.58f * wind.z);
            for (int i = 0; i < city.BusVehicles.Count; i++)
            {
                var director = city.BusVehicles[i];
                var bus = director ? director.Actor : null;
                if (!bus || !bus.IsSpawned || !bus.Presentation.isActiveAndEnabled ||
                    bus.MotionState == CityBusMotionState.Dormant || bus.MotionState == CityBusMotionState.RouteEnded) continue;
                // Midibus has no tailpipe socket. The outlet is hidden below
                // the left end of the rear fascia, just inside the bumper.
                var bounds = bus.LocalVisualBounds;
                Vector3 outlet = bus.transform.TransformPoint(new Vector3(-.79f, .30f, bounds.min.z + .06f));
                Emit(outlet, bus.TravelDirection, drift, eye, bus.Speed, true, i);
                if (bus.Speed > 3f && LocalAir.Near(outlet, 14f))
                {
                    var rear = bus.transform.TransformPoint(new Vector3(0f, .13f, bounds.min.z + .24f));
                    LocalAir.Push(rear + Vector3.up * .44f, bus.TravelDirection * 1.26f, 2.35f);
                    if (CityWetSurfaceRegistry.CurrentWetness < .12f && city.Rain.Intensity < .01f)
                    {
                        var side = bus.transform.right * ((pulse & 1) == 0 ? .91f : -.91f);
                        LocalAir.Plume(rear + side, side * .34f + Vector3.up * .33f,
                            new Color(.48f, .43f, .35f, .21f), .28f, .82f, true);
                    }
                }
            }
            for (int i = 0; i < traffic.Count; ++i)
            {
                var car = traffic.GetCar(i);
                if ((pulse + i) % 2 != 0 || !car.Driver.isActiveAndEnabled ||
                    car.Audio.Engine.Phase != LastRouteCarEnginePhase.Running) continue;
                var outlet = car.Registry.ExhaustOutlet;
                if (outlet) Emit(outlet.position, car.Driver.transform.forward, drift, eye, car.Driver.Speed, false, i);
            }
            if (system.isPlaying && system.particleCount == 0) system.Stop(false);
        }

        private void Emit(Vector3 outlet, Vector3 forward, Vector3 wind, Vector3 eye, float speed, bool bus, int index)
        {
            float distance = (outlet - eye).sqrMagnitude;
            float range = bus ? 24f : 16f;
            if (distance >= range * range) return;
            float weight = Mathf.InverseLerp(range * range, range * range * .35f, distance);
            float moving = Mathf.Clamp01(speed / 6f);
            float beat = Mathf.Sin(pulse * 1.37f + index * 2.1f);
            float opacity = (bus ? .31f : .19f) * weight * (1f - moving * .57f) * (1f + .17f * beat);
            if (!system.isPlaying) system.Play(false);
            system.Emit(new ParticleSystem.EmitParams
            {
                position = outlet,
                velocity = wind - forward * (.82f + .16f * beat) + Vector3.up * (.29f + .08f * beat)
                    + Vector3.Cross(Vector3.up, forward) * (.13f * beat),
                startLifetime = (bus ? 1.46f : 1.02f) - .38f * moving,
                startSize = (bus ? .96f : .59f) + .11f * beat,
                startColor = new Color(.53f, .57f, .56f, opacity),
                rotation = (pulse * 137 + index * 71) % 360
            }, 1);
        }
    }
}
