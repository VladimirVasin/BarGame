using UnityEngine;

namespace BarPromenade
{
    /// <summary>A stationary, reversible upper-body performance on the live bathroom rig.</summary>
    [DefaultExecutionOrder(260)]
    [DisallowMultipleComponent]
    public sealed class HomeMirrorRehearsal : HomeBathroomSceneInteraction
    {
        private const CombatWeaponId Pistol = CombatWeaponId.Pistol;
        private static readonly string Draw = CombatWeaponCarryAssetProvider.ClipName(Pistol, true);
        private static readonly string Stow = CombatWeaponCarryAssetProvider.ClipName(Pistol, false);
        private static readonly float Contact = CombatWeaponCarryAssetProvider.TransferNormalizedTime(Pistol, true);
        private static readonly Vector3 Entry = new Vector3(2.075f, 0f, 2.70f);
        private const float EntrySeconds = 2.4f;
        private PlayerCrowbarCombatController weapons;
        private PlayerWardrobe wardrobe;
        private Player3DCharacterPresentation visual;
        private HomeBrushingFirstPersonView view;
        private CombatActor actor;
        private Transform head, spine;
        private NpcHandPose reflectedHands;
        private string armClip;
        private bool playing, returning, borrowed, terminalPresented, clothPlayed;
        // 0 = standing, 1 = pistol at rest, 2 = raised. Reversal preserves the current contact.
        private float motion, hold, departure, hesitation;
        private int variant;

        public override string PromptKey => "interaction.mirror_rehearse";
        protected override string StopPromptKey => "interaction.mirror_finish";
        protected override Vector3 CameraLocalPosition => Entry + Vector3.up * 1.7f;
        protected override Vector3 CameraLocalLookAt => CameraLocalPosition + Vector3.forward;
        protected override float CameraFieldOfView => 35f - 3f * Raised;
        protected override float CameraBlend => Ease(SceneElapsed / 1.35f) * (1f - Ease(departure));
        protected override float CameraDriftWeight => 0f;
        protected override bool WalkOutBackward => true;
        protected override bool SceneCompleted => terminalPresented;
        protected override bool StopPromptVisible => playing && SceneElapsed >= EntrySeconds;
        private float Raised => Ease(motion - 1f);
        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

        internal void Initialize(HomeInteriorRoot home)
        {
            InitializeScene(home, Entry, Quaternion.identity, new Vector3(2.075f, 0f, 2.46f),
                Quaternion.identity, home.TeethBrushing.InteractionPosition);
            visual = home.Player.Visual as Player3DCharacterPresentation;
            weapons = home.Player.GameObject.GetComponent<PlayerCrowbarCombatController>();
            if (visual) wardrobe = visual.Registry.GetComponent<PlayerWardrobe>();
        }

        private bool OutfitReady => wardrobe && !wardrobe.HasAppearanceLease && visual.FittingWeight <= 0f &&
            wardrobe.GetEquippedItem("jacket") == null &&
            (GameSessionState.PistolBeltWorn || wardrobe.GetEquippedItem("shirt") != null);

        public override bool CanInteract(PlayerInteractor interactor)
        {
            if (!base.CanInteract(interactor) || GameInputDevice.UsingGamepad || !weapons || !visual ||
                !Home.BathroomMirror || !Home.BathroomMirror.HasTwin || !Home.BathroomMirror.IsActive || !OutfitReady ||
                !GameSessionState.HasInventoryItem(InventoryItemId.CombatPistol)) return false;
            var candidate = weapons.Actor;
            return candidate && candidate.isActiveAndEnabled && !candidate.HasWeaponInHand &&
                !candidate.IsSwitchingWeapon && !candidate.CarryingInLeft && !candidate.LoadingLastCartridge &&
                candidate.BodyDamage.CanUseRightHand &&
                candidate.CarriedWeapon(Pistol) && candidate.CarriedWeaponLocation(Pistol) == CombatWeaponCarryLocation.Stowed &&
                candidate.CarriedWeapon(Pistol).transform.parent == candidate.CarryMount(Pistol) &&
                visual.CanAcquireClip(this);
        }

        protected override bool PrepareScene()
        {
            actor = weapons.Actor;
            if (!visual.HasClip(Draw) || !visual.HasClip(Stow) ||
                !visual.Registry.TryGetPart(Player3DAnatomicalPart.Head, out var part)) return false;
            reflectedHands = Home.BathroomMirror.Twin.GetComponent<NpcHandPose>();
            head = part.Bone;
            spine = visual.Registry.Anchors.Spine;
            if (!view) view = gameObject.AddComponent<HomeBrushingFirstPersonView>();
            return head && spine && reflectedHands && view.Initialize(Home);
        }

        protected override void OnSceneBegin()
        {
            if (!actor || !OutfitReady || !visual.TryAcquireClip(this, "Idle") ||
                !visual.TrySetContextualFacialExpression(this, PlayerFacialExpression.Watchful))
            {
                CancelScene();
                return;
            }
            view.Begin();
            GameCursor.Capture(this, CursorLockMode.Locked, false);
            playing = true;
            variant = -1;
            motion = hold = departure = hesitation = 0f;
            returning = clothPlayed = terminalPresented = false;
        }

