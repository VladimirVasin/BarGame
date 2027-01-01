using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class HomeWardrobeAssetsSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            System.Type.GetType("BarPromenade.Editor.PlayerVodkaGripAssetSetup, BarPromenade.Editor", true)
                .GetMethod("BuildOrThrow", System.Type.EmptyTypes).Invoke(null, null);
#endif
            new HeroAppearanceAssetsSetup().Setup();
            new HomeInteriorCaptureAssetsSetup().Setup();
        }
    }

    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Both hems follow the knees on waking. The lit nightstand blocks the player.")]
        [PrebuildSetup(typeof(HeroAppearanceAssetsSetup))]
        public IEnumerator HomeWakeFit()
        {
            float previousStep = Time.captureDeltaTime;
            var baked = new Mesh();
            GameSessionState.BeginNewGame();
            try
            {
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.DebugSleep);
                GameSessionState.TryStartGameTimeAt(5 * 60 + 3);
                Time.captureDeltaTime = 1f / 30f;
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                yield return WaitHomeBalcony(() => home && home.IsInitialized && home.Bed.OwnsActiveInteraction,
                    "sleeping on sofa");
                Assert.That(AudioListener.volume, Is.Zero);
                Light lamp = home.Atmosphere.BedsideLight;
                Assert.That(lamp.intensity, Is.Positive);
                Assert.That(lamp.shadows, Is.EqualTo(LightShadows.None));
                Assert.That(Vector3.Distance(lamp.transform.position, home.AlarmClock.transform.position),
                    Is.LessThan(lamp.range));
                Assert.That(home.Atmosphere.GetComponentsInChildren<Light>(true), Has.Length.EqualTo(7));

                var rig = ((Player3DCharacterPresentation)home.Player.Visual).Registry;
                var briefs = (SkinnedMeshRenderer)rig.MeshBindings.First(x => x.MeshName == "CLO_Briefs").Renderer;
                Transform Bone(Player3DAnatomicalPart id) => rig.AnatomicalParts.First(p => p.Part == id).Bone;
                void CheckHem(Transform hip, Transform knee, string side)
                {
                    // Compare the actual skinned surfaces between the thigh root and the hem.
                    // Testing just the renderer bounds misses skin emerging between two edges.
                    Vector3 axis = (knee.position - hip.position).normalized;
                    Vector3 centre = Vector3.Lerp(hip.position, knee.position, .29f);
                    Vector3 radial = Vector3.Cross(axis, Vector3.up);
                    if (radial.sqrMagnitude < .01f) radial = Vector3.Cross(axis, Vector3.right);
                    float[] Section(SkinnedMeshRenderer part)
                    {
                        // Keep the imported FBX scale in TransformPoint only.
                        part.BakeMesh(baked, true);
                        var points = baked.vertices.Select(v => part.transform.TransformPoint(v) - centre).ToArray();
                        var indices = baked.triangles;
                        var radii = new float[16];
                        for (int i = 0; i < radii.Length; i++)
                        {
                            Vector3 ray = Quaternion.AngleAxis(360f * i / radii.Length, axis) * radial.normalized;
                            float nearest = float.PositiveInfinity;
                            for (int j = 0; j < indices.Length; j += 3)
                            {
                                if (RayTriangle(Vector3.zero, ray, points[indices[j]],
                                    points[indices[j+1]], points[indices[j+2]], out float distance))
                                    nearest = Mathf.Min(nearest, distance);
                            }
                            radii[i] = nearest;
                        }
                        return radii;
                    }
                    var skin = Section((SkinnedMeshRenderer)rig.MeshBindings.First(x => x.MeshName == "GEO_Thigh." + side).Renderer);
                    var cloth = Section(briefs);
                    for (int i = 0; i < skin.Length; i++)
                        Assert.That(cloth[i] - skin[i], Is.InRange(.001f, .035f),
                            $"{side} hem at {home.AnimatedInteraction.ClipProgress}, ray {i}");
                }

                void CheckBothHems()
                {
                    Assert.That(briefs.enabled, Is.True);
                    CheckHem(Bone(Player3DAnatomicalPart.LeftThigh), Bone(Player3DAnatomicalPart.LeftShin), "L");
                    CheckHem(Bone(Player3DAnatomicalPart.RightThigh), Bone(Player3DAnatomicalPart.RightShin), "R");
                }

                yield return null;
                Camera camera = home.CameraFollow.Camera;
                var print = new MaterialPropertyBlock();
                briefs.GetPropertyBlock(print);
                Assert.That(print.GetTexture("_BaseMap")?.name, Is.EqualTo("PlayerBriefs"));
                Assert.That(briefs.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0));
                var hands = rig.GetComponent<NpcHandPose>();
                var leftHand = Bone(Player3DAnatomicalPart.LeftHand);
                var leftElbow = Bone(Player3DAnatomicalPart.LeftForearm);
                CaptureCurrentCamera(camera, SceneIds.HomeInterior, "wake-rest");
                for (int frame = 0; frame < 165; frame++)
                {
                    yield return null;
                    Vector3 forearm = leftHand.position - leftElbow.position;
                    Assert.That(Vector3.Angle(hands.AnatomicalFingerDirection(true), forearm), Is.LessThan(12f));
                    Assert.That(Vector3.Dot(hands.AnatomicalPalmNormal(true), home.Room.right), Is.GreaterThan(.85f),
                        "Rest the left palm toward the thigh through the shoulder turn.");
                }
                var pose = new Pose(camera.transform.position, camera.transform.rotation);
                try
                {
                    camera.transform.position = rig.Anchors.Pelvis.position + new Vector3(.70f, .49f, .27f);
                    camera.transform.LookAt(Vector3.Lerp(rig.Anchors.Pelvis.position, leftHand.position, .5f));
                    CaptureCurrentCamera(camera, SceneIds.HomeInterior, "wake-wrist");
                    camera.transform.position = home.Room.TransformPoint(new Vector3(-4.67f, 1.37f, -1.34f));
                    camera.transform.LookAt(home.Room.TransformPoint(new Vector3(-6.36f, 1.06f, -1.72f)));
                    CaptureCurrentCamera(camera, SceneIds.HomeInterior, "wake-lamp");
                }
                finally { camera.transform.SetPositionAndRotation(pose.position, pose.rotation); }
                Assert.That(home.Bed.RequestWake(), Is.True);
                foreach (float t in new[] { .33f, .46f, .56f, .72f })
                {
                    yield return WaitHomeBalcony(() => home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting
                        && home.AnimatedInteraction.ClipProgress >= t, "knees over sofa");
                    CaptureCurrentCamera(home.CameraFollow.Camera, SceneIds.HomeInterior, "wake-" + Mathf.RoundToInt(t * 100));
                    CheckBothHems();
                }
                yield return WaitHomeBalcony(() => !home.Bed.OwnsActiveInteraction && home.Player.Motor.InputEnabled,
                    "stand beside sofa");
                CheckBothHems();

                var body = home.Player.Motor.GetComponent<CharacterController>();
                var stand = home.Room.Find("Home Alarm Clock Nightstand").GetComponent<BoxCollider>();
                Assert.That(stand.isTrigger, Is.False);
                Rect footprint = home.AlarmClockPlan.NightstandFootprint;
                Assert.That(stand.bounds.size.x, Is.EqualTo(footprint.width).Within(.002f));
                Assert.That(stand.bounds.size.z, Is.EqualTo(footprint.height).Within(.002f));
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(footprint.xMax + .9f,
                    home.Player.Motor.transform.localPosition.y, footprint.center.y)));
                Physics.SyncTransforms();
                for (int i = 0; i < 24; i++) body.Move(-home.Room.right * .05f);
                Assert.That(body.bounds.min.x, Is.EqualTo(stand.bounds.max.x).Within(body.skinWidth + .015f));
            }
            finally
            {
                Object.Destroy(baked);
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, Explicit("Home wardrobe, dressing, bare arms and rollback on the real rig.")]
        [PrebuildSetup(typeof(HomeWardrobeAssetsSetup))]
        public IEnumerator HomeWardrobeLayers()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keys = InputSystem.AddDevice<Keyboard>();
            GameInput.HandleApplicationFocus(true);
            float delta = Time.captureDeltaTime;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(NewGameStartService.TryStart(NewGameLocation.Home, 12 * 60), Is.True);
                // Async loading can spend thousands of headless frames on IO.
                // Pin the animation clock only after the transition has finished.
                float deadline = Time.realtimeSinceStartup + 60f;
                while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(SceneTransitionService.IsTransitioning, Is.False, "debug home transition");
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.HomeInterior));
                Time.captureDeltaTime = 1f / 30f;
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                Assert.That(home.Arrival, Is.EqualTo(HomeArrivalKind.DebugSleep));
                Assert.That(home.Opening, Is.Null);
                Assert.That(GameSessionState.GameHour, Is.EqualTo(12));
                Assert.That(GameSessionState.Outfit, Is.EqualTo(new HeroOutfit(null, null, null, null, slippers: true)));
                Assert.That(((IPlayerClipPresentation)home.Player.Visual).ActiveClipName, Is.EqualTo("BedSleepLoop"));
                var registry = ((Player3DCharacterPresentation)home.Player.Visual).Registry;
                var clothes = registry.GetComponent<PlayerWardrobe>();
                var cabinet = home.Wardrobe;
                Renderer Part(string name) => registry.MeshBindings.First(x => x.MeshName == name).Renderer;
                Assert.That(clothes.IsEquipped("hero_briefs"));
                Assert.That(Part("CLO_Briefs").enabled);
                Assert.That(Part("CLO_ShirtBody").enabled || Part("CLO_JacketBody").enabled ||
                    Part("CLO_Belt").enabled || !Part("GEO_Foot.L").enabled, Is.False);
                yield return WaitHomeBalcony(() => ReferenceEquals(home.Player.Interactor.ActiveInteractable, home.Bed),
                    "wake prompt");
                Assert.That(home.Bed.PromptKey, Is.EqualTo(HomeBedInteraction.WakePromptKey));
                yield return ScarfFrames(4);
                Photo("sleep");
                input.Press(keys.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.eKey, queueEventOnly: true);
                yield return WaitHomeBalcony(() => home.Player.Motor.InputEnabled &&
                    !home.AnimatedInteraction.IsActive, "wake at home");
                Assert.That(Part("CLO_Briefs").enabled);
                var ink = new MaterialPropertyBlock();
                Part("GEO_Forearm.L").GetPropertyBlock(ink);
                Assert.That(ink.GetTexture("_BaseMap").name, Is.EqualTo("LeftForearmInk"));
                Part("GEO_Forearm.R").GetPropertyBlock(ink);
                Assert.That(ink.GetTexture("_BaseMap")?.name, Is.Not.EqualTo("LeftForearmInk"));
                home.Player.Motor.Teleport(cabinet.transform.TransformPoint(.1f, .06f, 1.40f));
                yield return null;
                yield return WaitHomeBalcony(() => home.Player.Motor.IsGrounded &&
                    ReferenceEquals(home.Player.Interactor.ActiveInteractable, cabinet), "wardrobe prompt");
                yield return null;
                Assert.That(cabinet.CanInteract(home.Player.Interactor));
                input.Press(keys.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.eKey, queueEventOnly: true);
                yield return WaitHomeBalcony(() => cabinet.IsOpen, "wardrobe entry");
                yield return ScarfFrames(20);
                void Photo(string name) => CaptureCurrentCamera(Camera.main, "WardrobeReview", name, 1280, 720);
                var visual = (Player3DCharacterPresentation)home.Player.Visual;
                Assert.That(visual.FittingWeight, Is.EqualTo(1f).Within(.001f));
                Assert.That(visual.Layer.SoleClearance, Is.Zero);
                var actor = home.Player.GameObject.GetComponent<CombatActor>();
                var pistol = actor.CarriedWeapon(CombatWeaponId.Pistol);
                Assert.That(pistol.GetComponentsInChildren<Renderer>(true).All(r => r.forceRenderingOff));
                var review = home.Player.GameObject.AddComponent<WatchLateCapture>();
                var body = home.Player.GameObject.transform;
                var facing = body.rotation;
                foreach (int angle in new[] { 0, 45, 90, 180 })
                {
                    review.Pending = () =>
                    {
                        body.rotation = facing * Quaternion.Euler(0, angle, 0);
                        try { Photo(angle == 0 ? "base" : "body-" + angle); }
                        finally { body.rotation = facing; }
                    };
                    yield return WaitHomeBalcony(() => review.Pending == null, "fitting view");
                }
                var appearance = registry.GetComponent<PlayerCorruptionAppearance>();
                for (int level = 2; level <= HeroCorruptionRules.LastLevel; level++)
                {
                    Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(level), Is.True);
                    yield return WaitHomeBalcony(() => appearance.AppliedLevel == level, "fitting stage");
                    foreach (string name in new[] { "GEO_Torso", "GEO_UpperArm.L", "GEO_Shin.R" })
                    {
                        var skin = (SkinnedMeshRenderer)Part(name);
                        int shape = CharacterJointDeformation.FindShape(skin.sharedMesh, "HeroCorruption");
                        Assert.That(shape, Is.GreaterThanOrEqualTo(0), name);
                        Assert.That(skin.GetBlendShapeWeight(shape), Is.GreaterThan(0), name);
                    }
                    if (level == 4 || level == 7)
                    {
                        review.Pending = () => Photo("stage-" + level);
                        yield return WaitHomeBalcony(() => review.Pending == null, "posed stage");
                    }
                }
                var twin = HomeMirrorHeroTwin.TryCreate(registry, home.transform,
                    home.transform, "Wardrobe mirror proof", 0);
                Assert.That(twin, Is.Not.Null);
                try
                {
                    twin.Registry.gameObject.SetActive(true);
                    twin.Sync();
                    AssertHeroCorruptionCopy(registry, twin.Registry, "Fitting mirror", 7);
                }
                finally { twin.Destroy(); }
                Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(1), Is.True);
                yield return WaitHomeBalcony(() => appearance.AppliedLevel == 1, "restore stage");
                input.Press(keys.rightArrowKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.rightArrowKey, queueEventOnly: true);
                yield return null;
                Assert.That(clothes.IsEquipped("hero_jacket"));
                Assert.That(GameSessionState.Outfit.Jacket, Is.Null);
                for (int i = 0; i < 16; i++)
                {
                    bool jacket = (i & 1) != 0, shirt = (i & 2) != 0;
                    bool trousers = (i & 4) != 0, boots = (i & 8) != 0;
                    cabinet.SetPreview(new HeroOutfit(jacket ? "hero_jacket" : null, shirt ? "hero_shirt" : null,
                        trousers ? "hero_trousers" : null, boots ? "hero_boots" : null));
                    yield return null;
                    Assert.That(Part("CLO_Briefs").enabled, Is.EqualTo(!trousers));
                    Assert.That(Part("CLO_Belt").enabled, Is.EqualTo(trousers));
                    Assert.That(Part("CLO_ShirtSleeve.L").enabled, Is.EqualTo(shirt && !jacket));
                    Assert.That(Part("GEO_Forearm.L").enabled, Is.EqualTo(!jacket));
                    Assert.That(Part("GEO_Torso").enabled, Is.EqualTo(!shirt));
                    Assert.That(Part("GEO_Shoulder.L").enabled, Is.EqualTo(!shirt && !jacket));
                    Assert.That(Part("GEO_Foot.R").enabled, Is.EqualTo(!boots));
                    Assert.That(Part("GEO_Pelvis").enabled, Is.False);
                    if (i == 1 || i == 2 || i == 15)
                    {
                        int outfit = i;
                        review.Pending = () => Photo("set-" + outfit);
                        yield return WaitHomeBalcony(() => review.Pending == null, "posed clothing");
                    }
                    if (i == 2)
                    {
                        Camera camera = Camera.main;
                        var target = Part("GEO_Forearm.L").bounds.center;
                        camera.transform.position = target + new Vector3(.4f, .06f, .42f);
                        camera.transform.LookAt(target);
                        camera.fieldOfView = 35;
                        Photo("ink");
                        camera.transform.position = target + new Vector3(-.48f, .02f, .22f);
                        camera.transform.LookAt(target);
                        Photo("outside");
                    }
                }
                Object.Destroy(review);
                input.Press(keys.escapeKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.escapeKey, queueEventOnly: true);
                yield return WaitHomeBalcony(() => !cabinet.IsActive, "cancel");
                Assert.That(Part("CLO_Briefs").enabled);
                Assert.That(home.Player.Motor.InputEnabled);
                Assert.That(visual.FittingWeight, Is.Zero);
                var bath = Player3DBathingAppearance.Apply(registry);
                Assert.That(Part("GEO_Pelvis").enabled);
                Assert.That(Part("CLO_Briefs").enabled, Is.False);
                bath.Restore();
                Assert.That(Part("CLO_Briefs").enabled);
                var seated = home.Player.GameObject.AddComponent<HomeToiletSeatedAppearance>();
                seated.Initialize(home);
                Assert.That(seated.Begin(), Is.True);
                seated.Present(.5f);
                seated.End();
                Object.Destroy(seated);
                Assert.That(Part("CLO_Briefs").enabled);
                yield return null;
                var watch = home.Player.GameObject.GetComponent<PlayerWatchController>();
                input.Press(keys.hKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.hKey, queueEventOnly: true);
                yield return WaitHomeBalcony(() => watch.IsOpen, "bare wrist watch");
                Assert.That(watch.CuffAmount, Is.Zero);
                // Update restores the base pose before the gesture is solved again in LateUpdate.
                var capture = home.Player.GameObject.AddComponent<WatchLateCapture>();
                capture.Pending = () => Photo("watch");
                yield return WaitHomeBalcony(() => capture.Pending == null, "posed wrist");
                Object.Destroy(capture);
                input.Press(keys.hKey, queueEventOnly: true);
                yield return null;
                input.Release(keys.hKey, queueEventOnly: true);
                yield return WaitHomeBalcony(() => home.Player.Motor.InputEnabled, "lower wrist");
                cabinet.Interact(home.Player.Interactor);
                yield return WaitHomeBalcony(() => cabinet.IsOpen, "reopen");
                cabinet.SetPreview(new HeroOutfit(null, "hero_shirt", "hero_trousers", null));
                cabinet.Close(true);
                yield return WaitHomeBalcony(() => !cabinet.IsActive, "confirm");
                GameSessionState.CommitHomeSleepAppearance();
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                Assert.That(GameSessionState.Outfit.Shirt, Is.EqualTo("hero_shirt"));
                var checkpoint = GameSessionState.CaptureCheckpoint();
                GameSessionState.Outfit = default;
                GameSessionState.RestoreCheckpoint(checkpoint);
                Assert.That(GameSessionState.Outfit.Trousers, Is.EqualTo("hero_trousers"));
                Assert.That(GameSessionState.Outfit.Boots, Is.Null);
            }
            finally
            {
                input.TearDown();
                Time.captureDeltaTime = delta;
                GameSessionState.BeginNewGame();
            }
        }
    }
}
