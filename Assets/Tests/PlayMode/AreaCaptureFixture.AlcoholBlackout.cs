using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        internal static Color32[] SaveBlackoutFrame(string folder, string file, bool measure = false)
        {
            Camera camera = Camera.main;
            var target = RenderTexture.GetTemporary(960, 540, 24);
            var old = camera.targetTexture;
            var previous = RenderTexture.active;
            var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
                return measure ? image.GetPixels32() : null;
            }
            finally
            {
                camera.targetTexture = old;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }

        // Mean neighbouring-pixel contrast in a patch of the striped target, independent
        // of exposure. The same physical patch is compared through the same paused camera.
        private static float FocusDetail(Color32[] frame, float u, float v)
        {
            int cx = Mathf.RoundToInt(u * 960), cy = Mathf.RoundToInt(v * 540);
            float sum = 0;
            for (int y = cy - 11; y <= cy + 11; y++)
                for (int x = cx - 11; x <= cx + 11; x++)
                {
                    int i = y * 960 + x;
                    sum += Mathf.Abs(frame[i].r - frame[i + 2].r) + Mathf.Abs(frame[i].r - frame[i + 1920].r);
                }
            return sum / (23 * 23);
        }

        [UnityTest, Explicit("Read back peripheral detail across the same view and a turn of the hero.")]
        public IEnumerator BlackoutFocusFollowsHero()
        {
            const string directory = "Captures/BlackoutFocus";
            Directory.CreateDirectory(directory);
            bool savedLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            bool savedCrop = GraphicsEffectsSettings.AspectRatio43Enabled;
            Material ink = null;
            Texture2D stripes = null;
            GameObject chart = null;
            Camera camera = null;
            int mask = 0;
            Pose cameraPose = default;
            try
            {
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                GraphicsEffectsSettings.AspectRatio43Enabled = false;
                GameSessionState.BeginNewGame();
                GameSessionState.EnterBar(CityBar.DefaultHomeBarId);
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                bar.ArrivalPresentation?.Skip();
                GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
                Assert.That(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order).Succeeded, Is.True);
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
                camera = Camera.main;
                mask = camera.cullingMask;
                cameraPose = new Pose(camera.transform.position, camera.transform.rotation);
                for (int i = 0; i < 240 && AlcoholBlackout.FocusFor(camera, out _) < .005f; ++i) yield return null;
                Assert.That(AlcoholBlackout.FocusFor(camera, out Ray gaze), Is.GreaterThan(0f));
                // Hold the same scene, camera and lens warp while sampling three points
                // on the optical timeline. The graph still obtains its eye from the live rig.
                using (GameTimeScaleRuntime.AcquirePause())
                {
                    var episode = Object.FindAnyObjectByType<AlcoholBlackout>();
                    var loss = typeof(AlcoholBlackout).GetField("focusLoss",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    loss.SetValue(episode, 0f);
                    SaveBlackoutFrame(directory, "bar-start.png");
                    loss.SetValue(episode, 1f);
                    SaveBlackoutFrame(directory, "bar-peak.png");

                    camera.transform.SetPositionAndRotation(gaze.origin - gaze.direction * 1.5f,
                        Quaternion.LookRotation(gaze.direction, Vector3.up));
                    camera.aspect = 960f / 540f;
                    camera.cullingMask = 1 << 30;
                    stripes = new Texture2D(256, 256, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    var texels = new Color32[256 * 256];
                    for (int y = 0; y < 256; y++)
                        for (int x = 0; x < 256; x++)
                        {
                            byte shade = ((x + y) & 1) == 0 ? (byte)225 : (byte)28;
                            texels[y * 256 + x] = new Color32(shade, shade, shade, 255);
                        }
                    stripes.SetPixels32(texels);
                    stripes.Apply();
                    ink = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    ink.SetTexture("_BaseMap", stripes);
                    ink.SetFloat("_Cull", 0f);
                    chart = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    chart.layer = 30;
                    chart.transform.SetPositionAndRotation(gaze.GetPoint(5f), camera.transform.rotation);
                    float height = 2f * 6.5f * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                    chart.transform.localScale = new Vector3(height * 2.1f, height * 1.2f, 1f);
                    chart.GetComponent<Renderer>().sharedMaterial = ink;
                    loss.SetValue(episode, 0f);
                    var clear = SaveBlackoutFrame(directory, "chart-start.png", true);
                    loss.SetValue(episode, .5f);
                    var midway = SaveBlackoutFrame(directory, "chart-midway.png", true);
                    loss.SetValue(episode, 1f);
                    var peak = SaveBlackoutFrame(directory, "chart-peak.png", true);
                    foreach (float edge in new[] { .12f, .88f })
                    {
                        float original = FocusDetail(clear, edge, .5f);
                        float mid = FocusDetail(midway, edge, .5f);
                        float end = FocusDetail(peak, edge, .5f);
                        Assert.That(original, Is.GreaterThan(10f));
                        Assert.That(mid, Is.LessThan(original * .88f));
                        Assert.That(end, Is.LessThan(mid * .58f));
                    }
                    Assert.That(FocusDetail(peak, .5f, .5f), Is.GreaterThan(FocusDetail(clear, .5f, .5f) * .72f));
                    Transform actor = bar.Player.Motor.transform;
                    actor.rotation = Quaternion.AngleAxis(24f, camera.transform.up) * actor.rotation;
                    AlcoholBlackout.FocusFor(camera, out Ray turned);
                    var plane = new Plane(-gaze.direction, chart.transform.position);
                    Assert.That(plane.Raycast(turned, out float distance), Is.True);
                    Vector3 aim = camera.WorldToViewportPoint(turned.GetPoint(distance));
                    Assert.That(aim.x, Is.InRange(.61f,.90f));
                    var lookingSideways = SaveBlackoutFrame(directory, "chart-turned.png", true);
                    Assert.That(FocusDetail(lookingSideways, aim.x, aim.y),
                        Is.GreaterThan(FocusDetail(lookingSideways, .5f, .5f) * 2f));
                    GraphicsEffectsSettings.IntoxicationLensFxEnabled = false;
                    var off = SaveBlackoutFrame(directory, "chart-fx-off.png", true);
                    Assert.That(FocusDetail(off, .12f, .5f), Is.GreaterThan(FocusDetail(peak, .12f, .5f) + 8f));
                }
            }
            finally
            {
                if (camera != null) { camera.ResetAspect(); camera.cullingMask = mask; camera.transform.SetPositionAndRotation(cameraPose.position, cameraPose.rotation); }
                if (chart != null) Object.Destroy(chart);
                if (stripes != null) Object.Destroy(stripes);
                if (ink != null) Object.Destroy(ink);
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = savedLens;
                GraphicsEffectsSettings.AspectRatio43Enabled = savedCrop;
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, Explicit("Compare actual counter pendants in the bar and during a turn away.")]
        public IEnumerator HangoverCounterLightsThroughTurn()
        {
            const string folder = "Captures/HangoverBarLight";
            float step = Time.captureDeltaTime;
            bool lens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            bool crop = GraphicsEffectsSettings.AspectRatio43Enabled;
            Camera camera = null;
            RenderTexture reviewTarget = null, previousTarget = null;
            GameSessionState.BeginNewGame("hangover-counter");
            GameSessionState.EnterBar("hangover-counter");
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                GraphicsEffectsSettings.AspectRatio43Enabled = false;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                BarInteriorRoot bar = null;
                yield return WaitFor(() => (bar = Object.FindAnyObjectByType<BarInteriorRoot>()) && bar.IsInitialized, "Bar");
                bar.ArrivalPresentation?.Skip();
                camera = Camera.main;
                previousTarget = camera.targetTexture;
                reviewTarget = RenderTexture.GetTemporary(960, 540, 24);
                camera.targetTexture = reviewTarget;
                camera.GetComponent<PlayerCameraFollow>().enabled = false;
                Transform bulb = bar.Room.Find("Practical Bulb 1");
                Assert.That(bulb, Is.Not.Null);
                Vector3 light = bulb.GetComponent<Renderer>().bounds.center;
                Vector3 eye = bar.Room.TransformPoint(new Vector3(-2.65f, 1.58f, .12f));
                Quaternion view = Quaternion.LookRotation(light - eye + bar.Room.right * .79f - bar.Room.up * .34f);
                camera.fieldOfView = 58f;
                Directory.CreateDirectory(folder);
                void Photo(string name, float yaw, float pitch = 0f)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.AngleAxis(yaw, bar.Room.up) * view * Quaternion.Euler(pitch, 0f, 0f));
                    SaveBlackoutFrame(folder, name + ".png");
                }

                Photo("sober", 0f);
                GameSessionState.StartHangover();
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(BarPromenade.Rendering.IntoxicationRenderState.HangoverFor(camera).x, Is.GreaterThan(.9f));
                Photo("light", 0f);
                for (int i = 0; i < 20; i++)
                {
                    yield return null;
                    yield return null;
                    Photo($"hold-{i:D2}", 0f);
                }
                // Lower the gaze to the counter, clear of the pendants, and
                // stay there through the full decay of the retinal silhouette.
                for (int i = 1; i <= 8; i++)
                {
                    yield return null;
                    Photo("turn-" + i, 3f * i, 3.5f * i);
                }
                for (int i = 0; i < 24; i++)
                {
                    for (int tick = 0; tick < 3; tick++) yield return null;
                    Photo($"fade-{i:D2}", 24f, 28f);
                }
                Photo("clear", 24f, 28f);
            }
            finally
            {
                if (camera != null) camera.targetTexture = previousTarget;
                if (reviewTarget != null) RenderTexture.ReleaseTemporary(reviewTarget);
                Time.captureDeltaTime = step;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = lens;
                GraphicsEffectsSettings.AspectRatio43Enabled = crop;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }

        [UnityTest, Explicit("Check the night street through a heartbeat and a migraine in the Game view.")]
        public IEnumerator HangoverNightStreetKeepsShadowsReadable()
        {
            if (Application.isBatchMode) Assert.Ignore("Night street review uses the displayed Game view.");
            const string folder = "Captures/HangoverNightReadability";
            const int minute = 3 * 60 + 48;
            var street = new Vector3(-41.9f, 40.1f, -357.2f);
            var end = new WaitForEndOfFrame();
            float oldStep = Time.captureDeltaTime;
            float oldVolume = AudioListener.volume;
            bool recording = false;
            bool oldLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            PlayerCameraFollow follow = null;
            GameSessionState.BeginNewGame();
            try
            {
                Assert.That(GameSessionState.TryPrepareGameTimeAt(minute), Is.True);
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear); // City drizzle.
                GameSessionState.PreparePawnshopReturn();
                AreaTravelService.PrepareCheckpointArrival(AreaTravelRequest.ToPoint(GameAreaId.City, street));
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitFor(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) &&
                    city.IsInitialized && !AreaTravelService.IsTraveling, "Night ridge street");
                city.DayNight.ApplyCurrentTime(true);
                Assert.That(city.DayNight.CurrentSample.NightFactor, Is.EqualTo(1f));
                var camera = city.Camera;
                var hero = city.Player.Motor.transform;
                Assert.That(Vector3.Distance(hero.position, street), Is.LessThan(3f));
                // Look past the parking lamp toward the cafe entrance from the reported pavement.
                var bulb = new Vector3(-45.89f, 45.07f, -359.34f);
                var direction = Vector3.ProjectOnPlane(bulb - hero.position, Vector3.up).normalized;
                hero.rotation = Quaternion.LookRotation(direction);
                var eye = hero.position + Vector3.up * 1.75f - direction * 2.45f + Vector3.Cross(Vector3.up, direction) * .65f;
                follow = camera.GetComponent<PlayerCameraFollow>();
                follow.SetFixedPose(eye, Quaternion.LookRotation(bulb - eye) * Quaternion.Euler(18f, 0, 0), 58f);
                city.Night.Atmosphere.RefreshImmediate();
                city.Visibility.Refresh(true);
                Time.captureDeltaTime = 1f / 30f;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                Directory.CreateDirectory(folder);
                yield return null;
                yield return end;

                var rig = (Player3DCharacterPresentation)city.Player.Visual;
                (float facade, float road, float coat) Photo(string name)
                {
                    var frame = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
                        var pixels = frame.GetPixels32();
                        float Patch(float u, float v, float radius)
                        {
                            int x0 = Mathf.RoundToInt((u - radius) * frame.width), x1 = Mathf.RoundToInt((u + radius) * frame.width);
                            int y0 = Mathf.RoundToInt((v - radius) * frame.height), y1 = Mathf.RoundToInt((v + radius) * frame.height);
                            float sum = 0f;
                            for (int y = y0; y < y1; y++)
                                for (int x = x0; x < x1; x++)
                                {
                                    Color32 c = pixels[y * frame.width + x];
                                    sum += .2126f * c.r + .7152f * c.g + .0722f * c.b;
                                }
                            return sum / ((x1-x0) * (y1-y0));
                        }
                        Vector3 chest = camera.WorldToViewportPoint(rig.Registry.Anchors.Chest.position);
                        Assert.That(chest.y, Is.InRange(.035f, .9f));
                        return (Patch(.65f, .62f, .025f), Patch(.18f, .17f, .045f), Patch(chest.x, chest.y, .016f));
                    }
                    finally { Object.Destroy(frame); }
                }

                var sober = Photo("sober");
                var debug = Object.FindAnyObjectByType<MinigameDebugWindow>();
                var pcm = new List<float>(AudioSettings.outputSampleRate * 16);
                void ReadAudio(bool keep)
                {
                    int count = AudioRenderer.GetSampleCountForCaptureFrame();
                    using var frame = new NativeArray<float>(count * 2, Allocator.Temp);
                    if (count == 0) return;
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
                (float facade, float road, float coat) rest = default, beat = default, spasm = default;
                const int onset = 30;
                int spasmFrame = -1;
                float peakGain = 0f, lastGain = 0f;
                Assert.That(GameAudioMixer.Mixer.GetFloat(HomeToiletUnderwaterEffect.GainParameter, out float dryGain), Is.True);
                for (int i = 0; i < 350; i++)
                {
                    if (i == onset) Assert.That(debug.Open() && debug.TryTriggerHangover(), Is.True);
                    yield return null;
                    yield return end;
                    ReadAudio(true);
                    if (i % 2 == 0) Photo($"street-{i/2:D3}");
                    if (i == onset) rest = Photo("rest");
                    if (beat.facade == 0 && GameSessionState.Hangover.LensPulse > .97f) beat = Photo("beat");
                    if (spasmFrame < 0)
                    {
                        if (GameSessionState.Hangover.MigraineAmount <= .94f) continue;
                        spasm = Photo("spasm");
                        spasmFrame = i;
                        Assert.That(GameSessionState.GameMinuteOfDay, Is.EqualTo(minute));
                    }
                    int sinceSpasm = i - spasmFrame;
                    Assert.That(GameAudioMixer.Mixer.GetFloat(HomeToiletUnderwaterEffect.GainParameter, out float gain), Is.True);
                    if (sinceSpasm == 0) peakGain = gain;
                    if (sinceSpasm <= 29) Assert.That(gain, Is.LessThan(dryGain - 32f), "Keep the street behind the thud.");
                    if (sinceSpasm >= 32)
                        Assert.That(gain - lastGain, Is.InRange(-.01f, 1.3f), "The street returns smoothly.");
                    if (sinceSpasm == 48) Assert.That(gain, Is.InRange(dryGain - 28f, dryGain - 7f));
                    lastGain = gain;
                    if (sinceSpasm == 92) break;
                }
                Assert.That(spasmFrame, Is.GreaterThan(onset));
                Assert.That(lastGain, Is.EqualTo(dryGain).Within(.1f));
                Debug.Log($"Night street mix: spasm at frame {spasmFrame}, world at crest {peakGain:F1} dB, recovered {lastGain:F1} dB.");
                Assert.That(pcm.Exists(sample => Mathf.Abs(sample) > .001f), Is.True, "Record the actual street mix.");
                WritePcmWave(Path.Combine(folder, "street.wav"), pcm.ToArray(), AudioSettings.outputSampleRate, 2, 1f);
                Debug.Log($"03:48 facade/road/coat: sober={sober}, rest={rest}, beat={beat}, spasm={spasm}");
                Assert.That(sober.facade, Is.InRange(3f, 75f), "Measure an unlit facade.");
                Assert.That(rest.facade, Is.GreaterThan(sober.facade + 2f), "Night shadows open at rest.");
                Assert.That(beat.facade, Is.GreaterThan(rest.facade + .7f), "Heartbeat reads away from the lamp.");
                Assert.That(spasm.facade, Is.GreaterThan(sober.facade * .90f));
                Assert.That(spasm.road, Is.GreaterThan(sober.road * .78f), "The pavement remains legible during the attack.");
                Assert.That(spasm.coat, Is.GreaterThan(sober.coat * .74f), "The hero's jacket stays legible.");
            }
            finally
            {
                if (recording)
                {
                    AudioListener.volume = 0f;
                    AudioRenderer.Stop();
                }
                AudioListener.volume = oldVolume;
                if (follow) follow.ClearFixedPose();
                Time.captureDeltaTime = oldStep;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = oldLens;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }

        [UnityTest, Explicit("Review the city streetlight in drizzle on the actual Game view.")]
        public IEnumerator HangoverCityStreetlightThroughTurn()
        {
            if (Application.isBatchMode) Assert.Ignore("This capture requires the desktop Game view at end of frame.");
            const string folder = "Captures/HangoverCrossingTrail";
            Vector3 street = new Vector3(158f, 8.2f, -8.7f);
            float oldStep = Time.captureDeltaTime;
            bool oldLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            PlayerCameraFollow follow = null;
            GameSessionState.BeginNewGame();
            try
            {
                const int morning = 7 * 60 + 51;
                Assert.That(GameSessionState.TryPrepareGameTimeAt(morning), Is.True);
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear); // City's drizzle slot.
                AreaTravelService.PrepareCheckpointArrival(AreaTravelRequest.ToPoint(GameAreaId.City, street));
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitFor(() => !AreaTravelService.IsTraveling &&
                    (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized, "City street arrival");
                city.DayNight.ApplyCurrentTime(true);
                Camera camera = city.Camera;
                Assert.That(camera.targetTexture, Is.Null, "Use the player's normal display path.");
                Vector3 foot = city.Player.Motor.transform.position;
                Transform nearest = null;
                for (int index = 0; index < city.Night.Atmosphere.StreetMastCount; index++)
                {
                    Transform anchor = city.Night.LampAnchors[index];
                    if (nearest == null || (anchor.position - street).sqrMagnitude < (nearest.position - street).sqrMagnitude)
                        nearest = anchor;
                }
                Assert.That(nearest, Is.Not.Null);
                Vector3 bulb = nearest.position + Vector3.up * CityNightWorldBuilder.StreetLightBelowBulb;
                Assert.That(Vector3.Distance(foot, street), Is.LessThan(3f), "Use the reported sidewalk.");
                Vector3 toward = Vector3.ProjectOnPlane(bulb - foot, Vector3.up).normalized;
                city.Player.Motor.transform.rotation = Quaternion.LookRotation(toward);
                Vector3 eye = foot + Vector3.up * 1.75f - toward * 2.45f + Vector3.Cross(Vector3.up, toward) * .65f;
                Quaternion facing = Quaternion.LookRotation(bulb - eye) * Quaternion.Euler(10f, 0f, 0f);
                follow = camera.GetComponent<PlayerCameraFollow>();
                void Aim(float turn) => follow.SetFixedPose(eye, Quaternion.AngleAxis(67f * turn, Vector3.up) *
                    facing * Quaternion.Euler(11f * turn, 0f, 0f), 58f);
                Aim(0f);
                city.Night.Atmosphere.RefreshImmediate();
                city.Visibility.Refresh(true);
                Time.captureDeltaTime = 1f / 30f;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                Directory.CreateDirectory(folder);
                var end = new WaitForEndOfFrame();
                yield return null;
                yield return end;
                var point = camera.WorldToViewportPoint(bulb);
                Debug.Log($"Morning crossing glass {nearest.name} at {bulb}, camera {eye}, viewport {point}");
                (float core, float surround) Photo(string name)
                {
                    Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
                        var pixels = frame.GetPixels32();
                        int cx = Mathf.RoundToInt(point.x * frame.width), cy = Mathf.RoundToInt(point.y * frame.height);
                        int outside = Mathf.CeilToInt(.065f * frame.height);
                        float core = 0f, surround = 0f;
                        int coreCount = 0, surroundCount = 0;
                        for (int y = -outside; y <= outside; y++)
                            for (int x = -outside; x <= outside; x++)
                            {
                                float radius = Mathf.Sqrt(x * x + y * y) / frame.height;
                                Color32 c = pixels[(cy + y) * frame.width + cx + x];
                                float light = (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f;
                                if (radius < .0035f) { core += light; coreCount++; }
                                if (radius > .038f && radius < .063f) { surround += light; surroundCount++; }
                            }
                        return (core / coreCount, surround / surroundCount);
                    }
                    finally { Object.Destroy(frame); }
                }
                var sober = Photo("sober");
                var debug = Object.FindAnyObjectByType<MinigameDebugWindow>();
                Assert.That(debug.Open() && debug.TryTriggerHangover(), Is.True);
                float core = 0f, surround = 0f;
                for (int i = 0; i < 12; i++)
                {
                    for (int tick = 0; tick < 3; tick++) yield return null;
                    yield return end;
                    var sample = Photo($"hold-{i:D2}");
                    core = Mathf.Max(core, sample.core);
                    surround += sample.surround;
                }
                Assert.That(Rendering.IntoxicationRenderState.HangoverFor(camera).x, Is.GreaterThan(.9f));
                var feature = System.Array.Find(Resources.FindObjectsOfTypeAll<Rendering.SceneCompositeRendererFeature>(),
                    item => item.isActive && item.DebugHangoverOptics != null);
                Assert.That(feature, Is.Not.Null);
                var history = feature.DebugHangoverOptics;
                var sampleTrail = new Texture2D(history.width, history.height, TextureFormat.RGBA32, false, true);
                float strongest = 0f, settledPeak = 0f;
                try
                {
                    void ReadTrail()
                    {
                        var active = RenderTexture.active;
                        try
                        {
                            RenderTexture.active = feature.DebugHangoverOptics;
                            sampleTrail.ReadPixels(new Rect(0, 0, history.width, history.height), 0, 0);
                        }
                        finally { RenderTexture.active = active; }
                    }
                    ReadTrail();
                    bool flipped = sampleTrail.GetPixelBilinear(point.x, 1f - point.y).r >
                        sampleTrail.GetPixelBilinear(point.x, point.y).r;
                    var previousPoint = point;
                    for (int i = 1; i <= 16; i++)
                    {
                        Aim(i / 16f);
                        yield return null;
                        yield return end;
                        Photo($"turn-{i:D2}");
                        var here = camera.WorldToViewportPoint(bulb);
                        var midway = Vector3.Lerp(previousPoint, here, .5f);
                        if (midway.x > .05f && here.x > .03f)
                        {
                            ReadTrail();
                            float y = flipped ? 1f - midway.y : midway.y;
                            strongest = Mathf.Max(strongest, sampleTrail.GetPixelBilinear(midway.x, y).g);
                        }
                        previousPoint = here;
                    }
                    for (int i = 0; i < 15; i++)
                    {
                        yield return null;
                        yield return end;
                        Photo($"fade-{i:D2}");
                        if (i != 11) continue;
                        ReadTrail();
                        foreach (Color32 c in sampleTrail.GetPixels32()) settledPeak = Mathf.Max(settledPeak, c.g / 255f);
                    }
                }
                finally { Object.Destroy(sampleTrail); }
                // Reframe from the same feet for the original over-the-shoulder
                // view. Both white paint and the coat occupy the foreground.
                Vector2 footXZ = new Vector2(foot.x, foot.z);
                Vector2 crossing = default;
                float distance = float.MaxValue;
                var surfaces = CityStreetSurfacePlanner.Create(city.Layout);
                foreach (Rect rect in surfaces.CrosswalkWalkableRectangles)
                {
                    float d = (rect.center - footXZ).sqrMagnitude;
                    if (d >= distance) continue;
                    distance = d;
                    crossing = rect.center;
                }
                Assert.That(distance, Is.LessThan(24f * 24f));
                Vector3 stripeDirection = new Vector3(crossing.x - foot.x, 0f, crossing.y - foot.z).normalized;
                city.Player.Motor.transform.rotation = Quaternion.LookRotation(stripeDirection);
                Vector3 shoulder = foot + Vector3.up * 1.65f - stripeDirection * 2.45f
                    + Vector3.Cross(Vector3.up, stripeDirection) * .65f;
                follow.SetFixedPose(shoulder, Quaternion.LookRotation(stripeDirection) * Quaternion.Euler(4f, 0, 0), 58f);
                for (int i = 0; i < 84; i++) yield return null;
                yield return end;
                Photo("crossing");
                var rig = (Player3DCharacterPresentation)city.Player.Visual;
                Vector3 coat = camera.WorldToViewportPoint(rig.Registry.Anchors.Chest.position);
                Vector3 stripePoint = default;
                float stripeDistance = float.MaxValue;
                foreach (var stripe in surfaces.CrosswalkMarkingGeometry)
                {
                    float d = (new Vector2(stripe.Center.x, stripe.Center.z) - crossing).sqrMagnitude;
                    if (d >= stripeDistance) continue;
                    stripeDistance = d;
                    stripePoint = stripe.Center;
                }
                Assert.That(stripeDistance, Is.LessThan(9f));
                Vector3 paint = camera.WorldToViewportPoint(stripePoint);
                Assert.That(coat.x, Is.InRange(.03f, .97f));
                Assert.That(coat.y, Is.InRange(.03f, .97f));
                Assert.That(paint.x, Is.InRange(.03f, .97f));
                Assert.That(paint.y, Is.InRange(.03f, .97f));
                RenderTexture mask = feature.DebugHangoverOptics;
                RenderTexture last = RenderTexture.active;
                var patch = new Texture2D(9, 9, TextureFormat.RGBA32, false, true);
                try
                {
                    RenderTexture.active = mask;
                    void AssertClear(Vector3 viewport, string surface)
                    {
                        int x = Mathf.RoundToInt(viewport.x * mask.width);
                        int y = Mathf.RoundToInt(viewport.y * mask.height);
                        patch.ReadPixels(new Rect(x - 4, y - 4, 9, 9), 0, 0);
                        foreach (Color32 c in patch.GetPixels32())
                            Assert.That(Mathf.Max(c.r, c.g), Is.LessThan(4), surface);
                    }
                    AssertClear(coat, "The coat contributes no light or retained silhouette.");
                    AssertClear(paint, "Crosswalk paint stays out of the retinal exposure.");
                }
                finally { RenderTexture.active = last; Object.Destroy(patch); }
                Debug.Log($"07:51 crossing core {sober.core:F3} to {core:F3}, surround {sober.surround:F3} to {surround / 12:F3}, moving trail {strongest:F3}, settled peak {settledPeak:F3}");
                Assert.That(GameSessionState.GameMinuteOfDay, Is.EqualTo(morning));
                Assert.That(core, Is.GreaterThan(.78f), "The glass itself burns white.");
                Assert.That(surround / 12 - sober.surround, Is.LessThan(.055f), "No broad glow over the facade.");
                Assert.That(strongest, Is.GreaterThan(.09f), "Glass leaves a connected sweep in the morning street.");
                Assert.That(settledPeak, Is.LessThan(.02f), "The entire trail clears within four tenths of a second.");
            }
            finally
            {
                if (follow) follow.ClearFixedPose();
                Time.captureDeltaTime = oldStep;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = oldLens;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }

        [UnityTest, Explicit("Review a continuous HUD-free walk from F9 hangover through the first swallowed portion.")]
        public IEnumerator HangoverStreetPerformanceThroughRelief()
        {
            const string folder = "Captures/HangoverWalk";
            float oldStep = Time.captureDeltaTime;
            bool oldLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            bool wasFocused = GameCursor.ApplicationFocused;
            bool wasMovementFocused = GameInput.MovementFocused;
            var devices = new InputTestFixture();
            Keyboard keyboard = null;
            Camera camera = null;
            RenderTexture target = null, oldTarget = null;
            Texture2D image = null;
            GameSessionState.BeginNewGame();
            try
            {
                devices.Setup();
                GameSessionState.SetCitySeed(7311);
                GameSessionState.TryStartGameTimeAt(657);
                GameSessionState.TrySetDebugWeather(WeatherKind.LightRain);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitFor(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized, "City");
                var rig = (Player3DCharacterPresentation)city.Player.Visual;
                var bones = rig.Registry.Anchors;
                var bottle = city.Player.GameObject.GetComponent<PlayerVodkaBottleController>();
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.VodkaBottle), Is.True);
                var debug = Object.FindAnyObjectByType<MinigameDebugWindow>();
                camera = Camera.main;
                oldTarget = camera.targetTexture;
                target = RenderTexture.GetTemporary(640, 360, 24);
                image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                Directory.CreateDirectory(folder);
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                GameCursor.SetApplicationFocused(true);
                GameInput.HandleApplicationFocus(true);
                keyboard = InputSystem.AddDevice<Keyboard>();
                Time.captureDeltaTime = 1f / 20f;
                Assert.That(debug.Open() && debug.TryTriggerHangover(), Is.True);
                Vector3 start = city.Player.GameObject.transform.position;
                float standingHead = bones.Head.position.y - bones.Pelvis.position.y;
                var probe = rig.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
                bool braced = false, folded = false, heldAfterOpening = false, sipped = false;
                int frame = 0;
                void Record()
                {
                    var previous = RenderTexture.active;
                    try
                    {
                        camera.Render();
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                        image.Apply(false, false);
                        File.WriteAllBytes(Path.Combine(folder, $"walk-{frame:D3}.jpg"), image.EncodeToJPG(78));
                    }
                    finally { RenderTexture.active = previous; }

                    var state = GameSessionState.Hangover;
                    braced |= state.MigraineBrace > .70f && state.MigraineAmount < .05f;
                    if (state.MigraineFold > .96f && state.MigraineAmount > .95f)
                    {
                        Assert.That(bones.Head.position.y - bones.Pelvis.position.y, Is.LessThan(standingHead - .075f));
                        Assert.That(rig.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.Grimace));
                        Assert.That(Vector3.Distance(bones.LeftGrip.position, bones.Head.position), Is.LessThan(.22f));
                        folded = true;
                    }
                    if (folded && state.MigraineAmount < .02f && state.TempleHold > .9f)
                    {
                        Assert.That(Vector3.Distance(bones.LeftGrip.position, bones.Head.position), Is.LessThan(.23f));
                        heldAfterOpening = true;
                    }
                }
                for (; frame < 500 && GameSessionState.Hangover.Present; frame++)
                {
                    if (frame == 10) InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
                    if (frame == 38)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        camera.GetComponent<PlayerCameraFollow>().RotateYaw(120f);
                    }
                    if (frame == 162)
                        Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                    if (!sipped && frame > 162 && bottle.Phase == PlayerVodkaBottleController.BottlePhase.Carrying)
                        sipped = bottle.TrySip();
                    probe.Schedule(Record);
                    yield return null;
                    if (probe.Failure != null) throw probe.Failure;
                }
                Assert.That(Vector3.Distance(start, city.Player.GameObject.transform.position), Is.GreaterThan(.25f));
                Assert.That(braced && folded && heldAfterOpening && sipped, Is.True,
                    $"Brace {braced}, fold {folded}, delayed hand {heldAfterOpening}, sip {sipped}");
                Assert.That(GameSessionState.Hangover.Present, Is.False);
            }
            finally
            {
                if (camera != null) camera.targetTexture = oldTarget;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (image != null) Object.Destroy(image);
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                devices.TearDown();
                Time.captureDeltaTime = oldStep;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = oldLens;
                GameInput.HandleApplicationFocus(wasMovementFocused);
                GameCursor.SetApplicationFocused(wasFocused);
                GameSessionState.BeginNewGame();
            }
        }

        [Test]
        public void HangoverChargesOnlyTempleContactsUntilSwallow()
        {
            GameSessionState.BeginNewGame();
            try
            {
                GameSessionState.EnterMothersHouse();
                Assert.That(GameSessionState.Quests, Is.Empty);
                GameSessionState.StartHangover();
                var journal = new JournalMenuModel();
                journal.Open(GameSessionState.Quests);
                Assert.That(journal.Count, Is.EqualTo(1));
                Assert.That(journal.SelectedEntry.Id, Is.EqualTo(QuestId.EaseHangover));
                Assert.That(GameSessionState.HasUnreadQuests, Is.True);
                void Step(int frames, bool canMove = true)
                {
                    for (int i = 0; i < frames; ++i)
                        GameSessionState.AdvanceHangover(.05f, false, canMove);
                }

                Step(400, false);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(100f));
                Step(160);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(95f));
                var checkpoint = GameSessionState.CaptureCheckpoint();
                var next = new MeleeCombatant();
                GameSessionState.BindStreetVitals(next);
                Assert.That(next.Health, Is.EqualTo(95f));
                Step(300);
                Assert.That(next.Health, Is.EqualTo(90f));
                GameSessionState.RestoreCheckpoint(checkpoint);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(95f));
                Step(300);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(90f));

                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.BeerCan), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.BeerCan, true), Is.True);
                int can = GameSessionState.DrinkContainerId(InventoryItemId.BeerCan);
                Assert.That(GameSessionState.TryDrinkContainerSip(InventoryItemId.BeerCan, can,
                    GameSessionState.DrinkRemainingMl(InventoryItemId.BeerCan), out _), Is.True);
                Step(800);
                Assert.That(GameSessionState.IsHungover, Is.False);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(90f));
                GameSessionState.StartHangover();
                Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                Step(8000);
                Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(1f));
                Assert.That(GameSessionState.StreetVitals.IsDefeated, Is.False);
            }
            finally { GameSessionState.BeginNewGame(); }
        }

        private sealed class FlatBlackoutMap : ICityMapTeleportGround
        {
            public GameAreaId Area => GameAreaId.City;
            public bool TryResolveStandingPosition(Vector2 point, out Vector3 standing)
            {
                standing = new Vector3(point.x, PlayerFactory.GroundedRootOffset, point.y);
                return true;
            }
            public bool TryClampArrival(Vector3 arrival, out Vector3 destination) =>
                TryResolveStandingPosition(new Vector2(arrival.x, arrival.z), out destination);
        }

        [UnityTest]
        public IEnumerator BlackoutCityAcceptsItsRidgeButRejectsOtherSceneFloors()
        {
            var city = SceneManager.CreateScene(SceneIds.City);
            var ridge = SceneManager.CreateScene(SceneIds.CityRidge);
            var floor = new GameObject("Blackout support");
            var origin = new Vector3(2000f, 0f, 2000f);
            floor.transform.position = origin + Vector3.down * .5f;
            floor.AddComponent<BoxCollider>().size = new Vector3(180f, 1f, 180f);
            var map = new FlatBlackoutMap();
            bool CanLand() => BlackoutStreetGround.TryChoose(map, new System.Random(7311),
                origin, origin, out _, scene: city);
            try
            {
                Physics.SyncTransforms();
                Assert.That(CanLand(), Is.False, "Another scene overlaps the same coordinates.");
                SceneManager.MoveGameObjectToScene(floor, ridge);
                Assert.That(CanLand(), Is.True, "The additive ridge belongs to City.");
                SceneManager.MoveGameObjectToScene(floor, city);
                Assert.That(CanLand(), Is.True);
            }
            finally
            {
                Object.Destroy(floor);
                SceneManager.UnloadSceneAsync(ridge);
                SceneManager.UnloadSceneAsync(city);
            }
            yield return null;
        }

        [Test]
        public void LastSipDiscardsAtVeryDrunk()
        {
            try
            {
                foreach (var item in new[] { InventoryItemId.VodkaBottle, InventoryItemId.BeerCan, InventoryItemId.WineBottle })
                {
                    int dose = 0;
                    foreach (int target in new[] { 0, 80, 81, 100, 120 })
                    {
                        GameSessionState.BeginNewGame();
                        Assert.That(GameSessionState.TryAddInventoryItem(item), Is.True);
                        Assert.That(GameSessionState.TrySetInventoryItemEquipped(item, true), Is.True);
                        int id = GameSessionState.DrinkContainerId(item);
                        int sips = DrinkContainerCatalog.Get(item).SipCount;
                        for (int i = 1; i < sips; i++)
                            Assert.That(GameSessionState.TryDrinkContainerSip(item, id, GameSessionState.DrinkRemainingMl(item), out _), Is.True);
                        GameSessionState.UpdateDrinkingProgress(target - dose, DrinkId.None, 0);
                        Assert.That(GameSessionState.TryDrinkContainerSip(item, id, GameSessionState.DrinkRemainingMl(item), out var last), Is.True);
                        Assert.That(last.Emptied, Is.True);
                        dose = last.AlcoholDose;
                        Assert.That(last.StoredEmpty, Is.EqualTo(target <= 80), $"{item} at {target}");
                        Assert.That(GameSessionState.BlackoutPending, Is.EqualTo(target == 120));
                    }
                }
            }
            finally { GameSessionState.BeginNewGame(); }
        }

        [UnityTest, Explicit("Measure the actual world and physics rates through three cuts and the street rise.")]
        public IEnumerator BlackoutTempoThroughWake()
        {
            float previousStep = Time.captureDeltaTime;
            var devices = new InputTestFixture();
            bool savedLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            bool wasFocused = GameCursor.ApplicationFocused;
            bool wasMovementFocused = GameInput.MovementFocused;
            Keyboard keyboard = null;
            GameSessionState.BeginNewGame();
            try
            {
                devices.Setup();
                Assert.That(GameSessionState.Quests, Is.Empty);
                Assert.That(GameSessionState.HasUnreadQuests, Is.False);
                GameSessionState.SetCitySeed(7311);
                GameSessionState.EnterBar(CityBar.DefaultHomeBarId);
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                bar.ArrivalPresentation?.Skip();
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.VodkaBottle), Is.True);
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.ChestFlashlight), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.ChestFlashlight, true), Is.True);
                int bottleId = GameSessionState.VodkaBottleId;
                int bottleMl = GameSessionState.VodkaBottleRemainingMl;
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.VodkaBottle), Is.True);
                GameCursor.SetApplicationFocused(true);
                GameInput.HandleApplicationFocus(true);
                var carried = bar.Player.GameObject.GetComponent<PlayerVodkaBottleController>();
                carried.ResumeCarryingOnArrival();
                for (int i = 0; i < 120 && carried.Phase != PlayerVodkaBottleController.BottlePhase.Carrying; i++)
                    yield return null;
                Assert.That(carried.Phase, Is.EqualTo(PlayerVodkaBottleController.BottlePhase.Carrying));
                var thresholdBottle = carried.Bottle;
                GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
                GameTimeScaleRuntime.SetIntoxicationLevel(100);
                Assert.That(Time.timeScale, Is.EqualTo(.88f).Within(.0001f));
                float basePhysicsStep = Time.fixedDeltaTime / Time.timeScale;
                var mixer = GameAudioMixer.Mixer;
                Assert.That(mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float dryCutoff), Is.True);
                Time.captureDeltaTime = .08f;
                Assert.That(carried.TrySip(), Is.True);
                for (int i = 0; i < 180 && !GameSessionState.BlackoutPending; i++) yield return null;
                Assert.That(GameSessionState.BlackoutPending, Is.True);
                yield return null; // hand contact and transfer of the very same prop happen in LateUpdate
                var drop = thresholdBottle.GetComponent<ThrownVodkaBottle>();
                Assert.That(drop, Is.Not.Null);
                Assert.That(carried.ThrownBottles, Is.Zero);
                Assert.That(carried.OccupiesHand, Is.False);
                Assert.That(thresholdBottle.Remaining, Is.InRange(.90f, .95f));
                Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.VodkaBottle), Is.EqualTo(1));
                keyboard = InputSystem.AddDevice<Keyboard>();
                var drinkHud = Object.FindAnyObjectByType<IntoxicationHudView>();
                Assert.That(drinkHud.ShouldRender, Is.False);
                var prompts = Object.FindAnyObjectByType<InteractionPromptView>();
                Assert.That(prompts.GetBottomPromptKeyAt(Time.unscaledTime), Is.Empty);
                int lookBeforeWake = GameSessionState.HeroCorruptionLevel;
                int doseBeforeWake = GameSessionState.HeroCorruptionDose;
                Assert.That(lookBeforeWake, Is.LessThan(HeroCorruptionRules.LastLevel - 1));
                float last = Time.timeScale;
                int cuts = 0;
                int groundedStarts = 0;
                Transform streetRoot = null;
                Vector3 landing = default;
                float previousTurn = 0f;
                bool inverted = false;
                float seatedAge = 0f;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                bool pausedOnce = false;
                bool recovered = false;
                bool requestedStand = false, inspected = false, tossed = false;
                int visibleFalls = 0;
                Vector3 inspectEye = default;
                const string seatedFrames = "Captures/BlackoutSeatedWake";
                bool peakSeen = false;
                int dreamShots = 0;
                Transform dreamChest = null;
                float lowChest = float.PositiveInfinity, highChest = float.NegativeInfinity;
                const string frames = "Captures/BlackoutPoppyField";
                bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
                if (graphics) Directory.CreateDirectory(frames);
                IntoxicationStatusController hangover = null;
                var rig = bar.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
                bool gameView = graphics && !Application.isBatchMode;
