using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Eastern watch placement, independent motion, exposure, transfer and release.")]
        public IEnumerator CityEastWatchLights()
        {
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.TryStartGameTimeAt(720), Is.True);
            CityGameRoot city = null;
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30;
            try
            {
                yield return Capture(SceneIds.City, () =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city && city.IsInitialized && !CompositionDriver.IsComposing ? city : null;
                }, () =>
                {
                    Assert.That(AudioListener.volume, Is.Zero);
                    city.Camera.GetComponent<PlayerCameraFollow>().enabled = false;
                    city.Player.Motor.SetInputEnabled(false);
                    city.Weather.enabled = false;
                    var exit = city.World.EastExitPlan;
                    var plan = new CityEastWatchPlan(exit);
                    var watch = city.EastWatch;
                    Assert.That(watch, Is.Not.Null);
                    Assert.That(watch.GetComponentsInChildren<VillageResidentPresentation>().Length, Is.EqualTo(7));
                    var ground = new CityMapCityTeleportGround(city.Layout);
                    for (int i = 0; i < 7; i++)
                    {
                        var p = plan.Stations[i].Base;
                        Assert.That(ground.TryResolveStandingPosition(new Vector2(p.x,p.z), out _), Is.False);
                        var tower = watch.transform.GetChild(i);
                        Assert.That(tower.GetComponentInChildren<VillageResidentPresentation>().transform.position.y,
                            Is.EqualTo(p.y + 9.2f).Within(.02f));
                        var roof = tower.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Watch__Roof");
                        Assert.That(roof.bounds.max.y - p.y, Is.InRange(11.7f, 12f));
                        Assert.That(watch.Lamp(i).enabled, Is.False);
                    }
                    Vector3 deck = plan.Stations[3].Base + Vector3.up * 10f;
                    Vector3 from = deck + new Vector3(-20,-8,-7);
                    city.Player.Motor.Teleport(exit.ApproachStart + Vector3.up * PlayerFactory.GroundedRootOffset);
                    city.Visibility.Refresh(true);
                    Vector3 shore = plan.Stations[0].Base, south = plan.Stations[6].Base;
                    return new[]
                    {
                        Shot.At("wall-watch-day", from, deck, 56),
                        Shot.At("wall-watch-finish", deck + new Vector3(-5.5f,.54f,3.25f),
                            deck + new Vector3(-1.4f,.24f,.32f), 42),
                        Shot.At("wall-watch-cove", shore + new Vector3(12,2,10), shore + Vector3.up * 7, 65),
                        Shot.At("wall-watch-cemetery", south + new Vector3(-16,1.8f,6), south + Vector3.up * 8, 64)
                    };
                });

                CityEastWatch duty = city.EastWatch;
                var body = (Player3DCharacterPresentation)city.Player.Visual;
                duty.AutoAdvance = false;
                Camera camera = city.Camera;
                var site = city.World.EastExitPlan;
                var landing = new CityMapCityTeleportGround(city.Layout);
                var station = new CityEastWatchPlan(site).Stations;
                float x = site.CheckpointPosition.x;
                float z = station[3].Base.z;
                Stand(x - 4.8f, z - 5);
                AssertDaylightStill();
                Stand(x - 11.5f, z - 5);
                GameSessionState.AdvanceGameTime((float)((21*60 - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                city.Rain.SetIntensity(1f);
                CityWetSurfaceRegistry.SetImmediate(1f);
                Vector3 post = station[3].Base;
                SetView(post + new Vector3(-16,2,-18), post + new Vector3(-5,7,6));
                yield return null;
                Step(1);
                var lamp = duty.Lamp(3);
                Assert.That(lamp.enabled && lamp.range >= 65f, Is.True);
                Assert.That(duty.Focus, Is.EqualTo(-1));
                Quaternion original = lamp.transform.rotation;
                Step(15);
                Assert.That(station.All(s => s.Period >= 40f), Is.True);
                Assert.That(Quaternion.Angle(original, lamp.transform.rotation), Is.InRange(.1f, 15f));
                Assert.That(duty.GetComponentsInChildren<Light>().Count(l => l.shadows != LightShadows.None),
                    Is.InRange(1,2));
                yield return Frame("sweep");
                bool longBeam = false;
                for (int i = 0; i < city.Lighting.VolumeSourceCount; i++)
                    if (city.Lighting.TryGetVolumeSource(i, out var s) && s.Light == lamp &&
                        s.Bounds.Contains(lamp.transform.position + lamp.transform.forward * 36f)) longBeam = true;
                if (GraphicsEffectsSettings.CleanVolumeEnabled) Assert.That(longBeam, Is.True);
                Step(145);
                yield return Frame("turn");
                Stand(x - 4.8f, z - 5);
                var actor = city.Player.Motor.transform;
                var rig = body.Registry;
                Assert.That(rig.TryGetPart(Player3DAnatomicalPart.LeftHand, out var hand), Is.True);
                var anatomy = rig.GetComponent<NpcHandPose>().GetAnatomicalFrame(true);
                var brow = NpcAttentionHeadLayer.FindBone(rig.Anchors.Head, "face.brow.L");
                Vector3 toward = Vector3.ProjectOnPlane(lamp.transform.parent.position - actor.position, Vector3.up).normalized;
                actor.rotation = Quaternion.LookRotation(toward);
                yield return null;
                Vector3 head = actor.position + Vector3.up * 1.65f;
                SetView(head - toward * 2f, lamp.transform.position);
                var beforeFocus = lamp.transform.rotation;
                Step(5);
                Assert.That(Quaternion.Angle(beforeFocus, lamp.transform.rotation), Is.LessThan(12.1f));
                Step(100);
                yield return SettleHero();
                Assert.That(duty.Focus, Is.EqualTo(3));
                Assert.That(duty.Exposure, Is.GreaterThan(.8f));
                Assert.That(duty.Glare, Is.InRange(.20f, .34f));
                yield return Frame("direct");
                using (GameTimeScaleRuntime.AcquirePause())
                {
                    Quaternion held = lamp.transform.rotation;
                    float glare = duty.Glare;
                    Step(16);
                    Assert.That(lamp.transform.rotation, Is.EqualTo(held));
                    Assert.That(duty.Glare, Is.EqualTo(glare));
                }
                SetView(brow.position + toward * 1.14f - actor.right * .73f, brow.position - Vector3.up * .20f);
                yield return SettleHero();
                yield return Frame("shade");
                Assert.That(duty.Glare, Is.LessThan(.05f));
                Assert.That(HandToBrow(), Is.LessThan(.10f),
                    $"Left palm must shield the eyes. Reach {body.WatchGlare}, IK {body.FootIkBlend}, free {body.CanHoldTemple}.");
                SetView(head - toward * 2f, lamp.transform.position);
                Step(8);
                Assert.That(duty.Glare, Is.GreaterThan(.20f));
                // Keep looking into the same lamp with the camera. The hero turns away.
                actor.rotation = Quaternion.LookRotation(-toward);
                yield return SettleHero();
                yield return Frame("averted");
                Assert.That(duty.Focus, Is.EqualTo(3));
                Assert.That(duty.Glare, Is.Zero);
                Assert.That(duty.Exposure, Is.Zero);
                Assert.That(HandToBrow(), Is.GreaterThan(.40f));
                actor.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, toward));
                yield return SettleHero();
                Assert.That(duty.Glare, Is.Zero, "Side lighting must not dazzle.");
                Stand(x - 4.8f, station[2].Base.z - 6);
                actor.rotation = Quaternion.LookRotation(toward);
                yield return null;
                Step(108);
                Assert.That(duty.Focus, Is.EqualTo(2));
                var second = duty.Lamp(2);
                Vector3 following = city.Player.GameObject.transform.position + Vector3.up * 1.65f;
                SetView(following + Vector3.back * 2f, second.transform.position);
                Step(10);
                Assert.That(duty.Glare, Is.InRange(.20f, .34f));
                yield return Frame("transfer");
                Stand(x - 11.5f, station[2].Base.z - 6);
                yield return null;
                Step(10);
                Assert.That(duty.Focus, Is.EqualTo(2));
                Step(36);
                Assert.That(duty.Focus, Is.EqualTo(-1));
                GameSessionState.AdvanceGameTime((float)(11 * 60 / GameTimeState.GameMinutesPerRealSecond));
                AssertDaylightStill();
                Assert.That(duty.Glare, Is.Zero);
                duty.enabled = false;
                Assert.That(body.WatchGlare, Is.Zero);
                var materials = duty.transform.GetChild(3).GetComponentsInChildren<MeshRenderer>(true);
                var bindings = new MaterialPropertyBlock();
                Color green = Finish("Watch__Steel", "PortPaintedSteel");
                Color rust = Finish("Watch__SteelRust", "PortPaintedSteel");
                Finish("Watch__Roof", "PortRoofMetal");
                Assert.That(green, Is.Not.EqualTo(rust), "Wet paint must retain each part's tint.");
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);

                Color Finish(string part, string sheet)
                {
                    var surface = materials.Single(r => r.name == part);
                    surface.GetPropertyBlock(bindings);
                    Assert.That(surface.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(
                        UnityEngine.Rendering.VertexAttribute.TexCoord0), Is.True, part);
                    Assert.That(bindings.GetTexture("_BaseMap")?.name, Is.EqualTo(sheet + "Albedo"), part);
                    Assert.That(bindings.GetTexture("_SceneMaterialResponse")?.name, Is.EqualTo(sheet + "Response"), part);
                    return bindings.GetColor("_BaseColor");
                }

                float HandToBrow() => Vector3.Distance(brow.position,
                    hand.Bone.position + hand.Bone.rotation * anatomy.PalmCentreInHand);

                void AssertDaylightStill()
                {
                    var facing = new Quaternion[station.Length];
                    for (int i = 0; i < facing.Length; i++)
                        facing[i] = duty.Lamp(i).transform.rotation;
                    // Include the switch-off frame and the distant towers' slower updates.
                    for (int tick = 0; tick < 3; tick++)
                    {
                        Step(tick == 0 ? 1 : 24);
                        Assert.That(duty.Focus, Is.EqualTo(-1));
                        for (int i = 0; i < facing.Length; i++)
                        {
                            var light = duty.Lamp(i);
                            Assert.That(light.enabled, Is.False);
                            Assert.That(light.transform.rotation, Is.EqualTo(facing[i]), $"Unlit tower {i} moved.");
                        }
                    }
                }

                IEnumerator SettleHero()
                {
                    duty.AutoAdvance = true;
                    for (int i = 0; i < 18; i++) yield return null;
                    duty.AutoAdvance = false;
                }
                void Step(int frames)
                {
                    for (int i = 0; i < frames; i++) duty.Advance(.05f);
                }
                void SetView(Vector3 from, Vector3 to)
                {
                    camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
                    camera.fieldOfView = 62f;
                }
                IEnumerator Frame(string label)
                {
                    yield return null;
                    // Batch captures resume before LateUpdate. Sample the final
                    // hand and face layers without advancing the animation clock.
                    body.ReapplyLatePresentationPose();
                    city.Lighting.PrepareForCamera(camera);
                    CaptureCurrentCamera(camera, SceneIds.City, "wall-watch-" + label);
                }
                void Stand(float px, float pz)
                {
                    for (int i = 0; i <= 10; i++)
                    {
                        if (!landing.TryResolveStandingPosition(new Vector2(px,pz + i * .45f), out Vector3 feet)) continue;
                        city.Player.Motor.Teleport(feet);
                        Physics.SyncTransforms();
                        city.Visibility.Refresh(true);
                        return;
                    }
                    Assert.Fail($"No standing position at {px}, {pz}");
                }
            }
            finally
            {
                if (city)
                {
                    city.Player.Motor.SetInputEnabled(true);
                    city.Camera.GetComponent<PlayerCameraFollow>().enabled = true;
                    city.Weather.enabled = true;
                    if (city.EastWatch) city.EastWatch.AutoAdvance = true;
                }
                Time.captureDeltaTime = oldDelta;
                GameSessionState.BeginNewGame();
            }
        }
    }
}
