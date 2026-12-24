using System;
using Unity.Profiling;
using UnityEngine;

namespace BarPromenade
{
    public enum CombatWeaponCarryLocation { Stowed, Held, Dropped }

    public sealed partial class CombatActor
    {
        // Three bounded records own real models and live ammunition for the round.
        // CombatActor's existing contact adapter binds only the current record.
        private sealed class CarriedWeaponRecord
        {
            internal CombatWeaponId Id;
            internal GameObject Model;
            internal CombatWeaponCarryAssetProvider.Mount Mount;
            internal Rigidbody Body;
            internal Transform Grip, StrikeBase, StrikeTip, Muzzle, Support, Flash;
            internal Vector3 HandPosition, HandScale;
            internal Quaternion HandRotation;
            internal IFirearmState Firearm;
            internal AnimationClip[] FirearmClips, CarryClips;
            internal CombatSupportGrip SupportGrip;
            internal CombatWeaponConstraint Constraint;
            internal CombatHeldWeaponPhysics HeldPhysics;
            internal CombatShotgunSling Sling;
            internal Renderer[] ModelRenderers, MountRenderers;
            internal bool[] ModelForcedOff, MountForcedOff;
            internal CombatWeaponCarryLocation Location;
        }

        private CarriedWeaponRecord[] carriedWeapons;
        private PlayerWardrobe carryWardrobe;
        private CarriedWeaponRecord activeCarry, carryAction, interruptedShotgunDraw;
        private CombatWeaponId? requestedCarry;
        private bool carryDraw, carryTransferred, carrySettling, resettingCarry, disposingCarry;
        private bool requestedStow, initiallyStowedCarry;
        private float carryElapsed, carrySettleElapsed;
        private int carryTerminalFrame = -1;
        private int shotgunDrawStage;
        private float interruptedShotgunElapsed;
        private int interruptedShotgunStage;
        // Retiming preserves authored contact phases for the rig, jacket and sling.
        private const float CarryPlaybackSpeed = 2f;
        private const float CarrySettleSeconds = .16f / CarryPlaybackSpeed;
        private static readonly ProfilerMarker WeaponCarryPresentMarker = new ProfilerMarker("BarPromenade.WeaponCarry.Present");
        private int projectileSequence;

        public CombatLoadoutSelection LoadoutSelection { get; private set; }
        public bool IsSwitchingWeapon => carryAction != null;
        internal bool WeaponCarryRecoveryPending => interruptedShotgunDraw != null;
        private bool HasTransientShotgunHold => activeCarry != null && activeCarry.Id == CombatWeaponId.Shotgun &&
            activeCarry.Location == CombatWeaponCarryLocation.Held &&
            (interruptedShotgunDraw == activeCarry || carryAction == activeCarry && carryDraw && shotgunDrawStage > 0 && shotgunDrawStage < 3);

        private bool ReassertTransientShotgunHold()
        {
            if (!HasTransientShotgunHold) return false;
            float progress = WeaponCarryRecoveryPending ? interruptedShotgunElapsed /
                CarryPhaseDuration(CombatWeaponId.Shotgun, true) : WeaponCarryActionProgress;
            handPose.SetGrip(false, CombatWeaponCarryAssetProvider.ShotgunDrawHandClosure(false, progress));
            handPose.SetGrip(true, CombatWeaponCarryAssetProvider.ShotgunDrawHandClosure(true, progress));
            return true;
        }
        public bool HasWeaponInHand => activeCarry == null ? !weaponDropped && Weapon != null :
            activeCarry.Location == CombatWeaponCarryLocation.Held;
        private bool HasWeaponSwitchRequest => IsSwitchingWeapon || WeaponCarryRecoveryPending || requestedCarry.HasValue || requestedStow;
        public CombatWeaponId? WeaponCarryActionWeapon => carryAction?.Id;
        public bool WeaponCarryActionIsDraw => carryDraw;
        public float WeaponCarryActionProgress => carryAction == null ? 0f : Mathf.Clamp01(
            carryElapsed / CarryPhaseDuration(carryAction.Id, carryDraw));
        public GameObject CarriedWeapon(CombatWeaponId id) => FindCarriedWeapon(id)?.Model;
        public Transform CarryMount(CombatWeaponId id) => FindCarriedWeapon(id)?.Mount.WeaponDock;
        public IFirearmState CarriedFirearm(CombatWeaponId id) => FindCarriedWeapon(id)?.Firearm;
        public CombatWeaponCarryLocation CarriedWeaponLocation(CombatWeaponId id) =>
            FindCarriedWeapon(id)?.Location ?? throw new ArgumentOutOfRangeException(nameof(id));

        private static float CarryPhaseDuration(CombatWeaponId id, bool draw) =>
            CombatWeaponCarryAssetProvider.PhaseDuration(id, draw) / CarryPlaybackSpeed;

        private CarriedWeaponRecord FindCarriedWeapon(CombatWeaponId id)
        {
            if (carriedWeapons != null)
                foreach (CarriedWeaponRecord record in carriedWeapons)
                    if (record != null && record.Id == id) return record;
            return null;
        }

