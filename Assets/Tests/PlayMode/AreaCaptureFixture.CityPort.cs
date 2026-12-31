using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest]
        [Explicit("Join a live shift after mooring, climb, work alongside the west crane and collect outstanding wages.")]
        public IEnumerator CityPortManualCraneShift()
        {
            float previousStep = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = .05f;
                yield return CaptureFocusedPort(VerifyPortCraneShift);
            }
            finally { Time.captureDeltaTime = previousStep; }
        }

        private static IEnumerator VerifyPortCraneShift(Camera camera, CityGameRoot city,
            CityPortController port, CityPortCrew crew)
        {
            var hero = city.Player.Interactor;
            var station = port.CraneWork;
            var supply = city.Cannery;
            yield return VerifyPortTimetable(city, port);
            Assert.That(port.CraneBases.Length, Is.EqualTo(2));
            Assert.That(crew.EastDocker, Is.Not.Null);
            Assert.That(AudioListener.volume, Is.Zero);
            int balance = GameSessionState.CashBalance;
            var demo = new PortShift();
            Assert.That(demo.Stored(6 * 360), Is.EqualTo(24));
            for (int slot = 0; slot < 12; slot++)
            {
                double time = slot * PortShift.Interval + 10;
                Assert.That(demo.TryReserve(time), Is.True);
                Assert.That(demo.TryLand(time, true), Is.True);
                Assert.That(demo.TryLand(time, true), Is.False);
            }
            Assert.That(demo.Remaining(3 * 360), Is.Zero);
            Assert.That(demo.Earnings, Is.EqualTo(24));
            Assert.That(CityPortCycle.IsPlayerShiftOpen(359.999d), Is.False);
            Assert.That(CityPortCycle.IsPlayerShiftOpen(360d), Is.True);
            Assert.That(CityPortCycle.IsPlayerShiftOpen(839.999d), Is.True);
            Assert.That(CityPortCycle.IsPlayerShiftOpen(840d), Is.False);
            SetPortForemanHour(5);
            yield return null;
            hero.SetInputEnabled(true);
            station.OfferTo(hero);
            Assert.That(station.CanInteract(hero), Is.False, "Before the morning shift.");
            SetPortForemanHour(7);
            Assert.That(station.CanInteract(hero), Is.False, "An early visit did not reserve the crane.");
            GameSessionState.AdvanceGameTime(240f);
            supply.AutoAdvance = true;
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Unload));
            Assert.That(CityFishSupplySession.Shift.Remaining(CityFishSupplySession.ShiftSeconds), Is.EqualTo(21));
            station.OfferTo(hero);
            Assert.That(station.CanInteract(hero), Is.True, "07:40 late arrival");
            crew.UseManualClock = false;
            foreach (Renderer part in ((Player3DCharacterPresentation)city.Player.Visual).Renderers)
                if (part) part.enabled = true;
            city.Player.Motor.SetInputEnabled(true);
            city.Player.Motor.Teleport(station.transform.position + Vector3.up * PlayerFactory.GroundedRootOffset -
                Vector3.forward * .85f);
            Physics.SyncTransforms();
            var animation = hero.GetComponent<PlayerAnimatedInteractionController>();
            var body = hero.GetComponentInChildren<Player3DAssetRegistry>();
            var fingers = body.GetComponent<NpcHandPose>();
            var canopy = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_Awning").GetComponent<Collider>();
            Assert.That(canopy.bounds.min.x - station.transform.position.x, Is.GreaterThan(3f),
                "Keep the ladder approach clear of the roof and posts.");
            Vector3 first = CityPortAssetProvider.FindPart(port.CraneBases[1].gameObject, "ANCHOR_FirstRung").position;
            Vector3 last = CityPortAssetProvider.FindPart(port.CraneBases[1].gameObject, "ANCHOR_LastRung").position;
            Assert.That(Vector3.Distance(last - first, Vector3.up * 2.4f), Is.LessThan(.002f));
            var ascending = new int[9];
            var descending = new int[9];
            var handholds = new int[6];
            station.Interact(hero);
            Assert.That(animation.IsActive, Is.True, "Contextual entry started with free hands.");
            // A normal coroutine resumes between clip sampling and the final IK pass.
            var late = hero.gameObject.AddComponent<WatchLateCapture>();
            bool climb = false, transfer = false, pull = false, down = false;
            Action sample = SampleLadder;
            for (int frame = 0; frame < 200 && !station.DrivesHook && animation.IsActive; frame++)
            {
                late.Pending = sample;
                yield return null;
            }
            Assert.That(station.DrivesHook && climb, Is.True, $"Climb {animation.Phase} at {hero.transform.position} to {station.transform.position}");
            Assert.That(body.Anchors.Head.position.y, Is.GreaterThan(port.Plan.QuayTopY + 4f));
            Assert.That(crew.FirstCraneOperator.Head.position.y, Is.GreaterThan(port.Plan.QuayTopY + 4f));
            bool focused = GameCursor.ApplicationFocused;
            var input = new InputTestFixture();
            input.Setup();
            try
            {
                GameInput.HandleApplicationFocus(true);
                var keyboard = InputSystem.AddDevice<Keyboard>();
                var mouse = InputSystem.AddDevice<Mouse>();
                yield return ReviewShot("operating", true);
                Vector3 west = port.Hooks[0].position;
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_pick"));
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_lowering"));
                Assert.That(station.Attached, Is.False);
                for (int frame = 0; frame < 18; frame++) yield return null;
                yield return ReviewShot("hatch", true);
                for (int frame = 0; frame < 110 && !station.Attached; frame++) yield return null;
                Assert.That(station.Attached, Is.True);
                Assert.That(Vector3.Distance(station.Contact, port.PickupContact(1)), Is.LessThan(.03f));
                yield return ReviewShot("loop", false, false);
                CheckContactShot(port.PickupContact(1));
                Assert.That(CityFishSupplySession.Shift.Manual, Is.Zero);
                GameSessionState.AdvanceGameTime(38f);
                yield return null;
                Assert.That(Vector3.Distance(west, port.Hooks[0].position), Is.GreaterThan(.2f));
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_align"));

                Vector3 start = station.Contact;
                input.Press(keyboard.dKey, queueEventOnly: true);
                for (int frame = 0; frame < 6; frame++) yield return null;
                input.Release(keyboard.dKey, queueEventOnly: true);
                Vector3 stopped = station.Contact;
                Assert.That(stopped.y, Is.GreaterThan(start.y + .5f));
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(stopped, station.Contact), Is.LessThan(.005f));
                input.Press(keyboard.dKey, queueEventOnly: true);
                for (int frame = 0; frame < 50 && station.Contact.y < port.Plan.Origin.y + 6.89f; frame++)
                {
                    yield return null;
                    Assert.That(Offset(start), Is.LessThan(.01f), "Lift clear of the hatch before slewing.");
                }
                yield return ReviewShot("high", false, false);
                for (int frame = 0; frame < 39; frame++) yield return null;
                yield return ReviewShot("swing", false, false);
                Assert.That(station.TryGrip(), Is.False);
                for (int frame = 0; frame < 60 && Offset(port.EastDrop) > 1.08f; frame++) yield return null;
                yield return ReviewShot("offset", true);
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_land"));
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return null;
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_lowering"));
                input.Release(keyboard.dKey, queueEventOnly: true);
                for (int frame = 0; frame < 40 && station.Contact.y > port.EastDrop.y + 1.7f; frame++) yield return null;
                yield return ReviewShot("lower", true);
                Assert.That(CityFishSupplySession.Shift.Manual, Is.Zero);
                for (int frame = 0; frame < 80 && station.Attached; frame++) yield return null;
                Assert.That(station.Attached, Is.False);
                Assert.That(Vector3.Distance(station.Contact, port.EastDrop), Is.LessThan(.03f));
                Assert.That(station.TryGrip(), Is.False);
                Assert.That(station.TryGetAim(out _, out _, out _), Is.False, "No marker over a departing cart.");
                Assert.That(CityFishSupplySession.Shift.Manual, Is.EqualTo(1));
                Assert.That(CityFishSupplySession.Due, Is.Zero);
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(balance));
                yield return null;
                CaptureCurrentCamera(camera, SceneIds.City, "port-dual-deck", 960, 540);
                CheckContactShot(port.EastDrop);
                Assert.That(Vector3.Distance(port.Cargo[2].position, port.EastTrolley.position), Is.LessThan(1f));
                input.Press(keyboard.aKey, queueEventOnly: true);
                for (int frame = 0; frame < 120 && Offset(port.PickupContact(1)) > .25f; frame++) yield return null;
                input.Release(keyboard.aKey, queueEventOnly: true);
                Assert.That(station.PromptKey, Is.EqualTo("interaction.port_crane_pick"));
                Assert.That(CityFishSupplySession.Shift.Manual, Is.EqualTo(1));
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                yield return null;
            }
            finally
            {
                input.TearDown();
                GameInput.HandleApplicationFocus(focused);
            }
            for (int frame = 0; frame < 155 && animation.IsActive; frame++)
            {
                late.Pending = sample;
                yield return null;
            }
            Object.Destroy(late);
            Assert.That(down && transfer && pull, Is.True);
            Assert.That(station.TryGetAim(out _, out _, out _), Is.False, "No landing sight after leaving.");
            Assert.That(animation.IsActive, Is.False);
            Assert.That(hero.InputEnabled, Is.True);
            Assert.That(hero.transform.position.y, Is.EqualTo(port.Plan.QuayTopY + PlayerFactory.GroundedRootOffset).Within(.1f));
            var point = station.transform.position + Vector3.up * 2.2f;
            yield return CapturePortSocialPose(camera, "port-dual-cabin", point + new Vector3(3.2f, 1.6f, -5f), point, 63);
            Assert.That(ascending, Has.All.GreaterThanOrEqualTo(3), "Ascent, planted boots per rung");
            Assert.That(descending, Has.All.GreaterThanOrEqualTo(3), "Descent, planted boots per rung");
            Assert.That(handholds, Has.All.GreaterThanOrEqualTo(3), "Alternating closed grips before the rails");
            SetPortForemanHour(13);
            yield return null;
            Assert.That(station.CanInteract(hero), Is.False);
            Assert.That(CityFishSupplySession.Due, Is.EqualTo(2));
            SetPortForemanHour(8);
            yield return null;
            Assert.That(CityFishSupplySession.Due, Is.EqualTo(2));
            Assert.That(crew.Foreman.Interaction.PrimaryOverride, Is.Not.Null, "Separate collection from accepting work");
            Assert.That(crew.Foreman.Interaction.PromptKey, Is.EqualTo("interaction.port_wage_or_work"));
            Assert.That(CityFishSupplySession.Shift.TryReserve(360), Is.True);
            Assert.That(CityFishSupplySession.Shift.TryLand(360, true), Is.True);
            Assert.That(CityFishSupplySession.Due, Is.EqualTo(2), "Today's shift remains open");
            var saved = CityFishSupplySession.CaptureWages();
            CityFishSupplySession.RestoreWages(saved);
            SetPortForemanHour(13);
            yield return null;
            Assert.That(CityFishSupplySession.Due, Is.EqualTo(4));
            var boss = crew.Foreman.Interaction;
            Assert.That(boss.PromptKey, Is.EqualTo("interaction.port_wage_collect"));
            boss.Interact(hero);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(balance + 4));
            Assert.That(CityFishSupplySession.Collect(), Is.Zero);

            void SampleLadder()
            {
                bool up = animation.Phase == PlayerAnimatedInteractionPhase.Entering;
                if (!up && animation.Phase != PlayerAnimatedInteractionPhase.Exiting) return;
                float progress = animation.PhaseProgress;
                if (up)
                {
                    Shoot(ref pull, .19f, "pull");
                    Shoot(ref climb, .38f, "up");
                    Shoot(ref transfer, .735f, "transfer");
                }
                else Shoot(ref down, .515f, "down");

                void Shoot(ref bool taken, float time, string name)
                {
                    if (taken || progress < time) return;
                    taken = true;
                    CaptureCurrentCamera(camera, SceneIds.City, "port-dual-" + name, 960, 540);
                }

                int[] plants = up ? ascending : descending;
                for (int index = 0; index < plants.Length; index++)
                {
                    bool isLeft = index % 2 == 0;
                    Vector3 rung = Vector3.Lerp(first, last, index / 8f);
                    Vector3 ankle = (isLeft ? body.Anchors.LeftFoot : body.Anchors.RightFoot).position;
                    Vector3 planted = rung + new Vector3(isLeft ? -.115f : .115f, .126f, -.14f);
                    if (Vector3.Distance(ankle, planted) < .025f) plants[index]++;
                    if (index < 3 || (isLeft ? fingers.LeftGripWeight : fingers.RightGripWeight) < .9f) continue;
                    var part = isLeft ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand;
                    body.TryGetPart(part, out var hand);
                    Vector3 centre = hand.Bone.position + hand.Bone.rotation *
                        fingers.GetAnatomicalFrame(isLeft).CylinderCentreInHand;
                    if (Vector3.Distance(centre, rung + Vector3.right * (isLeft ? -.19f : .19f)) < .04f)
                        handholds[index - 3]++;
                }
            }

            IEnumerator ReviewShot(string name, bool ready, bool near = true)
            {
                // Let the port place the visible hook, then let the camera frame it.
                yield return null;
                yield return null;
                CaptureCurrentCamera(camera, SceneIds.City, "port-dual-" + name, 960, 540);
                Assert.That(station.TryGetAim(out Vector3 plumb, out Vector3 goal, out bool inReach), Is.True);
                Assert.That(inReach, Is.EqualTo(ready), name);
                Vector3 hook = port.VisibleEastContact;
                Vector3 destination = station.Attached
                    ? port.EastTrolley.position + Vector3.up * .45f : port.PickupContact(1);
                Assert.That(Vector3.Distance(goal, destination), Is.LessThan(.005f));
                Assert.That(Vector3.Distance(plumb, new Vector3(hook.x, goal.y, hook.z)), Is.LessThan(.005f));
                InView(port.Hooks[1].position);
                InView(hook);
                if (station.Attached) InView(port.Cargo[1].position);
                if (near)
                {
                    InView(plumb);
                    InView(goal);
                    if (name == "lower")
                    {
                        Assert.That(Vector3.Distance(plumb, goal), Is.LessThan(.06f));
                        Assert.That(Vector3.Distance(camera.transform.position, hook), Is.LessThan(8f));
                    }
                    if (name == "offset") Assert.That(Vector3.Distance(plumb, goal), Is.GreaterThan(.6f));
                }

                void InView(Vector3 point)
                {
                    Vector3 v = camera.WorldToViewportPoint(point);
                    Assert.That(v.z > 0 && v.x > .1f && v.x < .9f && v.y > .15f && v.y < .91f,
                        Is.True, $"{name} cropped {point} at {v}");
                }
            }

            void CheckContactShot(Vector3 point)
            {
                Assert.That(Vector3.Distance(port.VisibleEastContact, point), Is.LessThan(.06f));
                Assert.That(Vector3.Distance(camera.transform.position, port.VisibleEastContact), Is.LessThan(6f));
            }

            float Offset(Vector3 point) => Vector3.ProjectOnPlane(station.Contact - point, Vector3.up).magnitude;
        }

        private static IEnumerator VerifyPortTimetable(CityGameRoot city, CityPortController port)
        {
            var supply = city.Cannery;
            Assert.That(port.Plan.IsAtDocks(city.Player.GameObject.transform.position), Is.False);
            Assert.That(CityPortCycle.Sample(CityPortCycle.ScheduledSeconds(0, 419.999d, 0d)).Stage,
                Is.EqualTo(CityPortCycleStage.Prepare));
            Assert.That(CityPortCycle.Sample(CityPortCycle.ScheduledSeconds(0, 420d, 0d)).Stage,
                Is.EqualTo(CityPortCycleStage.Unload));
            Assert.That(CityPortCycle.Sample(CityPortCycle.ScheduledSeconds(0, 839.999d, CityPortCycle.IdleStartSeconds)).Stage,
                Is.EqualTo(CityPortCycleStage.Secure));
            Assert.That(CityPortCycle.Sample(CityPortCycle.ScheduledSeconds(0, 840d, 0d)).Stage,
                Is.EqualTo(CityPortCycleStage.Unmoor));

            supply.AutoAdvance = true;
            SetPortForemanHour(6);
            yield return null;
            Assert.That(port.Snapshot.VesselPresent, Is.False);
            SetPortForemanHour(7);
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Unload));
            Assert.That(FlatDistance(port.Vessel.position, port.Plan.World(port.Plan.SampleVesselPosition(1f))), Is.LessThan(.02f));
            long batch = port.Snapshot.CycleIndex;
            SetPortForemanHour(13);
            CityFishSupplySession.AdvanceScheduled(supply.Cycle, 1f, double.PositiveInfinity);
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Secure));
            SetPortForemanHour(14);
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Unmoor));
            GameSessionState.AdvanceGameTime((float)CityPortCycle.UnmoorDurationSeconds);
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Depart));
            SetPortForemanHour(15);
            yield return null;
            Assert.That(port.Snapshot.VesselPresent, Is.False);
            Assert.That(supply.Snapshot.Batch, Is.EqualTo(batch));
            SetPortForemanHour(7);
            yield return null;
            Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Unload));
            Assert.That(port.Snapshot.CycleIndex, Is.EqualTo(batch + 1));
            supply.AutoAdvance = false;

            static float FlatDistance(Vector3 a, Vector3 b) =>
                Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }

        [UnityTest]
        [Explicit("Passive port construction: imported metres, crew/cart clearance and actual day/night detail frames.")]
        public IEnumerator CityPortConstructionDetails() => CaptureFocusedPort(CapturePortConstructionDetails);

        [UnityTest]
        [Explicit("Crane fixtures, empty night quay, moving cargo lights and clear truck sweep.")]
        public IEnumerator CityPortCraneLighting() => CaptureFocusedPort(CapturePortCraneLighting);

        private static IEnumerator CapturePortCraneLighting(Camera camera, CityGameRoot city,
            CityPortController port, CityPortCrew crew)
        {
            Type setup = Type.GetType("BarPromenade.Editor.CityPortAssetSetup, BarPromenade.Editor");
            Assert.That(setup, Is.Not.Null);
            setup.GetMethod("ValidateOrThrow").Invoke(null, null);
            double emptyQuay = CityPortCycle.CycleDurationSeconds - 2d;
            port.ApplyAt(emptyQuay, 15f);
            Assert.That(port.Snapshot.VesselPresent, Is.False);
            GameSessionState.AdvanceGameTime((float)((21d * 60d - GameSessionState.GameTimeOfDayMinutes) /
                GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime(true);
            yield return null;

            Light west = AssertFloodlight(port.Dock, "QuayFloodWest");
            Light east = AssertFloodlight(port.Dock, "QuayFloodEast");
            Assert.That(west.cookie, Is.Not.Null);
            Assert.That(east.cookie, Is.Not.Null);
            Light westBoom = AssertFloodlight(port.Booms[0], "CraneLoadLamp");
            Assert.That(port.Booms.Length, Is.EqualTo(1));
            foreach (Transform crane in port.CraneBases)
            {
                Transform head = CityPortAssetProvider.FindPart(crane.gameObject, "CraneHead");
                Assert.That(AssertFloodlight(crane, "CraneMechanismLamp").transform.IsChildOf(head), Is.True);
                Assert.That(AssertFloodlight(crane, "CraneControlLamp").transform.IsChildOf(head), Is.False);
            }
            Vector3 westDirection = west.transform.forward;
            Vector3 eastDirection = east.transform.forward;
            Quaternion westBoomRotation = westBoom.transform.rotation;
            Physics.SyncTransforms();
            ValidatePortTruckSweep(port, city);

            yield return CapturePort(camera, city, port, crew, emptyQuay, "port-crane-night-empty-west",
                new Vector3(-15.6f, 3.22f, -8.75f), new Vector3(-.5f, 4.2f, -2.6f), 73f);
            yield return CapturePort(camera, city, port, crew, emptyQuay, "port-crane-night-empty-east",
                new Vector3(14.5f, 3.22f, -2.8f), new Vector3(-1f, 4.35f, -3.55f), 73f);
            yield return CapturePort(camera, city, port, crew, emptyQuay, "port-crane-night-empty-centre",
                new Vector3(-1f, 3.22f, -10.5f), new Vector3(.2f, 4.25f, -2.5f), 76f);

            double slew = CityPortCycle.UnloadStartSeconds + 16d;
            yield return CapturePort(camera, city, port, crew, slew, "port-crane-night-west-transfer",
                new Vector3(-12.8f, 3.5f, -7.8f), new Vector3(-5f, 5.7f, .3f));
            Assert.That(Quaternion.Angle(westBoomRotation, westBoom.transform.rotation), Is.GreaterThan(25f));
            yield return CapturePort(camera, city, port, crew, slew + CityPortCycle.CargoDurationSeconds,
                "port-crane-night-east-transfer", new Vector3(12.4f, 3.55f, -2.75f), new Vector3(5f, 5.45f, .2f));
            Assert.That(west.transform.forward, Is.EqualTo(westDirection));
            Assert.That(east.transform.forward, Is.EqualTo(eastDirection));

            CityFishSupplySession.TryStart(true);
            city.Cannery.ApplyAt(city.Cannery.Cycle.TransferUnitStart(CityFishSupplyStage.LoadFish, 1) + 4d);
            yield return CapturePort(camera, city, port, crew, emptyQuay, "port-crane-night-truck-yard",
                new Vector3(15.2f, 3.9f, -31.6f), new Vector3(13.4f, 2.25f, -18.55f), 73f);
        }

        private static Light AssertFloodlight(Transform model, string name)
        {
            Transform origin = CityPortAssetProvider.FindPart(model.gameObject, "ANCHOR_" + name);
            Transform aim = CityPortAssetProvider.FindPart(model.gameObject, "ANCHOR_" + name + "Aim");
            Renderer lens = CityPortAssetProvider.FindPart(model.gameObject, name + "Glass").GetComponent<Renderer>();
            Light light = origin.GetComponentInChildren<Light>();
            Assert.That(light != null && light.isActiveAndEnabled && light.type == LightType.Spot, Is.True, name);
            Assert.That(Vector3.Distance(origin.position, light.transform.position), Is.LessThan(.01f), name);
            Assert.That(Vector3.Distance(lens.bounds.center, light.transform.position), Is.LessThan(.05f), name);
            Assert.That(Vector3.Angle(aim.position - origin.position, light.transform.forward), Is.LessThan(.1f), name);
            return light;
        }

        private static IEnumerator CapturePortConstructionDetails(Camera camera, CityGameRoot city,
            CityPortController port, CityPortCrew crew)
        {
            Type setup = Type.GetType("BarPromenade.Editor.CityPortAssetSetup, BarPromenade.Editor");
            Assert.That(setup, Is.Not.Null);
            setup.GetMethod("ValidateOrThrow").Invoke(null, null);
            port.Plan.ValidateOrThrow();
            double elapsed = CityPortCycle.UnloadStartSeconds + 16d;
            port.ApplyAt(elapsed, 15f);
            crew.ApplyAt(elapsed);
            Physics.SyncTransforms();
            ValidatePortPassiveDetails(port, crew, city);
            var cannery = city.Cannery;
            var door = CityPortAssetProvider.FindPart(port.Dock.gameObject, "MOVE_EastLoadingDoor");
            float closedDoorY = door.position.y;
            double loading = cannery.Cycle.TransferUnitStart(CityFishSupplyStage.LoadFish, 1) + 4d;
            CityFishSupplySession.TryStart(true);
            foreach (int hour in new[] { 12, 21 })
            {
                GameSessionState.AdvanceGameTime((float)((hour * 60d - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                yield return null;
                string phase = hour == 12 ? "day" : "night";
                string prefix = "port-construction-" + phase;
                cannery.ApplyAt(0d);
                Assert.That(door.position.y, Is.EqualTo(closedDoorY).Within(.01f));
                Assert.That(Vector3.Distance(cannery.Truck.position, door.position), Is.GreaterThan(15f));
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-entrance",
                    new Vector3(25.5f, 3.22f, -24.6f), new Vector3(8f, 2.28f, -12f), 62f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-apron",
                    new Vector3(14.9f, 3.22f, -32.3f), new Vector3(15.5f, 2.6f, -15.5f), 66f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-whole-yard",
                    new Vector3(12.2f, 3.44f, -34.4f), new Vector3(12.3f, 2.6f, -17f), 72f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-west-apron",
                    new Vector3(11.4f, 3.22f, -32.7f), new Vector3(5.7f, 2.8f, -28.6f), 56f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-returns",
                    new Vector3(20.15f, 3.22f, -24.9f), new Vector3(24.9f, 2.75f, -20.8f), 56f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-yard",
                    new Vector3(13.5f, 3.22f, -20.6f), new Vector3(4.6f, 2.55f, -15.4f), 58f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-canopy",
                    new Vector3(15.5f, 3.22f, -9.7f), new Vector3(8.5f, 2.3f, -6.8f), 58f);
                yield return CapturePort(camera, city, port, crew, elapsed, prefix + "-quay",
                    new Vector3(-17.25f, 3.22f, -11.7f), new Vector3(-10.8f, 2.4f, -3.4f), 58f);
                cannery.ApplyAt(loading);
                Assert.That(cannery.Snapshot.Stage, Is.EqualTo(CityFishSupplyStage.LoadFish));
                Assert.That(door.position.y, Is.GreaterThan(closedDoorY + 2.9f));
                Assert.That(cannery.Truck.gameObject.activeInHierarchy, Is.True);
                yield return CapturePort(camera, city, port, crew, port.ElapsedSeconds, prefix + "-loading",
                    new Vector3(13.5f, 3.22f, -20.6f), new Vector3(4.6f, 2.55f, -15.4f), 58f);
            }
            Debug.Log("CITY PORT CONSTRUCTION DETAILS OK: wear binding, passive fittings, clear crew and truck paths, and day/night route frames.");
        }

        [UnityTest]
        [Explicit("Working fishing port: imported metres, complete finite visit, physical transfers, lifecycle and day/night frames.")]
        public IEnumerator CityPort()
        {
            Type setup = Type.GetType("BarPromenade.Editor.CityPortAssetSetup, BarPromenade.Editor");
            Assert.That(setup, Is.Not.Null);
            setup.GetMethod("ValidateOrThrow").Invoke(null, null);
            ValidatePortTimeline();
            GameSessionState.BeginNewGame();
            GameSessionState.TryStartGameTimeFromWake();
            GameSessionState.AdvanceGameTime((float)(360f / GameTimeState.GameMinutesPerRealSecond));
            CityGameRoot city = null;
            CityPortController port = null;
            CityPortCrew crew = null;
            yield return Capture(SceneIds.City, () =>
            {
                city = Object.FindAnyObjectByType<CityGameRoot>();
                return city != null && city.IsInitialized ? city : null;
            }, () =>
            {
                port = Object.FindAnyObjectByType<CityPortController>();
                crew = Object.FindAnyObjectByType<CityPortCrew>();
                Assert.That(port, Is.Not.Null);
                Assert.That(crew, Is.Not.Null);
                if (city.Cannery != null)
                {
                    city.Cannery.AutoAdvance = false;
                    city.Cannery.ForcePresentation = true;
                }
                port.AutoAdvance = false;
                port.ForcePresentation = true;
                port.ApplyAt(CityPortCycle.UnloadStartSeconds, 15f);
                crew.ApplyAt(port.ElapsedSeconds);
                city.Player.Motor.SetInputEnabled(false);
                return new[] { Shot.At("port-00-berth-public-east",
                    port.Plan.World(new Vector3(18.5f, CityPortPlan.DeckHeight + EyeHeight, -5f)),
                    port.Plan.World(new Vector3(0f, 3f, 3.2f)), 68f) };
            });

            Camera camera = Camera.main;
            foreach (Renderer renderer in city.Player.GameObject.GetComponentsInChildren<Renderer>())
                renderer.enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            CityPortPlan plan = port.Plan;
            Assert.That(city.World.SeacoastPlan.Port, Is.Not.Null);
            plan.ValidateOrThrow();
            Assert.That(crew.WorkerCount, Is.EqualTo(5));
            // Static paving must be measured below the delivery truck that
            // shares this yard. Restore its collision before physical cargo work.
            var deliveryColliders = new List<Collider>();
            if(city.Cannery != null)
                foreach(Collider collider in city.Cannery.Truck.GetComponentsInChildren<Collider>(true))
                    if(collider.enabled) { deliveryColliders.Add(collider); collider.enabled=false; }
            try
            {
                Physics.SyncTransforms();
                ValidatePortMeshesAndGround(port, city);
                ValidatePortAccess(port, city);
            }
            finally
            {
                foreach(Collider collider in deliveryColliders)
                    if(collider != null) collider.enabled=true;
                Physics.SyncTransforms();
            }
            ValidatePortCargoCycle(port);

            // A cold reconstruction from the same timestamp must not depend on
            // the previous frame's parenting, cargo counters or missed events.
            int lastCargo = CityPortCycle.CargoCount - 1;
            double seek = CityPortCycle.UnloadStartSeconds + lastCargo * CityPortCycle.CargoDurationSeconds + 31d;
            port.ApplyAt(seek, 15f);
            Vector3 savedCargo = port.Cargo[lastCargo].position;
            Vector3 savedCart = port.Trolley.position;
            Quaternion savedCartRotation = port.Trolley.rotation;
            int savedStored = port.Snapshot.StoredCargo;
            port.ApplyAt(30 * CityPortCycle.CycleDurationSeconds + 5d, 500f);
            port.ApplyAt(seek, 15f);
            Assert.That(port.Cargo[lastCargo].position, Is.EqualTo(savedCargo));
            Assert.That(port.Trolley.position, Is.EqualTo(savedCart));
            Assert.That(port.Snapshot.StoredCargo, Is.EqualTo(savedStored));
            var reconstructedHost = new GameObject("Port Reconstruction Probe");
            reconstructedHost.SetActive(false);
            try
            {
                CityPortController reconstructed = CityPortController.Build(reconstructedHost.transform, plan);
                reconstructed.AutoAdvance = false;
                reconstructed.ForcePresentation = true;
                reconstructed.ApplyAt(seek, 15f);
                Assert.That(reconstructed.Cargo[lastCargo].position, Is.EqualTo(savedCargo));
                Assert.That(reconstructed.Trolley.position, Is.EqualTo(savedCart));
                Assert.That(Quaternion.Angle(reconstructed.Trolley.rotation, savedCartRotation), Is.LessThan(.001f));
                Assert.That(reconstructed.Snapshot.StoredCargo, Is.EqualTo(savedStored));
            }
            finally { Object.DestroyImmediate(reconstructedHost); }

            // The real clock and controller stay fixed while pause owns time.
            port.AutoAdvance = true;
            yield return null;
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                double stopped = port.ElapsedSeconds;
                Vector3 stoppedVessel = port.Vessel.position;
                Vector3 stoppedCart = port.Trolley.position;
                yield return null;
                yield return null;
                Assert.That(port.ElapsedSeconds, Is.EqualTo(stopped));
                Assert.That(port.Vessel.position, Is.EqualTo(stoppedVessel));
                Assert.That(port.Trolley.position, Is.EqualTo(stoppedCart));
            }
            port.AutoAdvance = false;
            port.ApplyAt(seek, 15f);
            city.Player.Motor.Teleport(plan.World(new Vector3(100f, 3f, -100f)));
            camera.transform.position = plan.World(new Vector3(-100f, 20f, -100f));
            yield return null;
            Assert.That(port.Vessel.gameObject.activeInHierarchy, Is.True,
                "Forced capture presentation retains the vessel while the observer leaves.");
            Assert.That(port.Trolley.position, Is.EqualTo(savedCart));
            Assert.That(port.Snapshot.StoredCargo, Is.EqualTo(savedStored));

            CityPortSound sound = Object.FindAnyObjectByType<CityPortSound>();
            Assert.That(sound, Is.Not.Null);
            Assert.That(sound.IsInitialized, Is.True);
            double landing = CityPortCycle.UnloadStartSeconds + CityPortCycle.LandedAtSeconds;
            port.ApplyAt(landing - .02d, 15f);
            sound.Advance(landing - .02d, .02f, true);
            int contacts = sound.ContactsPlayed;
            port.ApplyAt(landing + .02d, 15f);
            sound.Advance(landing + .02d, .04f, true);
            Assert.That(sound.ContactsPlayed, Is.EqualTo(contacts + 1));
            sound.Advance(landing + .02d, .04f, true);
            sound.Advance(landing + 100 * CityPortCycle.CycleDurationSeconds, .02f, true);
            Assert.That(sound.ContactsPlayed, Is.EqualTo(contacts + 1), "Repeated samples and time leaps do not replay impacts.");
            Assert.That(sound.EngineSource.transform.position,
                Is.EqualTo(CityPortAssetProvider.FindPart(port.Vessel.gameObject, "ANCHOR_Engine").position));
            foreach (AudioSource source in sound.GetComponentsInChildren<AudioSource>(true))
            {
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
                Assert.That(source.dopplerLevel, Is.Zero);
                Assert.That(source.outputAudioMixerGroup, Is.Not.Null);
            }

            yield return CapturePort(camera, city, port, crew, 36d, "port-01-approach",
                new Vector3(18.5f, 3.22f, -5f), new Vector3(23f, 3f, 14f));
            yield return CapturePort(camera, city, port, crew, 84d, "port-02-mooring",
                new Vector3(-19.5f, 3.22f, -2f), new Vector3(-7f, 2f, 1f));
            double unload = CityPortCycle.UnloadStartSeconds;
            yield return CapturePort(camera, city, port, crew, unload + 5.8d, "port-03-hook-in-open-hold",
                new Vector3(-5f, 8f, -3f), new Vector3(-4f, .3f, 1.85f));
            yield return CapturePort(camera, city, port, crew, unload + 10d, "port-04-hoist",
                new Vector3(-19.5f, 3.22f, -5f), new Vector3(-4f, 5f, 1.85f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-05-slew",
                new Vector3(-19.5f, 3.22f, -8f), new Vector3(-9f, 6f, -2f));
            yield return CapturePort(camera, city, port, crew, unload + 25.5d, "port-06-trolley-landing",
                new Vector3(-19.5f, 3.22f, -10f), new Vector3(-4f, 2.5f, -6f));
            yield return CapturePort(camera, city, port, crew, unload + 31d, "port-07-warehouse-transfer",
                new Vector3(8f, 3.22f, -11f), new Vector3(0f, 2.5f, -12f));
            yield return CapturePort(camera, city, port, crew, unload + CityPortCycle.StoredAtSeconds - .02d, "port-08-hidden-store-handoff",
                new Vector3(0f, 3.22f, -9f), new Vector3(0f, 2.5f, -16f));
            double depart = unload + CityPortCycle.UnloadDurationSeconds +
                CityPortCycle.SecureDurationSeconds + CityPortCycle.UnmoorDurationSeconds;
            yield return CapturePort(camera, city, port, crew, depart + 30d, "port-09-departure",
                new Vector3(18.5f, 3.22f, -5f), new Vector3(24f, 3f, 12f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-10-unpaved-backshore",
                new Vector3(22f, 4.22f, -37f), new Vector3(3f, 3.2f, -37f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-11-west-ramp",
                new Vector3(-29f, 2.5f, -20.5f), new Vector3(-23f, 2f, -15f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-12-breakwater-public",
                new Vector3(-23f, 3.22f, 24f), new Vector3(-4f, 5f, 1f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-15-street-service-junction",
                new Vector3(48f, 4.5f, -46f), new Vector3(44f, 2f, -30f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-16-truck-yard-loading-bay",
                new Vector3(25f, 3.22f, -18f), new Vector3(5f, 2.7f, -17f));
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-17-shared-access-road",
                new Vector3(42f, 4.2f, -36.5f), new Vector3(49.5f, 2.5f, -27.5f));
            yield return CapturePort(camera, city, port, crew, unload + 25.5d, "port-18-crane-operator-contact",
                new Vector3(-.4f, 3.22f, -5.1f), new Vector3(-2.1f, 2.9f, -2.7f));

            GameSessionState.AdvanceGameTime((float)((21d * 60d - GameSessionState.GameTimeOfDayMinutes) / GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime(true);
            yield return null;
            yield return CapturePort(camera, city, port, crew, unload + 16d, "port-13-night-working-quay",
                new Vector3(-19.5f, 3.22f, -9f), new Vector3(-4f, 5f, -1f));
            yield return CapturePort(camera, city, port, crew, unload + 31d, "port-14-night-cold-store",
                new Vector3(8f, 3.22f, -11f), new Vector3(0f, 3f, -12f));
            Assert.That(camera.farClipPlane, Is.EqualTo(96f));
            Assert.That(crew.CaptainHandsMatch, Is.True);
            Assert.That(crew.CraneHandsMatch, Is.True);
            Assert.That(crew.TrolleyHandsMatch, Is.True);
            port.gameObject.SetActive(false);
            foreach (AudioSource source in sound.GetComponentsInChildren<AudioSource>(true))
                Assert.That(source.isPlaying, Is.False, "Port disable releases its physical voices.");
            Assert.That(crew.gameObject.activeInHierarchy, Is.False);
            Debug.Log("CITY PORT ACCEPTANCE OK: imported metres, shared graded access and forward truck turns, unpaved former footpath, berth and departure clearance, finite cage custody, cold-store concealment, session reconstruction, pause, independent presence, spatial audio and day/night public frames.");
        }

        private static void ValidatePortTimeline()
        {
            Assert.That(CityPortCycle.CargoCount, Is.EqualTo(3));
            Assert.That(CityPortCycle.CycleDurationSeconds, Is.EqualTo(432d));
            double[] durations = { CityPortCycle.ApproachDurationSeconds, CityPortCycle.MoorDurationSeconds,
                CityPortCycle.PrepareDurationSeconds, CityPortCycle.UnloadDurationSeconds,
                CityPortCycle.SecureDurationSeconds, CityPortCycle.UnmoorDurationSeconds,
                CityPortCycle.DepartDurationSeconds, CityPortCycle.IdleDurationSeconds };
            double boundary = 0d;
            for (int stage = 0; stage < durations.Length; stage++)
            {
                CityPortCycleSnapshot now = CityPortCycle.Sample(boundary);
                Assert.That(now.Stage, Is.EqualTo((CityPortCycleStage)stage));
                Assert.That(now.StageProgress, Is.Zero);
                if (stage > 0) Assert.That(CityPortCycle.Sample(boundary - .001d).Stage,
                    Is.EqualTo((CityPortCycleStage)(stage - 1)));
                boundary += durations[stage];
            }
            Assert.That(boundary, Is.EqualTo(CityPortCycle.CycleDurationSeconds));
            Assert.That(CityPortCycle.Sample(boundary).CycleIndex, Is.EqualTo(1));
            Assert.That(CityPortCycle.Sample(boundary).StoredCargo, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => CityPortCycle.Sample(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => CityPortCycle.Sample(double.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => CityPortCycle.Sample(-1d));
        }

        [UnityTest]
        [Explicit("Trawler geometry, cargo custody over one visit and public views in dry and wet weather.")]
        public IEnumerator CityTrawlerVisit() => CaptureFocusedPort(CaptureTrawlerVisit);

        private static IEnumerator CaptureTrawlerVisit(Camera camera, CityGameRoot city,
            CityPortController port, CityPortCrew crew)
        {
            double unload = CityPortCycle.UnloadStartSeconds;
            bool automaticWeather = city.Weather.enabled;
            float previousRain = city.Rain.Intensity;
            float previousSeaRain = CityWaterResources.RainIntensity;
            var previousWetness = CityWetSurfaceRegistry.CaptureCheckpoint();
            try
            {
                city.Weather.enabled = false;
                SetWeather(12, 0f);
                yield return CapturePort(camera, city, port, crew, unload, "trawler-berth-final",
                    new Vector3(18.5f, CityPortPlan.DeckHeight + EyeHeight, -5f), new Vector3(0f, 3f, 3.2f), 68f);
                yield return CapturePort(camera, city, port, crew, 55d, "trawler-approach",
                    new Vector3(12f, 3.22f, -2.8f), Vector3.zero);
                Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Approach));
                yield return CapturePort(camera, city, port, crew, unload + 10d, "trawler-quay-day",
                    new Vector3(9.0f, 3.22f, -2.8f), new Vector3(2f, 2.4f, 3.2f), 74f);
                yield return CapturePort(camera, city, port, crew, 84d, "trawler-bow-day",
                    new Vector3(-13.4f, 3.22f, -2.4f), new Vector3(-5.3f, 2f, 3.2f), 70f);
                yield return CapturePort(camera, city, port, crew, unload + 10d, "trawler-rig-day",
                    new Vector3(-10.4f, 3.22f, -1.8f), new Vector3(-5.8f, 2.65f, 3.2f), 57f);
                yield return CapturePort(camera, city, port, crew, unload + 7d, "trawler-open-hold",
                    new Vector3(-4f, 5.55f, -.75f), new Vector3(-4f, 1.15f, 3.2f), 66f);
                Assert.That(crew.CaptainHandsMatch && crew.CraneHandsMatch, Is.True);
                CheckTrawlerFrame("trawler-open-hold");
                SetWeather(21, 1f);
                yield return CapturePort(camera, city, port, crew, unload + 10d, "trawler-quay-rain-night",
                    new Vector3(9f, 3.22f, -2.8f), new Vector3(2f, 2.4f, 3.2f), 74f);
                CheckTrawlerFrame("trawler-quay-rain-night");
                double depart = unload + CityPortCycle.UnloadDurationSeconds +
                    CityPortCycle.SecureDurationSeconds + CityPortCycle.UnmoorDurationSeconds;
                yield return CapturePort(camera, city, port, crew, depart + 12d, "trawler-departure",
                    new Vector3(12f, 3.22f, -2.8f), Vector3.zero);
                Assert.That(port.Snapshot.Stage, Is.EqualTo(CityPortCycleStage.Depart));
                ValidateTrawlerFinishes(port);
                var shaft = CityPortAssetProvider.FindPart(port.Vessel.gameObject, "SearchlightBeam").GetComponent<Renderer>();
                var beamProperties = new MaterialPropertyBlock();
                shaft.GetPropertyBlock(beamProperties);
                Assert.That(beamProperties.GetFloat("_SoftShaft"), Is.EqualTo(1f));
                ValidatePortCargoCycle(port);
            }
            finally
            {
                city.Rain.SetIntensity(previousRain);
                CityWaterResources.SetRainIntensity(previousSeaRain);
                CityWetSurfaceRegistry.RestoreCheckpoint(previousWetness);
                city.Weather.enabled = automaticWeather;
            }

            void SetWeather(int hour, float rain)
            {
                GameSessionState.AdvanceGameTime((float)((hour*60d - GameSessionState.GameTimeOfDayMinutes)
                    / GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                city.Rain.SetIntensity(rain);
                CityWaterResources.SetRainIntensity(rain);
                CityWetSurfaceRegistry.SetImmediate(rain);
            }
        }

        private static void CheckTrawlerFrame(string frame)
        {
            string path = Path.Combine(Application.dataPath, "..", "Captures", "City", frame + ".png");
            var image = new Texture2D(2, 2);
            try
            {
                Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True);
                Color32[] pixels = image.GetPixels32();
                int magenta = 0;
                for (int i = 0; i < pixels.Length; i += 17)
                {
                    Color32 p = pixels[i];
                    if (p.r > 120 && p.b > 120 && p.r > 1.7f * p.g && p.b > 1.7f * p.g)
                        magenta++;
                }
                Assert.That(magenta, Is.LessThan(20), frame + " contains error-shader pixels");
            }
            finally { Object.DestroyImmediate(image); }
        }

        private static void ValidateTrawlerFinishes(CityPortController port)
        {
            Texture2D pigment = Resources.Load<Texture2D>("City/Port/TrawlerAlbedo");
            Texture2D response = Resources.Load<Texture2D>("City/Port/TrawlerResponse");
            Assert.That(pigment.width, Is.EqualTo(2048));
            Assert.That(response.width, Is.EqualTo(pigment.width));
            var finish = Resources.Load<Material>("City/Port/TrawlerFinish");
            foreach (string name in new[] { "TrawlerVisible__ShellPlates", "TrawlerVisible__Deck", "TrawlerVisible__CabinPaint",
                         "HatchLeafA__HatchPaint", "HatchLeafB__HatchPaint" })
            {
                Renderer renderer = CityPortAssetProvider.FindPart(port.Vessel.gameObject, name).GetComponent<Renderer>();
                Assert.That(renderer.sharedMaterial, Is.SameAs(finish), name);
                Assert.That(finish.GetTexture("_BaseMap"), Is.SameAs(pigment), name);
                Assert.That(finish.GetTexture("_GroundResponse"), Is.SameAs(response), name);
                Assert.That(finish.GetFloat("_GroundCityClimate"), Is.EqualTo(1f), name);
            }
        }

        private static void ValidatePortMeshesAndGround(CityPortController port, CityGameRoot city)
        {
            // The searchlight volume extends beyond the bow and is not part of the hull.
            Transform body = CityPortAssetProvider.FindPart(port.Vessel.gameObject, "TrawlerVisible");
            Bounds vessel = PortLocalMeshBounds(port.Vessel, body);
            Assert.That(vessel.size.z, Is.InRange(20f, 21.5f));
            Assert.That(vessel.size.x, Is.InRange(5.3f, 5.8f));
            Assert.That(vessel.min.y, Is.EqualTo(-CityPortPlan.VesselDraft).Within(.025f));
            Assert.That(port.Dock.GetComponentsInChildren<MeshCollider>(true).Length, Is.GreaterThanOrEqualTo(5));
            foreach (CityOpenAreaAccessDescriptor access in city.Layout.OpenAreaAccesses)
                if (access.Feature == CityAreaFeatureKind.NorthWaterfront)
                    Debug.Log("PORT COAST ACCESS local=" + (access.Center - port.Plan.Origin) +
                        " outward=" + access.OutwardNormal);
            foreach (Vector3 local in new[] { new Vector3(0f, 1.5f, -20.5f),
                new Vector3(-30f, .32f, -20.5f), new Vector3(21f, 1.5f, -18f) })
            {
                Vector3 point = port.Plan.World(local);
                bool found = CityTerrainSurfacePlan.TrySampleGroundTop(city.Layout,
                    new Vector2(point.x, point.z), out float sand, out _);
                Debug.Log("PORT TERRAIN INTERFACE local=" + local + " sampled=" +
                    (found ? sand.ToString("F3") : "none") + " authored_top=" + point.y.ToString("F3"));
            }
            Physics.SyncTransforms();
            Assert.That(city.World.WalkableArea.Contains(port.Plan.World(new Vector3(-28f, 0f, -6f)), .3f),
                Is.False, "The water beside a narrow ramp must not become an invisible extension of the quay.");
            foreach (Vector3 local in new[] { new Vector3(-19.5f, 1.5f, -6f),
                new Vector3(0f, 1.5f, -20.5f), new Vector3(-23f, 1.5f, 20f),
                new Vector3(-28f, .91f, -20.5f), new Vector3(21f, 1.5f, -18f) })
            {
                Vector3 expected = port.Plan.World(local);
                Assert.That(city.World.WalkableArea.Contains(expected, .3f), Is.True);
                Assert.That(Physics.Raycast(expected + Vector3.up * 6f, Vector3.down,
                    out RaycastHit hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(hit.collider.transform.IsChildOf(port.transform), Is.True,
                    "The authored quay, yard and ramp must be the actual exposed ground: " + local);
                Assert.That(hit.point.y, Is.EqualTo(expected.y).Within(.08f));
            }
        }

        private static void ValidatePortPassiveDetails(CityPortController port, CityPortCrew crew, CityGameRoot city)
        {
            AssertPortDetailEnvelope(port, "DockCanopyStructure", new Vector3(5.5f, 1.5f, -9.2f),
                new Vector3(13.5f, 4.485f, -4.4f), new Vector3(6f, 2f, 3f));
            AssertPortDetailEnvelope(port, "DockServiceRack", new Vector3(12.27f, 1.5f, -8.7f),
                new Vector3(13.3f, 2.95f, -6.4f), new Vector3(.65f, 1.3f, 1.8f));
            AssertPortDetailEnvelope(port, "DockWarehouseServiceDetails", new Vector3(4.1f, 1.53f, -17.9f),
                new Vector3(4.65f, 4.11f, -15.5f), new Vector3(.25f, 2f, 1.8f));
            AssertPortDetailEnvelope(port, "DockWashHose", new Vector3(4.1f, 1.81f, -18.83f),
                new Vector3(4.43f, 2.76f, -18.19f), new Vector3(.2f, .7f, .48f));
            AssertPortDetailEnvelope(port, "DockNetBench", new Vector3(-15.75f, 1.5f, -9.55f),
                new Vector3(-14.46f, 2.53f, -7.05f), new Vector3(1.1f, .9f, 2.1f));
            AssertPortDetailEnvelope(port, "DockYardReturnRack", new Vector3(23.5f, 1.515f, -22.15f),
                new Vector3(27.52f, 6.2f, -20.27f), new Vector3(3.65f, 4.6f, 1.2f));
            AssertPortDetailEnvelope(port, "DockYardPallet", new Vector3(21.02f, 1.515f, -13.23f),
                new Vector3(22.51f, 2.8f, -11.05f), new Vector3(1.3f, 1.1f, 1.8f));
            AssertPortDetailEnvelope(port, "DockYardDrain", new Vector3(11.39f, 1.515f, -27.04f),
                new Vector3(17.92f, 1.525f, -26.76f), new Vector3(6.4f, .004f, .23f));
            AssertPortDetailEnvelope(port, "DockYardWestBench", new Vector3(4.88f, 1.515f, -29.34f),
                new Vector3(6.22f, 3.05f, -26.84f), new Vector3(1.15f, 1.4f, 2.42f));
            AssertPortDetailEnvelope(port, "DockYardWestDrums", new Vector3(4.89f, 1.515f, -31.8f),
                new Vector3(7.06f, 2.62f, -30.4f), new Vector3(2.08f, 1.05f, 1.32f));
            var yardLights = new List<Light>(3);
            foreach (string name in new[] { "Port Yard Work Light", "Port Yard West Light", "Port Yard Loading Light" })
            {
                Transform fixture = port.transform.Find(name);
                Assert.That(fixture, Is.Not.Null, name);
                var light = fixture.GetComponent<Light>();
                Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
                Assert.That(light.cookie, Is.Not.Null, "The worklight is cut off at the paved apron.");
                yardLights.Add(light);
            }
            foreach (Vector3 local in new[] { new Vector3(7.3f, 1.52f, -29f), new Vector3(14f, 1.52f, -27f),
                new Vector3(24f, 1.52f, -25f), new Vector3(13f, 1.52f, -15.8f), new Vector3(8f, 1.52f, -14.2f) })
                Assert.That(yardLights.Exists(light =>
                {
                    Vector3 ray = port.Plan.World(local) - light.transform.position;
                    return ray.magnitude < light.range && Vector3.Angle(light.transform.forward, ray) < light.spotAngle * .5f;
                }), Is.True, "The worklights reach the paved yard at " + local);
            var wear = new MaterialPropertyBlock();
            foreach (string part in new[] { "DockVisible__Asphalt", "DockVisible__Concrete" })
            {
                var ground = CityPortAssetProvider.FindPart(port.Dock.gameObject, part).GetComponent<Renderer>();
                ground.GetPropertyBlock(wear);
                Assert.That(wear.GetTexture("_PortGroundWear"), Is.SameAs(Resources.Load<Texture2D>("City/Port/PortYardWear")));
                Vector4 footprint = wear.GetVector("_PortGroundWearBounds");
                Assert.That(footprint.x, Is.EqualTo(port.Plan.Origin.x - 24f));
                Assert.That(footprint.y, Is.EqualTo(port.Plan.Origin.z - 36f));
            }
            var bench = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_NetBench").GetComponent<MeshCollider>();
            Assert.That(bench.Raycast(new Ray(port.Plan.World(new Vector3(-15.1f, 2f, -10f)), Vector3.forward),
                out _, 2f), Is.True, "The rigging bench has solid support.");
            Assert.That(bench.Raycast(new Ray(port.Plan.World(new Vector3(-17.4f, 2f, -11f)), Vector3.forward),
                out _, 5f), Is.False, "The west walk remains open beside the net bench.");
            var yard = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_YardFittings")
                .GetComponent<MeshCollider>();
            Assert.That(yard.Raycast(new Ray(port.Plan.World(new Vector3(25.2f, 2.2f, -23f)), Vector3.forward),
                out _, 3f), Is.True, "The yard's staging rack is solid.");
            Assert.That(yard.Raycast(new Ray(port.Plan.World(new Vector3(7f, 2.15f, -28.1f)), Vector3.left),
                out _, 2f), Is.True, "The west workbench has solid support.");
            Assert.That(yard.Raycast(new Ray(port.Plan.World(new Vector3(14.9f, 2.2f, -31f)), Vector3.forward),
                out _, 20f), Is.False, "The central approach from the apron is clear.");
            ValidatePortTruckSweep(port, city);
            var canopy = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_Awning").GetComponent<MeshCollider>();
            Assert.That(canopy, Is.Not.Null);
            Vector3 expectedMin = port.Plan.World(new Vector3(5.5f, 1.5f, -9.2f));
            Vector3 expectedMax = port.Plan.World(new Vector3(13.5f, 4.485f, -4.4f));
            Assert.That(Vector3.Distance(canopy.bounds.min, expectedMin), Is.LessThan(.03f),
                "New service fittings retain the existing roof bounds used to place resting workers.");
            Assert.That(Vector3.Distance(canopy.bounds.max, expectedMax), Is.LessThan(.03f));
            Assert.That(Vector3.Distance(crew.RestCanopyBounds.center, canopy.bounds.center), Is.LessThan(.003f));
            Assert.That(Vector3.Distance(crew.RestCanopyBounds.size, canopy.bounds.size), Is.LessThan(.003f));
            for (int role = 2; role < 5; role++)
            {
                var body = crew.GetWorker(role).GetComponent<CapsuleCollider>();
                Assert.That(body, Is.Not.Null);
                bool hit = Physics.ComputePenetration(body, crew.RestPosition(role), body.transform.rotation,
                    canopy, canopy.transform.position, canopy.transform.rotation, out _, out float depth);
                Assert.That(hit && depth > .005f, Is.False,
                    "Service storage and canopy braces leave the existing rest place clear: role " + role);
            }
            var probeObject = new GameObject("Port service rack clearance probe") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var hero = city.Player.GameObject.GetComponent<CharacterController>();
                var probe = probeObject.AddComponent<CapsuleCollider>();
                probe.isTrigger = true; probe.radius = hero.radius; probe.height = hero.height; probe.center = hero.center;
                for (int step = 0; step <= 12; step++)
                {
                    Vector3 point = port.Plan.World(new Vector3(11.8f, 1.52f, Mathf.Lerp(-8.7f, -6.4f, step / 12f)));
                    bool hit = Physics.ComputePenetration(probe, point, Quaternion.identity, canopy,
                        canopy.transform.position, canopy.transform.rotation, out _, out float depth);
                    Assert.That(hit && depth > .005f, Is.False, "The hero can walk along the service rack's open side.");
                }
                // Approach the outward face: PhysX ignores backfaces when a
                // capsule is already entirely inside a non-convex mesh.
                bool blocked = Physics.ComputePenetration(probe, port.Plan.World(new Vector3(12.12f, 1.52f, -7.55f)),
                    Quaternion.identity, canopy, canopy.transform.position, canopy.transform.rotation, out _, out float penetration);
                Assert.That(blocked && penetration > .01f, Is.True, "The service rack's outer face physically blocks the hero.");
                probe.enabled = false;
                var cartProbe = probeObject.AddComponent<BoxCollider>();
                cartProbe.isTrigger = true;
                Bounds cartBounds = PortLocalMeshBounds(city.Cannery.PortTrolley);
                cartProbe.center = cartBounds.center;
                cartProbe.size = cartBounds.size;
                bool cartBlocked = Physics.ComputePenetration(cartProbe, city.Cannery.PortTrolleyParkingPosition,
                    Quaternion.LookRotation(Vector3.back), canopy, canopy.transform.position, canopy.transform.rotation,
                    out _, out float cartDepth);
                Assert.That(cartBlocked && cartDepth > .005f, Is.False,
                    "Canopy feet leave the measured parked trolley envelope clear.");
            }
            finally { Object.DestroyImmediate(probeObject); }
        }

        private static void ValidatePortTruckSweep(CityPortController port, CityGameRoot city)
        {
            var wall = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_WarehouseWalls")
                .GetComponent<MeshCollider>();
            var yard = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_YardFittings")
                .GetComponent<MeshCollider>();
            var truckProbeHost = new GameObject("Port loading clearance probe") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var body = truckProbeHost.AddComponent<BoxCollider>();
                body.isTrigger = true;
                body.center = new Vector3(0f, CityCanneryTruckDimensions.Height / 2f,
                    (CityCanneryTruckDimensions.Rear + CityCanneryTruckDimensions.Front) / 2f);
                body.size = new Vector3(CityCanneryTruckDimensions.Width,
                    CityCanneryTruckDimensions.Height - .08f, CityCanneryTruckDimensions.Length);
                var obstacles = new List<Collider> { wall, yard };
                foreach (string name in new[] { "QuayFloodWestHousing", "QuayFloodEastHousing" })
                {
                    Transform housing = CityPortAssetProvider.FindPart(port.Dock.gameObject, name);
                    Renderer[] parts = housing.GetComponentsInChildren<Renderer>();
                    Bounds bounds = parts[0].bounds;
                    foreach (Renderer part in parts) bounds.Encapsulate(part.bounds);
                    var envelope = truckProbeHost.AddComponent<BoxCollider>();
                    envelope.isTrigger = true;
                    envelope.center = bounds.center;
                    envelope.size = bounds.size;
                    obstacles.Add(envelope);
                }
                foreach (var leg in new[] { CityCanneryTruckLeg.PortArrive, CityCanneryTruckLeg.PortReverse, CityCanneryTruckLeg.PortToFactory })
                {
                    int samples = Mathf.CeilToInt(city.Cannery.Route.Length(leg) / .25f);
                    for (int step = 0; step <= samples; step++)
                    {
                        CityPortTruckPose pose = city.Cannery.Route.Sample(leg, step / (float)samples);
                        foreach (Collider obstacle in obstacles)
                        {
                            bool blocked = Physics.ComputePenetration(body, pose.RearAxle, pose.Rotation,
                                obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out float depth);
                            Assert.That(blocked && depth > .01f, Is.False,
                                $"The truck clears {obstacle.name} during {leg} at {pose.RearAxle}.");
                        }
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(truckProbeHost);
            }
        }

        private static void AssertPortDetailEnvelope(CityPortController port, string name, Vector3 minimum,
            Vector3 maximum, Vector3 minimumSize)
        {
            Transform root = CityPortAssetProvider.FindPart(port.Dock.gameObject, name);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.InRange(1, 3), name + " uses a bounded set of shared surface renderers.");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Vector3 low = bounds.min - port.Plan.Origin, high = bounds.max - port.Plan.Origin;
            for (int axis = 0; axis < 3; axis++)
            {
                Assert.That(low[axis], Is.GreaterThanOrEqualTo(minimum[axis] - .03f), name + " lower metre boundary");
                Assert.That(high[axis], Is.LessThanOrEqualTo(maximum[axis] + .03f), name + " upper metre boundary");
                Assert.That(bounds.size[axis], Is.GreaterThan(minimumSize[axis]), name + " must retain its imported world scale");
            }
        }

        private static void ValidatePortAccess(CityPortController port, CityGameRoot city)
        {
            CityPortAccessPlan access=port.Plan.Access;
            Assert.That(access,Is.Not.Null);
            access.ValidateOrThrow(city.Layout);
            Assert.That(city.Layout.HasRoad(access.StreetEdge),Is.True);
            Assert.That(city.Layout.GetPathKind(access.StreetEdge),Is.EqualTo(CityPathKind.Street));
            Transform road=CityPortAssetProvider.FindPart(port.gameObject,"AccessRoad");
            Assert.That(road.GetComponentsInChildren<MeshCollider>(true).Length,Is.GreaterThan(0));
            bool texturedAsphalt=false;
            var roadProperties = new MaterialPropertyBlock();
            foreach(Renderer renderer in road.GetComponentsInChildren<Renderer>(true))
                if (renderer.enabled && renderer.name.EndsWith("__Asphalt", StringComparison.Ordinal))
                {
                    // The city's wet-surface owner binds its actual texture
                    // through a property block on a shared material.
                    renderer.GetPropertyBlock(roadProperties);
                    Texture texture=roadProperties.GetTexture("_BaseMap") ?? renderer.sharedMaterial.GetTexture("_BaseMap");
                    Assert.That(texture, Is.SameAs(Resources.Load<Texture2D>("Textures/CityRoadAsphaltAlbedo")));
                    texturedAsphalt=true;
                    Mesh mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.uv.Length,Is.EqualTo(mesh.vertexCount),"The service road needs actual semantic UVs.");
                    roadProperties.Clear();
                }
            Assert.That(texturedAsphalt,Is.True,"The imported service road must use the authored asphalt texture.");
            Physics.SyncTransforms();
            for(int i=0;i<access.RoadSamples.Count;i+=4)
            {
                CityPortAccessPlan.RoadSample sample=access.RoadSamples[i];
                for(int side=-1;side<=1;side++)
                {
                    float lateral=sample.halfWidth*.90f*side;
                    Vector3 local=sample.center+sample.right*lateral+Vector3.up*(sample.crossfall*lateral);
                    AssertPortPavedPoint(port,city,local,"road "+i+" side "+side);
                }
                for(int side=-1;side<=1;side+=2)
                {
                    float lateral=(sample.halfWidth+.35f)*side;
                    AssertPortPavedPoint(port,city,sample.center+sample.right*lateral+
                        Vector3.up*(sample.crossfall*lateral),"flush shoulder "+i+" side "+side);
                }
            }
            foreach(Rect yard in new[]{access.LowerYard,access.UpperYard})
                for(float x=yard.xMin+1;x<yard.xMax;x+=3f)
                for(float z=yard.yMin+1;z<yard.yMax;z+=3f)
                    AssertPortPavedPoint(port,city,new Vector3(x-port.Plan.Origin.x,1.5f,z-port.Plan.Origin.z),"yard");
            ValidateRemovedPortFootpath(port, city);
            for(int leg=0;leg<3;leg++)
            {
                var kind=(CityPortTruckLeg)leg;
                int count=Mathf.CeilToInt(access.TruckRouteLength(kind)/.3f);
                CityPortTruckPose prior=access.SampleTruck(kind,0);
                for(int i=0;i<=count;i++)
                {
                    CityPortTruckPose pose=access.SampleTruck(kind,i/(float)count);
                    if(i>0)
                    {
                        Vector3 delta=pose.RearAxle-prior.RearAxle;
                        Assert.That(delta.magnitude,Is.LessThan(.34f),"A reserved truck route cannot teleport.");
                        if(delta.sqrMagnitude>.0001f)
                        {
                            Vector3 direction=pose.Rotation*Vector3.forward*(pose.Reversing?-1f:1f);
                            Assert.That(Vector3.Dot(delta.normalized,direction),Is.GreaterThan(.92f),
                                "The rigid truck follows its axle direction instead of rotating in place.");
                        }
                    }
                    foreach(Collider obstacle in Physics.OverlapBox(pose.Center+Vector3.up*1.8f,
                        new Vector3(access.TruckWidth*.5f,1.74f,access.TruckLength*.5f),pose.Rotation,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    {
                        bool blocked=obstacle.name.StartsWith("COL_Warehouse",StringComparison.Ordinal)||
                            obstacle.name.StartsWith("COL_Rail",StringComparison.Ordinal)||
                            obstacle.name.StartsWith("COL_Awning",StringComparison.Ordinal)||
                            obstacle.name=="Terrain Guard Rails" || obstacle.name=="Safety Rails";
                        Assert.That(blocked,Is.False,"The full truck crosses "+obstacle.name+" at "+kind+" / "+i+
                            ", rear axle local "+(pose.RearAxle-port.Plan.Origin));
                    }
                    for(int end=-1;end<=1;end++)
                    for(int side=-1;side<=1;side++)
                    {
                        Vector3 corner=pose.Center+pose.Rotation*new Vector3(side*access.TruckWidth*.5f,0,end*access.TruckLength*.5f);
                        var xz=new Vector2(corner.x,corner.z);
                        bool paved=access.TrySampleTop(xz,out _);
                        if(!paved)
                            foreach(RoadEdge edge in city.Layout.RoadEdges)
                                if(city.Layout.GetPathKind(edge)==CityPathKind.Street)
                                {
                                    Rect carriageway=city.Layout.GetRoadRect(edge);
                                    if(carriageway.width>carriageway.height)
                                    {carriageway.yMin+=CityStreetSurfacePlanner.SidewalkWidth;carriageway.yMax-=CityStreetSurfacePlanner.SidewalkWidth;}
                                    else
                                    {carriageway.xMin+=CityStreetSurfacePlanner.SidewalkWidth;carriageway.xMax-=CityStreetSurfacePlanner.SidewalkWidth;}
                                    if(carriageway.Contains(xz)){paved=true;break;}
                                }
                        Assert.That(paved,Is.True,"The complete truck must fit on physical paving at "+kind+" / "+i);
                    }
                    prior=pose;
                }
            }
            CityPortTruckPose dock=access.SampleTruck(CityPortTruckLeg.ReverseToStore,1);
            Vector3 bumper=dock.RearAxle-dock.Rotation*Vector3.forward*2.6f-port.Plan.Origin;
            Assert.That(bumper.x,Is.EqualTo(4.4f).Within(.005f));
            Assert.That(bumper.z,Is.EqualTo(-14f).Within(.005f));
            CityPortTruckPose arrival=access.SampleTruck(CityPortTruckLeg.Arrive,0);
            CityPortTruckPose departure=access.SampleTruck(CityPortTruckLeg.Leave,1);
            Assert.That(Vector3.Dot(arrival.Rotation*Vector3.forward,Vector3.right),Is.GreaterThan(.999f));
            Assert.That(Vector3.Dot(departure.Rotation*Vector3.forward,Vector3.left),Is.GreaterThan(.999f));
            Assert.That(PortShoreEntryRoute(port).Count, Is.GreaterThan(1));
        }

        private static void AssertPortPavedPoint(CityPortController port,CityGameRoot city,Vector3 local,string label)
        {
            Vector3 point=port.Plan.World(local);
            Assert.That(Physics.Raycast(point+Vector3.up*7,Vector3.down,out RaycastHit hit,10,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),Is.True,label+" needs physical paving.");
            Assert.That(hit.point.y,Is.EqualTo(point.y).Within(.055f),label+" must match the authored road/yard/path profile at "+local);
            if(CityTerrainSurfacePlan.TrySampleGroundTop(city.Layout,new Vector2(point.x,point.z),out float sand,out CitySurfaceDescriptor surface)
                && surface.Kind==CitySurfaceKind.Beach && port.Plan.Access.TrySampleTop(new Vector2(point.x,point.z),out _))
                Assert.That(sand,Is.LessThanOrEqualTo(point.y-.10f),label+" needs the terrain cut below its actual top.");
        }

        private static void ValidatePortCargoCycle(CityPortController port)
        {
            ValidatePortVisitCompletion(port);
            var ids = new HashSet<Transform>();
            var cageBounds = new Bounds[CityPortCycle.CargoCount];
            for (int index = 0; index < CityPortCycle.CargoCount; index++)
                Assert.That(ids.Add(port.Cargo[index]), Is.True);
            port.ApplyAt(CityPortCycle.UnloadStartSeconds, 15f);
            for (int index = 0; index < port.Cargo.Length; index++)
            {
                Vector3 hold = port.Vessel.InverseTransformPoint(port.Cargo[index].position);
                Assert.That(Vector3.Distance(hold, CityPortController.CargoHoldLocal(index)), Is.LessThan(.001f));
                Bounds cage = PortLocalMeshBounds(port.Cargo[index]);
                cageBounds[index] = cage;
                Assert.That(cage.size.x, Is.LessThan(1.35f));
                Assert.That(hold.y + cage.max.y, Is.LessThan(1.6f), "Loaded cages must fit inside real open holds.");
            }
            Bounds cart = PortLocalMeshBounds(port.Trolley);
            int priorStored = 0;
            for (double seconds = 0d; seconds < CityPortCycle.CycleDurationSeconds; seconds += 1d)
            {
                port.ApplyAt(seconds, 15f);
                CityPortCycleSnapshot now = port.Snapshot;
                Assert.That(now.StoredCargo, Is.InRange(priorStored, CityPortCycle.CargoCount));
                Assert.That(now.LandedCargo, Is.InRange(now.StoredCargo, CityPortCycle.CargoCount));
                priorStored = now.StoredCargo;
                if (now.Stage != CityPortCycleStage.Unload) continue;
                Assert.That(now.ActiveCraneIndex, Is.Zero);
                Transform cage = port.Cargo[now.CargoIndex];
                if (now.SecondsInCargo >= CityPortCycle.HookedAtSeconds && now.SecondsInCargo < CityPortCycle.StoredAtSeconds)
                {
                    Bounds bounds = cageBounds[now.CargoIndex];
                    foreach (Collider obstacle in Physics.OverlapBox(cage.TransformPoint(bounds.center),
                        bounds.extents, cage.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        Assert.That(obstacle.name.StartsWith("COL_Awning", StringComparison.Ordinal), Is.False,
                            "The real loaded cage crosses the tare canopy at " + seconds);
                }
                if (now.SecondsInCargo >= CityPortCycle.HookedAtSeconds && now.SecondsInCargo < CityPortCycle.LandedAtSeconds)
                {
                    Vector3 lift = CityPortAssetProvider.FindPart(cage.gameObject, "ANCHOR_Lift").position;
                    Vector3 hook = CityPortAssetProvider.FindPart(port.Hooks[now.ActiveCraneIndex].gameObject, "ANCHOR_Load").position;
                    Assert.That(Vector3.Distance(lift, hook), Is.LessThan(.005f), "A carried cage must stay attached to the actual hook.");
                }
                if (now.SecondsInCargo >= CityPortCycle.LandedAtSeconds && now.SecondsInCargo < CityPortCycle.StoredAtSeconds)
                    Assert.That(Vector3.Distance(cage.position,
                        CityPortAssetProvider.FindPart(port.Trolley.gameObject, "ANCHOR_Load").position), Is.LessThan(.005f));
                if (now.SecondsInCargo >= CityPortCycle.UnhookedAtSeconds)
                {
                    Assert.That(port.TrolleyOperatorSpeed, Is.LessThanOrEqualTo(2.5f),
                        "The worker must walk around the cart's real handle at its corners.");
                    Collider[] obstacles = Physics.OverlapBox(port.Trolley.TransformPoint(cart.center),
                        cart.extents * .96f, port.Trolley.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    foreach (Collider obstacle in obstacles)
                        Assert.That(obstacle.name.StartsWith("COL_Warehouse", StringComparison.Ordinal), Is.False,
                            "The trolley crosses the cold-store wall at " + seconds);
                }
            }
            Assert.That(priorStored, Is.EqualTo(CityPortCycle.CargoCount));
            for (int index = 0; index < CityPortCycle.CargoCount; index++)
            {
                double start = CityPortCycle.UnloadStartSeconds + index * CityPortCycle.CargoDurationSeconds;
                Assert.That(CityPortCycle.Sample(start + CityPortCycle.LandedAtSeconds - .001d).LandedCargo, Is.EqualTo(index));
                Assert.That(CityPortCycle.Sample(start + CityPortCycle.LandedAtSeconds).LandedCargo, Is.EqualTo(index + 1));
                Assert.That(CityPortCycle.Sample(start + CityPortCycle.StoredAtSeconds - .001d).StoredCargo, Is.EqualTo(index));
                Assert.That(CityPortCycle.Sample(start + CityPortCycle.StoredAtSeconds).StoredCargo, Is.EqualTo(index + 1));
            }
            Vector3 source = port.Plan.World(new Vector3(0f, 2.7f, -10f));
            Vector3 destination = port.Plan.World(port.Plan.WarehouseDropLocal) + Vector3.up * 1.2f;
            Assert.That(Physics.Linecast(source, destination, out RaycastHit wall,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(wall.collider.name.StartsWith("COL_Warehouse", StringComparison.Ordinal), Is.True,
                "The stored cargo must leave presentation behind physical opaque cold-store walls.");
        }

        private static void ValidatePortVisitCompletion(CityPortController port)
        {
            Assert.That(CityPortCycle.CargoCount, Is.EqualTo(3));
            Assert.That(CityPortCycle.CycleDurationSeconds, Is.EqualTo(432d));
            Assert.That(port.Cargo.Length, Is.EqualTo(3));
            int cargoObjects=0;
            foreach(Transform part in port.GetComponentsInChildren<Transform>(true))
                if(part.name.StartsWith("Port Cargo ",StringComparison.Ordinal))cargoObjects++;
            Assert.That(cargoObjects,Is.EqualTo(3),"One ship visit owns exactly three cargo models, including hidden ones.");
            CityPortCrew crew=port.GetComponentInChildren<CityPortCrew>();
            Assert.That(crew,Is.Not.Null);
            double saved=port.ElapsedSeconds;
            double secure=CityPortCycle.UnloadStartSeconds+CityPortCycle.UnloadDurationSeconds;
            try
            {
                port.ApplyAt(secure-.001d,15f);
                crew.ApplyAt(port.ElapsedSeconds);
                Vector3 deckhand=crew.Deckhand.transform.position,trolley=port.Trolley.position;
                port.ApplyAt(secure+.001d,15f);
                crew.ApplyAt(port.ElapsedSeconds);
                Assert.That(port.Snapshot.Stage,Is.EqualTo(CityPortCycleStage.Secure));
                Assert.That(port.Snapshot.StoredCargo,Is.EqualTo(3));
                Assert.That(Vector3.Distance(crew.Deckhand.transform.position,deckhand),Is.LessThan(.01f),
                    "After the odd last cargo the deckhand must start securing from the hatch he actually reached.");
                Assert.That(Vector3.Distance(port.Trolley.position,trolley),Is.LessThan(.01f),
                    "The last empty trolley return must meet its secured parking position.");
                Assert.That(crew.CaptainHandsMatch,Is.True);
                Assert.That(crew.CraneHandsMatch,Is.True);
                Assert.That(crew.TrolleyHandsMatch,Is.True);
            }
            finally
            {
                port.ApplyAt(saved,15f);
                crew.ApplyAt(port.ElapsedSeconds);
            }
        }

        private static Bounds PortLocalMeshBounds(Transform root, Transform geometry = null)
        {
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            foreach (MeshFilter filter in (geometry ?? root).GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name.StartsWith("COL_", StringComparison.Ordinal)) continue;
                foreach (Vector3 vertex in filter.sharedMesh.vertices)
                {
                    Vector3 local = root.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                    low = Vector3.Min(low, local);
                    high = Vector3.Max(high, local);
                }
            }
            Assert.That(float.IsInfinity(low.x), Is.False);
            return new Bounds((low + high) * .5f, high - low);
        }

        private static IEnumerator CheckWatersideMoorings(CityGameRoot city)
        {
            var port = Object.FindAnyObjectByType<CityPortController>();
            var crew = port.GetComponentInChildren<CityPortCrew>(true);
            bool auto = port.AutoAdvance, forced = port.ForcePresentation;
            bool supplyAuto = city.Cannery != null && city.Cannery.AutoAdvance;
            try
            {
                if (city.Cannery != null) city.Cannery.AutoAdvance = false;
                port.AutoAdvance = false;
                port.ForcePresentation = true;
                foreach (bool bow in new[] { true, false })
                {
                    string end = bow ? "Bow" : "Stern";
                    float x = bow ? -11f : 11f;
                    double seconds = CityPortCycle.ApproachDurationSeconds + (bow ? 4d : 25d);
                    yield return CapturePort(city.Camera, city, port, crew, seconds, "day-river-port-mooring-" + end,
                        new Vector3(x * 1.16f, 4.8f, -4f), new Vector3(x * .85f, 1.85f, 1.15f), 60f);
                    var shipPin = CityPortAssetProvider.FindPart(port.Vessel.gameObject, "ANCHOR_Moor" + end);
                    var shorePin = CityPortAssetProvider.FindPart(port.Dock.gameObject, "ANCHOR_Moor" + end);
                    Assert.That(port.MooringProgress(bow ? 0 : 1), Is.EqualTo(1f).Within(.01f));
                    CheckDock(crew.Deckhand.transform, shipPin);
                    CheckDock(crew.ShoreWorker.transform, shorePin);
                }
            }
            finally
            {
                port.ForcePresentation = forced;
                port.AutoAdvance = auto;
                if (city.Cannery != null) city.Cannery.AutoAdvance = supplyAuto;
            }

            static void CheckDock(Transform worker, Transform fitting)
            {
                Vector3 delta = worker.position - fitting.position;
                float reach = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
                Assert.That(reach, Is.InRange(.47f, .82f), fitting.name + " working clearance");
            }
        }

        private static IEnumerator CapturePort(Camera camera, CityGameRoot city, CityPortController port,
            CityPortCrew crew, double seconds, string name, Vector3 fromLocal, Vector3 targetLocal, float fieldOfView = 68f)
        {
            Assert.That(port.AutoAdvance, Is.False, "A capture must hold its requested port timestamp.");
            PlayerCameraFollow follow = camera.GetComponent<PlayerCameraFollow>();
            bool followWasEnabled = follow != null && follow.enabled;
            if (follow != null) follow.enabled = false;
            try
            {
                port.ApplyAt(seconds, 15f);
                crew.ApplyAt(port.ElapsedSeconds);
                Vector3 from = port.Plan.World(fromLocal);
                city.Player.Motor.Teleport(from - Vector3.up * EyeHeight);
                Vector3 target = port.Snapshot.Stage == CityPortCycleStage.Approach || port.Snapshot.Stage == CityPortCycleStage.Depart
                    ? port.Vessel.position + Vector3.up * 2.5f : port.Plan.World(targetLocal);
                Quaternion rotation = Quaternion.LookRotation(target - from);
                camera.transform.SetPositionAndRotation(from, rotation);
                camera.fieldOfView = fieldOfView;
                Physics.SyncTransforms();

                // Production uses GPU Resident Drawer, whose transform uploads
                // are frame based. Multiple seeks and Camera.Render calls in one
                // frame can draw an earlier pose despite correct CPU transforms.
                // Let normal LateUpdate (including crew) and render frames settle;
                // WaitForEndOfFrame is not dispatched by the batch-mode runner.
                int firstFrame = Time.frameCount;
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(Time.frameCount, Is.GreaterThanOrEqualTo(firstFrame + 3));
                Assert.That(port.ElapsedSeconds, Is.EqualTo(seconds));
                Assert.That(crew.LastSnapshot.Stage, Is.EqualTo(port.Snapshot.Stage));
                Assert.That(crew.LastSnapshot.SecondsInStage, Is.EqualTo(port.Snapshot.SecondsInStage));
                Assert.That(Vector3.Distance(camera.transform.position, from), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(camera.transform.rotation, rotation), Is.LessThan(.001f));
                CaptureCurrentCamera(camera, SceneIds.City, name);
            }
            finally
            {
                if (follow != null) follow.enabled = followWasEnabled;
            }
        }
    }
}
