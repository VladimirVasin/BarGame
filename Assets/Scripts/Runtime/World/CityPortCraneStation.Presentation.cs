using System;
using UnityEngine;
using HipKey = BarPromenade.PlayerAnimatedInteractionPelvisPath.Key;

namespace BarPromenade
{
    public sealed partial class CityPortCraneStation
    {
        private PlayerAnimatedInteractionController rig;
        private PlayerInteractor operatorHero;
        private Transform[] boots;
        private Transform spine, neck;
        private Vector3 ladderFoot, firstRung, cabin;
        private float pitch;
        private const int Rungs = 9;
        private const float Mount = .09f, Beat = .064f;
        private const int LastStep = Rungs + 4;
        private bool exitQueued;
        private NpcHandPose fingers;
        private Hand left, right;
        private Camera lens;
        private PlayerCameraFollow follow;
        private IDisposable cameraLease;
        private Pose originalCamera;
        private float originalFov;
        private bool leaving;

        private readonly struct Hand
        {
            private readonly Transform upper, lower, wrist, lever;
            private readonly AnatomicalHandFrame anatomy;
            internal Hand(Player3DAssetRegistry body, NpcHandPose pose, Transform grip, bool left)
            {
                upper = Bone(left ? Player3DAnatomicalPart.LeftUpperArm : Player3DAnatomicalPart.RightUpperArm);
                lower = Bone(left ? Player3DAnatomicalPart.LeftForearm : Player3DAnatomicalPart.RightForearm);
                wrist = Bone(left ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand);
                lever = grip;
                anatomy = pose.GetAnatomicalFrame(left);
                Transform Bone(Player3DAnatomicalPart part) => body.TryGetPart(part, out var binding) ? binding.Bone : null;
            }
            internal bool Ready => upper && lower && wrist && lever;
            internal void Climb(Vector3 side, Vector3 centre, float rail, float weight)
            {
                Pose rung = anatomy.ResolveCylinderPose(centre, -side, Vector3.down);
                Pose post = anatomy.ResolveCylinderPose(centre, Vector3.up, -side);
                Quaternion rotation = Quaternion.Slerp(rung.rotation, post.rotation, rail);
                LimbTwoBoneIk.Solve(upper, lower, wrist, centre - rotation * anatomy.CylinderCentreInHand,
                    rotation, upper.position + side * .31f + Vector3.back * .15f - Vector3.up * .34f,
                    weight, .995f, true);
            }
            internal void Apply(bool isLeft, float weight)
            {
                Vector3 side = isLeft ? Vector3.left : Vector3.right;
                Pose target = anatomy.ResolveCylinderPose(lever.position, lever.up, -side);
                LimbTwoBoneIk.Solve(upper, lower, wrist, target.position, target.rotation,
                    upper.position + side * .29f - Vector3.up * .36f, weight, .99f, true);
            }
        }

