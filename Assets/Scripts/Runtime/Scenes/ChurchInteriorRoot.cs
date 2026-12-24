using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class ChurchInteriorRoot : MonoBehaviour, IResidentArrival
    {
        public bool IsInitialized { get; private set; }
        public ChurchInteriorLayoutPlan Layout { get; private set; }
        public ChurchInteriorWorldResult World { get; private set; }
        public Transform Room => World != null ? World.Root : null;
        public PlayerRuntime Player { get; private set; }
        public RetroAudioService Audio { get; private set; }
        public PlayerCameraFollow CameraFollow { get; private set; }
        public InteractionPromptView InteractionPrompt
        {
            get;
            private set;
        }
        public IntoxicationHudView IntoxicationHud { get; private set; }
        public IntoxicationStatusController IntoxicationStatus
        {
            get;
            private set;
        }
        public ChurchInteriorAtmosphere Atmosphere
        {
            get;
            private set;
        }
        public ChurchInteriorDayNightController DayNight
        {
            get;
            private set;
        }
        public ChurchMusicPlayer Music { get; private set; }
        public ChurchService Service { get; private set; }
        public ChurchConfessionInteraction Confession { get; private set; }
        public CityBenchSitInteraction Pew { get; private set; }
        public ChurchExit Exit { get; private set; }
        public InventoryController Inventory { get; private set; }
        public JournalController Journal { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            LocationArrival.EnterInterior(Player, Layout.PlayerSpawn, RuntimeSceneSetup.EnsureChurchInterior(),
                IntoxicationStatus, IntoxicationHud);
            DayNight.RefreshImmediate();
            Service.Refresh();
        }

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

            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            Stopwatch timer = Stopwatch.StartNew();
            Stopwatch phaseTimer = Stopwatch.StartNew();
            Camera camera = RuntimeSceneSetup.EnsureChurchInterior();
            Audio = RetroAudioService.EnsureInstalled();
            RecordedFoley.Room(transform, "RoomChurch");
            GameLogPhases.Report("church", "runtime_setup", phaseTimer);
            phaseTimer.Restart();
            Layout = ChurchInteriorLayoutPlanner.Generate(
                GameSessionState.CitySeed);
            GameLogPhases.Report("church", "layout", phaseTimer);
            phaseTimer.Restart();
            World = ChurchInteriorWorldBuilder.Build(
                transform,
                Layout);
            GameLogPhases.Report("church", "world_build", phaseTimer);
            phaseTimer.Restart();
            Atmosphere = ChurchInteriorAtmosphere.Install(
                transform,
                Layout,
                World.Registry);
            DayNight = ChurchInteriorDayNightController.Install(
                transform,
                Atmosphere);

            // Raised on the root like every other scene theme, so the
            // transition service finds it as an IMusicMixSource in this
            // scene and it hands its tail over on the way out. Silent
            // and harmless while no track exists.
            GameObject musicObject = new GameObject("Church Music");
            musicObject.transform.SetParent(transform, false);
            Music = musicObject.AddComponent<ChurchMusicPlayer>();
            GameLogPhases.Report("church", "atmosphere_and_music", phaseTimer);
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
                Layout,
                InteractionPrompt);
            CameraFollow =
                camera.GetComponent<PlayerCameraFollow>();
            if (CameraFollow == null)
            {
                CameraFollow = camera.gameObject.AddComponent<
                    PlayerCameraFollow>();
            }

            CameraFollow.Initialize(
                camera,
                Player.GameObject.transform,
                true);
            GameLogPhases.Report("church", "player_and_camera", phaseTimer);
            phaseTimer.Restart();
            BuildStatus(ui, camera);
            BuildExit();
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
            GameLogPhases.Report("church", "ui_and_exit", phaseTimer);
            phaseTimer.Restart();
            Service = Room.gameObject.AddComponent<ChurchService>();
            Service.Initialize(this);
            Confession = ChurchConfessionInteraction.Create(this);
            Pew = CityBenchSitWorldBuilder.Build(Room,
                new[] { ChurchInteriorLayoutPlanner.ListeningSeat(Layout) }, Player, camera)[0];
            Player.Interactor.SetInteractionFilter(this, CanReachPew);
            GameLogPhases.Report("church", "service", phaseTimer);

            IsInitialized = true;
            timer.Stop();
            GameLog.Info(
                "church",
                "initialize_completed",
                GameLog.Field("seed", GameSessionState.CitySeed),
                GameLog.Field(
                    "fixture_count",
                    Layout.Fixtures.Count),
                GameLog.Field(
                    "path_count",
                    Layout.Paths.Count),
                GameLog.Field(
                    "duration_ms",
                    timer.ElapsedMilliseconds));
        }

        private bool CanReachPew(IInteractable candidate)
        {
            // The normal proximity query reaches through an entire row of
            // pews. Offer this seat only in its own gap or beside its mouth.
            if (!ReferenceEquals(candidate, Pew) || Pew.OwnsActiveInteraction) return true;
            Vector3 offset = Player.GameObject.transform.position - Pew.Plan.EntryRootPosition;
            return Mathf.Abs(offset.z) <= .32f && Mathf.Abs(offset.x) <= PlayerInteractor.InteractionRadius;
        }

        private void BuildStatus(GameObject ui, Camera camera)
        {
            IntoxicationStatus =
                ui.AddComponent<IntoxicationStatusController>();
            IntoxicationStatus.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
        }

        private void BuildExit()
        {
            GameObject exit = new GameObject("Church Exit");
            exit.transform.SetParent(World.Root, false);
            exit.transform.localPosition = Layout.ExitPosition;
            BoxCollider trigger = exit.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Layout.ExitTriggerSize;
            Exit = exit.AddComponent<ChurchExit>();

            Vector3 localDock = new Vector3(
                Layout.ExitPosition.x,
                PlayerFactory.GroundedRootOffset,
                Layout.WalkableBounds.yMin +
                PlayerDoorActionPlan.DockBoundaryClearance);
            PlayerDoorActionTarget doorAction =
                exit.AddComponent<PlayerDoorActionTarget>();
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    exit.transform.position,
                    World.Root.TransformPoint(localDock),
                    World.Root.TransformDirection(Vector3.back)));
            Vector3 sill = World.Root.TransformPoint(Vector3.forward * ChurchInteriorLayoutPlanner.DoorPlaneZ);
            doorAction.BindTravel(DoorView.ChurchOut, sill);
            doorAction.Shot.MountGrip(World.Root, sill, World.Root.rotation);
            // Match the fixed leaf in the insert. Only the active pull owns the action.
            Vector3 otherSill = sill - World.Root.right * (2f * doorAction.Shot.grip.x);
            doorAction.Shot.MountGrip(World.Root, otherSill, World.Root.rotation);
        }
    }
}