        private void InitializeWeaponCarry(CombatLoadoutSelection selection, bool initiallyStowed)
        {
            LoadoutSelection = selection;
            initiallyStowedCarry = initiallyStowed;
            carriedWeapons = new CarriedWeaponRecord[3];
            if (selection.Contains(CombatWeaponId.Pistol)) carriedWeapons[0] = CreateCarriedWeapon(CombatWeaponId.Pistol);
            if (selection.Contains(CombatWeaponId.Crowbar)) carriedWeapons[1] = CreateCarriedWeapon(CombatWeaponId.Crowbar);
            if (selection.Contains(CombatWeaponId.Shotgun)) carriedWeapons[2] = CreateCarriedWeapon(CombatWeaponId.Shotgun);
            BindCarriedWeapon(FindCarriedWeapon(selection.InitialHeld));
            if (!initiallyStowed)
            {
                activeCarry.Location = CombatWeaponCarryLocation.Held;
                PlaceCarriedWeaponInHand(activeCarry);
                weaponDropped = false;
            }
            var equipment = hero.Registry.GetComponent<PlayerEquipmentContacts>() ??
                hero.Registry.gameObject.AddComponent<PlayerEquipmentContacts>();
            RegisterWeaponEquipment(equipment);
            RefreshShotgunSling();
        }

        /// <summary>Either story item can arrive first. Keep the live actor and the first item's state.</summary>
        internal bool TryCompleteStoryLoadout()
        {
            if (LoadoutSelection.Contains(CombatWeaponId.Pistol) && LoadoutSelection.Contains(CombatWeaponId.Crowbar))
                return true;
            if (hero == null || carriedWeapons == null || !CanBeginStandingInspection ||
                IsSwitchingWeapon || activeCarry == null) return false;
            CarriedWeaponRecord previous = activeCarry;
            if (previous.Id == CombatWeaponId.Pistol)
                carriedWeapons[1] = CreateCarriedWeapon(CombatWeaponId.Crowbar);
            else
                carriedWeapons[0] = CreateCarriedWeapon(CombatWeaponId.Pistol);
            LoadoutSelection = CombatLoadoutSelection.CrowbarAndPistol.WithInitialHeld(previous.Id);
            BindCarriedWeapon(previous);
            RegisterWeaponEquipment(hero.Registry.GetComponent<PlayerEquipmentContacts>());
            UpdateConcealedEquipment();
            return true;
        }

        private CarriedWeaponRecord CreateCarriedWeapon(CombatWeaponId id)
        {
            WeaponId = id;
            AttachWeapon(hero.Registry.Anchors.RightGrip);
            if (IsFirearm) InitializePistol();
            else Firearm = null;
            var record = new CarriedWeaponRecord
            {
                Id = id, Model = Weapon, Body = weaponBody, Grip = weaponGrip,
                HandPosition = weaponPosition, HandRotation = weaponRotation, HandScale = weaponScale,
                StrikeBase = IsFirearm ? null : strikeBase, StrikeTip = IsFirearm ? null : strikeTip,
                Firearm = Firearm, Muzzle = IsFirearm ? PistolMuzzle : null,
                Support = IsFirearm ? pistolSupport : null, Flash = IsFirearm ? pistolFlash : null,
                FirearmClips = IsFirearm ? new[] { pistolRest, pistolRaise, pistolAim, pistolFire, pistolReload, pistolLower } : null,
                SupportGrip = IsFirearm ? null : supportGrip, Constraint = IsFirearm ? null : weaponConstraint,
                HeldPhysics = IsFirearm ? null : heldWeaponPhysics,
                Mount = CombatWeaponCarryAssetProvider.CreateMount(id, hero.Registry),
                CarryClips = new[] { CombatWeaponCarryAssetProvider.LoadClip(id, false),
                    CombatWeaponCarryAssetProvider.LoadClip(id, true) },
                Location = CombatWeaponCarryLocation.Stowed
            };
            foreach (AnimationClip clip in record.CarryClips)
                hero.Registry.RegisterRuntimeAnimation(new Player3DAnimationBinding(
                    clip.name, "WeaponCarry", clip, clip.length, false));
            if (id == CombatWeaponId.Shotgun)
            {
                record.Sling = record.Model.AddComponent<CombatShotgunSling>();
                record.Sling.Initialize(this, hero.Registry, record.Mount);
            }
            record.ModelRenderers = record.Model.GetComponentsInChildren<Renderer>(true);
            record.MountRenderers = record.Mount.Root.GetComponentsInChildren<Renderer>(true);
            record.ModelForcedOff = CaptureForcedRendering(record.ModelRenderers);
            record.MountForcedOff = CaptureForcedRendering(record.MountRenderers);
            hero.RegisterAccessoryRenderers(record.ModelRenderers);
            hero.RegisterAccessoryRenderers(record.MountRenderers);
            CombatWeaponCarryAssetProvider.PlaceOnMount(record.Model, record.Mount.WeaponDock);
            return record;
        }