        private void BeginControls(PlayerInteractor hero)
        {
            var controller = hero.GetComponent<PlayerAnimatedInteractionController>();
            var body = hero.GetComponentInChildren<Player3DAssetRegistry>();
            lens = Camera.main;
            if (!controller || !controller.IsInitialized || !body || !lens ||
                !lens.TryGetComponent(out follow) || follow.PresentationSuspended ||
                !body.TryGetComponent(out fingers) || !PlayerDialogueActions.TryAttach(body)) return;
            Transform crane = port.CraneBases[1];
            if (!body.TryGetPart(Player3DAnatomicalPart.Neck, out var neckPart)) return;
            neck = neckPart.Bone;
            spine = body.Anchors.Spine;
            if (!neck || !spine) return;
            boots ??= new Transform[6];
            for (int i = 0; i < boots.Length; i++)
            {
                if (!body.TryGetPart((Player3DAnatomicalPart)((int)Player3DAnatomicalPart.LeftThigh + i), out var binding)) return;
                boots[i] = binding.Bone;
            }
            left = new Hand(body, fingers, CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_ControlLeft"), true);
            right = new Hand(body, fingers, CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_ControlRight"), false);
            if (!left.Ready || !right.Ready ||
                !fingers.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical, exclusive: true) ||
                !fingers.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical, exclusive: true))
            {
                ReleaseGrips();
                return;
            }
            Vector3 ground = transform.position;
            var quay = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_Quay").GetComponent<Collider>();
            if (quay.Raycast(new Ray(ground + Vector3.up * .3f, Vector3.down), out RaycastHit hit, .65f))
                ground.y = hit.point.y;
            Quaternion facing = port.transform.rotation;
            var entry = new PlayerAnimatedInteractionPose(ground + facing * PlayerDialogueActions.EntryGroundOffset +
                Vector3.up * PlayerFactory.GroundedRootOffset, facing, ground + facing * PlayerDialogueActions.EntryPelvisFromGround);
            var exit = new PlayerAnimatedInteractionPose(ground + facing * PlayerDialogueActions.ExitGroundOffset +
                Vector3.up * PlayerFactory.GroundedRootOffset, facing, ground + facing * PlayerDialogueActions.ExitPelvisFromGround);
            ladderFoot = ground;
            firstRung = CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_FirstRung").position;
            var lastRung = CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_LastRung").position;
            pitch = (lastRung.y - firstRung.y) / (Rungs - 1);
            cabin = CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_Operator").position;
            var hip = cabin + PlayerDialogueActions.ActionPelvisFromGround;
            var definition = new PlayerAnimatedInteractionDefinition(
                PlayerDialogueActions.EnterClip, PlayerDialogueActions.ListenClip, PlayerDialogueActions.ExitClip,
                enterFrameCount: 18, enterFramesPerSecond: 3f, loopFrameCount: 48,
                loopFramesPerSecond: 24f, exitFrameCount: 18, exitFramesPerSecond: 3f);
            var transit = new PlayerAnimatedInteractionPelvisTransition(lastRung, .73f, .73f, .27f, .27f,
                authoredEnterPath: ClimbPath(entry.HipPosition, hip, false),
                authoredExitPath: ClimbPath(exit.HipPosition, hip, true));
            if (!controller.BeginPositioned(definition, entry, hip, exit, transit,
                CityBenchSitInteraction.ApproachVerticalTolerance))
            {
                ReleaseGrips();
                return;
            }
            operatorHero = hero;
            rig = controller;
            leaving = exitQueued = false;
            hero.SetInteractionFilter(this, candidate => ReferenceEquals(candidate, this));
            controller.InteractionCompleted += RestoreControls;
        }

        private void LateUpdate()
        {
            if (!rig || !rig.IsActive || !lens || GameTimeScaleRuntime.IsPaused) return;
            var phase = rig.Phase;
            if (phase == PlayerAnimatedInteractionPhase.Positioning) return;
            if (cameraLease == null)
            {
                originalCamera = new Pose(lens.transform.position, lens.transform.rotation);
                originalFov = lens.fieldOfView;
                cameraLease = follow.SuspendPresentation();
                GameCursor.Capture(this, CursorLockMode.Locked, false);
            }
            float weight = phase == PlayerAnimatedInteractionPhase.Entering ? rig.PhaseProgress :
                phase == PlayerAnimatedInteractionPhase.Exiting ? 1f - rig.PhaseProgress : 1f;
            float beat = Mathf.Clamp((weight - Mount) / Beat, 0, LastStep);
            float mount = Ease(weight, 0, Mount);
            float climb = mount * (1f - Ease(beat, 9, 12));
            float grip = Ease(weight, .875f, 1f);
            if (climb > 0)
            {
                float twist = Mathf.Cos(beat * Mathf.PI);
                spine.rotation = Quaternion.Euler(11f * climb, 7f * twist * climb, -3f * twist * climb) * spine.rotation;
                float look = phase == PlayerAnimatedInteractionPhase.Exiting ? 13f : -24f;
                neck.rotation = Quaternion.AngleAxis(look * climb, Vector3.right) * neck.rotation;
            }
            float legs = mount * (1f - Ease(beat, 12, LastStep));
            if (legs > 0)
            {
                Plant(0, true, beat, legs);
                Plant(3, false, beat, legs);
            }
            Reach(left, true, beat, mount, grip);
            Reach(right, false, beat, mount, grip);
            TrackClimb(weight, beat);
        }

