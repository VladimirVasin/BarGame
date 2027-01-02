using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    // The interaction and its contact corrections run after the test coroutine.
    [DefaultExecutionOrder(990)]
    internal sealed class PeepholePoseProbe : MonoBehaviour
    {
        internal Action Sample;
        private void LateUpdate() => Sample?.Invoke();
    }

    public sealed class HomePeepholeTests
    {
        private static float ReadMix(string parameter)
        {
            Assert.That(GameAudioMixer.Mixer.GetFloat(parameter, out float value), Is.True);
            return value;
        }

        private static Vector3[] SampleCloth(SkinnedMeshRenderer strip)
        {
            var baked = new Mesh();
            try
            {
                strip.BakeMesh(baked);
                return baked.vertices;
            }
            finally { Object.Destroy(baked); }
        }

        [UnityTest, PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeRoutine_HandsRestAndReturnControl()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keys = InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float delta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 20f;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(5 * 60 + 5);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                GameCursor.SetApplicationFocused(true);
                var hero = home.Player;
                var actor = home.AnimatedInteraction;
                var camera = home.CameraFollow.Camera;
                var probe = home.gameObject.AddComponent<PeepholePoseProbe>();
                var rig = ((Player3DCharacterPresentation)hero.Visual).Registry.Anchors;
                float clearance = float.PositiveInfinity, pullError = float.PositiveInfinity;
                float elbowBelowMouth = 0f;

                IEnumerator At(Vector3 point, Quaternion rotation)
                {
                    hero.Motor.Teleport(point);
                    hero.GameObject.transform.rotation = rotation;
                    Physics.SyncTransforms();
                    home.CameraFollow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, rotation.eulerAngles.y));
                    home.CameraFollow.Snap();
                    for (int i = 0; i < 8; ++i) yield return null;
                }
                IEnumerator Press(UnityEngine.InputSystem.Controls.KeyControl key)
                {
                    input.Press(key, queueEventOnly: true);
                    yield return null;
                    input.Release(key, queueEventOnly: true);
                    yield return null;
                }
                IEnumerator Until(Func<bool> done, string label)
                {
                    for (int i = 0; i < 440 && !done(); ++i) yield return null;
                    Assert.That(done(), Is.True, label + " / " + actor.Phase + " / " + home.InteractionPrompt.PromptKey);
                    yield return null;
                }
                IEnumerator Frame(string name)
                {
                    bool capture = Environment.GetEnvironmentVariable("BP_FLAP_FRAMES") == "1";
                    if (capture) Assert.That(AudioListener.volume, Is.Zero);
                    probe.Sample = () =>
                    {
                        probe.Sample = null;
                        if (name == "hands")
                        {
                            var wardrobe = home.Wardrobe.transform;
                            pullError = Mathf.Max(Vector3.Distance(rig.RightGrip.position,
                                wardrobe.Find("Left Hinge").TransformPoint(.60f, 1.115f, .076f)),
                                Vector3.Distance(rig.LeftGrip.position,
                                wardrobe.Find("Right Hinge").TransformPoint(-.60f, 1.065f, .076f)));
                        }
                        if (name == "touch")
                        {
                            var registry = ((Player3DCharacterPresentation)hero.Visual).Registry;
                            if (registry.TryGetPart(Player3DAnatomicalPart.RightForearm, out var forearm))
                                elbowBelowMouth = rig.Mouth.position.y - forearm.Bone.position.y;
                        }
                        if (name is "table" or "smoking")
                            clearance = Mathf.Min(clearance, Vector3.Distance(camera.transform.position,
                                rig.Pelvis.position + Vector3.up * .55f));
                        if (capture) AreaCaptureFixture.CaptureCurrentCamera(camera, "Tooling/HomeFlap", name, 1280, 720);
                    };
                    yield return null;
                    Assert.That(probe.Sample, Is.Null);
                }
                IEnumerator Stand()
                {
                    yield return Press(keys.eKey);
                    yield return Until(() => !actor.IsActive && hero.Motor.InputEnabled, "Return from rest");
                    Assert.That(hero.Interactor.InputEnabled && !home.CameraFollow.PresentationSuspended, Is.True);
                }

                var sound = home.Soundscape;
                sound.BeginInspectionReturn();
                sound.AdvanceSoundscape(32f);
                Assert.That(sound.ClosedRefrigeratorSource.volume, Is.Zero);
                sound.BeginInspectionReturn();
                sound.AdvanceSoundscape(1.3f);
                Assert.That(sound.ClosedRefrigeratorSource.volume, Is.Positive);
                Assert.That(sound.GetCuePosition(HomeSoundscapeCueKind.RadiatorTick).z, Is.LessThan(-2f));
                float lastAngle = 180f;
                foreach (int day in new[] { 1, 4, 7, 1 })
                {
                    if (home.ApartmentDays.AppliedDayNumber != day)
                    {
                        Assert.That(home.DebugWindow.Open() && home.DebugWindow.TrySetHomeAppearance(day)
                            && home.DebugWindow.Close(), Is.True);
                    }
                    yield return At(home.Layout.PlayerSpawn, Quaternion.identity);
                    yield return Frame("hall-" + day);
                    float angle = home.Atmosphere.WindowLight.spotAngle;
                    if (day != 1) Assert.That(angle, Is.LessThan(lastAngle));
                    lastAngle = angle;
                    Assert.That(home.BalconyDoor.IsSealed, Is.EqualTo(day == 7));
                }
                var cabinet = home.Wardrobe;
                yield return At(cabinet.transform.TransformPoint(0, PlayerFactory.GroundedRootOffset, 1.4f),
                    Quaternion.Euler(0, 180f, 0));
                cabinet.Interact(hero.Interactor);
                yield return Until(() => cabinet.transform.Find("Left Hinge").localRotation.y < -.06f, "Pull");
                yield return Frame("hands");
                yield return Until(() => cabinet.IsOpen, "Wardrobe");
                yield return Frame("fitting");
                cabinet.Close(false);
                yield return Until(() => !cabinet.IsActive && hero.Motor.InputEnabled, "Wardrobe close");
                var fridge = home.RefrigeratorInteraction;
                yield return At(home.RefrigeratorPlan.ApproachPosition, Quaternion.identity);
                Assert.That(fridge.BeginInteraction(), Is.True);
                yield return Until(() => fridge.Timeline.IsInspecting, "Shelf light");
                yield return Frame("shelves");
                Assert.That(fridge.RequestClose(), Is.True);
                yield return Until(() => !fridge.OwnsInteraction, "Seal");

                yield return At(home.Bed.Plan.EntryRootPosition, home.Bed.Plan.EntryRotation);
                yield return Press(keys.qKey);
                yield return Until(() => home.Bed.EdgeSeat.IsSeated, "Sofa edge");
                Assert.That(home.Bed.OwnsActiveInteraction || home.Sleep.IsActive, Is.False);
                yield return Frame("edge");
                yield return Stand();
                yield return At(home.Bed.Plan.EntryRootPosition, home.Bed.Plan.EntryRotation);
                GameSessionState.UpdateFatigue(67);
                yield return Press(keys.fKey);
                yield return Until(() => home.Bed.Resting && actor.Phase == PlayerAnimatedInteractionPhase.Looping, "Lie awake");
                Assert.That(home.Sleep.IsActive, Is.False);
                yield return Frame("awake");
                yield return Stand();
                Assert.That(home.Bed.Resting, Is.False);
                Assert.That(GameSessionState.FatigueLevel, Is.GreaterThanOrEqualTo(67));

                var chair = home.DiningSeat;
                yield return At(chair.Plan.EntryRootPosition, chair.Plan.EntryRotation);
                chair.Interact(hero.Interactor);
                yield return Until(() => chair.IsSeated, "Chair");
                Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
                yield return Frame("table");
                yield return Press(keys.lKey);
                Assert.That(home.Atmosphere.MainLight.enabled, Is.False);
                yield return Frame("dark");
                yield return Press(keys.lKey);
                Assert.That(home.Atmosphere.MainLight.enabled, Is.True);
                var smoke = hero.GameObject.GetComponent<PlayerStreetSmokingController>();
                Assert.That(GameSessionState.TryCollectWorldItem("home-rest-pack", InventoryItemId.CigarettePack), Is.True);
                Assert.That(home.Inventory.Open(), Is.True);
                for (int i = 0; i < GameSessionState.InventoryItems.Count; ++i)
                    if (GameSessionState.InventoryItems[i].ItemId == InventoryItemId.CigarettePack)
                        home.Inventory.SelectItem(i);
                Assert.That(home.Inventory.SelectedStack.ItemId, Is.EqualTo(InventoryItemId.CigarettePack));
                Assert.That(home.Inventory.CanUseSelected && home.Inventory.UseSelected(), Is.True);
                yield return Until(() => smoke.Phase == PlayerStreetSmokingController.SmokingPhase.Carrying, "Light");
                yield return Frame("smoking");
                smoke.RequestContextualDiscard();
                yield return Until(() => smoke.LastButtLanded &&
                    smoke.Phase == PlayerStreetSmokingController.SmokingPhase.Idle, "Ashtray");
                Assert.That(Vector3.Distance(smoke.LastButt.position, home.Room.Find("Home Table Ashtray").position),
                    Is.LessThan(.11f));
                var drink = hero.GameObject.GetComponent<PlayerVodkaBottleController>();
                Assert.That(GameSessionState.TryCollectWorldItem("home-rest-drink", InventoryItemId.VodkaBottle), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                yield return Until(() => drink.Phase == PlayerVodkaBottleController.BottlePhase.Carrying, "Take bottle");
                Assert.That(drink.TrySip(), Is.True);
                yield return Until(() => drink.TableDrink && drink.PhaseProgress > .34f, "Pour");
                yield return Frame("pour");
                yield return Until(() => drink.CompletedSips > 0, "Swallow");
                yield return Frame("glass");
                Assert.That(drink.MouthContactError, Is.LessThan(.02f));
                yield return Until(() => drink.Phase == PlayerVodkaBottleController.BottlePhase.Carrying, "Replace glass");
                Assert.That(drink.CompletedSips, Is.EqualTo(1));
                Assert.That(drink.TableDrink, Is.False);
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, false);
                yield return Until(() => !drink.OccupiesHand, "Put bottle away");
                yield return Stand();

                yield return At(home.BalconyDoor.GroundedInsideDock, Quaternion.Euler(0f, 90f, 0f));
                yield return Press(keys.qKey);
                yield return Until(() => actor.Phase == PlayerAnimatedInteractionPhase.Looping, "Window");
                Assert.That(home.BalconyDoor.IsClosed && home.BalconyDoor.WindowBraced, Is.True);
                yield return Frame("window");
                yield return Stand();
                yield return At(home.SmokingPlan.EntryRootPosition, home.SmokingPlan.EntryRotation);
                yield return Press(keys.qKey);
                yield return Until(() => actor.Phase == PlayerAnimatedInteractionPhase.Looping, "Rail");
                Assert.That(home.Smoking.OwnsInteraction, Is.False);
                yield return Frame("rail");
                yield return Stand();
                yield return At(new Vector3(2.075f, PlayerFactory.GroundedRootOffset, 2.53f), Quaternion.identity);
                yield return Press(keys.fKey);
                yield return Until(() => home.Quiet.Mirror.OwnsBathroomInteraction, "Mirror");
                for (int i = 0; i < 75; i++) yield return null;
                yield return Frame("mirror");
                input.Press(Mouse.current.leftButton, queueEventOnly: true);
                yield return null;
                input.Release(Mouse.current.leftButton, queueEventOnly: true);
                for (int i = 0; i < 22; i++) yield return null;
                yield return Frame("touch");
                Assert.That(elbowBelowMouth, Is.GreaterThan(.08f), "Approach the cheek from below.");
                for (int i = 0; i < 46; i++) yield return null;
                var tap = home.Room.GetComponentInChildren<HomeSinkFaucet>(true);
                input.Press(Mouse.current.rightButton, queueEventOnly: true);
                yield return null;
                input.Release(Mouse.current.rightButton, queueEventOnly: true);
                yield return Until(() => tap.OpenAmount > .9f, "Wash");
                for (int i = 0; i < 12; i++) yield return null;
                yield return Frame("wash");
                Assert.That(Vector3.Angle(camera.transform.forward, tap.OutletPosition - camera.transform.position),
                    Is.LessThan(16f), "Keep the running water in the frame while cupping hands.");
                yield return Press(keys.eKey);
                yield return Until(() => !home.Quiet.Mirror.OwnsBathroomInteraction && hero.Motor.InputEnabled, "Leave sink");
                Assert.That(tap.OpenAmount, Is.Zero);
                Assert.That(clearance, Is.InRange(.62f, 2.0f), "Keep the lens clear of the seated hero.");
                Assert.That(pullError, Is.LessThan(.055f), "Both grips must reach the pulls.");
            }
            finally
            {
                Time.captureDeltaTime = delta;
                GameCursor.SetApplicationFocused(focused);
                input.TearDown();
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeInspectionFlap_QRevealsAndReseals_EStillLocked()
        {
            bool lens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 24f;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(5 * 60 + 5);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                GameCursor.SetApplicationFocused(true);
                var camera = home.CameraFollow.Camera;
                var player = home.Player;
                var door = home.LockedRoomDoor;
                var flap = door.Inspection;
                var score = home.GetComponentInChildren<HomeInspectionMusicPlayer>(true);
                Assert.That(score.ActiveClip, Is.Not.Null);
                Assert.That(score.ActiveClip.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
                Assert.That(score.ActiveClip.channels, Is.EqualTo(2));
                Assert.That(score.Source.loop, Is.True);
                Assert.That(score.NormalizedGain, Is.Zero);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                var plan = door.GetComponent<PlayerDoorActionTarget>().Plan;
                player.Motor.Teleport(plan.EntryRootPosition);
                player.GameObject.transform.rotation = plan.EntryRotation;
                Physics.SyncTransforms();
                home.CameraFollow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, 0f));
                home.CameraFollow.Snap();
                yield return null;
                yield return null;
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(door));
                Assert.That(flap.Revealed, Is.False);
                float dryGain = ReadMix(HomeToiletUnderwaterEffect.GainParameter);
                float dryCutoff = ReadMix(HomeToiletUnderwaterEffect.CutoffParameter);
                float near = camera.nearClipPlane;
                var probe = home.gameObject.AddComponent<PeepholePoseProbe>();
                int step = 0;
                float worst = 0f;
                bool fadingOut = false, fadingIn = false, overlap = false;
                float[] times = { .28f, .455f, .65f, .785f, .827f, .93f };
                probe.Sample = () =>
                {
                    if (home.AnimatedInteraction.Phase != PlayerAnimatedInteractionPhase.Entering) return;
                    float t = home.AnimatedInteraction.PhaseProgress;
                    if (t < .37f)
                        fadingOut |= home.Music.IsPlaybackSuppressed && score.NormalizedGain == 0f;
                    if (t >= .37f && t < .54f)
                        fadingIn |= score.NormalizedGain > 0f && score.NormalizedGain < 1f;
                    overlap |= home.Music.NormalizedGain > .001f && score.NormalizedGain > .001f;
                    if (t >= .29f && t <= .54f)
                        worst = Mathf.Max(worst, Vector3.Distance(flap.Hand.position, flap.Grip));
                    if (step < times.Length && t >= times[step]) Capture("entry-" + step++);
                };
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 260 && !flap.Viewing; ++i) yield return null;
                probe.Sample = null;
                yield return null;
                Assert.That(flap.Viewing && flap.Revealed, Is.True);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.True);
                Assert.That(fadingOut, Is.True, "Home must yield while reaching for the bolt");
                Assert.That(fadingIn, Is.True, $"No rise during hinge swing. At reveal {score.PlaybackState}, " +
                    $"gain {score.NormalizedGain}, clip {score.ActiveClip.loadState}, Home {home.Music.PlaybackState}");
                Assert.That(overlap, Is.False);
                Assert.That(score.NormalizedGain, Is.EqualTo(1f).Within(.001f));
                Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain).Within(.1f));
                Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(dryCutoff).Within(1f));
                Assert.That(player.Motor.InputEnabled || player.Interactor.InputEnabled, Is.False);
                Assert.That(home.Room.Find("Home Locked Room Collision").GetComponent<BoxCollider>().enabled, Is.True);
                Capture("portrait");
                Assert.That(flap.Echo, Is.Zero);
                Assert.That(BarPromenade.Rendering.InspectionOptics.For(camera), Is.Not.Null);
                Transform body = home.Room.Find("Bedroom behind shutter/Suspension");
                var lamp = body.parent.Find("Home Locked Room Interior Shade").GetComponent<Light>();
                var window = body.parent.Find("Curtain light").GetComponent<Light>();
                Assert.That(lamp.isActiveAndEnabled && lamp.intensity > 0f && lamp.type == LightType.Point, Is.True);
                Assert.That(window.isActiveAndEnabled && window.intensity > 0f && window.shadows == LightShadows.Soft, Is.True);
                Assert.That((camera.cullingMask & (1 << lamp.gameObject.layer)), Is.Not.Zero);
                Transform eye = body.Find("Neck/Eye");
                Transform hair = body.Find("Neck/Loose hair");
                Assert.That(hair.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThanOrEqualTo(3));
                var pelvis = body.Find("Pelvis");
                var legs = pelvis.Find("Legs");
                var gauze = body.parent.Find("Home Locked Room Interior BodyGauze").GetComponent<SkinnedMeshRenderer>();
                var skins = body.parent.GetComponentsInChildren<SkinnedMeshRenderer>();
                foreach (var skin in skins)
                {
                    Assert.That(skin.sharedMesh.bindposes.Length, Is.EqualTo(4));
                    CollectionAssert.AreEqual(new[] { body.parent, body, pelvis, legs }, skin.bones);
                }
                var strips = Array.FindAll(skins, s => s.name.StartsWith("Home Locked Room Interior Web", StringComparison.Ordinal));
                Assert.That(strips.Length, Is.EqualTo(2));
                foreach (var strip in strips)
                {
                    // A section spans one eighth of a ribbon. Stale indices can
                    // instead connect unrelated ribbons across the bedroom.
                    var vertices = SampleCloth(strip);
                    var triangles = strip.sharedMesh.triangles;
                    float longest = 0f;
                    for (int i = 0; i < triangles.Length; i++)
                    {
                        int next = i % 3 == 2 ? i - 2 : i + 1;
                        longest = Mathf.Max(longest, Vector3.Distance(vertices[triangles[i]], vertices[triangles[next]]));
                    }
                    Assert.That(longest, Is.LessThan(.45f), strip.name);
                }
                var rest = body.localRotation;
                var left = new Vector3[strips.Length][];
                var previousHead = eye.parent.localRotation;
                var restingChest = body.localPosition;
                var previousChest = restingChest;
                var previousPelvis = pelvis.localRotation;
                var previousLegs = legs.localRotation;
                float chestStep = 0f, pelvisStep = 0f, legStep = 0f;
                var restingWrap = SampleCloth(gauze);
                float footTravel = 0f;
                float headStep = 0f, hairLag = 0f;
                float minimumOpening = 1f, swing = 0f;
                float darkest = lamp.intensity, echo = 0f;
                for (int i = 0; i < 65; i++)
                {
                    darkest = Mathf.Min(darkest, lamp.intensity);
                    echo = Mathf.Max(echo, flap.Echo);
                    minimumOpening = Mathf.Min(minimumOpening, eye.localScale.y);
                    swing = Mathf.Max(swing, Quaternion.Angle(body.localRotation, rest));
                    headStep = Mathf.Max(headStep, Quaternion.Angle(previousHead, eye.parent.localRotation));
                    previousHead = eye.parent.localRotation;
                    chestStep = Mathf.Max(chestStep, Vector3.Distance(previousChest, body.localPosition));
                    pelvisStep = Mathf.Max(pelvisStep, Quaternion.Angle(previousPelvis, pelvis.localRotation));
                    legStep = Mathf.Max(legStep, Quaternion.Angle(previousLegs, legs.localRotation));
                    previousChest = body.localPosition;
                    previousPelvis = pelvis.localRotation;
                    previousLegs = legs.localRotation;
                    if (i >= 10 && i <= 16)
                    {
                        // A rigid swing would leave the feet fixed in the chest's frame.
                        var wrap = SampleCloth(gauze);
                        var undoSwing = Quaternion.Inverse(body.localRotation);
                        for (int v = 0; v < wrap.Length; ++v)
                        {
                            if (restingWrap[v].y > .6f) continue;
                            var relative = undoSwing * (wrap[v] - body.localPosition);
                            var initial = Quaternion.Inverse(rest) * (restingWrap[v] - restingChest);
                            footTravel = Mathf.Max(footTravel, Vector3.Distance(initial, relative));
                        }
                    }
                    hairLag = Mathf.Max(hairLag, Quaternion.Angle(hair.localRotation, Quaternion.identity));
                    if (i == 19)
                        for (int s = 0; s < strips.Length; s++) left[s] = SampleCloth(strips[s]);
                    if (i == 52)
                    {
                        for (int s = 0; s < strips.Length; s++)
                        {
                            var right = SampleCloth(strips[s]);
                            var weights = strips[s].sharedMesh.boneWeights;
                            float wall = 0f, inner = 0f, middle = 0f;
                            bool pinned = false;
                            for (int v = 0; v < weights.Length; v++)
                            {
                                float travel = Vector3.Distance(left[s][v], right[v]);
                                var w = weights[v];
                                float pin = w.boneIndex0 == 0 ? w.weight0 : w.boneIndex1 == 0 ? w.weight1 :
                                    w.boneIndex2 == 0 ? w.weight2 : 0f;
                                if (Mathf.Abs(pin - .5f) < .001f) middle = Mathf.Max(middle, travel);
                                if (pin < .001f) inner = Mathf.Max(inner, travel);
                                if (pin > .999f) { pinned = true; wall = Mathf.Max(wall, travel); }
                            }
                            Assert.That(pinned && wall < .001f, Is.True, strips[s].name);
                            Assert.That(inner, Is.GreaterThan(.06f));
                            Assert.That(middle, Is.GreaterThan(.02f));
                        }
                    }
                    if ((i >= 10 && i <= 16) || i == 19 || (i >= 36 && i <= 49)) Capture("motion-" + i);
                    yield return null;
                }
                Assert.That(echo, Is.GreaterThan(.8f));
                Assert.That(darkest, Is.LessThan(.1f));
                Assert.That(score.NormalizedGain, Is.EqualTo(1f).Within(.001f));
                if (Environment.GetEnvironmentVariable("BP_FLAP_FRAMES") == "1")
                    Assert.That(flap.HasExposures, Is.True);
                Assert.That(minimumOpening, Is.LessThan(.15f));
                Assert.That(swing, Is.GreaterThan(.5f));
                Assert.That(headStep, Is.GreaterThan(8f));
                Assert.That(chestStep, Is.GreaterThan(.04f));
                Assert.That(pelvisStep, Is.GreaterThan(5f));
                Assert.That(legStep, Is.GreaterThan(5f));
                Assert.That(footTravel, Is.GreaterThan(.06f));
                Assert.That(hairLag, Is.GreaterThan(3f));
                var pose = new Pose(camera.transform.position, camera.transform.rotation);
                Assert.That(Vector3.Distance(pose.position, home.Room.TransformPoint(HomeLockedRoomPlan.Lens)), Is.LessThan(.001f));
                input.Set(mouse.delta, new Vector2(320, 190), queueEventOnly: true);
                for (int i = 0; i < 10; i++) yield return null;
                Capture("pan");
                Assert.That(Quaternion.Angle(pose.rotation, camera.transform.rotation), Is.InRange(2f, 18f));
                // Track the live eye, then move the view while its image is held.
                for (int i = 0; i < 180 && flap.FaceHold < .95f; ++i)
                {
                    if (i % 8 == 0)
                    {
                        Vector3 point = camera.transform.InverseTransformPoint(eye.position);
                        var aim = new Vector2(Mathf.Atan2(point.x, point.z), Mathf.Atan2(point.y, point.z));
                        input.Set(mouse.delta, aim * (Mathf.Rad2Deg / .065f), queueEventOnly: true);
                    }
                    if (i == 43 || i == 50) Capture("gaze-" + i);
                    yield return null;
                }
                Assert.That(flap.FaceHold, Is.GreaterThan(.9f));
                Vector3 frozen = eye.position;
                var heldPose = camera.transform.rotation;
                Capture("held");
                input.Set(mouse.delta, new Vector2(-108, -39), queueEventOnly: true);
                for (int i = 0; i < 3; ++i) yield return null;
                Assert.That(Vector3.Distance(eye.position, frozen), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(heldPose, camera.transform.rotation), Is.GreaterThan(1f));
                Capture("held-pan");
                for (int i = 0; i < 12; ++i) yield return null;
                Assert.That(flap.FaceHold, Is.Zero);
                Capture("release");
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = false;
                yield return null;
                yield return null;
                Assert.That(BarPromenade.Rendering.InspectionOptics.For(camera), Is.Null);
                Assert.That(flap.HasExposures, Is.False);
                Assert.That(flap.Viewing && flap.Revealed && score.Source.loop, Is.True);
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                yield return null;
                yield return null;
                Assert.That(BarPromenade.Rendering.InspectionOptics.For(camera), Is.Not.Null);
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 120 && !player.Interactor.InputEnabled; ++i) yield return null;
                yield return null;
                Assert.That(flap.Revealed || flap.Viewing || BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(flap.HasExposures, Is.False);
                Assert.That(BarPromenade.Rendering.InspectionOptics.For(camera), Is.Null);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                Assert.That(camera.nearClipPlane, Is.EqualTo(near));
                Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                Capture("returned");
                Assert.That(lamp.isActiveAndEnabled || window.isActiveAndEnabled, Is.False);
                Assert.That(score.NormalizedGain, Is.Zero);
                Assert.That(home.Music.NormalizedGain, Is.GreaterThan(0f));
                Assert.That(score.FollowInteractionClock || home.Music.FollowInteractionClock, Is.False);
                Assert.That(flap.Visits, Is.EqualTo(1));
                Assert.That(flap.Aftershock, Is.Positive);
                input.Press(keyboard.fKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.fKey, queueEventOnly: true);
                for (int i = 0; i < 240 && !home.Quiet.ByDoor; ++i) yield return null;
                Assert.That(home.Quiet.ByDoor, Is.True, home.InteractionPrompt.PromptKey);
                for (int i = 0; i < 25; i++) yield return null;
                probe.Sample = () => Capture("floor");
                yield return null;
                probe.Sample = null;
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                for (int i = 0; i < 180 && !player.Motor.InputEnabled; i++) yield return null;
                yield return null;
                Assert.That(home.AnimatedInteraction.IsActive, Is.False);
                Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                // A second look must start closed, including in the last apartment preset.
                Assert.That(home.DebugWindow.Open(), Is.True);
                Assert.That(home.DebugWindow.TrySetHomeAppearance(7), Is.True);
                Assert.That(home.DebugWindow.Close(), Is.True);
                yield return null;
                yield return null;
                yield return null;
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 260 && !flap.Viewing; ++i) yield return null;
                Assert.That(flap.Viewing && flap.Revealed, Is.True);
                Capture("late");
                Assert.That(home.Music.IsPlaybackSuppressed, Is.True);
                flap.enabled = false;
                Assert.That(flap.HasExposures, Is.False);
                Assert.That(BarPromenade.Rendering.InspectionOptics.For(camera), Is.Null);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                Assert.That(flap.Revealed || home.InteractionPrompt.HasHeldPage ||
                    BarMinigameModalLock.IsAnyLocked || home.CameraFollow.PresentationSuspended, Is.False);
                Assert.That(camera.nearClipPlane, Is.EqualTo(near));
                flap.enabled = true;
                yield return null;
                yield return null;
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                for (int i = 0; i < 150 && home.InteractionPrompt.PromptKey != door.LockedKey; ++i) yield return null;
                Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo(door.LockedKey));
                Assert.That(flap.Revealed, Is.False);
                Assert.That(step, Is.EqualTo(times.Length));
                Assert.That(worst, Is.LessThan(.015f), "Hand lost the shutter grip");

                void Capture(string label)
                {
                    if (Environment.GetEnvironmentVariable("BP_FLAP_FRAMES") != "1") return;
                    Assert.That(AudioListener.volume, Is.Zero);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "Tooling/HomeFlap", label, 1280, 720);
                }
            }
            finally
            {
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = lens;
                Time.captureDeltaTime = previousDelta;
                GameCursor.SetApplicationFocused(focused);
                input.TearDown();
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeExit_WakeDressAndWalkToLanding()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keys = InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float delta = Time.captureDeltaTime;
            try
            {
                GameInput.HandleApplicationFocus(true);
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
                Assert.That(NewGameStartService.TryStart(NewGameLocation.Home), Is.True);
                yield return FinishTransition(SceneIds.HomeInterior);
                Time.captureDeltaTime = 1f / 30f;
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                var player = home.Player;
                var actor = player.GameObject.transform;
                var interactor = player.Interactor;
                var cabinet = home.Wardrobe;
                var door = home.Exit.GetComponent<PlayerDoorActionTarget>();
                yield return Until(() => ReferenceEquals(interactor.ActiveInteractable, home.Bed), "wake prompt");
                yield return PressE();
                yield return Until(() => player.Motor.InputEnabled && !home.AnimatedInteraction.IsActive, "wake");

                yield return ApproachDoor();
                Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo("interaction.apartment_need_clothes"));
                yield return PressE();
                Assert.That(SceneTransitionService.IsTransitioning || door.IsPerforming, Is.False);
                yield return null;
                Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo("interaction.apartment_confirm_clothes"));
                Assert.That(home.InteractionPrompt.IsFeedbackVisible, Is.False);
                Assert.That(door.InitialVerticalTolerance, Is.GreaterThanOrEqualTo(
                    Mathf.Abs(home.Layout.PlayerSpawn.y - door.Gesture.EntryRootPosition.y)));

                player.Motor.Teleport(cabinet.transform.TransformPoint(0f, PlayerFactory.GroundedRootOffset, 1.4f));
                Physics.SyncTransforms();
                yield return Until(() => ReferenceEquals(interactor.ActiveInteractable, cabinet), "wardrobe prompt");
                yield return PressE();
                yield return Until(() => cabinet.IsOpen, "open wardrobe");
                var work = HeroOutfit.Workwear;
                cabinet.SetPreview(new HeroOutfit(null, work.Shirt, work.Trousers, null, slippers: true));
                cabinet.Close(true);
                Assert.That(GameSessionState.Outfit.IsDressed, Is.True, "Confirmed outfit must survive an interrupted close");
                yield return Until(() => !cabinet.IsActive, "apply clothes");
                Assert.That(GameSessionState.Outfit.IsDressed, Is.True);

                yield return ApproachDoor();
                Assert.That(home.InteractionPrompt.GetDisplayedTextAt(Time.unscaledTime),
                    Is.EqualTo("E — выйти в подъезд / Q — глазок"));
                yield return PressE();
                Assert.That(SceneTransitionService.IsTransitioning, Is.True,
                    $"Door ignored E at {actor.position:F4}, dock {door.Gesture.EntryRootPosition:F4}, " +
                    $"phase {home.AnimatedInteraction.Phase}, input {interactor.InputEnabled}, " +
                    $"claimed {interactor.InteractKeyClaimed}, feedback {home.InteractionPrompt.IsFeedbackVisible}");
                yield return FinishTransition(SceneIds.StairwellInterior);

                IEnumerator ApproachDoor()
                {
                    player.Motor.Teleport(home.Layout.PlayerSpawn);
                    actor.rotation = door.Plan.EntryRotation;
                    home.CameraFollow.RotateYaw(Mathf.DeltaAngle(home.CameraFollow.WalkingYaw, 180f));
                    home.CameraFollow.Snap();
                    Physics.SyncTransforms();
                    yield return null;
                    input.Press(keys.wKey, queueEventOnly: true);
                    for (int i = 0; i < 45; ++i) yield return null;
                    input.Release(keys.wKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(actor.position.z, Is.LessThan(-3.2f), actor.position.ToString("F4"));
                    Assert.That(interactor.ActiveInteractable, Is.SameAs(home.Exit),
                        $"At {actor.position:F4} input {interactor.InputEnabled}, claimed {interactor.InteractKeyClaimed}, " +
                        $"phase {home.AnimatedInteraction.Phase}, prompt {home.InteractionPrompt.PromptKey}");
                }

                IEnumerator PressE()
                {
                    input.Press(keys.eKey, queueEventOnly: true);
                    yield return null;
                    input.Release(keys.eKey, queueEventOnly: true);
                    yield return null;
                }

                IEnumerator Until(Func<bool> ready, string step)
                {
                    for (int i = 0; i < 900 && !ready(); ++i) yield return null;
                    Assert.That(ready(), Is.True, $"{step} at {actor.position:F4}, {home.InteractionPrompt.PromptKey}");
                }

                IEnumerator FinishTransition(string scene)
                {
                    float deadline = Time.realtimeSinceStartup + 60f;
                    while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                    Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(scene));
                }
            }
            finally
            {
                Time.captureDeltaTime = delta;
                GameInput.HandleApplicationFocus(focused);
                input.TearDown();
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest]
        public IEnumerator HomePeephole_QLooksAndReturns_EOpens()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                GameCursor.SetApplicationFocused(true);
                var camera = home.CameraFollow.Camera;
                var player = home.Player;
                var eye = home.Exit.Peephole;
                var head = player.GameObject.GetComponentInChildren<Player3DAssetRegistry>().Anchors.Head;
                var leftEye = head.Find("face.eye.L");
                var rightEye = head.Find("face.eye.R");
                var probe = eye.gameObject.AddComponent<PeepholePoseProbe>();
                var door = home.Room.Find("Home Entrance Door/Home Exit Door");
                var glass = door.parent.Find("Home Entry Door Peephole/Eyepiece Glass").GetComponent<Renderer>();
                Assert.That(glass.enabled && glass.gameObject.activeInHierarchy, Is.True);
                Assert.That(Vector3.Distance(glass.bounds.center, eye.LensPoint), Is.LessThan(.003f));
                var closed = door.rotation;
                var dock = home.Exit.GetComponent<PlayerDoorActionTarget>().Plan;
                player.Motor.Teleport(dock.EntryRootPosition + Vector3.forward * .65f);
                player.GameObject.transform.rotation = dock.EntryRotation;
                Physics.SyncTransforms();
                home.CameraFollow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, 180f));
                home.CameraFollow.Snap();
                yield return null;
                yield return null;
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.Exit));
                Assert.That(home.InteractionPrompt.GetDisplayedTextAt(Time.unscaledTime),
                    Is.EqualTo("E — выйти в подъезд / Q — глазок"));
                float far = camera.farClipPlane;
                float dryGain = ReadMix(HomeToiletUnderwaterEffect.GainParameter);
                float dryCutoff = ReadMix(HomeToiletUnderwaterEffect.CutoffParameter);
                Capture("approach");

                var clothes = player.GameObject.GetComponentInChildren<PlayerWardrobe>();
                var doorAction = player.GameObject.GetComponent<PlayerDoorActionController>();
                var work = HeroOutfit.Workwear;
                void Wear(HeroOutfit outfit)
                {
                    GameSessionState.Outfit = outfit;
                    clothes.RestoreSessionWhenAvailable();
                }

                IEnumerator RefuseExit(HeroOutfit outfit, string prompt)
                {
                    Wear(outfit);
                    yield return null;
                    Assert.That(home.InteractionPrompt.GetDisplayedTextAt(Time.unscaledTime), Is.EqualTo(prompt));
                    input.Press(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    input.Release(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(SceneTransitionService.IsTransitioning || doorAction.IsPlaying, Is.False);
                    Assert.That(door.rotation, Is.EqualTo(closed));
                    Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                    Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.Exit));
                }

                for (int pass = 0; pass < 3; pass++)
                {
                    if (pass == 2)
                    {
                        GameSessionState.CommitHomeSleepAppearance();
                        yield return RefuseExit(new HeroOutfit(null, null, null, null, slippers: true),
                            "Оденьтесь у шкафа / Q — глазок");
                    }
                    input.Press(keyboard.qKey, queueEventOnly: true);
                    int step = 0;
                    Vector3 left = default, right = default;
                    probe.Sample = () =>
                    {
                        left = leftEye.position;
                        right = rightEye.position;
                        var action = home.AnimatedInteraction;
                        if (eye.Viewing) return;
                        if (step == 0 && action.Phase == PlayerAnimatedInteractionPhase.Entering && action.PhaseProgress > .36f ||
                            step == 1 && eye.Braced ||
                            step == 2 && action.Phase == PlayerAnimatedInteractionPhase.Looping)
                        {
                            if (pass == 0) Capture("reach-" + step);
                            ++step;
                        }
                    };
                    for (int frame = 0; frame < 180 && !eye.Viewing; ++frame) yield return null;
                    input.Release(keyboard.qKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(eye.Viewing && home.InteractionPrompt.IsHeldBy(eye), Is.True);
                    Assert.That(step, Is.EqualTo(3), "Both palms must plant before the view changes");
                    Assert.That(eye.Braced, Is.True);
                    Assert.That(Vector3.Distance(player.Motor.transform.position,
                        eye.Dock + Vector3.up * PlayerFactory.GroundedRootOffset), Is.LessThan(.03f));
                    Assert.That(Vector3.Distance(left, eye.LensPoint), Is.LessThan(.018f),
                        $"Left eye {left:F4}, lens {eye.LensPoint:F4}");
                    Assert.That(Vector3.Distance(right, eye.LensPoint), Is.GreaterThan(.06f));
                    Assert.That(player.Motor.InputEnabled || player.Interactor.InputEnabled, Is.False);
                    Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                    Assert.That(door.rotation, Is.EqualTo(closed));
                    var landing = home.transform.Find("Peephole Landing/Apartment Stairwell");
                    Assert.That(landing.Find("Corrupted Cat Stone Relief") != null, Is.EqualTo(pass == 2));
                    Assert.That(landing.Find("Stairwell Labyrinth"), Is.Null);
                    Assert.That(camera.transform.forward.x, Is.LessThan(-.95f));
                    Assert.That(home.CameraFollow.PeepholeLook, Is.EqualTo(Vector2.zero));
                    Assert.That(camera.fieldOfView, Is.EqualTo(128f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.GreaterThan(dryGain - 1f));
                    if (pass != 1) Capture(pass == 0 ? "landing" : "after-sleep");

                    var centre = camera.transform.rotation;
                    var pivot = camera.transform.position;
                    float sign = pass == 1 ? -1f : 1f;
                    input.Set(mouse.delta, new Vector2(480f, -320f) * sign, queueEventOnly: true);
                    yield return null;
                    Assert.That(Quaternion.Angle(centre, camera.transform.rotation), Is.InRange(.1f, 14f));
                    for (int frame = 0; frame < 16; frame++) yield return null;
                    var angles = camera.transform.eulerAngles;
                    Assert.That(Mathf.DeltaAngle(centre.eulerAngles.y, angles.y), Is.EqualTo(sign * 14f).Within(.15f));
                    Assert.That(Mathf.DeltaAngle(centre.eulerAngles.x, angles.x), Is.EqualTo(sign * 9f).Within(.15f));
                    Assert.That(camera.transform.position, Is.EqualTo(pivot));
                    Assert.That(eye.Braced, Is.True);
                    Assert.That(Vector3.Distance(left, eye.LensPoint), Is.LessThan(.018f));
                    Assert.That(door.rotation, Is.EqualTo(closed));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.InRange(dryGain - 8f, dryGain - 1f));
                    for (int frame = 0; frame < 12; frame++) yield return null;
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain - 9f).Within(.1f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(2400f).Within(1f));
                    Capture(pass == 0 ? "stairs" : pass == 1 ? "ceiling" : "after-sleep-stairs");

                    input.Press(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    input.Release(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(eye.Viewing, Is.True);
                    probe.Sample = null;
                    if (pass == 1)
                    {
                        eye.enabled = false;
                        eye.enabled = true;
                    }
                    else
                    {
                        input.Press(keyboard.qKey, queueEventOnly: true);
                        yield return null;
                        input.Release(keyboard.qKey, queueEventOnly: true);
                        for (int frame = 0; frame < 3; frame++) yield return null;
                        if (pass == 0) probe.Sample = () => Capture("withdraw");
                        yield return null;
                        probe.Sample = null;
                        Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.InRange(dryGain - 8f, dryGain - 1f));
                    }
                    for (int frame = 0; frame < 90 && !player.Interactor.InputEnabled; ++frame) yield return null;
                    yield return null;
                    Assert.That(eye.Viewing || home.InteractionPrompt.HasHeldPage || BarMinigameModalLock.IsAnyLocked, Is.False);
                    Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                    Assert.That(camera.farClipPlane, Is.EqualTo(far));
                    Assert.That(home.CameraFollow.PeepholeLook, Is.Null);
                    Assert.That(eye.Braced, Is.False);
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain).Within(.1f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(dryCutoff).Within(1f));
                    Assert.That(camera.transform.position.y, Is.GreaterThan(0f));
                    Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.Exit));
                }

                Assert.That(GameSessionState.TrySetDebugGameDay(2), Is.True);
                yield return RefuseExit(new HeroOutfit(work.Jacket, work.Shirt, null, work.Boots),
                    "Наденьте штаны / Q — глазок");
                yield return RefuseExit(new HeroOutfit(null, null, work.Trousers, work.Boots),
                    "Наденьте футболку или куртку / Q — глазок");
                Wear(new HeroOutfit(work.Jacket, null, work.Trousers, null));
                Assert.That(home.Exit.PromptKey, Is.EqualTo("interaction.apartment_door"));
                Wear(new HeroOutfit(null, work.Shirt, work.Trousers, null, slippers: true));
                yield return null;
                Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo("interaction.apartment_door"));
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                Assert.That(SceneTransitionService.IsTransitioning, Is.True);
                for (int frame = 0; frame < 900 && SceneTransitionService.IsTransitioning; ++frame) yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.StairwellInterior));
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);

                void Capture(string name)
                {
                    if (Environment.GetEnvironmentVariable("BP_PEEPHOLE_FRAMES") != "1") return;
                    Assert.That(AudioListener.volume, Is.Zero);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "Tooling/Peephole", name);
                }
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                GameCursor.SetApplicationFocused(focused);
                input.TearDown();
                GameSessionState.BeginNewGame();
            }
        }
    }
}