        private void BindCarriedWeapon(CarriedWeaponRecord record)
        {
            RestorePistolAimPose();
            activeCarry = record;
            WeaponId = record.Id; Weapon = record.Model;
            weaponBody = record.Body; weaponGrip = record.Grip;
            weaponPosition = record.HandPosition; weaponRotation = record.HandRotation; weaponScale = record.HandScale;
            weaponDropped = record.Location != CombatWeaponCarryLocation.Held;
            strikeBase = record.StrikeBase; strikeTip = record.StrikeTip;
            supportGrip = record.SupportGrip; weaponConstraint = record.Constraint; heldWeaponPhysics = record.HeldPhysics;
            Firearm = record.Firearm; PistolMuzzle = record.Muzzle; pistolSupport = record.Support; pistolFlash = record.Flash;
            if (record.FirearmClips != null)
            {
                pistolRest = record.FirearmClips[0]; pistolRaise = record.FirearmClips[1]; pistolAim = record.FirearmClips[2];
                pistolFire = record.FirearmClips[3]; pistolReload = record.FirearmClips[4]; pistolLower = record.FirearmClips[5];
            }
            pistolAimApplied = false; pistolVisualAimProgress = pistolLeftClosure = pistolBlendClosure = 0f;
            weaponConstraint?.SetOpponent(contactTarget); heldWeaponPhysics?.SetOpponent(contactTarget);
            supportGrip?.Reset(); weaponConstraint?.Reset();
            ResetWeaponContacts(); visibleClip = null; winnerPresentationReleased = false; freeLocomotionReleased = false;
        }

        private void PlaceCarriedWeaponInHand(CarriedWeaponRecord record)
        {
            if (record.Id == CombatWeaponId.Shotgun) CombatShotgunAssetProvider.PlaceShotgun(record.Model, record.Grip, handPose);
            else if (record.Id == CombatWeaponId.Pistol) CombatPistolAssetProvider.PlacePistol(record.Model, record.Grip, handPose);
            else CombatAssetProvider.PlaceCrowbar(record.Model, record.Grip, handPose, false, CrowbarGripStation);
        }

        internal void BindHeldCrowbarPose()
        {
            if (hero == null || IsFirearm || weaponDropped || IsWeaponInLeftHand || IsRagdollActive ||
                Weapon == null || weaponGrip == null || !HasWeaponInHand) return;
            CombatAssetProvider.PlaceCrowbar(Weapon, weaponGrip, handPose, false, CrowbarGripStation);
        }

        internal void CommitHeldCrowbarBodyPose()
        {
            if (hero == null || IsFirearm || weaponDropped || IsRagdollActive ||
                weaponBody == null || !weaponBody.isKinematic || !HasWeaponInHand) return;
            // Like the pistol, the parented kinematic prop publishes the final
            // rendered palm pose even between physics steps and carry handoffs.
            weaponBody.position = Weapon.transform.position;
            weaponBody.rotation = Weapon.transform.rotation;
        }

        public bool TrySelectWeapon(CombatWeaponId id)
        {
            CarriedWeaponRecord record = FindCarriedWeapon(id);
            int request = JournalCommand("select_weapon");
            string reason = doorAmbushCombatOwner != null ? "episode_weapon_locked" :
                id == CombatWeaponId.Pistol && doorAmbushTemporaryPistol && !LoadoutSelection.Contains(id) ? "not_carried" :
                record == null ? "not_carried" : record == passiveCarry ? "left_hand" : record.Location == CombatWeaponCarryLocation.Dropped ? "dropped" :
                resettingCarry || disposingCarry ? "lifecycle" : !BodyDamage.CanUseRightHand || !BodyDamage.CanUseLeftHand &&
                (id != CombatWeaponId.Crowbar || HasWeaponInHand && activeCarry?.Id != CombatWeaponId.Crowbar) ? "hands_unavailable" :
                State.IsDefeated || IsKnockedDown || IsRagdollActive ? "body_unavailable" :
                !isActiveAndEnabled ? "disabled" : !GameInput.CanRead(GameInputContext.Gameplay) ? "input_gate" : null;
            if (reason != null) { JournalWeaponCarry("request", record, reason); return false; }
            JournalWeaponCarry("request", record);
            requestedStow = false;
            if (!IsSwitchingWeapon && !requestedCarry.HasValue && activeCarry == record && HasWeaponInHand) return true;
            requestedCarry = id;
            journalCarryQueuedRequest = request;
            CancelPendingPistolShot("weapon_selection"); SetPistolAim(false);
            guardHeld = false; State.SetBlocking(false); State.CancelParry();
            State.CancelCharge(); State.CancelBufferedAction(State.BufferedAction);
            CancelPendingKick("weapon_selection");
            TryBeginPendingWeaponCarry();
            return true;
        }

        /// <summary>Queue a visible return to storage; the latest draw/stow request wins.</summary>
        public bool TryStowWeapon()
        {
            if (doorAmbushCombatOwner != null || activeCarry == null || resettingCarry || disposingCarry || !isActiveAndEnabled ||
                State.IsDefeated || IsKnockedDown || IsRagdollActive || !BodyDamage.CanUseRightHand ||
                !GameInput.CanRead(GameInputContext.Gameplay)) return false;
            journalCarryQueuedRequest = JournalCommand("stow_weapon");
            requestedCarry = null;
            requestedStow = IsSwitchingWeapon || HasWeaponInHand;
            CancelPendingPistolShot("weapon_stow"); SetPistolAim(false);
            guardHeld = false; State.SetBlocking(false); State.CancelParry();
            State.CancelCharge(); State.CancelBufferedAction(State.BufferedAction);
            CancelPendingKick("weapon_stow");
            TryBeginPendingWeaponCarry();
            return true;
        }

        internal bool TrySelectNextWeapon()
        {
            if (carriedWeapons == null) return false;
            CombatWeaponId next = requestedCarry ?? WeaponId;
            for (int index = 0; index < carriedWeapons.Length; index++)
            {
                next = next switch
                {
                    CombatWeaponId.Pistol => CombatWeaponId.Crowbar,
                    CombatWeaponId.Crowbar => CombatWeaponId.Shotgun,
                    _ => CombatWeaponId.Pistol
                };
                CarriedWeaponRecord record = FindCarriedWeapon(next);
                if (record != null && record.Location != CombatWeaponCarryLocation.Dropped && TrySelectWeapon(next))
                    return true;
            }
            return false;
        }

