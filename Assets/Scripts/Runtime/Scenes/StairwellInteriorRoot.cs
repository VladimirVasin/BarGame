using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class StairwellInteriorRoot : MonoBehaviour, IResidentArrival
    {
        public bool IsInitialized { get; private set; }
        public StairwellArrivalKind Arrival { get; private set; }
        public StairwellLayoutPlan Layout { get; private set; }
        public StairwellWorldResult World { get; private set; }
        public PlayerRuntime Player { get; private set; }
        public RetroAudioService Audio { get; private set; }
        public StairwellMusicPlayer Music { get; private set; }
        public StairwellAmbiencePlayer Ambience { get; private set; }
        public StairwellSoundscape Soundscape { get; private set; }
        public StairwellInteriorAtmosphere Atmosphere
        {
            get;
            private set;
        }
        public PlayerCameraFollow CameraFollow { get; private set; }
        public StairwellFixedCameraController FixedCamera
        {
            get;
            private set;
        }
        public IntoxicationStatusController IntoxicationStatus
        {
            get;
            private set;
        }
        public StairwellStreetExit StreetExit { get; private set; }
        internal StairwellDoorAttempt DoorAttempt { get; set; }
        public StairwellWarehouseEntrance WarehouseEntrance { get; private set; }
        public StairwellLabyrinthPresentation LabyrinthPresentation { get; private set; }
        public StairwellLabyrinthPuzzles LabyrinthPuzzles { get; private set; }
        public StairwellEncounterController Encounter { get; private set; }
        public StairwellApartmentEntrance ApartmentEntrance
        {
            get;
            private set;
        }
        public StairwellCatPlan CatPlan { get; private set; }
        public StairwellCatFeedingPlan CatFeedingPlan
        {
            get;
            private set;
        }
        public StairwellCatActor Cat { get; private set; }
        public NarrativeInteraction CatReliefInspection { get; private set; }

        public StairwellCatInteraction CatInteraction
        {
            get;
            private set;
        }
        public BoxCollider CatTrigger { get; private set; }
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
        public PlayerAnimatedInteractionController
            AnimatedInteraction { get; private set; }
        public InventoryTargetInteractionController
            TargetInteraction { get; private set; }
        public StairwellQuestDescentBlocker DescentBlocker
        {
            get;
            private set;
        }
        public InventoryController Inventory { get; private set; }
        public JournalController Journal { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Stairwell);
            Arrival = GameSessionState.ConsumeStairwellArrival();
            if (Layout.IsCorrupted) Arrival = StairwellArrivalKind.ApartmentDoor;
            LocationArrival.PlacePlayer(Player, Layout.GetSpawn(Arrival), ArrivalRotation);
            CameraFollow.Initialize(RuntimeSceneSetup.EnsureStairwellInterior(),
                Player.GameObject.transform, true, stairwell: this);
            IntoxicationStatus.Initialize(Player, CameraFollow, IntoxicationHud);
            if (FixedCamera) FixedCamera.RefreshSelection(true);
        }

        // Step away from the apartment door facing across the landing. The street
        // entrance and the broken landing retain their original forward heading.
        private Quaternion ArrivalRotation =>
            !Layout.IsCorrupted && Arrival == StairwellArrivalKind.ApartmentDoor
                ? Quaternion.LookRotation(Vector3.left)
                : Quaternion.identity;

        private void Awake()
        {
            CityPowerGrid.Install(this);
            Initialize();
        }

        private void Initialize()
        {
            if (IsInitialized)
            {
                return;
            }

            GameAudioMixer.ApplyProfile(GameAudioProfile.Stairwell);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            Stopwatch timer = Stopwatch.StartNew();
            Stopwatch phaseTimer = Stopwatch.StartNew();
            Camera camera =
                RuntimeSceneSetup.EnsureStairwellInterior();
            Audio = RetroAudioService.EnsureInstalled();
            GameLogPhases.Report("stairwell", "runtime_setup", phaseTimer);
            phaseTimer.Restart();
            var prepared = SceneTransitionService.PreparedPassage;
            Layout = prepared?.Layout ?? StairwellLayoutPlanner.Generate(GameSessionState.HomeSleepAppearanceActive);
            GameLogPhases.Report("stairwell", "layout", phaseTimer);
            phaseTimer.Restart();
            Atmosphere = prepared?.TakeStreetAtmosphere(transform);
            World = prepared?.TakeWorld(transform) ?? StairwellWorldBuilder.Build(transform, Layout);
            GameLogPhases.Report("stairwell", "world_build", phaseTimer);
            phaseTimer.Restart();

            if (!Atmosphere)
            {
                var atmosphereObject = new GameObject("Stairwell Atmosphere");
                atmosphereObject.transform.SetParent(transform, false);
                Atmosphere = atmosphereObject.AddComponent<StairwellInteriorAtmosphere>();
                Atmosphere.Initialize(Layout.IsCorrupted, camera);
            }

            GameObject musicObject =
                new GameObject("Stairwell Music");
            musicObject.transform.SetParent(transform, false);
            Music =
                musicObject.AddComponent<StairwellMusicPlayer>();
            Ambience = prepared?.TakeStreetAmbience(transform);
            if (!Ambience)
            {
                var ambienceObject = new GameObject("Stairwell Ambience");
                ambienceObject.transform.SetParent(transform, false);
                Ambience = ambienceObject.AddComponent<StairwellAmbiencePlayer>();
            }
            GameObject soundscapeObject =
                new GameObject("Stairwell Soundscape");
            soundscapeObject.transform.SetParent(transform, false);
            Soundscape =
                soundscapeObject.AddComponent<
                    StairwellSoundscape>();
            Soundscape.Initialize(
                GameSessionState.CitySeed,
                InteriorSoundscapeAnchorPlanner
                    .CreateStairwellWorld(
                        Layout,
                        transform));
            GameLogPhases.Report("stairwell", "atmosphere_and_audio", phaseTimer);
            phaseTimer.Restart();

            GameObject ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform, false);
            InteractionPrompt =
                ui.AddComponent<InteractionPromptView>();
            IntoxicationHud =
                ui.AddComponent<IntoxicationHudView>();

            Arrival =
                GameSessionState.ConsumeStairwellArrival();
            // The corrupted composition has no lower compartment. A debug or
            // stale street arrival uses the same supported return platform.
            if (Layout.IsCorrupted) Arrival = StairwellArrivalKind.ApartmentDoor;
            Vector3 spawn = Layout.GetSpawn(Arrival);
            // Ordinary spawns start above the floor and settle under gravity.
            // At a live handoff the outgoing capsule is already grounded.
            if (prepared && Arrival == StairwellArrivalKind.StreetDoor)
                spawn.y = Layout.StreetElevation + PlayerFactory.GroundedRootOffset;
            Player = PlayerFactory.Create(
                transform,
                spawn,
                camera,
                Layout.IsCorrupted
                    ? new StairwellWalkableArea(Layout, World.Root, GameSessionState.StairwellLabyrinthPuzzles)
                    : (IWalkableArea)new RoadWalkableArea(Layout.WalkableRectangles),
                InteractionPrompt);
            CameraFollow =
                camera.GetComponent<PlayerCameraFollow>();
            if (CameraFollow == null)
            {
                CameraFollow =
                    camera.gameObject
                        .AddComponent<PlayerCameraFollow>();
            }

            Player.GameObject.transform.rotation = ArrivalRotation;
            CameraFollow.Initialize(camera, Player.GameObject.transform, true, stairwell: this);
            if (Layout.IsCorrupted)
            {
                var fixedCameraObject = new GameObject("Stairwell Fixed Camera");
                fixedCameraObject.transform.SetParent(transform, false);
                FixedCamera = fixedCameraObject.AddComponent<StairwellFixedCameraController>();
                FixedCamera.Initialize(CameraFollow, Player.GameObject.transform,
                    StairwellFixedCameraController.CreateDefaultShots(Layout));
                FixedCamera.ConfigureLabyrinth(World.Root, Layout.Labyrinth);
            }
            AnimatedInteraction =
                Player.GameObject.GetComponent<
                    PlayerAnimatedInteractionController>();
            AnimatedInteraction.Initialize(Player, camera);
            TargetInteraction =
                ui.AddComponent<
                    InventoryTargetInteractionController>();
            TargetInteraction.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            GameLogPhases.Report("stairwell", "player_and_camera", phaseTimer);
            phaseTimer.Restart();
            if (Layout.IsCorrupted) BuildCatReliefInspection();
            else BuildCat(camera);
            GameLogPhases.Report("stairwell", "cat", phaseTimer);
            phaseTimer.Restart();
            IntoxicationStatus =
                ui.AddComponent<IntoxicationStatusController>();
            IntoxicationStatus.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            BuildExits();
            if (Layout.IsCorrupted)
            {
                BuildWarehouseEntrance();
                LabyrinthPresentation = World.Root.Find("Stairwell Labyrinth").GetComponent<StairwellLabyrinthPresentation>();
                Atmosphere.ConfigureLabyrinth(Layout.Labyrinth, World.Root, Player.GameObject.transform, Soundscape,
                    LabyrinthPresentation.Rooms);
                LabyrinthPresentation.Initialize(Player, AnimatedInteraction, Atmosphere, Soundscape);
                LabyrinthPuzzles = LabyrinthPresentation.GetComponent<StairwellLabyrinthPuzzles>();
                LabyrinthPuzzles.Initialize(Player, AnimatedInteraction, Atmosphere, Soundscape);
                Encounter = gameObject.AddComponent<StairwellEncounterController>();
                Encounter.Initialize(this);
            }
            if (!Layout.IsCorrupted)
            {
                GameObject blockerObject = new GameObject(
                    "Stairwell Quest Descent Blocker");
                blockerObject.transform.SetParent(transform, false);
                DescentBlocker =
                    blockerObject.AddComponent<
                        StairwellQuestDescentBlocker>();
                DescentBlocker.Initialize(
                    transform,
                    Player,
                    InteractionPrompt,
                    Layout);
            }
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
            GameLogPhases.Report("stairwell", "exits_and_ui", phaseTimer);

            IsInitialized = true;
