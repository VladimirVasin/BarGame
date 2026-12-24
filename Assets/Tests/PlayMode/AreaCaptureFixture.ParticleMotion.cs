#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(360000), Explicit("Practical light motes, pooled traffic and pressure vent timing")]
        public IEnumerator LocalParticlePresentation()
        {
            const string id = "graphics-route";
            float step = Time.captureDeltaTime;
            IEnumerator Ready(System.Func<bool> ok)
            {
                for (int i = 0; i < 1600 && !ok(); i++) yield return null;
                Assert.That(ok(), Is.True);
            }

            UnityEditor.EditorApplication.LockReloadAssemblies();
            try
            {
                Time.captureDeltaTime = 1f / 24f;
                GameSessionState.BeginNewGame(id);
                GameSessionState.TryStartGameTimeAt(22 * 60);
                GameSessionState.EnterBar(id);
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                BarInteriorRoot bar = null;
                yield return Ready(() => (bar = Object.FindAnyObjectByType<BarInteriorRoot>()) && bar.IsInitialized);
                bar.ArrivalPresentation?.Skip();
                var camera = Camera.main;
                camera.GetComponent<PlayerCameraFollow>().enabled = false;
                var lights = bar.Atmosphere.PracticalLights.Where(l => l.name.StartsWith("counter-pendant-")).ToArray();
                var dust = bar.Atmosphere.GetComponentInChildren<PracticalDust>().GetComponent<ParticleSystem>();
                Assert.That(lights.Length, Is.EqualTo(3));
                var glow = lights[2].transform.position;
                var shot = Shot.At("counter", glow + new Vector3(-.52f, -.93f, -1.55f), glow - Vector3.up * .62f, 46f);
                ApplyCityLightingPose(camera, shot);
                for (int i = 0; i < 16; i++) yield return null;
                Assert.That(dust.particleCount, Is.GreaterThan(0));
                Assert.That(dust.GetComponent<Renderer>().sharedMaterial, Is.SameAs(CityNightResources.Motes));
                Assert.That(CityNightResources.Motes.GetTexture("_ParticleMask").width, Is.EqualTo(64));
                Assert.That(CityNightResources.AtmosphereMaterial.GetFloat("_MaskBlend"), Is.Zero);
                Assert.That(AudioListener.volume, Is.Zero);
                foreach (var light in lights) light.enabled = false;
                yield return null;
                Assert.That(dust.particleCount, Is.Zero);
                foreach (var light in lights) light.enabled = true;
                yield return ReleaseBarService();

                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return Ready(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized);
                city.Player.Motor.SetInputEnabled(false);
                camera = city.Camera;
                camera.GetComponent<PlayerCameraFollow>().enabled = false;
                var line = city.Bus;
                line.enabled = false;
                line.PrepareForDetachedTravel();
                Assert.That(line.AdvanceToNextService(), Is.GreaterThanOrEqualTo(0));
                var bus = line.Actor;
                bus.BindPresentation(line.GetOrCreatePresentation());
                var tail = bus.transform.TransformPoint(new Vector3(-.79f, .30f, bus.LocalVisualBounds.min.z));
                shot = Shot.At("stop", tail + bus.Rotation * new Vector3(-2.4f, .61f, -2.42f),
                    tail - bus.TravelDirection * .37f + Vector3.up * .36f, 46f);
                MoveCityLightingObserver(city, shot);
                city.Visibility.Refresh(true);
                city.DayNight.ApplyCurrentTime(true);
                var traffic = city.AmbientTraffic;
                var gas = traffic.transform.Find("Traffic exhaust").GetComponent<ParticleSystem>();
                for (int i = 0; i < 28; ++i) yield return null;
                Assert.That(gas.GetComponent<Renderer>().sharedMaterial, Is.SameAs(CityNightResources.Smoke));
                Assert.That(gas.particleCount, Is.InRange(1, 64));
                traffic.enabled = false;
                Assert.That(gas.particleCount, Is.Zero);
                traffic.enabled = true;

                var factory = city.Cannery;
                factory.AutoAdvance = false;
                factory.ForcePresentation = true;
                var plan = factory.Plan;
                shot = Shot.At("vent", plan.World(new Vector3(-5.7f, 5.65f, 3.65f)),
                    plan.World(new Vector3(-7.65f, 5.2f, 2.15f)), 42f);
                MoveCityLightingObserver(city, shot);
                city.Visibility.Refresh(true);
                city.DayNight.ApplyCurrentTime(true);
                for (int i = 0; i < 10; ++i) yield return null;
                double cool = factory.Cycle.ProductionStageStart(CityCanneryProductionStage.Cool);
                factory.ApplyAt(cool + .55);
                Assert.That(factory.SteamParticleCount, Is.GreaterThan(0));
                factory.ApplyAt(CanneryTime(factory, CityCanneryProductionStage.Cool, .7f));
                Assert.That(factory.SteamParticleCount, Is.Zero);

                var cafe = city.World.Cafe;
                Assert.That(cafe.Cast.TryGetCup(MountainRoadCafeCastRole.PairMan, out var man), Is.True);
                Assert.That(cafe.Cast.TryGetCup(MountainRoadCafeCastRole.PairWoman, out _), Is.True);
                var cup = man.PourTarget.position;
                var right = cafe.Plan.Right;
                var front = cafe.Plan.Forward;
                var up = Vector3.up;
                shot = Shot.At("coffee", cup + front * .48f - right * .36f + up * .18f,
                    cup + up * .05f, 40f);
                city.Player.Motor.Teleport(cafe.Plan.Center - front * 3.8f + up * PlayerFactory.GroundedRootOffset);
                ApplyCityLightingPose(camera, shot);
                city.Visibility.Refresh(true);
                city.DayNight.ApplyCurrentTime(true);
                for (int i = 0; i < 12; ++i) yield return null;
                var coffee = cafe.Service.transform.Find("Coffee steam").GetComponent<ParticleSystem>();
                Assert.That(coffee.GetComponent<Renderer>().sharedMaterial, Is.SameAs(CityNightResources.Steam));
                Assert.That(coffee.particleCount, Is.InRange(1, 16));
                cafe.Service.ResetExact();
                Assert.That(coffee.particleCount, Is.Zero);
            }
            finally
            {
                UnityEditor.EditorApplication.UnlockReloadAssemblies();
                Time.captureDeltaTime = step;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }
    }
}
#endif
