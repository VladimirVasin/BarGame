using System;
using BarPromenade.Rendering;
using UnityEngine;

namespace BarPromenade
{
    // The normal shoulder and jacket actions bracket a reversible, stationary gesture.
    // Sample after the rig and scarf. Unwind before the next combat/locomotion sample.
    [DefaultExecutionOrder(365)]
    internal sealed class PawnshopPistolChoice : MonoBehaviour
    {
        [Serializable]
        private struct Key
        {
#pragma warning disable CS0649 // Blender's Choice.json
            public Vector3 grip, elbow, forward, up;
#pragma warning restore CS0649
            public Quaternion Rotation => Quaternion.LookRotation(forward, up);
        }

        [Serializable]
        private sealed class Motion { public Key[] keys = null; }

        private const float ChoiceAt = 3.4f, LowerAt = 1.55f, ReturnAt = 2.95f;
        private PlayerRuntime player;
        private Player3DCharacterPresentation visual;
        private PlayerAnimatedInteractionController interaction;
        private CombatActor actor;
        private Camera view;
        private PlayerCameraFollow follow;
        private Action<bool> ended;
        private Action restore;
        private Key[] keys;
        private Transform head, leftEye, rightEye, chest, upper, elbow, hand;
        private Quaternion headBase, chestBase, armBase, elbowBase, handBase;
        private bool posed, armed, exiting, stowing, terminal, focused;
        private float clock, exit, nextBreath, nextBlink, blinkStart, blinkDuration;
        private int blinkIndex;
        private Pose origin;
        private float lens, near, side, dryGain, dryCutoff, nextExhale;
        private IDisposable loan;
        private readonly PistolChoiceStage stage = new PistolChoiceStage();
        private AudioSource closeVoice;
        private IntoxicationHudView hud;
        private bool hudVisible;
        internal float Isolation => Ease(.42f, 2.22f, clock) * (1f - Ease(1.22f, 2.74f, exit));
        internal float Muffle => Ease(.27f, 1.84f, clock) * (1f - Ease(.78f, 2.15f, exit));
        internal bool Active => loan != null;
        internal bool Choosing => Active && clock >= ChoiceAt && !exiting;
        internal bool Exiting => Active && exiting;
        internal float Elapsed => clock;

        internal void Prepare(PlayerRuntime runtime, Player3DCharacterPresentation rig,
            PlayerAnimatedInteractionController controller, CombatActor combat, Camera camera, Action<bool> onEnd)
        {
            enabled = false;
            player = runtime;
            visual = rig;
            interaction = controller;
            actor = combat;
            view = camera;
            ended = onEnd;
            restore = Restore;
            var registry = rig.Registry;
            head = registry.Anchors.Head;
            leftEye = head.Find("face.eye.L");
            rightEye = head.Find("face.eye.R");
            chest = registry.Anchors.Chest;
            upper = Bone(Player3DAnatomicalPart.RightUpperArm);
            elbow = Bone(Player3DAnatomicalPart.RightForearm);
            hand = Bone(Player3DAnatomicalPart.RightHand);
            Transform Bone(Player3DAnatomicalPart part) =>
                registry.TryGetPart(part, out var binding) ? binding.Bone : null;
            var asset = Resources.Load<TextAsset>("CombatPistol/Choice");
            if (asset && visual.PrepareSpeechFace()) keys = JsonUtility.FromJson<Motion>(asset.text)?.keys;
            hud = transform.parent ? transform.parent.GetComponentInChildren<IntoxicationHudView>(true) : null;
            stage.Prepare(camera);
            closeVoice = gameObject.AddComponent<AudioSource>();
            closeVoice.playOnAwake = false;
            closeVoice.spatialBlend = 0f;
            closeVoice.bypassReverbZones = true;
            GameAudioMixer.Route(closeVoice, GameAudioGroup.Master);
        }