        private bool CanStartWeaponCarry => hero != null && BodyDamage.CanStand && BodyDamage.CanUseRightHand &&
            !State.IsDefeated && !IsKnockedDown && !IsRagdollActive && State.Phase == MeleePhase.Ready &&
            reaction == null && !(ImpactMotion?.IsActive ?? false) && !(footwork?.RecoveryEpisodeActive ?? false) &&
            !(Firearm?.ReloadPending ?? false) && pistolVisualAimProgress <= .001f && IsAvailable &&
            GameInput.CanRead(GameInputContext.Gameplay);

        private void TryBeginPendingWeaponCarry()
        {
            if (IsSwitchingWeapon || !CanStartWeaponCarry) return;
            if (WeaponCarryRecoveryPending)
            {
                if (BodyDamage.CanUseLeftHand) ResumeInterruptedShotgunDraw();
                return;
            }
            if (requestedStow)
            {
                if (HasWeaponInHand) BeginWeaponCarryPhase(activeCarry, false);
                else requestedStow = false;
                return;
            }
            if (!requestedCarry.HasValue) return;
            CarriedWeaponRecord target = FindCarriedWeapon(requestedCarry.Value);
            if (target == null || target.Location == CombatWeaponCarryLocation.Dropped)
            { requestedCarry = null; return; }
            if (activeCarry == target && HasWeaponInHand) { requestedCarry = null; return; }
            BeginWeaponCarryPhase(HasWeaponInHand ? activeCarry : target, !HasWeaponInHand);
        }

        private void BeginWeaponCarryPhase(CarriedWeaponRecord record, bool draw)
        {
            EndPistolAction(); ReleasePresentation(preservePresentedPose: true);
            if (draw) BindCarriedWeapon(record);
            carryAction = record; carryDraw = draw; carryTransferred = false;
            journalCarryActionRequest = journalCarryQueuedRequest;
            shotgunDrawStage = 0;
            carryElapsed = carrySettleElapsed = 0f; carryTerminalFrame = -1; carrySettling = true;
            JournalWeaponCarry("begin", record);
            AnimationClip clip = record.CarryClips[draw ? 1 : 0];
            if (!hero.TryAcquireClip(this, clip.name)) { CancelWeaponCarry(); return; }
            UpdateConcealedEquipment();
            hero.SetOwnedClipLocomotion(this, true);
            visibleClip = clip.name; winnerPresentationReleased = false; freeLocomotionReleased = false;
            BeginPoseBlend(CarrySettleSeconds, force: true);
            PresentWeaponCarry();
        }

        private void ResumeInterruptedShotgunDraw()
        {
            EndPistolAction(); ReleasePresentation(preservePresentedPose: true);
            carryAction = interruptedShotgunDraw;
            carryDraw = carryTransferred = true;
            carryElapsed = interruptedShotgunElapsed;
            shotgunDrawStage = interruptedShotgunStage;
            ClearInterruptedShotgunDraw();
            carrySettleElapsed = 0f; carryTerminalFrame = -1; carrySettling = true;
            JournalWeaponCarry("resume", carryAction);
            AnimationClip clip = carryAction.CarryClips[1];
            if (!hero.TryAcquireClip(this, clip.name)) { CancelWeaponCarry(); return; }
            hero.SetOwnedClipLocomotion(this, true);
            visibleClip = clip.name; winnerPresentationReleased = false; freeLocomotionReleased = false;
            BeginPoseBlend(CarrySettleSeconds, force: true);
            PresentWeaponCarry();
        }

        private void ClearInterruptedShotgunDraw()
        {
            interruptedShotgunDraw = null;
            interruptedShotgunElapsed = 0f;
            interruptedShotgunStage = 0;
        }

        private void EndWeaponCarryForRelease()
        {
            CancelWeaponCarry(retainPose: true);
            // Terminal release keeps the live attachment until
            // the ordinary drop detaches it in world space. It cannot resume
            // the living hero's interrupted draw or reassert its hand closure.
            ClearInterruptedShotgunDraw();
        }

