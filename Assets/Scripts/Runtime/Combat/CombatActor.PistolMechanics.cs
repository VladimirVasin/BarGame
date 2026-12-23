using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CombatActor
    {
        internal const float PistolSlideTravel = .038f;
        internal Transform PistolEjectionPort { get; private set; }
        internal Transform PistolSlidePull { get; private set; }
        internal Transform PistolMagazineSeat { get; private set; }
        internal float PistolSlideBack => Pistol?.SlideBack ?? 0f;
        internal bool PistolMagazineSeated => Pistol != null && Pistol.MagazineAttached;
        internal bool PistolMagazineInHand => BodyDamage.CanUseLeftHand && Pistol != null && Pistol.ReloadPending &&
            (PistolReloadSeconds >= .25f && PistolReloadSeconds < .75f ||
             PistolReloadSeconds >= .9f && PistolReloadSeconds < 1.3f);
        internal Transform PistolMagazineTransform => PistolMagazineInHand ? pistolHandMagazine?.transform : pistolMountedMagazine;
        private float PistolReloadSeconds => Mathf.Min(1.8f, Pistol.ReloadProgress * 1.8f + .000001f);
        private float pistolReloadSettleRemaining;
        private Transform pistolSlide, pistolMountedMagazine;
        private Vector3 pistolSlideRestPosition;
        private GameObject pistolHandMagazine;

        private Transform trigger;
        private Quaternion triggerRest;
        private SkinnedMeshRenderer triggerIndex;
        private int readyShape, pressedShape;
        internal float TriggerPressure { get; private set; }
        internal float TriggerContact { get; private set; }

        // Two additive shapes share the contact trajectory with the hinged trigger.
        // The underlying PistolGrip is still owned by the weapon, including during IK.
        internal void PoseTrigger(float contact, float pressure)
        {
            if (!trigger || !triggerIndex) return;
            TriggerContact = Mathf.Clamp01(contact);
            TriggerPressure = Mathf.Clamp(pressure, 0, TriggerContact);
            trigger.localRotation = triggerRest * Quaternion.AngleAxis(17f * TriggerPressure, Vector3.right);
            triggerIndex.SetBlendShapeWeight(readyShape, 100f * (TriggerContact - TriggerPressure));
            triggerIndex.SetBlendShapeWeight(pressedShape, 100f * TriggerPressure);
        }

        private void PresentTrigger()
        {
            if (!trigger || presentationFrozen || GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused) return;
            if (!IsPistol || weaponDropped || IsSwitchingWeapon || Pistol.ReloadPending ||
                State.IsDefeated || !BodyDamage.CanUseRightHand || interaction.IsActive)
            {
                if (TriggerContact > 0) PoseTrigger(0, 0);
                return;
            }
            float ready = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.34f, .96f, pistolVisualAimProgress));
            bool held = Pistol.AimRequested && GameInput.IsHeld(GameInputAction.MeleeAttack, GameInputContext.Gameplay);
            float pull = held ? TriggerPressure : Mathf.MoveTowards(TriggerPressure, 0, Time.deltaTime / .105f);
            if (ready > 0 || TriggerContact > 0) PoseTrigger(Mathf.Max(ready, pull), pull);
        }

        private void LateUpdate()
        {
            RestoreDeferredDoorAmbushFirearm();
            RestoreDeferredDoorAmbushWeaponStow();
            if (IsCrane)
            {
                if (CraneHookPhase == CombatCraneHookPhase.Released) PresentCraneCuff();
                SetCraneAudioFrozen(presentationFrozen || PauseMenuController.IsAnyPaused ||
                    !GameInput.CanRead(GameInputContext.Gameplay));
                return;
            }
            BindGroundedFirearm();
            PresentTrigger();
            // ReleaseWeapon opens both hands for the shared crowbar path. A
            // suspended exchange still has a real magazine in the other palm,
            // including while that hand belongs to the visible ragdoll.
            if (PistolMagazineInHand) handPose.SetGrip(true, .8f);
        }

        private void InitializePistolMechanics()
        {
            trigger = CombatPistolAssetProvider.FindAnchor(Weapon, "Trigger");
            triggerRest = trigger.localRotation;
            foreach (var hand in handPose.Hands)
                if (!hand.IsLeft)
                    foreach (var part in hand.Renderers)
                        if (part.name == "GEO_Finger0.R") triggerIndex = part;
            if (!triggerIndex ||
                (readyShape = CharacterJointDeformation.FindShape(triggerIndex.sharedMesh, "TriggerReady")) < 0 ||
                (pressedShape = CharacterJointDeformation.FindShape(triggerIndex.sharedMesh, "TriggerPressed")) < 0)
                throw new System.InvalidOperationException("Pistol requires the authored right index shapes.");
            pistolSlide = CombatPistolAssetProvider.FindAnchor(Weapon, "Slide");
            pistolSlideRestPosition = Weapon.transform.InverseTransformPoint(pistolSlide.position);
            pistolMountedMagazine = CombatPistolAssetProvider.FindAnchor(Weapon, "Magazine");
            PistolMagazineSeat = CombatPistolAssetProvider.FindAnchor(Weapon, "MagazineSeat");
            PistolEjectionPort = CombatPistolAssetProvider.FindAnchor(Weapon, "EjectionPort");
            PistolSlidePull = CombatPistolAssetProvider.FindAnchor(Weapon, "SlidePull");
            // Both copies share the authored asset/materials. The external copy
            // is reused at the belt, never allocated once per reload.
            pistolHandMagazine = CombatPistolAssetProvider.CreateMagazine(Weapon.transform);
            hero.RegisterAccessoryRenderers(pistolHandMagazine.GetComponentsInChildren<Renderer>(true));
            UpdatePistolMechanics();
        }

        private void UpdatePistolMechanics()
        {
            if (IsShotgun) { UpdateShotgunMechanics(); return; }
            if (Pistol == null || pistolSlide == null || Weapon == null) return;
            // The FBX root retains its unit factor. Move through the metric
            // wrapper instead of treating an imported localPosition as metres.
            PoseCartridgeSlide(Pistol.SlideBack);
            pistolMountedMagazine.gameObject.SetActive(Pistol.MagazineAttached);
            bool inHand = PistolMagazineInHand;
            if (inHand)
                CombatPistolAssetProvider.PlaceMagazineInHand(pistolHandMagazine, hero.Registry.Anchors.LeftGrip, handPose);
            pistolHandMagazine.SetActive(inHand);
        }

        private float PistolReloadGripWeight
        {
            get
            {
                float seconds = PistolReloadSeconds;
                if (seconds < .25f) return Mathf.Lerp(CombatPistolAssetProvider.SupportGripWeight, .8f, seconds / .25f);
                if (seconds < .75f || seconds >= .9f && seconds < 1.3f) return .8f;
                if (seconds >= 1.42f && seconds < 1.58f) return .6f;
                if (seconds >= 1.58f) return Mathf.Lerp(0f, CombatPistolAssetProvider.SupportGripWeight,
                    Mathf.SmoothStep(0f, 1f, (seconds - 1.58f) / .22f));
                return 0f;
            }
        }
    }
}
