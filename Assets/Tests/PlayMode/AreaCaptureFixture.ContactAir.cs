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
        [UnityTest, Timeout(360000), Explicit("Bar pour, hearth, carpet contacts and puddles")]
        public IEnumerator ContactAirPresentation()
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
                Assert.That(AudioListener.volume, Is.Zero);
                var service = bar.DrinkShop.ServiceView;
                Assert.That(service.ShowVesselForDrink(DrinkId.LightBeer), Is.True);
                Assert.That(service.SetActiveVesselAtBeerTap(1f), Is.True);
                Vector3 up = Vector3.up;
                var rim = service.ActiveVessel.PourTargetWorldPosition;
                var tap = service.BeerTapSpoutWorldPosition;
                Shot shot = Shot.At("pint", rim + new Vector3(-.16f, .046f, -.33f),
                    (tap + rim) * .5f - up * .081f, 47f);
                ApplyCityLightingPose(camera, shot);
                for (int i = 0; i < 12; i++)
                {
                    service.SetFillProgress((i + 4) / 58f);
                    service.SetPourStreamFromBeerTap(new Color(.92f, .61f, .21f), .019f);
                    yield return null;
                }
                Assert.That(service.StreamRoot.TransformPoint(Vector3.up).y,
                    Is.EqualTo(service.ActiveVessel.LiquidRenderer.bounds.max.y).Within(.002f));
                Assert.That(service.StreamRenderer.bounds.size.x, Is.EqualTo(.019f).Within(.002f));
                Assert.That(service.transform.Find("Pour droplets").GetComponent<ParticleSystem>().particleCount, Is.Positive);
                Assert.That(service.transform.Find("Pint bubbles").GetComponent<ParticleSystem>().particleCount, Is.Positive);
                service.HidePourStream();
                service.HideVessel();
                yield return null;
                Assert.That(service.transform.Find("Pint bubbles").GetComponent<ParticleSystem>().particleCount, Is.Zero);
                yield return ReleaseBarService();

                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeFromWake();
                yield return SceneManager.LoadSceneAsync(SceneIds.MothersHouseInterior);
                MothersHouseInteriorRoot house = null;
                yield return Ready(() => (house = Object.FindAnyObjectByType<MothersHouseInteriorRoot>()) && house.IsInitialized);
                house.FixedCamera.enabled = false;
                house.CameraFollow.enabled = false;
                camera = Camera.main;
                shot = Shot.At("fire", house.Room.TransformPoint(new Vector3(-.25f, .91f, 2.18f)),
                    house.Room.TransformPoint(new Vector3(0, .69f, 3.53f)), 43f);
                ApplyCityLightingPose(camera, shot);
                for (int i = 0; i < 12; i++) yield return null;
                var hearth = house.Atmosphere.transform.Find("Hearth sparks").GetComponent<ParticleSystem>();
                yield return Ready(() => hearth.particleCount > 0);
                var dust = house.Atmosphere.transform.Find("Dust in practical light").GetComponent<ParticleSystem>();
                Assert.That(dust.particleCount, Is.Positive);
                house.Atmosphere.FireLight.enabled = false;
                yield return null;
                Assert.That(hearth.particleCount, Is.Zero);
                house.Atmosphere.FireLight.enabled = true;

                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return Ready(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized);
                city.Player.Motor.SetInputEnabled(false);
                camera = city.Camera;
                camera.GetComponent<PlayerCameraFollow>().enabled = false;
                city.Weather.enabled = false;
                city.Rain.SetIntensity(0);
                CityWetSurfaceRegistry.SetImmediate(0f);
                var air = city.GetComponentInChildren<CityContactAir>();
                var clouds = air.transform.Find("Local plumes").GetComponent<ParticleSystem>();
                var beads = air.transform.Find("Contact droplets").GetComponent<ParticleSystem>();
                var woman = city.DryingYardBabushkas.First(w => w.Carpet);
                var carpet = woman.Carpet.transform.position - up * .5f;
                var frame = woman.transform;
                shot = Shot.At("carpet", carpet + frame.right * 1.94f - frame.forward * 1.48f + up * .25f,
                    carpet - frame.forward * .32f, 51f);
                void Look()
                {
                    MoveCityLightingObserver(city, shot);
                    city.Visibility.Refresh(true);
                    city.DayNight.ApplyCurrentTime(true);
                }
                Look();
                int strikes = woman.StrikeCount;
                yield return Ready(() => woman.StrikeCount > strikes);
                yield return null;
                Assert.That(clouds.particleCount, Is.Positive);
                var contacts = city.Rain.Contacts;
                CityWetSurfaceRegistry.SetImmediate(1f);
                var patch = city.World.Root.GetComponentsInChildren<CityRainWaterReceiver>()
                    .Where(receiver => receiver.Puddles != null).SelectMany(receiver => receiver.Puddles)
                    .OrderByDescending(box => box.Size.x * box.Size.z)
                    .First(box => contacts.ProbeSurface(new Ray(box.Center + 8f * up, Vector3.down),
                        10f, out var hit) && hit.Kind == CityRainSurfaceKind.Puddle);
                var point = patch.Center + up * .003f;
                shot = Shot.At("step", point + Vector3.right * 1.65f + up * .63f, point + up * .18f, 39f);
                Look();
                var hero = city.Player.GameObject.transform;
                city.Player.Motor.Teleport(point + up * PlayerFactory.GroundedRootOffset);
                CityWetSurfaceRegistry.SetImmediate(1f);
                var heel = point + up * .21f;
                Assert.That(HeroFootstepGround.TryResolve(heel, hero, out var kind, out var film), Is.True);
                Assert.That(kind, Is.EqualTo(FootstepGroundKind.Puddle));
                Assert.That(film.y, Is.EqualTo(patch.Center.y).Within(.001f));
                Assert.That(HeroFootstepGround.TryPlay(heel, hero), Is.True);
                yield return null;
                Assert.That(beads.particleCount, Is.Positive);
                air.gameObject.SetActive(false);
                Assert.That(beads.particleCount + clouds.particleCount, Is.Zero);
            }
            finally
            {
                UnityEditor.EditorApplication.UnlockReloadAssemblies();
                Time.captureDeltaTime = step;
                GameSessionState.TrySetDebugWeather(null);
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }
    }
}
#endif
