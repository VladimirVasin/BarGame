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
        private sealed class Motion { public Key[] keys = null; public Key inspect = default; }

        private const float ChoiceAt = 3.4f, ConfirmSeconds = 3f;
        // Signed seconds keep a single active thought, including while changing one's mind.
        private float held, heightTarget, height, beatPhase, breathPhase;
        internal float HeightOffset => height;
        internal float Choice => held / ConfirmSeconds;
        internal bool Misfire => exiting && held < 0;
        private float StowAt => Misfire ? 8f : 5.1f;
        private float ReturnAt => Misfire ? 10f : 6.5f;
        private float LookAt => Misfire ? 4.3f : 2.8f;
        private float LookAway => Misfire ? 5.6f : 4.3f;
        private float Inspect => Ease(LookAt - .65f, LookAt + .15f, exit) * (1 - Ease(LookAway, LookAway + .65f, exit));
        private float Tension => Mathf.Abs(Choice) * (1 - Ease(Misfire ? 2.5f : .55f, StowAt, exit));
        internal float PulseBpm => 78 + (held < 0 ? 60 : 38) * Tension;
        private float PushIn => Ease(0f, 1f, Mathf.Abs(Choice)) * (1 - Ease(Misfire ? 2.15f : .65f, LookAt, exit));
        private PlayerRuntime player;
        private Player3DCharacterPresentation visual;
        private PlayerAnimatedInteractionController interaction;
        private CombatActor actor;
        private Camera view;
        private PlayerCameraFollow follow;
        private Action<bool> ended;
        private Action restore;
        private Key[] keys;
        private Key inspect;
        private Transform head, leftEye, rightEye, chest, upper, elbow, hand;
        private Quaternion headBase, chestBase, armBase, elbowBase, handBase;
        private Transform leftUpper, leftElbow, leftHand;
        private Quaternion leftUpperBase, leftElbowBase, leftHandBase;
        private AnatomicalHandFrame palm;
        private bool posed, armed, exiting, stowing, terminal, focused;
        private float clock, exit, nextBreath, nextBlink, blinkStart, blinkDuration;
        private int blinkIndex;
        private Pose origin;
        private float lens, near, side, dryGain, dryCutoff, nextExhale;
        private IDisposable loan;
        private readonly PistolChoiceStage stage = new PistolChoiceStage();
        private AudioSource closeVoice, pulse;
        private IntoxicationHudView hud;
        private bool hudVisible;
        internal float Isolation => !Active ? 0f : Ease(.42f, 2.22f, clock) * (1f - Ease(StowAt - .55f, ReturnAt - .2f, exit));
        internal float Muffle => !Active ? 0f : Ease(.27f, 1.84f, clock) * (1f - Ease(StowAt - 1.1f, ReturnAt - .76f, exit));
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
            leftUpper = Bone(Player3DAnatomicalPart.LeftUpperArm);
            leftElbow = Bone(Player3DAnatomicalPart.LeftForearm);
            leftHand = Bone(Player3DAnatomicalPart.LeftHand);
            if (registry.TryGetComponent<NpcHandPose>(out var hands)) palm = hands.GetAnatomicalFrame(true);
            Transform Bone(Player3DAnatomicalPart part) =>
                registry.TryGetPart(part, out var binding) ? binding.Bone : null;
            var asset = Resources.Load<TextAsset>("CombatPistol/Choice");
            if (asset && visual.PrepareSpeechFace() && JsonUtility.FromJson<Motion>(asset.text) is Motion motion)
            {
                keys = motion.keys;
                inspect = motion.inspect;
            }
            hud = transform.parent ? transform.parent.GetComponentInChildren<IntoxicationHudView>(true) : null;
            stage.Prepare(camera);
            closeVoice = CreateVoice();
            pulse = CreateVoice();
        }

        private AudioSource CreateVoice()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.bypassReverbZones = true;
            GameAudioMixer.Route(source, GameAudioGroup.Master);
            return source;
        }

        internal bool TryBegin(PlayerCameraFollow camera)
        {
            if (Active || keys == null || keys.Length < 2 || !view || !head || !leftEye || !rightEye || !chest || !stage.Ready ||
                !leftUpper || !leftElbow || !leftHand || palm.PalmNormalInHand == Vector3.zero ||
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
            clock = exit = held = height = heightTarget = beatPhase = breathPhase = 0;
            pulse.clip = RetroAudioService.EnsureInstalled().GetClip(RetroSfxId.HangoverHeartbeat);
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
            if (!GameInput.CanRead(GameInputContext.Contextual))
            {
                armed = false;
                return;
            }
            if (terminal) { Cancel(); return; }

            float dt = Time.deltaTime;
            float previous = clock;
            clock += dt;
            if (previous < .4f && clock >= .4f)
                PlayClose(RetroSfxId.JacketStep, .043f);
            if (Choosing) ReadChoice(dt);
            if (exiting)
            {
                float before = exit;
                exit += dt;
                if (Misfire && before < 2.28f && exit >= 2.28f) PlayClose(RetroSfxId.HomeBedInhale, .21f);
                float sigh = Misfire ? 3.42f : .72f;
                if (before < sigh && exit >= sigh) PlayClose(RetroSfxId.HomeBedExhale, .17f);
                if (Misfire && before < 7f && exit >= 7f) PlayClose(RetroSfxId.HomeBedExhale, .12f);
                if (exit >= StowAt && !stowing)
                {
                    stowing = actor.BeginDoorAmbushWeaponStow(this);
                    if (!stowing) { Cancel(); return; }
                    PlayClose(RetroSfxId.JacketStep, .065f);
                }
                if (stowing && !actor.IsDoorAmbushWeaponStowed &&
                    !actor.AdvanceDoorAmbushWeaponStow(this, Mathf.Min(dt, exit - StowAt))) { Cancel(); return; }
                terminal = exit >= ReturnAt && actor.IsDoorAmbushWeaponStowed;
            }
            else
            {
                // Advance a continuous breath clock so reversing the fill cannot replay an inhale.
                breathPhase += dt * (1f + (held < 0 ? .88f : .22f) * Tension);
                if (clock >= nextBlink)
                {
                    blinkStart = clock;
                    blinkDuration = .26f + .18f * (.5f + .5f * Mathf.Cos(blinkIndex * 2.4f));
                    nextBlink = clock + 4.7f + Mathf.Sin(++blinkIndex * 1.73f) * 1.52f;
                }
                if (breathPhase >= nextExhale)
                {
                    PlayClose(RetroSfxId.HomeBedExhale, .043f);
                    nextExhale = nextBreath + 1.53f;
                }
                if (breathPhase >= nextBreath)
                {
                    PlayClose(RetroSfxId.HomeBedInhale, .062f + .055f * Tension);
                    nextBreath = breathPhase + 3.9f + .45f * Mathf.Sin(clock * 2.3f);
                }
            }
            // Keep pulse phase across releases and branch changes, including the dry click.
            beatPhase += dt * (PulseBpm / 60f);
            if (beatPhase >= 1f)
            {
                beatPhase -= Mathf.Floor(beatPhase);
                if (pulse.clip && Isolation > 0f)
                {
                    pulse.volume = Isolation * (.24f + .27f * Tension);
                    pulse.Play();
                }
            }
            float amount = Muffle * (1f + .21f * Tension);
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.PistolChoice, dryGain - 16f * amount);
            if (dryCutoff > 0)
                GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.PistolChoice,
                    dryCutoff * Mathf.Pow(420f / dryCutoff, amount));
        }

        private void ReadChoice(float dt)
        {
            bool left = GameInput.ChoiceLeftHeld, right = GameInput.ChoiceRightHeld;
            if (!GameCursor.GameplayMouseInputAllowed) armed = false;
            else
            {
                if (!left && !right) armed = true;
                float dy = GameInput.ReadContextualMouseDelta().y;
                heightTarget = Mathf.Clamp(heightTarget + dy * .00012f, -.012f, .012f);
            }
            height = Mathf.Lerp(height, heightTarget, 1f - Mathf.Exp(-dt * 12f));
            int direction = !armed || left == right ? 0 : left ? -1 : 1;
            if (direction == 0 || held * direction < 0f)
            {
                held = Mathf.MoveTowards(held, 0f, dt * .5f);
                return;
            }
            held = Mathf.MoveTowards(held, direction * ConfirmSeconds, dt);
            if (Mathf.Abs(held) < ConfirmSeconds - .00001f) return;
            held = direction * ConfirmSeconds;
            exiting = true;
            closeVoice.Stop();
            if (Misfire) PlayClose(RetroSfxId.PistolEmpty, .65f);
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
                float enter = Ease(.4f, 2.2f, clock);
                float lower = Ease(LookAt - 1f, LookAt, exit);
                float drop = Ease(LookAway, LookAway + .77f, exit);
                float reach = enter * (1 - .4f * lower) * (1 - drop);
                float breath = Mathf.Sin(breathPhase * 1.63f + .32f * Mathf.Sin(breathPhase * 2.7f));
                if (Misfire)
                    breath = Mathf.Lerp(breath, 0f, Ease(0, .15f, exit)) +
                        Window(2.28f, 2.63f, 3.4f, 4.2f) - Window(7f, 7.42f, 7.6f, 8f);
                else if (exiting)
                    breath = Mathf.Lerp(breath, 1f - 2f * Ease(.72f, 1.8f, exit), Ease(0, .67f, exit));
                float fear = held < 0 ? Tension : 0;
                float flinch = Misfire ? Window(0, .085f, .1f, .36f) : 0;
                float wipe = Misfire ? Window(5.76f, 6.42f, 7.02f, 7.82f) : 0;
                PoseFace(reach, breath, fear, wipe);
                if (enter > 0f) PoseBody(enter, reach, breath, fear, flinch, wipe);
            }
            else visual.ReleaseSpeechFace(this);
            bool visible = !DebugFreeCamera.IsAnyActive;
            if (visible) FrameFace();
            stage.Sample(visible ? Isolation : 0f, clock, exit, FaceCentre, transform.position,
                visible && GameInput.CanRead(GameInputContext.Contextual) ? Ease(ChoiceAt - .42f, ChoiceAt, clock) : 0f,
                Choice);
        }

        private float Window(float start, float peak, float release, float end) =>
            Ease(start, peak, exit) * (1 - Ease(release, end, exit));

        private void PoseFace(float reach, float breath, float fear, float wipe)
        {
            float blink = Mathf.Clamp01((clock - blinkStart) / blinkDuration);
            float lids = Ease(0, .36f, blink) * (1f - Ease(.62f, 1, blink));
            float shut = held < 0 ? Ease(.69f, .94f, -Choice) : Ease(.52f, .91f, Choice);
            lids = Mathf.Max(lids, shut * (1 - Ease(1.48f, Misfire ? 1.8f : 2.54f, exit)));
            if (Misfire)
            {
                float flutter = Window(1.83f, 1.91f, 1.94f, 2.01f) + Window(2.06f, 2.12f, 2.16f, 2.25f);
                lids = Mathf.Max(lids, Mathf.Max(flutter, wipe));
            }
            float alarm = Ease(.05f, .66f, fear) * (1 - Ease(3.1f, 4.6f, exit));
            float tremor = fear * Mathf.Sin(clock * 26f + .47f * Mathf.Sin(clock * 11f));
            var eyes = lids > .72f ? SpeechFaceExpression.Blink :
                lids > .22f ? SpeechFaceExpression.HalfBlink :
                alarm > .54f ? SpeechFaceExpression.Emphasis : SpeechFaceExpression.Rest;
            bool sigh = Misfire ? exit is > 3.2f and < 4.3f or > 7f and < 7.75f : exit is > .7f and < 1.82f;
            var lips = Misfire && exit is > 2.28f and < 3.2f ? SpeechMouthPose.Open :
                fear > .81f && exit < 1.6f ? SpeechMouthPose.Teeth :
                sigh || (alarm > .43f && lids < .65f) || (breath > .8f && reach > .8f && Tension < .48f)
                    ? SpeechMouthPose.Narrow : SpeechMouthPose.Closed;
            visual.TrySetSpeechFace(this, new SpeechFacePose(lips, eyes));
            visual.ShapeChoiceFace(this, lids, breath, reach, Tension, alarm, tremor);
        }

        private void PoseBody(float enter, float reach, float breath, float fear, float flinch, float wipe)
        {
            headBase = head.localRotation;
            chestBase = chest.localRotation;
            armBase = upper.localRotation;
            elbowBase = elbow.localRotation;
            handBase = hand.localRotation;
            leftUpperBase = leftUpper.localRotation;
            leftElbowBase = leftElbow.localRotation;
            leftHandBase = leftHand.localRotation;
            posed = true;
            float body = Ease(0, .23f, enter) * (1 - Ease(StowAt - .66f, StowAt, exit));
            Vector3 axis = transform.right;
            float sag = Ease(Misfire ? 3.18f : .74f, LookAt, exit);
            float lean = 1.8f + .94f * breath + 3f * fear + 5f * flinch + (Misfire ? 7f : 3.6f) * sag;
            chest.rotation = Quaternion.AngleAxis(body * lean, axis) *
                Quaternion.AngleAxis(body * (1.2f * Mathf.Sin(clock * 1.14f) - 3f * wipe), transform.forward) * chest.rotation;
            float shake = Mathf.Sin((exit - LookAway) * 10f) * Window(LookAway, LookAway + .17f, LookAway + .42f, LookAway + .73f);
            // The shoulder pose already turns and bows the head. Frame a world-space
            // sightline instead of adding the portrait pitch to that inherited pose.
            float yaw = side * 4f - 4f * shake - 5f * flinch + 1.6f * Mathf.Sin(clock * 2.3f);
            float bow = 10f - 4f * reach + .65f * breath + 6f * Tension + 6f * flinch +
                11f * wipe - (Misfire ? 10f * Window(1.54f, 2.3f, 2.95f, 3.6f) : 0f);
            Vector3 gaze = transform.rotation * Quaternion.Euler(bow, yaw, 0) * Vector3.forward;
            Vector3 lookTarget = transform.TransformPoint(inspect.grip + inspect.forward * .085f);
            gaze = Vector3.Slerp(gaze, (lookTarget - Eyes).normalized, Inspect);
            Vector3 forward = visual.TryGetSightline(out var sight) ? sight.direction : visual.Registry.Anchors.Mouth.up;
            Quaternion correction = Quaternion.FromToRotation(forward, gaze);
            head.rotation = Quaternion.Slerp(Quaternion.identity, correction, body) * head.rotation;
            leftUpper.rotation = Quaternion.AngleAxis(body * (-6f * Tension - 9f * flinch), axis) * leftUpper.rotation;
            if (wipe > 0) WipeFace(wipe);
            if (reach > 0) PoseArm(reach, breath, fear);
        }

        private void WipeFace(float weight)
        {
            Vector3 across = (rightEye.position - leftEye.position).normalized;
            Vector3 front = visual.Registry.Anchors.Mouth.up;
            Vector3 up = Vector3.Cross(front, across);
            float slide = Ease(6.41f, 7.37f, exit);
            Vector3 centre = Eyes - across * (.025f + .047f * slide) - up * (.022f + .07f * slide)
                + front * (.055f + .13f * (1 - weight));
            Quaternion rotation = palm.ResolveHandRotation(-front, up + across * .49f);
            LimbTwoBoneIk.Solve(leftUpper, leftElbow, leftHand, palm.ResolveHandPosition(centre, rotation),
                rotation, leftUpper.position + transform.forward * .29f - transform.right * .14f - transform.up * .3f,
                weight, .999f, true);
        }

        private void PoseArm(float reach, float breath, float fear)
        {
            float weight = Ease(0f, .23f, reach);
            float sample = reach * (keys.Length - 1);
            int i = Mathf.Min((int)sample, keys.Length - 2);
            Key a = keys[i], b = keys[i + 1];
            float t = sample - i;
            Quaternion facing = transform.rotation;
            Quaternion rotation = facing * Quaternion.Slerp(a.Rotation, b.Rotation, t);
            Vector3 grip = transform.position + facing * Vector3.Lerp(a.grip, b.grip, t);
            Vector3 hint = transform.position + facing * Vector3.Lerp(a.elbow, b.elbow, t);
            float contact = Ease(.74f, 1f, reach);
            float look = Inspect;
            rotation = Quaternion.Slerp(rotation, facing * inspect.Rotation, look);
            grip = Vector3.Lerp(grip, transform.position + facing * inspect.grip, look);
            hint = Vector3.Lerp(hint, transform.position + facing * inspect.elbow, look);
            float tremor = (.45f + .94f * fear) * Mathf.Sin(clock * 29f) + .32f * breath;
            rotation = Quaternion.AngleAxis(contact * tremor, transform.right) * rotation;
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
            if (leftUpper) leftUpper.localRotation = leftUpperBase;
            if (leftElbow) leftElbow.localRotation = leftElbowBase;
            if (leftHand) leftHand.localRotation = leftHandBase;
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
                return rightEye.position + across * .045f + up * (.017f + height) - forward * .057f;
            }
        }

        private Vector3 FaceCentre => Eyes - transform.up * (.055f - .033f * PushIn + .113f * Inspect)
            + transform.right * (.073f - .047f * PushIn + .026f * Inspect);

        private Vector3 CloseOffset(float sign)
        {
            float distance = .96f - .06f * Ease(2f, ChoiceAt, clock) - .106f * PushIn + .26f * Inspect;
            return (transform.forward * .94f + transform.right * ((.34f - .17f * PushIn) * sign)) * distance;
        }

        private float ChooseSide()
        {
            Vector3 centre = FaceCentre;
            float Clearance(float sign) =>
                Vector3.Distance(centre, follow.ConstrainContextualCamera(centre, centre + CloseOffset(sign)));
            return Clearance(1f) + .08f >= Clearance(-1f) ? 1f : -1f;
        }

        private void FrameFace()
        {
            float close = Ease(.16f, 2.05f, clock) * (1f - Ease(StowAt - .38f, ReturnAt, exit));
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
            float roll = side * (2.2f * Mathf.Sin(Mathf.PI * close) + PushIn * (held < 0 ? -1.8f : 1.1f));
            Quaternion look = Quaternion.LookRotation(direction, transform.up) * Quaternion.Euler(0, 0, roll);
            view.transform.SetPositionAndRotation(position, Quaternion.Slerp(wide.rotation, look, Ease(0, .55f, close)));
            // Preserve the space occupied by the two thoughts inside the 4:3 crop.
            float aspect = GraphicsEffectsSettings.AspectRatio43Enabled ? Mathf.Min(view.aspect, 4f / 3f) : view.aspect;
            float widthFit = Mathf.Clamp(1.7f / Mathf.Max(.01f, aspect), 1f, 1.33f);
            float halfHeight = .291f - .098f * PushIn + .119f * Inspect;
            float tangent = Mathf.Max(halfHeight / direction.magnitude, Mathf.Tan((17.75f - 4.3f * PushIn) * Mathf.Deg2Rad));
            float fov = Mathf.Min(2f * Mathf.Atan(tangent * widthFit) * Mathf.Rad2Deg, 72f);
            view.fieldOfView = Mathf.Lerp(exiting ? follow.FollowFieldOfView : lens, fov, close);
            view.nearClipPlane = Mathf.Lerp(near, .035f, close);
            if (!focused && !exiting && close > .58f)
                focused = CinematicDepthOfField.TryBeginOwned(this, direction.magnitude, 5.6f, 48f);
            if (focused)
            {
                float eyesDepth = Vector3.Dot(Eyes - position, view.transform.forward);
                CinematicDepthOfField.SetOwnedFocusDistance(this, Mathf.Lerp(direction.magnitude, eyesDepth, PushIn));
                CinematicDepthOfField.SetOwnedFocalLength(this, 48f + 13f * PushIn - 11f * Inspect);
                if (exit >= StowAt) { CinematicDepthOfField.EndOwned(this, false); focused = false; }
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
            if (pulse) pulse.Stop();
            held = 0;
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
            if (pulse) Destroy(pulse);
        }
    }
}