        // The lower boot carries the pelvis until the other one lands. On
        // descent replay the same support changes in the opposite order.
        private PlayerAnimatedInteractionPelvisPath ClimbPath(Vector3 groundHip, Vector3 hip, bool reverse)
        {
            var keys = new HipKey[LastStep + 3];
            Set(0, 0, groundHip);
            for (int step = 0; step <= Rungs; step++)
            {
                float support = Mathf.Max(0, step - 1) * pitch;
                float shift = step % 2 == 0 ? .045f : -.045f;
                Set(step + 1, Mount + step * Beat, ladderFoot + new Vector3(shift, .79f + support, -.035f));
            }
            Set(11, Mount + 10 * Beat, cabin + new Vector3(.04f, .78f, -1.09f));
            Set(12, Mount + 11 * Beat, cabin + new Vector3(-.04f, .76f, -.68f));
            Set(13, Mount + 12 * Beat, cabin + new Vector3(.04f, .78f, -.29f));
            Set(14, Mount + LastStep * Beat, hip);
            Set(15, 1, hip);
            return new PlayerAnimatedInteractionPelvisPath(keys);

            void Set(int index, float t, Vector3 position)
            {
                keys[reverse ? keys.Length - 1 - index : index] = new HipKey(reverse ? 1 - t : t, position);
            }
        }

