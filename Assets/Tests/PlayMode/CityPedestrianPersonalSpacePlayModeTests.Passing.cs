using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityPedestrianPersonalSpacePlayModeTests
    {
        [UnityTest, Category("HeroPassing")]
        public IEnumerator Passing_SqueezeBetweenTwoWalkersWithoutDisplacingEither()
        {
            Assert.That(CityPedestrianResources.TryInstantiate(CityPedestrianResources.LoadPrefab(archetype),
                pool, out var registry), Is.True);
            var peer = registry.gameObject.AddComponent<CityPedestrianPresentation>();
            peer.Initialize(registry);
            var other = new GameObject("Opposite shoulder").AddComponent<CityPedestrianActor>();
            other.transform.SetParent(root.transform, false);
            other.Initialize(new OpenArea(), CityPedestrianPlanner.AgentRadius);
            SpawnWalker(walker: other, body: peer);
            var motor = player.Motor;
            var hero = player.GameObject.transform;
            camera.gameObject.AddComponent<PlayerCameraFollow>().Initialize(camera, hero, false);
            GameInput.HandleApplicationFocus(true);
            GameInput.ReadMovement();
            personalSpace = new CityPedestrianPersonalSpaceController(hero, new[] { actor, other });
            personalSpace.BindPassing(true);
            try
            {
                // One native controller and one logical body, like the two
                // populations sharing a city pavement.
                actor.gameObject.layer = other.gameObject.layer = CityPedestrianCollision.LayerIndex;
                actor.CharacterController.enabled = other.CharacterController.enabled = false;
                actor.transform.position = WalkerStart - Vector3.right * .78f;
                other.transform.position = WalkerStart + Vector3.right * .78f;
                actor.CharacterController.enabled = true;
                Physics.SyncTransforms();
                motor.Teleport(PlayerStart - Vector3.forward * 3f);
                yield return WaitForPlayerReady();
                bool tucked = false;
                float drift = 0f;
                for (int i = 0; i < 260 && hero.position.z < WalkerStart.z + 1.3f; ++i)
                {
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W));
                    personalSpace.SetTravel(motor.PlanarVelocity);
                    personalSpace.Advance(Step);
                    yield return null;
                    drift = Mathf.Max(drift, Mathf.Abs(hero.position.x - PlayerStart.x));
                    tucked |= motor.Passing.Tight && motor.Passing.Tuck > .65f;
                }
                Assert.That(tucked, Is.True);
                Assert.That(drift, Is.LessThan(.035f));
                Assert.That(hero.position.z, Is.GreaterThan(WalkerStart.z + 1f));
                Assert.That(motor.Passing.Contacts, Is.Zero);
                Assert.That(motor.Passing.Weight, Is.Zero);
            }
            finally
            {
                personalSpace.BindPassing(false);
                other.ReleasePresentation(pool);
                peer.Shutdown();
            }
        }

        [UnityTest, Category("HeroPassing"), Timeout(120000)]
        public IEnumerator Passing_WalkAroundAndBrakeInBlockedSprint()
        {
            bool capture = System.Environment.GetEnvironmentVariable("BP_PASS_TAKE") == "1" &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            int shot = 0;
            var motor = player.Motor;
            var pass = motor.Passing;
            var hero = player.GameObject.transform;
            var grips = ((Player3DCharacterPresentation)player.Visual).Registry.GetComponent<NpcHandPose>();
            var late = player.GameObject.AddComponent<PlayerRecoveryPresentationProbe>();
            camera.gameObject.AddComponent<PlayerCameraFollow>().Initialize(camera, hero, false);
            if (capture)
            {
                Assert.That(AudioListener.volume, Is.Zero);
                var light = new GameObject("Passing key").AddComponent<Light>();
                light.transform.SetParent(root.transform);
                light.type = LightType.Directional;
                light.intensity = 1.65f;
                light.transform.rotation = Quaternion.Euler(45f, 115f, 0f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.31f, .35f, .42f);
            }
            GameInput.HandleApplicationFocus(true);
            GameInput.ReadMovement();
            personalSpace.BindPassing(true);
            actor.gameObject.layer = CityPedestrianCollision.LayerIndex;
            try
            {
                for (int run = 0; run <= 1; ++run)
                {
                    bool sprint = run == 1;
                    if (sprint)
                    {
                        // Narrow enough to forbid assistance on either side.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            wall.transform.SetParent(root.transform);
                            wall.transform.position = GroundOrigin + new Vector3(.58f * side, 1f, -1f);
                            wall.transform.localScale = new Vector3(.10f, 2f, 9f);
                            wall.GetComponent<MeshRenderer>().enabled = false;
                        }
                    }
                    SpawnWalker();
                    actor.CharacterController.enabled = true;
                    motor.Teleport(PlayerStart - Vector3.forward * 8f);
                    hero.rotation = Quaternion.identity;
                    Physics.SyncTransforms();
                    InputSystem.QueueStateEvent(Keyboard.current, default(KeyboardState));
                    yield return WaitForPlayerReady();
                    int contacts = pass.Contacts;
                    float closest = 100f, reach = 0f, lateral = 0f, step = 0f, speed = 0f;
                    float start = 0f, load = 0f, recoil = 0f, sleeveGap = 10f, twist = 0f;
                    int sideChanges = 0, lastSign = 0, stopped = 0;
                    for (int frame = 0; frame < 470; ++frame)
                    {
                        InputSystem.QueueStateEvent(Keyboard.current,
                            sprint ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState(Key.W));
                        personalSpace.SetTravel(motor.PlanarVelocity);
                        personalSpace.Advance(Step);
                        if (!sprint && hero.position.z < GroundOrigin.z - 2f)
                            actor.Advance(Step);
                        else presentation.Advance(Step, false);
                        late.Sample = Sample;
                        yield return null;
                        if (sprint && pass.Contacts > contacts && ++stopped > 48) break;
                        if (!sprint && hero.position.z - actor.Position.z > 1.3f) break;
                    }
                    late.Sample = null;
                    float beyond = hero.position.z - actor.Position.z;
                    Debug.Log($"Passing course sprint={sprint} start={start:F2} gap={closest:F3} side={lateral:F3} " +
                        $"step={step:F2} changes={sideChanges} speed={speed:F2} reach={reach:F2} sleeve={sleeveGap:F3} " +
                        $"twist={twist:F1} contacts={pass.Contacts-contacts} load={load:F2} npc={recoil:F2} end={beyond:F2}");
                    Assert.That(start, Is.GreaterThan(1f), "Anticipate the pass");
                    Assert.That(closest, Is.GreaterThan(.65f), "Capsule separation");
                    Assert.That(sideChanges, Is.LessThanOrEqualTo(1));
                    if (!sprint)
                    {
                        Assert.That(step, Is.GreaterThan(.2f));
                        Assert.That(lateral, Is.GreaterThan(.3f));
                        Assert.That(beyond, Is.GreaterThan(1f), "Clear the walker on held W");
                    }
                    else
                    {
                        Assert.That(speed, Is.GreaterThan(4.5f));
                        Assert.That(pass.Contacts - contacts, Is.EqualTo(1));
                        Assert.That(recoil, Is.GreaterThan(0f));
                        Assert.That(load, Is.GreaterThan(.35f));
                        Assert.That(reach, Is.GreaterThan(.7f));
                        Assert.That(pass.Reach, Is.LessThan(.02f), "Let go even under sustained input");
                        Assert.That(sleeveGap, Is.LessThan(.15f), "Palm near the animated sleeve");
                        Assert.That(beyond, Is.LessThan(0f));
                    }

                    void Sample()
                    {
                        var gap = actor.Position - hero.position;
                        gap.y = 0f;
                        if (start == 0f && pass.Weight > .01f) start = gap.magnitude;
                        closest = Mathf.Min(closest, gap.magnitude);
                        lateral = Mathf.Max(lateral, Mathf.Abs(hero.position.x - GroundOrigin.x));
                        speed = Mathf.Max(speed, motor.PlanarVelocity.magnitude);
                        step = Mathf.Max(step, Mathf.Abs(pass.Step));
                        load = Mathf.Max(load, pass.Impact);
                        recoil = Mathf.Max(recoil, presentation.BrushTime);
                        reach = Mathf.Max(reach, pass.Reach);
                        if (Mathf.Abs(pass.Step) > .15f)
                        {
                            int sign = pass.Step > 0f ? 1 : -1;
                            if (lastSign != 0 && lastSign != sign) sideChanges++;
                            lastSign = sign;
                        }
                        if (pass.Elbow && pass.Reach > .7f && gap.magnitude < .84f)
                        {
                            Vector3 a = pass.Elbow.parent.position;
                            Vector3 arm = pass.Elbow.position - a;
                            foreach (var binding in grips.Hands)
                            {
                                if (binding.IsLeft == pass.RightHand) continue;
                                var hand = binding.Hand;
                                var frame = grips.GetAnatomicalFrame(binding.IsLeft);
                                Vector3 palm = hand.position + hand.rotation * frame.PalmCentreInHand;
                                Vector3 sleeve = a + arm * Mathf.Clamp01(Vector3.Dot(palm-a, arm) / arm.sqrMagnitude);
                                sleeveGap = Mathf.Min(sleeveGap, Vector3.Distance(palm, sleeve));
                                twist = Mathf.Max(twist, Vector3.Angle(hand.position - hand.parent.position,
                                    grips.AnatomicalFingerDirection(binding.IsLeft)));
                            }
                        }
                        if (!capture || gap.magnitude > 2.55f || Time.frameCount % 2 != 0) return;
                        var original = new Pose(camera.transform.position, camera.transform.rotation);
                        float fov = camera.fieldOfView;
                        try
                        {
                            var aim = (hero.position + actor.Position) * .5f + Vector3.up * 1.02f;
                            var offset = new Vector3(pass.RightHand ? 2.75f : -2.75f, .72f, -1.28f);
                            camera.transform.SetPositionAndRotation(aim + offset, Quaternion.LookRotation(-offset));
                            camera.fieldOfView = 41f;
                            AreaCaptureFixture.CaptureCurrentCamera(camera, "HeroPassing", $"pair-{shot++:D4}", 488, 360);
                        }
                        finally
                        {
                            camera.transform.SetPositionAndRotation(original.position, original.rotation);
                            camera.fieldOfView = fov;
                        }
                    }
                }
                actor.ReleasePresentation(pool);
                yield return null;
                yield return null;
                Assert.That(pass.Partner, Is.Null);
                Assert.That(pass.Weight, Is.Zero);
            }
            finally
            {
                late.Sample = null;
                personalSpace.BindPassing(false);
            }
        }
    }
}