        private void AdvanceWeaponCarry(float seconds, object externalOwner = null)
        {
            bool contextual = externalOwner != null && ReferenceEquals(doorWeaponStowDriver, externalOwner);
            if (doorWeaponStowDriver != null && !contextual) return;
            UpdateConcealedEquipment();
            if (carriedWeapons == null || presentationFrozen ||
                !contextual && (PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused)) return;
            foreach (CarriedWeaponRecord record in carriedWeapons)
                if (record != null && record != activeCarry)
                {
                    if (!contextual) record.Firearm?.Advance(seconds);
                    UpdateStowedWeaponMechanics(record);
                }
            if (IsSwitchingWeapon && (!BodyDamage.CanStand || !BodyDamage.CanUseRightHand ||
                carryAction.Id != CombatWeaponId.Crowbar && !BodyDamage.CanUseLeftHand ||
                State.IsDefeated || IsKnockedDown || IsRagdollActive || State.Phase != MeleePhase.Ready ||
                (ImpactMotion?.IsActive ?? false) || (contextual
                    ? !isActiveAndEnabled || !hero.CanAcquireClip(this) || IsRestrained ||
                        (interaction.IsActive && !interaction.OwnsStationaryAction(externalOwner))
                    : !IsAvailable)))
            { CancelWeaponCarry(); return; }
            if (!IsSwitchingWeapon) { TryBeginPendingWeaponCarry(); return; }
            if (carryTerminalFrame >= 0)
            {
                if (Time.frameCount <= carryTerminalFrame) return;
                bool drew = carryDraw;
                JournalWeaponCarry("complete", carryAction);
                carryAction = null;
                UpdateConcealedEquipment();
                if (drew)
                {
                    ReleaseStandingPresentation();
                    freeLocomotionReleased = !NeedsCombatPresentation;
                }
                else ReleasePresentation(preservePresentedPose: true);
                CombatWeaponCarryAssetProvider.SetJacketAccess(hero.Registry, 0f);
                if (!drew && requestedCarry.HasValue)
                {
                    CarriedWeaponRecord target = FindCarriedWeapon(requestedCarry.Value);
                    if (target != null && target.Location == CombatWeaponCarryLocation.Stowed)
                    { BeginWeaponCarryPhase(target, true); return; }
                }
                if (drew && requestedCarry == activeCarry.Id) requestedCarry = null;
                TryBeginPendingWeaponCarry();
                return;
            }
            if (carrySettling)
            {
                carrySettleElapsed = Mathf.Min(CarrySettleSeconds, carrySettleElapsed + seconds);
                hero.SetOwnedRecoveryPoseClock(this, carrySettleElapsed);
                if (carrySettleElapsed < CarrySettleSeconds) return;
                carrySettling = false; CancelPoseBlend();
                return;
            }
            float duration = CarryPhaseDuration(carryAction.Id, carryDraw);
            float next = Mathf.Min(duration, carryElapsed + seconds);
            if (carryAction.Id == CombatWeaponId.Shotgun && carryDraw)
            {
                while (shotgunDrawStage < 3)
                {
                    float contact = CombatWeaponCarryAssetProvider.ShotgunDrawTransferSeconds(shotgunDrawStage + 1) / CarryPlaybackSpeed;
                    if (next + .000001f < contact) break;
                    carryElapsed = contact;
                    PresentWeaponCarry();
                    PlaceShotgunDrawStage(++shotgunDrawStage);
                    if (shotgunDrawStage == 1) RetroAudio.PlayAt(RetroSfxId.Sling, carryAction.Model.transform.position);
                }
                carryElapsed = next;
                if (next + .000001f >= duration) carryTerminalFrame = Time.frameCount;
                return;
            }
            float transfer = duration * CombatWeaponCarryAssetProvider.TransferNormalizedTime(carryAction.Id, carryDraw);
            if (!carryTransferred && next + .000001f >= transfer)
            {
                carryElapsed = transfer;
                PresentWeaponCarry();
                if (carryDraw)
                {
                    PlaceCarriedWeaponInHand(carryAction);
                    carryAction.Location = CombatWeaponCarryLocation.Held; weaponDropped = false;
                }
                else
                {
                    carryAction.HeldPhysics?.DisableHeld();
                    CombatWeaponCarryAssetProvider.PlaceOnMount(carryAction.Model, carryAction.Mount.WeaponDock);
                    carryAction.Location = CombatWeaponCarryLocation.Stowed; weaponDropped = true;
                    ResetWeaponContacts();
                }
                carryTransferred = true;
                RetroAudio.PlayAt(carryAction.Id switch
                {
                    CombatWeaponId.Pistol => RetroSfxId.Holster,
                    CombatWeaponId.Shotgun => RetroSfxId.Sling,
                    _ => RetroSfxId.BarDraw
                }, carryAction.Model.transform.position, carryDraw ? 1f : .8f);
                JournalWeaponCarry("transfer", carryAction);
                UpdateConcealedEquipment();
            }
            carryElapsed = next;
            if (next + .000001f >= duration) carryTerminalFrame = Time.frameCount;
        }

        private void PlaceShotgunDrawStage(int stage)
        {
            CombatWeaponCarryBindings.Slot slot = carryAction.Mount.Binding;
            if (stage == 1)
                CombatWeaponCarryAssetProvider.PlaceInTransferHand(carryAction.Model, hero.Registry.Anchors.RightGrip,
                    slot.PushHandLocalPosition, slot.PushHandLocalRotation);
            else if (stage == 2)
                CombatWeaponCarryAssetProvider.PlaceInTransferHand(carryAction.Model, hero.Registry.Anchors.LeftGrip,
                    slot.CatchHandLocalPosition, slot.CatchHandLocalRotation);
            else PlaceCarriedWeaponInHand(carryAction);
            carryAction.Location = CombatWeaponCarryLocation.Held;
            weaponDropped = false;
            carryTransferred = true;
            JournalWeaponCarry("transfer", carryAction, stage: stage);
        }

