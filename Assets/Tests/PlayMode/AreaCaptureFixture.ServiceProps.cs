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
        [UnityTest, Explicit("Service props at eye level and in detail"), Timeout(240000)]
        public IEnumerator ServicePropPresentation()
        {
            float oldStep = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 24f;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                GameSessionState.EnterPawnshop();
                yield return SceneManager.LoadSceneAsync(SceneIds.PawnshopInterior);
                PawnshopInteriorRoot pawn = null;
                yield return Ready(() => (pawn = Object.FindAnyObjectByType<PawnshopInteriorRoot>()) && pawn.IsInitialized);
                pawn.CameraFollow.enabled = false;
                HideHero(pawn.Player.GameObject);
                yield return ReviewProp(null, pawn.Camera, "Projector", new Vector3(1.24f,1.57f,-3.30f),
                    new Vector3(1.88f,1.40f,-2.54f), .17f, 45f, 34f);

                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return Ready(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized);
                city.Player.Motor.SetInputEnabled(false);
                city.Camera.GetComponent<PlayerCameraFollow>().enabled = false;
                city.Weather.enabled = false;
                city.Rain.SetIntensity(0);
                CityWetSurfaceRegistry.SetImmediate(0f);
                HideHero(city.Player.GameObject);
                yield return ReviewProp(city, city.Camera, "Torch", new Vector3(4.76f,1.52f,-3.44f),
                    new Vector3(5.33f,1.27f,-4.58f), .11f, 52f, 35f);
                yield return ReviewProp(city, city.Camera, "Pump", new Vector3(5.38f,1.49f,-3.04f),
                    new Vector3(5.74f,.66f,-3.61f), .29f, 51f, 42f);
                yield return ReviewProp(city, city.Camera, "Buoy", new Vector3(-14.98f,3.06f,-5.14f),
                    new Vector3(-16.44f,2.55f,-4.04f), .42f, 52f, 43f);
                yield return ReviewProp(city, city.Camera, "Welder", new Vector3(-9.84f,1.94f,-.31f),
                    new Vector3(-8.014f,2.06f,.642f), .865f, 48f, 42f);
                yield return ReviewProp(city, city.Camera, "Press", new Vector3(2.15f,1.94f,-4.32f),
                    new Vector3(2.32f,1.88f,-2.83f), .52f, 49f, 43f);
            }
            finally
            {
                Time.captureDeltaTime = oldStep;
                GameSessionState.TrySetDebugWeather(null);
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);

            static IEnumerator Ready(System.Func<bool> ready)
            {
                for (int i = 0; i < 1800 && !ready(); i++) yield return null;
                Assert.That(ready(), Is.True);
                for (int i = 0; i < 6; i++) yield return null;
            }

            static void HideHero(GameObject player)
            {
                foreach (var part in player.GetComponentsInChildren<Renderer>(true))
                    if (!(part is ParticleSystemRenderer)) part.forceRenderingOff = true;
            }
        }

        private static IEnumerator ReviewProp(CityGameRoot city, Camera camera, string key,
            Vector3 eye, Vector3 detail, float height, float fov, float zoom)
        {
            var parts = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include)
                .Where(part => part.name == "Service " + key).ToArray();
            Assert.That(parts.Length, Is.EqualTo(1), key);
            var item = parts[0];
            Transform frame = item.transform.parent;
            var target = item.transform.localPosition + Vector3.up * height;
            var garage = key is "Pump" or "Torch";
            var group = garage ? frame.GetComponentsInChildren<MeshRenderer>(true)
                .Where(part => part.name is "Service Torch" or "Service Pump").ToArray() : parts;
            Assert.That(group.Length, Is.EqualTo(garage ? 2 : 1));
            Assert.That(item.sharedMaterial, Is.EqualTo(Resources.Load<Material>("ServiceProps/Patina")));
            Assert.That(item.GetComponent<Collider>(), Is.Null);
            foreach (bool close in new[] { false, true })
            {
                string label = key + (close ? "-detail" : "-wide");
                var pose = Shot.At(label, frame.TransformPoint(close ? detail : eye),
                    frame.TransformPoint(target), close ? zoom : fov);
                if (city)
                {
                    MoveCityLightingObserver(city, pose);
                    city.Visibility.Refresh(true);
                    city.DayNight.ApplyCurrentTime(true);
                }
                ApplyCityLightingPose(camera, pose);
                for (int i = 0; i < 10; i++) yield return null;
                ApplyCityLightingPose(camera, pose);
                Assert.That(item.gameObject.activeInHierarchy && item.enabled && !item.forceRenderingOff, Is.True, key);
                Assert.That(item.bounds.min.y, Is.EqualTo(item.transform.position.y).Within(.003f), key);
                float clock = Time.timeScale;
                try
                {
                    Time.timeScale = 0f;
                    // Change membership before rendering. The resident drawer can retain
                    // the previous frame's visibility during immediate Camera.Render calls.
                    foreach (var part in group) part.gameObject.SetActive(false);
                    for (int i = 0; i < 3; i++) yield return null;
                    ApplyCityLightingPose(camera, pose);
                    CaptureCurrentCamera(camera, "ServiceProps", label+"-before", 1440, 810);
                    foreach (var part in group) part.gameObject.SetActive(true);
                    for (int i = 0; i < 3; i++) yield return null;
                    ApplyCityLightingPose(camera, pose);
                    CaptureCurrentCamera(camera, "ServiceProps", label+"-after", 1440, 810);
                }
                finally
                {
                    foreach (var part in group) part.gameObject.SetActive(true);
                    Time.timeScale = clock;
                }
            }
        }
    }
}
#endif