        internal bool TryBegin(PlayerCameraFollow camera)
        {
            if (Active || keys == null || keys.Length < 2 || !view || !head || !leftEye || !rightEye || !chest || !stage.Ready ||
                !upper || !elbow || !hand || !actor.PistolMuzzle || camera.PresentationSuspended ||
                visual.HasSpeechFace || player.Motor.ExternalPushActive ||
                player.PresentationVisibility.RenderersHidden || !Player3DHeadVisibility.IsHeadDrawn(visual.Registry) ||
                GameSessionState.IsRidingAVehicle || GameSessionState.BlackoutPending) return false;
            if (!interaction.TryBeginGroundedSequence(camera, restore, continuingClipOwner: actor)) return false;
            follow = camera;
            origin = new Pose(view.transform.position, view.transform.rotation);
            lens = view.fieldOfView;
            near = view.nearClipPlane;
            loan = follow.SuspendPresentation();
            stage.Begin(visual, actor.Weapon);
            if (hud) { hudVisible = hud.Visible; hud.Visible = false; }
            GameAudioMixer.EarGain.TryGetDry(out dryGain);
            GameAudioMixer.EarCutoff.TryGetDry(out dryCutoff);
            clock = exit = 0;
            armed = exiting = stowing = terminal = focused = false;
            blinkIndex = 0;
            nextBreath = .55f;
            nextExhale = 2.12f;
            nextBlink = 2.38f;
            blinkStart = -1f;
            blinkDuration = .34f;
            side = ChooseSide();
            enabled = true;
            return true;
        }

