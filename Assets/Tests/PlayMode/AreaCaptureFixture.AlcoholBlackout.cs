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
        private static Color32[] SaveBlackoutFrame(string folder, string file, bool measure = false)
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
                GameSessionState.EnterBar(BarActivityAssignment.DefaultHomeBarId);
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

        [UnityTest, Explicit("Measure the actual world and physics rates through three cuts and the street rise.")]
        public IEnumerator BlackoutTempoThroughWake()
        {
            float previousStep = Time.captureDeltaTime;
            var devices = new InputTestFixture();
            bool wasFocused = GameCursor.ApplicationFocused;
            Keyboard keyboard = null;
            GameSessionState.BeginNewGame();
            try
            {
                devices.Setup();
                GameSessionState.SetCitySeed(7311);
                GameSessionState.EnterBar(BarActivityAssignment.DefaultHomeBarId);
                yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
                var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                bar.ArrivalPresentation?.Skip();
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.VodkaBottle), Is.True);
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.ChestFlashlight), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.ChestFlashlight, true), Is.True);
                int bottleId = GameSessionState.VodkaBottleId;
                int bottleMl = GameSessionState.VodkaBottleRemainingMl;
                GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
                GameTimeScaleRuntime.SetIntoxicationLevel(100);
                Assert.That(Time.timeScale, Is.EqualTo(.88f).Within(.0001f));
                float basePhysicsStep = Time.fixedDeltaTime / Time.timeScale;
                var mixer = GameAudioMixer.Mixer;
                Assert.That(mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float dryCutoff), Is.True);
                Assert.That(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order).Succeeded, Is.True);
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
                Time.captureDeltaTime = .08f;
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
                bool pausedOnce = false;
                bool recovered = false;
                bool requestedStand = false;
                bool peakSeen = false;
                int dreamShots = 0;
                const string frames = "Captures/BlackoutPoppyField";
                bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
                if (graphics) Directory.CreateDirectory(frames);
                IntoxicationStatusController hangover = null;
                Player3DCharacterPresentation rig = null;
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
                    if (!peakSeen && now == 2 && AlcoholBlackout.CitySkyFor(Camera.main) >= .999f)
                    {
                        Assert.That(RenderSettings.sun.color.r, Is.GreaterThan(RenderSettings.sun.color.g * 4f));
                        if (graphics) SaveBlackoutFrame(frames, "eclipse.png");
                        peakSeen = true;
                    }
                    if (dreamShots < 3 && AlcoholBlackout.FieldSeconds >= (dreamShots == 0 ? 5.8f : dreamShots == 1 ? 13f : 22f))
                    {
                        Assert.That(Camera.main, Is.SameAs(AlcoholBlackout.FieldCamera));
                        Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(lookBeforeWake));
                        Assert.That(Camera.main.backgroundColor, Is.EqualTo(Color.black));
                        Assert.That(Camera.main.cullingMask, Is.EqualTo(1 << 27));
                        Assert.That(GameSessionState.EquippedDrinkItem, Is.EqualTo(InventoryItemId.VodkaBottle));
                        var set = Camera.main.transform.parent;
                        var sleeper = set.GetComponentInChildren<Player3DAssetRegistry>();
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
                    if (now > cuts)
                    {
                        cuts = now;
                        Assert.That(rate, Is.EqualTo(Mathf.Lerp(.88f, .75f, cuts / 3f)).Within(.0002f));
                        if (cuts == 3)
                        {
                            var city = Object.FindAnyObjectByType<CityGameRoot>();
                            hangover = city.IntoxicationStatus;
                            rig = city.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
                            GameCursor.SetApplicationFocused(true);
                            keyboard.MakeCurrent();
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E, Key.W));
                        }
                    }
                    var rise = hangover != null ? hangover.Rise : null;
                    if (rise != null && rise.Stage == PlayerRiseStage.Seated && rise.StageElapsed > 4f && !requestedStand)
                    {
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
                            const string folder = "Captures/BlackoutSeatedWake";
                            Directory.CreateDirectory(folder);
                            SaveBlackoutFrame(folder, "waiting-for-e.png");
                        }
                        Assert.That(Vector3.Distance(bones.LeftGrip.position, bones.Head.position), Is.LessThan(.28f));
                        Assert.That(Vector3.Distance(bones.RightGrip.position, bones.Head.position), Is.LessThan(.28f));
                        foreach (bool right in new[] { false, true })
                        {
                            Assert.That(rig.Registry.TryGetPart(right ? Player3DAnatomicalPart.RightForearm : Player3DAnatomicalPart.LeftForearm, out var forearm), Is.True);
                            Assert.That(rig.Registry.TryGetPart(right ? Player3DAnatomicalPart.RightHand : Player3DAnatomicalPart.LeftHand, out var wrist), Is.True);
                            Vector3 palm = (right ? bones.RightGrip : bones.LeftGrip).position;
                            Assert.That(forearm.Bone.position.y, Is.LessThan(wrist.Bone.position.y - .06f), "Elbow must hang below the palm.");
                            Assert.That(palm.y, Is.GreaterThan(wrist.Bone.position.y + .016f), "Fingers must run up the temple.");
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
                Assert.That(peakSeen && dreamShots == 3, Is.True);
                Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(lookBeforeWake + 1));
                Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(doseBeforeWake));
                Assert.That(AlcoholBlackout.FieldCamera, Is.Null);
                Assert.That(pausedOnce && recovered && requestedStand, Is.True);
                yield return null;
                float ordinary = IntoxicationPerceptionRules.Evaluate(GameTimeScaleRuntime.SmoothedPresentationLevel).WorldTimeScale;
                Assert.That(Time.timeScale, Is.EqualTo(ordinary).Within(.0001f));
                Assert.That(mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float restoredCutoff), Is.True);
                Assert.That(restoredCutoff, Is.EqualTo(dryCutoff).Within(1f));
                var hand = rig.GetComponentInParent<PlayerVodkaBottleController>();
                Assert.That(hand, Is.Not.Null);
                for (int i = 0; i < 12; i++) yield return null;
                Assert.That(hand.OccupiesHand, Is.False, "Releasing blackout ownership must leave the bottle stowed.");
                Assert.That(GameSessionState.HasInventoryItem(InventoryItemId.ChestFlashlight), Is.True);
                Assert.That(GameSessionState.VodkaBottleId, Is.EqualTo(bottleId));
                Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.EqualTo(bottleMl));
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                devices.TearDown();
                GameCursor.SetApplicationFocused(wasFocused);
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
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

        [UnityTest, Explicit("Inspect the sleeping face, three field shots and the exposed earth under the sleeper.")]
        public IEnumerator PoppyDreamHasContinuousSoil()
        {
            const string frames = "Captures/BlackoutPoppyField";
            Directory.CreateDirectory(frames);
            GameSessionState.BeginNewGame();
            yield return SceneManager.LoadSceneAsync(SceneIds.City);
            var hero = Object.FindAnyObjectByType<Player3DCharacterPresentation>();
            Camera street = Camera.main;
            var field = BlackoutPoppyDream.TryCreate(street, hero);
            Assert.That(field, Is.Not.Null);
            bool previousDepth = GraphicsEffectsSettings.DepthOfFieldEnabled;
            try
            {
                GraphicsEffectsSettings.DepthOfFieldEnabled = true;
                var view = field.View;
                foreach (float seconds in new[] { 7.1f, 13f, 22f })
                {
                    field.Tick(seconds);
                    yield return null;
                    SaveBlackoutFrame(frames, $"soil-shot-{(int)seconds}.png");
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

        [UnityTest, Explicit("Review the three street cuts, grounded wake and stereo world mix.")]
        public IEnumerator AlcoholBlackoutFromBarToStreet()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.SetCitySeed(7311);
            GameSessionState.EnterBar(BarActivityAssignment.DefaultHomeBarId);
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
                Vector3 prior = default;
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
                        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.City));
                        var city = Object.FindAnyObjectByType<CityGameRoot>();
                        var hero = city.Player.GameObject.transform;
                        streetStatus = city.IntoxicationStatus;
                        streetMotor = city.Player.Motor;
                        bodyRig = hero.GetComponentInChildren<Player3DCharacterPresentation>();
                        if (seen > 0) Assert.That(Vector3.Distance(prior, hero.position), Is.GreaterThan(5.9f));
                        prior = hero.position;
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
                        if (recovery != null && recovery.Stage == PlayerRiseStage.Seated &&
                            recovery.StageElapsed > 2f && !keyboard.eKey.isPressed)
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                        if (bodyRig.RagdollPoseActive && lid < .1f) awakeOnGround += Time.captureDeltaTime;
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
                        Assert.That(GameSessionState.StreetSoiling, Is.Not.Zero);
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
                Assert.That(Object.FindAnyObjectByType<CityGameRoot>().Player.Motor.InputEnabled, Is.True);
                SaveBlackoutFrame(folder, "04-standing.png");
                yield return null;
                GameSessionState.CommitBathroomStressRelief("shower", 0);
                Assert.That(GameSessionState.StreetSoiling, Is.Zero);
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
