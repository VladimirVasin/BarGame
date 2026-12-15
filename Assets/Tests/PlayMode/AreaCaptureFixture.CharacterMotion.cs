using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Category("HeroGait"), Explicit("Compare travelling poses, free gestures and contact ownership on the production rigs.")]
        public IEnumerator CharacterMotion_MovingCastAndHandOff()
        {
            var stage = new GameObject("Character motion stage");
            var actors = new CityPedestrianPresentation[2];
            float oldDelta = Time.captureDeltaTime;
            bool fog = RenderSettings.fog;
            var ambient = RenderSettings.ambientMode;
            Color light = RenderSettings.ambientLight;
            const float dt = 1f / 30f;
            try
            {
                Time.captureDeltaTime = dt;
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.gray;
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetParent(stage.transform);
                floor.transform.localScale = new Vector3(20f, .2f, 30f);
                floor.transform.position = -.1f * Vector3.up;
                var camera = new GameObject("Movement camera").AddComponent<Camera>();
                camera.transform.SetParent(stage.transform);
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.12f, .14f, .16f);
                camera.fieldOfView = 36f;
                var key = new GameObject("Movement key").AddComponent<Light>();
                key.transform.SetParent(stage.transform);
                key.type = LightType.Directional;
                key.transform.rotation = Quaternion.Euler(43f, 148f, 0f);
                key.intensity = 1.4f;
                Physics.SyncTransforms();
                var player = PlayerFactory.Create(null, Vector3.up * PlayerFactory.GroundedRootOffset, camera, null, null);
                player.GameObject.transform.SetParent(stage.transform, true);
                player.Motor.enabled = false;
                var hero = (Player3DCharacterPresentation)player.Visual;
                hero.Registry.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var population = DefaultNpcPopulation.GetAssignments();
                Assert.That(population.Where(a => a.Posture != ResidentPosture.Authored)
                    .Select(a => a.Gait).Distinct().Count(), Is.EqualTo(8));
                for (int i = 0; i < actors.Length; ++i)
                {
                    string id = DefaultNpcPopulation.PedestrianId(i == 0 ? 0 : 14);
                    var rig = CityPedestrianDefaultNpcBody.Create(stage.transform, id, null);
                    rig.transform.position = Vector3.right * (i == 0 ? -1.2f : 1.2f);
                    var actor = actors[i] = rig.gameObject.AddComponent<CityPedestrianPresentation>();
                    actor.Initialize(rig);
                    rig.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    actor.ConfigureCycle(1f, .23f * i);
                    actor.SetStreetDetail(4f, false);
                    Assert.That(rig.GetComponent<CityPedestrianDefaultNpcBody>().Character.Gait,
                        Is.EqualTo(population.Single(a => a.CharacterId == id).Gait));
                }
                yield return null;
                Assert.That(AudioListener.volume, Is.Zero);
                Frame("rest");
                hero.SetMotion(new PlayerMotionSample(Vector3.forward * 2.6f, 2.6f, 0f));
                for (int i = 0; i < 54; ++i)
                {
                    player.GameObject.transform.position += Vector3.forward * (2.6f * dt);
                    foreach (var actor in actors)
                    {
                        Vector3 step = Vector3.forward * (.82f * dt);
                        actor.transform.position += step;
                        actor.AdvanceTravelled(dt, true, step);
                    }
                    yield return null;
                    hero.ReapplyLatePresentationPose();
                    if (i == 18 || i == 29) Frame("stride-" + i);
                    if (i == 44) Frame("side", true);
                }
                hero.SetMotion(PlayerMotionSample.Stationary);
                for (int i = 0; i < 30; ++i) yield return null;
                var hand = hero.Registry.Anchors.RightGrip;
                var grips = hero.Registry.GetComponent<NpcHandPose>();
                Assert.That(hero.Registry.TryGetPart(Player3DAnatomicalPart.RightUpperArm, out var upper), Is.True);
                Assert.That(hero.Registry.TryGetPart(Player3DAnatomicalPart.RightForearm, out var lower), Is.True);
                Assert.That(hero.Registry.TryGetPart(Player3DAnatomicalPart.RightHand, out var wrist), Is.True);
                float restHeight = hand.position.y;
                float maxBend = 0f, maxFold = 0f;
                int observed = 0;
                int all = (1 << System.Enum.GetValues(typeof(RestGesture)).Length) - 1;
                for (int i = 0; i < 4000 && observed != all; ++i)
                {
                    hero.SettleLatePresentationPose(.09f);
                    RestGesture gesture = hero.CurrentRestGesture;
                    int flag = 1 << (int)gesture;
                    if ((observed & flag) != 0) continue;
                    if (gesture is RestGesture.Chin or RestGesture.RubNose or RestGesture.ScratchNape)
                    {
                        if (hero.RestGestureWeight <= .001f) continue;
                        int frame = 0;
                        bool touched = false;
                        while (hero.RestGestureWeight > .001f && frame < 120)
                        {
                            yield return null;
                            hero.ReapplyLatePresentationPose();
                            Vector3 forearm = wrist.Bone.position - lower.Bone.position;
                            maxBend = Mathf.Max(maxBend, Vector3.Angle(forearm, grips.AnatomicalFingerDirection(false)));
                            maxFold = Mathf.Max(maxFold, Vector3.Angle(lower.Bone.position - upper.Bone.position, forearm));
                            if (hero.RestGestureWeight > .99f && !touched)
                            {
                                touched = true;
                                Assert.That(hand.position.y - restHeight, Is.GreaterThan(.14f), gesture.ToString());
                                Frame(gesture.ToString(), true);
                            }
                            Vector3 centre = hero.Registry.Anchors.Head.position - Vector3.up * .12f;
                            var offset = new Vector3(.95f, .075f, gesture == RestGesture.ScratchNape ? -.72f : .34f);
                            camera.transform.SetPositionAndRotation(centre + offset, Quaternion.LookRotation(-offset));
                            CaptureCurrentCamera(camera, "CharacterMotion", $"{gesture}-{frame++:D3}", 448, 352);
                        }
                        Assert.That(touched, Is.True, gesture.ToString());
                        observed |= flag;
                        continue;
                    }
                    if (hero.RestGestureWeight < .99f) continue;
                    // Skinning can reuse a mesh for every Camera.Render in one
                    // frame. Advance the actual rig and inspect the hand as well.
                    yield return null;
                    hero.ReapplyLatePresentationPose();
                    Assert.That(hero.CurrentRestGesture, Is.EqualTo(gesture));
                    Frame(gesture.ToString(), true);
                    if (gesture is RestGesture.LookBackLeft or RestGesture.LookBackRight)
                    {
                        Assert.That(hero.TryGetSightline(out var gaze), Is.True);
                        float sign = gesture == RestGesture.LookBackLeft ? -1f : 1f;
                        Assert.That(gaze.direction.x * sign, Is.GreaterThan(.55f), gesture.ToString());
                    }
                    Assert.That(hero.PocketWeight, Is.Zero);
                    if (gesture == RestGesture.Cuff || gesture == RestGesture.Hands ||
                        gesture == RestGesture.Collar)
                        Assert.That(hand.position.y - restHeight, Is.GreaterThan(.14f), gesture.ToString());
                    observed |= flag;
                }
                Assert.That(observed, Is.EqualTo(all));
                Debug.Log($"Rest contacts: wrist {maxBend:F1} degrees, elbow {maxFold:F1} degrees.");
                Assert.That(maxBend, Is.LessThan(40f), "Wrist must follow the forearm through entry and withdrawal");
                Assert.That(maxFold, Is.LessThan(155f), "Forearm must not fold into the upper arm");
                hero.SetInteractionHandoffLocked(true);
                hero.SettleLatePresentationPose(.1f);
                Assert.That(hero.RestGestureWeight, Is.Zero);
                Assert.That(grips.RightGripWeight, Is.LessThanOrEqualTo(.001f));
                hero.SetInteractionHandoffLocked(false);
                foreach (var actor in actors)
                {
                    actor.SetStreetDetail(1600f, false);
                    Assert.That(actor.MinimumEvaluationInterval, Is.EqualTo(.125f));
                    actor.SetStreetDetail(1600f, true);
                    Assert.That(actor.MinimumEvaluationInterval, Is.Zero);
                }

                // Same two walkers and same amount of travel at both detail levels.
                // Report editor timings for comparison, never fail on machine speed.
                float near = MeasureWalk(false);
                float far = MeasureWalk(true);
                Assert.That(far, Is.EqualTo(near).Within(.001f));

                float MeasureWalk(bool distant)
                {
                    int evaluations = 0;
                    void Count(float elapsed) => evaluations++;
                    foreach (var actor in actors)
                    {
                        actor.SetStreetDetail(distant ? 1600f : 4f, false);
                        actor.Advanced += Count;
                    }
                    float start = actors[0].WalkCycle;
                    Vector3 step = Vector3.forward * (.82f * dt);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    long allocated = System.GC.GetAllocatedBytesForCurrentThread();
                    for (int tick = 0; tick < 96; tick++)
                        foreach (var actor in actors)
                        {
                            actor.transform.position += step;
                            actor.AdvanceTravelled(dt, true, step);
                        }
                    allocated = System.GC.GetAllocatedBytesForCurrentThread() - allocated;
                    watch.Stop();
                    foreach (var actor in actors) actor.Advanced -= Count;
                    Debug.Log($"Street gait distant={distant}: {evaluations} poses, {watch.Elapsed.TotalMilliseconds:F2} ms, {allocated} B.");
                    Assert.That(evaluations, Is.EqualTo(distant ? 48 : 192));
                    return actors[0].WalkCycle - start;
                }

                void Frame(string name, bool close = false)
                {
                    Vector3 centre = player.GameObject.transform.position;
                    centre.y = close && name != "side" ? 1.31f : .94f;
                    Vector3 offset = close ? new Vector3(1.02f, .18f, 1.9f) : new Vector3(.45f, .32f, 4.6f);
                    if (name == "side") offset = new Vector3(3.62f, .16f, .36f);
                    camera.transform.SetPositionAndRotation(centre + offset, Quaternion.LookRotation(-offset));
                    CaptureCurrentCamera(camera, "CharacterMotion", name, 800, 500);
                }
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                RenderSettings.fog = fog;
                RenderSettings.ambientMode = ambient;
                RenderSettings.ambientLight = light;
                foreach (var actor in actors) if (actor) actor.Shutdown();
                Object.Destroy(stage);
            }
        }
    }
}