        internal void Advance()
        {
            Unpose();
            if (!actor || !actor.isActiveAndEnabled || actor.IsRagdollActive || actor.IsKnockedDown ||
                !view || !follow || !player.Motor.IsGrounded || SceneTransitionService.IsTransitioning ||
                GameSessionState.BlackoutPending || !GameCursor.ApplicationFocused ||
                !GameSessionState.IsInventoryItemEquipped(InventoryItemId.CombatPistol))
            { Cancel(); return; }
            if (!GameInput.CanRead(GameInputContext.Contextual)) { armed = false; return; }
            if (terminal) { Cancel(); return; }

            float dt = Time.deltaTime;
            float previous = clock;
            clock += dt;
            if (previous < .4f && clock >= .4f)
                PlayClose(RetroSfxId.JacketStep, .043f);
            if (!GameCursor.GameplayMouseInputAllowed) armed = false;
            else if (Choosing)
            {
                // The initiating click and held aim can never pick either option.
                if (!armed) armed = GameInput.ChoiceButtonsReleased;
                else if (GameInput.ChoiceRightPressed)
                {
                    exiting = true;
                    closeVoice.Stop();
                    blinkStart = clock;
                    blinkDuration = .48f;
                }
                // A fresh left click deliberately leaves the choice open.
            }
            if (exiting)
            {
                exit += dt;
                if (exit >= LowerAt && !stowing)
                {
                    stowing = actor.BeginDoorAmbushWeaponStow(this);
                    if (!stowing) { Cancel(); return; }
                }
                if (stowing && !actor.IsDoorAmbushWeaponStowed &&
                    !actor.AdvanceDoorAmbushWeaponStow(this, dt)) { Cancel(); return; }
                terminal = exit >= ReturnAt && actor.IsDoorAmbushWeaponStowed;
                if (exit - dt < .5f && exit >= .5f) PlayClose(RetroSfxId.HomeBedExhale, .12f);
            }
            else
            {
                if (clock >= nextBlink)
                {
                    blinkStart = clock;
                    blinkDuration = .26f + .18f * (.5f + .5f * Mathf.Cos(blinkIndex * 2.4f));
                    nextBlink = clock + 4.7f + Mathf.Sin(++blinkIndex * 1.73f) * 1.52f;
                }
                if (clock >= nextExhale)
                {
                    PlayClose(RetroSfxId.HomeBedExhale, .043f);
                    nextExhale = nextBreath + 1.53f;
                }
                if (clock >= nextBreath)
                {
                    PlayClose(RetroSfxId.HomeBedInhale, .062f);
                    nextBreath = clock + 3.9f + .45f * Mathf.Sin(clock * 2.3f);
                }
            }
            float amount = Muffle;
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.PistolChoice, dryGain - 16f * amount);
            if (dryCutoff > 0)
                GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.PistolChoice,
                    dryCutoff * Mathf.Pow(420f / dryCutoff, amount));
        }

        private void PlayClose(RetroSfxId id, float gain)
        {
            var clip = RetroAudioService.EnsureInstalled().GetClip(id);
            if (clip) closeVoice.PlayOneShot(clip, gain);
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void LateUpdate()
        {
            if (!Active || !view || !actor || !rightEye || !follow) return;
            if (!stowing)
            {
                float reach = Ease(.4f, 2.2f, clock) * (1f - Ease(.24f, 1.07f, exit));
                float breath = Mathf.Sin(clock * 1.63f + .32f * Mathf.Sin(clock * 2.7f));
                float blink = Mathf.Clamp01((clock - blinkStart) / blinkDuration);
                float lids = Ease(0, .36f, blink) * (1f - Ease(.62f, 1, blink));
                var eyes = lids > .72f ? SpeechFaceExpression.Blink :
                    lids > .22f ? SpeechFaceExpression.HalfBlink : SpeechFaceExpression.Rest;
                var lips = exit is > .44f and < 1.26f || (exit == 0f && breath > .8f && reach > .8f)
                    ? SpeechMouthPose.Narrow : SpeechMouthPose.Closed;
                visual.TrySetSpeechFace(this, new SpeechFacePose(lips, eyes));
                visual.ShapeChoiceFace(this, lids, breath, reach);
                if (reach > 0f) PoseArm(reach, breath);
            }
            else visual.ReleaseSpeechFace(this);
            bool visible = !DebugFreeCamera.IsAnyActive;
            if (visible) FrameFace();
            stage.Sample(visible ? Isolation : 0f, clock, exit, FaceCentre, transform.position,
                visible && GameInput.CanRead(GameInputContext.Contextual) ? Ease(ChoiceAt - .42f, ChoiceAt, clock) : 0f);
        }

        private void PoseArm(float reach, float breath)
        {
            headBase = head.localRotation;
            chestBase = chest.localRotation;
            armBase = upper.localRotation;
            elbowBase = elbow.localRotation;
            handBase = hand.localRotation;
            posed = true;
            float weight = Ease(0f, .23f, reach);
            Vector3 axis = transform.right;
            chest.rotation = Quaternion.AngleAxis(weight * (1.8f + .64f * breath), axis) * chest.rotation;
            float bow = 8f - 3f * reach + 6f * Ease(.2f, .7f, exit) + .45f * breath;
            head.rotation = Quaternion.AngleAxis(weight * bow, axis) * head.rotation;

            float sample = reach * (keys.Length - 1);
            int i = Mathf.Min((int)sample, keys.Length - 2);
            Key a = keys[i], b = keys[i + 1];
            float t = sample - i;
            Quaternion facing = transform.rotation;
            Quaternion rotation = facing * Quaternion.Slerp(a.Rotation, b.Rotation, t);
            Vector3 grip = transform.position + facing * Vector3.Lerp(a.grip, b.grip, t);
            Vector3 hint = transform.position + facing * Vector3.Lerp(a.elbow, b.elbow, t);
            float contact = Ease(.74f, 1f, reach);
            rotation = Quaternion.AngleAxis(contact * (.45f * Mathf.Sin(clock * 29f) + .32f * breath), axis) * rotation;
            Transform weapon = actor.Weapon.transform;
            Quaternion delta = rotation * Quaternion.Inverse(weapon.rotation);
            grip = Vector3.Lerp(grip, Temple - delta * (actor.PistolMuzzle.position - weapon.position), contact);
            Vector3 wrist = grip + delta * (hand.position - weapon.position);
            LimbTwoBoneIk.Solve(upper, elbow, hand, wrist, delta * hand.rotation, hint, weight, .999f, true);
        }

        private void Unpose()
        {
            if (!posed) return;
            posed = false;
            if (head) head.localRotation = headBase;
            if (chest) chest.localRotation = chestBase;
            if (upper) upper.localRotation = armBase;
            if (elbow) elbow.localRotation = elbowBase;
            if (hand) hand.localRotation = handBase;
        }

        // The eye bones sit at ±39 mm. Follow the head through the bow,
        // independently of the camera and the actor's current facing.
        private Vector3 Eyes => (rightEye.position + leftEye.position) * .5f;
        internal Vector3 Temple
        {
            get
            {
                Vector3 across = (rightEye.position - leftEye.position).normalized;
                Vector3 forward = visual.Registry.Anchors.Mouth.up;
                Vector3 up = Vector3.Cross(forward, across);
                return rightEye.position + across * .045f + up * .017f - forward * .057f;
            }
        }

        private Vector3 FaceCentre => Eyes - transform.up * .055f + transform.right * .073f;
        private Vector3 CloseOffset(float sign) =>
            (transform.forward * .94f + transform.right * (.34f * sign)) * Mathf.Lerp(.96f, .90f, Ease(2f, 11f, clock));
        private float ChooseSide()
        {
            Vector3 centre = FaceCentre;
            float Clearance(float sign) =>
                Vector3.Distance(centre, follow.ConstrainContextualCamera(centre, centre + CloseOffset(sign)));
            return Clearance(1f) + .08f >= Clearance(-1f) ? 1f : -1f;
        }

        private void FrameFace()
        {
            float close = Ease(.16f, 2.05f, clock) * (1f - Ease(1.13f, ReturnAt, exit));
            Pose wide = exiting ? follow.ResolveReleasePose() : origin;
            Vector3 centre = FaceCentre;
            Vector3 from = wide.position - centre;
            Vector3 end = CloseOffset(side);
            // Nearly opposite rays need an explicit horizontal arc, otherwise
            // a slightly raised shoulder view can swing over the scalp.
            Vector3 up = transform.up;
            Vector3 flat = Vector3.ProjectOnPlane(from, up);
            float yaw = Vector3.SignedAngle(flat, end, up);
            if (Mathf.Abs(yaw) > 165f && Mathf.Sign(yaw) == side) yaw -= side * 360f;
            Vector3 offset = Quaternion.AngleAxis(yaw * close, up) * flat.normalized *
                Mathf.Lerp(flat.magnitude, end.magnitude, close) + up * (Vector3.Dot(from, up) * (1f - close));
            Vector3 position = follow.ConstrainContextualCamera(centre, centre + offset);
            position = Vector3.Lerp(wide.position, position, Ease(0, .2f, close));
            Vector3 direction = centre - position;
            if (direction.sqrMagnitude < .001f) return;
            float roll = side * 2.2f * Mathf.Sin(Mathf.PI * close);
            Quaternion look = Quaternion.LookRotation(direction, transform.up) * Quaternion.Euler(0, 0, roll);
            view.transform.SetPositionAndRotation(position, Quaternion.Slerp(wide.rotation, look, Ease(0, .55f, close)));
            // Preserve the space occupied by the two thoughts inside the 4:3 crop.
            float aspect = GraphicsEffectsSettings.AspectRatio43Enabled ? Mathf.Min(view.aspect, 4f / 3f) : view.aspect;
            float widthFit = Mathf.Clamp(1.7f / Mathf.Max(.01f, aspect), 1f, 1.33f);
            float tangent = Mathf.Max(.291f / direction.magnitude, Mathf.Tan(17.75f * Mathf.Deg2Rad));
            float fov = Mathf.Min(2f * Mathf.Atan(tangent * widthFit) * Mathf.Rad2Deg, 72f);
            view.fieldOfView = Mathf.Lerp(exiting ? follow.FollowFieldOfView : lens, fov, close);
            view.nearClipPlane = Mathf.Lerp(near, .035f, close);
            if (!focused && !exiting && close > .58f)
                focused = CinematicDepthOfField.TryBeginOwned(this, direction.magnitude, 5.6f, 48f);
            if (focused)
            {
                CinematicDepthOfField.SetOwnedFocusDistance(this, direction.magnitude);
                if (exit >= 1.65f) { CinematicDepthOfField.EndOwned(this, false); focused = false; }
            }
        }

        internal void Cancel()
        {
            if (Active && interaction) interaction.EndStationaryAction(restore);
            if (Active) Restore();
        }

        private void Restore()
        {
            if (!Active) return;
            Unpose();
            if (visual) visual.ReleaseSpeechFace(this);
            if (stowing && actor) actor.CancelDoorAmbushWeaponStow(this);
            stage.End();
            if (closeVoice) closeVoice.Stop();
            GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.PistolChoice, null);
            if (hud) hud.Visible = hudVisible;
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.PistolChoice, null);
            if (focused) CinematicDepthOfField.EndOwned(this, true);
            if (view && follow)
            {
                view.nearClipPlane = near;
                if (!DebugFreeCamera.IsAnyActive)
                {
                    Pose released = follow.ResolveReleasePose();
                    view.transform.SetPositionAndRotation(released.position, released.rotation);
                    view.fieldOfView = follow.FollowFieldOfView;
                }
            }
            loan.Dispose();
            loan = null;
            enabled = false;
            ended(stowing && actor && !actor.HasWeaponInHand);
        }

        private void OnDisable() => Cancel();

        private void OnDestroy()
        {
            Cancel();
            stage.Dispose();
            if (closeVoice) Destroy(closeVoice);
        }
    }
}
