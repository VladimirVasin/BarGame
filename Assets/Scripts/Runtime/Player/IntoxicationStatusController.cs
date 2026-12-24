using BarPromenade.Rendering;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The drink's consequences, every frame: the smoothed intoxication
    /// profile that drives speed, presentation and post-processing, and
    /// the fall the balance model can latch — Fall clip, ragdoll, Rise —
    /// which this controller still owns end to end.
    ///
    /// Balance itself is no longer a scheduled modal check. The
    /// <see cref="PlayerBalanceController"/> runs its model continuously
    /// while the hero is on his feet; this controller tells it whether a
    /// fall is allowed (level above the threshold, grace elapsed, footing
    /// supported by ordinary ground or stairs), freezes it while a fall plays, reseeds it for the
    /// next episode, and keeps the session's grace timer so a scene
    /// change mid-grace keeps its promise.
    /// </summary>
    [DefaultExecutionOrder(5)]
    [DisallowMultipleComponent]
    public sealed class IntoxicationStatusController : MonoBehaviour
    {
        public const float FallDuration = 0.45f;
        public const float DownDuration = 1.2f;
        public const float RisingDuration = 50f / 30f;
        public const float RagdollRecoveryDuration =
            Player3DRagdollController.RecoveryBlendDuration;
        public const float ModalExitGraceDuration = 3f;
        public const float PostFallGraceDuration = 6f;

        /// <summary>The pelvis lean the camera's reaction reads as full, degrees.</summary>
        public const float CameraLeanReferenceDegrees = 16f;

        /// <summary>Instability above which the hero counts as staggering.</summary>
        public const float StaggerThreshold = 0.5f;

        /// <summary>The rise model's seed is the episode's, salted.</summary>
        private const int RiseSeedSalt = 0x51AE;

        /// <summary>
        /// The whirlpool's seed. A different salt from the camera's dolly
        /// zoom (0x5A17) on purpose: the two breaths beat against each other
        /// instead of peaking on the same second.
        /// </summary>
        private const int VertigoSeedSalt = 0x7E11;

        private enum BalanceState
        {
            Idle = 0,

            /// <summary>The ragdoll has the body; the fall amount ramps for the shadow and the camera.</summary>
            Falling,

            /// <summary>The ragdoll lies; the rise model waits for it to be still, then for the stun.</summary>
            Down,

            /// <summary>The rise model scrubs the Rise clip and draws the limbs on top.</summary>
            Rising
        }

        private readonly BarMinigameModalLock fallLock =
            new BarMinigameModalLock();

        private PlayerMotor motor;
        private float lightProbeDelay;
        private float eyeExposure, glareSide;
        private float lightAdaptation;
        private Light[] sceneLights;
        private PlayerInteractor interactor;
        private IPlayerStatusPresentation playerPresentation;
        private IPlayerRisePresentation risePresentation;
        private Player3DCharacterPresentation heroPresentation;
        private Player3DRagdollController ragdoll;
        private bool waitingForLanding;
        private PlayerRiseModel riseModel;
        private FootSide riseSide = FootSide.Right;
        private Vector3 riseResidual;
        private PlayerBalanceController balance;
        private PlayerCameraFollow cameraFollow;
        private IntoxicationHudView hud;
        private IntoxicationLensVolumeDriver lensDriver;
        private IntoxicationMutterPresenter mutter;
        private IntoxicationNauseaController nausea;
        private IntoxicationNauseaGaugeView nauseaView;
        private IntoxicationVomitController vomit;
        private HeroVomitStreamEffect vomitEffect;
        private IntoxicationVertigoModel vertigo;
        private float vertigoTwistRadians;
        private Vector2 vertigoCorePixels;
        private BalanceState balanceState;
        private IntoxicationProfile currentProfile;
        private float presentationLevel;
        private float balanceStateElapsed;
        private float fallDirection = 1f;
        private Transform droppedDuringFall;
        private float fallAmount;
        private int episodeSequence;
        private int previousRawLevel;
        private bool sawExternalBlock;
        private bool finishFallAfterTerminalRiseFrame;
        private bool initialized;

        public IntoxicationProfile CurrentProfile => currentProfile;
        public float SmoothedPresentationLevel => presentationLevel;

        /// <summary>The balance model is fighting: capture point well outside the feet.</summary>
        public bool IsStaggering =>
            balance != null &&
            balance.IsActive &&
            balance.Instability > StaggerThreshold;

        /// <summary>Kept for diagnostics that predate the continuous model.</summary>
        public bool IsBalanceCheckActive => IsStaggering;
        public bool IsFalling =>
            balanceState == BalanceState.Falling ||
            balanceState == BalanceState.Down ||
            balanceState == BalanceState.Rising;

        /// <summary>The rise model's stage while a fall is playing out; "None" otherwise.</summary>
        public string RiseStageName =>
            riseModel != null ? riseModel.Stage.ToString() : "None";
        public PlayerRiseModel Rise => riseModel;

        /// <summary>Which side he lay on, as the rise decided it.</summary>
        public FootSide RiseSide => riseSide;
        public PlayerRiseRoute RiseRoute => riseModel != null ? riseModel.Route : PlayerRiseRoute.AllFours;

        /// <summary>What the walkable area refused of the root's move under the lying body.</summary>
        public Vector3 RiseResidual => riseResidual;
        public bool IsRagdollActive =>
            ragdoll != null && ragdoll.IsActive;

        /// <summary>Lateral capture point of the model, metres, positive right.</summary>
        public float BalancePosition =>
            balance != null ? balance.Output.CapturePoint.x : 0f;
        public float BalanceRisk =>
            balance != null ? balance.Instability : 0f;
        public string BalanceStateName => balanceState.ToString();

        /// <summary>The balance model's own phase (Steady, Recovering, Toppling, Fallen).</summary>
        public string BalancePhaseName =>
            balance != null && balance.Model != null
                ? balance.Model.Phase.ToString()
                : BalancePhase.Steady.ToString();

        /// <summary>Balance cannot be lost until the session's grace runs out.</summary>
        public bool IsBalanceDelayArmed =>
            GameSessionState.BalanceCheckDelayRemaining > 0f;
        public int ScheduledBalanceSequence => episodeSequence;
        public PlayerBalanceController Balance => balance;
        public float FallDirection => fallDirection;

        /// <summary>The vertigo whirlpool's breath, for diagnostics and captures.</summary>
        public IntoxicationVertigoModel Vertigo => vertigo;

        /// <summary>His muttering, above the balance threshold.</summary>
        public IntoxicationMutterPresenter Mutter => mutter;

        /// <summary>His fight with the nausea, on the last stage.</summary>
        public IntoxicationNauseaController Nausea => nausea;

        /// <summary>The bout of vomiting a lost fight becomes.</summary>
        public IntoxicationVomitController Vomit => vomit;

        /// <summary>The stream effect's object, when the rig has a mouth to pour from.</summary>
        public Transform VomitHost =>
            vomitEffect != null ? vomitEffect.transform : null;

        public void Initialize(
            PlayerRuntime player,
            PlayerCameraFollow follow,
            IntoxicationHudView intoxicationHud)
        {
            motor = player.Motor;
            if (motor != null && motor.TryGetComponent(out PlayerAnimatedInteractionController actions))
                actions.SeatStatus = this;
            interactor = player.Interactor;
            playerPresentation = player.Visual;
            risePresentation = player.Visual as IPlayerRisePresentation;
            heroPresentation = player.Visual as Player3DCharacterPresentation;
            ragdoll = player.Ragdoll;
            ragdoll?.WatchLandings();
            ragdoll?.Cancel();
            riseModel = null;
            balance = player.Balance;
            cameraFollow = follow;
            hud = intoxicationHud;
            lensDriver =
                GetComponent<IntoxicationLensVolumeDriver>();
            if (lensDriver == null)
            {
                lensDriver = gameObject
                    .AddComponent<IntoxicationLensVolumeDriver>();
            }

            EnsureMutter(player, follow);
            EnsureNausea(player, follow);
            EnsureVomit(player);

            presentationLevel =
                GameSessionState.IntoxicationLevel;
            // A rebuilt player keeps the persistent ear's current transition.
            GameTimeScaleRuntime.SetIntoxicationLevel(presentationLevel, synchronizeAudio: false);
            currentProfile = IntoxicationStageRules.Evaluate(
                GameSessionState.IntoxicationLevel);
            previousRawLevel =
                GameSessionState.IntoxicationLevel;
            episodeSequence = GameSessionState.BalanceCheckSequence;
            if (balance != null)
            {
                balance.Reseed(
                    PlayerBalanceRules.EpisodeSeed(
                        GameSessionState.CitySeed,
                        episodeSequence));
                balance.SetFrozen(false);
                balance.ArmGrace(
                    GameSessionState.BalanceCheckDelayRemaining);
                balance.SetFallsAllowedByLevel(false);
            }

            balanceState = BalanceState.Idle;
            balanceStateElapsed = 0f;
            fallAmount = 0f;
            EnsureVertigo();
            vertigo.Reset();
            vertigoTwistRadians = 0f;
            vertigoCorePixels = Vector2.zero;
            initialized = true;
            ApplyPresentation();
        }

        /// <summary>
        /// Raises the muttering on a child object of its own. A child rather
        /// than this one: the bubble view is
        /// <see cref="DisallowMultipleComponent"/> and the City's UI object
        /// already carries one for its own five speakers.
        /// </summary>
        private void EnsureMutter(
            PlayerRuntime player,
            PlayerCameraFollow follow)
        {
            if (mutter == null)
            {
                var host = new GameObject(
                    IntoxicationMutterPresenter.RuntimeObjectName);
                host.transform.SetParent(transform, false);
                mutter = host
                    .AddComponent<IntoxicationMutterPresenter>();
            }

            mutter.Initialize(
                player,
                follow != null ? follow.Camera : null,
                GetComponent<InteractionPromptView>());
        }

        /// <summary>
        /// Raises the nausea. The controller is a plain object ticked from
        /// this Update, after the rest of the drunk pose has been pushed,
        /// so the hand at his mouth reaches the presentation the same
        /// frame; only its gauge view is a component, on a child of its
        /// own like the muttering. Nothing is taken from any root.
        /// </summary>
        private void EnsureNausea(
            PlayerRuntime player,
            PlayerCameraFollow follow)
        {
            nausea?.Shutdown();
            nausea = new IntoxicationNauseaController(
                player,
                GameSessionState.CitySeed ^
                IntoxicationNauseaController.NauseaSeedSalt);
            if (nauseaView == null)
            {
                var host = new GameObject(
                    IntoxicationNauseaGaugeView.RuntimeObjectName);
                host.transform.SetParent(transform, false);
                nauseaView = host
                    .AddComponent<IntoxicationNauseaGaugeView>();
            }

            nauseaView.Bind(
                nausea,
                follow != null ? follow.Camera : null);
        }

        /// <summary>
        /// Raises the bout of vomiting. The controller is a plain object
        /// like the nausea's, ticked from this Update right after it, so
        /// the lost fight becomes the bout in the same frame; the stream
        /// is a component on a child of its own, following the mouth. A
        /// rig with neither a mouth nor a head anchor (the stand-in
        /// presentations in tests) gets the controller alone — the
        /// schedule, the key and the relief need no stream, and the
        /// effect refuses a null anchor.
        /// </summary>
        private void EnsureVomit(PlayerRuntime player)
        {
            int seed = GameSessionState.CitySeed ^
                       IntoxicationVomitController.VomitSeedSalt;
            Player3DAssetRegistry registry = heroPresentation != null
                ? heroPresentation.Registry
                : null;
            Transform mouth = null;
            if (registry != null)
            {
                mouth = registry.Anchors.Mouth != null
                    ? registry.Anchors.Mouth
                    : registry.Anchors.Head;
            }

            if (mouth != null)
            {
                if (vomitEffect == null)
                {
                    var host = new GameObject(
                        HeroVomitStreamEffect.RuntimeObjectName);
                    host.transform.SetParent(transform, false);
                    vomitEffect = host
                        .AddComponent<HeroVomitStreamEffect>();
                }

                vomitEffect.Initialize(
                    mouth,
                    player.GameObject != null
                        ? player.GameObject.transform
                        : null,
                    registry,
                    seed);
            }

            vomit?.Shutdown();
            vomit = new IntoxicationVomitController(player, seed);
            vomit.Bind(vomitEffect);
        }

        /// <summary>
        /// Test seam: restarts the vertigo whirlpool's random stream from
        /// still water, mirroring
        /// <see cref="PlayerCameraFollow.ReseedDollyZoom"/>.
        /// </summary>
        public void ReseedVertigo(int seed)
        {
            vertigo = new IntoxicationVertigoModel(seed);
            vertigoTwistRadians = 0f;
            vertigoCorePixels = Vector2.zero;
        }

        /// <summary>
        /// Debug and test seam: the model latches a fall in the given
        /// direction and the next update runs the ordinary fall.
        /// </summary>
        public bool DebugForceLoseBalance(float direction)
        {
            if (!initialized ||
                balanceState != BalanceState.Idle ||
                balance == null)
            {
                return false;
            }

            balance.DebugForceLoseBalance(direction);
            return true;
        }

        private void Update()
        {
            if (!initialized)
            {
                return;
            }

            if (GameSessionState.BlackoutPending)
                AlcoholBlackout.Observe(motor, cameraFollow, this);
            float deltaTime = GameTimeScaleRuntime.CalendarDeltaTime;
            if (!SceneTransitionService.IsTransitioning &&
                !BarMinigameModalLock.IsAnyLocked &&
                !GameTimeScaleRuntime.IsPaused)
            {
                GameSessionState.AdvanceIntoxicationRecovery(
                    deltaTime);
            }

            TickHangover();
            UpdatePresentationLevel();
            AdvanceVertigo(deltaTime);
            if (!GameTimeScaleRuntime.IsPaused && Time.deltaTime > 0f)
            {
                UpdateBalance(Time.deltaTime);
            }
            ApplyPresentation();
            heroPresentation?.SetMouthSoiled(GameSessionState.HeroMouthSoiled);
            // Only the F9 button can put a gauge under a bout of vomiting
            // (either order); the gauge gives way, the bout keeps the key.
            if (vomit != null &&
                vomit.IsActive &&
                nausea != null &&
                nausea.IsBoutActive)
            {
                nausea.Cancel();
            }

            // After the drunk pose, so the nausea's hand lands on top of
            // it in the presentation's late pass this same frame. While
            // he is being sick the clock's gate stays closed and rearms.
            if (!GameSessionState.BlackoutPending) nausea?.Tick(
                deltaTime,
                IsFalling,
                IsStaggering,
                vomit != null && vomit.IsActive);
            if (nausea != null && nausea.ConsumeFailCue())
            {
                vomit?.Begin();
            }

            // Scaled time, zero while paused: the stream, the sounds and
            // the ragdoll's joints all run on Time.deltaTime.
            vomit?.Tick(Time.deltaTime, GameTimeScaleRuntime.IsPaused);
            ApplyRiseBlend();
        }

        private BlackoutStereoField hangoverAudio;
        private Vector3 waveOrigin, waveDirection;
        private float waveAccent;

        private void TickHangover()
        {
            // The seated rise owns both arms, but the pulse and light sensitivity
            // already run while he lies on the pavement.
            bool waking = GameSessionState.BlackoutPending;
            var perceived = GameSessionState.PerceivedHangover;
            if (heroPresentation != null) heroPresentation.StreetHangover = waking ? default : perceived;
            if (heroPresentation == null || !perceived.Present)
            {
                if (heroPresentation != null) heroPresentation.HangoverGlare = 0f;
                eyeExposure = glareSide = 0f;
                lightAdaptation = 0f;
                lightProbeDelay = 0f;
                waveDirection = Vector3.zero;
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f || GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning ||
                SessionCheckpointService.IsRestoring || motor.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene()) return;
            // A restored checkpoint or a new area can start after the blackout.
            if (!waking && perceived.NeedsDrink && !hangoverAudio)
                hangoverAudio = BlackoutStereoField.Attach(cameraFollow);
            bool canHoldTemple = !waking && motor.InputEnabled && !BarMinigameModalLock.IsAnyLocked &&
                !InventoryController.IsAnyOpen && !IsFalling && heroPresentation.CanHoldTemple;
            bool heartbeat = perceived.ReachesPulseCrest(dt);
            HangoverBreath breath = GameSessionState.AdvanceHangover(dt, !waking && motor.HangoverRunRequested, canHoldTemple);
            if (!waking) heroPresentation.StreetHangover = GameSessionState.Hangover;
            var anchors = heroPresentation.Registry.Anchors;
            if (breath != HangoverBreath.None)
            {
                RetroSfxId sound = breath == HangoverBreath.Catch ? RetroSfxId.HomeBedInhale :
                    breath == HangoverBreath.Swallow ? RetroSfxId.HangoverDrySwallow : RetroSfxId.HomeBedExhale;
                RetroAudio.PlayAt(sound, anchors.Mouth.position, .72f);
            }

            var state = GameSessionState.Hangover;
            if (heartbeat && state.Present)
            {
                var view = cameraFollow != null ? cameraFollow.Camera : null;
                var forward = view != null ? view.transform.forward : motor.transform.forward;
                waveDirection = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
                if (waveDirection.sqrMagnitude < .5f) waveDirection = motor.transform.forward;
                waveOrigin = motor.transform.position - Vector3.Cross(Vector3.up, waveDirection) * .95f;
                waveAccent = state.MigraineAmount;
                // The portrait owns the audible pulse only. Keep the street simulation running.
                if (!motor.TryGetComponent<PawnshopPistolChoice>(out var choice) || !choice.Active)
                    RetroAudio.PlayAt(RetroSfxId.HangoverHeartbeat, anchors.Chest.position,
                        state.Weight * Mathf.Lerp(.47f, 1f, state.MigraineAmount));
            }
            lightProbeDelay -= dt;
            if (lightProbeDelay <= 0f)
            {
                lightProbeDelay = .16f;
                eyeExposure = state.NeedsDrink && (waking || canHoldTemple) ? ProbeEyeExposure(anchors.Head.position) : 0f;
            }
            lightAdaptation = Mathf.MoveTowards(lightAdaptation, eyeExposure,
                dt * (eyeExposure > 0f ? .67f : 2.5f));
            float glare = eyeExposure * state.HandWeight * (1f - Mathf.Max(state.StepPulse, state.Strain));
            heroPresentation.HangoverGlareSide = Mathf.MoveTowards(heroPresentation.HangoverGlareSide, glareSide, dt * 5f);
            heroPresentation.HangoverGlare = Mathf.MoveTowards(heroPresentation.HangoverGlare, glare, dt * 3f);
        }

        private int sampledNightMinute = -1;
        private float nightFactor;
        private float HangoverNightFactor()
        {
            int minute = GameSessionState.GameMinuteOfDay;
            if (sampledNightMinute != minute)
            {
                sampledNightMinute = minute;
                nightFactor = GameTimeDayNightRules.Evaluate(minute).NightFactor;
            }
            return nightFactor;
        }

        private float ProbeEyeExposure(Vector3 eyes)
        {
            Transform actor = motor.transform;
            // Fixtures can cycle on at dusk. Cache inactive fixtures too; moving
            // headlamps spawned later also belong to the live directed-light registry.
            sceneLights ??= FindObjectsByType<Light>(FindObjectsInactive.Include);
            float best = 0f;
            Vector3 strongest = Vector3.zero;
            void Consider(Vector3 direction, float reach, float power, Transform owner)
            {
                float facing = Vector3.Dot(actor.forward, direction);
                float exposure = Mathf.InverseLerp(.12f, .88f, facing) * Mathf.Clamp01(power);
                if (exposure <= best || NpcGlareSource.Blocked(eyes, direction, reach, actor, owner)) return;
                strongest = direction;
                best = exposure;
            }

            Light beam = NpcGlareSource.Find(actor, eyes, actor.forward, actor.gameObject.layer);
            if (beam != null)
            {
                strongest = (beam.transform.position - eyes).normalized;
                best = Mathf.Lerp(.22f, 1f, Mathf.InverseLerp(.24f, .85f, Vector3.Dot(actor.forward, strongest)));
            }

            foreach (Light light in sceneLights)
            {
                if (light == null || !light.isActiveAndEnabled || light.intensity <= .02f ||
                    (light.cullingMask & (1 << actor.gameObject.layer)) == 0) continue;
                if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                Transform lamp = light.transform;
                if (lamp.IsChildOf(actor)) continue;
                Vector3 offset = lamp.position - eyes;
                float squared = offset.sqrMagnitude, range = light.range;
                if (squared < .001f || squared >= range * range) continue;
                float distance = Mathf.Sqrt(squared);
                Vector3 direction = offset / distance;
                float power = light.intensity * (1f - squared / (range * range)) / (1f + squared * .18f);
                if (light.type == LightType.Spot)
                    power *= Mathf.InverseLerp(Mathf.Cos(light.spotAngle * .5f * Mathf.Deg2Rad),
                        Mathf.Cos(light.innerSpotAngle * .5f * Mathf.Deg2Rad), Vector3.Dot(-direction, lamp.forward));
                Consider(direction, Mathf.Max(0f, distance - .20f), power, lamp);
            }

            Light sun = RenderSettings.sun;
            string place = actor.gameObject.scene.name;
            if ((place == SceneIds.City || place == SceneIds.AlpineVillage || place == SceneIds.MountainRoad) &&
                sun != null && sun.isActiveAndEnabled && sun.intensity > .1f &&
                HangoverNightFactor() < .35f)
                Consider(-sun.transform.forward, 100f, sun.intensity, sun.transform);

            if (best > 0f) glareSide = Mathf.Clamp(Vector3.Dot(actor.right, strongest) * 2.4f, -1f, 1f);
            return best;
        }

        private void OnDisable()
        {
            if (hangoverAudio && !AlcoholBlackout.InProgress)
            {
                hangoverAudio.Bypass();
                Destroy(hangoverAudio);
                hangoverAudio = null;
            }
            if (heroPresentation != null)
            {
                heroPresentation.HangoverGlare = 0f;
                heroPresentation.StreetHangover = default;
            }
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private void UpdatePresentationLevel()
        {
            int rawLevel = GameSessionState.IntoxicationLevel;
            if (rawLevel != previousRawLevel)
            {
                IntoxicationStage previousStage =
                    IntoxicationStageRules.GetStage(
                        previousRawLevel);
                IntoxicationStage nextStage =
                    IntoxicationStageRules.GetStage(rawLevel);
                if (previousStage != nextStage)
                {
                    GameLog.Info(
                        "intoxication",
                        "stage_changed",
                        GameLog.Field(
                            "previous_level",
                            previousRawLevel),
                        GameLog.Field("level", rawLevel),
                        GameLog.Field(
                            "previous_stage",
                            previousStage.ToString()),
                        GameLog.Field(
                            "stage",
                            nextStage.ToString()),
                        GameLog.Field(
                            "balance_enabled",
                            rawLevel >
                            IntoxicationStageRules
                                .BalanceThreshold));
                }
            }

            // Crossing the threshold while playing buys a few seconds of
            // stagger before the first fall can come: the drink lands with
            // the model already swaying, and a fall inside the first
            // second would read as a punishment for the glass, not for
            // the walk. A fresh level set before Initialize keeps whatever
            // grace the session carries.
            if (balanceState == BalanceState.Idle &&
                rawLevel > IntoxicationStageRules.BalanceThreshold &&
                previousRawLevel <=
                IntoxicationStageRules.BalanceThreshold &&
                GameSessionState.BalanceCheckDelayRemaining <
                ModalExitGraceDuration)
            {
                ArmGrace(ModalExitGraceDuration);
            }

            // Crossing into the top stage shortens whatever grace is left
            // to a modal-exit's worth: a hero that just drank himself to
            // one hundred should not enjoy a long immunity he earned lower.
            if (balanceState == BalanceState.Idle &&
                rawLevel >= IntoxicationStageRules.MaximumLevel &&
                previousRawLevel <
                IntoxicationStageRules.MaximumLevel &&
                GameSessionState.BalanceCheckDelayRemaining >
                ModalExitGraceDuration)
            {
                ArmGrace(ModalExitGraceDuration);
            }

            previousRawLevel = rawLevel;
            presentationLevel = GameTimeScaleRuntime.SmoothedPresentationLevel;
            currentProfile = IntoxicationStageRules.Evaluate(
                Mathf.RoundToInt(presentationLevel));
        }

        private bool BalanceBlocked() =>
            GameSessionState.BlackoutPending || SceneTransitionService.IsTransitioning ||
            BarMinigameModalLock.IsAnyLocked || motor == null || interactor == null ||
            !motor.InputEnabled || !interactor.InputEnabled;

        private void UpdateBalance(float deltaTime)
        {
            if (balanceState == BalanceState.Idle && GameSessionState.IntoxicationLevel <=
                IntoxicationStageRules.BalanceThreshold)
            {
                sawExternalBlock = false;
                if (GameSessionState.FallPressure > 0 && !BalanceBlocked())
                    balance?.AdvanceTravelBalance(deltaTime);
                GameSessionState.SetBalanceCheckDelay(0f);
                balance?.SetFallsAllowedByLevel(false);
                if (balance != null && balance.Model != null && balance.Model.LostBalance)
                {
                    // Balance ran before the level/recovery update and
                    // may have latched with the previous frame's gate.
                    balance.ResetModel();
                }
                return;
            }

            if (balanceState != BalanceState.Idle)
            {
                if (SceneTransitionService.IsTransitioning)
                {
                    CancelFall(true);
                    return;
                }

                AdvanceFallState(deltaTime);
                return;
            }

            if (BalanceBlocked())
            {
                sawExternalBlock = true;
                balance?.SetFallsAllowedByLevel(false);
                // The gate can close after the model tick. An unclaimed
                // Fallen pose suppresses the walk for as long as it is held.
                if (balance != null && balance.Model.LostBalance) balance.ResetModel();
                return;
            }

            if (sawExternalBlock)
            {
                sawExternalBlock = false;
                ArmGrace(
                    Mathf.Max(
                        ModalExitGraceDuration,
                        GameSessionState
                            .BalanceCheckDelayRemaining));
            }

            GameSessionState.AdvanceBalanceCheckDelay(deltaTime);
            bool graceElapsed =
                GameSessionState.BalanceCheckDelayRemaining <= 0f;
            balance?.SetFallsAllowedByLevel(graceElapsed);
            balance?.AdvanceTravelBalance(deltaTime);
            if (balance == null ||
                balance.Model == null ||
                !balance.Model.LostBalance)
            {
                return;
            }

            if (!graceElapsed ||
                !motor.IsGrounded ||
                !HasStableBalanceSurface())
            {
                // Latched somewhere a fall was never allowed to play out
                // (a steep unwalkable slope, mid-air): stand him back up in the
                // model and carry on staggering.
                balance.ResetModel();
                return;
            }

            RetroAudio.PlayAt(RetroSfxId.ShoeSkid, transform.position);
            BeginFall();
        }

        private void AdvanceFallState(float deltaTime)
        {
            balanceStateElapsed += deltaTime;
            if (waitingForLanding && balanceState is BalanceState.Falling or BalanceState.Down)
            {
                // The brace and uneven ground can delay contact beyond the camera ramp.
                Vector3 contact = motor != null ? motor.transform.position : transform.position;
                if (IsRagdollActive ? ragdoll.ChestNearGround(out contact) : balanceStateElapsed >= FallDuration)
                {
                    waitingForLanding = false;
                    RetroAudio.PlayAt(RetroSfxId.BodyDrop, contact);
                }
            }
            switch (balanceState)
            {
                case BalanceState.Falling:
                    // The ragdoll has had the body since BeginFall; this
                    // state only ramps the fall amount the shadow and the
                    // camera read. Without a ragdoll the Fall clip plays
                    // through ApplyPresentation as it always did.
                    fallAmount = Mathf.Clamp01(
                        balanceStateElapsed / FallDuration);
                    UpdateTwitch(deltaTime);
                    if (balanceStateElapsed >= FallDuration)
                    {
                        ragdoll?.ReleaseBalanceBrace();
                        balanceState = BalanceState.Down;
                        balanceStateElapsed = 0f;
                        fallAmount = 1f;
                    }

                    break;

                case BalanceState.Down:
                    // He lies until the ragdoll is still and the stun has
                    // passed; the rise model keeps that clock.
                    fallAmount = 1f;
                    if (riseModel == null)
                    {
                        riseModel = CreateRiseModel();
                    }

                    if (AlcoholBlackout.HoldsLyingPose) break;
                    UpdateTwitch(deltaTime);
                    riseModel.Advance(deltaTime, BuildRiseInput());
                    if (riseModel.Stage >= PlayerRiseStage.Stirring)
                    {
                        BeginRising();
                    }

                    break;

                case BalanceState.Rising:
                    if (finishFallAfterTerminalRiseFrame)
                    {
                        FinishFall();
                        break;
                    }

                    if (riseModel != null)
                    {
                        if (AlcoholBlackout.HoldsStreetStart(this)) break;
                        riseModel.SetDownedInput(AlcoholBlackout.StreetMotion(this, riseModel) ?? ReadDownedInputBodyLocal());
                        riseModel.Advance(deltaTime, BuildRiseInput());
                        ApplyCrawl(deltaTime);
                    }

                    PlayerRiseOutput rise = riseModel != null
                        ? riseModel.Output
                        : PlayerRiseOutput.Lying;
                    fallAmount = 1f - rise.Progress;
                    if (riseModel == null || riseModel.Stage == PlayerRiseStage.Done)
                    {
                        // Rise(1) is presented for this one frame before
                        // ordinary locomotion is restored.
                        fallAmount = 0f;
                        finishFallAfterTerminalRiseFrame = true;
                    }

                    break;
            }
        }

        /// <summary>A key held while the physics has him: he jerks that way every so often.</summary>
        public const float TwitchIntervalSeconds = 0.35f;

        /// <summary>Each twitch is the will to get up: the stun to come shrinks by this much.</summary>
        public const float TwitchStunNudgeSeconds = -0.15f;

        private Vector2? debugDownedInput;
        private float twitchTimer;
        private bool downedInputHeld;

        /// <summary>
        /// A test seam for the keys while he is down: batch mode has no
        /// keyboard. <c>null</c> reads the real devices again.
        /// </summary>
        internal void DebugDownedInput(Vector2? cameraRelative)
        {
            debugDownedInput = cameraRelative;
        }

        /// <summary>Capture seam: freeze the actual supplied body and use the production route/handoff.</summary>
        internal bool DebugBeginRiseFromCurrentPose()
        {
            if (ragdoll == null || !ragdoll.IsSimulating) return false;
            riseModel ??= CreateRiseModel();
            for (int i = 0; i < 200 && riseModel.Stage < PlayerRiseStage.Stirring; i++)
                riseModel.Advance(0.05f, new PlayerRiseInput(currentProfile.Normalized, true, 0f));
            BeginRising();
            ApplyPresentation();
            ApplyRiseBlend();
            heroPresentation?.DebugAdvanceRecoveryPresentation(0f);
            return true;
        }

        /// <summary>The same recovery/controller/presentation path under a deterministic capture clock.</summary>
        internal void DebugAdvanceRise(float deltaTime)
        {
            if (balanceState != BalanceState.Idle) AdvanceFallState(deltaTime);
            ApplyPresentation();
            ApplyRiseBlend();
            heroPresentation?.DebugAdvanceRecoveryPresentation(deltaTime);
        }

        /// <summary>
        /// WASD or the stick, read relative to the camera — a lying body
        /// has no forward of its own — as a planar world direction no
        /// longer than one.
        /// </summary>
        private Vector3 ReadDownedInputWorld()
        {
            Vector2 raw = debugDownedInput ?? PlayerDirectionalInput.ReadRaw();
            return PlayerDirectionalInput.ToWorldPlanar(
                raw,
                cameraFollow != null ? cameraFollow.transform : null,
                motor != null ? motor.transform : null);
        }

        private Vector2 ReadDownedInputBodyLocal()
        {
            return PlayerDirectionalInput.ToBodyLocal(
                ReadDownedInputWorld(),
                motor != null ? motor.transform : null);
        }

        /// <summary>
        /// While the ragdoll has him, a key pressed jerks him toward it at
        /// once and again every interval it is held; each jerk shortens
        /// the stun he will lie through.
        /// </summary>
        private void UpdateTwitch(float deltaTime)
        {
            Vector3 direction = ReadDownedInputWorld();
            bool held = direction.sqrMagnitude >
                        PlayerRiseRules.CrawlDeadZone * PlayerRiseRules.CrawlDeadZone;
            if (!held)
            {
                downedInputHeld = false;
                twitchTimer = 0f;
                return;
            }

            bool edge = !downedInputHeld;
            downedInputHeld = true;
            twitchTimer += deltaTime;
            if (!edge && twitchTimer < TwitchIntervalSeconds)
            {
                return;
            }

            twitchTimer = 0f;
            ragdoll?.Twitch(
                direction,
                Mathf.Lerp(1f, 0.6f, currentProfile.Normalized));
            riseModel?.NudgeStun(TwitchStunNudgeSeconds);
        }

        /// <summary>The crawl the rise model decided this frame, made as a move of the capsule.</summary>
        private void ApplyCrawl(float deltaTime)
        {
            if (motor == null || riseModel == null ||
                riseModel.Stage != PlayerRiseStage.Crawling)
            {
                return;
            }

            PlayerRiseOutput rise = riseModel.Output;
            Transform root = motor.transform;
            Vector3 forward = root.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            motor.ApplyDownedMove(
                right * rise.CrawlVelocityLocal.x + forward * rise.CrawlVelocityLocal.y,
                rise.CrawlYawDegreesPerSecond * deltaTime,
                deltaTime);
        }

        private PlayerRiseModel CreateRiseModel()
        {
            return new PlayerRiseModel(
                PlayerBalanceRules.EpisodeSeed(
                    GameSessionState.CitySeed,
                    episodeSequence) ^ RiseSeedSalt,
                currentProfile.Normalized, AlcoholBlackout.IsStreetWake(this));
        }

        private PlayerRiseInput BuildRiseInput()
        {
            return new PlayerRiseInput(
                currentProfile.Normalized,
                motor == null || motor.IsGrounded,
                ragdoll != null ? ragdoll.MaximumBodySpeed : 0f);
        }

        /// <summary>
        /// The body stirs. The ragdoll freezes where it lies and says
        /// where; the side he lies on picks the Rise clip and the lead
        /// boot; a reference frame supplies the route's heading so
        /// the root can be brought under the body
        /// and turned to match it; and the frozen pose is put back on
        /// top, now expressed under a root that is where he is.
        /// </summary>
        private void BeginRising()
        {
            PlayerRagdollLyingPose lying = default;
            bool hasLying = ragdoll != null && ragdoll.BeginRise(out lying);
            FootSide fallSide = fallDirection < 0f ? FootSide.Left : FootSide.Right;
            riseSide = hasLying ? lying.LowerShoulder(fallSide) : fallSide;
            fallDirection = riseSide == FootSide.Left ? -1f : 1f;
            riseModel?.SetLyingSide(riseSide);
            riseModel?.SetRecoveryRoute(hasLying ? lying.SelectRecoveryRoute() : PlayerRiseRoute.AllFours, hasLying);
            Vector3? landingFeet = hasLying ? heroPresentation?.CaptureLandingFeet() : null;
            if (riseModel != null)
                risePresentation?.SetRise(PlayerRisePose.FromOutput(riseModel.Output));
            heroPresentation?.SetRagdollPoseActive(false);
            playerPresentation?.SetFallPose(fallDirection, 1f);
            playerPresentation?.SetFallAnimation(
                PlayerFallAnimationPhase.Rising,
                // The authored prone clip starts on its side. Its first
                // all-fours support faces where the fallen chest is pointing.
                hasLying && RiseRoute == PlayerRiseRoute.AllFours
                    ? PlayerRiseRules.AllFoursKey : PlayerRiseRules.DownKey);
            riseResidual = Vector3.zero;
            if (hasLying &&
                heroPresentation != null &&
                heroPresentation.Registry != null &&
                motor != null)
            {
                riseResidual = ReconcileRoot(lying, landingFeet);
            }

            ragdoll?.ApplyRecoveryBlend(0f);
            heroPresentation?.SetRecoveryPhysicsBlend(ragdoll, 0f);
            balanceState = BalanceState.Rising;
            if (heroPresentation != null && heroPresentation.Registry != null)
                RetroAudio.PlayAt(RetroSfxId.GetUp, heroPresentation.Registry.Anchors.Chest.position);
            balanceStateElapsed = 0f;
            fallAmount = 1f;
            GameLog.Info(
                "balance",
                "rising",
                GameLog.Field("sequence", episodeSequence),
                GameLog.Field("rise_side", riseSide.ToString()),
                GameLog.Field("rise_route", RiseRoute.ToString()),
                GameLog.Field("lying_pose", hasLying),
                GameLog.Field("residual", riseResidual.magnitude),
                GameLog.Field(
                    "stun_seconds",
                    riseModel != null ? riseModel.StunSeconds : 0f),
                GameLog.Field(
                    "slumps",
                    riseModel != null ? riseModel.SlumpsPlanned : 0));
        }

        /// <summary>
        /// Moves the capsule under the lying pelvis and turns it so the
        /// clip's authored lying frame matches the way he actually lies;
        /// returns what the walkable area refused of the move.
        /// </summary>
        private Vector3 ReconcileRoot(in PlayerRagdollLyingPose lying, Vector3? landingFeet)
        {
            Player3DBoneAnchors anchors = heroPresentation.Registry.Anchors;
            Transform root = motor.transform;
            if (anchors.Pelvis == null || anchors.Chest == null)
            {
                return Vector3.zero;
            }

            Vector3 authoredAxis = anchors.Chest.position - anchors.Pelvis.position;
            authoredAxis.y = 0f;
            Vector3 actualAxis = lying.LyingAxis;
            float deltaYaw = authoredAxis.sqrMagnitude > 0.0001f &&
                             actualAxis.sqrMagnitude > 0.0001f
                ? Vector3.SignedAngle(authoredAxis.normalized, actualAxis, Vector3.up)
                : 0f;
            if (landingFeet.HasValue && RiseRoute == PlayerRiseRoute.AllFours &&
                anchors.LeftFoot != null && anchors.RightFoot != null)
            {
                // On a twisted landing the chest and legs have different headings.
                // Fit the loaded legs as well as the shoulders. Folded-up ankles
                // close to the hips supply little directional information.
                Vector3 supportAxis = anchors.Pelvis.position - (anchors.LeftFoot.position + anchors.RightFoot.position) * .5f;
                Vector3 landingAxis = lying.PelvisWorld - landingFeet.Value;
                supportAxis.y = landingAxis.y = 0f;
                float span = Mathf.Min(supportAxis.magnitude, landingAxis.magnitude);
                float legWeight = Mathf.SmoothStep(0f, .75f, Mathf.InverseLerp(.15f, .55f, span));
                float legYaw = Vector3.SignedAngle(supportAxis, landingAxis, Vector3.up);
                deltaYaw += legWeight * Mathf.Clamp(Mathf.DeltaAngle(deltaYaw, legYaw), -45f, 45f);
            }
            Vector3 authoredOffset = anchors.Pelvis.position - root.position;
            authoredOffset.y = 0f;
            Vector3 rotatedOffset = Quaternion.AngleAxis(deltaYaw, Vector3.up) * authoredOffset;
            Vector3 target = lying.PelvisWorld - rotatedOffset;
            Vector3 residual = motor.TeleportPlanar(target, root.eulerAngles.y + deltaYaw);
            cameraFollow?.AbsorbTargetShift();
            return residual;
        }

        /// <summary>
        /// After the clip has been sampled for this frame: while he stirs
        /// the frozen lying body is blended into it, then the ragdoll lets
        /// go; and the rise model's limbs are handed to the presentation
        /// for the late pass.
        /// </summary>
        private void ApplyRiseBlend()
        {
            if (balanceState != BalanceState.Rising || riseModel == null)
            {
                return;
            }

            PlayerRiseOutput rise = riseModel.Output;
            if (ragdoll != null && ragdoll.IsRecovering)
            {
                if (riseModel.Stage == PlayerRiseStage.Stirring)
                {
                    heroPresentation?.SetRecoveryPhysicsBlend(ragdoll, rise.BlendProgress);
                }
                else
                {
                    ragdoll.EndRise();
                    heroPresentation?.SetRecoveryPhysicsBlend(null, 1f);
                }
            }

            risePresentation?.SetRise(PlayerRisePose.FromOutput(rise));
        }

        private int roadBodyFrame = -1;
        private Bounds roadBodyBounds;

        internal bool TryGetFallenRoadHull(out CityTrafficHull hull)
        {
            hull = default;
            if (!IsFalling || ragdoll == null || !ragdoll.IsActive || ragdoll.BodyCount == 0) return false;
            if (roadBodyFrame != Time.frameCount)
            {
                roadBodyFrame = Time.frameCount;
                roadBodyBounds = new Bounds(ragdoll.PelvisBody.position, Vector3.zero);
                foreach (var bone in ragdoll.AnatomicalColliders.Keys)
                {
                    if (bone.enabled) roadBodyBounds.Encapsulate(bone.bounds);
                    else roadBodyBounds.Encapsulate(new Bounds(bone.transform.position, Vector3.one * .22f));
                }
            }
            hull = new CityTrafficHull(roadBodyBounds.center, Quaternion.identity,
                new Bounds(Vector3.zero, roadBodyBounds.size));
            return true;
        }

        internal bool TryRoadFall(Vector3 direction)
        {
            if (!initialized || balanceState != BalanceState.Idle || !motor.InputEnabled ||
                !interactor.InputEnabled || SceneTransitionService.IsTransitioning || GameTimeScaleRuntime.IsPaused ||
                BarMinigameModalLock.IsAnyLocked || !motor.IsGrounded) return false;
            float side = Vector3.Dot(motor.transform.right, direction);
            var handoff = new PlayerRagdollHandoff(direction * .65f,
                Vector3.Cross(Vector3.up, direction) * 1.15f, direction, motor.transform.position, side);
            BeginFall(handoff);
            return true;
        }

        internal void PrepareBlackoutCut()
        {
            if (balanceState != BalanceState.Idle) CancelFall(true);
            nausea?.Cancel();
        }

        internal int BlackoutGroundSide(int fallback)
        {
            var registry = heroPresentation != null ? heroPresentation.Registry : null;
            if (registry == null) return fallback;
            Transform left = registry.Anchors.LeftGrip, right = registry.Anchors.RightGrip;
            return left != null && right != null && Mathf.Abs(left.position.y - right.position.y) > .05f
                ? (left.position.y < right.position.y ? -1 : 1) : fallback;
        }

        internal bool TrySeatFall(PlayerAnimatedInteractionController seat, Vector3 direction,
            Vector3 pivot, float angularSpeed)
        {
            if (!initialized || !isActiveAndEnabled || balanceState != BalanceState.Idle ||
                motor == null || seat == null || !seat.IsActive || seat.gameObject != motor.gameObject ||
                balance == null || ragdoll == null || !ragdoll.IsInitialized || ragdoll.IsActive ||
                SceneTransitionService.IsTransitioning || GameTimeScaleRuntime.IsPaused ||
                GameSessionState.BlackoutPending || BarMinigameModalLock.IsAnyLocked ||
                GameSessionState.IntoxicationLevel <= IntoxicationStageRules.BalanceThreshold) return false;

            float side = Vector3.Dot(motor.transform.right, direction);
            // Capture the loaded hip and reaching hand before ending the clip.
            var impact = new PlayerRagdollHandoff(direction * (.6f + .24f * angularSpeed),
                Vector3.Cross(Vector3.up, direction) * angularSpeed, direction, pivot, side);
            BeginFall(impact, seat);
            return true;
        }

        internal void BeginBlackoutFall(int side, PlayerAnimatedInteractionController interaction)
        {
            Vector3 direction = motor.transform.right * side;
            var handoff = new PlayerRagdollHandoff(direction * .9f,
                Vector3.Cross(Vector3.up, direction) * 1.6f, direction, motor.transform.position, side);
            BeginFall(handoff, interaction);
        }

        internal void BeginStreetRecovery(int side, PlayerRiseRoute route)
        {
            LockForRecovery();
            fallDirection = side;
            riseSide = side < 0 ? FootSide.Left : FootSide.Right;
            riseModel = CreateRiseModel();
            riseModel.StartOnStreet(route, riseSide);
            balanceState = BalanceState.Rising;
            balanceStateElapsed = 0f;
            fallAmount = 1f - riseModel.Output.Progress;
            riseResidual = Vector3.zero;
            waitingForLanding = finishFallAfterTerminalRiseFrame = false;
            ApplyPresentation();
        }

        private void LockForRecovery()
        {
            fallLock.TryCaptureAndDisable(
                interactor,
                cameraFollow,
                hud,
                BarMinigameModalLockOptions.BalanceCheck);
            motor?.SetInputEnabled(false);
            balance?.SetFrozen(true);
        }

        private void BeginFall(PlayerRagdollHandoff? roadImpact = null,
            PlayerAnimatedInteractionController interruptedSeat = null)
        {
            GameSessionState.FallPressure = 0;
            PlayerBalanceOutput output = balance != null
                ? balance.Output
                : PlayerBalanceOutput.Still;
            PlayerBalanceModel model = balance != null ? balance.Model : null;
            fallDirection = roadImpact?.SignedDirection ?? (output.FallDirection < 0f ? -1f : 1f);

            // Only a confirmed loss releases the grip. A recoverable lunge,
            // a blocked fall or a pause must keep the same item in the hand.
            droppedDuringFall = null;
            if (motor != null)
            {
                if (motor.TryGetComponent<PlayerVodkaBottleController>(out var drink))
                {
                    var held = drink.Bottle;
                    drink.DropForFall();
                    if (held && !drink.Bottle) droppedDuringFall = held.transform;
                }
                if (motor.TryGetComponent<PlayerStreetSmokingController>(out var smoke))
                {
                    int previous = smoke.DiscardCount;
                    smoke.DropForFall();
                    if (smoke.DiscardCount != previous) droppedDuringFall = smoke.LastButt;
                }
            }

            // The ragdoll takes the body FIRST: from the pose the late
            // layer wrote this frame (the topple's lean, the hands out
            // for the ground) and with the motion the model says it had.
            // Only then is the model frozen — freezing pushes a neutral
            // pose, and that must never precede the capture.
            if (ragdoll != null && balance != null)
            {
                PlayerRagdollHandoff handoff = roadImpact ?? balance.BuildRagdollHandoff();
                (playerPresentation as Player3DCharacterPresentation)
                    ?.SetFallAxis(handoff.FallAxis);
                if (interruptedSeat != null && interruptedSeat.DetachSeatPose())
                {
                    ragdoll.BeginSeated(handoff);
                }
                else if (!roadImpact.HasValue && model != null && model.FallCause != BalanceFallCause.Forced)
                {
                    Vector3 travel = motor != null ? motor.PlanarVelocity - motor.BalanceDriftVelocity : Vector3.zero;
                    ragdoll.BeginBalance(handoff, travel);
                }
                else
                {
                    ragdoll.Begin(handoff);
                }
            }

            // The seated pose is already detached. Release its input locks
            // before taking the recovery lock, without evaluating idle again.
            if (interruptedSeat != null && interruptedSeat.IsActive) interruptedSeat.CancelActiveInteraction();

            // The fall owns the interactor the way the old check did, and
            // the motor from the first frame: no input steers a man who
            // is already going down. The orbit stays the player's — he
            // may look around while he lies there.
            LockForRecovery();
            GameLog.Info(
                "balance",
                "lost",
                GameLog.Field(
                    "sequence",
                    episodeSequence),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "fall_direction",
                    fallDirection),
                GameLog.Field(
                    "fall_axis_forward",
                    output.FallAxis.y),
                GameLog.Field(
                    "fall_cause",
                    model != null ? model.FallCause.ToString() : "None"),
                GameLog.Field(
                    "fall_lean",
                    output.FallLeanDegrees),
                GameLog.Field(
                    "fall_speed",
                    output.FallVelocity.magnitude),
                GameLog.Field(
                    "topple_seconds",
                    model != null ? model.ToppleElapsed : 0f),
                GameLog.Field(
                    "lunges",
                    model != null ? model.LungesTaken : 0),
                GameLog.Field(
                    "topples",
                    model != null ? model.Topples : 0),
                GameLog.Field(
                    "instability",
                    balance != null ? balance.Instability : 0f),
                GameLog.Field(
                    "capture_point",
                    output.CapturePoint.x),
                GameLog.Field(
                    "steps_taken",
                    model != null ? model.StepsTaken : 0));
            balanceState = BalanceState.Falling;
            waitingForLanding = true;
            balanceStateElapsed = 0f;
            fallAmount = 0f;
            finishFallAfterTerminalRiseFrame = false;
            twitchTimer = 0f;
            downedInputHeld = false;
        }

        private void FinishFall()
        {
            GameLog.Info(
                "balance",
                "fall_recovered",
                GameLog.Field(
                    "sequence",
                    episodeSequence),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "fall_direction",
                    fallDirection),
                GameLog.Field(
                    "rise_side",
                    riseSide.ToString()),
                GameLog.Field(
                    "rise_seconds",
                    riseModel != null ? riseModel.Elapsed : 0f),
                GameLog.Field(
                    "slumps",
                    riseModel != null ? riseModel.SlumpsTaken : 0));
            Vector2 handback = riseModel != null
                ? riseModel.HandbackVelocity
                : Vector2.zero;
            if (heroPresentation && ragdoll && !GameSessionState.BlackoutPending)
                heroPresentation.RememberLanding(ragdoll.LandingPart, ragdoll.LandingSpeed, droppedDuringFall);
            droppedDuringFall = null;
            heroPresentation?.BeginRecoveryPoseTransition(0.48f);
            risePresentation?.SetRise(PlayerRisePose.None);
            ragdoll?.Cancel();
            fallLock.Restore();
            balanceState = BalanceState.Idle;
            balanceStateElapsed = 0f;
            fallAmount = 0f;
            finishFallAfterTerminalRiseFrame = false;
            riseModel = null;
            BeginNextEpisode(PostFallGraceDuration);
            // The wobble at the top is the first push the fresh model
            // gets: he does not start the next stagger from a standstill.
            if (handback.sqrMagnitude > 0f)
            {
                balance?.InjectPerturbation(handback);
            }
        }

        private void CancelFall(bool keepGrace)
        {
            droppedDuringFall = null;
            heroPresentation?.CancelRecoveryPoseTransition();
            GameLog.Info(
                "balance",
                "cancelled",
                GameLog.Field(
                    "sequence",
                    episodeSequence),
                GameLog.Field(
                    "state",
                    balanceState.ToString()),
                GameLog.Field(
                    "keep_grace",
                    keepGrace),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "delay_before_seconds",
                    GameSessionState
                        .BalanceCheckDelayRemaining));
            risePresentation?.SetRise(PlayerRisePose.None);
            ragdoll?.Cancel();
            fallLock.Restore();
            balanceState = BalanceState.Idle;
            balanceStateElapsed = 0f;
            fallAmount = 0f;
            finishFallAfterTerminalRiseFrame = false;
            riseModel = null;
            BeginNextEpisode(
                keepGrace &&
                GameSessionState.IntoxicationLevel >
                IntoxicationStageRules.BalanceThreshold
                    ? ModalExitGraceDuration
                    : 0f);
        }

        /// <summary>
        /// A fresh model for the next stagger: new seed from the next
        /// episode number, feet under him, and a grace the session keeps.
        /// </summary>
        private void BeginNextEpisode(float graceSeconds)
        {
            // Consume returns the episode just closed; the new one is the
            // number the session reports from now on, so a fall never
            // replays the stagger that caused it.
            GameSessionState.ConsumeBalanceCheckSequence();
            episodeSequence = GameSessionState.BalanceCheckSequence;
            if (balance != null)
            {
                balance.Reseed(
                    PlayerBalanceRules.EpisodeSeed(
                        GameSessionState.CitySeed,
                        episodeSequence));
                balance.SetFrozen(false);
            }

            if (graceSeconds > 0f)
            {
                ArmGrace(graceSeconds);
                // The balance controller runs before this one, so tell it
                // now rather than on the next update: a fall cannot be
                // lost again inside the grace, not even for one frame.
                balance?.SetFallsAllowedByLevel(false);
            }
            else
            {
                GameSessionState.SetBalanceCheckDelay(0f);
            }
        }

        private void ArmGrace(float seconds)
        {
            GameSessionState.SetBalanceCheckDelay(seconds);
            balance?.ArmGrace(seconds);
            GameLog.Info(
                "balance",
                "delay_armed",
                GameLog.Field(
                    "sequence",
                    episodeSequence),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "delay_seconds",
                    GameSessionState
                        .BalanceCheckDelayRemaining));
        }

        private bool HasStableBalanceSurface()
        {
            PlayerBalanceController.SampleSurface(motor.transform, out _, out bool supportsFall);
            return supportsFall;
        }

        private void ApplyPresentation()
        {
            motor?.SetSpeedMultiplier(
                currentProfile.SpeedMultiplier);
            playerPresentation?.SetIntoxication(
                currentProfile.Normalized);
            balance?.SetIntoxication(currentProfile.Normalized);

            // The 3D presentation takes the model's pose straight from the
            // balance controller; the legacy scalar lean is for anything
            // else that still listens to it, and would double the roll on
            // a presentation that already has the pose.
            float modelLean = balance != null && balance.IsActive
                ? balance.Output.LeanRollDegrees /
                  CameraLeanReferenceDegrees
                : 0f;
            float legacyLean = playerPresentation is IPlayerBalancePresentation
                ? 0f
                : modelLean;
            playerPresentation?.SetBalancePose(legacyLean);
            playerPresentation?.SetFallPose(
                fallDirection,
                fallAmount);
            if (balanceState == BalanceState.Rising && riseModel != null)
                risePresentation?.SetRise(PlayerRisePose.FromOutput(riseModel.Output));
            playerPresentation?.SetFallAnimation(
                GetFallAnimationPhase(),
                GetFallAnimationProgress());
            cameraFollow?.SetIntoxication(
                currentProfile.Normalized);
            float cameraLean = balance != null &&
                               balance.Instability > 0.3f
                ? modelLean * 0.5f
                : 0f;
            cameraFollow?.SetBalanceReaction(
                cameraLean,
                fallDirection,
                fallAmount);
            UpdateCameraFocus();
            bool hasEye = TryGetVertigoEye(out Vector3 eye);
            IntoxicationRenderState.Set(
                currentProfile,
                Time.unscaledTime,
                hasEye ? vertigoTwistRadians : 0f,
                hasEye ? vertigoCorePixels : Vector2.zero,
                eye);
            var hangover = heroPresentation != null ? GameSessionState.PerceivedHangover : default;
            IntoxicationRenderState.SetHangover(cameraFollow != null ? cameraFollow.Camera : null,
                hangover, heroPresentation != null ? heroPresentation.HangoverGlare * (1f - .78f * lightAdaptation) : 0f,
                hangover.Present ? HangoverNightFactor() : 0f, waveOrigin, waveDirection, waveAccent);
            lensDriver?.Apply(
                currentProfile.ChromaticAberration,
                currentProfile.LensDistortion);
            mutter?.SetState(currentProfile, IsFalling);
        }

        /// <summary>
        /// Advances the vertigo whirlpool. It rides the calendar delta like
        /// every other drunk perception effect — unscaled, so the water does
        /// not slow down with the world at the top level, and exactly zero
        /// while the game is paused, so a held frame does not keep spinning
        /// behind the menu.
        /// </summary>
        private void AdvanceVertigo(float deltaTime)
        {
            EnsureVertigo();
            bool gateOpen =
                GraphicsEffectsSettings.IntoxicationLensFxEnabled &&
                cameraFollow != null &&
                cameraFollow.CinematicMotionEnabled &&
                !cameraFollow.FixedPoseActive;
            if (!gateOpen)
            {
                // The toggle and the scripted shots cut the water rather
                // than fade it, exactly as the lens driver does: both are
                // flipped from a frame the player is already looking at.
                vertigo.Reset();
                vertigoTwistRadians = 0f;
                vertigoCorePixels = Vector2.zero;
                return;
            }

            float pace = Mathf.InverseLerp(
                IntoxicationStageRules.BalanceThreshold /
                (float)IntoxicationStageRules.MaximumLevel,
                1f,
                currentProfile.Normalized);
            vertigo.Advance(
                deltaTime,
                currentProfile.VertigoStrength,
                pace);
            vertigoTwistRadians = vertigo.TwistRadians;
            vertigoCorePixels = vertigo.CoreOffsetPixels;
        }

        private void EnsureVertigo()
        {
            vertigo ??= new IntoxicationVertigoModel(
                GameSessionState.CitySeed ^ VertigoSeedSalt);
        }

        /// <summary>
        /// The whirlpool's eye is the hero's own body: the pelvis lifted to
        /// his centre of mass while the presentation can name it — which
        /// carries the eye to where he actually lies through a fall — and the
        /// camera's focus point when it cannot.
        /// </summary>
        private bool TryGetVertigoEye(out Vector3 worldPosition)
        {
            if (TryGetPelvis(out Vector3 pelvis))
            {
                worldPosition = pelvis +
                                Vector3.up *
                                PlayerCameraFollow.FocusOverrideHeight;
                return true;
            }

            if (cameraFollow != null)
            {
                worldPosition = cameraFollow.CurrentFocusPoint;
                return true;
            }

            worldPosition = Vector3.zero;
            return false;
        }

        /// <summary>
        /// The camera follows the BODY through a fall: the capsule stays
        /// where he lost his feet while the ragdoll carries him up to a
        /// stride away, so the focus is pulled to the pelvis while he
        /// falls and lies, and released as the rise brings the root back
        /// under him (the pelvis and the root meet at the rise's end).
        /// </summary>
        private void UpdateCameraFocus()
        {
            if (cameraFollow == null)
            {
                return;
            }

            switch (balanceState)
            {
                case BalanceState.Falling:
                case BalanceState.Down:
                    if (TryGetPelvis(out Vector3 lying))
                    {
                        cameraFollow.SetFocusOverride(lying, 1f);
                        return;
                    }

                    break;
                case BalanceState.Rising:
                    if (TryGetPelvis(out Vector3 rising))
                    {
                        cameraFollow.SetFocusOverride(rising, fallAmount);
                        return;
                    }

                    break;
            }

            cameraFollow.ClearFocusOverride();
        }

        private bool TryGetPelvis(out Vector3 worldPosition)
        {
            Transform pelvis = null;
            if (ragdoll != null && ragdoll.IsInitialized && ragdoll.PelvisBody != null)
            {
                pelvis = ragdoll.PelvisBody.transform;
            }
            else if (playerPresentation is Player3DCharacterPresentation hero &&
                     hero.Registry != null)
            {
                pelvis = hero.Registry.Anchors.Pelvis;
            }

            worldPosition = pelvis != null ? pelvis.position : Vector3.zero;
            return pelvis != null;
        }

        private PlayerFallAnimationPhase GetFallAnimationPhase()
        {
            switch (balanceState)
            {
                case BalanceState.Falling:
                    return PlayerFallAnimationPhase.Falling;
                case BalanceState.Down:
                    return PlayerFallAnimationPhase.Down;
                case BalanceState.Rising:
                    return PlayerFallAnimationPhase.Rising;
                default:
                    return PlayerFallAnimationPhase.None;
            }
        }

        private float GetFallAnimationProgress()
        {
            switch (balanceState)
            {
                case BalanceState.Falling:
                    return Mathf.Clamp01(
                        balanceStateElapsed / FallDuration);
                case BalanceState.Down:
                    return Mathf.Clamp01(
                        balanceStateElapsed / DownDuration);
                case BalanceState.Rising:
                    // The rise model scrubs the clip: forward through
                    // its stages, back a little in a slump.
                    return riseModel != null
                        ? riseModel.Output.ClipTime
                        : Mathf.Clamp01(balanceStateElapsed / RisingDuration);
                default:
                    return 0f;
            }
        }

        private void Shutdown()
        {
            if (!initialized)
            {
                return;
            }

            if (balanceState != BalanceState.Idle)
            {
                CancelFall(true);
            }

            fallLock.Restore();
            motor?.SetSpeedMultiplier(1f);
            playerPresentation?.SetIntoxication(0f);
            playerPresentation?.SetBalancePose(0f);
            playerPresentation?.SetFallPose(0f, 0f);
            playerPresentation?.SetFallAnimation(
                PlayerFallAnimationPhase.None,
                0f);
            if (balance != null)
            {
                balance.SetIntoxication(0f);
                balance.SetFallsAllowedByLevel(false);
                balance.SetFrozen(false);
            }

            cameraFollow?.SetIntoxication(0f);
            cameraFollow?.SetBalanceReaction(0f, 0f, 0f);
            mutter?.Silence();
            nausea?.Shutdown();
            vomit?.Shutdown();
            cameraFollow?.ClearFocusOverride();
            IntoxicationRenderState.Clear();
            lensDriver?.Clear();
            initialized = false;
        }
    }
}
