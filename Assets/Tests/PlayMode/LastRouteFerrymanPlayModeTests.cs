using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    /// <summary>
    /// The Ferryman under a running frame loop, which is where the three
    /// things that cannot be proved on paper live: the coin's world pose
    /// against the hand that is throwing it, the cloth coat existing at all,
    /// and the whole point of him - that saying yes puts him behind the
    /// wheel of the car he has been sitting on.
    /// </summary>
    public sealed class LastRouteFerrymanPlayModeTests
    {
        /// <summary>The coin is written every frame from the palm, so a
        /// millimetre is generous rather than tight.</summary>
        private const float CoinTolerance = 0.001f;

        /// <summary>How close his pelvis has to land to the drawn driver
        /// seat. Centimetres, because the solve is exact and anything
        /// larger would be hiding a real offset.</summary>
        private const float SeatTolerance = 0.02f;

        /// <summary>
        /// Ten seconds at the pinned rate. Getting into the car is no longer
        /// a three-quarter-second cut: it is a one-second drop, a walk of
        /// four or so round the nose, and two and a half seconds of door,
        /// seat and door again.
        /// </summary>
        private const int BoardingSteps = 600;

        /// <summary>
        /// Long enough to cover the whole four-second wait loop at the
        /// pinned rate below, so the throw is guaranteed to fall inside
        /// the sampled window rather than usually falling inside it.
        /// </summary>
        private const int CoinSteps = 300;

        /// <summary>
        /// And long enough to cover the wait loop even at the slowest
        /// playback speed his stance may be seeded with - the kicks are
        /// two events in four authored seconds, so a window that only
        /// usually contains them would be a flaky test rather than a
        /// contract.
        /// </summary>
        private const int IdleSteps = 520;

        /// <summary>
        /// Batch mode runs frames as fast as it can, which makes
        /// `Time.deltaTime` a millisecond or two and turns "wait 240
        /// frames" into "wait most of a second". Everything about this
        /// character is timed in seconds - a four-second wait loop, a
        /// three-quarter-second board - so the clock is pinned and the
        /// counts above mean what they say.
        /// </summary>
        private const float PinnedFrameSeconds = 1f / 60f;

        [SetUp]
        public void PinTheClock()
        {
            Time.captureDeltaTime = PinnedFrameSeconds;
        }

        [TearDown]
        public void ReleaseTheClock()
        {
            Time.captureDeltaTime = 0f;
        }

        [UnityTest]
        public IEnumerator Ferryman_PerchesOnTheBonnetWithHisCoinAndHisCoat()
        {
            var root = new GameObject("Ferryman Perch Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                LastRouteFerrymanPresentation ferryman = harness.Ferryman;

                Assert.That(
                    ferryman.Phase,
                    Is.EqualTo(LastRouteFerrymanPhase.Waiting));

                // Sitting ON the bonnet, proved against the car's OWN seat
                // anchor rather than against the placement maths.
                //
                // The model origin is the sole plane of the bind pose, and
                // the perch is not the bind pose - his knees are up on a
                // car - so putting the root on the soles anchor left him
                // hanging in the air with his coat draped on nothing. The
                // independent check is his pelvis: the drawn pose keeps the
                // underside of his hips 0.5077 m over his soles and the car
                // draws its bonnet 0.505 m over its bumper, so if the boots
                // are down where they belong the backside lands on the
                // metal. A few centimetres of tolerance for the pelvis
                // bone riding just inside the hips.
                var registry = ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();
                Assert.That(registry, Is.Not.Null);
                Assert.That(
                    registry.Pelvis.position.y - harness.Car.PerchSeatAnchor.position.y,
                    Is.EqualTo(registry.PerchHipRise).Within(.017f),
                    $"He is perched at {registry.Pelvis.position.y:0.###} " +
                    $"while the bonnet is at " +
                    $"{harness.Car.PerchSeatAnchor.position.y:0.###}.");

                // And his boots are on the bumper, not above it.
                Assert.That(
                    Mathf.Abs(
                        Mathf.Min(
                            registry.LeftFoot.position.y,
                            registry.RightFoot.position.y) -
                        harness.Car.PerchSolesAnchor.position.y),
                    Is.LessThan(0.20f),
                    "His ankles must sit a boot's height over the bumper.");

                // Facing out over the nose, which is the side a player
                // walks up on.
                Vector3 outward =
                    harness.Car.PerchSolesAnchor.position -
                    harness.Car.PerchSeatAnchor.position;
                outward.y = 0f;
                Assert.That(
                    Vector3.Dot(
                        ferryman.transform.forward,
                        outward.normalized),
                    Is.GreaterThan(0.95f),
                    "He is meant to be looking at whoever walks up.");

                var coin = root.GetComponentInChildren<
                    LastRouteFerrymanCoin>(true);
                Assert.That(coin, Is.Not.Null);
                Assert.That(coin.IsInitialized, Is.True);

                var coat = root.GetComponentInChildren<LastRouteFerrymanCoat>(true);
                Assert.That(coat.IsInitialized, Is.True);
                Assert.That(coat.LeftHem.enabled && coat.RightHem.enabled, Is.True);
                Assert.That(coat.LeftHem.rootBone, Is.EqualTo(coat.RightHem.rootBone));
                Assert.That(ferryman.GetComponent<Cloth>(), Is.Null);

                yield return null;
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator Coin_StaysExactlyWhereTheArcSaysItIs()
        {
            var root = new GameObject("Ferryman Coin Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                var coin = root.GetComponentInChildren<
                    LastRouteFerrymanCoin>(true);
                Transform coinTransform =
                    coin.transform.GetChild(0);

                bool sawAirborne = false;
                bool sawInHand = false;
                for (int step = 0; step < CoinSteps; step++)
                {
                    yield return null;

                    float normalizedTime = harness.Ferryman.NormalizedTime;
                    Vector3 expected =
                        coin.ResolveWorldPosition(normalizedTime);
                    Assert.That(
                        Vector3.Distance(coinTransform.position, expected),
                        Is.LessThan(CoinTolerance),
                        $"The coin drifted off the arc at " +
                        $"{normalizedTime:0.####}.");

                    if (coin.IsAirborne)
                    {
                        sawAirborne = true;
                    }
                    else
                    {
                        sawInHand = true;
                    }
                }

                // A coin that is always in the hand, or never in it, would
                // pass every assertion above and still be wrong.
                Assert.That(
                    sawAirborne,
                    Is.True,
                    "He never threw it.");
                Assert.That(
                    sawInHand,
                    Is.True,
                    "He never caught it.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator SayingYes_PutsHimBehindHisOwnWheel()
        {
            var root = new GameObject("Ferryman Boarding Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                LastRouteFerrymanInteraction interaction =
                    root.GetComponentInChildren<
                        LastRouteFerrymanInteraction>(true);
                Assert.That(interaction, Is.Not.Null);
                Assert.That(interaction.IsInitialized, Is.True);

                // The cat's menu, with the cat's requirement removed: he
                // asks for an answer, and an answer is not carried.
                Assert.That(
                    interaction.Definition.HasRequirement,
                    Is.False,
                    "Nothing in the inventory may gate leaving the city.");

                Assert.That(
                    interaction.TryOpen(harness.Player.Interactor),
                    Is.True,
                    "The Ferryman would not open his menu.");
                Assert.That(
                    harness.TargetInteraction.State,
                    Is.EqualTo(InventoryTargetInteractionState.Choice));

                // Взаимодействовать -> "Уехать из города?" -> Да.
                harness.TargetInteraction.SelectChoice(
                    InventoryTargetInteractionChoice.Interact);
                harness.TargetInteraction.Confirm();
                Assert.That(
                    harness.TargetInteraction.State,
                    Is.EqualTo(
                        InventoryTargetInteractionState.Confirmation),
                    "Choosing to interact must ask before it acts.");

                harness.TargetInteraction.SelectConfirmation(true);
                harness.TargetInteraction.Confirm();

                Assert.That(
                    harness.Ferryman.Phase,
                    Is.EqualTo(LastRouteFerrymanPhase.Dismounting),
                    "Saying yes must get him off the bonnet immediately.");

                // Everything the beat is made of, watched as it happens:
                // the four phases in order, his boots reaching the ground,
                // the car answering on its springs, and the driver's door
                // actually opening and actually shutting again.
                var seen = new System.Collections.Generic.List<
                    LastRouteFerrymanPhase>
                {
                    LastRouteFerrymanPhase.Dismounting
                };
                var brim = HatPart(harness.Ferryman, "Peak");
                int crease = CharacterJointDeformation.FindShape(brim.sharedMesh, "FeltLift3");
                Assert.That(crease, Is.GreaterThanOrEqualTo(0));
                float maxFold = 0f;
                var pivot = brim.rootBone;
                var head = harness.Ferryman.Rig.HeadAnchor;
                var palm = harness.Ferryman.Rig.HandPose.GetAnatomicalFrame(false);
                var points = InPivotSpace(brim, pivot);
                var crown = HatPart(harness.Ferryman, "Crown");
                var band = HatPart(harness.Ferryman, "Band");
                int contactFrames = 0;
                int switches = 0;
                float maximumGap = 0f;
                bool hidden = false;
                void SampleHat()
                {
                    var rig = harness.Ferryman.Rig;
                    var centre = rig.RightHand.position + rig.RightHand.rotation * palm.PalmCentreInHand;
                    Assert.That(crown.forceRenderingOff, Is.EqualTo(brim.forceRenderingOff));
                    Assert.That(band.forceRenderingOff, Is.EqualTo(brim.forceRenderingOff));
                    if (hidden != brim.forceRenderingOff)
                    {
                        switches++;
                        hidden = brim.forceRenderingOff;
                        var chest = (rig.LeftUpperArm.position + rig.RightUpperArm.position) * .5f;
                        Vector3 toPalm = centre - chest;
                        Assert.That(Vector3.Dot(toPalm, (chest - rig.Pelvis.position).normalized),
                            Is.InRange(-.32f, -.08f), "The reveal and hide must both happen at chest height.");
                        Assert.That(toPalm.magnitude, Is.LessThan(.35f), "Hand must touch the coat.");
                        Assert.That(rig.HandPose.RightGripWeight, Is.GreaterThan(.3f));
                    }
                    if (hidden) return;
                    maxFold = Mathf.Max(maxFold, brim.GetBlendShapeWeight(crease));
                    if (Mathf.Abs(rig.HandPose.RightGripWeight - .36f) < .0001f)
                    {
                        contactFrames++;
                        float nearest = float.PositiveInfinity;
                        foreach (var point in points)
                            nearest = Mathf.Min(nearest, (centre - pivot.TransformPoint(point)).sqrMagnitude);
                        maximumGap = Mathf.Max(maximumGap, Mathf.Sqrt(nearest));
                    }
                }
                void CheckCarry(bool inside)
                {
                    Assert.That(switches, Is.EqualTo(1));
                    Assert.That(hidden, Is.EqualTo(inside));
                    Assert.That(maxFold, Is.GreaterThan(20f), "The felt must give under his grip.");
                    Assert.That(contactFrames, Is.GreaterThan(10), "Carry the hat between head and lapel.");
                    Assert.That(maximumGap, Is.LessThan(.043f), "Right palm left the brim.");
                    switches = contactFrames = 0;
                    maximumGap = maxFold = 0f;
                }
                Assert.That(pivot.parent, Is.SameAs(head));
                float lowestRoot = float.MaxValue;
                float peakRock = 0f;
                float widestDoor = 0f;
                float groundY = harness.Car.transform.position.y;
                for (int step = 0;
                     step < BoardingSteps && !harness.Ferryman.IsDriving;
                     step++)
                {
                    yield return null;
                    LastRouteFerrymanPhase phase = harness.Ferryman.Phase;
                    if (phase == LastRouteFerrymanPhase.Boarding || phase == LastRouteFerrymanPhase.Driving)
                        SampleHat();
                    if (seen[seen.Count - 1] != phase)
                    {
                        seen.Add(phase);
                    }

                    // Only while he is on his own two feet. His seated root
                    // is the BIND pose's sole plane and a seated pose has
                    // no soles on it, so the driving root legitimately sits
                    // 0.18 m under the floor pan - sampling it here would
                    // measure the cabin rather than the lot.
                    if (phase == LastRouteFerrymanPhase.Dismounting ||
                        phase == LastRouteFerrymanPhase.WalkingToDoor)
                    {
                        lowestRoot = Mathf.Min(
                            lowestRoot,
                            harness.Ferryman.transform.position.y);
                    }

                    peakRock = Mathf.Max(
                        peakRock,
                        Mathf.Abs(
                            harness.Suspension.Model.PitchDegrees));
                    widestDoor = Mathf.Max(
                        widestDoor,
                        harness.Doors.DriverOpenness);
                }

                Assert.That(
                    harness.Ferryman.IsDriving,
                    Is.True,
                    "He never arrived behind the wheel.");
                CheckCarry(true);
                Assert.That(
                    seen,
                    Is.EqualTo(new[]
                    {
                        LastRouteFerrymanPhase.Dismounting,
                        LastRouteFerrymanPhase.WalkingToDoor,
                        LastRouteFerrymanPhase.Boarding,
                        LastRouteFerrymanPhase.Driving
                    }),
                    "He drops onto the lot, walks round to his own door and " +
                    "gets in - in that order and without skipping any of it.");

                // He was on the ground, not gliding over it. The stand pose
                // sits its soles on the root plane, so his root reaching the
                // lot IS his boots reaching it.
                Assert.That(
                    lowestRoot,
                    Is.EqualTo(groundY).Within(0.05f),
                    "He never actually touched the ground between the " +
                    "bonnet and the seat.");
                Assert.That(
                    peakRock,
                    Is.GreaterThan(0.2f),
                    "The car has to answer when his weight leaves the " +
                    "bonnet and again when it lands in the seat.");
                Assert.That(
                    harness.Suspension.Model.IsSettled ||
                    Mathf.Abs(harness.Suspension.Model.PitchDegrees) <
                        peakRock,
                    Is.True,
                    "and it has to stop rocking afterwards.");
                Assert.That(
                    widestDoor,
                    Is.GreaterThan(0.99f),
                    "He opens the driver's door rather than passing " +
                    "through it.");
                Assert.That(
                    harness.Doors.DriverOpenness,
                    Is.LessThan(0.01f),
                    "and shuts it behind him.");

                // And he arrived ON the seat rather than beside it. This is
                // the assertion the whole pelvis solve exists for.
                var registry = harness.Ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();
                Assert.That(
                    Vector3.Distance(
                        registry.Pelvis.position,
                        harness.Car.DriverSeatAnchor.position),
                    Is.LessThan(SeatTolerance),
                    "His pelvis is not on the drawn driver's seat.");

                // He can no longer be talked to: there is nobody on the
                // bonnet.
                Assert.That(
                    interaction.CanInteract(harness.Player.Interactor),
                    Is.False);

                // And the coin has gone with him rather than being left
                // hanging in the air where his hand used to be.
                var coin = root.GetComponentInChildren<
                    LastRouteFerrymanCoin>(true);
                Assert.That(coin.IsAirborne, Is.False);
                Assert.That(
                    coin.transform.GetChild(0).gameObject.activeSelf,
                    Is.False);

                Assert.That(harness.Ferryman.TryBeginAlighting(), Is.True);
                for (int i = 0; i < BoardingSteps && harness.Ferryman.Phase == LastRouteFerrymanPhase.Alighting; ++i)
                {
                    yield return null;
                    SampleHat();
                }
                CheckCarry(false);
                Assert.That(pivot.localScale, Is.EqualTo(Vector3.one));
                Assert.That(pivot.parent, Is.SameAs(head));
                Assert.That(brim.GetBlendShapeWeight(crease), Is.LessThan(.5f), "The brim must relax.");
                Assert.That(pivot.localPosition.sqrMagnitude, Is.LessThan(.000001f));
                Assert.That(Quaternion.Angle(pivot.localRotation, Quaternion.identity), Is.LessThan(.01f));
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        /// <summary>
        /// The boarding clip has to PLAY during the boarding, which sounds
        /// like nothing to assert until it does not.
        ///
        /// Every clip hangs off one manual graph, and one Evaluate advances
        /// all of them whether the mixer is listening or not. The board clip
        /// used to be seeked to zero at the start of the DISMOUNT and then
        /// left running through the dismount and the walk, so by the time
        /// its own phase began it stood five seconds into two and a half and
        /// was clamped on its last key - the seated drive pose. He finished
        /// getting in before the door had opened, in mid-air, and then slid
        /// into the car already sitting down.
        ///
        /// Nothing caught it: the timeline tests are pure arithmetic, and
        /// the beat test above skips the root height during Boarding on
        /// purpose. So this measures the POSE, against two references taken
        /// from the same run rather than against typed constants.
        /// </summary>
        [UnityTest]
        public IEnumerator Boarding_HeIsStillStandingWhenTheDoorReachesFullOpen()
        {
            var root = new GameObject("Ferryman Boarding Pose Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                LastRouteFerrymanPresentation ferryman = harness.Ferryman;
                var registry = ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();

                // Batch mode draws nothing, and a culled Animator writes no
                // bone at all - the entire rig reads back in its bind pose,
                // which looks exactly like a clip with no keys. Every
                // measurement below is meaningless without this line.
                registry.Animator.cullingMode =
                    AnimatorCullingMode.AlwaysAnimate;

                Assert.That(ferryman.TryBeginBoarding(), Is.True);

                // BOOTS, not the pelvis. Every pose in this library is
                // authored as bone ROTATIONS, so the pelvis barely leaves
                // its bind height whatever he is doing - measured, it moves
                // 0.07 m between walking and driving, which is inside the
                // walk's own bob and proves nothing. His feet move 0.46 m,
                // because the drive pose puts them forward on the pedals
                // while the stand pose has them on the sole plane. So the
                // lower boot's height above his own root is the signal.
                float plantedAnkle = float.MinValue;
                float ankleAtOpenDoor = float.NaN;
                float seatDistanceAtOpenDoor = float.NaN;
                for (int step = 0;
                     step < BoardingSteps && !ferryman.IsDriving;
                     step++)
                {
                    yield return null;
                    float ankle = Mathf.Min(
                        registry.LeftFoot.position.y,
                        registry.RightFoot.position.y) -
                        ferryman.transform.position.y;
                    if (ferryman.Phase ==
                        LastRouteFerrymanPhase.WalkingToDoor)
                    {
                        // The highest the LOWER boot ever gets while he is
                        // walking, so the reference is the top of a stride
                        // rather than a lucky frame.
                        plantedAnkle = Mathf.Max(plantedAnkle, ankle);
                    }

                    if (float.IsNaN(ankleAtOpenDoor) &&
                        ferryman.Phase ==
                            LastRouteFerrymanPhase.Boarding &&
                        harness.Doors.DriverOpenness > 0.99f)
                    {
                        ankleAtOpenDoor = ankle;
                        Vector3 toSeat =
                            harness.Car.DriverSeatAnchor.position -
                            ferryman.transform.position;
                        toSeat.y = 0f;
                        seatDistanceAtOpenDoor = toSeat.magnitude;
                    }
                }

                Assert.That(ferryman.IsDriving, Is.True);
                float pedalAnkle = Mathf.Min(
                    registry.LeftFoot.position.y,
                    registry.RightFoot.position.y) -
                    ferryman.transform.position.y;

                Assert.That(
                    ankleAtOpenDoor,
                    Is.Not.NaN,
                    "The driver's door never reached full open, so there " +
                    "is nothing to measure the pose against.");

                // The two references have to be tellable apart, or
                // everything below would pass on a rig that never moved -
                // which is exactly what a culled Animator gives you.
                float lift = pedalAnkle - plantedAnkle;
                Assert.That(
                    lift,
                    Is.GreaterThan(0.10f),
                    $"Walking ({plantedAnkle:0.###} m) and driving " +
                    $"({pedalAnkle:0.###} m) put his boots at the same " +
                    "height above his root, so this test cannot tell the " +
                    "two poses apart - most likely the Animator wrote no " +
                    "bones at all.");

                // The door is fully open at phase 0.34 and the root does not
                // start moving until 0.36, so at this instant he is still
                // outside, on the lot, reaching for a door he has just
                // pulled. Boots anywhere near the pedals here is the old
                // bug: the clip clamped on its final key.
                Assert.That(
                    ankleAtOpenDoor,
                    Is.LessThan(plantedAnkle + (lift * 0.25f)),
                    $"When the door reached full open his boots were " +
                    $"{ankleAtOpenDoor:0.###} m above his root, against " +
                    $"{plantedAnkle:0.###} m on his feet and " +
                    $"{pedalAnkle:0.###} m on the pedals: he is taking the " +
                    "driving pose in mid-air before he has moved an inch " +
                    "towards the car.");

                // And he really had not moved yet - the complaint was that
                // the pose arrives early, not that the metres do.
                Assert.That(
                    seatDistanceAtOpenDoor,
                    Is.GreaterThan(1.0f),
                    "He was already most of the way into the cabin by the " +
                    "time the door finished opening.");

                Assert.That(
                    Vector3.Distance(
                        registry.Pelvis.position,
                        harness.Car.DriverSeatAnchor.position),
                    Is.LessThan(SeatTolerance),
                    "and he still has to end up on the drawn seat.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator PassengerSeat_OpensOnlyOnceHeIsBehindTheWheel()
        {
            var root = new GameObject("Ferryman Passenger Seat Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                // Fetched before it is added, exactly as the car's own
                // factory does it: the controller disallows duplicates, so
                // a blind AddComponent on a hero who already has one hands
                // back null rather than a second component.
                //
                // The camera comes from the harness by hand, too. Its
                // Camera component is disabled so the test draws nothing,
                // and a scene search for one therefore finds nothing.
                var controller = harness.Player.GameObject
                    .GetComponent<PlayerAnimatedInteractionController>();
                if (controller == null)
                {
                    controller = harness.Player.GameObject
                        .AddComponent<PlayerAnimatedInteractionController>();
                }

                controller.Initialize(harness.Player, harness.Camera);

                LastRouteCarSeatPlan seat = LastRouteCarSeatPlan.Create(
                    harness.Car,
                    harness.Car.transform.position.y);
                Assert.That(seat.IsPresent, Is.True);

                var seatObject = new GameObject("Passenger Seat");
                seatObject.transform.SetParent(root.transform, false);
                var interaction = seatObject
                    .AddComponent<LastRouteCarSeatInteraction>();
                interaction.Initialize(
                    harness.Player,
                    controller,
                    seat,
                    harness.Car);
                interaction.AttachFerryman(harness.Ferryman);

                // The hero stands on the dock, so height is never the thing
                // refusing him.
                harness.Player.Motor.Teleport(seat.EntryRootPosition);
                harness.Player.GameObject.transform.rotation =
                    seat.EntryRotation;
                yield return null;

                Assert.That(
                    interaction.IsInvited,
                    Is.False,
                    "The man who owns the car is still sitting on it.");
                Assert.That(
                    interaction.CanInteract(harness.Player.Interactor),
                    Is.False,
                    "The passenger seat is his to offer, and he has not " +
                    "offered it.");

                // He says yes, and the whole beat plays out.
                Assert.That(
                    harness.Ferryman.TryBeginBoarding(),
                    Is.True);
                for (int step = 0;
                     step < BoardingSteps && !harness.Ferryman.IsDriving;
                     step++)
                {
                    yield return null;
                }

                Assert.That(harness.Ferryman.IsDriving, Is.True);
                Assert.That(interaction.IsInvited, Is.True);
                Assert.That(
                    interaction.CanInteract(harness.Player.Interactor),
                    Is.True,
                    "Once he is behind the wheel the seat beside him is " +
                    "real.");

                // And getting in opens the door he gets in through.
                interaction.Interact(harness.Player.Interactor);
                float widest = 0f;
                for (int step = 0; step < BoardingSteps; step++)
                {
                    yield return null;
                    widest = Mathf.Max(widest, harness.Doors.PassengerOpenness);
                    if (interaction.IsSeated &&
                        harness.Doors.PassengerOpenness <= 0f)
                    {
                        break;
                    }
                }

                Assert.That(
                    interaction.IsSeated,
                    Is.True,
                    "The hero never settled into the passenger seat.");
                Assert.That(
                    widest,
                    Is.GreaterThan(0.99f),
                    "The passenger door has to open for him the way the " +
                    "driver's opens for the Ferryman.");
                Assert.That(
                    harness.Doors.PassengerOpenness,
                    Is.LessThan(0.01f),
                    "and be shut once he is sitting in the car.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator PassengerSeat_FacesTheWayTheCarPoints()
        {
            var root = new GameObject("Ferryman Seat Facing Test");
            try
            {
                Harness harness = BuildHarness(
                    root.transform,
                    buildFerryman: false);

                LastRouteCarSeatPlan seat = LastRouteCarSeatPlan.Create(
                    harness.Car,
                    harness.Car.transform.position.y);
                Assert.That(seat.IsPresent, Is.True);

                // The regression this exists for was silent. The seat used
                // to take its facing from the imported Body node, whose
                // forward is very nearly vertical; flattening it produced a
                // zero vector, LookRotation warned into the log and returned
                // IDENTITY, and the hero rode a car with transparent glass
                // while facing world +Z. Asserting "not identity" alone
                // would not have caught it either, so this asserts the
                // actual direction against the drawn cabin.
                Vector3 cabinForward =
                    harness.Car.SteeringWheelPivot.position -
                    harness.Car.DriverSeatAnchor.position;
                cabinForward.y = 0f;
                cabinForward.Normalize();

                Vector3 seatForward = seat.EntryRotation * Vector3.forward;
                Assert.That(
                    Vector3.Dot(seatForward, cabinForward),
                    Is.GreaterThan(0.99f),
                    $"A seated passenger looks {seatForward} while the car " +
                    $"points {cabinForward}.");
                Assert.That(
                    Mathf.Abs(seatForward.y),
                    Is.LessThan(0.01f),
                    "A seated passenger must not look at the sky or the " +
                    "floor pan.");

                yield return null;
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        /// <summary>
        /// The throw is a THROW - the whole arm, not the wrist.
        ///
        /// It used to be fourteen degrees of elbow and thirty-six of
        /// wrist, with the shoulder and clavicle not keyed at all, so the
        /// coin moved and the man holding it did not. Nothing caught that,
        /// because the only coin test compares the coin against the palm
        /// anchor it is WRITTEN from - which agrees with itself whatever
        /// the arm is doing, and agrees just as well when the Animator is
        /// culled and the whole rig is sitting in its bind pose.
        ///
        /// So this measures the palm against the man: how far it travels
        /// over a loop, and that the other hand does not move while it
        /// happens.
        /// </summary>
        [UnityTest]
        public IEnumerator Toss_SwingsTheWholeArmAndLeavesTheBraceOnTheBonnet()
        {
            var root = new GameObject("Ferryman Toss Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                var registry = harness.Ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();
                var anchors = harness.Ferryman
                    .GetComponentInChildren<LastRouteFerrymanRigAnchors>(
                        true);
                Assert.That(anchors, Is.Not.Null);

                // Without this the Animator writes no bone at all in batch
                // mode and every sample below is the bind pose.
                registry.Animator.cullingMode =
                    AnimatorCullingMode.AlwaysAnimate;

                Transform root3D = harness.Ferryman.transform;
                float lowestPalm = float.MaxValue;
                float highestPalm = float.MinValue;
                float shoulderToPalmAtTop = 0f;
                var braceSamples = new System.Collections.Generic.List<
                    Vector3>();
                for (int step = 0; step < IdleSteps; step++)
                {
                    yield return null;
                    float palm = anchors.CoinRestAnchor.position.y -
                                 root3D.position.y;
                    if (palm > highestPalm)
                    {
                        highestPalm = palm;
                        shoulderToPalmAtTop = palm;
                    }

                    lowestPalm = Mathf.Min(lowestPalm, palm);
                    braceSamples.Add(
                        registry.Pelvis.InverseTransformPoint(
                            anchors.RightHand.position));
                }

                // Half a metre of hand is the whole point of the change.
                // The old wrist-only toss moved it about six centimetres.
                float travel = highestPalm - lowestPalm;
                Assert.That(
                    travel,
                    Is.GreaterThan(0.50f),
                    $"His coin hand only travels {travel:0.###} m over a " +
                    "whole wait loop. The toss is supposed to read as a " +
                    "man throwing a coin, not as a man twitching a wrist.");

                // And it goes UP, rather than merely being wide.
                Assert.That(
                    shoulderToPalmAtTop,
                    Is.GreaterThan(registry.HeadAnchor.position.y -
                                   root3D.position.y - 0.25f),
                    "At the top of the throw his palm should be up around " +
                    "his own cap, not out at his side.");

                // The right hand is braced on the bonnet with three
                // millimetres to spare, and it hangs off the chest - so a
                // throw that turns the torso takes it off the metal. It is
                // measured in the pelvis's own space so his breathing does
                // not read as drift.
                Vector3 min = braceSamples[0];
                Vector3 max = braceSamples[0];
                foreach (Vector3 sample in braceSamples)
                {
                    min = Vector3.Min(min, sample);
                    max = Vector3.Max(max, sample);
                }

                Assert.That(
                    (max - min).magnitude,
                    Is.LessThan(0.05f),
                    $"His coat and therefore his hips wander {max - min} " +
                    "during the toss: the throw has got into the torso, " +
                    "and the bracing palm will be off the bonnet.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator HeSwingsOneLegAtATimeAndCarriesNoLightOfHisOwn()
        {
            var root = new GameObject("Ferryman Idle Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                var registry = harness.Ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();
                float bumper = harness.Car.PerchSolesAnchor.position.y;

                // Every staged pedestrian ships as CullUpdateTransforms,
                // which is right in the city and useless here: batch mode
                // draws nothing, so the Animator declines to write a
                // single bone and the whole rig reads back in its bind
                // pose. That is not a harmless quirk to work around - it
                // is the reason a pose assertion can look green while
                // proving nothing, because the bind ankles happen to sit
                // at exactly equal height. Off for this instance only.
                registry.Animator.cullingMode =
                    AnimatorCullingMode.AlwaysAnimate;

                // No light of his own, anywhere. He used to be handed a
                // bare Point with no fixture drawn for it, parented beside
                // him and rewritten every LateUpdate so it walked the lot
                // at his shoulder - a patch of warmth following a man
                // around in the dark with nothing casting it. What lights
                // him now is a head on the island's own mast, built by
                // CityDistrictPointOfInterestWorldBuilder and aimed at the
                // car, so it belongs to the place and stays where it is.
                Transform ferrymanRoot = harness.Ferryman.transform.parent;
                Assert.That(ferrymanRoot, Is.Not.Null);
                Assert.That(
                    ferrymanRoot.GetComponentsInChildren<Light>(true),
                    Is.Empty,
                    "Nothing under the Ferryman may emit: his light is a " +
                    "fixture on the lot, not a component on the man.");

                // And the legs. He kicks one boot off the bumper at a
                // time, which is what lets the perch stay measured against
                // the other one - so across a whole wait loop the LOWER of
                // the two boots must never rise off the metal, while the
                // higher one must, repeatedly.
                float worstPlanted = 0f;
                float bestSwing = 0f;
                for (int step = 0; step < IdleSteps; step++)
                {
                    yield return null;

                    float left = registry.LeftFoot.position.y - bumper;
                    float right = registry.RightFoot.position.y - bumper;
                    float planted = Mathf.Min(left, right);
                    float swung = Mathf.Max(left, right);
                    worstPlanted = Mathf.Max(worstPlanted, planted);
                    bestSwing = Mathf.Max(bestSwing, swung - planted);
                }

                // Ankles, not soles, so the tolerance is a boot's height
                // plus a centimetre of slack rather than zero.
                Assert.That(
                    worstPlanted,
                    Is.LessThan(0.20f),
                    $"His lower boot rose {worstPlanted:0.###} m over the " +
                    "bumper: both legs are swinging at once.");
                Assert.That(
                    bestSwing,
                    Is.GreaterThan(0.03f),
                    $"The legs only ever parted by {bestSwing:0.###} m - " +
                    "he has stopped swinging them.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator FerrymanUsesTheSameDefaultNpcAndRestrictedOutfitAcrossPlacements()
        {
            var root = new GameObject("Ferryman Default Identity Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                LastRouteFerrymanPresentation first = harness.Ferryman;
                var otherCar = LastRouteCarFactory.Create(root.transform,
                    LastRouteCarPlan.At(new Vector3(15f, 0f, 0f), Vector3.left));
                var next = LastRouteFerrymanFactory.Create(root.transform, LastRouteFerrymanPlan.Create(otherCar),
                    otherCar, null, LastRouteFerrymanVoice.Mountain(1));
                var firstActor = first.GetComponent<VillageResidentPresentation>();
                var secondActor = next.GetComponent<VillageResidentPresentation>();
                Assert.That(firstActor, Is.Not.Null);
                Assert.That(secondActor, Is.Not.Null);
                Assert.That(first.GetComponentInChildren<CityPedestrianAssetRegistry>(true), Is.Null);
                Assert.That(next.GetComponentInChildren<CityPedestrianAssetRegistry>(true), Is.Null);
                var firstWardrobe = first.GetComponent<NpcWardrobe>();
                var secondWardrobe = next.GetComponent<NpcWardrobe>();
                Assert.That(firstWardrobe.EquippedItemIds, Is.EquivalentTo(secondWardrobe.EquippedItemIds));
                Assert.That(firstWardrobe.GetEquippedItem("outerwear"), Is.EqualTo(DefaultNpcPopulation.FerrymanCoatItem));
                Assert.That(firstWardrobe.GetEquippedItem("headwear"), Is.EqualTo("headwear.everyday"));
                Assert.That(firstWardrobe.GetEquippedItem("boots"), Is.EqualTo("boots.work"));
                var brim = HatPart(first, "Peak");
                Assert.That(HatPart(next, "Peak").sharedMesh, Is.SameAs(brim.sharedMesh));
                var span = new Bounds();
                foreach (var p in CityPedestrianShoeContacts.SkinWorldVertices(brim))
                    span.Encapsulate(Quaternion.Inverse(first.transform.rotation) * (p - first.Rig.HeadAnchor.position));
                Assert.That(span.size.x, Is.InRange(.38f, .46f), "Full brim at both stops");
                var face = CityPedestrianHandProps.FindSocket(firstActor.ModelRoot, "GEO_FaceSurface")
                    .GetComponent<SkinnedMeshRenderer>();
                Assert.That(CharacterJointDeformation.FindShape(face.sharedMesh, "UnderBrim"), Is.GreaterThanOrEqualTo(0));
                firstActor.GetComponent<DefaultNpcBodyShape>().ValidateBindings();
                Assert.That(secondActor.Animator.avatar, Is.SameAs(firstActor.Animator.avatar));
                Assert.That(first.Speaker.DesignId, Is.EqualTo(next.Speaker.DesignId));
                yield return null;
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        private static SkinnedMeshRenderer HatPart(LastRouteFerrymanPresentation driver, string part)
        {
            var skin = CityPedestrianHandProps.FindSocket(driver.transform, "CLO_Hat_everyday" + part)
                .GetComponent<SkinnedMeshRenderer>();
            Assert.That(skin.enabled && !skin.forceRenderingOff, Is.True);
            return skin;
        }

        private static Vector3[] InPivotSpace(SkinnedMeshRenderer skin, Transform pivot)
        {
            var vertices = CityPedestrianShoeContacts.SkinWorldVertices(skin);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = pivot.InverseTransformPoint(vertices[i]);
            return vertices;
        }

        // -------------------------------------------------------- harness

        private sealed class Harness
        {
            public PlayerRuntime Player;
            public InventoryTargetInteractionController TargetInteraction;
            public Camera Camera;
            public LastRouteCarAssetRegistry Car;
            public LastRouteCarDoors Doors;
            public LastRouteCarSuspension Suspension;
            public LastRouteFerrymanPresentation Ferryman;
        }

        private static Harness BuildHarness(
            Transform parent,
            bool buildFerryman = true)
        {
            CreateGround(parent);

            var cameraObject = new GameObject("Ferryman Test Camera");
            cameraObject.transform.SetParent(parent, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;

            var uiObject = new GameObject("Ferryman Test UI");
            uiObject.transform.SetParent(parent, false);
            InteractionPromptView prompt =
                uiObject.AddComponent<InteractionPromptView>();

            PlayerRuntime player = PlayerFactory.Create(
                parent,
                new Vector3(0f, PlayerFactory.GroundedRootOffset, -6f),
                camera,
                new AlwaysWalkableArea(),
                prompt);
            PlayerCameraFollow follow =
                cameraObject.AddComponent<PlayerCameraFollow>();
            follow.Initialize(
                camera,
                player.GameObject.transform,
                interior: false);

            IntoxicationHudView hud =
                uiObject.AddComponent<IntoxicationHudView>();
            InventoryTargetInteractionController targetInteraction =
                uiObject.AddComponent<
                    InventoryTargetInteractionController>();
            targetInteraction.Initialize(player, follow, hud);

            // The car straight from its prefab rather than through its own
            // placement: where it parks is that feature's problem, and this
            // one is about the man on it.
            GameObject carPrefab = LastRouteCarAssetRegistry.LoadPrefab();
            Assert.That(
                carPrefab,
                Is.Not.Null,
                "The Last Route car prefab must be available.");
            GameObject car = Object.Instantiate(carPrefab, parent);
            car.transform.SetPositionAndRotation(
                Vector3.zero,
                Quaternion.identity);
            var registry =
                car.GetComponentInChildren<LastRouteCarAssetRegistry>(true);
            Assert.That(registry, Is.Not.Null);
            Assert.That(registry.IsBound, Is.True);

            // The doors and the springs, raised the way the factory raises
            // them. Skipping them would let every door assertion below pass
            // against a car that has none.
            LastRouteCarFactory.InstallMechanisms(car.transform, registry);

            var harness = new Harness
            {
                Player = player,
                Camera = camera,
                TargetInteraction = targetInteraction,
                Car = registry,
                Doors = car.GetComponent<LastRouteCarDoors>(),
                Suspension = car.GetComponent<LastRouteCarSuspension>()
            };
            Assert.That(harness.Doors, Is.Not.Null);
            Assert.That(harness.Doors.IsInitialized, Is.True);
            Assert.That(harness.Suspension, Is.Not.Null);
            Assert.That(harness.Suspension.IsInitialized, Is.True);

            if (!buildFerryman)
            {
                return harness;
            }

            LastRouteFerrymanPlan plan =
                LastRouteFerrymanPlan.Create(registry);
            Assert.That(
                plan.IsPresent,
                Is.True,
                "A parked car must always carry a Ferryman.");

            harness.Ferryman = LastRouteFerrymanFactory.Create(
                parent,
                plan,
                registry,
                targetInteraction,
                LastRouteFerrymanVoice.Island(
                    GameSessionState.DefaultCitySeed));
            Assert.That(
                harness.Ferryman,
                Is.Not.Null,
                "The staged Ferryman failed to spawn.");
            return harness;
        }

        /// <summary>
        /// He turns the wheel. Through a real corner, with the rim rolled
        /// past thirty degrees by the car's own driver, both palms stay on
        /// the grips to the bus driver's own tolerance - the mirror of
        /// `DriverPresentation_TracksWheelPressesButtonAndLooksAtDoor`, and
        /// the only real guard on the feature: nothing else in the LastRoute
        /// suite measures steering at all, so a wheel wired backwards or
        /// never engaging would ship green without this.
        /// </summary>
        [UnityTest]
        public IEnumerator Driving_HisHandsRideTheTurningRim()
        {
            var root = new GameObject("Ferryman Steering Test");
            try
            {
                Harness harness = BuildHarness(root.transform);
                LastRouteFerrymanPresentation ferryman = harness.Ferryman;
                var pedestrianRegistry = ferryman
                    .GetComponent<LastRouteFerrymanRigAnchors>();

                // Batch mode draws nothing, and a culled Animator writes no
                // bone at all - the rig reads back in bind pose and every
                // grip distance below passes vacuously.
                pedestrianRegistry.Animator.cullingMode =
                    AnimatorCullingMode.AlwaysAnimate;

                Assert.That(ferryman.TryBeginBoarding(), Is.True);
                for (int step = 0;
                     step < BoardingSteps && !ferryman.IsDriving;
                     step++)
                {
                    yield return null;
                }

                Assert.That(
                    ferryman.IsDriving,
                    Is.True,
                    "He never made it behind the wheel.");

                // The car's own driver, on a road with a corner in it.
                // InstallMechanisms already raised and initialized him with
                // the doors and the springs; the test only hands him a road.
                var driver = harness.Car
                    .GetComponent<LastRouteCarDriver>();
                Assert.That(
                    driver,
                    Is.Not.Null,
                    "The mechanisms install the driver with the springs.");
                driver.Begin(
                    BuildBentRoad(),
                    LastRouteCarDriveProfile.City);

                int contactSamples = 0;
                float worstGrip = 0f;
                float widestRim = 0f;
                for (int step = 0; step < 1500 && driver.IsDriving; step++)
                {
                    yield return null;
                    widestRim = Mathf.Max(
                        widestRim,
                        Mathf.Abs(driver.SteeringWheelDegrees));
                    if (Mathf.Abs(driver.SteeringWheelDegrees) <= 30f ||
                        ferryman.SteeringHandsWeight < 1f)
                    {
                        continue;
                    }

                    contactSamples++;
                    worstGrip = Mathf.Max(
                        worstGrip,
                        Mathf.Max(
                            ferryman.LeftGripDistance,
                            ferryman.RightGripDistance));
                }

                Assert.That(
                    widestRim,
                    Is.GreaterThan(30f),
                    "The corner never turned the rim; the test measured " +
                    "nothing.");
                Assert.That(
                    contactSamples,
                    Is.GreaterThan(30),
                    "Too few frames with the rim turned and the hands " +
                    "committed to prove contact.");
                Assert.That(
                    worstGrip,
                    Is.LessThanOrEqualTo(
                        LastRouteFerrymanPresentation.MaximumGripError),
                    "His palms must ride the turned rim, not hover where " +
                    "the clip drew them.");
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        /// <summary>A short lead, a quarter arc tight enough to hold the
        /// steering clamp at full lock, and a run out.</summary>
        private static LastRouteCarDrivePath BuildBentRoad()
        {
            var points = new System.Collections.Generic.List<Vector3>();
            for (float distance = 0f; distance <= 8f; distance += 1f)
            {
                points.Add(new Vector3(0f, 0f, distance));
            }

            var center = new Vector3(6f, 0f, 8f);
            const int divisions = 12;
            for (int index = 1; index <= divisions; index++)
            {
                float angle = Mathf.PI * 0.5f * index / divisions;
                points.Add(center + new Vector3(
                    -Mathf.Cos(angle) * 6f,
                    0f,
                    Mathf.Sin(angle) * 6f));
            }

            for (float distance = 1f; distance <= 8f; distance += 1f)
            {
                points.Add(new Vector3(6f + distance, 0f, 14f));
            }

            return new LastRouteCarDrivePath(points);
        }

        private static void CreateGround(Transform parent)
        {
            GameObject ground = GameObject.CreatePrimitive(
                PrimitiveType.Cube);
            ground.name = "Ferryman Test Ground";
            ground.transform.SetParent(parent, false);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(80f, 1f, 80f);
        }

        private sealed class AlwaysWalkableArea : IWalkableArea
        {
            public bool Contains(Vector3 position, float radius = 0f)
            {
                return true;
            }

            public Vector3 Constrain(
                Vector3 currentPosition,
                Vector3 desiredPosition,
                float radius = 0f)
            {
                return desiredPosition;
            }

            public Vector3 ClosestPoint(
                Vector3 position,
                float radius = 0f)
            {
                return position;
            }
        }
    }
}