        private bool PresentWeaponCarry()
        {
            if (!IsSwitchingWeapon || hero == null || IsRagdollActive || State.IsDefeated) return false;
            using var profile = WeaponCarryPresentMarker.Auto();
            AnimationClip clip = carryAction.CarryClips[carryDraw ? 1 : 0];
            if (!hero.OwnsClip(this) && !hero.TryAcquireClip(this, clip.name)) return false;
            hero.SetOwnedClipLocomotion(this, true);
            hero.SampleOwnedClip(this, WeaponCarryActionProgress);
            hero.ClearCombatFirearm(this); hero.ClearCombatSupportGrip(this);
            bool shotgunDraw = carryAction.Id == CombatWeaponId.Shotgun && carryDraw;
            handPose.SetGrip(false, shotgunDraw ? CombatWeaponCarryAssetProvider.ShotgunDrawHandClosure(false,
                WeaponCarryActionProgress) : HasWeaponInHand ? 1f : 0f,
                HasWeaponInHand && carryAction.Id == CombatWeaponId.Pistol ? NpcHandGripKind.Pistol : NpcHandGripKind.Cylindrical);
            handPose.SetGrip(true, shotgunDraw ? CombatWeaponCarryAssetProvider.ShotgunDrawHandClosure(true,
                WeaponCarryActionProgress) : carryAction.Id == CombatWeaponId.Shotgun ? .55f *
                CombatWeaponCarryAssetProvider.SlingLeftHandAmount(carryDraw, WeaponCarryActionProgress) : 0f);
            CombatWeaponCarryAssetProvider.SetJacketAccess(hero.Registry,
                CombatWeaponCarryAssetProvider.JacketAccessAmount(carryAction.Id, carryDraw, WeaponCarryActionProgress));
            motor.ReleaseMovementConstraint(this);
            motor.SetOwnedMovementConstraint(this, 1f, 1f, sprintBlocked: true);
            hero.ReapplyLatePresentationPose();
            BindHeldCrowbarPose();
            CommitHeldCrowbarBodyPose();
            hero.RememberOwnedRecoveryPose(this, poseClock);
            RefreshShotgunSling();
            return true;
        }

        private bool CancelWeaponCarry(bool retainPose = false)
        {
            ReleaseDoorWeaponStowDriver();
            requestedCarry = null;
            requestedStow = false;
            bool lifecycle = resettingCarry || disposingCarry;
            if (lifecycle) ClearInterruptedShotgunDraw();
            if (!IsSwitchingWeapon) return WeaponCarryRecoveryPending;
            bool retainTransientHold = carryAction.Id == CombatWeaponId.Shotgun && carryDraw &&
                shotgunDrawStage > 0 && shotgunDrawStage < 3 && !lifecycle;
            JournalWeaponCarry("cancel", carryAction, resettingCarry || disposingCarry ? "lifecycle" : "interrupted");
            if (retainTransientHold)
            {
                interruptedShotgunDraw = carryAction;
                interruptedShotgunElapsed = carryElapsed;
                interruptedShotgunStage = shotgunDrawStage;
            }
            carryAction = null; carryTerminalFrame = -1;
            if (!lifecycle) UpdateConcealedEquipment();
            // Keep the actual push/catch attachment through the injury. The
            // interrupted draw resumes from this contact after ordinary body
            // recovery; keeping it separate lets knockdown own its own clock.
            // Disable releases presentation leases, retaining only this bounded
            // contact intent for re-enable. Reset and disposal clear it above.
            if (hero != null) CombatWeaponCarryAssetProvider.SetJacketAccess(hero.Registry, 0f);
            motor?.ReleaseMovementConstraint(this);
            if (!retainPose) ReleasePresentation(preservePresentedPose: true);
            return retainTransientHold;
        }

        private void ResetWeaponCarry()
        {
            if (carriedWeapons == null) return;
            doorAmbushWeaponRestorePending = false;
            if (doorWeaponStowSnapshot != null && doorWeaponStowSnapshot.RestorePending)
            {
                doorWeaponStowSnapshot.RestorePending = false;
                doorWeaponStowSnapshot.Record = null; doorWeaponStowSnapshot.Parent = null;
            }
            resettingCarry = true;
            CancelWeaponCarry(); projectileSequence = 0;
            foreach (CarriedWeaponRecord record in carriedWeapons)
            {
                if (record == null) continue;
                record.Model.GetComponent<CombatDroppedWeaponPickup>()?.CancelPickup();
                record.HeldPhysics?.ResetWeapon();
                if (!record.Body.isKinematic) record.Body.linearVelocity = record.Body.angularVelocity = Vector3.zero;
                record.Body.isKinematic = true; record.Body.useGravity = record.Body.detectCollisions = false;
                record.Body.interpolation = RigidbodyInterpolation.None;
                SetCarriedBodyCollisionIgnored(record, false);
                record.Firearm?.Reset(); record.Location = CombatWeaponCarryLocation.Stowed;
                UpdateStowedWeaponMechanics(record);
                record.Model.SetActive(true);
                CombatWeaponCarryAssetProvider.PlaceOnMount(record.Model, record.Mount.WeaponDock);
            }
            BindCarriedWeapon(FindCarriedWeapon(LoadoutSelection.InitialHeld));
            if (!initiallyStowedCarry)
            {
                activeCarry.Location = CombatWeaponCarryLocation.Held; weaponDropped = false;
                PlaceCarriedWeaponInHand(activeCarry);
            }
            pistolHandMagazine?.SetActive(false); shotgunHandShell?.SetActive(false);
            resettingCarry = false;
            RefreshShotgunSling();
        }

