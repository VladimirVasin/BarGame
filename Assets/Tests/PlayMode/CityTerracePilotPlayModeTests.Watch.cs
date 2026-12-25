using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, Timeout(240000), Category("NightDuty")]
        public IEnumerator NightDuty_UniformShiftAndFair()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(120), Is.True);
            yield return LoadProductionCity();
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            follow.enabled = false;
            var plan = CityWatchPlan.ForLayout(city.Layout);
            var shots = new[] { "lower", "ridge" };
            foreach (bool ridge in new[] { false, true })
            {
                var site = plan.Posts.First(p => p.Ridge == ridge);
                city.EnsureDistrictAt(site.Position);
                city.Player.Motor.Teleport(site.Position + site.Facing * Vector3.forward * 5f);
                yield return null;
                yield return null;
                var duty = Object.FindObjectsByType<CityMilitaryDuty>().Single(d => d.PostCount == (ridge ? 2 : 4));
                Assert.That(duty.PatrolCount, Is.EqualTo(ridge ? 2 : 5));
                var guard = duty.Member(duty.PatrolCount * 2);
                Vector3 target = guard.position + Vector3.up * 1.3f;
                camera.transform.SetPositionAndRotation(target + guard.forward * 2.1f, Quaternion.LookRotation(-guard.forward));
                city.Visibility.Refresh(true);
                yield return null;
                yield return null;
                Snap(camera, shots[ridge ? 1 : 0] + "-post", target + guard.forward * 2.1f, target);
                Assert.That(guard.GetComponentInChildren<CityDutyLamp>().Beam.enabled, Is.True);
                for (int i = 0; i < duty.PatrolCount * 2 + duty.PostCount; i++)
                    Assert.That(duty.Member(i).GetComponentInChildren<CityDutyLamp>(), Is.Not.Null);
            }
            Assert.That(CityResidentLifeRules.TargetStreetPopulation(120), Is.LessThan(CityResidentLifeRules.TargetStreetPopulation(300)));
            Assert.That(CityResidentLifeRules.TargetAmbientPopulation(120), Is.LessThan(CityResidentLifeRules.TargetAmbientPopulation(300)));
            var cafe = CityCafePlan.Create(city.Layout).Cafe;
            city.EnsureDistrictAt(cafe.Center);
            city.Player.Motor.Teleport(cafe.DoorCenter - Vector3.forward * 2f);
            yield return null;
            yield return null;
            var lantern = city.World.Cafe.Root.GetComponentInChildren<CityServiceLantern>();
            Assert.That(lantern.Flame.enabled, Is.True);
            Assert.That(city.World.Cafe.Lights.All(l => !l.enabled || l.intensity == 0), Is.True);
            Vector3 wick = lantern.Flame.transform.position;
            camera.transform.SetPositionAndRotation(wick + new Vector3(-1.2f,.42f,-2.1f), Quaternion.LookRotation(new Vector3(1.2f,-.42f,2.1f)));
            city.Visibility.Refresh(true);
            yield return null;
            Snap(camera,"diner", wick + new Vector3(-1.2f,.42f,-2.1f),wick);
            var fairSite = new Vector3(135,8,-58);
            city.EnsureDistrictAt(fairSite);
            city.Player.Motor.Teleport(fairSite);
            yield return null;
            yield return null;
            var fair = Object.FindAnyObjectByType<CityFairWorld>();
            var bulbs = fair.GetComponentsInChildren<MeshRenderer>(true)
                .Where(m => m.sharedMaterial == CityFairAssetProvider.GetSurfaceMaterial("Bulb")).ToArray();
            var block = new MaterialPropertyBlock();
            Assert.That(bulbs, Is.Not.Empty);
            foreach (var bulb in bulbs)
            {
                bulb.GetPropertyBlock(block);
                Assert.That(block.GetColor("_EmissionColor").maxColorComponent, Is.Zero);
            }
            Snap(camera,"fair",new Vector3(140,9,-51),new Vector3(135,9,-58));
            var lower = Object.FindObjectsByType<CityMilitaryDuty>().Single(d => d.PostCount == 4);
            var man = lower.Member(0);
            city.Player.Motor.Teleport(man.position - man.right * 4f);
            camera.transform.SetPositionAndRotation(man.position + Vector3.up * 2, Quaternion.LookRotation(Vector3.back));
            city.Visibility.Refresh(true);
            AdvanceRidgeClock(720);
            for (int frame = 0; frame < 25; frame++) yield return null;
            bulbs[0].GetPropertyBlock(block);
            Assert.That(block.GetColor("_EmissionColor").maxColorComponent, Is.Positive);
            Assert.That(lower.PatrolCount, Is.EqualTo(3));
            for (int frame = 0; frame < 8; frame++) yield return null;
            var post = lower.Member(10);
            city.Player.Motor.Teleport(post.position + post.forward * 4f);
            var chest = post.position + Vector3.up * 1.31f;
            camera.transform.SetPositionAndRotation(chest + post.forward * 2, Quaternion.LookRotation(-post.forward));
            city.Visibility.Refresh(true);
            yield return null;
            Snap(camera, "day-post", chest + post.forward * 2, chest);
            city.Player.Motor.Teleport(man.position - man.right * 4f);
            camera.transform.SetPositionAndRotation(man.position + man.forward * 1.6f + Vector3.up*1.3f,
                Quaternion.LookRotation(-man.forward));
            city.Visibility.Refresh(true);
            yield return null;
            var lamp = man.GetComponentInChildren<CityDutyLamp>();
            Assert.That(lamp.Beam.enabled, Is.False);
            Assert.That(man.InverseTransformPoint(lamp.transform.position).x, Is.Negative);
            var body = man.GetComponent<VillageResidentPresentation>();
            var hand = CityPedestrianHandProps.FindSocket(body.ModelRoot,"hand.R");
            var rifle = CityPedestrianHandProps.FindSocket(body.ModelRoot,"Shoulder sling");
            var palm = man.GetComponent<NpcHandPose>().GetAnatomicalFrame(false);
            for (int frame = 0; frame < 12; frame++)
            {
                yield return null;
                Vector3 focus = man.position + Vector3.up * 1.28f;
                if (frame % 4 == 0)
                    Snap(camera,"patrol-" + frame,focus + man.forward * 1.38f + man.right * (frame - 4) * .31f,focus);
                var grip = hand.position + hand.rotation * palm.CylinderCentreInHand;
                Assert.That(Vector3.Distance(grip, CityMilitaryDuty.ForeEnd(rifle)), Is.LessThan(.025f));
            }
            follow.enabled = true;
        }

        [UnityTest, Timeout(150000), Category("NightDuty")]
        public IEnumerator NightDuty_CounterLights()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(120), Is.True);
            foreach (string scene in new[] { SceneIds.SupermarketInterior, SceneIds.PawnshopInterior, SceneIds.BarInterior })
            {
                yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene);
                pilotScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                yield return null;
                yield return null;
                var lamp = Object.FindAnyObjectByType<CityServiceLantern>();
                Assert.That(lamp && lamp.Flame.enabled, Is.True, scene);
                Vector3 focus = lamp.Flame.transform.position;
                Vector3 view = scene == SceneIds.SupermarketInterior ? new Vector3(-1.6f,.54f,-1.25f)
                    : new Vector3(.83f,.48f,-1.9f);
                Snap(Camera.main,scene,focus+view,focus);
            }
        }

        private static void Snap(Camera camera, string name, Vector3 eye, Vector3 target)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            camera.fieldOfView = 47;
            AreaCaptureFixture.CaptureCurrentCamera(camera,"NightDuty",name,720,480);
        }

        [UnityTest, Category("GridTransfer")]
        public IEnumerator CityPower_MusicSnagsParksAndReturns()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(1439), Is.True);
            CityPowerGrid.Install(new GameObject("Music grid").transform);
            var theme = new GameObject("Street theme").AddComponent<CityMusicPlayer>();
            theme.SetPlaybackSuppressed(false);
            float deadline = Time.realtimeSinceStartup + 8f;
            while (theme.PlaybackState == SceneMusicPlaybackState.Loading && Time.realtimeSinceStartup < deadline)
                yield return null;
            theme.AdvanceFade(MusicMix.FadeInSeconds);
            var source = theme.Source;
            Assert.That(source.isPlaying, Is.True);
            float normal = source.pitch;
            float level = source.volume;
            float cutoff = theme.ToneFilter.cutoffFrequency;
            source.timeSamples = 16384;

            var motor = new GameObject("Independent engine").AddComponent<AudioSource>();
            GameAudioMixer.Route(motor, GameAudioGroup.AmbienceDetails);
            motor.clip = Resources.Load<AudioClip>("Audio/PetrolRun");
            motor.volume = .41f;
            motor.pitch = .97f;
            motor.loop = true;
            motor.Play();
            float listenerGain = AudioListener.volume;
            void CheckEngine()
            {
                Assert.That(motor.isPlaying && !motor.mute, Is.True);
                Assert.That(motor.pitch, Is.EqualTo(.97f).Within(.001f));
                Assert.That(motor.volume, Is.EqualTo(.41f).Within(.001f));
                Assert.That(AudioListener.volume, Is.EqualTo(listenerGain));
            }

            GameSessionState.AdvanceGameTime(GameTimeState.RealSecondsPerGameMinute + .46f);
            yield return null;
            CheckEngine();
            float snag = source.pitch;
            Assert.That(snag, Is.InRange(.2f * normal, .6f * normal));
            Assert.That(source.volume, Is.InRange(.1f * level, .4f * level));
            Assert.That(theme.ToneFilter.cutoffFrequency, Is.LessThan(cutoff / 2));
            yield return null;
            Assert.That(source.pitch, Is.EqualTo(snag), "Stationary clock must hold the reel");
            GameSessionState.AdvanceGameTime(.27f);
            yield return null;
            Assert.That(source.pitch, Is.GreaterThan(snag));
            GameSessionState.AdvanceGameTime(.4f);
            yield return null;
            Assert.That(source.pitch, Is.LessThan(snag));

            GameSessionState.AdvanceGameTime(3f);
            yield return null;
            Assert.That(theme.IsPaused && !source.isPlaying, Is.True);
            Assert.That(source.volume, Is.Zero);
            int sample = source.timeSamples;
            Assert.That(sample, Is.Positive);
            theme.ResumeWithFadeIn(0);
            Assert.That(source.isPlaying, Is.False);
            var bar = new GameObject("Night arrival").AddComponent<BarMusicPlayer>();
            GameSessionState.AdvanceGameTime(225 * GameTimeState.RealSecondsPerGameMinute);
            yield return null;
            Assert.That(bar.Source.isPlaying, Is.False);
            Assert.That(bar.CabinetSource.volume, Is.Zero);
            CheckEngine();
            bar.SetPlaybackSuppressed(true);
            Assert.That(source.timeSamples, Is.EqualTo(sample));
            GameSessionState.AdvanceGameTime(22.5f * GameTimeState.RealSecondsPerGameMinute);
            yield return null;
            theme.AdvanceFade(MusicMix.FadeInSeconds);
            Assert.That(source.isPlaying, Is.True);
            Assert.That(source.timeSamples, Is.GreaterThanOrEqualTo(sample));
            Assert.That(source.pitch, Is.EqualTo(normal).Within(.001f));
            Assert.That(source.volume, Is.EqualTo(level).Within(.001f));
            Assert.That(theme.ToneFilter.cutoffFrequency, Is.EqualTo(cutoff).Within(1f));
            Assert.That(bar.Source.isPlaying, Is.False, "Keep the jukebox switch off");
            CheckEngine();
        }

        [Test, Category("GridTransfer")]
        public void CityPower_FeedersAndQuietHoursRepeatAcrossDays()
        {
            for (int day = 0; day < 8; day++)
            {
                for (int line = 0; line < CityPowerSchedule.Branches; line++)
                {
                    Assert.That(CityPowerSchedule.Voltage(1438, line, day), Is.EqualTo(1f));
                    Assert.That(CityPowerSchedule.Voltage(4, line, day), Is.Zero);
                    Assert.That(CityPowerSchedule.Voltage(239.99, line, day), Is.Zero);
                    Assert.That(CityPowerSchedule.Voltage(245, line, day), Is.EqualTo(1f));
                    float cut = CityPowerSchedule.Delay(line, day);
                    Assert.That(CityPetrolGenerator.Load(cut + .3125, line, day, 0, out _, out _), Is.Zero);
                    Assert.That(CityPetrolGenerator.Load(120, line, day, 0, out _, out _), Is.EqualTo(1f));
                }
                Assert.That(CityBroadcastPlan.At(day,419.9999,out _), Is.EqualTo(-1));
                Assert.That(CityBroadcastPlan.At(day,420,out _), Is.EqualTo(65));
                Assert.That(CityPowerSchedule.Voltage(2, 1, day), Is.Zero);
                Assert.That(CityPowerSchedule.Voltage(2, 31, day), Is.EqualTo(1f));
            }
        }

        [UnityTest, Timeout(240000), Category("GridTransfer")]
        public IEnumerator CityPower_InteriorLoadsRecoverAtFour()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(120), Is.True);
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
            pilotScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
            Assert.That(home && home.IsInitialized, Is.True);
            yield return null;
            yield return null;
            Assert.That(CityPowerGrid.Room, Is.Zero);
            Assert.That(home.Atmosphere.PracticalLights.All(l => l.intensity == 0), Is.True);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"GridNight","room-off",640,480);
            GameSessionState.AdvanceGameTime((float)((246 - GameSessionState.GameTimeOfDayMinutes) /
                GameTimeState.GameMinutesPerRealSecond));
            yield return null;
            yield return null;
            Assert.That(CityPowerGrid.Room, Is.EqualTo(1f));
            Assert.That(home.Atmosphere.PracticalLights.Any(l => l.intensity > 0), Is.True);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"GridNight","room-on",640,480);
        }

        [UnityTest, Timeout(360000), Category("GridTransfer")]
        public IEnumerator CityPower_NightTransferAndRestoration()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(1435), Is.True);
            yield return LoadProductionCity();
            var grid = city.GetComponent<CityPowerGrid>();
            Assert.That(grid, Is.Not.Null);
            var site = CityWatchPlan.ForLayout(city.Layout).Towers.First(t => !t.Ridge);
            city.EnsureDistrictAt(site.Position);
            city.Player.Motor.Teleport(site.Position + site.Facing * Vector3.forward * 7);
            yield return null;
            var motor = Object.FindObjectsByType<CityPetrolGenerator>().OrderBy(m =>
                Vector3.Distance(m.transform.position, site.Position)).First();
            var source = motor.GetComponentInChildren<AudioSource>();
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            follow.enabled = false;
            try
            {
                foreach (int minute in new[] {1438, 2, 7, 150, 241, 246})
                {
                    AdvanceRidgeClock(minute);
                    grid.Refresh();
                    yield return null;
                    yield return null;
                    var lamps = Object.FindObjectsByType<CityNightAtmosphere>()
                        .SelectMany(n => n.StreetLightPool).Where(l => l && l.gameObject.activeInHierarchy).ToArray();
                    Assert.That(lamps, Is.Not.Empty);
                    int lit = lamps.Count(l => l.enabled && l.intensity > .001f);
                    if (minute == 2) Assert.That(lit, Is.InRange(1, lamps.Length-1));
                    if (minute == 7 || minute == 150)
                    {
                        Assert.That(lit, Is.Zero);
                        Assert.That(motor.Running && source.isPlaying, Is.True);
                        Assert.That(source.clip.name, Is.EqualTo("PetrolRun"));
                        Assert.That(motor.Output, Is.EqualTo(1f));
                        Assert.That(city.GetComponentInChildren<CityBroadcastDirector>().Transmission, Is.Null);
                    }
                    if (minute == 246 || minute == 1438)
                    {
                        Assert.That(lit, Is.Positive);
                        Assert.That(source.isPlaying, Is.False);
                    }
                    Vector3 target = site.Position + Vector3.up * 4;
                    var eye = site.Position + site.Facing * new Vector3(6, 1.7f, 13);
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                    city.Visibility.Refresh(true);
                    yield return null;
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        AreaCaptureFixture.CaptureCurrentCamera(camera,"GridNight","tower-" + minute,640,480);
                }
            }
            finally { follow.enabled = true; }
        }

        [UnityTest, Timeout(360000), Category("CityBroadcast")]
        public IEnumerator CityWatch_BroadcastFollowsTheFacadeAndCalendar()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(720), Is.True);
            yield return LoadProductionCity();
            Assert.That(AudioListener.volume, Is.Zero);
            var radio = city.GetComponentInChildren<CityBroadcastDirector>();
            Assert.That(radio, Is.Not.Null);
            var field = radio.Field;
            Assert.That(field.Horns.Count, Is.EqualTo(22));
            int reflected = 0;
            foreach (var horn in field.Horns)
            {
                field.Sample(horn.Mouth + horn.Axis * 6);
                Assert.That(field.Paths[0].Point, Is.EqualTo(horn.Mouth));
                Assert.That(field.Paths[0].Delay, Is.EqualTo(6f / 343).Within(.0001f));
                Assert.That(horn.Beam(-horn.Axis), Is.LessThan(horn.Beam(horn.Axis) * .3f));
                if (field.Paths[3].Gain <= 0) continue;
                Assert.That(field.Paths[3].Delay, Is.GreaterThan(field.Paths[0].Delay));
                reflected++;
            }
            Assert.That(reflected, Is.GreaterThan(12));
            field.Sample(city.Layout.Park.Regions[0].Center);
            Assert.That(field.Decay, Is.LessThan(2));
            var harbour = city.World.PortPlan ?? CitySeacoastPlanner.CreatePortPlan(city.Layout);
            field.Sample(harbour.ArrivalWorld);
            Assert.That(field.Paths[0].Gain, Is.GreaterThan(.08f));
            Assert.That(field.Decay, Is.InRange(2f, 3f));
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            float fov = camera.fieldOfView;
            follow.enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            try
            {
                foreach (bool ridge in new[] { true, false })
                {
                    var first = field.Horns.First(h => h.Cell.HasValue && (h.Mouth.z < -180) == ridge);
                    city.EnsureDistrictAt(first.Mouth);
                    city.Player.Motor.Teleport(first.Mouth + first.Axis * 6 - Vector3.up * 3);
                    yield return null;
                    var mounts = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                        .Where(t => t.name == "Horn" && t.parent && (t.parent.name == "Street fixture" || t.parent.name == "Tower speaker")).ToArray();
                    for (int h = 0; h < field.Horns.Count; h++)
                    {
                        var horn = field.Horns[h];
                        if ((horn.Mouth.z < -180) != ridge) continue;
                        city.PrepareBankArrival(horn.Mouth);
                        var at = mounts.FirstOrDefault(t =>
                            Vector3.Distance(t.parent.TransformPoint(0, 0, .728f), horn.Mouth) < .01f);
                        Assert.That(at, Is.Not.Null, horn.Mouth.ToString());
                        Assert.That(Vector3.Dot(at.parent.forward, horn.Axis), Is.GreaterThan(.97f));
                        bool tower = at.parent.name == "Tower speaker";
                        Assert.That(tower, Is.EqualTo(!horn.Cell.HasValue));
                        if (tower)
                        {
                            Assert.That(at.parent.localPosition, Is.EqualTo(new Vector3(.96f,10.51f,-1.53f)));
                            Assert.That(at.parent.parent.Find("Generator"), Is.Not.Null);
                        }
                        else
                        {
                            var supply = at.parent.parent.Find("Supply");
                            Assert.That(supply, Is.Not.Null);
                            float length = supply.Find("ShortConduit") ? 1.5f : 3.6f;
                            Assert.That(Vector3.Distance(supply.position + Vector3.up * length,
                                at.parent.position), Is.LessThan(.005f));
                            var cell = horn.Cell.Value;
                            if ((cell.x, cell.y) is (4,3) or (1,5) or (3,6))
                                Assert.That(supply.localPosition.y, Is.GreaterThan(3.6f), "Factory ducts");
                            if ((cell.x, cell.y) is (-23,-2) or (-23,-8))
                                Assert.That(supply.localPosition.y, Is.GreaterThan(1f), "Plinth pipes");
                            if ((cell.x, cell.y) is (11,0) or (8,2) or (12,5) or (9,6) or (7,8) or (12,8) or (8,11))
                            {
                                Assert.That(supply.localPosition.y, Is.GreaterThan(3.1f), "Vent and panel band");
                                var face = at.parent.parent.GetComponent<CityBuildingAssetRegistry>()
                                    .FacadeAttachments.First(f => f.Side == "Right");
                                Assert.That(at.parent.localPosition.z - face.LocalBounds.center.z,
                                    Is.GreaterThan(1.5f), "Keep off the bricked window and downpipe");
                            }
                        }
                        var target = horn.Mouth - .3f * Vector3.up;
                        var eye = at.parent.TransformPoint(1.5f, -.95f, 3.1f);
                        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                        camera.fieldOfView = 68;
                        city.Visibility.Refresh(true);
                        yield return null;
                        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                            AreaCaptureFixture.CaptureCurrentCamera(camera, "CityDuty", "radio-" + h, 480, 480);
                        eye = at.parent.TransformPoint(-.68f, tower ? -.3f : -1.7f, tower ? 2.85f : 4.8f);
                        target = at.parent.position - Vector3.up * (tower ? 0 : 1.72f);
                        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                        city.Visibility.Refresh(true);
                        yield return null;
                        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                            AreaCaptureFixture.CaptureCurrentCamera(camera, "CityDuty", "wire-" + h, 480, 480);
                    }
                }
            }
            finally
            {
                camera.fieldOfView = fov;
                follow.enabled = true;
                city.Player.Motor.SetInputEnabled(true);
            }
            AdvanceRidgeClock(CityBroadcastPlan.PowerMinute);
            float deadline = Time.realtimeSinceStartup + 5;
            while (!radio.Transmission && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(radio.Transmission, Is.Not.Null);
            Assert.That(radio.Transmission.length, Is.GreaterThan(7 + CityBroadcastAudio.Tail));
            yield return new WaitForSeconds(.6f);
            var arrivals = radio.GetComponentsInChildren<AudioSource>();
            Assert.That(arrivals.Length, Is.EqualTo(6));
            Assert.That(arrivals.Any(a => a.isPlaying && a.clip == radio.Transmission && a.volume > 0), Is.True);
            Assert.That(arrivals.All(a => a.outputAudioMixerGroup == GameAudioMixer.SfxWorldGroup), Is.True);
            Assert.That(radio.GetComponentsInChildren<AudioReverbFilter>().Length, Is.EqualTo(1));
            var clip = radio.Transmission;
            var spoken = new float[clip.frequency];
            Assert.That(clip.GetData(spoken, clip.frequency), Is.True);
            Assert.That(spoken.Max(x => Mathf.Abs(x)), Is.InRange(.02f, .99f));
            AdvanceRidgeClock(840);
            yield return null;
            Assert.That(arrivals.All(a => !a.clip), Is.True);
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator CityWatch_DutyAndPublicAccess()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(720), Is.True);
            yield return LoadProductionCity();
            Assert.That(AudioListener.volume, Is.Zero);
            var plan = CityWatchPlan.ForLayout(city.Layout);
            var reservations = CityWatchPlan.Reservations(city.Layout);
            foreach (var bad in new Vector2[] { new(-38,-357), new(-43,-363), new(57,-300),
                new(50,-357), new(135,-58), new(121,57) })
            {
                var plot = new CityWatchPlan.Site(0,bad.x,0,bad.y,0,false);
                Assert.That(CityWatchPlan.Vacant(plot.Clearance, reservations), Is.False, bad.ToString());
            }
            var grass = city.World.Root.GetComponentInChildren<CityGrassField>(true);
            Assert.That(grass, Is.Not.Null);
            var map = new CityMapCityTeleportGround(city.Layout);
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            float oldFov = camera.fieldOfView;
            follow.enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            try
            {
                foreach (bool ridge in new[]{true,false})
                {
                    AdvanceRidgeClock(720);
                    var towers = plan.Towers.Where(t => t.Ridge == ridge).ToArray();
                    var posts = plan.Posts.Where(t => t.Ridge == ridge).ToArray();
                    Vector3 first = posts[0].Position + posts[0].Facing * Vector3.forward * 6;
                    city.EnsureDistrictAt(first);
                    city.Player.Motor.Teleport(first + Vector3.up * PlayerFactory.GroundedRootOffset);
                    yield return null;
                    var duty = Object.FindObjectsByType<CityMilitaryDuty>().Single(d => d.PostCount == posts.Length);
                    Assert.That(duty.PatrolCount, Is.EqualTo(ridge ? 1 : 3));
                    var watch = duty.GetComponent<CityEastWatch>();
                    var start = duty.Member(0).position;
                    foreach (var post in posts)
                    {
                        var p = post.Position;
                        Assert.That(map.TryResolveStandingPosition(new Vector2(p.x,p.z),out _),Is.False);
                        Transform hut = duty.transform.Find("Guard post " + post.Index);
                        Assert.That(Vector3.Distance(hut.Find("Booth/Door").position,p+post.Facing*Vector3.forward),Is.LessThan(.005f));
                        CheckPlot(post, duty, false);
                        yield return Survey("post-" + post.Index, p, post.Facing, false);
                    }
                    for (int i=0; i<towers.Length; i++)
                    {
                        var site = towers[i];
                        Vector3 p = site.Position;
                        Assert.That(map.TryResolveStandingPosition(new Vector2(p.x,p.z),out _),Is.False);
                        Assert.That(watch.Lamp(i).enabled,Is.False);
                        Assert.That(watch.Lamp(i).transform.position.y-p.y,Is.InRange(10f,11.5f));
                        CheckPlot(site, duty, true);
                        Transform mount = watch.transform.Find("Watchtower " + (i + 1));
                        Transform power = mount.Find("Generator");
                        Assert.That(power, Is.Not.Null);
                        Assert.That(site.Clearance.Contains(site.GeneratorPad.min) &&
                            site.Clearance.Contains(site.GeneratorPad.max), Is.True);
                        Assert.That(map.TryResolveStandingPosition(site.GeneratorPad.center, out _), Is.False);
                        Assert.That(power.GetComponentsInChildren<Light>(), Is.Empty);
                        Assert.That(power.GetComponent<CityPetrolGenerator>(), Is.Not.Null);
                        Assert.That(power.GetComponentInChildren<AudioSource>().clip, Is.Null);
                        Assert.That(mount.Find("PetrolMotor/Exhaust"), Is.Not.Null);
                        CheckContact("Outlet", new Vector3(-.68f, .525f, 2.33f));
                        CheckContact("TowerFeed", new Vector3(-.66f, 9.80f, 1.39f));
                        void CheckContact(string anchor, Vector3 expected)
                        {
                            Vector3 actual = mount.InverseTransformPoint(power.Find(anchor).position);
                            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(.003f), anchor);
                        }
                        var slab = power.Find("EEX_Generator_Concrete").GetComponent<MeshRenderer>().bounds;
                        Assert.That(Vector3.Distance(slab.center, mount.TransformPoint(CityWatchPlan.Site.PadCenter)),
                            Is.LessThan(.003f));
                        for (int x = -1; x <= 1; x += 2)
                        for (int z = -1; z <= 1; z += 2)
                        {
                            var eye = slab.center + new Vector3(slab.extents.x*x, .32f, slab.extents.z*z);
                            Assert.That(Physics.RaycastAll(eye, Vector3.down, .47f, ~0, QueryTriggerInteraction.Ignore)
                                .Any(hit => !hit.transform.IsChildOf(mount) && hit.point.y < slab.max.y &&
                                    hit.normal.y > .92f), Is.True, $"Generator pad at {eye}");
                        }
                        var target = mount.TransformPoint(-.36f,.49f,1.91f);
                        var views = new[] { new Vector3(-.36f,1.12f,3.38f), new Vector3(1.27f,1.23f,2.38f),
                            new Vector3(-.36f,1.18f,.74f), new Vector3(-1.96f,1.33f,2.55f),
                            new Vector3(-.36f,2.06f,1.96f), new Vector3(-1.27f,.89f,3.03f) };
                        for (int side = 0; side < views.Length; side++)
                            yield return Frame($"power-{site.Index}-{side}",mount.TransformPoint(views[side]),target,480);
                        if (i == 0)
                            yield return Frame($"feed-{site.Index}", mount.TransformPoint(-1.5f,9.67f,4.05f),
                                mount.TransformPoint(-.68f,9.95f,1.43f),480);
                        yield return Survey("tower-" + site.Index, p, site.Facing, true);
                    }
                    if (ridge)
                    {
                        var balcony = PlayerHomeBalconyGeometry.GetCityBalconyCenter(city.Layout.PlayerHome);
                        yield return Frame("balcony",balcony+Vector3.up*1.7f,
                            balcony + PlayerHomeBalconyGeometry.GetFrontageDirection(city.Layout.PlayerHome)*18 - Vector3.up*4);
                        yield return Frame("parking",new Vector3(-37,41.672f,-342),new Vector3(-38,45.072f,-357));
                        yield return Frame("motel",new Vector3(44,41.7f,-348),new Vector3(50,41,-357));
                        yield return Frame("road",new Vector3(51,33,-300),new Vector3(57,32,-300));
                    }
                    else
                    {
                        yield return Frame("fair",new Vector3(140,9,-51),new Vector3(135,8,-58));
                        var exit = city.World.EastExitPlan;
                        var wall = new CityEastWatchPlan(exit);
                        var stations = wall.Stations;
                        foreach (var item in CityEastExitDressingPlan.Create(exit).Parts)
                            if (item.Assembly is "MattedGrass" or "TallWeeds" or "DryGrass")
                                foreach (var area in wall.ClearGround)
                                    if (area.Overlaps(item.Footprint))
                                        Assert.That(city.World.EastExit.Root.transform.Find(
                                            $"{CityEastExitDressingWorldBuilder.RootName}/{item.GroupId}/{item.Id}"),
                                            Is.Null, item.Id);
                        for (int i = 0; i < stations.Length; i++)
                        {
                            Assert.That(city.EastWatch.transform.Find($"Watchtower {i + 1}/Generator"), Is.Null);
                            var foot = stations[i].Base;
                            var pad = new Rect(foot.x - 2.8f, foot.z - 2.8f, 5.6f, 5.6f);
                            foreach (var road in exit.RoadGroundCuts)
                                Assert.That(pad.Overlaps(road), Is.False, $"wall-{i} road shoulder");
                            foreach (var item in CityEastExitDressingPlan.Create(exit).Solids)
                                Assert.That(pad.Overlaps(item.Footprint), Is.False, $"wall-{i} {item.Id}");
                            foreach (var tree in CityEastTreePlan.Create(exit).Parts)
                                Assert.That(pad.Overlaps(tree.CrownFootprint), Is.False, $"wall-{i} {tree.Id}");
                            yield return Survey("wall-" + i, foot, stations[i].Facing, true, true);
                        }
                        yield return Survey("checkpoint", exit.BoothPosition, Quaternion.identity, false, true);
                    }
                    var print = Object.FindObjectsByType<TMPro.TextMeshPro>()
                        .FirstOrDefault(t => t.name=="Notice" && (t.transform.position.z < -180)==ridge);
                    Assert.That(print,Is.Not.Null);
                    Vector3 paper = print.transform.position;
                    yield return Frame("print-" + ridge,paper-print.transform.forward*4+Vector3.down*.4f,paper+Vector3.up*.56f);
                    AdvanceRidgeClock(1260);
                    var direction = watch.Lamp(0).transform.forward;
                    for (int i=0;i<26;i++) yield return null;
                    Assert.That(watch.Lamp(0).enabled, Is.True);
                    Assert.That(watch.Focus,Is.EqualTo(-1));
                    Assert.That(Vector3.Angle(direction,watch.Lamp(0).transform.forward),Is.GreaterThan(.01f));
                    var walker = duty.Member(0);
                    yield return Frame("patrol-" + ridge,walker.TransformPoint(2,1.6f,4),walker.position+Vector3.up);
                    Assert.That(Vector3.Distance(walker.position,start),Is.GreaterThan(.05f));
                    Vector3 point = towers[0].Position;
                    yield return Frame("night-" + ridge,point+towers[0].Facing*new Vector3(1,1.6f,15),point+Vector3.up*5);
                }
            }
            finally
            {
                camera.fieldOfView = oldFov;
                follow.enabled = true;
                city.Player.Motor.SetInputEnabled(true);
            }
            Assert.That(plan.Posts.Length, Is.EqualTo(CityWatchPlan.PostSlots), "Re-survey blocked post plots");
            Assert.That(plan.Towers.Length, Is.EqualTo(CityWatchPlan.TowerSlots), "Re-survey blocked tower plots");
            AdvanceRidgeClock(840);
            yield return VerifyEveryBusStopCanBeBoardedFromThePublicPavement();

            void CheckPlot(CityWatchPlan.Site site, CityMilitaryDuty owner, bool tower)
            {
                Assert.That(CityWatchPlan.Vacant(site.Clearance, reservations), Is.True, site.Position.ToString());
                reservations.Add(site.Clearance);
                float corner = tower ? 1.6f : 1.04f;
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    var from = site.Position + site.Facing * new Vector3(x*corner, .7f, z*corner);
                    bool support = Physics.RaycastAll(from, Vector3.down, tower ? 2.26f : .95f,
                        ~0, QueryTriggerInteraction.Ignore).Any(hit =>
                        !hit.transform.IsChildOf(owner.transform) && hit.normal.y > .92f &&
                        hit.point.y < site.Position.y + (tower ? .55f : 0));
                    Assert.That(support, Is.True, $"Unsupported or buried corner {from}");
                }
                var r = site.Clearance;
                float height = tower ? 12.5f : 3f;
                var center = new Vector3(r.center.x, site.Position.y + height * .5f + .2f, r.center.y);
                foreach (var c in Physics.OverlapBox(center, new Vector3(r.width,height,r.height) * .5f,
                             Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(owner.transform) && !c.transform.IsChildOf(city.Player.Motor.transform))
                        Assert.Fail($"Occupied plot {site.Position}: {c.name}");
            }

            IEnumerator Survey(string label, Vector3 basePoint, Quaternion facing, bool tower, bool wall = false)
            {
                // Sample past the feet and the door, including the existing checkpoint.
                for (int x = -6; x <= 6; x++)
                for (int z = -6; z <= 6; z++)
                {
                    var p = basePoint + facing * new Vector3(x*.5f,0,z*.5f);
                    Assert.That(grass.Surface.TrySample(new Vector2(p.x,p.z),out _,out _,out _),Is.False,label);
                }
                var target = basePoint + Vector3.up * (tower ? 5.7f : 1.28f);
                for (int side = 0; side < 4; side++)
                {
                    var direction = facing * Quaternion.Euler(0,90*side,0);
                    var offset = tower ? new Vector3(1.25f,wall ? 12 : 8,12.5f)
                        : new Vector3(.55f,wall ? 4.3f : 2.4f,wall ? 7 : 4.6f);
                    if (!tower && wall && side == 1) offset = new Vector3(.1f,4.6f,1.72f);
                    if (!tower && wall && side == 2) offset = new Vector3(.1f,1.55f,4.3f);
                    yield return Frame(label + "-" + side,basePoint + direction * offset,target,480);
                    // Adjacent roofs and the wall itself can hide a footing in a full-height shot.
                    if (tower)
                    {
                        var close = new Vector3(.4f,3.5f,wall ? 3f : 4.2f);
                        yield return Frame(label + "-base-" + side,basePoint + direction * close,basePoint + Vector3.up,480);
                    }
                }
                yield return Frame(label+"-top",basePoint + new Vector3(0,tower ? 24 : 14,.01f),basePoint,480);
                var near = tower ? new Vector3(-2.2f,1.65f,-5.3f) : new Vector3(-2,1.65f,4.9f);
                if (wall) near = tower ? new Vector3(1.8f,2.6f,-5.8f) : new Vector3(-5,1.8f,3);
                yield return Frame(label+"-feet",basePoint+facing*near,basePoint+Vector3.up,480);
            }

            IEnumerator Frame(string label,Vector3 eye,Vector3 target,int width = 960)
            {
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                camera.fieldOfView = 68;
                city.Visibility.Refresh(true);
                yield return null;
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    AreaCaptureFixture.CaptureCurrentCamera(camera,"CityDuty",label,width,width == 480 ? 480 : 540);
            }
        }
    }
}