#if SURFACE_CACHE
            if (!Layout.IsCorrupted)
                Rendering.InteriorSurfaceCacheGi.Install(this, camera);
#endif
            timer.Stop();
            GameLog.Info(
                "stairwell",
                "initialize_completed",
                GameLog.Field("arrival", Arrival.ToString()),
                GameLog.Field(
                    "spawn_x",
                    Player.GameObject.transform.position.x),
                GameLog.Field(
                    "spawn_y",
                    Player.GameObject.transform.position.y),
                GameLog.Field(
                    "spawn_z",
                    Player.GameObject.transform.position.z),
                GameLog.Field(
                    "stair_count",
                    World.StairColliders.Count),
                GameLog.Field(
                    "light_count",
                    Atmosphere.PracticalLights.Count),
                GameLog.Field(
                    "cat_present",
                    Cat != null),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "duration_ms",
                    timer.ElapsedMilliseconds));
        }

        private void BuildCat(Camera camera)
        {
            CatPlan = StairwellCatPlan.Create(Layout);
            CatFeedingPlan = StairwellCatFeedingPlan.Create(
                Layout,
                CatPlan);
            GameObject catObject =
                new GameObject("Stairwell Cat");
            catObject.transform.SetParent(transform, false);
            catObject.transform.localPosition =
                CatPlan.VisualLocalPosition;

            CatTrigger = catObject.AddComponent<BoxCollider>();
            CatTrigger.isTrigger = true;
            CatTrigger.center = CatPlan.TriggerLocalCenter;
            CatTrigger.size = StairwellCatPlan.TriggerSize;

            StairwellCatRigAnchors catAnchors =
                StairwellCatFactory.CreateVisual(
                    catObject.transform);
            Cat = catObject.AddComponent<StairwellCatActor>();
            Cat.Initialize(
                camera,
                Player.GameObject.transform,
                catAnchors);
            CatInteraction =
                catObject.AddComponent<
                    StairwellCatInteraction>();
            CatInteraction.Initialize(
                transform,
                transform.TransformPoint(
                    CatPlan.InteractionLocalPosition),
                Player,
                Cat,
                AnimatedInteraction,
                TargetInteraction,
                CatFeedingPlan);
        }

        private void BuildCatReliefInspection()
        {
            Transform subject = World.CatRelief;
            var staging = NarrativeStagingPlan.Standing(
                transform.TransformPoint(new Vector3(2.45f, Layout.ApartmentElevation, -3.90f)),
                transform.rotation * Quaternion.LookRotation(new Vector3(-1f, 0f, .8f)),
                World.CatReliefBounds, transform.right,
                NarrativeCameraMode.ObjectCloseUp,
                transform.TransformDirection(new Vector3(-.24f, .02f, -1f).normalized),
                authoredFocusBoundsOnly: true, cameraTransition: NarrativeCameraTransition.Cut);
            var definition = new NarrativeInteractionDefinition("stairwell-cat-relief",
                "interaction.inspect_cat_relief", System.Array.Empty<NarrativePage>(), silent: true);
            CatReliefInspection = subject.gameObject.AddComponent<NarrativeInteraction>();
            CatReliefInspection.PlayerToHide = Player.PresentationVisibility;
            CatReliefInspection.Configure(definition, subject, staging,
                transform.TransformPoint(new Vector3(1.45f, 4.12f, -3.68f)), interactionRadius: 1.25f);
        }

        private void BuildWarehouseEntrance()
        {
            StairwellLabyrinthPlan route = Layout.Labyrinth;
            var entrance = new GameObject("Warehouse Story Entrance");
            entrance.transform.SetParent(World.Root, false);
            entrance.transform.localPosition = route.DoorPosition + Vector3.up;
            BoxCollider trigger = entrance.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(2.3f, 2.4f, 2.8f);
            var action = entrance.AddComponent<PlayerDoorActionTarget>();
            action.Configure(PlayerDoorActionPlan.CreateStationary(entrance.transform.position,
                World.Root.TransformPoint(route.DoorActionRoot), World.Root.TransformDirection(route.DoorForward)));
            action.BindTravel(DoorView.WarehouseIn, World.WarehouseDoor.position, keepDock: true);
            WarehouseEntrance = entrance.AddComponent<StairwellWarehouseEntrance>();
            WarehouseEntrance.Initialize(action);
        }

        private void BuildExits()
        {
            if (!Layout.IsCorrupted)
            {
                StairwellDoorAttempt.Install(this);
                GameObject street =
                    new GameObject("Street Exit Interaction");
                street.transform.SetParent(transform, false);
                street.transform.localPosition =
                    Layout.StreetExitPosition;
                BoxCollider streetTrigger =
                    street.AddComponent<BoxCollider>();
                streetTrigger.isTrigger = true;
                streetTrigger.size =
                    Layout.StreetExitTriggerSize;
                StreetExit =
                    street.AddComponent<StairwellStreetExit>();
                Vector3 streetDockLocal = Layout.StreetDoorActionRoot;
                PlayerDoorActionTarget streetDoorAction =
                    street.AddComponent<PlayerDoorActionTarget>();
                streetDoorAction.Configure(
                    PlayerDoorActionPlan.CreateStationary(
                        street.transform.position,
                        transform.TransformPoint(streetDockLocal),
                        transform.TransformDirection(Vector3.back)));
                streetDoorAction.BindTravel(DoorView.StreetOut, World.StreetDoor.position, keepDock: true);
            }

            GameObject apartment =
                new GameObject("Apartment Entrance Interaction");
            apartment.transform.SetParent(transform, false);
            apartment.transform.localPosition =
                Layout.ApartmentEntrancePosition;
            BoxCollider apartmentTrigger =
                apartment.AddComponent<BoxCollider>();
            apartmentTrigger.isTrigger = true;
            apartmentTrigger.size =
                Layout.ApartmentEntranceTriggerSize;
            ApartmentEntrance =
                apartment.AddComponent<
                    StairwellApartmentEntrance>();
            Vector3 apartmentDockLocal = Layout.ApartmentDoorActionRoot;
            PlayerDoorActionTarget apartmentDoorAction =
                apartment.AddComponent<PlayerDoorActionTarget>();
            apartmentDoorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    apartment.transform.position,
                    transform.TransformPoint(apartmentDockLocal),
                    transform.TransformDirection(Vector3.right)));
            apartmentDoorAction.BindTravel(DoorView.FlatIn, World.ApartmentDoor.position, keepDock: true);
        }
    }
}
