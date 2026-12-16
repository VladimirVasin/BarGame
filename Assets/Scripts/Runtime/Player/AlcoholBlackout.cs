using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // Signed lean is in the actor's frame. Positive angles tip the body toward its right boot.
    internal struct BlackoutBodyPose
    {
        internal float Lean, Buckle, Catch, TurnLag;
        internal Vector3 SkyDirection;
    }

    /// <summary>One episode across the interior exit, then three discontinuities on the same street.</summary>
    [DefaultExecutionOrder(90)]
    internal sealed class AlcoholBlackout : MonoBehaviour
    {
        private enum Phase { Counter, Walking, Closing, Covered, Travelling, Dreaming, Opening, Waking }
        private static AlcoholBlackout active;
        private PlayerMotor motor;
        private PlayerCameraFollow follow;
        private Player3DCharacterPresentation hero;
        private PlayerBalanceController balance;
        private PlayerAnimatedInteractionController interaction;
        private PlayerVodkaBottleController bottle;
        private float lensLean, previousYaw, turnLag, catchAt;
        private const float FallLead = 1.12f;
        private bool missedStep, scuffPending, visibleFall;
        private IntoxicationStatusController status;
        private ICityMapTeleportGround ground;
        private System.Random random;
        private Vector3 origin;
        private string exterior;
        private int generation, cuts, side;
        private float elapsed, duration, clock, closure, strength, focusLoss;
        private float eclipse;
        private Vector3 sunDirection;
        private Light barSpill;
        private BlackoutPoppyDream dream;
        private BlackoutWakePoppy flower;
        private HangoverTitleOverlay wakeTitle;
        internal static float WakeTitleAge => active?.wakeTitle?.Age ?? -1f;
        internal static Camera FieldCamera => active?.dream?.View;
        internal static float FieldSeconds => active != null && active.phase == Phase.Dreaming ? active.elapsed : -1f;
        internal static Vector3 CitySunDirection => active != null ? active.sunDirection : Vector3.up;
        internal static float CoronaPhase => active != null ? Mathf.Repeat(active.clock * .19f, Mathf.PI * 2f) : 0f;
        internal static float CityLightFor(Camera view) => active != null && active.boundExterior &&
            active.exterior == SceneIds.City && active.follow != null && active.follow.Camera == view ? active.eclipse : 0f;
        internal static float CitySkyFor(Camera view) => active != null && active.cuts < 3 ? CityLightFor(view) : 0f;

        private const float PeakWorldTempo = .75f;
        private float worldTempoCeiling = 1f;
        private Phase phase;
        private AudioMixer mixer;
        private BlackoutStereoField stereo;
        private float baseCutoff, baseGain;
        private bool ownsMix, ownsShot, boundExterior, deferredCheckpoint;
        private Transform pelvis;
        private Vector3 wakeDirection, wakeOrigin;
        private Vector3 wakeCameraOffset;
        private float wakeStrain;
        private bool heardSlump;
        private bool standKeyWasDown;
        private PlayerRiseStage previousRise;
        internal static bool IsStreetWake(IntoxicationStatusController body) =>
            active != null && active.cuts == 3 && active.status == body;

        internal static float WorldTempoCeiling => active != null && GameSessionState.BlackoutPending &&
            active.generation == GameSessionState.SessionGeneration && !SessionCheckpointService.IsRestoring
            ? active.worldTempoCeiling : 1f;

        internal static float EyeClosure => active != null ? active.closure : 0f;
        internal static int CompletedCuts => active != null ? active.cuts : 0;
        internal static bool EyesOpenForWalking => active != null && active.phase == Phase.Walking;
        internal static bool InProgress => active != null;
        internal static bool ShowsStandPrompt(InteractionPromptView view) =>
            active != null && active.phase == Phase.Waking && active.status != null &&
            active.status.gameObject == view.gameObject && active.status.Rise?.WaitingForStand == true &&
            (active.wakeTitle == null || active.wakeTitle.Finished) &&
            !GameTimeScaleRuntime.IsPaused && !PauseMenuController.IsAnyPaused;
        internal static bool HoldsLyingPose => active != null && active.visibleFall;
        internal static bool HoldsStreetStart(IntoxicationStatusController body) =>
            active != null && active.status == body && (active.phase == Phase.Dreaming ||
                active.phase == Phase.Opening && (active.cuts != 2 || active.closure >= .999f));

        internal static Vector2? StreetMotion(IntoxicationStatusController body, PlayerRiseModel rise)
        {
            if (active == null || active.status != body || active.cuts == 0) return null;
            // One complete alternating stride, then let the planted hands release.
            return rise.Stage == PlayerRiseStage.Crawling && rise.CrawlPhase < 2f * Mathf.PI
                ? Vector2.up : Vector2.zero;
        }
        internal static bool CrossingScene => active != null && active.phase == Phase.Travelling;
        internal static bool AllowInput(GameInputContext context)
        {
            if (active == null || context == GameInputContext.PauseMenu || PauseMenuController.IsAnyPaused)
                return true;
            return context == GameInputContext.Movement && active.phase == Phase.Walking;
        }

        internal static Vector4 Lens(Camera camera)
        {
            if (active == null || active.follow == null || active.follow.Camera != camera ||
                !GraphicsEffectsSettings.IntoxicationLensFxEnabled) return Vector4.zero;
            return new Vector4(active.strength, active.lensLean, active.cuts, active.clock);
        }

        internal static float HalfTurnFor(Camera camera)
        {
            if (active == null || active.cuts is 0 or 3 || active.follow == null ||
                active.follow.Camera != camera || !GraphicsEffectsSettings.IntoxicationLensFxEnabled) return 0f;

            // Unlike the momentary lean, the eclipse clock holds its progress
            // across closed lids, grounded starts and pauses in every exterior.
            float t = Mathf.Clamp01((active.eclipse * 3f - 1f) * .5f);
            return t * t * (1.6f - .6f * t);
        }

        internal static float FocusFor(Camera camera, out Ray gaze)
        {
            gaze = default;
            if (active == null || active.follow == null || active.follow.Camera != camera || active.motor == null ||
                active.closure >= .999f || !GraphicsEffectsSettings.IntoxicationLensFxEnabled) return 0f;
            if (active.hero == null || !active.hero.TryGetSightline(out gaze))
            {
                Transform actor = active.motor.transform;
                gaze = new Ray(actor.position + Vector3.up * 1.55f, actor.forward);
            }
            if (active.cuts == 3)
                gaze = new Ray(camera.transform.position, active.WakeFocusPoint() - camera.transform.position);
            else if (active.visibleFall || active.cuts == 2 && (active.phase == Phase.Opening || active.phase == Phase.Waking))
            {
                // A tumbling head can point at the floor. Keep the falling body
                // readable within the same rotating lens as the street.
                gaze = new Ray(camera.transform.position, camera.transform.forward);
            }
            return active.focusLoss;
        }

        internal static void Observe(PlayerMotor player, PlayerCameraFollow camera, IntoxicationStatusController body)
        {
            if (!Application.isPlaying || !GameSessionState.BlackoutPending || player == null || camera == null ||
                SessionCheckpointService.IsRestoring || GameTimeScaleRuntime.IsPaused ||
                player.gameObject.scene != SceneManager.GetActiveScene()) return;
            if (active != null)
            {
                if (active.phase == Phase.Travelling && player.gameObject.scene.name == active.exterior &&
                    !SceneTransitionService.IsTransitioning && !active.boundExterior)
                {
                    active.Bind(player, camera, body);
                    active.deferredCheckpoint = true;
                    active.Enter(Phase.Covered, .12f);
                }
                return;
            }
            if (SceneTransitionService.IsTransitioning) return;
            var host = new GameObject("Alcohol blackout");
            DontDestroyOnLoad(host);
            active = host.AddComponent<AlcoholBlackout>();
            active.generation = GameSessionState.SessionGeneration;
            active.random = new System.Random(unchecked(GameSessionState.CitySeed * 397 ^
                GameSessionState.HeroCorruptionDose ^ GameSessionState.DrinksConsumed));
            active.side = active.random.Next(2) == 0 ? -1 : 1;
            active.Bind(player, camera, body);
            active.BeginMix();
            var bar = player.gameObject.scene.name == SceneIds.BarInterior
                ? FindAnyObjectByType<BarInteriorRoot>() : null;
            if (bar != null && bar.DrinkShop != null && bar.DrinkShop.HasSeatedPlayer)
                active.Enter(Phase.Counter, .45f + FallLead);
            else
                active.BeginWalking();
        }

        private void Bind(PlayerMotor player, PlayerCameraFollow camera, IntoxicationStatusController body)
        {
            if (stereo != null) Destroy(stereo);
            var listener = camera.Camera != null ? camera.Camera.GetComponent<AudioListener>() : null;
            stereo = listener != null ? listener.gameObject.AddComponent<BlackoutStereoField>() : null;
            stereo?.SetClosure(closure);
            stereo?.SetResonance(.72f);
            motor = player;
            hero = player.GetComponentInChildren<Player3DCharacterPresentation>();
            balance = player.GetComponent<PlayerBalanceController>();
            interaction = player.GetComponent<PlayerAnimatedInteractionController>();
            bottle = player.GetComponent<PlayerVodkaBottleController>();
            bottle?.DropForBlackout();
            bottle?.TryHoldContextualStow(this);
            if (player.TryGetComponent<PlayerStreetSmokingController>(out var smoking))
                smoking.DropForBlackout();
            pelvis = hero != null && hero.Registry != null ? hero.Registry.Anchors.Pelvis : null;
            previousYaw = player.transform.eulerAngles.y;
            follow = camera;
            status = body;
            origin = motor.transform.position;
            string scene = player.gameObject.scene.name;
            boundExterior = scene == SceneIds.City || scene == SceneIds.AlpineVillage || scene == SceneIds.MountainRoad;
            exterior = boundExterior ? scene : scene == SceneIds.MothersHouseInterior ? SceneIds.AlpineVillage : SceneIds.City;
            if (scene == SceneIds.BarInterior)
            {
                // The bar's only exterior glazing is the transom in its entrance.
                barSpill = new GameObject("Red spill through transom").AddComponent<Light>();
                barSpill.transform.position = BarInteriorLayoutPlanner.EntranceDoorColliderCenter + new Vector3(0f,.96f,.18f);
                barSpill.transform.rotation = Quaternion.LookRotation(new Vector3(.14f,-.36f,1f));
                barSpill.type = LightType.Spot;
                barSpill.spotAngle = 92f;
                barSpill.range = 8f;
                barSpill.color = new Color(1f,.11f,.065f);
                barSpill.intensity = 0f;
            }
            if (boundExterior)
            {
                var map = FindAnyObjectByType<CityMapController>();
                ground = map != null ? map.EnsureCurrentAreaGround() : null;
                if (scene == SceneIds.City) sunDirection = ChooseSunDirection(origin, follow.Camera.transform.forward);

            }
        }

        private void BeginWalking()
        {
            if (ownsShot)
            {
                follow.ClearFixedPose();
                ownsShot = false;
            }
            float seconds = cuts == 0 ? Range(18f, 22f) : cuts == 1 ? Range(32f, 38f) : Range(46f, 54f);
            catchAt = seconds * Range(.38f, .58f);
            missedStep = scuffPending = false;
            previousYaw = motor.transform.eulerAngles.y;
            turnLag = 0f;
            Enter(Phase.Walking, seconds);
        }

        private static float Peak(int leg) => leg == 0 ? .34f : leg == 1 ? .69f : 1f;
        private static float Residue(int leg) => leg == 0 ? 0f : leg == 1 ? .21f : .50f;

        private void Walk(float t, float dt)
        {
            if (cuts == 0 && interaction != null && interaction.CanUseStationarySeat &&
                (bottle == null || !bottle.OccupiesHand)) interaction.RequestExit();
            float yaw = motor.transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(previousYaw, yaw) / Mathf.Max(.001f, dt);
            previousYaw = yaw;
            turnLag = Mathf.Lerp(turnLag, Mathf.Clamp(yawRate / 95f, -1f, 1f), 1f - Mathf.Exp(-4f * dt));

            float timeToCut = duration - elapsed;
            float sinceCatch = elapsed - catchAt;
            float catchWeight = Smooth(sinceCatch / .48f) * (1f - Smooth((sinceCatch - .60f) / 1.4f));
            float buckle = Smooth((2.6f - timeToCut) / 1.35f);
            // The three walks share one progression; a closed-eye jump in the calendar
            // can lower the alcohol load, but the world keeps the last walk's tempo.
            float walkProgress = (cuts + Smooth(t)) / 3f;
            focusLoss = walkProgress;
            // The final street holds the completed eclipse while the player can still walk.
            eclipse = (cuts + Smooth(cuts == 2 ? elapsed / (duration - 14f) : t)) / 3f;
            if (barSpill != null) barSpill.intensity = 75f * eclipse;
            float fullDrinkTempo = 1f - IntoxicationPerceptionRules.MaximumTimeSlowdown;
            float targetTempo = Mathf.Lerp(fullDrinkTempo, PeakWorldTempo, walkProgress);
            // Also ease in when a single large dose crosses both thresholds in one frame.
            worldTempoCeiling = Mathf.MoveTowards(worldTempoCeiling, targetTempo, dt * .20f);
            strength = Mathf.Lerp(Residue(cuts), Peak(cuts), Smooth(t));
            float sway = Mathf.Sin(clock * .87f) * (.17f + .22f * strength);
            float catchSize = .32f + .28f * cuts;
            float lean = side * (sway * strength + catchWeight * catchSize + buckle * .98f);
            lensLean = Mathf.Clamp(lean + turnLag * strength * .38f, -1f, 1f);
            if (hero != null)
            {
                hero.BlackoutPose = new BlackoutBodyPose
                {
                    Lean = lean, Buckle = Mathf.Clamp01(.24f * strength + catchWeight * catchSize * .57f + buckle),
                    Catch = Mathf.Max(catchWeight * catchSize, buckle), TurnLag = turnLag * strength,
                    SkyDirection = cuts == 2 && timeToCut > 4f && Vector3.Dot(motor.transform.forward, sunDirection) > .79f
                        ? sunDirection : Vector3.zero
                };
            }
            if (!missedStep && sinceCatch >= 0f)
            {
                missedStep = true;
                scuffPending = true;
                if (balance != null && balance.IsActive && motor.IsGrounded)
                    balance.InjectPerturbation(new Vector2(side * (.30f + .20f * cuts), -.10f));
            }
            if (scuffPending && sinceCatch >= .32f)
            {
                if (sinceCatch > 1.55f || TrySoundPlantedBoot()) scuffPending = false;
            }
            // One clear breath of focus, then the failed recovery. The same visible
            // lean is handed to the ragdoll before the eyelids start their descent.
            if (cuts == 2)
            {
                float refocus = Smooth((4.1f - timeToCut) / .55f) * (1f - Smooth((3.4f - timeToCut) / .65f));
                strength *= 1f - .40f * refocus;
            }
            if (timeToCut <= FallLead) Fall();
            SetEar(0f);
            stereo?.SetRepeat(cuts > 0 ? Smooth((.58f - timeToCut) / .22f) * (.46f + .16f * cuts) : 0f);
        }

        private void Fall()
        {
            if (visibleFall) return;
            visibleFall = true;
            if (phase != Phase.Counter) TrySoundPlantedBoot();
            RetroAudio.PlayAt(RetroSfxId.HomeBedExhale, motor.transform.position);
            status?.BeginBlackoutFall(side, interaction);
        }

        private bool TrySoundPlantedBoot()
        {
            if (hero == null || hero.Registry == null || hero.IsClipActive || hero.RagdollPoseActive) return false;
            bool right = side > 0;
            var sample = right ? hero.RightFootGround : hero.LeftFootGround;
            if (!sample.HasSurface || (right ? hero.RightFootPlant : hero.LeftFootPlant) < .48f) return false;
            var boot = right ? hero.Registry.Anchors.RightFoot : hero.Registry.Anchors.LeftFoot;
            if (boot == null) return false;
            Vector3 point = boot.position;
            point.y = sample.HeelY;
            bool named = HeroFootstepGround.TryResolve(point, motor.transform, out var surface, out var contact);
            return RetroAudio.PlayAt(named ? HeroFootstepGround.ToSfx(surface) : RetroSfxId.Footstep,
                named ? contact : point, .55f + strength * .38f);
        }

        private void Enter(Phase next, float seconds)
        {
            phase = next;
            elapsed = 0f;
            duration = seconds;
        }

        private void BeginClosing() => Enter(Phase.Closing, .85f);

        private void Update()
        {
            if (!GameSessionState.BlackoutPending || generation != GameSessionState.SessionGeneration ||
                SessionCheckpointService.IsRestoring || SceneManager.GetActiveScene().name == SceneIds.MainMenu)
            {
                Finish(false);
                return;
            }
            if (phase == Phase.Travelling)
            {
                if (!SceneTransitionService.IsTransitioning && SceneManager.GetActiveScene().name != exterior)
                    Finish(false);
                return;
            }
            if (motor == null || !motor.isActiveAndEnabled || SceneTransitionService.IsTransitioning)
            {
                Finish(false);
                return;
            }
            if (GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused)
            {
                standKeyWasDown = Keyboard.current?.eKey.isPressed == true;
                dream?.SetPaused(true);
                stereo?.Bypass();
                return;
            }
            // One presentation timeline, including frame-stepped recording and the
            // first frame after a synchronous world build.
            float dt = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Mathf.Min(.15f, Time.unscaledDeltaTime);
            elapsed += dt;
            clock += dt;
            float t = Mathf.Clamp01(elapsed / duration);
            switch (phase)
            {
                case Phase.Counter:
                    // Let the last swallow register, then tip off the stool in view.
                    if (duration - elapsed <= FallLead) Fall();
                    if (t >= 1f) BeginClosing();
                    break;
                case Phase.Walking:
                    Walk(t, dt);
                    if (t >= 1f) BeginClosing();
                    break;
                case Phase.Closing:
                    // The upper lid droops, catches for an instant, then shuts.
                    closure = .85f * Smooth(t / .62f) + .15f * Smooth((t - .76f) / .24f);
                    SetEar(closure);
                    stereo?.SetRepeat(cuts > 0 ? (.46f + .16f * cuts) * (1f - Smooth(t / .28f)) : 0f);
                    if (t >= 1f) Enter(Phase.Covered, .38f);
                    break;
                case Phase.Covered:
                    SetEar(1f);
                    if (t < 1f) break; // Present at least one opaque frame before moving.
                    if (!boundExterior) TravelOutside();
                    else Cut();
                    break;
                case Phase.Dreaming:
                    dream.Tick(elapsed);
                    SetEar(Mathf.Lerp(.82f, .38f, Smooth((elapsed - 24f) / 3f)));
                    if (t >= 1f)
                    {
                        flower = dream.TakePoppy(this, hero, status?.Rise);
                        if (hero) hero.WakePoppy = flower;
                        dream.Dispose();
                        dream = null;
                        eclipse = .24f;
                        Enter(Phase.Opening, 9f);
                    }
                    break;
                case Phase.Opening:
                    if (cuts == 3) eclipse = .24f * (1f - Smooth(t));
                    // On the pavement the lids first crack, hesitate, then open.
                    // There is actual time awake on the ground before the first effort.
                    closure = cuts < 3 ? 1f - Smooth((elapsed - (duration - .85f)) / .85f) :
                        1f - .27f * Smooth((elapsed - 2.15f) / 1.2f) - .73f * Smooth((elapsed - 4.25f) / 2.1f);
                    strength = Mathf.Lerp(Peak(cuts - 1), cuts < 3 ? Residue(cuts) : .50f, Smooth(t));
                    if (cuts == 3) focusLoss = Mathf.Lerp(1f, .58f, Smooth(t));
                    lensLean = side * strength * .24f;
                    SetEar(cuts < 3 ? 1f - Smooth((elapsed - (duration - 1.38f)) / .92f) :
                        .38f - .04f * Smooth((elapsed - .94f) / 1.52f));
                    if (cuts == 3 && elapsed - dt < 1.6f && elapsed >= 1.6f)
                    {
                        if (GameSessionState.TryCommitBlackoutWake())
                        {
                            hero?.CorruptionAppearance?.ApplyLevel(GameSessionState.HeroCorruptionLevel);
                            wakeTitle = new HangoverTitleOverlay();
                        }
                        int contact = status != null ? status.BlackoutGroundSide(-side) : -side;
                        HeroFootstepGround.TryResolve(wakeOrigin, motor.transform, out FootstepGroundKind surface, out _);
                        bool damp = surface == FootstepGroundKind.Puddle || GameWeatherRules.EvaluateCurrent().HasRain;
                        GameSessionState.AddStreetSoil(contact, damp);
                    }
                    if (cuts == 3 && elapsed - dt < 2.14f && elapsed >= 2.14f)
                        RetroAudio.PlayAt(RetroSfxId.HomeBedCloth, wakeOrigin, .85f);
                    if (t >= 1f)
                    {
                        if (cuts == 3)
                            RetroAudio.PlayAt(RetroSfxId.HomeBedExhale, motor.transform.position, .78f);
                        Enter(Phase.Waking, 1f);
                    }
                    break;
                case Phase.Waking:
                    if (cuts < 3)
                    {
                        // Start the next walking interval only once both feet
                        // are under him. Holding movement cannot trap him crawling.
                        if (status == null || !status.IsFalling) BeginWalking();
                        break;
                    }
                    Wake(dt);
                    if (status == null || !status.IsFalling) Finish(true);
                    break;
            }
        }

        private void Wake(float dt)
        {
            var rise = status != null ? status.Rise : null;
            var stage = rise != null ? rise.Stage : PlayerRiseStage.Settling;
            var body = rise != null ? rise.Output : PlayerRiseOutput.Lying;
            var standKey = Keyboard.current?.eKey;
            bool down = standKey?.isPressed == true;
            bool stand = rise?.WaitingForStand == true && standKey != null && GameCursor.ApplicationFocused &&
                (standKey.wasPressedThisFrame || down && !standKeyWasDown);
            wakeTitle?.Advance(dt, body.HeadHold >= .76f, stand);
            if (stand) rise.RequestStand();
            standKeyWasDown = down;
            float progress = body.Progress;
            worldTempoCeiling = Mathf.Max(worldTempoCeiling, Mathf.Lerp(PeakWorldTempo, 1f, Smooth(progress)));
            wakeStrain = Mathf.MoveTowards(wakeStrain, body.SlumpActive ? 1f : 0f, dt * (body.SlumpActive ? 3.4f : 1.6f));
            focusLoss = .58f * (1f - progress) + .20f * wakeStrain;
            closure = .29f * wakeStrain;
            strength = .50f * (1f - progress) + .29f * wakeStrain;
            lensLean = side * (.11f * (1f - progress) + wakeStrain * .31f);
            float toss = flower?.Pan ?? 0f;
            SetEar(.34f * (1f - progress) + wakeStrain * .24f + toss * .21f);
            if (stage != previousRise)
            {
                if (stage == PlayerRiseStage.Stirring)
                    RetroAudio.PlayAt(RetroSfxId.HomeBedGasp, pelvis != null ? pelvis.position : wakeOrigin, .77f);
                else if (stage == PlayerRiseStage.Kneeling)
                    RetroAudio.PlayAt(RetroSfxId.HomeBedExhale, motor.transform.position, .79f);
                previousRise = stage;
            }
            if (body.SlumpActive && !heardSlump)
            {
                heardSlump = true;
                var grip = hero != null && hero.Registry != null
                    ? (rise.LeadFoot == FootSide.Left ? hero.Registry.Anchors.LeftGrip : hero.Registry.Anchors.RightGrip) : null;
                RetroAudio.PlayAt(RetroSfxId.HomeBedCloth, grip != null ? grip.position : wakeOrigin, 1f);
                RetroAudio.PlayAt(RetroSfxId.HomeBedExhale, pelvis != null ? pelvis.position : wakeOrigin, .98f);
            }
        }

        private void TravelOutside()
        {
            string scene = motor.gameObject.scene.name;
            Enter(Phase.Travelling, 0f);
            // The outgoing scene owns its camera and fallen rig.
            visibleFall = ownsShot = false;
            if (!SceneTransitionService.RequestLoad(exterior)) { Finish(false); return; }
            switch (scene)
            {
                case SceneIds.BarInterior: GameSessionState.PrepareCityReturn(); break;
                case SceneIds.PawnshopInterior: GameSessionState.PreparePawnshopReturn(); break;
                case SceneIds.CityHallInterior: GameSessionState.PrepareCityHallReturn(); break;
                case SceneIds.ChurchInterior: GameSessionState.PrepareChurchReturn(); break;
                case SceneIds.SupermarketInterior: GameSessionState.PrepareSupermarketReturn(); break;
                case SceneIds.MothersHouseInterior:
                    GameSessionState.PrepareAlpineVillageArrival(AlpineVillageArrivalKind.MothersHouseDoor); break;
                case SceneIds.HomeInterior:
                case SceneIds.StairwellInterior: GameSessionState.PrepareHomeReturn(); break;
            }
        }

        private void Cut()
        {
            if (cuts == 0)
            {
                var seat = motor.GetComponent<PlayerAnimatedInteractionController>();
                if (seat != null && seat.IsActive) seat.CancelActiveInteraction();
            }
            Physics.SyncTransforms();
            if (!BlackoutStreetGround.TryChoose(ground, random, origin, motor.transform.position, out Vector3 landing, cuts == 1 ? sunDirection : Vector3.zero))
            {
                // Try another set next frame. A blocked street or a narrow platform
                // can need a wider search; never transfer to unverified geometry.
                if (++searchBatches < 6) return;
                GameLog.Warning("intoxication", "blackout_no_safe_ground");
                Finish(false);
                return;
            }
            if (hero != null) hero.BlackoutPose = default;
            if (ownsShot)
            {
                follow.ReleaseFixedPoseToOrbit();
                ownsShot = false;
            }
            status?.PrepareBlackoutCut();
            visibleFall = false;
            searchBatches = 0;
            cuts++;
            int minutes = cuts == 3 ? random.Next(120, 241) : random.Next(5, 26);
            float equivalentSeconds = (float)(minutes / GameTimeState.GameMinutesPerRealSecond);
            GameSessionState.TryStartPreparedGameTime();
            GameSessionState.AdvanceGameTime(equivalentSeconds);
            GameSessionState.AdvanceIntoxicationRecovery(equivalentSeconds);
            motor.Teleport(landing);
            motor.transform.rotation = Quaternion.Euler(0f, Range(-180f, 180f), 0f);
            TurnTowardStreet(landing);
            follow.Snap();
            Physics.SyncTransforms();
            IntoxicationAudioDriver.ForgetPreviousPlace();
            stereo?.ForgetPlace();
            // Back, hands and knees, back. Only the last rise waits seated for E.
            status?.BeginStreetRecovery(side, cuts == 2 ? PlayerRiseRoute.AllFours : PlayerRiseRoute.Seated);
            if (cuts == 3)
            {
                wakeOrigin = landing;
                wakeDirection = motor.transform.forward * .63f + motor.transform.right * side * .76f;
            }
            side = -side;
            if (cuts == 3)
            {
                eclipse = 0f;
                dream = BlackoutPoppyDream.TryCreate(follow.Camera, hero);
                if (dream != null) { Enter(Phase.Dreaming, BlackoutPoppyDream.Seconds); return; }
            }
            Enter(Phase.Opening, cuts == 3 ? 9f : Range(1.8f, 2.5f));
        }

        // Keep the lost orientation, but prefer a view along the street to staring
        // straight at a facade. Only a handful of rays on each opaque transfer.
        private static Vector3 ChooseSunDirection(Vector3 origin, Vector3 forward)
        {
            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            Vector3 best = Vector3.up;
            float bestDistance = -1f;
            for (int i = 0; i < 8; ++i)
            {
                Vector3 direction = Quaternion.Euler(-17f, yaw + 45f * i, 0f) * Vector3.forward;
                float clear = Physics.Raycast(origin + Vector3.up * 1.6f, direction, out var hit, 160f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 160f;
                if (clear > bestDistance) { bestDistance = clear; best = direction; }
                if (clear >= 160f) break;
            }
            return best;
        }

        private void TurnTowardStreet(Vector3 landing)
        {
            float twist = side * Range(65f, 150f);
            float initialYaw = follow.ResolveFollowPose(landing).rotation.eulerAngles.y;
            Vector3 eye = landing + Vector3.up * 1.35f;
            float best = -1f, yaw = twist;
            for (int i = 0; i < 4; ++i)
            {
                float candidate = twist + 90f * i;
                if (Mathf.Abs(Mathf.DeltaAngle(0f, candidate)) < 55f) continue;
                Vector3 look = Quaternion.Euler(0f, initialYaw + candidate, 0f) * Vector3.forward;
                float front = Physics.Raycast(eye, look, out var hit, 12f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) ? hit.distance : 12f;
                float back = Physics.Raycast(eye, -look, out hit, 3f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) ? hit.distance : 3f;
                float room = Mathf.Min(front / 12f, back / 3f);
                if (room > best) { best = room; yaw = candidate; }
                if (room >= 1f) break;
            }
            if (cuts == 2 && sunDirection.sqrMagnitude > .5f)
            {
                float sunYaw = Mathf.Atan2(sunDirection.x, sunDirection.z) * Mathf.Rad2Deg;
                motor.transform.rotation = Quaternion.Euler(0f, sunYaw, 0f);
                yaw = Mathf.DeltaAngle(initialYaw, sunYaw - 5f * side);
                follow.RotatePitch(-11f - follow.TargetOrbitPitch);
            }
            follow.RotateYaw(yaw);
        }

        private int searchBatches;

        private void FrameCrawl(PlayerRiseModel rise)
        {
            // The waiting orbit faces the eclipse. Keep the moving torso in
            // the centre of the narrowing, rotated view until the knees lift.
            float blend = Smooth(Mathf.InverseLerp(.5f, 1f, rise.Output.Progress));
            Transform root = motor.transform;
            Vector3 body = Vector3.Lerp(pelvis.position, hero.Registry.Anchors.Chest.position, .55f);
            Vector3 offset = root.right * (side * 1.65f) - root.forward * 1.15f + Vector3.up * 1.15f;
            Pose orbit = follow.ResolveFollowPose(root.position);
            Vector3 eye = follow.ConstrainContextualCamera(body, Vector3.Lerp(body + offset, orbit.position, blend));
            if ((eye - body).sqrMagnitude < 1f)
                eye = follow.ConstrainContextualCamera(body, body + Vector3.up * 1.95f - root.forward * .86f);
            Vector3 aim = body - eye;
            if (aim.sqrMagnitude < .0001f) return;
            follow.SetFixedPose(eye, Quaternion.Slerp(Quaternion.LookRotation(aim), orbit.rotation, blend),
                Mathf.Lerp(72f, follow.FollowFieldOfView, blend));
            ownsShot = true;
        }

        private void LateUpdate()
        {
            if (follow == null || motor == null || phase == Phase.Travelling || phase == Phase.Dreaming || GameTimeScaleRuntime.IsPaused ||
                PauseMenuController.IsAnyPaused) return;
            if (cuts < 3)
            {
                if (cuts == 2 && (phase == Phase.Opening || phase == Phase.Waking) &&
                    pelvis != null && status != null && status.Rise != null)
                {
                    FrameCrawl(status.Rise);
                    return;
                }
                float beforeFall = phase == Phase.Walking ? duration - elapsed : 0f;
                if ((visibleFall || phase == Phase.Walking && beforeFall < 2.6f) && pelvis != null)
                {
                    Pose orbit = follow.ResolveFollowPose(motor.transform.position);
                    float blend = Smooth((2.6f - beforeFall) / (2.6f - FallLead));
                    Vector3 fallingEye = follow.ConstrainContextualCamera(pelvis.position,
                        orbit.position - Vector3.up * (.22f * blend));
                    if ((fallingEye - pelvis.position).sqrMagnitude < 1f)
                        fallingEye = follow.ConstrainContextualCamera(pelvis.position,
                            pelvis.position + Vector3.up * 1.85f - motor.transform.forward * .96f);
                    Quaternion fallingGaze = Quaternion.LookRotation(pelvis.position + Vector3.up * .18f - fallingEye);
                    follow.SetFixedPose(fallingEye, Quaternion.Slerp(orbit.rotation, fallingGaze, blend),
                        Mathf.Lerp(follow.FollowFieldOfView, 62f, blend));
                    ownsShot = true;
                }
                return;
            }
            flower?.AfterPose(motor.transform);
            Vector3 centre = WakeFocusPoint();
            Vector3 face = hero != null && hero.TryGetSightline(out Ray sight) ? sight.direction : motor.transform.forward;
            // Above an upturned face, beside the skull when it rests face down.
            // A fixed three-quarter bias keeps the camera on one side as he rolls.
            Vector3 horizontal = Vector3.ProjectOnPlane(face, Vector3.up);
            Vector3 desired = horizontal * .78f + wakeDirection * .32f +
                Vector3.up * (.28f + Mathf.Max(0f, face.y) * .58f);
            desired = desired.normalized * Mathf.Lerp(.83f, 1.12f, status != null && status.Rise != null ? status.Rise.Output.Progress : 0f);
            float inspect = flower?.Inspect ?? 0f;
            float pan = flower?.Pan ?? 0f;
            // Arc across the hand and face. Follow just the start of the throw,
            // then drift back to the temples even if the player waits to stand.
            Vector3 threeQuarter = motor.transform.forward * .76f - motor.transform.right * .68f + Vector3.up * .25f;
            desired = Vector3.Slerp(desired, threeQuarter, inspect);
            desired = Quaternion.AngleAxis(7f * Mathf.Sin(clock * .71f) + 14f * pan, Vector3.up) * desired;
            desired += Vector3.up * (.039f * Mathf.Sin(clock * .93f) + .07f * pan);
            desired *= 1f + .038f * Mathf.Cos(clock * .64f);
            float dt = Mathf.Min(.15f, Time.unscaledDeltaTime);
            wakeCameraOffset = wakeCameraOffset == Vector3.zero ? desired :
                Vector3.Slerp(wakeCameraOffset, desired, 1f - Mathf.Exp(-3.2f * dt));
            Vector3 eye = follow.ConstrainContextualCamera(centre, centre + wakeCameraOffset);
            if ((eye - centre).sqrMagnitude < .16f)
                eye = follow.ConstrainContextualCamera(centre, centre + Vector3.up * .75f - wakeDirection * .25f);
            Vector3 aim = centre - eye;
            if (aim.sqrMagnitude < .00001f) return;
            float roll = side * (4f + wakeStrain * 3f) + Mathf.Sin(clock * .84f) * 1.6f - pan * 5f;
            Quaternion gaze = Quaternion.LookRotation(aim, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            follow.SetFixedPose(eye, gaze, 40f + 6f * wakeStrain - inspect * 4f + pan * 9f);
            ownsShot = true;
        }

        private Vector3 WakeFocusPoint()
        {
            if (hero != null && hero.Registry != null)
            {
                var bones = hero.Registry.Anchors;
                if (bones.Mouth != null && bones.Head != null && bones.Chest != null)
                {
                    Vector3 face = Vector3.Lerp(bones.Head.position, bones.Mouth.position, .72f) +
                        (bones.Head.position - bones.Chest.position).normalized * .065f;
                    if (flower == null || !flower.Posing) return face;
                    return face + Vector3.ClampMagnitude(flower.Bloom - face, .47f) * (.43f * flower.Inspect) +
                        motor.transform.right * (.10f * flower.Pan);
                }
                if (bones.Head != null) return bones.Head.position;
            }
            return pelvis != null ? pelvis.position + Vector3.up * .24f : motor.transform.position + Vector3.up * .5f;
        }

        private float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, t);

        private void BeginMix()
        {
            mixer = GameAudioMixer.Mixer;
            ownsMix = mixer != null && GameAudioMixer.EarCutoff.TryGetDry(out baseCutoff) &&
                GameAudioMixer.EarGain.TryGetDry(out baseGain);
        }

        private void SetEar(float closed)
        {
            // Street detail retreats before the shutter moves. Keep the district
            // audible between losses and leave headroom for the planted boot and breath.
            float release = phase == Phase.Waking && status != null && status.Rise != null &&
                status.Rise.Stage >= PlayerRiseStage.Standing ? 1f - Smooth(status.Rise.Output.StageProgress) : 1f;
            float pressure = Mathf.Clamp01(.38f * release + strength * .32f + Mathf.Abs(lensLean) * .1f);
            float tone = Mathf.Lerp(pressure, 1f, closed);
            if (stereo != null)
            {
                stereo.SetClosure(tone);
                stereo.SetResonance(release * (.72f + .28f * strength));
            }
            if (!ownsMix) return;
            GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Blackout,
                Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(20f, baseCutoff)), Mathf.Log(180f), tone)));
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Blackout, baseGain - 3f * pressure - 72f * closed * closed);
        }

        private void OnGUI()
        {
            // The render pass shapes partially closed lids. At full closure this
            // covers HUD and the gap between two scene cameras as well.
            if (PauseMenuController.IsAnyPaused) return;
            if (phase == Phase.Dreaming) TransitionBlackoutOverlay.Draw(dream.Shutter);
            else if (closure >= .999f) TransitionBlackoutOverlay.Draw(1f);
            else if (phase == Phase.Waking && follow != null) wakeTitle?.Draw(follow.Camera);
        }

        internal static float ClosureFor(Camera camera) => active != null && active.follow != null &&
            active.follow.Camera == camera ? active.closure : 0f;

        private void Finish(bool completed)
        {
            if (active != this) return;
            active = null;
            dream?.Dispose();
            dream = null;
            if (barSpill != null) Destroy(barSpill.gameObject);
            bottle?.ReleaseContextualStow(this);
            if (hero != null)
            {
                hero.BlackoutPose = default;
                hero.WakePoppy = null;
            }
            wakeTitle?.Dispose();
            wakeTitle = null;
            flower?.Dispose();
            flower = null;
            if (!completed && (visibleFall || cuts > 0) && status != null && status.IsFalling) status.PrepareBlackoutCut();
            if (generation == GameSessionState.SessionGeneration)
            {
                if (completed) GameSessionState.CompleteBlackoutRise();
                else GameSessionState.EndBlackout();
            }
            if (ownsShot && follow != null) follow.ReleaseFixedPoseToOrbit();
            if (ownsMix)
            {
                GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Blackout, null);
                GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Blackout, null);
            }
            if (completed && deferredCheckpoint) SessionCheckpointService.DestinationReady(exterior);
            if (stereo != null) Destroy(stereo);
            Destroy(gameObject);
        }

        private void OnDisable() { if (active == this) Finish(false); }
    }
}