        protected override void OnSceneAdvance(float dt)
        {
            if (dt <= 0f || !GameCursor.ApplicationFocused) return;
            if (SceneElapsed < EntrySeconds) return;
            if (!clothPlayed)
            {
                clothPlayed = true;
                RetroAudio.PlayAt(RetroSfxId.Sling, spine.position);
                if (wardrobe.GetEquippedItem("shirt") != null)
                    RetroAudio.PlayAt(RetroSfxId.FittingCloth, spine.position);
            }

            if (StopQueued || GameInput.RehearseLowerPressed && motion > 0f) returning = true;
            if (returning)
            {
                motion = Mathf.MoveTowards(motion, 0f, dt / (motion > 1f ? .76f : 1.7f));
                if (motion > 0f) return;
                if (StopQueued) departure = Mathf.Min(1f, departure + dt / 1.1f);
                else returning = false;
                return;
            }

            if (motion == 0f)
            {
                if (!GameInput.RehearseDrawPressed) return;
                variant = (variant + 1) % 3;
                hesitation = variant == 0 ? .48f : 0f;
                hold = 0f;
            }
            if (motion < 1f)
            {
                // First reach falters just before contact. The second is hurried, the third deliberate.
                if (motion >= Contact * .78f && hesitation > 0f) hesitation -= dt;
                else motion = Mathf.Min(1f, motion + dt / (variant == 1 ? 1.15f : 1.85f));
            }
            else if (motion < 2f)
            {
                motion = Mathf.Min(2f, motion + dt / (variant == 1 ? .48f : variant == 2 ? 1.35f : .85f));
                if (motion == 2f) RetroAudio.PlayAt(RetroSfxId.DeepBreath, head.position);
            }
            else
            {
                hold += dt;
                if (hold >= (variant == 2 ? 3.6f : 2.6f)) returning = true;
            }
        }

        protected override void OnScenePresentation(float dt)
        {
            if (!playing) return;
            if (!actor || !actor.isActiveAndEnabled || !visual || !visual.OwnsClip(this) || !OutfitReady ||
                !Home.BathroomMirror.IsActive || !GameSessionState.HasInventoryItem(InventoryItemId.CombatPistol))
            {
                CancelScene();
                return;
            }

            float t = SceneElapsed;
            // Brush the strap with the first part of the authored reach, stopping short of extraction.
            float adjust = Ease((t - 1.25f) / .58f) * (1f - Ease((t - 1.9f) / .5f));
            float sample = Mathf.Max(motion, adjust * Contact * .88f);
            string clip = returning ? Stow : Draw;
            // Only the right clavicle and its descendants may follow the carry bank.
            // Hold its rest endpoint while the wrist rises. The left arm stays on Idle.
            float progress = Mathf.Clamp01(sample);
            if (returning) progress = 1f - progress;
            if (armClip != clip)
            {
                if (!visual.TryAcquireEquipmentPose(this, clip, rightArmOnly: true)) { CancelScene(); return; }
                armClip = clip;
            }
            if (!visual.SampleEquipmentPose(this, progress * CombatWeaponCarryAssetProvider.PhaseDuration(Pistol, !returning)))
            {
                CancelScene();
                return;
            }

            float weight = CameraBlend;
            float raised = Raised;
            float breath = Mathf.Sin(t * 1.9f);
            float tremor = raised * (variant == 1 ? 1.35f : .68f) *
                (Mathf.Sin(t * 27f) + .45f * Mathf.Sin(t * 43f));
            float turn = (variant == 2 ? -5f : 3f) * raised + 2f * adjust;
            float sway = Mathf.Sin(t * 1.15f) * (1f - raised);
            spine.rotation = Home.transform.rotation * Quaternion.Euler(
                weight * (.7f * breath + tremor), weight * (turn + .35f * tremor), weight * sway) *
                Quaternion.Inverse(Home.transform.rotation) * spine.rotation;
            head.rotation = Quaternion.Euler(-weight * tremor, -weight * turn, -weight * sway) * head.rotation;

            if (motion >= Contact && !borrowed)
            {
                if (!actor.TakePassiveWeapon(Pistol)) { CancelScene(); return; }
                borrowed = true;
                // Finger closure is a mesh blend shape, outside the mirror's bone copy.
                reflectedHands.SetGrip(false, 1f, NpcHandGripKind.Pistol);
                RetroAudio.PlayAt(RetroSfxId.Holster, spine.position);
            }
            if (motion < Contact && borrowed)
            {
                ReturnPistol();
                RetroAudio.PlayAt(RetroSfxId.Holster, spine.position);
            }
            if (borrowed && !actor.PresentRehearsalGrip(raised, variant == 1 ? .56f : .49f,
                (variant == 2 ? .035f : -.025f) + .006f * breath, tremor)) { CancelScene(); return; }

            float blink = Mathf.Repeat(t + 1.1f, 3.85f);
            visual.TrySetContextualFacialExpression(this, blink < .10f ? PlayerFacialExpression.ClosedBlink :
                raised > .45f ? PlayerFacialExpression.Tense : PlayerFacialExpression.Watchful);
            view.PresentMirror(weight, .22f - .09f * raised, -.7f * raised + .3f * sway);
            if (departure >= 1f)
            {
                ReleasePose();
                terminalPresented = true;
            }
        }

        protected override bool TryGetSceneCamera(out Vector3 position, out Quaternion rotation)
        {
            position = view.Position;
            rotation = view.Rotation;
            return true;
        }

        private void ReturnPistol()
        {
            if (borrowed && actor) actor.ReleaseRehearsalGrip();
            if (borrowed && reflectedHands) reflectedHands.SetGrip(false, 0f);
            borrowed = false;
        }

        private void ReleasePose()
        {
            playing = false;
            armClip = null;
            ReturnPistol();
            if (visual)
            {
                visual.ReleaseContextualFacialExpression(this);
                visual.ReleaseEquipmentPose(this);
                visual.ReleaseOwnedClip(this);
            }
            view?.End();
        }

        protected override bool OnRequestStop() => true;
        protected override void OnSceneCommit() { }
        protected override void OnSceneRestore()
        {
            ReleasePose();
            GameCursor.Release(this);
        }
    }
}