        private void UpdateStowedWeaponMechanics(CarriedWeaponRecord record)
        {
            if (record.Id == CombatWeaponId.Pistol && record.Firearm is PistolState pistol && pistolSlide != null)
            {
                pistolSlide.position = record.Model.transform.TransformPoint(pistolSlideRestPosition -
                    Vector3.forward * (PistolSlideTravel * pistol.SlideBack));
                pistolMountedMagazine.gameObject.SetActive(pistol.MagazineAttached);
            }
            else if (record.Id == CombatWeaponId.Shotgun && record.Firearm is ShotgunState shotgun && shotgunHinge != null)
            {
                shotgunHinge.localRotation = shotgunHingeRest * Quaternion.AngleAxis(48f * shotgun.BreakOpen01, Vector3.right);
                for (int i = 0; i < 2; i++) shotgunShells[i].gameObject.SetActive(shotgun.ChamberLoaded(i) || shotgun.ChamberSpent(i));
            }
            if (record.Flash != null) record.Flash.gameObject.SetActive(false);
        }

        internal void SetCarriedEquipmentActive(bool active)
        {
            if (carriedWeapons == null) return;
            foreach (CarriedWeaponRecord record in carriedWeapons)
            {
                if (record == null) continue;
                record.Model.SetActive(active);
                record.Mount.Root.SetActive(active);
            }
            UpdateConcealedEquipment();
        }

        private void OnEnable()
        {
            CombatCorpseTraversal.RegisterActor(this);
            if (carriedWeapons == null || hero == null) return;
            RegisterWeaponEquipment(hero.Registry.GetComponent<PlayerEquipmentContacts>());
            UpdateConcealedEquipment();
        }

        private void RegisterWeaponEquipment(PlayerEquipmentContacts equipment)
        {
            if (equipment == null) return;
            // Concealed chest gear does not drive jacket cloth. The authored
            // hand opens the coat; no inflated collision envelope is needed.
            CarriedWeaponRecord pistol = FindCarriedWeapon(CombatWeaponId.Pistol);
            CarriedWeaponRecord crowbar = FindCarriedWeapon(CombatWeaponId.Crowbar);
            // The concealed bar is parented under its excluded dock. Once it
            // enters the palm it participates in equipment contacts normally.
            equipment.Register(this, new[] { pistol?.Model.transform, pistol?.Mount.Root.transform,
                    crowbar?.Mount.Root.transform },
                carriedWeapons[0]?.Model, carriedWeapons[1]?.Model, carriedWeapons[2]?.Model,
                carriedWeapons[0]?.Mount.Root, carriedWeapons[1]?.Mount.Root, carriedWeapons[2]?.Mount.Root);
        }

        // A passive weapon uses the same record and ammunition. It cannot attack or
        // participate in the right-hand combat simulation while carried by the left.
        private CarriedWeaponRecord passiveCarry;
        internal Transform TakePassiveWeapon(CombatWeaponId id)
        {
            var record = FindCarriedWeapon(id);
            if (passiveCarry != null || record == null || IsSwitchingWeapon || id == CombatWeaponId.Shotgun ||
                record.Location == CombatWeaponCarryLocation.Dropped) return null;
            if (record.Location == CombatWeaponCarryLocation.Held)
            {
                if (!CanStartWeaponCarry || activeCarry != record) return null;
                EndPistolAction();
                record.HeldPhysics?.DisableHeld();
                requestedCarry = null;
                requestedStow = false;
                record.Location = CombatWeaponCarryLocation.Stowed;
                weaponDropped = true;
                ResetWeaponContacts();
                ReleasePresentation(preservePresentedPose: true);
            }
            passiveCarry = record;
            record.Model.transform.SetParent(transform, true);
            UpdateConcealedEquipment();
            return record.Model.transform;
        }

        // Borrow the same non-firing record as the off hand. Never bind it to combat input.
        internal bool PresentRehearsalGrip(float raised, float reach, float lift, float tremor)
        {
            if (passiveCarry == null || passiveCarry.Id != CombatWeaponId.Pistol || !passiveCarry.Model) return false;
            handPose.SetGrip(false, 1f, NpcHandGripKind.Pistol);
            if (raised > 0f)
            {
                Transform shoulder = pistolArmBones[0], elbow = pistolArmBones[1], hand = pistolArmBones[2];
                Vector3 forward = Quaternion.AngleAxis(tremor - 2f, transform.right) * transform.forward;
                Vector3 centre = shoulder.position + forward * reach - transform.right * .045f +
                    transform.up * (lift - .09f);
                Pose socket = handPose.GetSocketPose(false, centre, Vector3.Cross(forward, transform.right),
                    -transform.right);
                Vector3 offset = Quaternion.Inverse(hand.rotation) * (passiveCarry.Grip.position - hand.position);
                Vector3 wrist = socket.position - socket.rotation * offset;
                Vector3 hint = shoulder.position + transform.right * .17f - transform.up * .3f;
                LimbTwoBoneIk.Solve(shoulder, elbow, hand, Vector3.Lerp(hand.position, wrist, raised),
                    Quaternion.Slerp(hand.rotation, socket.rotation, raised),
                    Vector3.Lerp(elbow.position, hint, raised), 1f, .989f, true);
            }
            PlaceCarriedWeaponInHand(passiveCarry);
            CommitPassiveWeaponPose();
            return true;
        }

        internal void CommitPassiveWeaponPose()
        {
            if (passiveCarry == null || !passiveCarry.Body || !passiveCarry.Body.isKinematic) return;
            passiveCarry.Body.position = passiveCarry.Model.transform.position;
            passiveCarry.Body.rotation = passiveCarry.Model.transform.rotation;
        }

