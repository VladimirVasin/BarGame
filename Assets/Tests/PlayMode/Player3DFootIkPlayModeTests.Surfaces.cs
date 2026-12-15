using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class Player3DFootIkPlayModeTests
    {
        [UnityTest, Category("HeroSurfaceContact"), Timeout(120000)]
        public IEnumerator SurfaceContact_WalkRailAndSprintUseTheVisiblePalm()
        {
            var input = new InputTestFixture();
            bool focus = GameInput.MovementFocused;
            var camera = cameraObject.GetComponent<Camera>();
            cameraObject.AddComponent<PlayerCameraFollow>().Initialize(camera, playerObject.transform, false);
            groundObject.transform.localScale = new Vector3(12f, .2f, 80f);
            var lane = new GameObject("Hand contact course");
            var side = Box(new Vector3(.53f, 1.15f, 8.5f), new Vector3(.14f, 2.3f, 3.6f));
            var sill = Box(new Vector3(-.53f, .48f, 13f), new Vector3(.18f, .96f, 3.2f));
            var rail = Box(new Vector3(.435f, 1.01f, 17.25f), new Vector3(.094f, .094f, 3.5f));
            rail.GetComponent<Collider>().enabled = false;
            rail.transform.rotation = Quaternion.Euler(-7f, 0, 0);
            StairwellHandrail.Bind(rail.transform, true);
            Box(new Vector3(-.55f, 1.2f, 21f), new Vector3(.15f, 2.4f, 2.4f)).GetComponent<Collider>().isTrigger = true;
            var front = Box(new Vector3(0f, 1.2f, 30.1f), new Vector3(8f, 2.4f, .2f));
            Physics.SyncTransforms();
            bool record = System.Environment.GetEnvironmentVariable("BARGAME_SURFACE_TAKE") == "1" &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            var grips = registry.GetComponent<NpcHandPose>();
            var late = playerObject.AddComponent<PlayerRecoveryPresentationProbe>();
            var root = playerObject.transform;
            int wall = 0, parapet = 0, slope = 0, both = 0, after = 0, shot = 0;
            bool tucked = false, withdrawn = false, released = false, anticipated = false, skipped = true;
            bool reserved = false, yielded = false, respectedGrip = true;
            bool elbowBelowShoulder = true;
            float worstGap = 0, worstFinger = 0, worstBend = 0, facing = 1f;
            Vector3? fixedPalm = null;
            float drift = 0f;
            input.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                player.Motor.enabled = true;
                if (record)
                {
                    Assert.That(AudioListener.volume, Is.Zero);
                    var light = new GameObject("Contact key").AddComponent<Light>();
                    light.transform.SetParent(lane.transform, false);
                    light.type = LightType.Directional;
                    light.intensity = 1.65f;
                    light.transform.rotation = Quaternion.Euler(45f, 162f, 0f);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.32f, .37f, .41f);
                }
                for (int i = 0; i < 6; ++i) yield return null;
                for (int i = 0; i < 1100; ++i)
                {
                    float z = root.position.z;
                    if (!reserved && !yielded && z > 13.7f)
                    {
                        Assert.That(grips.TryCaptureGrip(lane, true, NpcHandGripKind.Cylindrical, true));
                        Assert.That(grips.SetOwnedGrip(lane, true, .7f));
                        reserved = true;
                    }
                    if (reserved && z > 14.7f)
                    {
                        Assert.That(grips.ReleaseGrip(lane, true));
                        reserved = false;
                        yielded = true;
                    }
                    if (z > 29.55f) ++after;
                    if (after > 110) break;
                    InputSystem.QueueStateEvent(keyboard, after > 8 ? default(KeyboardState) :
                        z >= 20f ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState(Key.W));
                    late.Sample = Sample;
                    yield return null;
                }
                Debug.Log($"Surface motion wall={wall} low={parapet} incline={slope} both={both} " +
                    $"gap={worstGap*1000:F2}mm fingers={worstFinger*1000:F2}mm wrist={worstBend:F1} " +
                    $"alignment={facing:F3} drift={drift*1000:F2}mm, tucked={tucked} out={withdrawn} " +
                    $"release={released} approach={anticipated} skip={skipped} yielded={yielded} end={root.position.z:F2}");
                Assert.That(tucked && withdrawn && released && skipped && anticipated && yielded, Is.True);
                Assert.That(respectedGrip, Is.True, "An exclusive hand pose supersedes contact");
                Assert.That(elbowBelowShoulder, Is.True, "The elbow stays down as the wrist leaves the rail");
                Assert.That(wall, Is.GreaterThan(30));
                Assert.That(parapet, Is.GreaterThan(30));
                Assert.That(slope, Is.GreaterThan(30));
                Assert.That(both, Is.GreaterThan(10));
                Assert.That(facing, Is.GreaterThan(.97f));
                Assert.That(worstGap, Is.LessThan(.005f), "Visible palm to surface");
                Assert.That(worstFinger, Is.LessThan(.003f), "Digit penetration");
                Assert.That(worstBend, Is.LessThan(83f));
                Assert.That(drift, Is.LessThan(.005f));
                Assert.That(presentation.BalancePose.WallReach.Active, Is.False);
            }
            finally
            {
                late.Sample = null;
                if (reserved) grips.ReleaseGrip(lane, true);
                Object.Destroy(lane);
                input.TearDown();
                GameInput.HandleApplicationFocus(focus);
            }

            GameObject Box(Vector3 position, Vector3 size)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.transform.SetParent(lane.transform, false);
                box.transform.position = position;
                box.transform.localScale = size;
                return box;
            }

            void Sample()
            {
                float z = root.position.z;
                var reach = presentation.BalancePose.WallReach;
                var other = presentation.BalancePose.SecondReach;
                if (reserved) respectedGrip &= !presentation.BalancePose.SurfaceHand(false).Active &&
                    Mathf.Abs(grips.LeftGripWeight - .7f) < .001f;
                if (z > 6f && z < 6.4f) tucked |= presentation.PocketFill(false) > .8f;
                if (z > 10.95f && z < 11.15f) released |= !reach.Active;
                if (z > 18.95f && z < 19.55f)
                    foreach (var binding in grips.Hands)
                        if (!binding.IsLeft)
                            elbowBelowShoulder &= binding.Hand.parent.position.y <= binding.Hand.parent.parent.position.y;
                if (z > 20.1f && z < 22f) skipped &= !reach.Active;
                if (z > 27f && z < 29.52f && reach.Gesture == SurfaceGesture.Brace) anticipated = true;
                if (reach.Weight > .999f)
                {
                    if (reach.Gesture == SurfaceGesture.Brush && reach.RightHand)
                    {
                        ++wall;
                        withdrawn |= presentation.PocketFill(false) < .01f && presentation.PocketFill(true) > .8f;
                    }
                    if (reach.Gesture == SurfaceGesture.Rail && !reach.RightHand && reach.Curl == 0f) ++parapet;
                    if (reach.Gesture == SurfaceGesture.Rail && reach.RightHand && reach.Curl > 0f &&
                        reach.WorldNormal.z < -.05f) ++slope;
                    if (other.Weight > .999f && reach.Gesture == SurfaceGesture.Brace) ++both;
                    Measure(reach);
                    if (other.Weight > .999f) Measure(other);
                }
                if (!record || z < 6f || z > 20f && z < 28f || Time.frameCount % 2 != 0) return;
                var original = new Pose(camera.transform.position, camera.transform.rotation);
                float fov = camera.fieldOfView;
                try
                {
                    Vector3 offset = z > 27f ? new Vector3(1.95f, .25f, -.72f) :
                        new Vector3(z > 10.8f && z < 15f ? -.24f : .24f, .43f, 2.1f);
                    Vector3 centre = root.position + Vector3.up * 1.13f;
                    camera.transform.SetPositionAndRotation(centre + offset, Quaternion.LookRotation(-offset));
                    camera.fieldOfView = 39f;
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "HeroSurface", $"hand-{shot++:D4}", 448, 352);
                }
                finally
                {
                    camera.transform.SetPositionAndRotation(original.position, original.rotation);
                    camera.fieldOfView = fov;
                }
            }

            void Measure(PlayerWallReachPose pose)
            {
                // Measure against the actual box faces independently of the
                // probe. A misplaced IK target must not move the test plane.
                var (surface, localNormal) = pose.Gesture switch
                {
                    SurfaceGesture.Brush => (side, Vector3.left),
                    SurfaceGesture.Brace => (front, Vector3.back),
                    _ => (pose.RightHand ? rail : sill, Vector3.up)
                };
                Vector3 normal = surface.transform.TransformDirection(localNormal);
                Vector3 point = surface.transform.TransformPoint(localNormal * .5f);
                foreach (var binding in grips.Hands)
                {
                    if (binding.IsLeft == pose.RightHand) continue;
                    var hand = binding.Hand;
                    Vector3 finger = grips.AnatomicalFingerDirection(binding.IsLeft);
                    float bend = Vector3.Angle(hand.position - hand.parent.position, finger);
                    if (bend > worstBend && bend > 80f)
                        Debug.Log($"High bend {pose.Gesture} {root.position.z:F3} {bend:F1}");
                    worstBend = Mathf.Max(worstBend, bend);
                    facing = Mathf.Min(facing, Vector3.Dot(grips.AnatomicalPalmNormal(binding.IsLeft), -normal));
                    if (pose.Gesture == SurfaceGesture.Brace && pose.RightHand && after > 10)
                    {
                        fixedPalm ??= hand.position;
                        drift = Mathf.Max(drift, Vector3.Distance(fixedPalm.Value, hand.position));
                    }
                    foreach (var skin in binding.Renderers)
                    {
                        if (!skin.enabled || !skin.name.StartsWith("GEO_")) continue;
                        // As for the boots, remove the imported rig scale
                        // before TransformPoint reapplies it in world space.
                        skin.BakeMesh(bakedFootMesh, true);
                        bakedFootMesh.GetVertices(bakedFootVertices);
                        float gap = float.PositiveInfinity;
                        foreach (var p in bakedFootVertices)
                            gap = Mathf.Min(gap, Vector3.Dot(skin.transform.TransformPoint(p) - point, normal));
                        if (skin.name.StartsWith("GEO_Hand"))
                        {
                            if (Mathf.Abs(gap) > Mathf.Max(worstGap, .004f))
                                Debug.Log($"Palm gap {pose.Gesture} {root.position.z:F3} {gap*1000:F2}mm");
                            worstGap = Mathf.Max(worstGap, Mathf.Abs(gap));
                        }
                        else worstFinger = Mathf.Max(worstFinger, -gap);
                    }
                }
            }
        }
    }
}
