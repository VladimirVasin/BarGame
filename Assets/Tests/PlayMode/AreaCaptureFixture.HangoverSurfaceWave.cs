using System.Collections;
using System.Collections.Generic;
using System.IO;
using BarPromenade.Rendering;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Review the travelling heartbeat on the morning crossing.")]
        public IEnumerator HangoverSurfaceWaveAtMorningCrossing() => CaptureSurfaceWave(471, "0751");

        [UnityTest, Explicit("Review the travelling heartbeat on the night crossing.")]
        public IEnumerator HangoverSurfaceWaveAtNightCrossing() => CaptureSurfaceWave(228, "0348");

        private static IEnumerator CaptureSurfaceWave(int minute, string time)
        {
            if (Application.isBatchMode) Assert.Ignore("The street capture requires the displayed Game view.");
            string folder = Path.Combine("Captures", "HangoverSurfaceWave" + time);
            float step = Time.captureDeltaTime, volume = AudioListener.volume;
            bool lens = GraphicsEffectsSettings.IntoxicationLensFxEnabled, recording = false;
            PlayerCameraFollow follow = null;
            GameSessionState.BeginNewGame();
            try
            {
                var street = new Vector3(158f, 8.2f, -8.7f);
                Assert.That(GameSessionState.TryPrepareGameTimeAt(minute), Is.True);
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                AreaTravelService.PrepareCheckpointArrival(AreaTravelRequest.ToPoint(GameAreaId.City, street));
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitFor(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) &&
                    city.IsInitialized && !AreaTravelService.IsTraveling, "City crossing");
                city.DayNight.ApplyCurrentTime(true);
                city.Night.Atmosphere.RefreshImmediate();
                city.Visibility.Refresh(true);
                Camera camera = city.Camera;
                Assert.That(camera.targetTexture, Is.Null);
                Transform hero = city.Player.Motor.transform;
                Vector3 feet = hero.position;
                Assert.That(Vector3.Distance(feet, street), Is.LessThan(3f));
                Vector2 ground = new Vector2(feet.x, feet.z), nearest = ground;
                float closest = float.PositiveInfinity;
                foreach (Rect rect in CityStreetSurfacePlanner.Create(city.Layout).CrosswalkWalkableRectangles)
                {
                    float distance = (rect.center - ground).sqrMagnitude;
                    if (distance >= closest) continue;
                    closest = distance;
                    nearest = rect.center;
                }
                Assert.That(closest, Is.LessThan(24f * 24f));
                var ahead = new Vector3(nearest.x - ground.x, 0, nearest.y - ground.y).normalized;
                hero.rotation = Quaternion.LookRotation(ahead);
                follow = camera.GetComponent<PlayerCameraFollow>();
                void Orbit(float degrees)
                {
                    Vector3 direction = Quaternion.AngleAxis(degrees, Vector3.up) * ahead;
                    Vector3 eye = feet + Vector3.up * 1.65f - direction * 2.45f + Vector3.Cross(Vector3.up, direction) * .65f;
                    follow.SetFixedPose(eye, Quaternion.LookRotation(direction) * Quaternion.Euler(8f, 0, 0), 58f);
                }
                Orbit(0);
                foreach (var hud in Object.FindObjectsByType<IntoxicationHudView>(FindObjectsSortMode.None)) hud.enabled = false;
                foreach (var hud in Object.FindObjectsByType<JournalNoticeView>(FindObjectsSortMode.None)) hud.enabled = false;
                foreach (var hud in Object.FindObjectsByType<PlayerCoordinatesHud>(FindObjectsSortMode.None)) hud.enabled = false;
                foreach (var hud in Object.FindObjectsByType<GameDayAnnouncementView>(FindObjectsSortMode.None)) hud.enabled = false;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                Time.captureDeltaTime = 1f / 30f;
                var debug = Object.FindAnyObjectByType<MinigameDebugWindow>();
                Assert.That(debug.Open() && debug.TryTriggerHangover(), Is.True);
                yield return WaitFor(() => GameSessionState.Hangover.Age >= 3.7f, "First normal beats");
                Directory.CreateDirectory(folder);
                var pcm = new List<float>();
                void ReadAudio(bool keep)
                {
                    int count = AudioRenderer.GetSampleCountForCaptureFrame();
                    if (count <= 0) return;
                    using var frame = new NativeArray<float>(count * 2, Allocator.Temp);
                    Assert.That(AudioRenderer.Render(frame), Is.True);
                    if (keep) pcm.AddRange(frame.ToArray());
                }
                recording = AudioRenderer.Start();
                Assert.That(recording, Is.True);
                yield return null;
                ReadAudio(false);
                AudioRenderer.Stop();
                recording = false;
                yield return null;
                recording = AudioRenderer.Start();
                Assert.That(recording, Is.True);
                AudioListener.volume = 1f;
                var end = new WaitForEndOfFrame();
                var chest = ((Player3DCharacterPresentation)city.Player.Visual).Registry.Anchors.Chest;
                Vector4 lastHeading = default;
                float lastAge = 2f, quiet = 1f, normalPeak = 0f, spasmPeak = 0f, redCoat = 0f;
                for (int i = 0; i < 122; i++)
                {
                    float age = GameSessionState.Hangover.Age;
                    float turn = Mathf.SmoothStep(0f, 1f, (age - 4.40f) / .48f)
                        * (1f - Mathf.SmoothStep(0f, 1f, (age - 5.08f) / .52f));
                    Orbit(turn * 17f);
                    yield return null;
                    yield return end;
                    ReadAudio(true);
                    Vector4 wave = IntoxicationRenderState.SurfaceWaveDirection;
                    float elapsed = GameSessionState.Hangover.SecondsSinceHeartbeat;
                    if (wave.z > 0f && lastHeading.z > 0f && elapsed >= lastAge)
                        Assert.That(new Vector2(wave.x - lastHeading.x, wave.y - lastHeading.y).sqrMagnitude,
                            Is.LessThan(.000001f), "The launched wave stays on the street during the orbit.");
                    lastHeading = wave;
                    lastAge = elapsed;
                    if (i % 2 != 0) continue;
                    Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        File.WriteAllBytes(Path.Combine(folder, $"street-{i / 2:D3}.png"), frame.EncodeToPNG());
                        var pixels = frame.GetPixels32();
                        Vector3 coat = camera.WorldToViewportPoint(chest.position);
                        int samples = 0, reds = 0, coatSamples = 0, coatReds = 0;
                        for (int y = 0; y < frame.height * .72f; y += 3)
                        for (int x = 0; x < frame.width; x += 3)
                        {
                            Color32 c = pixels[y * frame.width + x];
                            bool red = c.r > 72 && c.r > 1.55f * c.g + 10 && c.r > 1.40f * c.b + 10;
                            samples++;
                            if (red) reds++;
                            if (Mathf.Abs((float)x / frame.width - coat.x) > .008f ||
                                Mathf.Abs((float)y / frame.height - coat.y) > .010f) continue;
                            coatSamples++;
                            if (red) coatReds++;
                        }
                        float fraction = (float)reds / samples;
                        if (coatSamples > 0) redCoat = Mathf.Max(redCoat, (float)coatReds / coatSamples);
                        if (elapsed > 1.58f) quiet = Mathf.Min(quiet, fraction);
                        else if (wave.w > .85f) spasmPeak = Mathf.Max(spasmPeak, fraction);
                        else normalPeak = Mathf.Max(normalPeak, fraction);
                    }
                    finally { Object.Destroy(frame); }
                }
                WritePcmWave(Path.Combine(folder, "street.wav"), pcm.ToArray(), AudioSettings.outputSampleRate, 2, 1f);
                Debug.Log($"Surface wave {time}: rest {quiet:F4}, beat {normalPeak:F4}, spasm {spasmPeak:F4}, coat {redCoat:F4}");
                Assert.That(GameSessionState.GameMinuteOfDay, Is.EqualTo(minute));
                Assert.That(normalPeak, Is.GreaterThan(quiet + .025f));
                Assert.That(spasmPeak, Is.GreaterThan(quiet + .035f));
                Assert.That(redCoat, Is.LessThan(.12f), "The coat stays clear as the front passes behind it.");
                Assert.That(pcm.Exists(v => Mathf.Abs(v) > .001f), Is.True);
            }
            finally
            {
                if (recording) { AudioListener.volume = 0f; AudioRenderer.Stop(); }
                AudioListener.volume = volume;
                if (follow) follow.ClearFixedPose();
                Time.captureDeltaTime = step;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = lens;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }
    }
}
