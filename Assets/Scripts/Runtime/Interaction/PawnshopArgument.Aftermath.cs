using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class PawnshopArgument
    {
        internal enum Act { Idle, WaitForRelease, Approach, Defiance, Aisle, Exit, Door }
        private Act act;
        internal Act CurrentAct => act;
        private PawnshopInteriorRoot shop;
        private PlayerAnimatedInteractionController controller;
        private Transform leftElbow, leftWrist;
        private AnatomicalHandFrame leftPalm;
        private Vector3 lip;
        private float elapsed, speechClock;
        private bool taunted, shouted, orderedOut;
        private HomeUrineEffect stream;
        private const float PourStart = 1.65f;
        private const float PourEnd = 4.42f;
        private const float Surprise = 3.45f;
        private const float Shout = 4.14f;
        private const float Finish = 5.85f;

        private void ChangeAct(Act next)
        {
            act = next;
            elapsed = 0f;
        }

        internal void AdvanceAftermath()
        {
            if (act == Act.Idle || Session.IsActive) return;
            if (!shop || !shop.isActiveAndEnabled || !listener || !controller || SceneTransitionService.IsTransitioning)
            {
                StopAftermath();
                return;
            }
            bool paused = GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused;
            Session.Bubbles.RenderEnabled = !paused;
            if (paused) return;
            elapsed += Time.deltaTime;
            if (act == Act.WaitForRelease)
            {
                // The dialogue's exit clip and camera must have returned their leases.
                if (!controller.TryBeginGroundedSequence(shop.CameraFollow, ReleaseAction))
                {
                    if (elapsed > 1f) StopAftermath();
                    return;
                }
                var opening = shop.World.GetAnchor("AmphoraLip");
                lip = opening.position;
                stream = new GameObject("Amphora stream").AddComponent<HomeUrineEffect>();
                stream.transform.SetParent(shop.World.Root, false);
                stream.InitializeVessel(opening, .065f, "Pawnshop.Amphora");
                stream.enabled = false;
                var registry = visual.Registry;
                registry.TryGetPart(Player3DAnatomicalPart.LeftForearm, out var forearm);
                registry.TryGetPart(Player3DAnatomicalPart.LeftHand, out var hand);
                leftElbow = forearm.Bone;
                leftWrist = hand.Bone;
                leftPalm = hands.GetAnatomicalFrame(true);
                GameCursor.Capture(this, CursorLockMode.Locked, false, 8);
                ChangeAct(Act.Approach);
            }
            if (taunted)
            {
                speechClock += Time.deltaTime;
                Session.Bubbles.AdvanceTo(speechClock);
                if (shouted && !orderedOut && (act == Act.Aisle || act == Act.Exit) && !Session.Bubbles.IsShowing(this))
                {
                    orderedOut = true;
                    ShoutLine(this, "pawnshop.argument.out");
                }
            }
            switch (act)
            {
                case Act.Approach:
                    if (!Walk(lip - Vector3.right * .72f, Vector3.right)) break;
                    visual.SetInteractionHandoffLocked(true);
                    hands.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical);
                    hands.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical);
                    ChangeAct(Act.Defiance);
                    break;
                case Act.Defiance:
                    if (!taunted && elapsed >= PourStart)
                    {
                        speechClock = Session.SpeechClock;
                        Session.Bubbles.DeclareSpeaker(listener, head, NpcVoiceCatalog.HeroMutterDesignId,
                            NpcEarshotProfile.Conversation);
                        ShoutLine(listener, "pawnshop.argument.ambrosia");
                        stream.enabled = true;
                        stream.BeginEmission();
                        taunted = true;
                    }
                    if (!shouted && elapsed >= Shout && !Session.Bubbles.IsShowing(listener))
                    {
                        Session.Bubbles.DeclareSpeaker(dialogue.SellerSpeech);
                        ShoutLine(this, "pawnshop.argument.shout");
                        shouted = true;
                    }
                    if (elapsed < Finish || !shouted) break;
                    ReleasePose();
                    ChangeAct(Act.Aisle);
                    break;
                case Act.Aisle:
                    // Turn down the centre aisle only after clearing the glass case.
                    if (Walk(new Vector3(.55f, 0, -.78f), Vector3.back)) ChangeAct(Act.Exit);
                    break;
                case Act.Exit:
                    if (!Walk(shop.Layout.DoorDock, Vector3.back)) break;
                    ChangeAct(Act.Door);
                    controller.EndStationaryAction(ReleaseAction);
                    shop.Exit.Interact(listener);
                    if (!shop.Exit.GetComponent<PlayerDoorActionTarget>().IsPerforming) StopAftermath();
                    break;
                case Act.Door:
                    if (!shop.Exit.GetComponent<PlayerDoorActionTarget>().IsPerforming) StopAftermath();
                    break;
            }
        }

        private void ShoutLine(Object speaker, string key)
        {
            string line = LocalizationService.Get(key);
            Session.Bubbles.ShowAt(speaker, line, speechClock,
                SpeechDelivery.ResolveSpokenDuration(line, SpeechDelivery.ReadingTailSeconds));
        }

        private bool Walk(Vector3 target, Vector3 facing)
        {
            target.y = PlayerFactory.GroundedRootOffset;
            var motor = shop.Player.Motor;
            if (motor.MoveTowardsSupportedInteractionPose(target, Quaternion.LookRotation(facing), Time.deltaTime, false))
                return true;
            motor.PreserveExternallyGuidedMotion();
            if (motor.InteractionPoseMoveStalled || elapsed > 6f) StopAftermath();
            return false;
        }

        private void FrameAftermath()
        {
            if (!shop || act == Act.WaitForRelease || GameTimeScaleRuntime.IsPaused ||
                SceneTransitionService.IsTransitioning) return;
            var clerk = shop.Clerk;
            bool usingVase = act == Act.Defiance;
            bool reaction = usingVase && elapsed >= Surprise && elapsed < Shout + .33f;
            clerk.ApplyIdleVariation(Time.time, false, 1f, usingVase ? lip : head.position);
            if (usingVase)
            {
                PoseHero();
                if (taunted && Session.Bubbles.TryGetSpeechFaceSample(listener, out var heroSample))
                    visual.TrySetSpeechFace(this, SpeechFaceAnimation.Resolve(heroSample, SpeechFaceProfile.Hero, speechClock));
                else visual.ReleaseSpeechFace(this);
            }
            if (reaction || shouted)
            {
                float recoil = reaction ? Ease(Surprise, Surprise + .19f, elapsed) *
                    (1f - Ease(Surprise + .27f, Shout, elapsed)) : 0f;
                clerk.Head.rotation = Quaternion.AngleAxis(-11f * recoil, clerk.transform.right) * clerk.Head.rotation;
                float protest = usingVase ? Ease(Surprise, Shout, elapsed) : act == Act.Aisle ? 1f - Ease(.2f, 1.5f, elapsed) : 0f;
                if (protest > 0)
                {
                    Vector3 centre = clerk.transform.position + Vector3.up * 1.28f + clerk.transform.forward * .36f;
                    clerk.ApplyHandContacts(centre + clerk.transform.right * .43f, null, protest);
                }
            }
            shop.Trade.ClerkLook.Support(0f);
            if (shouted && Session.Bubbles.TryGetSpeechFaceSample(this, out var sample))
                dialogue.TrySetSpeechFace(this, SpeechFaceAnimation.Resolve(sample, SpeechFaceProfile.Foreman, speechClock));
            else if (reaction)
                dialogue.TrySetSpeechFace(this, new SpeechFacePose(SpeechMouthPose.Round, SpeechFaceExpression.Emphasis));

            Vector3 p = root.position;
            if (act == Act.Approach)
            {
                float t = Mathf.Clamp01(p.x / 2.62f);
                Shot(new Vector3(.06f + t * 1.38f, 1.65f, -2.96f),
                    Vector3.Lerp(p + Vector3.up * 1.1f, lip, .23f), 52f - 7f*t, 2f*t);
            }
            else if (usingVase && elapsed < PourStart)
            {
                // Show the two hands at the fly before cutting behind the shoulder.
                float pull = Ease(.62f, 1.23f, elapsed);
                Shot(p + root.forward * .59f + root.right * 1.22f + Vector3.up * 1.38f,
                    p + root.forward * .11f + Vector3.up * (1.22f - .12f * pull), 57f - 8f * pull, -2f);
            }
            else if (reaction)
            {
                float t = Ease(Surprise, Shout, elapsed);
                Vector3 face = clerk.Head.position;
                Shot(face + new Vector3(.30f,.025f,-1.00f), face + Vector3.down * .025f, 38f - 6f*t, -4f*t);
            }
            else if (usingVase)
            {
                float push = Ease(PourStart, PourStart + .75f, elapsed) * (1f - Ease(Shout, Finish, elapsed));
                Shot(new Vector3(1.50f + .58f*push, 1.54f, -1.45f),
                    Vector3.Lerp(p + Vector3.up * .99f, lip, .55f), 68f - 19f*push, 2f + 3f*push);
            }
            else if (act == Act.Aisle)
                Shot(new Vector3(.10f,1.56f,-3.79f), p + Vector3.up * 1.13f, 42f, -3f);
            else
                Shot(new Vector3(-.86f,1.86f,-.22f),
                    Vector3.Lerp(p + Vector3.up * 1.05f, shop.Exit.InteractionPosition, .39f),
                    Mathf.Lerp(64f, 43f, Mathf.InverseLerp(-1f,-3.55f,p.z)), 0f);
        }

        private void Shot(Vector3 eye, Vector3 aim, float lens, float roll) =>
            shop.CameraFollow.SetFixedPose(eye, Quaternion.LookRotation(aim - eye) * Quaternion.Euler(0,0,roll), lens);

        private void PoseHero()
        {
            visual.SampleInteractionNeutralPose();
            float hold = Ease(.09f,.63f,elapsed) * (1f - Ease(5.2f,5.78f,elapsed));
            float pull = Ease(.72f,1.23f,elapsed) * (1f - Ease(4.69f,5.13f,elapsed));
            float tug = Ease(.55f,.73f,elapsed) * (1f - Ease(.86f,1.17f,elapsed));
            float lookBack = Ease(1.29f,1.84f,elapsed) * (1f - Ease(2.38f,3.02f,elapsed));
            chest.rotation = Quaternion.AngleAxis(-32f * lookBack, root.up) *
                Quaternion.AngleAxis(hold * (9f + Mathf.Sin(elapsed * 5f)), root.right) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(-66f * lookBack, root.up) *
                Quaternion.AngleAxis(hold * 19f - lookBack * 31f, root.right) * head.rotation;
            Vector3 belt = visual.Registry.Anchors.Pelvis.position + root.forward * .19f;
            // Brace the waistband with the left hand. Pinch, pull down and later zip back up.
            Vector3 brace = belt + root.up * .105f - root.right * (.09f * tug + .04f * pull);
            Vector3 slider = belt + root.up * (.105f - .153f * pull) +
                root.forward * (.052f * tug + .028f * pull) - root.right * .038f;
            Reach(true, leftUpper, leftElbow, leftWrist, leftPalm, brace, hold);
            Reach(false, upper, elbow, wrist, palm, slider, hold);
            if (taunted) Pour(belt + root.forward * .066f);
        }

        private void Reach(bool left, Transform shoulder, Transform arm, Transform hand,
            AnatomicalHandFrame frame, Vector3 belt, float weight)
        {
            Vector3 side = left ? -root.right : root.right;
            var rotation = frame.ResolveHandRotation(-root.forward, (-side - root.up*.45f).normalized);
            LimbTwoBoneIk.Solve(shoulder, arm, hand, frame.ResolveHandPosition(belt + side*.074f, rotation),
                rotation, shoulder.position + side*.25f - root.up*.32f, weight, .98f, true);
            hands.SetOwnedGrip(this, left, weight * (left ? .62f : .86f));
        }

        private void Pour(Vector3 origin)
        {
            float start = Mathf.Max(PourStart, elapsed - Time.deltaTime);
            float seconds = Mathf.Min(elapsed, PourEnd) - start;
            if (seconds > 0f)
            {
                const float flight = .21f;
                Vector3 velocity = (lip - origin) / flight + Vector3.up * (.5f * HomeUrineTrajectory.Gravity * flight);
                stream.EmitStep(origin, velocity.normalized, seconds, 1f, false,
                    velocity.magnitude / HomeUrineEffect.StreamSpeed);
            }
            if (elapsed >= PourEnd) stream.StopEmission();
        }

        private void ReleasePose()
        {
            if (hands) { hands.ReleaseGrip(this,true); hands.ReleaseGrip(this,false); }
            if (visual)
            {
                visual.ReleaseSpeechFace(this);
                visual.SetInteractionHandoffLocked(false);
            }
            if (stream)
            {
                stream.enabled = false;
                Destroy(stream.gameObject);
                stream = null;
            }
        }

        private void ReleaseAction()
        {
            if (act != Act.Door) StopAftermath();
        }

        private void StopAftermath()
        {
            if (act == Act.Idle) return;
            Act previous = act;
            ChangeAct(Act.Idle);
            if (previous == Act.WaitForRelease) return;
            ReleasePose();
            if (controller && controller.OwnsStationaryAction(this)) controller.EndStationaryAction(ReleaseAction);
            if (shop && shop.Player.Motor && previous != Act.Door) shop.Player.Motor.CancelInteractionPoseMove();
            if (shop && shop.CameraFollow) shop.CameraFollow.ClearFixedPose();
            if (Session && Session.Bubbles)
            {
                Session.Bubbles.Dismiss(listener);
                Session.Bubbles.WithdrawSpeaker(listener);
                Session.Bubbles.Dismiss(this);
                Session.Bubbles.WithdrawSpeaker(this);
            }
            dialogue?.ReleaseSpeechFace(this);
            GameCursor.Release(this);
            taunted = shouted = orderedOut = false;
        }
    }
}
