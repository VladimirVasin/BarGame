using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    /// <summary>The bounded warehouse encounter, shared by the standalone test and the post-sleep route.</summary>
    [DefaultExecutionOrder(-40)]
    public sealed partial class CombatTestRoot : MonoBehaviour
    {
        private sealed class ArenaBounds : IWalkableArea
        {
            public bool Contains(Vector3 p, float radius = 0f) =>
                Mathf.Abs(p.x) <= 7.65f - radius && Mathf.Abs(p.z) <= 7.65f - radius;
            public Vector3 Constrain(Vector3 current, Vector3 desired, float radius)
            {
                desired.x = Mathf.Clamp(desired.x, -7.65f + radius, 7.65f - radius);
                desired.z = Mathf.Clamp(desired.z, -7.65f + radius, 7.65f - radius);
                return desired;
            }
        }

        private Vector3 heroSpawn, opponentSpawn;
        public const float SimulationStep = 1f / 120f;
        internal const int MaximumFrameSubsteps = 4;
        private static readonly ProfilerMarker SimulationMarker = new ProfilerMarker("BarPromenade.Combat.Simulation");
        private static readonly ProfilerMarker SimulationPoseMarker = new ProfilerMarker("BarPromenade.Combat.Pose");
        private static readonly ProfilerMarker SimulationCaptureMarker = new ProfilerMarker("BarPromenade.Combat.CapturePose");
        private static readonly ProfilerMarker SimulationContactMarker = new ProfilerMarker("BarPromenade.Combat.Contacts");
        private static readonly ProfilerMarker SimulationSyncMarker = new ProfilerMarker("BarPromenade.Combat.SyncTransforms");
        private static readonly ProfilerMarker SimulationEffectsMarker = new ProfilerMarker("BarPromenade.Combat.Effects");
        private static readonly ProfilerMarker PresentationMarker = new ProfilerMarker("BarPromenade.Combat.PresentEffects");
        /// <summary>Once the round has ended and the body has settled, the shoulder lock lets go.</summary>
        public const float RoundEndCameraReleaseSeconds = 1.5f;
        private double pendingSeconds, roundEndFreeze, roundEndElapsed;
        private int hitStopSubsteps;
        private bool roundCameraReleased;
        private bool finishedRoundInitialized;
        private GameObject opponentObject;
        private IWalkableArea arenaBounds;
        private Transform opponentChest, heroChest;
        private readonly List<CombatActor.Contact> pendingContacts = new List<CombatActor.Contact>(4);
        private readonly List<CombatActor.ShoveContact> pendingShoves = new List<CombatActor.ShoveContact>(2);
        private readonly List<CombatActor.KickContact> pendingKicks = new List<CombatActor.KickContact>(2);
        private GUIStyle small, button, controls;
        private static readonly string[] OpponentStyleHudKeys =
        { "combat.style.cautious", "combat.style.pressuring", "combat.style.patient" };
        private readonly HudCounterLabel heroHealthLabel = new HudCounterLabel("  ");
        private readonly HudCounterLabel heroStaminaLabel = new HudCounterLabel("  ");
        private readonly HudCounterLabel opponentHealthLabel = new HudCounterLabel("  ");
        private readonly HudCounterLabel opponentStaminaLabel = new HudCounterLabel("  ");
        private readonly HudCounterLabel endlessKillsLabel = new HudCounterLabel(": ");
        private string modeHudSource, modeHudText;

        // IMGUI calls presentation more than once per frame. LocalizationService
        // owns cached static values; compose numeric text only when its visible
        // value or source caption changes, including catalog replacement.
        private sealed class HudCounterLabel
        {
            private readonly string separator;
            private string source, text;
            private long value;
            internal HudCounterLabel(string separator) { this.separator = separator; }
            internal string Get(string caption, long next)
            {
                if (text == null || value != next || source != caption)
                { source = caption; value = next; text = caption + separator + next; }
                return text;
            }
        }

        private string ModeHudText()
        {
            string source = LocalizationService.Get(Sparring ? "combat.sparring" : "combat.target");
            if (modeHudText == null || modeHudSource != source)
            { modeHudSource = source; modeHudText = "Tab · " + source; }
            return modeHudText;
        }
        public bool IsInitialized { get; private set; }
        public bool IsStoryContinuation { get; private set; }
        private int storyWarehouseSeed;
        internal int CheckpointWarehouseSeed => IsStoryContinuation ? storyWarehouseSeed : WarehousePlan?.Seed ?? 0;
        public PlayerRuntime Player { get; private set; }
        public CombatActor Hero { get; private set; }
        public CombatActor Opponent { get; private set; }
        public CombatWeaponId HeroWeapon => Hero != null ? Hero.WeaponId : CombatWeaponId.Crowbar;
        public CombatLoadoutSelection LoadoutSelection => Hero.LoadoutSelection;
        public CombatProjectilePool Projectiles => Hero != null && Hero.IsShotgun ? shotgunProjectiles : pistolProjectiles;
        public CombatCasingPool Casings => Hero != null && Hero.IsShotgun ? shotgunCasings : pistolCasings;
        public PlayerCameraFollow CameraFollow { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }
        public CutscenePlaybackController Cutscenes { get; private set; }
        public WarehouseDoorAmbushScene DoorAmbush { get; private set; }
        public InventoryController Inventory { get; private set; }
        public InteractionPromptView Prompt { get; private set; }
        /// <summary>The finished round's `E` interaction over the settled body.</summary>
        public CombatTauntInteraction Taunt { get; private set; }
        public bool Sparring { get; private set; }
        public bool RoundFinished => Hero.State.IsDefeated ||
            !warehouseOpponentsCleared && Mode != CombatTestMode.Endless && Opponent.State.IsDefeated;
        public bool AutomaticSimulation { get; set; } = true;
        // Deterministic scenarios may drive explicit attacks while retaining the
        // real population simulation, contact resolution and physics lifecycle.
        internal bool AutomaticOpponentDecisions { get; set; } = true;
        /// <summary>Simulation seconds the duel spent frozen on contacts; tests subtract it from wall budgets.</summary>
        public float HitStopSecondsConsumed { get; private set; }
        public CombatSparkEffects SparkEffects { get; private set; }
        public CombatChestFlashlight Flashlight { get; private set; }
        private PlayerChestFlashlightController flashlightEquipment;
        internal long SimulationPoseTicks { get; private set; }
        internal long SimulationMovementTicks { get; private set; }
        internal long SimulationActorTicks { get; private set; }
        internal long SimulationPresentationTicks { get; private set; }
        internal long SimulationCaptureTicks { get; private set; }
        internal long SimulationFlightTicks { get; private set; }
        internal long SimulationEffectsTicks { get; private set; }
        internal long TotalSimulationTicks { get; private set; }
        // Monotonic diagnostic totals survive round resets. Child CPU scopes
        // are inclusive parts of TotalSimulationTicks, never independent costs.
        internal long SimulationContactTicks { get; private set; }
        internal long SimulationPhysicsSyncTicks { get; private set; }
        internal long SimulationSubsteps { get; private set; }
        internal long SimulationHitStopSubsteps { get; private set; }
        internal double SimulationDroppedSeconds { get; private set; }
        internal int FinishedRoundSubsteps { get; private set; }
        public bool RoundCameraReleased => roundCameraReleased;

        private void Start()
        {
            // Reapply after Single-load activation, when this scene owns RenderSettings.
            if (WarehousePlan != null) WarehouseArenaLighting.ApplyAmbient();
        }

        private void Awake()
        {
            GameLog.SetScene(gameObject.scene.name);
            CombatTestSelection selection = CombatTestStartService.ConsumeSelection();
            IsStoryContinuation = WarehouseStoryEntryService.TryConsume(out storyWarehouseSeed);
            if (IsStoryContinuation) selection = WarehouseStoryEntryService.Selection;
            Mode = selection.Mode;
            LaboratoryEnemy = laboratoryChoice = selection.LaboratoryEnemy;
            EncounterSettings = selection.EncounterSettings;
            Camera camera;
            if (!IsStoryContinuation && (IsLaboratory || UseLegacyArenaForTests))
            {
                camera = RuntimeSceneSetup.EnsureCityNight();
                RuntimeSceneSetup.EnsureLighting(new Color(.34f, .37f, .35f));
                if (RenderSettings.sun != null) RenderSettings.sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            }
            else camera = WarehouseArenaLighting.EnsureCamera();
            RetroAudioService.EnsureInstalled();
            CreateCombatLocation();
            AcquireWarehouseAcoustics();
            InitializeWarehouseAudio();
            var ui = new GameObject("Combat UI"); ui.transform.SetParent(transform, false);
            Prompt = ui.AddComponent<InteractionPromptView>();
            gameObject.AddComponent<PlayerClothPhysicsPolicy>().SetSimulationEnabled(false);
            Player = PlayerFactory.Create(transform, heroSpawn, camera, arenaBounds, Prompt);
            Hero = Player.GameObject.AddComponent<CombatActor>();
            if (Mode == CombatTestMode.Crane && WarehousePlan != null)
                heroSpawn = CraneGround + Vector3.back * 4.4f + Vector3.up * PlayerFactory.GroundedRootOffset;
            Sparring = true;
            Hero.InitializeHero(Player, selection.Loadout, initiallyStowed: IsStoryContinuation &&
                !ReadInventoryWeapon().HasValue);
            if (IsStoryContinuation)
            {
                GameSessionState.BindStreetVitals(Hero.State);
                GameSessionState.ApplyStoryPistolState(Hero);
            }
            SubscribeWeaponInventory();
            if (WarehousePlan != null)
            {
                flashlightEquipment = Player.GameObject.GetComponent<PlayerChestFlashlightController>();
                flashlightEquipment.SetWarehouseVisibility(true);
                if (!IsStoryContinuation)
                {
                    // The standalone test arena owns its test kit. A story
                    // arrival keeps only the lamp actually found and equipped.
                    if (!GameSessionState.HasInventoryItem(InventoryItemId.ChestFlashlight))
                        GameSessionState.TryAddInventoryItem(InventoryItemId.ChestFlashlight);
                    GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.ChestFlashlight, true);
                }
                Flashlight = flashlightEquipment.EnsureInitialized();
            }
            InitializeWeaponPools();
            InitializeAmmoPickups();
            CameraFollow = camera.GetComponent<PlayerCameraFollow>() ?? camera.gameObject.AddComponent<PlayerCameraFollow>();
            CameraFollow.Initialize(camera, Player.GameObject.transform, false);
            if (HasCraneOpponent) CameraFollow.ConfigureOrbitPitchLimits(-70f, 55f);
            if (WarehousePlan != null)
            {
                Inventory = ui.AddComponent<InventoryController>();
                Inventory.Initialize(Player, CameraFollow, null);
            }
            if (WarehousePlan != null) Hero.BindWarehouseTorsoLook(this);
            CreateCombatOpponents();
            PrepareRoomAttackSequence();
            InitializeDamageEffects();
            if (WarehousePlan != null && !IsLaboratory) CorpseDecay = new WarehouseCorpseDecay(this);
            SparkEffects = gameObject.AddComponent<CombatSparkEffects>();
            SparkEffects.Initialize(transform);
            SecondaryMotionBakeRuntime.Prewarm("stored-shotgun", "Idle");
            SecondaryMotionBakeRuntime.Prewarm("stored-shotgun", "PistolAim");
            Taunt = (IsLaboratory ? gameObject : opponentObject).AddComponent<CombatTauntInteraction>();
            Taunt.Initialize(this, arenaBounds);
            opponentChest = Opponent.Ragdoll.PhysicsController.ChestBody.transform;
            heroChest = Hero.Ragdoll.PhysicsController.ChestBody.transform;
            PauseMenu = ui.AddComponent<PauseMenuController>();
            PauseMenu.Initialize(Player, CameraFollow, null);
            if (WarehousePlan != null)
            {
                Cutscenes = ui.AddComponent<CutscenePlaybackController>();
                Cutscenes.Initialize(Player, CameraFollow, null, PauseMenu);
                CombatActor stagedCrane = CreatePreparedOpponent(0, CombatEnemyKind.Crane, 0, registerForCombat: false);
                stagedCrane.ResetActor(CraneGround, Vector3.forward);
                stagedCrane.ConfigureCraneSuspension(CraneGround, CraneGround + Vector3.up * 9.15f);
                stagedCrane.RetireOpponent();
                CombatActor existingSuspension = null;
                foreach (CombatActor actor in preparedOpponents) if (actor.IsCrane) { existingSuspension = actor; break; }
                DoorAmbush = ui.AddComponent<WarehouseDoorAmbushScene>();
                DoorAmbush.Initialize(this, stagedCrane, existingSuspension);
                RegisterWarehouseCutscenes();
                PauseMenu.BindCutscenes(Cutscenes);
            }
            IsInitialized = true;
            GameLog.BeforeShutdown += WriteMovementSummary;
            InitializeDuelJournal();
            PlaceRound(focusOpponent: Mode == CombatTestMode.Endless && !Hero.IsFirearm);
        }

        public void SetSparring(bool enabled)
        {
            if (!IsInitialized || Mode == CombatTestMode.Endless || !GameInput.CanRead(GameInputContext.Gameplay)) return;
            Sparring = enabled;
            PlaceRound(focusOpponent: !Hero.IsFirearm);
        }

        public void ResetRound()
        {
            if (!IsInitialized || !RoomAttackCinematicActive && !GameInput.CanRead(GameInputContext.Gameplay)) return;
            PlaceRound(focusOpponent: Mode == CombatTestMode.Standard || !Hero.IsFirearm);
        }

        private void PlaceRound(bool focusOpponent)
        {
            CorpseDecay?.Clear();
            Rendering.HawthornHealingPulse.Clear(CameraFollow != null ? CameraFollow.Camera : null);
            HawthornHealingAudio.Clear(CameraFollow != null ? CameraFollow.Camera : null);
            DoorAmbush?.ResetEpisode();
            CancelRoomAttackSequence();
            ClearOpponentAttackSuppression();
            ReleaseFreePistolAim();
            Hero.CancelPendingPistolShot("reset");
            EndJournalRound("reset");
            if (Mode == CombatTestMode.Endless) Sparring = true;
            ResetCombatAttackInput();
            ResetWeaponPools();
            BloodEffects?.ResetRound();
            HeadEffects?.ResetRound();
            BodyEffects?.ResetRound();
            SparkEffects?.ResetRound();
            Taunt?.ResetRound();
            if (IsStoryContinuation) GameSessionState.CaptureStoryPistolState(Hero);
            Hero.ResetActor(heroSpawn, Vector3.forward);
            if (IsStoryContinuation) GameSessionState.ApplyStoryPistolState(Hero);
            inventoryWeaponPending = IsStoryContinuation;
            observedHeldWeapon = HeldInventoryWeapon;
            ResetCombatOpponents();
            ResetAmmoPickups();
            Physics.SyncTransforms();
            opponentDelay = .8f;
            pendingSeconds = roundEndFreeze = roundEndElapsed = 0d;
            hitStopSubsteps = 0;
            HitStopSecondsConsumed = 0f;
            roundCameraReleased = false;
            finishedRoundInitialized = false;
            if (focusOpponent && (Mode == CombatTestMode.Standard || IsLaboratory) && WarehousePlan == null) LockOnOpponent();
            else
            {
                ClearFocusTracking();
                Hero.SetCombatFocused(false);
            }
            CameraFollow.Snap();
            SetDuelFrozen(false);
            BeginJournalRound();
            ResetHudPresentation();
        }

        /// <summary>The duel owns the shoulder camera and target-facing movement; a reset takes them back.</summary>
        private void LockOnOpponent()
        {
            if (!TryFocusOpponent())
                throw new InvalidOperationException("Combat requires its shoulder camera and target-facing movement.");
        }

        /// <summary>After the fall the camera returns to free look.</summary>
        private void ReleaseRoundCamera()
        {
            roundCameraReleased = true;
            ClearFocusTracking();
        }

        /// <summary>Hold both fighters on the frame of contact for a few simulation substeps.</summary>
        private void SetDuelFrozen(bool frozen)
        {
            Player.Motor.SetMovementTargetFrozen(this, frozen);
            Hero.SetPresentationFrozen(frozen);
            foreach (CombatActor actor in preparedOpponents) actor.SetPresentationFrozen(frozen);
            HeadEffects?.SetFrozen(frozen);
            BodyEffects?.SetFrozen(frozen);
        }

        private void RequestHitStop(int substeps)
        {
            // The paired scene owns contact timing while ordinary combat's
            // substep clock is suspended. Damage and wound effects still run.
            if (DoorAmbush != null && DoorAmbush.IsActive) return;
            if (RoundFinished)
            {
                // Later shots can strike the same terminal body. Their contact
                // pause belongs to the finished-round clock as well.
                roundEndFreeze = Math.Max(roundEndFreeze, Math.Max(hitStopSubsteps, substeps) * (double)SimulationStep);
                hitStopSubsteps = 0;
                SetDuelFrozen(roundEndFreeze > 0d);
                return;
            }
            hitStopSubsteps = Math.Max(hitStopSubsteps, substeps);
            SetDuelFrozen(hitStopSubsteps > 0);
        }

        /// <summary>Which side of the facing line the target stands on, −1 left / +1 right, or 0 inside
        /// the dead zone. Target-facing movement keeps a squared-up duel inside it; only a circling
        /// opponent moves the next swing's side.</summary>
        internal const float LateralCueDegrees = 15f;
        internal static int LateralBearing(CombatActor from, CombatActor to)
        {
            Vector3 axis = to.transform.position - from.transform.position;
            axis.y = 0f;
            if (axis.sqrMagnitude < .0001f) return 0;
            float angle = Vector3.SignedAngle(from.transform.forward, axis, Vector3.up);
            return angle < -LateralCueDegrees ? -1 : angle > LateralCueDegrees ? 1 : 0;
        }

        private void Update()
        {
            CorpseDecay?.SetPaused(!pistolApplicationFocused || PauseMenuController.IsAnyPaused ||
                GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning ||
                DoorAmbush != null && DoorAmbush.IsActive);
            if (IsInitialized && GameSessionState.BlackoutPending) AlcoholBlackout.Observe(Player.Motor, CameraFollow, null);
            BeginJournalFrame();
            if (!IsInitialized) return;
            UpdateHudInput();
            if (DoorAmbush != null && DoorAmbush.IsActive)
            {
                if (AutomaticSimulation && DoorAmbushCombatActive) AdvanceDoorAmbushCombat(Time.deltaTime);
                if (AutomaticHudPresentation) AdvanceHudPresentation(Time.unscaledDeltaTime);
                return;
            }
            if (AutomaticSimulation && (RoomAttackCinematicActive || UpdateCombatInput() || DebugFreeCamera.BlocksWorldInput))
            {
                TickFrame(Time.deltaTime);
                if (Hero.IsFirearm && !Hero.Firearm.AimRequested) ReleaseFreePistolAim();
            }
            if (AutomaticHudPresentation) AdvanceHudPresentation(Time.unscaledDeltaTime);
        }

        /// <summary>Drop excess wall time after a hitch instead of feeding an ever
        /// larger catch-up loop. The fractional step survives; both fighters still
        /// share every 120 Hz step. Explicit Tick calls retain their full duration.</summary>
        internal void TickFrame(float seconds)
        {
            if (duelJournal != null && seconds > MaximumFrameSubsteps * SimulationStep)
                duelJournal.Record(RoundFinished ? "post_round_time_discarded" : "time_discarded", f0: GameLog.Field("requested_seconds", seconds),
                    f1: GameLog.Field("discarded_seconds", seconds - MaximumFrameSubsteps * SimulationStep));
            float accepted = Mathf.Min(seconds, MaximumFrameSubsteps * SimulationStep);
            if (seconds > accepted) SimulationDroppedSeconds += seconds - accepted;
            Tick(accepted);
        }

        public void Tick(float seconds)
        {
            using var profile = SimulationMarker.Auto();
            long stamp = JournalStamp();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                TickCore(seconds);
                if (BloodEffects != null)
                {
                    long presentationStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    using (PresentationMarker.Auto()) BloodEffects.PresentEffects();
                    SimulationPresentationTicks += System.Diagnostics.Stopwatch.GetTimestamp() - presentationStart;
                }
            }
            finally
            {
                TotalSimulationTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
                JournalElapsed(stamp, ref journalSimulationTicks);
            }
        }

        private void TickCore(float seconds)
        {
            if (DoorAmbush != null && DoorAmbush.IsActive) return;
            if (!IsInitialized || !isActiveAndEnabled) return;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            CorpseDecay?.SetPaused(!pistolApplicationFocused || PauseMenuController.IsAnyPaused ||
                GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning);
            roomTableau?.SetSoundPaused(!pistolApplicationFocused || PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused);
            if (!pistolApplicationFocused) return;
            if (PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning) return;
            // Inspection owns player commands, never the world's combat/death clock.
            if (!RoomAttackCinematicActive && !DebugFreeCamera.BlocksWorldInput &&
                !GameInput.CanRead(GameInputContext.Gameplay)) return;
            AdvanceWarehouseCorpses(seconds);
            foreach (CombatActor actor in preparedOpponents)
                actor.BeginRoomAttackGameplayFrame();
            AdvanceRoomAttackSequence(seconds);
            AdvanceFinalRoomMimic();
            AmmoSpawns?.SetInteractionEnabled(!RoomAttackCinematicActive && !Hero.State.IsDefeated && !Hero.IsRestrained && pistolApplicationFocused);
            if (Mode == CombatTestMode.Endless || warehouseOpponentsCleared || opponentSlots.Count > 1)
            { TickEndlessCore(seconds); return; }
            if (RoundFinished)
            {
                BeginFinishedRound();
                SparkEffects.Clear();
                AdvanceFinishedRound(seconds);
                return;
            }
            pendingSeconds += seconds;
            bool advanced = false;
            bool sampledContacts = false;
            while (pendingSeconds + .0000001d >= SimulationStep && !RoundFinished)
            {
                pendingSeconds = Math.Max(0d, pendingSeconds - SimulationStep);
                SimulationSubsteps++;
                AdvanceJournalClock(hitStopSubsteps > 0);
                if (hitStopSubsteps > 0)
                {
                    Hero.CancelPendingPistolShot("hit_stop");
                    // Hit-stop: both fighters, the opponent's mind and the blood hold on
                    // the frame of contact. Presentation keeps running, so the pose is seen.
                    hitStopSubsteps--;
                    SimulationHitStopSubsteps++;
                    HitStopSecondsConsumed += SimulationStep;
                    continue;
                }
                // Resume before the next live substep, so a completed hit-stop
                // cannot postpone the post-contact continuation by a render frame.
                long movementStart = System.Diagnostics.Stopwatch.GetTimestamp();
                SetDuelFrozen(false);
                BeginOpponentMovement();
                advanced = true;
                // Each fighter's rules see only where the other stands relative to
                // its own facing; a swing committed this step reads that cue.
                Hero.State.ObserveLateralCue(LateralBearing(Hero, Opponent));
                Opponent.State.ObserveLateralCue(LateralBearing(Opponent, Hero));
                if (Sparring && AutomaticOpponentDecisions) AdvanceOpponent(SimulationStep);
                JournalOpponentDecision();
                AdvanceOpponentMovement(SimulationStep);
                long syncStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                SimulationMovementTicks += syncStarted - movementStart;
                using (SimulationSyncMarker.Auto()) Physics.SyncTransforms();
                SimulationPhysicsSyncTicks += System.Diagnostics.Stopwatch.GetTimestamp() - syncStarted;
                pendingContacts.Clear();
                pendingShoves.Clear();
                pendingKicks.Clear();
                long actorStart = System.Diagnostics.Stopwatch.GetTimestamp();
                Hero.AdvanceSimulation(SimulationStep, true);
                if (Opponent.IsCrane) Opponent.CranePatrolEnabled = Sparring;
                Opponent.AdvanceSimulation(SimulationStep, true);
                AdvanceWarehouseOpponentGrounding(SimulationStep);
                Hero.CompleteSimulationPose(SimulationStep);
                Opponent.CompleteSimulationPose(SimulationStep);
                SimulationActorTicks += System.Diagnostics.Stopwatch.GetTimestamp() - actorStart;
                JournalTransitions("simulation");
                long poseStamp = JournalStamp();
                long stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                bool freeAim = Hero.IsFreePistolAiming && CameraFollow.FreeAimActive;
                using (SimulationPoseMarker.Auto())
                {
                    if (freeAim)
                    {
                        // Resolve against this step's completed target pose before
                        // the hero aligns the muzzle, including a moving head.
                        Opponent.Present();
                        Hero.SetPistolAim(true, ResolveFreePistolAim(
                            CameraFollow.Camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f))));
                        Hero.Present();
                    }
                    else { Hero.Present(); Opponent.Present(); }
                }
                SimulationPoseTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                JournalElapsed(poseStamp, ref journalPoseTicks);
                // Both final poses are frozen as anatomical query data before either
                // weapon is sampled. Sampling the first swing cannot move its hurtboxes.
                stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                using (SimulationCaptureMarker.Auto())
                { Hero.CaptureContactPose(); Opponent.CaptureContactPose(!freeAim); }
                SimulationCaptureTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                AdvanceProjectilePools(SimulationStep);
                SimulationFlightTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                TickCasingPools(SimulationStep);
                AdvancePistolCrosshair(SimulationStep);
                if (Hero.CommitPistolShot(Projectiles))
                {
                    if (Hero.IsPistol) Casings.BeginShot(Hero);
                    PulsePistolCrosshair();
                }
                long contactStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                using (SimulationContactMarker.Auto())
                {
                    long contactStamp = JournalStamp();
                    sampledContacts = Hero.CollectContacts(pendingContacts) | Opponent.CollectContacts(pendingContacts);
                    Hero.CollectShoveContacts(pendingShoves); Opponent.CollectShoveContacts(pendingShoves);
                    sampledContacts |= Hero.State.IsKicking || Opponent.State.IsKicking;
                    Hero.CollectKickContacts(pendingKicks); Opponent.CollectKickContacts(pendingKicks);
                    JournalElapsed(contactStamp, ref journalContactTicks);
                    journalPoseSamples += Hero.ContactPoseSamples + Opponent.ContactPoseSamples;
                    // Registration for both actors precedes ANY damage, including lethal
                    // hits. Only contacts on a later tick can be cancelled by interruption.
                    long impactStamp = JournalStamp();
                    CombatActor.ApplyContacts(pendingContacts);
                    foreach (CombatActor.ShoveContact contact in pendingShoves) contact.Apply();
                    foreach (CombatActor.KickContact contact in pendingKicks) contact.Apply();
                    ApplyProjectilePoolContacts();
                    JournalElapsed(impactStamp, ref journalImpactApplyTicks);
                    JournalTransitions("contacts_applied");
                    if (!RoundFinished && hitStopSubsteps == 0)
                    {
                        Hero.ContinueBufferedAttackAfterContacts();
                        Opponent.ContinueBufferedAttackAfterContacts();
                    }
                }
                SimulationContactTicks += System.Diagnostics.Stopwatch.GetTimestamp() - contactStarted;
                stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                using (SimulationEffectsMarker.Auto())
                {
                    BloodEffects.Simulate(SimulationStep);
                    HeadEffects.Tick(SimulationStep);
                    BodyEffects.Tick(SimulationStep);
                    SparkEffects.Tick(SimulationStep);
                }
                SimulationEffectsTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
            }
            if (RoundFinished)
            {
                BeginFinishedRound();
                // The lethal contact's freeze carries into the finished round.
                SparkEffects.Clear();
                roundEndFreeze += hitStopSubsteps * (double)SimulationStep;
                hitStopSubsteps = 0;
                float remaining = (float)pendingSeconds;
                pendingSeconds = 0d;
                AdvanceFinishedRound(remaining);
            }
            // Contact previews alter the sampled rig; otherwise the last substep
            // already left both complete poses ready to render.
            else if (!advanced || sampledContacts)
            {
                long poseStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                using (SimulationPoseMarker.Auto()) { Hero.Present(); Opponent.Present(); }
                SimulationPoseTicks += System.Diagnostics.Stopwatch.GetTimestamp() - poseStarted;
            }
            if (hitStopSubsteps > 0 || roundEndFreeze > 0d) SetDuelFrozen(true);
            else if (advanced && !RoundFinished) SetDuelFrozen(false);
            JournalRoundResult();
        }

        private void BeginFinishedRound()
        {
            ObserveEndlessOutcome();
            if (finishedRoundInitialized) return;
            finishedRoundInitialized = true;
            ClearRoomAttackCooldowns();
            JournalRoundResult();
            pistolProjectiles?.ClearFlights();
            if (Hero.State.IsDefeated) shotgunProjectiles?.ClearFlights();
            if (!Hero.IsFirearm || Hero.State.IsDefeated) return;
            // Relinquish the defeated target without revoking a held aim.
            // Focus-to-free aim must inherit the exact accepted camera pose;
            // snapping through chase here made the winning shot jump sideways.
            bool keepAim = Hero.Firearm.AimRequested && pistolApplicationFocused && !requirePistolAimRelease &&
                ReadCombatPointerAction(GameInputAction.MeleeBlock, true);
            ClearFocusTracking(keepAim);
            Hero.SetCombatFocused(false, keepAim);
            if (keepAim && CameraFollow.SetFreeAim(this, heroChest, preserveCurrentPose: true))
                Hero.SetPistolAim(true, PrepareFreePistolAim());
            else
            {
                ReleaseFreePistolAim();
                Hero.SuspendPistolInput();
            }
            ResetCombatAttackInput();
            roundCameraReleased = true;
        }

        private void AdvanceFinishedRound(float seconds)
        {
            ResetOpponentMovement();
            float frozen = (float)Math.Min(seconds, roundEndFreeze);
            roundEndFreeze = Math.Max(0d, roundEndFreeze - frozen);
            HitStopSecondsConsumed += frozen;
            seconds -= frozen;
            if (seconds <= 0f) return;
            SetDuelFrozen(false);
            roundEndElapsed += seconds;
            if (!Hero.State.IsDefeated)
            {
                pendingSeconds += seconds;
                while (pendingSeconds + .0000001d >= SimulationStep)
                {
                    if (roundEndFreeze > 0d)
                    {
                        double held = Math.Min(pendingSeconds, roundEndFreeze);
                        pendingSeconds -= held;
                        roundEndFreeze -= held;
                        HitStopSecondsConsumed += (float)held;
                        if (roundEndFreeze > .0000001d || pendingSeconds + .0000001d < SimulationStep) break;
                        SetDuelFrozen(false);
                    }
                    pendingSeconds = Math.Max(0d, pendingSeconds - SimulationStep);
                    FinishedRoundSubsteps++;
                    SimulationSubsteps++;
                    Hero.AdvanceRoundEnd(SimulationStep); Opponent.AdvanceRoundEnd(SimulationStep);
                    long stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    // Newly committed bullets fly on the next substep. Until a
                    // flight or a weapon sweep needs anatomy, retain only weapon
                    // histories; corpse physics and effect clocks still advance.
                    bool needsAnatomy = ActiveProjectileCount > 0 || Hero.HasPendingWeaponContact;
                    Hero.CaptureContactPose(needsAnatomy); Opponent.CaptureContactPose(needsAnatomy);
                    SimulationCaptureTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                    long contactStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    using (SimulationContactMarker.Auto())
                    {
                        pendingContacts.Clear();
                        Hero.CollectContacts(pendingContacts);
                        long finishedImpactStamp = JournalStamp();
                        CombatActor.ApplyContacts(pendingContacts);
                        JournalElapsed(finishedImpactStamp, ref journalImpactApplyTicks);
                        Hero.ContinueBufferedAttackAfterContacts();
                    }
                    SimulationContactTicks += System.Diagnostics.Stopwatch.GetTimestamp() - contactStarted;
                    stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    AdvanceProjectilePools(SimulationStep);
                    SimulationFlightTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                    TickCasingPools(SimulationStep);
                    AdvancePistolCrosshair(SimulationStep);
                    if (Hero.CommitPistolShot(Projectiles))
                    {
                        if (Hero.IsPistol) Casings.BeginShot(Hero);
                        PulsePistolCrosshair();
                    }
                    long impactStamp = JournalStamp();
                    contactStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    using (SimulationContactMarker.Auto()) ApplyProjectilePoolContacts();
                    SimulationContactTicks += System.Diagnostics.Stopwatch.GetTimestamp() - contactStarted;
                    JournalElapsed(impactStamp, ref journalImpactApplyTicks);
                    stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    BloodEffects.Simulate(SimulationStep);
                    HeadEffects.Tick(SimulationStep);
                    BodyEffects.Tick(SimulationStep);
                    SparkEffects.Tick(SimulationStep);
                    SimulationEffectsTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
                    if (AdvanceEndlessInterval(SimulationStep)) return;
                }
            }
            else
            {
                pendingSeconds = 0d;
                Hero.AdvanceRoundEnd(seconds); Opponent.AdvanceRoundEnd(seconds);
                TickCasingPools(seconds);
                TickProjectileSurfaceEffects(seconds);
                long stageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                BloodEffects.Simulate(seconds);
                HeadEffects.Tick(seconds);
                BodyEffects.Tick(seconds);
                SparkEffects.Tick(seconds);
                SimulationEffectsTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stageStart;
            }
            float settle = Mathf.Clamp01((float)(roundEndElapsed / RoundEndCameraReleaseSeconds));
            CameraFollow.SetTargetLockFarDistance(this, Hero.IsFirearm
                ? Mathf.Lerp(PlayerCameraFollow.FirearmAimDistance, 1.9f, settle)
                : Mathf.Lerp(1.9f, 2.1f, settle));
            if (!roundCameraReleased && settle >= 1f) ReleaseRoundCamera();
        }

        public bool ReturnToMenu()
        {
            if (!GameInput.CanRead(GameInputContext.Gameplay)) return false;
            return SceneTransitionService.RequestLoad(SceneIds.MainMenu);
        }

        internal bool PointerOverToolbar()
        {
            if (!HudCanRender) return false;
            if (Gamepad.current != null && Gamepad.current.rightTrigger.isPressed) return false;
            Mouse mouse = Mouse.current;
            if (mouse == null || !GameCursor.FreeCursorRequested) return false;
            // Update has no IMGUI Event.current. Input System uses a bottom-left
            // origin; the shared UI canvas takes top-left screen coordinates.
            Vector2 screenPosition = mouse.position.ReadValue();
            screenPosition.y = Screen.height - screenPosition.y;
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Vector2 position = canvas.ScreenToLogical(screenPosition);
            return new CombatHudLayout(canvas, IsLaboratory, DebugHudVisible)
                .ContainsControls(position, IsLaboratory, DebugHudVisible, RoundFinished);
        }

    }
}