        internal void BindPairedPistolGrip()
        {
            if (!IsPistol || !HasWeaponInHand || IsSwitchingWeapon || IsRagdollActive ||
                IsBodyGrounded || weaponDropped || !Weapon || !weaponGrip || Firearm.ReloadPending) return;
            handPose.SetGrip(false, 1f, NpcHandGripKind.Pistol);
            CombatPistolAssetProvider.PlacePistol(Weapon, weaponGrip, handPose);
            weaponBody.position = Weapon.transform.position;
            weaponBody.rotation = Weapon.transform.rotation;
        }

        internal void ReleaseRehearsalGrip()
        {
            if (handPose) handPose.SetGrip(false, 0f);
            ReturnPassiveWeapon();
        }

        internal void ReturnPassiveWeapon()
        {
            if (passiveCarry == null) return;
            var record = passiveCarry;
            passiveCarry = null;
            if (!record.Model || !record.Mount.WeaponDock) return;
            CombatWeaponCarryAssetProvider.PlaceOnMount(record.Model, record.Mount.WeaponDock);
            UpdateConcealedEquipment();
        }

        internal void UpdateConcealedEquipment()
        {
            CarriedWeaponRecord crowbar = FindCarriedWeapon(CombatWeaponId.Crowbar);
            if (crowbar != null)
            {
                SetConcealedRendering(crowbar.ModelRenderers, crowbar.ModelForcedOff,
                    crowbar != passiveCarry && crowbar.Location == CombatWeaponCarryLocation.Stowed);
                SetConcealedRendering(crowbar.MountRenderers, crowbar.MountForcedOff, true);
            }
            CarriedWeaponRecord pistol = FindCarriedWeapon(CombatWeaponId.Pistol);
            if (pistol == null || hero == null) return;
            if (!carryWardrobe) carryWardrobe = hero.Registry.GetComponentInParent<PlayerWardrobe>() ??
                hero.Registry.GetComponentInChildren<PlayerWardrobe>();
            // Keep the rig through both handoffs. The left hand borrows a
            // stowed record, while an inventory-only pistol stays off bare skin.
            bool shirt = carryWardrobe && carryWardrobe.GetEquippedItem("shirt") != null;
            bool wearing = GameSessionState.PistolBeltWorn || !initiallyStowedCarry ||
                pistol == carryAction || pistol == passiveCarry ||
                pistol.Location == CombatWeaponCarryLocation.Held;
            bool showHolster = (shirt || wearing) && hero.FittingWeight <= 0f && carryWardrobe &&
                !carryWardrobe.HasAppearanceLease && carryWardrobe.GetEquippedItem("jacket") == null;
            if (showHolster) pistol.Mount.SetShirtFit(shirt);
            SetConcealedRendering(pistol.ModelRenderers, pistol.ModelForcedOff,
                !showHolster && pistol != passiveCarry && pistol.Location == CombatWeaponCarryLocation.Stowed);
            SetConcealedRendering(pistol.MountRenderers, pistol.MountForcedOff, !showHolster);
        }

        private static bool[] CaptureForcedRendering(Renderer[] renderers)
        {
            var original = new bool[renderers.Length];
            for (int i = 0; i < original.Length; i++) original[i] = renderers[i].forceRenderingOff;
            return original;
        }

        private static void SetConcealedRendering(Renderer[] renderers, bool[] original, bool concealed)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].forceRenderingOff = concealed || original[i];
        }

        private void SetCarriedBodyCollisionIgnored(CarriedWeaponRecord record, bool ignore)
        {
            if (record.Id == CombatWeaponId.Crowbar || Ragdoll == null) return;
            foreach (Collider shape in record.Model.GetComponentsInChildren<Collider>(true))
                foreach (var anatomical in Ragdoll.PhysicsController.AnatomicalColliders)
                    if (shape != null && anatomical.Key != null) Physics.IgnoreCollision(shape, anatomical.Key, ignore);
        }

        private void DisposeWeaponCarry()
        {
            if (carriedWeapons == null || disposingCarry) return;
            disposingCarry = true; CancelWeaponCarry();
            UnregisterWeaponEquipment();
            foreach (CarriedWeaponRecord record in carriedWeapons)
            {
                if (record == null) continue;
                SetConcealedRendering(record.ModelRenderers, record.ModelForcedOff, false);
                SetConcealedRendering(record.MountRenderers, record.MountForcedOff, false);
                if (record.Model != null) record.Model.GetComponent<CombatDroppedWeaponPickup>()?.CancelPickup();
                record.Constraint?.Dispose(); record.HeldPhysics?.Dispose();
                if (record.HeldPhysics != null) Destroy(record.HeldPhysics);
                if (record.Model != null && record.Location == CombatWeaponCarryLocation.Dropped) Destroy(record.Model);
            }
            heldWeaponPhysics = null; weaponConstraint = null;
            carriedWeapons = null;
        }

        private void UnregisterWeaponEquipment()
        {
            FindCarriedWeapon(CombatWeaponId.Shotgun)?.Sling?.ReleaseContacts();
            if (hero != null && hero.Registry != null)
                hero.Registry.GetComponent<PlayerEquipmentContacts>()?.Unregister(this);
        }

        private void RefreshShotgunSling()
        {
            UpdateConcealedEquipment();
            FindCarriedWeapon(CombatWeaponId.Shotgun)?.Sling?.RequestPresent();
        }
    }
}