#if UNITY_EDITOR
                if (gameView)
                {
                    var type = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
                    var view = UnityEditor.EditorWindow.GetWindow(type);
                    view.Show();
                    view.Focus();
                }
#endif
                bool sawTitle = false, sawDust = false;
                for (int frame = 0; frame < 2850 && GameSessionState.BlackoutPending; ++frame)
                {
                    yield return null;
                    if (GameTimeScaleRuntime.IsPaused) continue;
                    float rate = Time.timeScale;
                    if (frame > 10 && AlcoholBlackout.EyesOpenForWalking)
                    {
                        Assert.That(mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float walkingCutoff), Is.True);
                        Assert.That(walkingCutoff, Is.LessThan(dryCutoff * .5f));
                    }
                    Assert.That(rate, Is.InRange(.7499f, 1.0001f));
                    Assert.That(Time.fixedDeltaTime, Is.EqualTo(basePhysicsStep * rate).Within(.00001f));
                    int now = AlcoholBlackout.CompletedCuts;
                    float turn = AlcoholBlackout.HalfTurnFor(Camera.main);
                    if (now == 1 || now == 2)
                    {
                        Assert.That(turn, Is.InRange(previousTurn - .00001f, previousTurn + .025f));
                        previousTurn = turn;
                        if (!inverted && turn >= .9999f && AlcoholBlackout.EyesOpenForWalking)
                        {
                            inverted = true;
                            if (graphics) SaveBlackoutFrame(frames, "inverted.png");
                            GraphicsEffectsSettings.IntoxicationLensFxEnabled = false;
                            Assert.That(AlcoholBlackout.HalfTurnFor(Camera.main), Is.Zero);
                            GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                        }
                    }
                    else Assert.That(turn, Is.Zero);
                    if (cuts < 3)
                    {
                        Assert.That(rate, Is.LessThanOrEqualTo(last + .0001f), "A jump in the calendar sped up the world.");
                        Assert.That(last - rate, Is.LessThan(.005f), "Tempo stepped down in a single frame.");
                    }
                    else
                    {
                        Assert.That(rate, Is.GreaterThanOrEqualTo(last - .0002f));
                        if (rate > .83f && rate < .94f) recovered = true;
                    }
                    if (!peakSeen && now == 2 && turn >= .999f)
                    {
                        Assert.That(AlcoholBlackout.CitySkyFor(Camera.main), Is.Zero);
                        if (graphics) SaveBlackoutFrame(frames, "bar-peak.png");
                        peakSeen = true;
                    }
                    if (dreamChest && AlcoholBlackout.FieldSeconds >= 9f && AlcoholBlackout.FieldSeconds < 12f)
                    {
                        lowChest = Mathf.Min(lowChest, dreamChest.position.y);
                        highChest = Mathf.Max(highChest, dreamChest.position.y);
                    }
                    if (dreamShots < 3 && AlcoholBlackout.FieldSeconds >= (dreamShots == 0 ? 5.8f : dreamShots == 1 ? 13f : 22f))
                    {
                        Assert.That(Camera.main, Is.SameAs(AlcoholBlackout.FieldCamera));
                        Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(lookBeforeWake));
                        Assert.That(Camera.main.backgroundColor, Is.EqualTo(Color.black));
                        Assert.That(Camera.main.cullingMask, Is.EqualTo(1 << 27));
                        Assert.That(GameSessionState.EquippedDrinkItem, Is.EqualTo(InventoryItemId.None));
                        var set = Camera.main.transform.parent;
                        var sleeper = set.GetComponentInChildren<Player3DAssetRegistry>();
                        dreamChest = sleeper.Anchors.Chest;
                        if (dreamShots == 1)
                        {
                            TestContext.WriteLine($"Sternum travel {(highChest - lowChest) * 1000f:F1} mm");
                            Assert.That(highChest - lowChest, Is.InRange(.019f, .065f));
                        }
                        CheckRestingArm(sleeper, true, set.position.y);
                        CheckRestingArm(sleeper, false, set.position.y);
                        if (graphics)
                        {
                            var lit = SaveBlackoutFrame(frames, $"field-{dreamShots}.png", dreamShots == 1);
                            if (dreamShots == 1)
                            {
                                var profile = set.GetComponent<UnityEngine.Rendering.Volume>().sharedProfile;
                                Assert.That(profile.TryGet(out UnityEngine.Rendering.Universal.Bloom bloom), Is.True);
                                float intensity = bloom.intensity.value;
                                bloom.intensity.value = 0f;
                                var unlit = SaveBlackoutFrame(frames, "field-without-bloom.png", true);
                                bloom.intensity.value = intensity;
                                int brightened = 0;
                                for (int i = 0; i < lit.Length; i++)
                                    if (lit[i].r > unlit[i].r + 4) brightened++;
                                Assert.That(brightened, Is.GreaterThan(lit.Length / 150), "Field bloom must visibly spread the highlights.");
                            }
                        }
                        dreamShots++;
                    }
                    if (now < 3 && visibleFalls == now && AlcoholBlackout.EyesOpenForWalking &&
                        AlcoholBlackout.EyeClosure == 0f && rig && rig.RagdollPoseActive &&
                        rig.Registry.Anchors.Pelvis.position.y < (now == 0 ? bar.Player.Motor.transform : streetRoot).position.y + .56f)
                    {
                        visibleFalls++;
                        if (graphics) SaveBlackoutFrame(frames, $"fall-{now}.png");
                    }
                    if (now > cuts)
                    {
                        cuts = now;
                        Assert.That(rate, Is.EqualTo(Mathf.Lerp(.88f, .75f, cuts / 3f)).Within(.0002f));
                        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(bar.gameObject.scene));
                        hangover = bar.IntoxicationStatus;
                        streetRoot = bar.Player.Motor.transform;
                        landing = streetRoot.position;
                        if (cuts == 3)
                        {
                            GameCursor.SetApplicationFocused(true);
                            keyboard.MakeCurrent();
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E, Key.W));
                        }
                    }
                    var rise = hangover != null ? hangover.Rise : null;
                    if (cuts > groundedStarts && AlcoholBlackout.FieldCamera == null && AlcoholBlackout.EyeClosure < .05f)
                    {
                        Assert.That(rise, Is.Not.Null, "No blackout cut may reveal a standing hero.");
                        Assert.That(AlcoholBlackout.EyesOpenForWalking, Is.False);
                        Assert.That(GameSessionState.IsHungover, Is.EqualTo(cuts == 3));
                        if (cuts == 2)
                        {
                            Assert.That(rise.Stage, Is.EqualTo(PlayerRiseStage.Crawling));
                            Assert.That(rise.CrawlPhase, Is.Positive);
                            Assert.That(turn, Is.InRange(.25f, .4f));
                            Assert.That(Vector3.Distance(landing, streetRoot.position), Is.GreaterThan(.05f));
                            var anchors = rig.Registry.Anchors;
                            Vector3 torso = Vector3.Lerp(anchors.Pelvis.position, anchors.Chest.position, .55f);
                            Vector3 centre = Camera.main.WorldToViewportPoint(torso);
                            Assert.That(centre.z, Is.Positive);
                            Assert.That(centre.x, Is.InRange(.35f, .65f));
                            Assert.That(centre.y, Is.InRange(.35f, .65f));
                        }
                        else
                        {
                            Assert.That(rise.Route, Is.EqualTo(PlayerRiseRoute.Seated));
                            Assert.That(rise.Output.ClipTime, Is.EqualTo(PlayerRiseRules.DownKey));
                        }
                        if (cuts == 3)
                        {
                            Assert.That(Rendering.IntoxicationRenderState.HangoverFor(Camera.main).x, Is.EqualTo(1f));
                            Assert.That(GameSessionState.Hangover.Age, Is.Positive);
                        }
                        if (graphics) SaveBlackoutFrame(frames, $"street-{cuts}.png");
                        groundedStarts++;
                    }
                    if (cuts == 3 && rise != null && rise.Stage == PlayerRiseStage.Seated && !tossed)
                    {
                        var flower = rig.WakePoppy;
                        Assert.That(flower, Is.Not.Null);
                        Assert.That(rise.WaitingForStand, Is.False);
                        Assert.That(rise.Output.HeadHold, Is.Zero);
                        if (!inspected && rise.StageElapsed > 1.35f)
                        {
                            rig.ReapplyLatePresentationPose();
                            inspectEye = Camera.main.transform.position;
                            if (graphics)
                            {
                                Directory.CreateDirectory(seatedFrames);
                                SaveBlackoutFrame(seatedFrames, "poppy-inspect.png");
                            }
                            var pinchHand = rig.Registry.GetComponent<NpcHandPose>();
                            Assert.That(flower.Released, Is.False);
                            Assert.That(pinchHand.RightGripWeight, Is.GreaterThan(.9f));
                            CheckPoppyPads(flower, pinchHand);
                            Assert.That(rig.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.Grimace));
                            Vector3 bloom = Camera.main.WorldToViewportPoint(flower.Bloom);
                            Assert.That(bloom.z, Is.Positive);
                            Assert.That(bloom.x, Is.InRange(.06f, .94f));
                            Assert.That(bloom.y, Is.InRange(.06f, .94f));
                            inspected = true;
                        }
                        if (rise.StageElapsed > BlackoutWakePoppy.Release + .23f)
                        {
                            rig.ReapplyLatePresentationPose();
                            if (graphics) SaveBlackoutFrame(seatedFrames, "poppy-throw.png");
                            Assert.That(flower.Released, Is.True);
                            Assert.That(Vector3.Distance(flower.Pinch, rig.Registry.Anchors.RightGrip.position), Is.GreaterThan(.13f));
                            Assert.That(Vector3.Distance(inspectEye, Camera.main.transform.position), Is.GreaterThan(.07f));
                            tossed = true;
                        }
                    }
                    if (cuts == 3 && !sawTitle && AlcoholBlackout.WakeTitleAge > .4f)
                    {
                        Assert.That(tossed && rise.Output.HeadHold > .85f, Is.True);
                        Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                        Assert.That(hangover.GetComponent<InteractionPromptView>().GetBottomPromptKeyAt(Time.unscaledTime), Is.Empty);
                        if (gameView) yield return CaptureHangoverUi(seatedFrames, "goal.png");
                        sawTitle = true;
                    }
                    if (sawTitle && !sawDust && AlcoholBlackout.WakeTitleAge > 3.56f)
                    {
                        if (gameView) yield return CaptureHangoverUi(seatedFrames, "dust.png");
                        sawDust = true;
                    }
                    if (cuts == 3 && rise != null && rise.Stage == PlayerRiseStage.Seated &&
                        rise.StageElapsed > 11.5f && !requestedStand)
                    {
                        Assert.That(sawTitle && sawDust, Is.True);
                        Assert.That(GameSessionState.StreetVitals.Health, Is.EqualTo(100f), "No damage during the wake shot.");
                        seatedAge = GameSessionState.Hangover.Age;
                        Assert.That(seatedAge, Is.GreaterThan(4f));
                        Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                        Assert.That(Rendering.IntoxicationRenderState.HangoverFor(Camera.main).x, Is.EqualTo(1f));
                        Assert.That(rise.Output.HeadHold, Is.EqualTo(1f), "Holding E before waking cannot stand him up.");
                        // The coroutine resumes after Update sampled the base clip.
                        // Measure the same final IK pass that the player actually sees.
                        rig.ReapplyLatePresentationPose();
                        Assert.That(rig.CorruptionAppearance.AppliedLevel, Is.EqualTo(lookBeforeWake + 1));
                        Assert.That(GameSessionState.EquippedDrinkItem, Is.EqualTo(InventoryItemId.None));
                        Assert.That(GameSessionState.IsInventoryItemEquipped(InventoryItemId.ChestFlashlight), Is.False);
                        var bones = rig.Registry.Anchors;
                        var standPrompt = hangover.GetComponent<InteractionPromptView>();
                        Assert.That(standPrompt.GetBottomPromptKeyAt(Time.unscaledTime), Is.EqualTo(HomeBedInteraction.StandPromptKey));
                        Assert.That(standPrompt.GetRevealedTextAt(Time.unscaledTime), Is.EqualTo(LocalizationService.Get(HomeBedInteraction.StandPromptKey)));
                        var camera = Camera.main;
                        Vector3 framed = camera.WorldToViewportPoint(bones.Mouth.position);
                        Assert.That(framed.z, Is.InRange(.24f, 1.45f));
                        Assert.That(framed.x, Is.InRange(.33f, .67f));
                        Assert.That(framed.y, Is.InRange(.27f, .73f));
                        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        {
                            SaveBlackoutFrame(seatedFrames, "waiting-for-e.png");
                        }
                        Assert.That(Vector3.Distance(bones.LeftGrip.position, bones.Head.position), Is.LessThan(.28f));
                        Assert.That(Vector3.Distance(bones.RightGrip.position, bones.Head.position), Is.LessThan(.28f));
                        Player3DJointSurfaceTests.AssertSleeveElbows(rig.Registry);
                        var hands = rig.Registry.GetComponent<NpcHandPose>();
                        foreach (bool right in new[] { false, true })
                        {
                            Assert.That(rig.Registry.TryGetPart(right ? Player3DAnatomicalPart.RightForearm : Player3DAnatomicalPart.LeftForearm, out var forearm), Is.True);
                            Assert.That(rig.Registry.TryGetPart(right ? Player3DAnatomicalPart.RightHand : Player3DAnatomicalPart.LeftHand, out var wrist), Is.True);
                            Assert.That(forearm.Bone.position.y, Is.LessThan(wrist.Bone.position.y - .06f), "Elbow must hang below the palm.");
                            Vector3 fingers = hands.AnatomicalFingerDirection(!right);
                            Assert.That(fingers.y, Is.GreaterThan(.4f), "Fingers must run up the temple.");
                            Assert.That(Vector3.Angle(fingers, wrist.Bone.position - forearm.Bone.position), Is.LessThan(46f));
                            Assert.That(Vector3.Dot(hands.AnatomicalPalmNormal(!right),
                                (bones.Head.position - wrist.Bone.position).normalized), Is.Positive, "Palm faces the head.");
                        }
                        Assert.That(mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float seatedCutoff), Is.True);
                        Assert.That(seatedCutoff, Is.LessThan(dryCutoff * .5f));
                        devices.Release(keyboard.eKey, queueEventOnly: true);
                        yield return null;
                        Assert.That(keyboard.eKey.isPressed, Is.False);
                        devices.Press(keyboard.eKey, queueEventOnly: true);
                        yield return null;
                        devices.Release(keyboard.eKey, queueEventOnly: true);
                        Assert.That(rise.WaitingForStand, Is.False,
                            $"Tap must dismiss the prompt immediately (key {keyboard.eKey.isPressed}, focused {GameCursor.ApplicationFocused}).");
                        Assert.That(standPrompt.GetBottomPromptKeyAt(Time.unscaledTime), Is.Empty);
                        requestedStand = true;
                    }
                    if (!pausedOnce && now == 1 && AlcoholBlackout.EyesOpenForWalking)
                    {
                        using (GameTimeScaleRuntime.AcquirePause())
                        {
                            float held = AlcoholBlackout.WorldTempoCeiling;
                            yield return null;
                            Assert.That(Time.timeScale, Is.Zero);
                            Assert.That(GameTimeScaleRuntime.CalendarDeltaTime, Is.Zero);
                            Assert.That(AlcoholBlackout.WorldTempoCeiling, Is.EqualTo(held));
                        }
                        pausedOnce = true;
                    }
                    last = rate;
                }
                Assert.That(GameSessionState.BlackoutPending, Is.False);
                Assert.That(cuts, Is.EqualTo(3));
                Assert.That(groundedStarts, Is.EqualTo(3));
                Assert.That(visibleFalls, Is.EqualTo(3), "Every walk must end on the ground before the shutter.");
                Assert.That(inspected && tossed, Is.True);
                Assert.That(rig.WakePoppy, Is.Null);
                Assert.That(AlcoholBlackout.WakeTitleAge, Is.Negative);
                Assert.That(inverted, Is.True);
                Assert.That(GameSessionState.Hangover.Age, Is.GreaterThan(seatedAge), "Standing must not restart the heartbeat.");
                Assert.That(peakSeen && dreamShots == 3, Is.True);
                Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(lookBeforeWake + 1));
                Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(doseBeforeWake));
                Assert.That(AlcoholBlackout.FieldCamera, Is.Null);
                Assert.That(pausedOnce && recovered && requestedStand, Is.True);
                yield return null;
                float ordinary = IntoxicationPerceptionRules.Evaluate(GameTimeScaleRuntime.SmoothedPresentationLevel).WorldTimeScale;
                Assert.That(Time.timeScale, Is.EqualTo(ordinary).Within(.0001f));
                Assert.That(GameAudioMixer.EarCutoff.TryGetDry(out float restoredCutoff), Is.True);
                Assert.That(restoredCutoff, Is.EqualTo(dryCutoff).Within(1f));
                var hand = rig.GetComponentInParent<PlayerVodkaBottleController>();
                Assert.That(hand, Is.Not.Null);
                for (int i = 0; i < 12; i++) yield return null;
                Assert.That(hand.OccupiesHand, Is.False, "Releasing blackout ownership must leave the bottle stowed.");
                Assert.That(GameSessionState.HasInventoryItem(InventoryItemId.ChestFlashlight), Is.True);
                Assert.That(GameSessionState.VodkaBottleId, Is.Zero);
                Assert.That(GameSessionState.VodkaBottlePreviewRemainingMl, Is.EqualTo(bottleMl));
                Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                Assert.That(GameSessionState.Hangover.NeedsDrink, Is.True);
                const string street = "Captures/HangoverStreet";
                var hud = Object.FindAnyObjectByType<IntoxicationHudView>();
                GameSessionState.RelieveIntoxication(GameSessionState.IntoxicationLevel, "hangover_status_check");
                Assert.That(hud.ShouldRender && GameSessionState.IsHungover, Is.True);
                Assert.That(hud.HealthHudOpacity, Is.Zero, "Full health stays hidden at wake.");
                Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                var poseProbe = rig.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
                if (graphics)
                {
                    Directory.CreateDirectory(street);
                    SaveBlackoutFrame(street, "standing.png");
                    if (gameView) yield return CaptureHangoverUi(street, "hud.png");
                }
                var bag = Object.FindAnyObjectByType<InventoryController>();
                Assert.That(bag.Open(), Is.True);
                if (gameView) yield return CaptureHangoverUi(street, "inventory.png");
                Assert.That(bag.Close(), Is.True);
                for (int i = 0; i < 400 && GameSessionState.Hangover.MigraineAmount < .99f; i++) yield return null;
                yield return null;
                yield return null;
                poseProbe.Schedule(() =>
                {
                    float pulse = GameSessionState.Hangover.MigraineAmount;
                    Assert.That(pulse, Is.GreaterThan(.95f), "A standing hero must experience the attack.");
                    Assert.That(bag.Health, Is.EqualTo(95f), "Only the real spasm takes five HP.");
                    Assert.That(Rendering.IntoxicationRenderState.HangoverFor(Camera.main).y, Is.EqualTo(pulse).Within(.001f));
                    var anchors = rig.Registry.Anchors;
                    Assert.That(Vector3.Distance(anchors.Head.position, anchors.LeftGrip.position), Is.LessThan(.22f));
                    if (graphics) SaveBlackoutFrame(street, "migraine.png");
                    GraphicsEffectsSettings.IntoxicationLensFxEnabled = false;
                    Assert.That(Rendering.IntoxicationRenderState.HangoverFor(Camera.main), Is.EqualTo(Vector4.zero));
                    if (graphics) SaveBlackoutFrame(street, "migraine-lens-off.png");
                    GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                });
                while (!poseProbe.Completed) yield return null;
                if (poseProbe.Failure != null) throw poseProbe.Failure;
                for (int i = 0; i < 30 && hud.HealthHudOpacity < .99f; i++) yield return null;
                Assert.That(hud.HealthHudOpacity, Is.GreaterThan(.98f));
                if (gameView)
                {
                    yield return new WaitForEndOfFrame();
                    CaptureHealthMeter(Path.Combine(street, "migraine-game-view.png"), false, .95f);
                }
                var streetMotor = hand.GetComponent<PlayerMotor>();
                yield return RunStreetBurst(streetMotor, keyboard, waitForLimit: true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 160 && GameSessionState.Hangover.Reserve < .999f; i++) yield return null;
                Assert.That(GameSessionState.Hangover.Reserve, Is.EqualTo(1f).Within(.001f));
                Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                Assert.That(GameSessionState.VodkaBottleId, Is.Not.EqualTo(bottleId), "Only the spare should remain.");
                for (int i = 0; i < 140 && hand.Phase != PlayerVodkaBottleController.BottlePhase.Carrying; i++)
                    yield return null;
                Assert.That(hand.TrySip(), Is.True);
                for (int i = 0; i < 120 && hand.Phase != PlayerVodkaBottleController.BottlePhase.Sipping; i++)
                    yield return null;
                Assert.That(hand.Phase, Is.EqualTo(PlayerVodkaBottleController.BottlePhase.Sipping));
                Assert.That(GameSessionState.Hangover.NeedsDrink, Is.True);
                poseProbe.Schedule(() =>
                {
                    if (graphics) SaveBlackoutFrame(street, "wrist-before-swallow.png");
                    var hands = rig.Registry.GetComponent<NpcHandPose>();
                    Assert.That(Vector3.Distance(hands.AnatomicalCylinderCentre(false), hand.Bottle.Grip.position),
                        Is.LessThan(.015f), "The right fingers must wrap the bottle.");
                    Assert.That(hand.MouthContactError, Is.LessThan(.025f));
                    rig.Registry.TryGetPart(Player3DAnatomicalPart.RightHand, out var wrist);
                    rig.Registry.TryGetPart(Player3DAnatomicalPart.RightForearm, out var forearm);
                    rig.Registry.TryGetPart(Player3DAnatomicalPart.LeftHand, out var left);
                    Vector3 palm = left.Bone.position + left.Bone.rotation * hands.GetAnatomicalFrame(true).PalmCentreInHand;
                    Vector3 support = Vector3.MoveTowards(wrist.Bone.position, forearm.Bone.position, .055f) - Vector3.up * .027f;
                    Assert.That(Vector3.Distance(palm, support), Is.LessThan(.025f), "Left palm beneath the drinking wrist.");
                });
                while (!poseProbe.Completed) yield return null;
                if (poseProbe.Failure != null) throw poseProbe.Failure;
                for (int i = 0; i < 60 && GameSessionState.Hangover.NeedsDrink; i++) yield return null;
                Assert.That(GameSessionState.GetQuestStatus(QuestId.EaseHangover), Is.EqualTo(QuestStatus.Completed));
                Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.LessThan(bottleMl));
                for (int i = 0; i < 10; i++) yield return null;
                if (graphics)
                {
                    poseProbe.Schedule(() => SaveBlackoutFrame(street, "after-swallow.png"));
                    while (!poseProbe.Completed) yield return null;
                    if (poseProbe.Failure != null) throw poseProbe.Failure;
                }
                Assert.That(GameSessionState.Hangover.HandWeight, Is.Zero);
                Assert.That(GameSessionState.IsHungover, Is.False);
                Assert.That(GameSessionState.Hangover.ReliefRemaining, Is.GreaterThan(0f));
                float hpAfterSip = bag.Health;
                for (int i = 0; i < 130 && GameSessionState.Hangover.Present; i++) yield return null;
                Assert.That(bag.Health, Is.EqualTo(hpAfterSip));
                Assert.That(hud.HealthHudOpacity, Is.GreaterThan(.98f), "Relief stops loss but leaves the existing wound visible.");
                yield return RunStreetBurst(streetMotor, keyboard, waitForLimit: false);
                var debug = Object.FindAnyObjectByType<MinigameDebugWindow>();
                Assert.That(debug.Open(), Is.True);
                if (gameView) yield return CaptureHangoverUi(street, "debug.png");
                int load = GameSessionState.AlcoholLoad;
                Assert.That(debug.TryTriggerHangover(), Is.True);
                Assert.That(debug.IsOpen || GameSessionState.BlackoutPending, Is.False);
                Assert.That(GameSessionState.IsHungover && GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
                Assert.That(GameSessionState.AlcoholLoad, Is.EqualTo(load));
                Assert.That(debug.Open(), Is.True);
                Assert.That(debug.TryTriggerHangover(), Is.False);
                debug.Close();
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                devices.TearDown();
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = savedLens;
                GameInput.HandleApplicationFocus(wasMovementFocused);
                GameCursor.SetApplicationFocused(wasFocused);
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }

        private static IEnumerator CaptureHangoverUi(string directory, string name)
        {
            string path = Path.GetFullPath(Path.Combine(directory, name));
            var previous = File.GetLastWriteTimeUtc(path);
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 4f;
            do { yield return null; }
            while (File.GetLastWriteTimeUtc(path) <= previous && Time.realtimeSinceStartup < deadline);
            Assert.That(File.GetLastWriteTimeUtc(path), Is.GreaterThan(previous), "Capture the Game view with the actual UI.");
        }

        private static IEnumerator RunStreetBurst(PlayerMotor motor, Keyboard keyboard, bool waitForLimit)
        {
            // Keep the real scene's motor, rig, input and status clock. Compare both runs
            // on the same level support, away from the variable wake site's traffic and walls.
            var bar = motor.GetComponentInParent<BarInteriorRoot>();
            Vector3 street = motor.transform.position;
            Quaternion facing = motor.transform.rotation;
            GameObject lane = new GameObject("Hangover sprint comparison floor");
            Vector3 start = street + Vector3.up * 80f;
            lane.transform.position = start + Vector3.forward * 15f - Vector3.up * (PlayerFactory.GroundedRootOffset + .25f);
            lane.AddComponent<BoxCollider>().size = new Vector3(8f, .5f, 70f);
            try
            {
                motor.Initialize(null, bar.Player.Visual);
                motor.Teleport(start);
                motor.transform.rotation = Quaternion.identity;
                Physics.SyncTransforms();
                GameInput.HandleApplicationFocus(true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                GameInput.ReadMovement();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                float peak = 0f, runningSeconds = 0f;
                int framesAtWalk = 0;
                for (int i = 0; i < 130; i++)
                {
                    yield return null;
                    float speed = motor.PlanarVelocity.magnitude / Mathf.Max(.01f, motor.SpeedMultiplier);
                    peak = Mathf.Max(peak, speed);
                    if (speed > 3.2f) runningSeconds += Time.deltaTime;
                    if (waitForLimit && GameSessionState.Hangover.Reserve == 0f && motor.HangoverRunRequested && speed < 2.85f)
                        framesAtWalk++;
                    if (waitForLimit ? framesAtWalk >= 3 : runningSeconds > HangoverState.BurstSeconds + 1f) break;
                }
                string detail = $"movement={GameInput.ReadMovement()}, Shift={keyboard.leftShiftKey.isPressed}, " +
                    $"enabled={motor.InputEnabled}, grounded={motor.IsGrounded}, snow={motor.SnowBlend}, " +
                    $"request={motor.RequestedPlanarVelocity}, reserve={GameSessionState.Hangover.Reserve}, elapsed={runningSeconds}";
                Assert.That(peak, Is.GreaterThan(3.2f), detail);
                if (waitForLimit) Assert.That(framesAtWalk, Is.GreaterThanOrEqualTo(3), detail);
                else Assert.That(runningSeconds, Is.GreaterThan(HangoverState.BurstSeconds + 1f), detail);
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                motor.Initialize(new BarInteriorWalkableArea(bar.Layout), bar.Player.Visual);
                motor.Teleport(street);
                motor.transform.rotation = facing;
                Object.Destroy(lane);
            }
        }

        private static void CheckPoppyPads(BlackoutWakePoppy flower, NpcHandPose hands)
        {
            var right = hands.Hands[0].IsLeft ? hands.Hands[1] : hands.Hands[0];
            Vector3 axis = flower.StemAxis;
            Vector3[] normals = new Vector3[2];
            for (int finger = 0; finger < normals.Length; finger++)
            {
                string part = $"GEO_Finger{finger}.R";
                SkinnedMeshRenderer skin = null;
                foreach (var candidate in right.Renderers)
                    if (candidate.name == part) skin = candidate;
                Assert.That(skin, Is.Not.Null, part);
                var vertices = BarDrinkServiceWorldBuilderPlayModeTests.ReadVerifiedHandWorldVertices(
                    skin, right.Hand, "poppy grip");
                var triangles = skin.sharedMesh.triangles;
                float gap = float.PositiveInfinity;
                // Sample both pads along the stem. Test the skinned surface,
                // since a low-poly finger can touch halfway across a triangle.
                for (int mm = -24; mm <= 24; mm++)
                {
                    Vector3 point = flower.Pinch + axis * (mm * .001f);
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        Vector3 surface = ClosestSmokingTrianglePoint(point, vertices[triangles[i]],
                            vertices[triangles[i + 1]], vertices[triangles[i + 2]]);
                        float distance = Vector3.Distance(point, surface);
                        if (distance >= gap) continue;
                        gap = distance;
                        normals[finger] = Vector3.ProjectOnPlane(surface - point, axis).normalized;
                    }
                }
                TestContext.WriteLine($"{part} to stem axis {gap * 1000f:F2} mm");
                Assert.That(gap, Is.InRange(.002f, .006f), part);
            }
            Assert.That(Vector3.Dot(normals[0], normals[1]), Is.LessThan(-.4f),
                "The stem must sit between opposing finger pads.");
        }

        private static void CheckRestingArm(Player3DAssetRegistry sleeper, bool left, float soil)
        {
            sleeper.TryGetPart(left ? Player3DAnatomicalPart.LeftUpperArm : Player3DAnatomicalPart.RightUpperArm, out var upper);
            sleeper.TryGetPart(left ? Player3DAnatomicalPart.LeftForearm : Player3DAnatomicalPart.RightForearm, out var lower);
            sleeper.TryGetPart(left ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand, out var hand);
            Vector3 shoulder = upper.Bone.position, elbow = lower.Bone.position, wrist = hand.Bone.position;
            Assert.That(elbow.y - soil, Is.InRange(.025f,.062f), "Sleeve rests on the soil.");
            Assert.That(wrist.y - soil, Is.InRange(.005f,.042f), "Hand rests beside the hip.");
            Assert.That(Vector3.Angle(elbow - shoulder,wrist - elbow), Is.InRange(5f,55f), "Elbow bends gently.");
            var frame = sleeper.GetComponent<NpcHandPose>().GetAnatomicalFrame(left);
            Assert.That(Vector3.Dot(hand.Bone.rotation * frame.PalmNormalInHand, Vector3.up), Is.GreaterThan(.7f));
        }

        private static readonly int[] PoppyLooks = { HeroCorruptionRules.FirstLevel, 5 };

        [UnityTest, Explicit("Inspect the sleeping face, three field shots and the exposed earth under the sleeper.")]
        public IEnumerator PoppyDreamHasContinuousSoil([ValueSource(nameof(PoppyLooks))] int level)
        {
            string frames = "Captures/BlackoutPoppyField/" + level;
            Directory.CreateDirectory(frames);
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(level), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneIds.City);
            var hero = Object.FindAnyObjectByType<Player3DCharacterPresentation>();
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.EqualTo(level));
            Camera street = Camera.main;
            var field = BlackoutPoppyDream.TryCreate(street, hero);
            Assert.That(field, Is.Not.Null);
            bool previousDepth = GraphicsEffectsSettings.DepthOfFieldEnabled;
            try
            {
                GraphicsEffectsSettings.DepthOfFieldEnabled = true;
                var view = field.View;
                var sleeper = view.transform.parent.GetComponentInChildren<Player3DAssetRegistry>();
                var face = (SkinnedMeshRenderer)sleeper.FaceAtlas.Renderer;
                int lids = face.sharedMesh.GetBlendShapeIndex("Face.Lids");
                Assert.That(lids, Is.GreaterThanOrEqualTo(0));
                foreach (float seconds in new[] { 7.1f, 13f, 22f })
                {
                    field.Tick(seconds);
                    yield return null;
                    SaveBlackoutFrame(frames, $"soil-shot-{(int)seconds}.png");
                    AssertHeroCorruptionCopy(hero.Registry, sleeper, "Poppy field", level);
                    Assert.That(face.GetBlendShapeWeight(lids), Is.EqualTo(100f),
                        $"The sleeper's 3D eyes must stay closed after sampling the sleep loop at {seconds}s.");
                }
                var set = view.transform.parent;
                var soil = System.Array.Find(set.GetComponentsInChildren<MeshRenderer>(),
                    part => part.name == "FieldSoil");
                Assert.That(soil, Is.Not.Null);
                Assert.That(soil.sharedMaterial.GetTexture("_SoilMap"), Is.Not.Null);
                // Look straight down through the body and the flowers to the soil.
                // The whole rectangle falls inside the planting, including the body hollow.
                soil.gameObject.layer = 30;
                view.cullingMask = 1 << 30;
                view.transform.SetPositionAndRotation(set.position + Vector3.up * 3f, Quaternion.Euler(90f,0f,0f));
                view.fieldOfView = 50f;
                var ground = SaveBlackoutFrame(frames, "bare-earth.png", true);
                for (int y = 75; y < 465; y += 13)
                    for (int x = 50; x < 910; x += 13)
                    {
                        Color32 loam = ground[y * 960 + x];
                        Assert.That(loam.r, Is.GreaterThan(18), $"Void in field soil at {x}, {y}");
                        Assert.That(loam.r, Is.GreaterThan(loam.b));
                    }
            }
            finally
            {
                GraphicsEffectsSettings.DepthOfFieldEnabled = previousDepth;
                field.Dispose();
                GameSessionState.BeginNewGame();
            }
            Assert.That(street.enabled, Is.True);
        }

        [UnityTest, Explicit("Review the three bar cuts, grounded wake and stereo world mix.")]
        public IEnumerator AlcoholBlackoutStaysInBar()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.SetCitySeed(7311);
            GameSessionState.EnterBar(CityBar.DefaultHomeBarId);
            GameSessionState.TryStartGameTimeAt(23 * 60 + 58);
            string folder = Path.Combine(Directory.GetCurrentDirectory(), "Captures", "AlcoholBlackout");
            Directory.CreateDirectory(folder);
            float volume = AudioListener.volume, previousStep = Time.captureDeltaTime;
            bool recording = false;
            Keyboard keyboard = null;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                Assert.That(bar.IsInitialized, Is.True);
                bar.ArrivalPresentation?.Skip();
                GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
                Assert.That(GameSessionState.BlackoutPending, Is.False);
                Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
                var purchase = GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order);
                Assert.That(purchase.Succeeded, Is.True);
                Assert.That(GameSessionState.BlackoutPending, Is.False);
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.False);
                Assert.That(GameSessionState.BlackoutPending, Is.True);
                Assert.That(GameSessionState.AlcoholLoad, Is.EqualTo(120));
                int dose = GameSessionState.HeroCorruptionDose;
                int day = GameSessionState.GameDayNumber;
                int cash = GameSessionState.CashBalance;
                Time.captureDeltaTime = 1f / 20f;
                recording = AudioRenderer.Start();
                Assert.That(recording, Is.True);
                AudioListener.volume = 1f;
                keyboard = InputSystem.AddDevice<Keyboard>();
                var samples = new List<float>();
                var openSeconds = new float[3];
                var peakLean = new float[3];
                var peakLens = new float[3];
                bool walking = false, turned = false, stationaryBuckle = false, sawFall = false;
                var bodyRig = bar.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
                bool failedRise = false;
                float awakeOnGround = 0f;
                Vector3 walkingOrigin = default;
                PlayerMotor streetMotor = null;
                IntoxicationStatusController streetStatus = null;
                int seen = 0;
                bool photographedStreet = false, photographedLids = false, photographedWake = false, checkedPause = false;
                for (int frame = 0; frame < 4100 && GameSessionState.BlackoutPending; frame++)
                {
                    yield return null;
                    int count = AudioRenderer.GetSampleCountForCaptureFrame();
                    using (var pcm = new NativeArray<float>(count * 2, Allocator.Temp))
                    {
                        AudioRenderer.Render(pcm);
                        samples.AddRange(pcm.ToArray());
                    }
                    float lid = AlcoholBlackout.EyeClosure;
                    int leg = AlcoholBlackout.CompletedCuts;
                    if (leg < 3 && AlcoholBlackout.EyesOpenForWalking && bodyRig != null)
                    {
                        openSeconds[leg] += Time.captureDeltaTime;
                        var pose = bodyRig.BlackoutPose;
                        peakLean[leg] = Mathf.Max(peakLean[leg], Mathf.Abs(pose.Lean));
                        peakLens[leg] = Mathf.Max(peakLens[leg], AlcoholBlackout.Lens(Camera.main).x);
                        if (leg == 1 && openSeconds[leg] < 4.6f)
                        {
                            var root = streetMotor.transform;
                            if (openSeconds[leg] < .08f)
                            {
                                walkingOrigin = root.position;
                                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                            }
                            if (openSeconds[leg] > 1.8f && !turned)
                            {
                                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.D));
                                turned = true;
                            }
                            walking |= (root.position - walkingOrigin).sqrMagnitude > .04f && GameInput.ReadMovement().y > 0f;
                        }
                        if (leg == 1 && openSeconds[leg] >= 4.6f && keyboard.wKey.isPressed)
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        if (leg == 2 && !stationaryBuckle && pose.Buckle > .84f && lid == 0f &&
                            !bodyRig.RagdollPoseActive && GameInput.ReadMovement() == Vector2.zero)
                        {
                            stationaryBuckle = true;
                            SaveBlackoutFrame(folder, "05-buckle.png");
                        }
                        if (leg == 2 && !sawFall && bodyRig.RagdollPoseActive && lid == 0f)
                        {
                            sawFall = true;
                            SaveBlackoutFrame(folder, "06-falling.png");
                        }
                    }
                    if (!photographedLids && lid > .38f && lid < .86f)
                    {
                        SaveBlackoutFrame(folder, "01-eyelids.png");
                        photographedLids = true;
                    }
                    if (!checkedPause && lid > .1f && !SceneTransitionService.IsTransitioning)
                    {
                        using (GameTimeScaleRuntime.AcquirePause())
                        {
                            yield return null;
                            Assert.That(AlcoholBlackout.EyeClosure, Is.EqualTo(lid));
                        }
                        checkedPause = true;
                    }
                    int cut = AlcoholBlackout.CompletedCuts;
                    if (cut > seen)
                    {
                        Assert.That(lid, Is.EqualTo(1f));
                        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(bar.gameObject.scene));
                        var hero = bar.Player.GameObject.transform;
                        streetStatus = bar.IntoxicationStatus;
                        streetMotor = bar.Player.Motor;
                        bodyRig = hero.GetComponentInChildren<Player3DCharacterPresentation>();
                        Assert.That(streetMotor.IsInteractionApproachSupported(hero.position), Is.True);
                        seen = cut;
                    }
                    if (cut == 1 && lid == 0f && !photographedStreet)
                    {
                        SaveBlackoutFrame(folder, "02-street.png");
                        photographedStreet = true;
                    }
                    if (cut == 3 && bodyRig != null)
                    {
                        var recovery = streetStatus.Rise;
                        if (recovery?.WaitingForStand == true && !keyboard.eKey.isPressed)
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                        if (recovery?.Route == PlayerRiseRoute.Seated &&
                            recovery.Output.ClipTime == PlayerRiseRules.DownKey && lid < .1f)
                            awakeOnGround += Time.captureDeltaTime;
                        if (!failedRise && recovery != null && recovery.Output.SlumpActive && lid > .16f)
                        {
                            Assert.That(recovery.Output.LeftHandWeight + recovery.Output.RightHandWeight, Is.GreaterThan(1f));
                            SaveBlackoutFrame(folder, "07-failed-rise.png");
                            failedRise = true;
                        }
                    }
                    if (cut == 3 && lid < .12f && !photographedWake)
                    {
                        var body = Object.FindAnyObjectByType<IntoxicationStatusController>();
                        Assert.That(body.IsFalling, Is.True);
                        Assert.That(GameSessionState.StreetSoiling, Is.Not.EqualTo(Vector2Int.zero));
                        SaveBlackoutFrame(folder, "03-ground.png");
                        photographedWake = true;
                    }
                }
                WritePcmWave(Path.Combine(folder, "episode.wav"), samples.ToArray(), AudioSettings.outputSampleRate, 2, 1f);
                Debug.Log($"Blackout open seconds {string.Join(", ", openSeconds)}, rig lean {string.Join(", ", peakLean)}, lens {string.Join(", ", peakLens)}, walking={walking}, buckle={stationaryBuckle}, fall={sawFall}, wake={awakeOnGround}, failed push={failedRise}");
                Assert.That(photographedWake && photographedLids && checkedPause, Is.True,
                    $"cuts {seen}, scene {SceneManager.GetActiveScene().name}, closure {AlcoholBlackout.EyeClosure}, pending {GameSessionState.BlackoutPending}, paused {GameTimeScaleRuntime.IsPaused}");
                Assert.That(GameSessionState.BlackoutPending, Is.False);
                Assert.That(seen, Is.EqualTo(3));
                Assert.That(openSeconds[0], Is.InRange(17.9f, 22.1f));
                Assert.That(openSeconds[1], Is.InRange(31.9f, 38.1f));
                Assert.That(openSeconds[2], Is.InRange(45.9f, 54.1f));
                Assert.That(peakLens, Is.Ordered.Ascending);
                Assert.That(peakLean[1], Is.GreaterThan(peakLean[0]));
                Assert.That(peakLean[2], Is.GreaterThan(peakLean[1]));
                Assert.That(awakeOnGround, Is.GreaterThan(1f));
                Assert.That(failedRise, Is.True, "His first attempt to push off the pavement must visibly fail.");
                Assert.That(walking && turned, Is.True, "The second interval admits normal movement and turning.");
                Assert.That(stationaryBuckle && sawFall, Is.True, "The rig buckles and falls with the eyes still open.");
                Assert.That(GameSessionState.GameDayNumber, Is.GreaterThan(day));
                Assert.That(GameSessionState.IntoxicationLevel, Is.LessThan(100));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
                Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(dose));
                Assert.That(bar.Player.Motor.InputEnabled, Is.True);
                SaveBlackoutFrame(folder, "04-standing.png");
                yield return null;
                GameSessionState.CommitBathroomStressRelief("shower", 0);
                Assert.That(GameSessionState.StreetSoiling, Is.EqualTo(Vector2Int.zero));
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                AudioListener.volume = 0f;
                if (recording) AudioRenderer.Stop();
                AudioListener.volume = volume;
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }
    }
}