        private static float Ease(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        // Odd contacts belong to the left foot and right hand. Each limb
        // stays fixed for the entire beat its partner moves.
        private static int PreviousContact(float beat, bool odd) =>
            2 * Mathf.FloorToInt((beat + (odd ? 1 : 0)) * .5f) - (odd ? 1 : 0);

        private void Reach(Hand hand, bool isLeft, float beat, float mount, float grip)
        {
            float hold = mount * (1 - Ease(beat, isLeft ? 10 : 9, isLeft ? 11.4f : 10.5f));
            float curl = hold;
            if (hold > 0)
            {
                Vector3 side = isLeft ? Vector3.left : Vector3.right;
                int from = PreviousContact(beat, !isLeft);
                float t = Ease(beat - from, 1, 2);
                float release = 4 * t * (1 - t);
                Vector3 start = ContactPoint(from, out float railFrom);
                Vector3 end = ContactPoint(from + 2, out float railTo);
                hand.Climb(side, Vector3.Lerp(start, end, t) + Vector3.back * (.095f * release),
                    Mathf.Lerp(railFrom, railTo, t), hold);
                curl *= 1 - .86f * release;

                Vector3 ContactPoint(int step, out float rail)
                {
                    int rung = step + 5;
                    rail = rung > Rungs ? 1 : 0;
                    if (rail == 0) return firstRung + Vector3.up * ((rung - 1) * pitch) + side * .19f;
                    return firstRung + side * .35f + Vector3.up * Mathf.Min(3.41f, (rung - 1) * pitch);
                }
            }
            if (grip > 0) hand.Apply(isLeft, grip);
            fingers.SetOwnedGrip(this, isLeft, curl + grip);
        }

        private void Plant(int i, bool isLeft, float beat, float weight)
        {
            Transform thigh = boots[i], shin = boots[i + 1], foot = boots[i + 2];
            int from = PreviousContact(beat, isLeft);
            float t = Ease(beat - from, 1, 2);
            float swing = 4 * t * (1 - t);
            float side = isLeft ? -1 : 1;
            Vector3 ankle = Vector3.Lerp(Footing(from), Footing(from + 2), t);
            // Withdraw the toe before passing the intervening rung.
            if (from + 2 <= Rungs) ankle.z -= .135f * swing;
            ankle.y += (from < Rungs ? .065f : .105f) * swing;
            LimbTwoBoneIk.Solve(thigh, shin, foot, ankle,
                Quaternion.AngleAxis(-12 * swing, Vector3.right) * foot.rotation,
                thigh.position + new Vector3(side * .19f, 0, .5f), weight, .998f, true);

            Vector3 Footing(int step)
            {
                if (step <= 0) return ladderFoot + new Vector3(side * .096f, .095f, isLeft ? .022f : -.014f);
                if (step <= Rungs) return firstRung + new Vector3(side * .115f, (step - 1) * pitch + .126f, -.14f);
                float z = step == 10 ? -.80f : step == 11 ? -.43f : isLeft ? .022f : -.014f;
                return cabin + new Vector3(side * .096f, .095f, z);
            }
        }

        private void TrackClimb(float weight, float beat)
        {
            float take = Ease(weight, .77f, 1);
            float blend = Ease(weight, 0, .15f);
            float rise = Mathf.Clamp(beat - .65f, 0, Rungs) * pitch;
            Vector3 focus = ladderFoot + new Vector3(0, .86f + rise, .13f + .75f * Ease(beat, 9, 12));
            Vector3 sideEye = focus + new Vector3(-2.27f, .32f, -1.85f);
            Vector3 eye = sideEye;
            float field = 47f;
            if (take > 0)
            {
                WorkShot(out Vector3 workEye, out Vector3 aim, out float workField);
                // Travel around the shore side of the mast and counterweight.
                float arc = 4f * take * (1f - take);
                eye = Vector3.Lerp(sideEye, workEye, take) + new Vector3(0, 3.5f, -4.5f) * arc;
                focus = Vector3.Lerp(focus, aim, take);
                field = Mathf.Lerp(field, workField, take);
            }
            Quaternion shot = Quaternion.LookRotation(focus - eye, Vector3.up) *
                Quaternion.Euler(0, 0, -1.5f * Mathf.Sin(Mathf.PI * take));
            lens.transform.SetPositionAndRotation(Vector3.Lerp(originalCamera.position, eye, blend),
                Quaternion.Slerp(originalCamera.rotation, shot, blend));
            lens.fieldOfView = Mathf.Lerp(originalFov, field, blend);
        }

        private void WorkShot(out Vector3 eye, out Vector3 aim, out float field)
        {
            // Follow the rendered tackle. The winch simulation can be one update
            // ahead of it. The bearing stays fixed during a vertical movement.
            Vector3 hook = port.VisibleEastContact;
            Vector3 radial = Vector3.ProjectOnPlane(hook - Centre, Vector3.up);
            float ship = Ease(radial.normalized.z, -.84f, .84f);
            Vector3 landing = port.EastDrop - Vector3.up * port.CageLiftHeight;
            Vector3 loop = Unloading ? port.PickupContact(1) : port.EastPark;
            if (!Unloading) loop.y = port.Plan.QuayTopY;
            Vector3 reference = Vector3.Lerp(landing, loop, ship);
            float clearance = Mathf.Max(0, hook.y - reference.y);
            float wide = Ease(clearance, 1f, 7f);

            // Keep both ends of the vertical drop in frame. Bias toward the
            // nearest contact so a small correction moves the hook on screen.
            float bias = .45f * (1 - Ease(FlatDistance(hook, reference), 1, 4));
            aim = Vector3.Lerp(hook, reference, bias);
            aim.y = reference.y + clearance * .56f + .12f;
            // From the east the mast clears the hold. At the trolley look
            // along the quay approach so the awning never covers its deck.
            float tilt = Mathf.Lerp(48f + 9f * ship, 59f, wide);
            Quaternion bearing = Quaternion.Euler(tilt, -57f * ship, 0);
            eye = aim - bearing * Vector3.forward * (4.15f + .82f * clearance);
            field = Mathf.Lerp(42f, 50f, wide);
        }

        // Compare the plumb point and the destination on the SAME plane.
        // A suspended cage meets the cart at its base, not at the lifting eye.
        internal bool TryGetAim(out Vector3 plumb, out Vector3 target, out bool ready)
        {
            plumb = target = default;
            ready = false;
            if (!rig || rig.Phase != PlayerAnimatedInteractionPhase.Looping || !DrivesHook ||
                leaving || recovering || awaitingClear || (attached ? !CartReady : !CanPick)) return false;
            target = GripTarget;
            ready = InReach(target);
            if (attached) target.y -= port.CageLiftHeight;
            plumb = port.VisibleEastContact;
            plumb.y = target.y;
            return true;
        }

        private void OnGUI()
        {
            if (!rig || !lens || Event.current.type != EventType.Repaint ||
                GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused || JournalController.IsAnyOpen ||
                BarMinigameModalLock.IsAnyLocked || SceneTransitionService.IsTransitioning ||
                !TryGetAim(out Vector3 plumb, out Vector3 target, out bool ready)) return;

            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Vector2 cross = Project(plumb);
            Vector2 goal = Project(target);
            Vector2 bottom = Project(port.VisibleEastContact - Vector3.up * (attached ? port.CageLiftHeight : 0));
            int depth = GUI.depth;
            Matrix4x4 matrix = RetroUiTheme.BeginCanvas(canvas);
            try
            {
                GUI.depth = -40;
                Color ink = RetroUiTheme.Ink;
                Color bone = RetroUiTheme.AccentPale;
                Color paint = ready ? new Color32(160, 213, 151, 255) : new Color32(235, 188, 102, 255);
                Rect view = canvas.ViewportRect;
                // Keep an off-screen destination inside the HUD safe area.
                Vector2 mark = new Vector2(Mathf.Clamp(goal.x, view.xMin + 16, view.xMax - 16),
                    Mathf.Clamp(goal.y, view.yMin + 100, view.yMax - 62));
                if ((mark - goal).sqrMagnitude > 1)
                {
                    Vector2 dir = (goal - mark).normalized;
                    for (int i = 0; i < 3; i++) Dot(mark + dir * (i * 5), 4 - i, paint);
                }
                else
                {
                    float size = ready ? 8 : 11;
                    Rect box = new Rect(goal.x - size, goal.y - size, 2 * size, 2 * size);
                    RetroUiTheme.StrokeRect(new Rect(box.x - 1, box.y - 1, box.width + 2, box.height + 2), 3, ink);
                    RetroUiTheme.StrokeRect(box, ready ? 2 : 1, paint);
                }
                float length = (bottom - cross).magnitude;
                for (int i = 1; i <= 7 && i * 9 < length; i++)
                    Dot(Vector2.Lerp(cross, bottom, i * .12f), 2, bone);
                Bar(12, 2);
                Bar(2, 12);

                void Bar(float width, float height)
                {
                    float x = cross.x - width / 2, y = cross.y - height / 2;
                    RetroUiTheme.FillRect(new Rect(x - 1, y - 1, width + 2, height + 2), ink);
                    RetroUiTheme.FillRect(new Rect(x, y, width, height), bone);
                }

                void Dot(Vector2 centre, float size, Color color)
                {
                    Vector2 corner = centre - Vector2.one * (size * .5f);
                    RetroUiTheme.FillRect(new Rect(corner.x - 1, corner.y - 1, size + 2, size + 2), ink);
                    RetroUiTheme.FillRect(new Rect(corner.x, corner.y, size, size), color);
                }
            }
            finally
            {
                RetroUiTheme.EndCanvas(matrix);
                GUI.depth = depth;
            }

            Vector2 Project(Vector3 world)
            {
                Vector3 point = lens.WorldToScreenPoint(world);
                return canvas.ScreenToLogical(new Vector2(point.x, Screen.height - point.y));
            }
        }

        private void LeaveControls()
        {
            if (!rig || leaving) return;
            if (rig.Phase == PlayerAnimatedInteractionPhase.Entering)
            {
                exitQueued = true;
                return;
            }
            leaving = true;
            aligning = gripRequested = false;
            recovering = DrivesHook;
            if (rig.Phase == PlayerAnimatedInteractionPhase.Looping && rig.RequestExit()) return;
            CancelControls();
        }

        private void CancelControls()
        {
            if (rig && rig.IsActive) rig.CancelActiveInteraction();
            RestoreControls();
        }

        private void ReleaseGrips()
        {
            if (!fingers) return;
            fingers.ReleaseGrip(this, true);
            fingers.ReleaseGrip(this, false);
            fingers = null;
        }

        private void RestoreControls()
        {
            if (rig) rig.InteractionCompleted -= RestoreControls;
            rig = null;
            if (operatorHero)
            {
                operatorHero.SetInteractionFilter(this, null);
                Array.Clear(boots, 0, boots.Length);
                spine = neck = null;
            }
            operatorHero = null;
            ReleaseGrips();
            if (cameraLease != null)
            {
                if (lens)
                {
                    lens.transform.SetPositionAndRotation(originalCamera.position, originalCamera.rotation);
                    lens.fieldOfView = originalFov;
                }
                cameraLease.Dispose();
                cameraLease = null;
            }
            GameCursor.Release(this);
            leaving = exitQueued = false;
            aligning = gripRequested = false;
            recovering = DrivesHook;
        }
    }
}
