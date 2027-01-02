using System;
using System.Collections;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class HomeInteriorRoot : MonoBehaviour, IResidentArrival
    {
        public bool IsInitialized { get; private set; }
        public HomeInteriorLayoutPlan Layout { get; private set; }
        public HomeBalconyLayoutPlan BalconyLayout
        {
            get;
            private set;
        }
        public HomeExteriorContextPlan ExteriorContext
        {
            get;
            private set;
        }
        public Transform Room { get; private set; }
        public Transform Balcony { get; private set; }
        public HomeBalconyFoldingDoorInteraction BalconyDoor { get; private set; }
        public Transform ExteriorView { get; private set; }
        public CityNightWorldResult ExteriorNight { get; private set; }
        public CityLightingPresentation ExteriorLighting { get; private set; }
        public CityPedestrianPlan PedestrianPlan { get; private set; }
        public CityPedestrianDirector Pedestrians { get; private set; }
        public CityBalconySmokerPlan BalconySmokerPlan
        {
            get;
            private set;
        }
        public CityBalconySmokerRuntime BalconySmokers
        {
            get;
            private set;
        }
        public PlayerRuntime Player { get; private set; }
        public PlayerAnimatedInteractionController AnimatedInteraction
        {
            get;
            private set;
        }
        public HomeBedInteraction Bed { get; private set; }
        public HomeSleepController Sleep { get; private set; }
        public HomeBedSurfaceDeformer BedSurface { get; private set; }
        public HomeBedInteractionPlan BedInteractionPlan
        {
            get;
            private set;
        }
        public HomeBalconySmokingPlan SmokingPlan
        {
            get;
            private set;
        }
        public HomeToiletInteraction ToiletScene
        {
            get;
            private set;
        }
        public HomeToiletPlungeInteraction ToiletPlunge { get; private set; }
        public HomeToiletChoiceInteraction ToiletChoice { get; private set; }
        public HomeShowerInteraction ShowerScene
        {
            get;
            private set;
        }
        public HomeTeethBrushingInteraction TeethBrushing
        {
            get;
            private set;
        }
        public HomeMirrorRehearsal Rehearsal { get; private set; }
        public HomeBathroomMirrorWorld BathroomMirror
        {
            get;
            private set;
        }
        public HomeBalconySmokingInteraction Smoking
        {
            get;
            private set;
        }
        public HomeSmokingMusicPlayer SmokingMusic
        {
            get;
            private set;
        }
        public HomeMusicPlayer Music { get; private set; }
        public HomeRefrigeratorPlan RefrigeratorPlan
        {
            get;
            private set;
        }
        public HomeRefrigeratorView Refrigerator
        {
            get;
            private set;
        }
        public HomeRefrigeratorInteraction RefrigeratorInteraction
        {
            get;
            private set;
        }
        public HomeAlarmClockPlan AlarmClockPlan
        {
            get;
            private set;
        }
        public HomeAlarmClock AlarmClock { get; private set; }
        public HomeArrivalKind Arrival { get; private set; }
        public RetroAudioService Audio { get; private set; }
        public HomeAmbiencePlayer Ambience { get; private set; }
        public HomeSoundscape Soundscape { get; private set; }
        public HomeInteriorAtmosphere Atmosphere { get; private set; }
        public HomeBalconyExteriorAtmosphere ExteriorAtmosphere
        {
            get;
            private set;
        }
        public HomeDayNightController DayNight { get; private set; }
        public PlayerCameraFollow CameraFollow { get; private set; }
        public HomeFixedCameraController FixedCamera { get; private set; }
        public HomeOcclusionRegistry OcclusionRegistry
        {
            get;
            private set;
        }
        public HomePlayerOcclusionController PlayerOcclusion
        {
            get;
            private set;
        }
        public IntoxicationStatusController IntoxicationStatus
        {
            get;
            private set;
        }
        public InteractionPromptView InteractionPrompt
        {
            get;
            private set;
        }
        public IntoxicationHudView IntoxicationHud
        {
            get;
            private set;
        }
        public HomeOpeningController Opening { get; private set; }
        public HomeDebugCityMapShortcut DebugCityMapShortcut
        {
            get;
            private set;
        }
        internal HomeQuietMoments Quiet { get; private set; }
        public HomeExit Exit { get; private set; }
        public InventoryController Inventory { get; private set; }
        public JournalController Journal { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }
        public MinigameDebugWindow DebugWindow { get; private set; }
        public HomeApartmentDayController ApartmentDays { get; private set; }
        public LockedDoorInteraction LockedRoomDoor { get; private set; }
        public CityBenchSitInteraction DiningSeat { get; private set; }
        public HomeWardrobeInteraction Wardrobe { get; private set; }
        public NarrativeInteraction Painting { get; private set; }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            Arrival = GameSessionState.ConsumeHomeArrival();
            LocationArrival.EnterInterior(Player, Layout.PlayerSpawn, RuntimeSceneSetup.EnsureHomeInterior(),
                IntoxicationStatus, IntoxicationHud, apartmentOrbit: true);
            ApartmentDays.ApplyOnArrival();
            DayNight.RefreshImmediate();
            FixedCamera.RestoreGameplayCamera();
        }

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// Behind a door (Stairwell -> Home) the build is pumped a frame at
        /// a time under black; New Game pumps the same steps under the shared
        /// loading screen. Standalone scenes/tests build synchronously.
        /// </summary>
        private void Initialize()
        {
            IEnumerator steps = InitializeSteps();
            if (!RuntimeComposition.TrySchedule(this, steps))
            {
                RuntimeComposition.RunSynchronously(steps);
            }
        }

        private IEnumerator InitializeSteps()
        {
            if (IsInitialized)
            {
                yield break;
            }

            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            Arrival = GameSessionState.ConsumeHomeArrival();
            Stopwatch timer = Stopwatch.StartNew();
            Stopwatch phaseTimer = Stopwatch.StartNew();
            Camera camera =
                RuntimeSceneSetup.EnsureHomeInterior();
            Audio = RetroAudioService.EnsureInstalled();
            GameLogPhases.Report("home", "runtime_setup", phaseTimer);
            yield return new CompositionStep("runtime_setup", 0.03f);
            phaseTimer.Restart();
            var prepared = SceneTransitionService.PreparedPassage;
            Layout = prepared?.FlatPlan ?? HomeInteriorLayoutPlanner.Generate();
            RefrigeratorPlan =
                HomeRefrigeratorPlan.Create(Layout);
            BalconyLayout =
                prepared?.BalconyPlan ?? HomeBalconyLayoutPlanner.Generate(Layout);
            GameLogPhases.Report("home", "layout", phaseTimer);
            yield return new CompositionStep("layout", 0.06f);
            phaseTimer.Restart();
            if (prepared != null) ExteriorContext = prepared.Context;
            else
            {
                int citySeed = GameSessionState.CitySeed;
                CityBlueprint blueprint = CityBlueprintCatalog.Resolve(GameSessionState.CityBlueprintId);
                CityGenerationSettings settings = CityGenerationSettings.Default;
                var ready = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, citySeed);
                if (ready != null) yield return ready;
                ExteriorContext = CityLayoutCache.GetOrCreateHomeExteriorContext(
                    CityLayoutCache.GetOrGenerate(blueprint, settings, citySeed));
            }
            CityPowerGrid.Install(this, ExteriorContext.Layout);
            GameLogPhases.Report("home", "exterior_context_plan", phaseTimer);
            yield return new CompositionStep("exterior_context", 0.30f);
            phaseTimer.Restart();
            if (prepared != null)
            {
                Room = prepared.TakeFlat(transform);
                ExteriorNight = prepared.Night;
            }
            else
            {
                Room = HomeInteriorWorldBuilder.Build(transform, Layout, BalconyLayout,
                    ExteriorContext, out CityNightWorldResult exteriorNight);
                ExteriorNight = exteriorNight;
            }
            GameLogPhases.Report("home", "room_build", phaseTimer);
            yield return new CompositionStep("room", 0.70f);
            phaseTimer.Restart();
            OcclusionRegistry =
                Room.GetComponent<HomeOcclusionRegistry>();
            if (OcclusionRegistry == null)
            {
                throw new InvalidOperationException(
                    "The generated Home is missing its occlusion registry.");
            }
            Refrigerator =
                Room.GetComponentInChildren<
                    HomeRefrigeratorView>(true);
            if (Refrigerator == null)
            {
                throw new InvalidOperationException(
                    "The generated Home is missing its refrigerator.");
            }
            AlarmClockPlan =
                HomeAlarmClockPlan.Create(Layout);
            AlarmClock =
                HomeAlarmClockBuilder.Build(
                    Room,
                    AlarmClockPlan,
                    OcclusionRegistry);
            if (Arrival != HomeArrivalKind.OpeningSleep)
            {
                AlarmClock.FollowSessionTime();
            }
            Balcony = Room.Find("Home Balcony");
            ExteriorView =
                Room.Find("Home Exterior View");
            GameObject atmosphereObject =
                new GameObject("Home Atmosphere");
            atmosphereObject.transform.SetParent(transform, false);
            Atmosphere =
                atmosphereObject.AddComponent<HomeInteriorAtmosphere>();
            HomeBathroomLightFixture bathroomLightFixture =
                Room.GetComponentInChildren<
                    HomeBathroomLightFixture>(true);
            if (bathroomLightFixture == null)
            {
                throw new InvalidOperationException(
                    "The generated Home is missing its bathroom light fixture.");
            }

            Atmosphere.Initialize(bathroomLightFixture);
            Atmosphere.AttachBedsideLamp(Room.GetComponent<HomeApartmentDressing>().BedsideShade);
            GameLogPhases.Report("home", "room_fixtures", phaseTimer);
            yield return new CompositionStep("room_fixtures", 0.74f);
            phaseTimer.Restart();

            GameObject ambienceObject =
                new GameObject("Home Ambience");
            ambienceObject.transform.SetParent(transform, false);
            Ambience =
                ambienceObject.AddComponent<HomeAmbiencePlayer>();
            GameObject soundscapeObject =
                new GameObject("Home Soundscape");
            soundscapeObject.transform.SetParent(transform, false);
            Soundscape =
                soundscapeObject.AddComponent<HomeSoundscape>();
            Soundscape.Initialize(
                GameSessionState.CitySeed,
                InteriorSoundscapeAnchorPlanner.CreateHomeWorld(
                    Layout,
                    BalconyLayout,
                    transform));
            Soundscape.BindBathroomFlicker(
                Atmosphere.BathroomFlicker);
            GameLogPhases.Report("home", "audio", phaseTimer);
            yield return new CompositionStep("audio", 0.76f);
            phaseTimer.Restart();

            GameObject ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform, false);
            InteractionPrompt =
                ui.AddComponent<InteractionPromptView>();
            IntoxicationHud =
                ui.AddComponent<IntoxicationHudView>();
            Player = PlayerFactory.Create(
                transform,
                Layout.PlayerSpawn,
                camera,
                new RoadWalkableArea(
                    BalconyLayout.WalkableRectangles),
                InteractionPrompt);
            AnimatedInteraction =
                Player.GameObject.GetComponent<
                    PlayerAnimatedInteractionController>();
            AnimatedInteraction.Initialize(Player, camera);
            BalconyDoor = Balcony.GetComponentInChildren<HomeBalconyFoldingDoorInteraction>();
            BalconyDoor.BindPlayer(Player, AnimatedInteraction);
            CityBroadcastDirector.Interior(transform,
                transform.TransformPoint(BalconyLayout.WindowCenter), this);

            CameraFollow =
                camera.GetComponent<PlayerCameraFollow>();
            if (CameraFollow == null)
            {
                CameraFollow =
                    camera.gameObject
                        .AddComponent<PlayerCameraFollow>();
            }

            CameraFollow.Initialize(
                camera,
                Player.GameObject.transform,
                true, apartmentOrbit: true);
            GameObject fixedCameraObject =
                new GameObject("Home Fixed Camera");
            fixedCameraObject.transform.SetParent(transform, false);
            FixedCamera =
                fixedCameraObject.AddComponent<
                    HomeFixedCameraController>();
            FixedCamera.Initialize(
                CameraFollow,
                Player.GameObject.transform,
                HomeCameraPlan.Create(Layout, BalconyLayout), BalconyDoor, Layout);
            DiningSeat = HomeDiningSeatPlan.Build(Room, Layout, Player, camera);
            Painting = HomeWallPainting.Build(Room);
            Wardrobe = Room.GetComponentInChildren<HomeWardrobeInteraction>();
            Wardrobe.Initialize(this);
            GameLogPhases.Report("home", "player_and_camera", phaseTimer);
            yield return new CompositionStep("player_and_camera", 0.82f);
            phaseTimer.Restart();
            PedestrianPlan = HomeExteriorPedestrianPlanner.Create(
                ExteriorContext,
                GameSessionState.CitySeed,
                out IWalkableArea pedestrianArea);
            Pedestrians = CityPedestrianFactory.Create(
                transform,
                PedestrianPlan,
                Player.GameObject.transform,
                pedestrianArea,
                CityPedestrianPopulationProfile.HomeBalcony);
            Pedestrians.enabled = false;
            BalconySmokerPlan = CityBalconySmokerPlan
                .Create(ExteriorContext.Layout)
                .TransformForHome(ExteriorContext);
            BalconySmokers = CityBalconySmokerFactory.Create(
                ExteriorView,
                BalconySmokerPlan);
            GameObject musicObject =
                new GameObject("Home Music");
            musicObject.transform.SetParent(transform, false);
            Music = musicObject.AddComponent<HomeMusicPlayer>();
            Music.Initialize(FixedCamera);
            GameObject exteriorAtmosphereObject =
                new GameObject("Home Balcony Exterior Atmosphere");
            exteriorAtmosphereObject.transform.SetParent(
                transform,
                false);
            ExteriorAtmosphere =
                exteriorAtmosphereObject.AddComponent<
                    HomeBalconyExteriorAtmosphere>();
            ExteriorAtmosphere.Initialize(
                camera,
                FixedCamera,
                ExteriorView,
                ExteriorNight,
                ExteriorContext,
                Player.GameObject.transform,
                BalconyLayout,
                Layout,
                GameSessionState.CitySeed);
            ExteriorAtmosphere.RainField.EnableSurfaceContacts(camera, ExteriorView,
                Player.GameObject.transform, balcony: Balcony, homeShelter: ExteriorAtmosphere.RainShelter);
            ExteriorAtmosphere.BindPedestrians(Pedestrians);
            ExteriorAtmosphere.BindBalconySmokers(BalconySmokers);
            var exteriorLightingObject = new GameObject("Home Balcony City Lighting");
            exteriorLightingObject.transform.SetParent(ExteriorView, false);
            ExteriorLighting = exteriorLightingObject.AddComponent<CityLightingPresentation>();
            ExteriorLighting.InitializeExterior(ExteriorView, camera,
                ExteriorNight.Atmosphere, () => ExteriorAtmosphere != null &&
                    ExteriorAtmosphere.IsBalconyVisibilityActive, ExteriorContext.Layout);
            ExteriorAtmosphere.BindLightingPresentation(ExteriorLighting);
            GameObject dayNightObject =
                new GameObject("Home Day Night");
            dayNightObject.transform.SetParent(transform, false);
            DayNight =
                dayNightObject.AddComponent<HomeDayNightController>();
            DayNight.BindWindowPanes(Balcony, BalconyDoor);
            DayNight.Initialize(
                Atmosphere,
                ExteriorAtmosphere,
                ExteriorNight);
            GameLogPhases.Report("home", "exterior_life", phaseTimer);
            yield return new CompositionStep("exterior_life", 0.90f);
            phaseTimer.Restart();
            BuildBedInteraction();
            var hero = (Player3DCharacterPresentation)Player.Visual;
            hero.BindHomeSlippers(Room.GetComponentInChildren<HomeApartmentDressing>(true), Bed);
            BuildRefrigeratorInteraction();
            BuildBalconySmokingInteraction();
            BuildBathroomSceneInteractions();
            BuildBathroomMirror();
            IntoxicationStatus =
                ui.AddComponent<IntoxicationStatusController>();
            IntoxicationStatus.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            BuildExit();
            if (Arrival == HomeArrivalKind.OpeningSleep)
            {
                BuildOpening();
            }

            DebugCityMapShortcut =
                ui.AddComponent<HomeDebugCityMapShortcut>();
            DebugCityMapShortcut.Initialize(Player);

            BuildLockedRoomDoor();
            GameLogPhases.Report("home", "interactions", phaseTimer);
            yield return new CompositionStep("interactions", 0.95f);
            phaseTimer.Restart();
            ApartmentDays = ui.AddComponent<HomeApartmentDayController>();
            HomeApartmentDressing dressing = Room.GetComponent<HomeApartmentDressing>();
            ApartmentDays.Initialize(this, dressing.ApplyDay);
            Sleep = ui.AddComponent<HomeSleepController>();
            Sleep.Initialize(this);
            DebugWindow = ui.AddComponent<MinigameDebugWindow>();
            DebugWindow.Initialize(Player, CameraFollow, IntoxicationHud);
            DebugWindow.BindHome(this, DebugCityMapShortcut, ApartmentDays);
            GameLogPhases.Report("home", "apartment_days", phaseTimer);
            phaseTimer.Restart();

            BuildPlayerOcclusion(camera);
            GameLogPhases.Report("home", "player_occlusion", phaseTimer);
            yield return new CompositionStep("player_occlusion", 0.97f);
            phaseTimer.Restart();

            Inventory = ui.AddComponent<InventoryController>();
            Inventory.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            Journal = ui.AddComponent<JournalController>();
            Journal.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            PauseMenu = ui.AddComponent<PauseMenuController>();
            PauseMenu.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            if (Arrival == HomeArrivalKind.NewGameSleep) BuildOpening();
            if (Arrival == HomeArrivalKind.DebugSleep)
            {
                // The normal bed owns the sleep loop and the E prompt. It can
                // acquire the player only once the transition releases input.
                if (SceneTransitionService.IsTransitioning)
                    SceneTransitionService.DestinationReady += StartDebugSleep;
                else StartDebugSleep(gameObject.scene.name);
            }
            GameLogPhases.Report("home", "ui_controllers", phaseTimer);

            Quiet = gameObject.AddComponent<HomeQuietMoments>();
            Quiet.Initialize(this);
            IsInitialized = true;
            yield return new CompositionStep("ready", 1f);
            timer.Stop();
            GameLog.Info(
                "home",
                "initialize_completed",
                GameLog.Field("seed", GameSessionState.CitySeed),
                GameLog.Field(
                    "furniture_count",
                    Layout.Furniture.Count),
                GameLog.Field(
                    "refrigerator_slot_count",
                    RefrigeratorPlan.Slots.Count),
                GameLog.Field(
                    "camera_shot",
                    FixedCamera.ActiveShotKind.ToString()),
                GameLog.Field(
                    "balcony_height",
                    PlayerHomeBalconyGeometry
                        .ApartmentFloorElevation),
                GameLog.Field(
                    "exterior_lot_count",
                    ExteriorContext.NearbyLots.Count),
                GameLog.Field(
                    "exterior_pedestrian_spawn_anchor_count",
                    PedestrianPlan.Count),
                GameLog.Field(
                    "exterior_pedestrian_population",
                    Pedestrians.Profile.DaytimePopulation),
                GameLog.Field(
                    "exterior_pedestrian_band_anchors",
                    CountAnchorsInBand(
                        PedestrianPlan,
                        Player.GameObject.transform.position,
                        CityPedestrianDirector.MinimumSpawnDistance,
                        CityPedestrianDirector.MaximumSpawnDistance)),
                GameLog.Field(
                    "exterior_pedestrian_fallback_anchors",
                    CountAnchorsInBand(
                        PedestrianPlan,
                        Player.GameObject.transform.position,
                        CityPedestrianDirector.MinimumConnectedSpawnDistance,
                        CityPedestrianDirector.MaximumSpawnDistance)),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "arrival",
                    Arrival.ToString()),
                GameLog.Field(
                    "duration_ms",
                    timer.ElapsedMilliseconds));
        }

        private void StartDebugSleep(string scene)
        {
            SceneTransitionService.DestinationReady -= StartDebugSleep;
            if (scene != gameObject.scene.name || !isActiveAndEnabled) return;
            if (!Bed.BeginSleeping())
                throw new InvalidOperationException("Debug arrival could not start the bed sleep loop.");
            ShowSleepingSofa();
            AnimatedInteraction.PhaseChanged += FinishDebugWake;
        }

        internal void ShowSleepingSofa()
        {
            Bed.UseSlowWake();
            CameraFollow.BeginSofaShot(this);
        }

        private void FinishDebugWake(PlayerAnimatedInteractionPhase phase)
        {
            if (phase != PlayerAnimatedInteractionPhase.Idle) return;
            AnimatedInteraction.PhaseChanged -= FinishDebugWake;
            FixedCamera.RestoreGameplayCamera();
        }

        private void OnDestroy()
        {
            if (AnimatedInteraction != null) AnimatedInteraction.PhaseChanged -= FinishDebugWake;
            SceneTransitionService.DestinationReady -= StartDebugSleep;
            BalconySmokers?.Shutdown();
            BalconySmokers = null;
        }

        /// <summary>
        /// Reports how much of the bounded balcony anchor set each fog-hidden
        /// spawn ring can actually reach, so the exterior population is tuned
        /// against the reconstruction rather than the full city.
        /// </summary>
        private static int CountAnchorsInBand(
            CityPedestrianPlan plan,
            Vector3 origin,
            float minimumDistance,
            float maximumDistance)
        {
            float minimumSquared = minimumDistance * minimumDistance;
            float maximumSquared = maximumDistance * maximumDistance;
            int count = 0;
            for (int index = 0; index < plan.SpawnAnchors.Count; index++)
            {
                Vector3 position = plan.SpawnAnchors[index].Position;
                float deltaX = position.x - origin.x;
                float deltaZ = position.z - origin.z;
                float squared = (deltaX * deltaX) + (deltaZ * deltaZ);
                if (squared >= minimumSquared && squared <= maximumSquared)
                {
                    count++;
                }
            }

            return count;
        }

        private void BuildOpening()
        {
            GameObject openingObject =
                new GameObject("Home Opening");
            openingObject.transform.SetParent(transform, false);
            Opening =
                openingObject.AddComponent<
                    HomeOpeningController>();
            Opening.Initialize(this);
        }

        /// <summary>
        /// Built before the occlusion controller swaps registered renderers
        /// onto the dither material, so the mirrored copies keep the real
        /// materials for good and never dither.
        /// </summary>
        private void BuildBathroomMirror()
        {
            HomeBathroomMirrorOpening opening =
                Room.GetComponentInChildren<HomeBathroomMirrorOpening>(true);
            if (opening == null)
            {
                throw new InvalidOperationException(
                    "The generated Home is missing its bathroom mirror opening.");
            }

            GameObject mirrorObject =
                new GameObject(HomeBathroomMirrorWorld.RootName);
            mirrorObject.transform.SetParent(transform, false);
            BathroomMirror =
                mirrorObject.AddComponent<HomeBathroomMirrorWorld>();
            BathroomMirror.Initialize(this, opening);
        }

        private void BuildPlayerOcclusion(Camera camera)
        {
            GameObject occlusionObject =
                new GameObject("Home Player Occlusion");
            occlusionObject.transform.SetParent(transform, false);
            PlayerOcclusion =
                occlusionObject.AddComponent<
                    HomePlayerOcclusionController>();
            PlayerOcclusion.Initialize(
                this,
                camera,
                Player.Visual,
                OcclusionRegistry,
                FixedCamera);
        }

        private void BuildExit()
        {
            GameObject exitObject =
                new GameObject("Home Exit");
            exitObject.transform.SetParent(transform, false);
            exitObject.transform.localPosition =
                Layout.ExitPosition;
            BoxCollider trigger =
                exitObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Layout.ExitTriggerSize;
            Exit = exitObject.AddComponent<HomeExit>();
            Exit.Initialize(this);
            Vector3 localDock = new Vector3(
                Layout.ExitPosition.x,
                PlayerFactory.GroundedRootOffset,
                Layout.WalkableBounds.yMin +
                PlayerDoorActionPlan.DockBoundaryClearance);
            PlayerDoorActionTarget doorAction =
                exitObject.AddComponent<PlayerDoorActionTarget>();
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    exitObject.transform.position,
                    transform.TransformPoint(localDock),
                    transform.TransformDirection(Vector3.back)),
                // The entry spawn is above the boards while the capsule settles.
                // Only the initial approach gets this allowance. Keep the grip dock grounded.
                Mathf.Abs(Layout.PlayerSpawn.y - localDock.y) + PlayerMotor.InteractionVerticalTolerance);
            doorAction.BindTravel(DoorView.FlatOut, transform.TransformPoint(Vector3.back * (Layout.RoomSize.y * .5f)));
        }

        private void BuildLockedRoomDoor()
        {
            var door = new GameObject("Home Locked Room Interaction");
            door.transform.SetParent(transform, false);
            door.transform.localPosition = HomeLockedRoomPlan.TriggerPosition;
            BoxCollider trigger = door.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = HomeLockedRoomPlan.TriggerSize;
            var action = door.AddComponent<PlayerDoorActionTarget>();
            action.Configure(PlayerDoorActionPlan.CreateStationary(
                transform.TransformPoint(HomeLockedRoomPlan.DoorPosition),
                transform.TransformPoint(HomeLockedRoomPlan.DockPosition),
                transform.TransformDirection(Vector3.forward)));
            LockedRoomDoor = door.AddComponent<LockedDoorInteraction>();
            LockedRoomDoor.Configure("home.lockedRoomDoor.prompt", "home.lockedRoomDoor.missingKey",
                transform.TransformPoint(HomeLockedRoomPlan.HandlePosition));
            LockedRoomDoor.InstallInspection(this);
        }

        private void BuildBedInteraction()
        {
            BedInteractionPlan =
                HomeBedInteractionPlan.Create(Layout);
            GameObject bedObject =
                new GameObject("Home Bed Interaction");
            bedObject.transform.SetParent(transform, false);
            bedObject.transform.localPosition =
                BedInteractionPlan.TriggerCenter;
            BoxCollider trigger =
                bedObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = BedInteractionPlan.TriggerSize;

            Bed =
                bedObject.AddComponent<HomeBedInteraction>();
            Transform surfaceClutter =
                Room.Find(
                    HomeBedInteraction.SurfaceClutterName);
            Bed.Initialize(
                Player,
                AnimatedInteraction,
                BedInteractionPlan,
                surfaceClutter == null
                    ? null
                    : surfaceClutter.gameObject);
            BuildBedSurfaceDeformer();
        }

        private void BuildBedSurfaceDeformer()
        {
            Transform mattress = Room.Find("Home Bed Mattress");
            Transform pillow = Room.Find("Home Pillow");
            HomeBedDeformableSurface mattressSurface =
                mattress == null
                    ? null
                    : mattress
                        .GetComponent<HomeBedDeformableSurface>();
            HomeBedDeformableSurface pillowSurface =
                pillow == null
                    ? null
                    : pillow
                        .GetComponent<HomeBedDeformableSurface>();
            if (mattressSurface == null || pillowSurface == null)
            {
                return;
            }

            GameObject deformerObject =
                new GameObject("Home Bed Surface Deformer");
            deformerObject.transform.SetParent(transform, false);
            BedSurface =
                deformerObject
                    .AddComponent<HomeBedSurfaceDeformer>();
            BedSurface.Initialize(
                Player,
                AnimatedInteraction,
                Bed,
                mattressSurface,
                pillowSurface);
        }

        private void BuildRefrigeratorInteraction()
        {
            GameObject interactionObject =
                new GameObject("Home Refrigerator Interaction");
            interactionObject.transform.SetParent(transform, false);
            interactionObject.transform.localPosition =
                RefrigeratorPlan.TriggerCenter;
            BoxCollider trigger =
                interactionObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = RefrigeratorPlan.TriggerSize;

            RefrigeratorInteraction =
                interactionObject.AddComponent<
                    HomeRefrigeratorInteraction>();
            RefrigeratorInteraction.Initialize(
                this,
                RefrigeratorPlan,
                Refrigerator);
        }

        /// <summary>
        /// The three bathroom scenes. Each stands on its own trigger;
        /// the scene components own their modal capture, guided
        /// walk-in and camera work.
        /// </summary>
        private void BuildBathroomSceneInteractions()
        {
            // Only the choice has a trigger. The two action owners are siblings,
            // outside its parent chain, so the interactor cannot bypass the menu.
            var toiletObject = new GameObject("Home Toilet Interaction");
            toiletObject.transform.SetParent(transform, false);
            ToiletScene = toiletObject.AddComponent<HomeToiletInteraction>();
            ToiletScene.Initialize(this);

            var plungeObject = new GameObject("Home Toilet Plunge Interaction");
            plungeObject.transform.SetParent(transform, false);
            ToiletPlunge = plungeObject.AddComponent<HomeToiletPlungeInteraction>();
            ToiletPlunge.Initialize(this);

            var choiceObject = new GameObject("Home Toilet Choice Interaction");
            choiceObject.transform.SetParent(transform, false);
            choiceObject.transform.localPosition = new Vector3(3.30f, 0.9f, 1.40f);
            BoxCollider toiletTrigger = choiceObject.AddComponent<BoxCollider>();
            toiletTrigger.isTrigger = true;
            toiletTrigger.size = new Vector3(0.9f, 1.8f, 1.1f);
            ToiletChoice = choiceObject.AddComponent<HomeToiletChoiceInteraction>();
            ToiletChoice.Initialize(this);

            ShowerScene = BuildBathroomScene<HomeShowerInteraction>(
                "Home Shower Interaction",
                new Vector3(3.60f, 0.9f, 2.60f),
                new Vector3(1.2f, 1.8f, 1.2f));
            ShowerScene.Initialize(this);

            TeethBrushing =
                BuildBathroomScene<HomeTeethBrushingInteraction>(
                    "Home Teeth Brushing Interaction",
                    new Vector3(2.075f, 0.9f, 2.95f),
                    new Vector3(0.95f, 1.8f, 0.9f));
            TeethBrushing.Initialize(this);
            // The sink remains the only trigger for both actions.
            var rehearsal = new GameObject("Home Mirror Rehearsal");
            rehearsal.transform.SetParent(transform, false);
            Rehearsal = rehearsal.AddComponent<HomeMirrorRehearsal>();
            Rehearsal.Initialize(this);
        }

        private T BuildBathroomScene<T>(
            string objectName,
            Vector3 triggerCenter,
            Vector3 triggerSize)
            where T : HomeBathroomSceneInteraction
        {
            var interactionObject = new GameObject(objectName);
            interactionObject.transform.SetParent(transform, false);
            interactionObject.transform.localPosition = triggerCenter;
            BoxCollider trigger =
                interactionObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = triggerSize;
            return interactionObject.AddComponent<T>();
        }

        private void BuildBalconySmokingInteraction()
        {
            SmokingPlan =
                HomeBalconySmokingPlan.Create(
                    Layout,
                    BalconyLayout);

            GameObject musicObject =
                new GameObject("Home Smoking Music");
            musicObject.transform.SetParent(transform, false);
            SmokingMusic =
                musicObject.AddComponent<
                    HomeSmokingMusicPlayer>();

            GameObject interactionObject =
                new GameObject("Home Balcony Smoking Interaction");
            interactionObject.transform.SetParent(
                transform,
                false);
            interactionObject.transform.localPosition =
                SmokingPlan.TriggerCenter;
            BoxCollider trigger =
                interactionObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = SmokingPlan.TriggerSize;

            Smoking =
                interactionObject.AddComponent<
                    HomeBalconySmokingInteraction>();
            Smoking.Initialize(
                this,
                SmokingPlan,
                SmokingMusic);
        }
    }
}
