using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CombatActor
    {
        public IFirearmState Firearm { get; private set; }
        public PistolState Pistol => Firearm as PistolState;
        public ShotgunState Shotgun => Firearm as ShotgunState;
        public Transform PistolMuzzle { get; private set; }
        internal Transform FirearmAimingMuzzle => IsShotgun && Shotgun != null && Shotgun.NextBarrel >= 0
            ? ShotgunMuzzle(Shotgun.NextBarrel) : PistolMuzzle;
        internal bool CarryingInLeft { get; set; }
        private bool CanSupportPistol => !CarryingInLeft && BodyDamage.CanUseLeftHand;
        internal float PistolSupportError => CanSupportPistol && IsFirearm && pistolSupport != null
            ? Vector3.Distance(handPose.CylinderCentre(true), pistolSupport.position) : 0f;
        private AnimationClip pistolRest, pistolRaise, pistolAim, pistolFire, pistolReload, pistolLower;
        private bool pistolShotRequested;
        private int pistolShotRequest;
        // Visual travel reverses from its current position. The rules keep their
        // separate raise clock, so a short release never grants an early shot.
        private float pistolVisualAimProgress;
        internal float PistolVisualAimProgress => pistolVisualAimProgress;
        private float pistolLeftClosure;
        private float pistolBlendClosure;
        private Transform pistolFlash, pistolSupport;
        private Transform[] pistolArmBones;
        private Quaternion[] pistolArmRotations;
        private bool pistolAimApplied;
        private Vector3 pistolFreeAimPoint;
        private bool pistolAimReachable;
        private readonly CombatFirearmAimMotion firearmAimMotion = new CombatFirearmAimMotion();
        internal const float MaximumPistolAimErrorDegrees = 5f;
        private const float FirearmWalkGripStabilization = .85f;
        internal bool IsFreePistolAiming => !CombatFocused && (Firearm?.AimRequested ?? false);
        internal Vector3 PistolAimIntentPoint => CombatFocused && contactTarget != null
            ? contactTarget.Ragdoll.PhysicsController.ChestBody.position : pistolFreeAimPoint;
        internal float FirearmShotReaction => bodyMotion?.FirearmShotReaction ?? 0f;
        internal Vector2 FirearmAimRecoveryDegrees => firearmAimMotion.RecoveryOffset;
        internal float FirearmAimMovementAmount => firearmAimMotion.MovementAmount;
        internal Vector2 FirearmAimOffsetDegrees => hero != null && IsFirearm && !weaponDropped &&
            Firearm != null && !Firearm.ReloadPending && !State.IsDefeated
            ? (firearmAimMotion.Offset(IsShotgun) + Vector2.up *
                (-(bodyMotion?.BreathAmount ?? 0f) * (IsShotgun ? .12f : .18f))) *
                Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress) : Vector2.zero;
        internal Vector3 PistolAimPoint
        {
            get
            {
                Vector3 target = PistolAimIntentPoint;
                Vector2 offset = FirearmAimOffsetDegrees;
                if (offset == Vector2.zero || !FinitePistolVector(target)) return target;
                Vector3 origin = transform.position + transform.up * 1.4f;
                Vector3 direction = target - origin;
                Vector3 right = Vector3.Cross(transform.up, direction).normalized;
                if (right.sqrMagnitude < .0001f) right = transform.right;
                return origin + Quaternion.AngleAxis(offset.x, transform.up) *
                    (Quaternion.AngleAxis(-offset.y, right) * direction);
            }
        }
        internal float PistolAimErrorDegrees => PistolMuzzle != null && FinitePistolVector(PistolAimPoint)
            ? Vector3.Angle(PistolMuzzle.forward, PistolAimPoint - PistolMuzzle.position) : 180f;
        internal bool PistolAimAligned => pistolAimReachable && PistolAimErrorDegrees <= MaximumPistolAimErrorDegrees;

        internal string PistolPoseDiagnostics =>
            $"visual={pistolVisualAimProgress:F3},applied={pistolAimApplied},reachable={pistolAimReachable}," +
            $"grounded={IsBodyGrounded},ragdoll={IsRagdollActive},dropped={weaponDropped}," +
            $"arms={pistolArmBones?.Length ?? 0}/" +
            $"{(pistolArmBones != null && System.Array.TrueForAll(pistolArmBones, bone => bone != null))}," +
            $"supportError={PistolSupportError:F4}," + hero?.FirearmPresentationDiagnostics(this);

        private void InitializePistol()
        {
            Firearm = IsShotgun ? new ShotgunState() : new PistolState();
            AnimationClip Load(string action) => IsShotgun ? CombatShotgunAssetProvider.LoadClip("Shotgun" + action) :
                CombatPistolAssetProvider.LoadClip("Pistol" + action);
            pistolRest = Load("Rest"); pistolRaise = Load("Raise"); pistolAim = Load("Aim");
            pistolFire = Load("Fire"); pistolReload = Load("Reload"); pistolLower = Load("Lower");
            foreach (AnimationClip clip in new[] { pistolRest, pistolRaise, pistolAim, pistolFire, pistolReload, pistolLower })
                hero.Registry.RegisterRuntimeAnimation(new Player3DAnimationBinding(clip.name, "Combat", clip, clip.length, clip.isLooping));
            PistolMuzzle = CombatPistolAssetProvider.FindAnchor(Weapon, "Muzzle");
            pistolSupport = CombatPistolAssetProvider.FindAnchor(Weapon, "SupportGrip");
            foreach (Transform part in Weapon.GetComponentsInChildren<Transform>(true))
                if (part.name == "MuzzleFlash") { pistolFlash = part; pistolFlash.gameObject.SetActive(false); break; }
            pistolArmBones = new Transform[6];
            pistolArmRotations = new Quaternion[6];
            string[] names = { "upper_arm.R", "forearm.R", "hand.R", "upper_arm.L", "forearm.L", "hand.L" };
            for (int i = 0; i < names.Length; i++)
                pistolArmBones[i] = CityPedestrianHandProps.FindSocket(DamageRigRoot, names[i]);
            if (IsShotgun) InitializeShotgunMechanics();
            else InitializePistolMechanics();
        }

        // A committed step keeps the upper-body aim; firing/reloading still wait for Ready.
        internal bool PistolAimBodyAvailable => !RoomAttackSuppressed && IsFirearm && Firearm != null && BodyDamage.CanUseRightHand &&
            (!IsShotgun || BodyDamage.CanUseLeftHand) && !weaponDropped && !State.IsDefeated && (!roundEnded || hero != null) &&
            (CanUseDoorAmbushFirearm || CanUseGroundedFirearm || CanAttemptBodyAction && IsAvailable &&
                (State.Phase is MeleePhase.Ready or MeleePhase.Step) && !(footwork?.RecoveryEpisodeActive ?? false));

        internal bool PistolBodyAvailable => PistolAimBodyAvailable && (CanUseDoorAmbushFirearm || CanUseGroundedFirearm || State.Phase == MeleePhase.Ready);

        public void SetPistolAim(bool held, Vector3? worldAimPoint = null)
        {
            if (Firearm == null) return;
            if (!CombatFocused && (held || worldAimPoint.HasValue))
                pistolFreeAimPoint = worldAimPoint ?? (transform.position + Vector3.up * 1.4f + transform.forward * 40f);
            bool requested = held && !HasWeaponSwitchRequest && PistolAimBodyAvailable && GameInput.CanRead(GameInputContext.Gameplay);
            Firearm.SetAim(requested);
            if (!requested && !GameTimeScaleRuntime.IsPaused && !PauseMenuController.IsAnyPaused)
                firearmAimMotion.ResetAim();
        }

        /// <summary>Queue one trigger edge for a single attempt on the next live step; true does not promise a shot.</summary>
        public bool RequestPistolShot()
        {
            int request = BeginPistolShotRequest();
            if (HasWeaponSwitchRequest) return RejectPistolShot(request, "weapon_switching", "input");
            if (!IsFirearm || Firearm == null) return RejectPistolShot(request, "no_pistol", "input");
            if (!BodyDamage.CanUseRightHand || IsShotgun && !BodyDamage.CanUseLeftHand)
                return RejectPistolShot(request, "grip_unavailable", "input");
            if (!GameInput.CanRead(GameInputContext.Gameplay)) return RejectPistolShot(request, "input_gate", "input");
            if (pistolShotRequested) return RejectPistolShot(request, "already_requested", "input");
            // This is an input edge, not a promise to fire. The first live step
            // decides readiness after advancing its timers and completed pose.
            pistolShotRequested = true;
            pistolShotRequest = request;
            return true;
        }

        private int BeginPistolShotRequest()
        {
            int request = ++JournalRequestId;
            JournalEvent(IsShotgun ? "shotgun_shot_requested" : "pistol_shot_requested", request: request,
                f0: GameLog.Field("rounds", Firearm?.Rounds ?? 0),
                f1: GameLog.Field("aim_requested", Firearm?.AimRequested ?? false));
            return request;
        }

        internal bool RejectPistolInput(string reason) => RejectPistolShot(BeginPistolShotRequest(), reason, "input");

        private bool RejectPistolShot(int request, string reason, string stage)
        {
            JournalEvent(IsShotgun ? "shotgun_shot_rejected" : "pistol_shot_rejected", request: request,
                f0: GameLog.Field("reason", reason), f1: GameLog.Field("stage", stage),
                f2: GameLog.Field("rounds", Firearm?.Rounds ?? 0),
                f3: GameLog.Field("cooldown_seconds", Firearm?.CooldownRemaining ?? 0f),
                f4: GameLog.Field("aim_progress", Firearm?.AimProgress ?? 0f),
                f5: GameLog.Field("aim_error_degrees", PistolAimErrorDegrees),
                f6: GameLog.Field("phase", (int)State.Phase), f7: GameLog.Field("body_available", PistolBodyAvailable));
            return false;
        }

        internal void CancelPendingPistolShot(string reason)
        {
            if (!pistolShotRequested) return;
            pistolShotRequested = false;
            RejectPistolShot(pistolShotRequest, reason, "cancel");
        }

        private string PistolBodyRejection => !IsFirearm || Firearm == null ? "no_pistol" :
            !BodyDamage.CanUseRightHand || IsShotgun && !BodyDamage.CanUseLeftHand ? "grip_unavailable" :
            weaponDropped ? "weapon_dropped" : State.IsDefeated ? "defeated" :
            IsKnockedDown || State.IsKnockedDown || IsRagdollActive ? "knocked_down" :
            !CanAttemptBodyAction || !IsAvailable ? "body_unavailable" :
            State.Phase != MeleePhase.Ready ? "phase" : "balance_recovery";

        public bool TryReloadPistol()
        {
            bool resuming = Firearm?.ReloadPending ?? false;
            int request = JournalCommand("reload");
            string reason = Firearm == null ? "no_firearm" :
                !BodyDamage.CanUseLeftHand || !BodyDamage.CanUseRightHand ? "hands_unavailable" :
                IsBodyGrounded ? "body_grounded" : !PistolBodyAvailable ? PistolBodyRejection :
                !GameInput.CanRead(GameInputContext.Gameplay) ? "input_gate" :
                Firearm.IsReloading ? "already_reloading" :
                !resuming && Firearm.Rounds == Firearm.Settings.MagazineCapacity ? "full" :
                !resuming && Firearm.ReserveRounds == 0 && !(Pistol?.UnlimitedReserve ?? false) ? "no_reserve" : null;
            if (reason != null || !Firearm.TryReload())
            {
                JournalReload("reload_rejected", request, reason ?? "state_refused", resuming);
                return false;
            }
            pistolReloadSettleRemaining = resuming ? PoseBlendSeconds : 0f;
            if (!IsShotgun) BeginPistolReloadAudio(resuming);
            CancelPendingPistolShot("reload_started");
            JournalReload(IsShotgun ? "shotgun_reload_started" : "pistol_reload_started", request, "accepted", resuming);
            Present();
            return true;
        }

        internal bool CommitPistolShot(CombatProjectilePool projectiles)
        {
            if (!pistolShotRequested) return false;
            pistolShotRequested = false;
            int request = pistolShotRequest;
            if (!GameInput.CanRead(GameInputContext.Gameplay)) return RejectPistolShot(request, "input_gate", "commit");
            if (!PistolBodyAvailable) return RejectPistolShot(request, PistolBodyRejection, "commit");
            if (Firearm.IsReloading) return RejectPistolShot(request, "reloading", "commit");
            if (Firearm.ReloadPending) return RejectPistolShot(request,
                Firearm.MagazineAttached ? "reload_incomplete" : "magazine_missing", "commit");
            if (!Firearm.AimRequested) return RejectPistolShot(request, "not_aiming", "commit");
            if (!Firearm.IsAiming) return RejectPistolShot(request, "raising", "commit");
            if (Firearm.Rounds == 0)
            {
                if (IsPistol)
                {
                    Pistol.TryLockEmptySlide();
                    PoseTrigger(1, 1);
                }
                RetroAudio.PlayAt(RetroSfxId.PistolEmpty, PistolMuzzle.position, .65f);
                return RejectPistolShot(request, "empty", "commit");
            }
            if (!Firearm.CanFire) return RejectPistolShot(request, "cooldown", "commit");
            BindGroundedFirearm();
            Vector3 target = PistolAimPoint, muzzle = PistolMuzzle.position;
            JournalEvent(IsShotgun ? "shotgun_shot_pose" : "pistol_shot_pose", request: request,
                f0: GameLog.Field("x", muzzle.x), f1: GameLog.Field("y", muzzle.y), f2: GameLog.Field("z", muzzle.z),
                f3: GameLog.Field("target_x", target.x), f4: GameLog.Field("target_y", target.y), f5: GameLog.Field("target_z", target.z),
                f6: GameLog.Field("aim_error_degrees", PistolAimErrorDegrees), f7: GameLog.Field("reachable", pistolAimReachable));
            if (!pistolAimReachable) return RejectPistolShot(request, "aim_unreachable", "commit");
            // Suspended arms fire along their real achieved muzzle, including
            // struggle/recoil. The crosshair already follows that same ray.
            if (!PistolAimAligned && !CanUseDoorAmbushFirearm) return RejectPistolShot(request, "aim_unaligned", "commit");
            int count = IsShotgun ? Shotgun.Settings.PelletCount : 1;
            if (projectiles == null || !projectiles.HasCapacityFor(count)) return RejectPistolShot(request, "projectile_capacity", "commit");
            if (IsShotgun) muzzle = ShotgunMuzzle(Shotgun.NextBarrel).position;
            if (!projectiles.MuzzleIsClear(this, muzzle)) return RejectPistolShot(request, "muzzle_blocked", "commit");
            Transform firingMuzzle = IsShotgun ? ShotgunMuzzle(Shotgun.NextBarrel) : PistolMuzzle;
            Vector3 position = firingMuzzle.position, velocity = firingMuzzle.forward * CombatProjectilePool.MuzzleSpeed;
            // Both operations run synchronously after CanFire; spawn failure
            // must not consume ammunition or start the firing cooldown.
            if (!(IsShotgun ? projectiles.TrySpawnVolley(this, position, firingMuzzle.rotation,
                unchecked(projectileSequence + 1), Shotgun.Settings) :
                projectiles.TrySpawn(this, position, velocity, unchecked(projectileSequence + 1))))
                return RejectPistolShot(request, "projectile_spawn", "commit");
            Firearm.TryFire();
            if (IsPistol) PoseTrigger(1, 1);
            projectileSequence = unchecked(projectileSequence + 1);
            if (hero != null)
            {
                firearmAimMotion.NotifyShot(IsShotgun, Firearm.ShotSequence);
                bodyMotion?.NotifyFirearmShot(IsShotgun);
            }
            ApplyGroundedFirearmRecoil(firingMuzzle.forward);
            UpdatePistolMechanics();
            if (pistolFlash != null) pistolFlash.gameObject.SetActive(true);
            RetroAudio.PlayAt(IsShotgun ? RetroSfxId.ShotgunFire : RetroSfxId.PistolFire, position, 1f);
            JournalEvent(IsShotgun ? "shotgun_fired" : "pistol_fired", action: Firearm.ShotSequence, request: request, f0: GameLog.Field("rounds", Firearm.Rounds),
                f1: GameLog.Field("x", position.x), f2: GameLog.Field("y", position.y), f3: GameLog.Field("z", position.z),
                f4: GameLog.Field("dx", velocity.x), f5: GameLog.Field("dy", velocity.y), f6: GameLog.Field("dz", velocity.z),
                f7: GameLog.Field("aim_error_degrees", PistolAimErrorDegrees));
            return true;
        }

        private void AdvancePistol(float seconds)
        {
            if (Firearm == null) return;
            if (IsSwitchingWeapon)
            {
                Firearm.Advance(seconds);
                if (hero != null)
                    firearmAimMotion.Advance(seconds, motor != null ? motor.PlanarVelocity.magnitude : 0f, false);
                UpdatePistolMechanics();
                return;
            }
            bool wasReloading = Firearm.IsReloading;
            if (!BodyDamage.CanUseLeftHand || IsBodyGrounded) Firearm.CancelReload();
            if (!PistolAimBodyAvailable) { CancelPendingPistolShot(PistolBodyRejection); Firearm.CancelAction(); }
            else if (!PistolBodyAvailable) { CancelPendingPistolShot(PistolBodyRejection); Firearm.CancelReload(); }
            if (wasReloading && !Firearm.IsReloading)
                JournalReload("reload_interrupted", 0, !BodyDamage.CanUseLeftHand || !BodyDamage.CanUseRightHand ? "hands_unavailable" :
                    IsBodyGrounded ? "body_grounded" : PistolBodyRejection, true);
            bool reloading = Firearm.IsReloading;
            int spentBefore = IsShotgun ? ShotgunSpentMask : 0;
            int loadMaskBefore = IsShotgun ? Shotgun.ReloadLoadMask : 0;
            float reloadBefore = Firearm.ReloadProgress * 1.8f;
            float pistolSeconds = seconds;
            if (reloading && pistolReloadSettleRemaining > 0f)
            {
                // Restore the retained hand/contact pose before crossing the
                // next physical handoff after an injury, kick or pickup.
                float settling = Mathf.Min(pistolSeconds, pistolReloadSettleRemaining);
                pistolReloadSettleRemaining -= settling;
                pistolSeconds -= settling;
            }
            else if (!reloading) pistolReloadSettleRemaining = 0f;
            Firearm.Advance(pistolSeconds);
            if (IsShotgun) AdvanceShotgunReload(spentBefore, loadMaskBefore, reloading);
            else AdvancePistolReloadAudio(reloading, reloadBefore);
            bool visuallyAiming = Firearm.AimRequested && !Firearm.ReloadPending && PistolAimBodyAvailable;
            float travelSeconds = visuallyAiming ? pistolRaise.length : pistolLower.length;
            pistolVisualAimProgress = Mathf.MoveTowards(pistolVisualAimProgress, visuallyAiming ? 1f : 0f,
                seconds / Mathf.Max(.001f, travelSeconds));
            if (reloading && !Firearm.IsReloading)
            {
                JournalReload(IsShotgun ? "shotgun_reload_completed" : "pistol_reload_completed", 0, "completed", false);
            }
            if (pistolFlash != null) pistolFlash.gameObject.SetActive(!weaponDropped &&
                Firearm.CooldownRemaining > 0f && Firearm.ShotElapsed < .05f);
            UpdatePistolMechanics();
            if (hero != null)
                firearmAimMotion.Advance(seconds, motor != null ? motor.PlanarVelocity.magnitude : 0f, visuallyAiming);
            AdvanceGroundedFirearmAim(seconds);
        }

        // Transfer the last presented shoulder pose to the standing recovery
        // blend. A modal owner cannot step normal combat to lower the weapon.
        internal void YieldPistolAim()
        {
            SuspendPistolInput();
            pistolVisualAimProgress = 0f;
            PrepareStandingInspection();
        }

        internal void SuspendPistolInput()
        {
            CancelPendingPistolShot("input_suspended");
            SetPistolAim(false);
        }

        private void EndPistolAction()
        {
            PoseTrigger(0, 0);
            CancelPendingPistolShot("action_ended");
            if (Firearm?.IsReloading ?? false) JournalReload("reload_interrupted", 0, "action_ended", true);
            Firearm?.CancelAction();
            Ragdoll?.PhysicsController?.ResetCombatSurvivorArmAim();
            pistolVisualAimProgress = 0f;
            pistolLeftClosure = pistolBlendClosure = 0f;
            pistolReloadSettleRemaining = 0f;
            firearmAimMotion.Reset();
            UpdatePistolMechanics();
            if (pistolFlash != null) pistolFlash.gameObject.SetActive(false);
        }

        private void ResetPistol()
        {
            CancelPendingPistolShot("reset");
            Firearm?.Reset();
            firearmAimMotion.Reset();
            ResetPistolReloadAudio();
            shotgunReloadCue = ShotgunVolleyResponseCount = 0;
            pistolReloadSettleRemaining = 0f;
            UpdatePistolMechanics();
            pistolVisualAimProgress = 0f;
            pistolLeftClosure = pistolBlendClosure = 0f;
            if (pistolFlash != null) pistolFlash.gameObject.SetActive(false);
        }

        private AnimationClip ChoosePistolClip() => weaponDropped || State.IsDefeated ? pistolRest : Firearm.ReloadPending ? pistolReload :
            Firearm.AimRequested && pistolVisualAimProgress < 1f ? pistolRaise : Firearm.AimRequested ?
            (Firearm.CooldownRemaining > 0f && Firearm.ShotElapsed < pistolFire.length ? pistolFire : pistolAim) :
            pistolVisualAimProgress > 0f ? pistolLower : pistolRest;

        private float PistolClipProgress(AnimationClip clip) => clip == pistolReload ?
            (IsShotgun ? ShotgunReloadAnimationSeconds / pistolReload.length : Firearm.ReloadProgress) :
            clip == pistolRaise ? pistolVisualAimProgress : clip == pistolFire ? Mathf.Clamp01(Firearm.ShotElapsed / clip.length) :
            clip == pistolLower ? 1f - pistolVisualAimProgress : Mathf.Repeat(poseClock, clip.length) / clip.length;

        private float FirearmSupportGripWeight => IsShotgun ? CombatShotgunAssetProvider.SupportGripWeight : CombatPistolAssetProvider.SupportGripWeight;
        private float PistolSupportClosure(AnimationClip clip) => !CanSupportPistol ? 0f : clip == pistolReload ?
            (IsShotgun ? ShotgunReloadGripWeight : PistolReloadGripWeight) : clip == pistolRaise
            ? FirearmSupportGripWeight * Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress)
            : clip == pistolAim || clip == pistolFire ? FirearmSupportGripWeight * (1f - .12f * FirearmShotReaction)
            : clip == pistolLower ? FirearmSupportGripWeight * Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress) : 0f;

        private float BlendPistolClosure(float target)
        {
            if (poseBlendRemaining <= 0f) return target;
            float t = Mathf.Clamp01(1f - poseBlendRemaining / poseBlendDuration);
            float blend = t * t * t * (t * (t * 6f - 15f) + 10f);
            return Mathf.Lerp(pistolBlendClosure, target, blend);
        }

        // The late render and the contact sample use the same constrained, additive arm aim.
        // Restore before any graph evaluation; never accumulate corrections across samples.
        internal void RestorePistolAimPose()
        {
            if (!pistolAimApplied) return;
            for (int i = 0; i < pistolArmBones.Length; i++)
                if (pistolArmBones[i] != null) pistolArmBones[i].localRotation = pistolArmRotations[i];
            pistolAimApplied = false;
        }

        private void ForgetPistolAimPose() => pistolAimApplied = false;

        internal void ApplyPistolAimPose() => ApplyPistolAimPose(false);

        private void ApplyPistolAimPose(bool finalStep)
        {
            if (ReassertTransientShotgunHold()) return;
            // A living grounded body's arm belongs to physical muscle impulses.
            // Neither this render callback nor contact previews overwrite that pose.
            if (IsBodyGrounded) return;
            if (!finalStep) RestorePistolAimPose();
            pistolAimReachable = false;
            if (!IsFirearm || weaponDropped || IsRagdollActive || Weapon == null) return;
            // Reassert the live palm contact after graph and physics transform updates.
            PlaceHeldFirearm();
            handPose.SetGrip(false, 1f, HeldGrip);
            handPose.SetGrip(true, pistolLeftClosure);
            if (!PistolAimBodyAvailable || pistolVisualAimProgress <= 0f || Firearm.ReloadPending ||
                pistolArmBones[0] == null || pistolArmBones[1] == null || pistolArmBones[2] == null ||
                CanSupportPistol && (pistolArmBones[3] == null || pistolArmBones[4] == null || pistolArmBones[5] == null))
            { CommitHeldPistolPose(); return; }
            if (!finalStep)
                for (int i = 0; i < pistolArmBones.Length; i++)
                    if (pistolArmBones[i] != null) pistolArmRotations[i] = pistolArmBones[i].localRotation;
            pistolAimApplied = true;
            Vector3 target = PistolAimPoint;
            Vector3 shoulderToTarget = target - pistolArmBones[0].position;
            bool walkingAim = footwork != null && footwork.UsesFirearmWalkClips;
            // The hero's effective target owns hand drift; the HUD reads the
            // final barrel. Preserve the existing focused NPC hold separately.
            if (CombatFocused && hero == null)
            {
                float movementSway = motor != null ? motor.PlanarVelocity.magnitude * .3f : 0f;
                if (walkingAim) movementSway *= 1f - FirearmWalkGripStabilization;
                float sway = (.25f + movementSway) *
                    (CanSupportPistol ? 1f : 1.8f);
                shoulderToTarget = Quaternion.AngleAxis(Mathf.Sin(poseClock * 8.3f) * sway, transform.up) * shoulderToTarget;
                shoulderToTarget = Quaternion.AngleAxis(Mathf.Sin(poseClock * 6.1f) * sway * .6f, transform.right) * shoulderToTarget;
            }
            // Keep the authored firing kick visible instead of correcting it back to the target.
            float recoil = Firearm.CooldownRemaining > 0f ?
                (IsShotgun ? ShotgunRecoilDegrees(Firearm.ShotElapsed) : PistolRecoilDegrees(Firearm.ShotElapsed)) : 0f;
            if (!CanSupportPistol) recoil *= 1.25f;
            shoulderToTarget = Quaternion.AngleAxis(-recoil, transform.right) * shoulderToTarget;
            pistolAimReachable = TrySolvePistolAim(pistolArmBones[0].position, PistolMuzzle.position,
                PistolMuzzle.forward, pistolArmBones[0].position + shoulderToTarget, out Quaternion solved);
            Quaternion delta = Quaternion.RotateTowards(Quaternion.identity, solved,
                (CombatFocused ? 22f : 80f) * pistolVisualAimProgress);
            Vector3 grip = handPose.CylinderCentre(false);
            Vector3 aimedGrip = pistolArmBones[0].position + delta * (grip - pistolArmBones[0].position);
            // The aimed hands absorb most of the lateral weight transfer.
            // Keep a small natural sway without carrying the pelvis's full
            // movement into the gun against the root-mounted aiming camera.
            // The final contact pass starts from this already corrected grip.
            if (walkingAim && !finalStep)
                aimedGrip -= transform.right * (footwork.FirearmWalkLateralOffset *
                    FirearmWalkGripStabilization * Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress));
            float forward = Vector3.Dot(aimedGrip - transform.position, transform.forward);
            float downward = -Vector3.Dot(delta * PistolMuzzle.forward, transform.up);
            // A shouldered long gun keeps its trigger hand near the chest;
            // the pistol's extended hold would push the foreend beyond the supporting arm.
            float minimumForward = IsShotgun ? .18f : Mathf.Lerp(.48f, .40f, Mathf.Clamp01(downward / .5f));
            bool lowAim = downward > .35f;
            bool highAim = downward < -.35f;
            bool keepGripForward = forward < minimumForward;
            float visualWeight = Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress);
            if (IsShotgun && !finalStep) aimedGrip -= transform.up * (.12f * visualWeight);
            float forwardClearance = Mathf.Max(0f, minimumForward - forward);
            float highAimWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .60f, -downward));
            if (keepGripForward) aimedGrip += transform.forward * (forwardClearance * visualWeight);
            if (highAim)
            {
                // A raised barrel with the wrist below its shoulder forces the
                // elbow into the coat. Lift the hold along with the muzzle before
                // solving both arms; the recoil angle itself stays unchanged.
                Vector3 wrist = aimedGrip + delta * (pistolArmBones[2].position - grip);
                float forearm = Vector3.Distance(pistolArmBones[1].position, pistolArmBones[2].position);
                float height = Vector3.Dot(pistolArmBones[0].position, transform.up) - downward * forearm * .6f;
                float lift = Mathf.Max(0f, height - Vector3.Dot(wrist, transform.up)) * highAimWeight * visualWeight;
                float availableLift = PistolMaximumLift(0, wrist);
                if (CanSupportPistol)
                    availableLift = Mathf.Min(availableLift, PistolMaximumLift(3, PistolSupportWrist(aimedGrip, grip, delta)));
                lift = Mathf.Min(lift, availableLift);
                aimedGrip += transform.up * lift;
            }
            if (keepGripForward || highAim || finalStep || IsShotgun || walkingAim)
            {
                // Solve from the cleared grip rather than rigidly rotating a
                // bent arm through the torso. Re-aim from the translated hold.
                Transform hand = pistolArmBones[2];
                int passes = finalStep ? 8 : 4;
                for (int pass = 0; pass < passes; pass++)
                {
                    pistolAimReachable &= TrySolvePistolAim(aimedGrip,
                        aimedGrip + PistolMuzzle.position - grip, PistolMuzzle.forward,
                        pistolArmBones[0].position + shoulderToTarget, out Quaternion gripRotation);
                    delta = Quaternion.RotateTowards(Quaternion.identity, gripRotation,
                        (CombatFocused ? 22f : 80f) * pistolVisualAimProgress);
                    if (pass == passes - 1) break;
                    Vector3 rightWrist = aimedGrip + delta * (hand.position - grip);
                    if (finalStep || walkingAim)
                    {
                        // Both a tilted step and a stabilized walking hold
                        // must fit both arms before re-aiming the real barrel.
                        Vector3 rightCorrection = PistolReachCorrection(0, rightWrist, walkingAim);
                        aimedGrip += rightCorrection;
                        Vector3 leftCorrection = CanSupportPistol ?
                            PistolReachCorrection(3, PistolSupportWrist(aimedGrip, grip, delta), walkingAim) : Vector3.zero;
                        aimedGrip += leftCorrection;
                        if (rightCorrection.sqrMagnitude + leftCorrection.sqrMagnitude < .0000000001f) break;
                        continue;
                    }
                    if (!CanSupportPistol)
                    {
                        float rightLift = PistolReachLift(0, rightWrist);
                        if (rightLift <= .0001f) break;
                        aimedGrip += transform.up * rightLift;
                        continue;
                    }
                    Quaternion supportRotation = delta * pistolSupport.rotation;
                    Vector3 supportPosition = aimedGrip + delta * (pistolSupport.position - grip);
                    Pose leftSocket = handPose.GetSocketPose(true, supportPosition,
                        supportRotation * Vector3.up, supportRotation * Vector3.forward);
                    Transform left = pistolArmBones[5];
                    Vector3 leftOffset = Quaternion.Inverse(left.rotation) * (hero.Registry.Anchors.LeftGrip.position - left.position);
                    Vector3 leftWrist = leftSocket.position - leftSocket.rotation * leftOffset;
                    float lift = Mathf.Max(PistolReachLift(0, rightWrist), PistolReachLift(3, leftWrist));
                    if (lift <= .0001f) break;
                    aimedGrip += transform.up * lift;
                }
                Vector3 wrist = aimedGrip + delta * (hand.position - grip);
                Quaternion rotation = delta * hand.rotation;
                Vector3 shoulder = pistolArmBones[0].position;
                Vector3 rotatedWrist = shoulder + delta * (hand.position - shoulder);
                Vector3 inheritedHint = shoulder + Quaternion.FromToRotation(rotatedWrist - shoulder, wrist - shoulder) *
                    (delta * (pistolArmBones[1].position - shoulder));
                Vector3 clearanceHint = IsShotgun ? ShotgunElbowHint(0) : highAim ? PistolUpperElbowHint(0, wrist, delta * PistolMuzzle.forward) :
                    lowAim ? PistolLowElbowHint(0, wrist, delta * PistolMuzzle.forward)
                    : inheritedHint + transform.right * .03f;
                float hintWeight = IsShotgun ? visualWeight : visualWeight * Mathf.Max(highAimWeight, Mathf.Clamp01(forwardClearance / .12f));
                Vector3 hint = Vector3.Lerp(inheritedHint, clearanceHint, hintWeight);
                // The wrist already carries the visual aim weight. Applying it
                // again only on the clearance branch changes the arm abruptly
                // when a lowering grip crosses that branch's boundary.
                LimbTwoBoneIk.Solve(pistolArmBones[0], pistolArmBones[1], hand, wrist, rotation,
                    hint, 1f, .999f, true);
                if (pistolVisualAimProgress >= .999f)
                    pistolAimReachable &= Vector3.Distance(handPose.CylinderCentre(false), aimedGrip) <= .003f;
            }
            else pistolArmBones[0].rotation = delta * pistolArmBones[0].rotation;
            ApplyPistolSupportPose(highAim, lowAim, keepGripForward);
            if (CanSupportPistol && pistolVisualAimProgress >= .999f)
                pistolAimReachable &= PistolSupportError <= .003f;
            CommitHeldPistolPose();
        }

        private void ApplyPistolSupportPose(bool highAim, bool lowAim, bool keepGripForward)
        {
            if (!CanSupportPistol) return;
            Transform leftHand = pistolArmBones[5];
            if (leftHand != null && pistolArmBones[4] != null)
            {
                Pose support = handPose.GetSocketPose(true, pistolSupport.position, pistolSupport.up, pistolSupport.forward);
                Vector3 socketOffset = Quaternion.Inverse(leftHand.rotation) * (hero.Registry.Anchors.LeftGrip.position - leftHand.position);
                Vector3 wrist = support.position - support.rotation * socketOffset;
                Vector3 shoulder = pistolArmBones[3].position;
                Vector3 hint = IsShotgun ? ShotgunElbowHint(3) : highAim ? PistolUpperElbowHint(3, wrist, PistolMuzzle.forward) : keepGripForward && lowAim
                    ? PistolLowElbowHint(3, wrist, PistolMuzzle.forward)
                    : shoulder + Quaternion.FromToRotation(leftHand.position - shoulder, wrist - shoulder) *
                        (pistolArmBones[4].position - shoulder);
                // Spread the moving-pistol correction over the same travel as
                // its authored reach and fingers. Compressing it into the last
                // .1 seconds adds a second fast reach on top of the raise.
                float supportWeight = Mathf.SmoothStep(0f, 1f, pistolVisualAimProgress);
                // Blend the reaching wrist in world space, then solve the arm.
                // Blending solved joint rotations can arc the sleeve through
                // the chest even when both endpoint poses are clear.
                wrist = Vector3.Lerp(leftHand.position, wrist, supportWeight);
                Quaternion rotation = Quaternion.Slerp(leftHand.rotation, support.rotation, supportWeight);
                hint = Vector3.Lerp(pistolArmBones[4].position, hint, supportWeight) -
                    transform.right * (.12f * Mathf.Sin(Mathf.PI * supportWeight));
                LimbTwoBoneIk.Solve(pistolArmBones[3], pistolArmBones[4], leftHand, wrist, rotation,
                    hint, 1f, .999f, true);
            }
        }

        internal void CompletePistolPresentation()
        {
            if (!IsFirearm || weaponDropped || IsRagdollActive || Weapon == null) return;
            // Shared recovery has blended the complete posed arms. Reattach the
            // prop to that final palm, then retain this actual rendered source.
            PlaceHeldFirearm();
            if ((State.Phase == MeleePhase.Step || (footwork?.UsesFirearmWalkClips ?? false)) &&
                pistolAimApplied && pistolVisualAimProgress >= .999f)
            {
                // Constrain the actual blended chest without unwinding it or
                // replacing the saved pre-IK arms needed by the next sample.
                ApplyPistolAimPose(true);
            }
            CommitHeldPistolPose();
            hero.RememberOwnedRecoveryPose(this, poseClock);
        }

        private Vector3 PistolSupportWrist(Vector3 aimedGrip, Vector3 grip, Quaternion delta)
        {
            Quaternion rotation = delta * pistolSupport.rotation;
            Pose socket = handPose.GetSocketPose(true, aimedGrip + delta * (pistolSupport.position - grip),
                rotation * Vector3.up, rotation * Vector3.forward);
            Transform hand = pistolArmBones[5];
            Vector3 offset = Quaternion.Inverse(hand.rotation) * (hero.Registry.Anchors.LeftGrip.position - hand.position);
            return socket.position - socket.rotation * offset;
        }

        private float PistolMaximumLift(int root, Vector3 wrist)
        {
            Vector3 offset = wrist - pistolArmBones[root].position;
            float reach = (Vector3.Distance(pistolArmBones[root].position, pistolArmBones[root + 1].position) +
                Vector3.Distance(pistolArmBones[root + 1].position, pistolArmBones[root + 2].position)) * .98f;
            float horizontal = Vector3.ProjectOnPlane(offset, transform.up).sqrMagnitude;
            if (horizontal >= reach * reach) { pistolAimReachable = false; return 0f; }
            return Mathf.Max(0f, Mathf.Sqrt(reach * reach - horizontal) - Vector3.Dot(offset, transform.up));
        }

        private Vector3 PistolUpperElbowHint(int root, Vector3 wrist, Vector3 distal)
        {
            Vector3 shoulder = pistolArmBones[root].position;
            float forearm = Vector3.Distance(pistolArmBones[root + 1].position, pistolArmBones[root + 2].position);
            Vector3 offset = wrist - distal * forearm - shoulder;
            float lateral = Vector3.Dot(offset, transform.right);
            // Leave the right elbow outside its sleeve seam. The supporting arm
            // reaches across in front of the chest, with its forearm following
            // the barrel instead of hinging all of the kick at the wrist.
            offset += transform.right * (root == 0 ? Mathf.Max(0f, .08f - lateral) : -Mathf.Max(0f, lateral - .12f));
            return shoulder + offset + transform.forward * .06f;
        }

        private Vector3 PistolLowElbowHint(int root, Vector3 wrist, Vector3 distal)
        {
            Vector3 shoulder = pistolArmBones[root].position;
            float forearm = Vector3.Distance(pistolArmBones[root + 1].position, pistolArmBones[root + 2].position);
            Vector3 offset = wrist - distal * forearm - shoulder;
            float lateral = Vector3.Dot(offset, transform.right);
            // Follow the barrel with the wrist while keeping the elbow on the
            // outside branch of its reach circle, ahead of the jacket.
            offset += transform.right * (root == 0 ? Mathf.Max(0f, .30f - lateral) : -Mathf.Max(0f, lateral));
            return shoulder + offset + transform.forward * .06f;
        }

        private Vector3 PistolReachCorrection(int root, Vector3 wrist, bool preserveLateral)
        {
            Vector3 offset = wrist - pistolArmBones[root].position;
            float reach = (Vector3.Distance(pistolArmBones[root].position, pistolArmBones[root + 1].position) +
                Vector3.Distance(pistolArmBones[root + 1].position, pistolArmBones[root + 2].position)) * .98f;
            if (offset.sqrMagnitude <= reach * reach) return Vector3.zero;
            if (preserveLateral)
            {
                // A nearly extended support arm must not pull the stabilized
                // gun sideways with its shoulder. Keep that coordinate while
                // bringing the wrist into the remaining forward/height disc.
                float lateral = Vector3.Dot(offset, transform.right);
                float remainingReachSquared = reach * reach - lateral * lateral;
                if (remainingReachSquared > 0f)
                {
                    Vector3 sagittal = offset - transform.right * lateral;
                    return sagittal.normalized * Mathf.Sqrt(remainingReachSquared) - sagittal;
                }
            }
            return offset.normalized * reach - offset;
        }

        private float PistolReachLift(int root, Vector3 wrist)
        {
            Vector3 offset = wrist - pistolArmBones[root].position;
            float reach = (Vector3.Distance(pistolArmBones[root].position, pistolArmBones[root + 1].position) +
                Vector3.Distance(pistolArmBones[root + 1].position, pistolArmBones[root + 2].position)) * .98f;
            float horizontal = Vector3.ProjectOnPlane(offset, transform.up).sqrMagnitude;
            if (horizontal >= reach * reach) { pistolAimReachable = false; return 0f; }
            // Only lift a low hold enough for both arms to reach it. The barrel
            // is re-solved after each bounded adjustment to keep its real ray.
            return Mathf.Max(0f, -Vector3.Dot(offset, transform.up) - Mathf.Sqrt(reach * reach - horizontal));
        }

        // A rigid arm rotation moves the muzzle as well as its direction.
        // Intersect the original barrel ray with the shoulder-centred sphere
        // through the target, then rotate that whole point onto the target.
        private static bool TrySolvePistolAim(Vector3 shoulder, Vector3 muzzle, Vector3 forward,
            Vector3 target, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (!FinitePistolVector(shoulder) || !FinitePistolVector(muzzle) ||
                !FinitePistolVector(forward) || !FinitePistolVector(target)) return false;
            Vector3 offset = muzzle - shoulder, direction = target - shoulder;
            float along = Vector3.Dot(offset, forward);
            float discriminant = along * along + direction.sqrMagnitude - offset.sqrMagnitude;
            if (discriminant < 0f || direction.sqrMagnitude < .000001f) return false;
            float distance = -along + Mathf.Sqrt(discriminant);
            if (distance <= .0001f || float.IsInfinity(distance)) return false;
            rotation = Quaternion.FromToRotation(offset + forward * distance, direction);
            return true;
        }

        private static bool FinitePistolVector(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        private void CommitHeldPistolPose()
        {
            UpdatePistolMechanics();
            // A parented kinematic body must publish the same completed palm pose
            // as its rendered transform, including between physical steps.
            weaponBody.position = Weapon.transform.position;
            weaponBody.rotation = Weapon.transform.rotation;
        }

        // Matches the authored PistolFire keys. Aim IK must keep its sharp rise
        // and slower return rather than solving the firing clip back onto target.
        private static float PistolRecoilDegrees(float seconds)
        {
            if (seconds < .04f) return Mathf.Lerp(0f, 20f, Mathf.SmoothStep(0f, 1f, seconds / .04f));
            if (seconds < .09f) return Mathf.Lerp(20f, 12f, Mathf.SmoothStep(0f, 1f, (seconds - .04f) / .05f));
            if (seconds < .17f) return Mathf.Lerp(12f, 3f, Mathf.SmoothStep(0f, 1f, (seconds - .09f) / .08f));
            if (seconds < .27f) return Mathf.Lerp(3f, -1.5f, Mathf.SmoothStep(0f, 1f, (seconds - .17f) / .10f));
            return Mathf.Lerp(-1.5f, 0f, Mathf.SmoothStep(0f, 1f, (seconds - .27f) / .13f));
        }

        internal void ReceiveProjectile(CombatActor source, int sequence, CombatHurtboxes.Hit hit, Vector3 velocity)
        {
            if (IsCraneRegenerating) return;
            bool glassContact = !hit.IsDetached && bottleDestruction != null && bottleDestruction.ContainsGlassPoint(hit.Point);
            MeleePhase phaseBefore = State.Phase;
            float health = State.Health;
            float stagger = hit.Location.Region switch
            {
                MeleeBodyRegion.LeftArm or MeleeBodyRegion.RightArm => .26f,
                MeleeBodyRegion.LeftLeg or MeleeBodyRegion.RightLeg => .36f,
                _ => .32f
            };
            if (IsZombie) stagger = Mathf.Max(stagger, .45f);
            bool postmortem = State.IsDefeated && IsRagdollActive;
            BodyDamageRegion region = hit.DamageRegion ?? CombatBodyAnatomy.ToRegion(hit.Part);
            float requestedDamage = ProjectileDamageProfile.Pistol.ResolveDamage(25f, hit.Location);
            float healthDamage = postmortem || hit.IsDetached ? 0f : BodyDamage.ResolveHealthDamage(region,
                requestedDamage, State.Settings.IncomingDamageScale);
            MeleeHitResult result = postmortem || hit.IsDetached || healthDamage <= 0f ? MeleeHitResult.Hit :
                hit.Location.Region == MeleeBodyRegion.Head ? State.ReceiveProjectileHit(25f, hit.Location, stagger) :
                    State.ReceiveProjectileHit(healthDamage, default, stagger, ProjectileDamageProfile.Shotgun);
            if (IsZombie && !State.IsDefeated && !hit.IsDetached && healthDamage <= 0f)
                State.ReceiveImpactStagger(stagger);
            if (result == MeleeHitResult.Ignored) return;
            reaction = null;
            reactionClock = 0f;
            float momentum = hit.Location.Region switch
            {
                MeleeBodyRegion.Head => 14f,
                MeleeBodyRegion.LeftArm or MeleeBodyRegion.RightArm => 18f,
                MeleeBodyRegion.LeftLeg or MeleeBodyRegion.RightLeg => 22f,
                _ => 32f
            };
            var impact = new CombatImpact(source, this, sequence, hit.Point, hit.Normal, velocity.normalized,
                health, State.Health, result, hit.Location, 0f, hit.Part, hit.LocalPoint, velocity.magnitude,
                velocity.normalized * momentum, CombatImpactKind.Projectile, hit.LocalDirection,
                woundDamage: 25f, bodyRegion: hit.DamageRegion, bodyPatch: hit.DamagePatch, detachedPart: hit.IsDetached);
            if (glassContact) impact = impact.WithGlassContact();
            // Physics takes the already visible pose before impact publication freezes
            // it. The shared impact path then applies this anatomical impulse once.
            if (State.IsDefeated && !postmortem && !hit.IsDetached) BeginProjectileDefeat(impact);
            if (!glassContact) RetroAudio.PlayAt(RetroSfxId.SpadeBite, hit.Point, 1f);
            RetroAudio.PlayAt(RetroSfxId.StoneTamp, hit.Point, hit.Location.Region == MeleeBodyRegion.Head ? .65f : .45f);
            PublishImpact(impact, phaseBefore);
            if (State.IsDefeated && !postmortem && !hit.IsDetached) Ragdoll.BeginTerminalConvulsions();
            Present();
        }

        private void IgnorePistolBodyCollisions(bool ignore)
        {
            if (Weapon == null || Ragdoll == null) return;
            foreach (Collider weaponShape in Weapon.GetComponentsInChildren<Collider>())
            {
                if (weaponShape.isTrigger) continue;
                foreach (var bodyShape in Ragdoll.PhysicsController.AnatomicalColliders)
                    Physics.IgnoreCollision(weaponShape, bodyShape.Key, ignore);
                if (Body != null) Physics.IgnoreCollision(weaponShape, Body, ignore);
            }
        }
    }
}
