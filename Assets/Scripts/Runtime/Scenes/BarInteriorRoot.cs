using System.Collections.Generic;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class BarInteriorRoot : MonoBehaviour, IResidentArrival
    {
        private string activeBarId = string.Empty;
        private readonly List<BarCounterStation> allCounterStations = new List<BarCounterStation>(5);
        private readonly List<BarCounterStation> availableCounterStations = new List<BarCounterStation>(5);
        private readonly List<BarPatron> settledPatrons = new List<BarPatron>(BarBusinessHours.MaximumGuests);
        private readonly Dictionary<string, BarCounterStation> patronCounterStations =
            new Dictionary<string, BarCounterStation>(System.StringComparer.Ordinal);
        private int lastBusinessMinute = -1;

        public bool IsInitialized { get; private set; }
        public BarInteriorLayoutPlan Layout { get; private set; }
        public Transform Room { get; private set; }
        public BarWashroom Washroom { get; private set; }
        public BarKaraokeInteraction Karaoke { get; private set; }
        public BarAisleTraffic AisleTraffic { get; private set; }
        public PlayerRuntime Player { get; private set; }
        public RetroAudioService Audio { get; private set; }
        public BarMusicPlayer Music { get; private set; }
        public BarAmbiencePlayer Ambience { get; private set; }
        public BarSoundscape Soundscape { get; private set; }
        public BarInteriorAtmosphere Atmosphere { get; private set; }
        public BarLightingPresentation Lighting { get; private set; }
        public IReadOnlyList<BarPatron> Patrons { get; private set; }
        public BarCrowdController Crowd { get; private set; }
        public bool IsBusinessOpen => BarBusinessHours.IsOpen(GameSessionState.GameMinuteOfDay);
        public BarConversationController Conversation { get; private set; }
        public BarClosingController Closing { get; private set; }
        private BarExit barExit;

        /// <summary>
        /// The population-owned bartender behind the counter, or <c>null</c>
        /// when his authored anchor is unavailable.
        /// </summary>
        public BarBartenderPresentation Bartender
        {
            get;
            private set;
        }
        public BarArrivalPresentation ArrivalPresentation
        {
            get;
            private set;
        }
        public BarCounterStation CounterStation { get; private set; }
        public IReadOnlyList<BarCounterStation> CounterStations
        {
            get;
            private set;
        }
        public BarDrinkServicePlan DrinkServicePlan { get; private set; }
        public BarDrinkServiceView DrinkServiceView { get; private set; }
        public BarDrinkShopController DrinkShop { get; private set; }
        public IntoxicationStatusController IntoxicationStatus
        {
            get;
            private set;
        }
        public MinigameDebugWindow DebugWindow { get; private set; }
        public InventoryController Inventory { get; private set; }
        public JournalController Journal { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Bar);
            Camera camera = RuntimeSceneSetup.EnsureBarInterior();
            LocationArrival.EnterInterior(Player, Layout.PlayerSpawn, camera, IntoxicationStatus,
                IntoxicationStatus.GetComponent<IntoxicationHudView>());
            ApplyBusinessHours();
            BuildArrivalPresentation(camera, camera.GetComponent<PlayerCameraFollow>());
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

            GameAudioMixer.ApplyProfile(GameAudioProfile.Bar);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            Stopwatch totalTimer = Stopwatch.StartNew();
            Stopwatch phaseTimer = Stopwatch.StartNew();
            GameLog.Info(
                "bar",
                "initialize_started",
                GameLog.Field(
                    "bar_id",
                    GameSessionState.ActiveBarId),
                GameLog.Field("seed", GameSessionState.CitySeed),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "last_drink",
                    GameSessionState.LastAlcoholicDrink.ToString()),
                GameLog.Field(
                    "drinks_consumed",
                    GameSessionState.DrinksConsumed),
                GameLog.Field(
                    "cash_balance",
                    GameSessionState.CashBalance));

            Camera camera = RuntimeSceneSetup.EnsureBarInterior();
            Audio = RetroAudioService.EnsureInstalled();
            GameLogPhases.Report("bar", "runtime_setup", phaseTimer);

            phaseTimer.Restart();
            activeBarId = GameSessionState.ActiveBarId;
            string layoutBarId = string.IsNullOrWhiteSpace(activeBarId)
                ? "bar-interior"
                : activeBarId;
            Layout = BarInteriorLayoutPlanner.Generate(
                GameSessionState.CitySeed,
                layoutBarId);
            GameLogPhases.Report("bar", "layout_generation", phaseTimer);
            ReportLayout(Layout);

            phaseTimer.Restart();
            BuildRoom();
            Atmosphere = SceneTransitionService.PreparedPassage?.TakeBarAtmosphere(transform)
                ?? CreateAtmosphere(transform, Layout);
            Lighting = Atmosphere.gameObject.AddComponent<BarLightingPresentation>();
            Lighting.Initialize(this);
            BuildMusic();
            Ambience = SceneTransitionService.PreparedPassage?.TakeBarAmbience(transform);
            if (!Ambience)
            {
                var bed = new GameObject("Bar Ambience");
                bed.transform.SetParent(transform, false);
                Ambience = bed.AddComponent<BarAmbiencePlayer>();
            }
            BuildSoundscape();
            CityBroadcastDirector.Interior(transform, transform.TransformPoint(
                BarInteriorLayoutPlanner.EntranceDoorColliderCenter + Vector3.up * .96f));
            GameLogPhases.Report("bar", "environment_build", phaseTimer);

            phaseTimer.Restart();
            GameObject ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform, false);
            InteractionPromptView prompt = ui.AddComponent<InteractionPromptView>();
            IntoxicationHudView intoxicationHud =
                ui.AddComponent<IntoxicationHudView>();

            IWalkableArea walkableArea = new BarInteriorWalkableArea(Layout);
            Player = PlayerFactory.Create(
                transform,
                Layout.PlayerSpawn,
                camera,
                walkableArea,
                prompt);

            PlayerCameraFollow follow = camera.GetComponent<PlayerCameraFollow>();
            if (follow == null)
            {
                follow = camera.gameObject.AddComponent<PlayerCameraFollow>();
            }

            follow.Initialize(camera, Player.GameObject.transform, true);
            BuildDrinkShop(ui, intoxicationHud, follow);
            Washroom = BarWashroom.Create(transform, Room, Player, follow, prompt, intoxicationHud,
                Player.GameObject.GetComponent<PlayerAnimatedInteractionController>());
            AisleTraffic = BarAisleTraffic.Create(transform, Room);
            GameObject karaokeObject = new GameObject("Bar Karaoke");
            karaokeObject.transform.SetParent(transform, false);
            Karaoke = karaokeObject.AddComponent<BarKaraokeInteraction>();
            Karaoke.Initialize(this, follow, intoxicationHud);

            IntoxicationStatus =
                ui.AddComponent<IntoxicationStatusController>();
            IntoxicationStatus.Initialize(
                Player,
                follow,
                intoxicationHud);
            DebugWindow = ui.AddComponent<MinigameDebugWindow>();
            DebugWindow.Initialize(
                Player,
                follow,
                intoxicationHud,
                null,
                DrinkShop);
            GameLogPhases.Report("bar", "player_and_ui", phaseTimer);

            phaseTimer.Restart();
            BuildCounterStation(follow);
            BuildExit();
            BuildNpcCrowd(camera);
            Karaoke.InitializeAudience();
            ApplyBusinessHours();
            IsInitialized = true;
            if (!NewGameStartService.TryConsumeArrival(NewGameLocation.Bar) &&
                !SessionCheckpointService.IsRestoringScene(SceneIds.BarInterior))
                BuildArrivalPresentation(camera, follow);
            Inventory = ui.AddComponent<InventoryController>();
            Inventory.Initialize(
                Player,
                follow,
                intoxicationHud,
                () => ArrivalPresentation == null ||
                      !ArrivalPresentation.IsPlaying);
            Journal = ui.AddComponent<JournalController>();
            Journal.Initialize(
                Player,
                follow,
                intoxicationHud,
                () => ArrivalPresentation == null ||
                      !ArrivalPresentation.IsPlaying);
            PauseMenu = ui.AddComponent<PauseMenuController>();
            PauseMenu.Initialize(
                Player,
                follow,
                intoxicationHud,
                () => (ArrivalPresentation == null ||
                       !ArrivalPresentation.IsPlaying) &&
                      (!DrinkShop.CanRestPhysicalMenu || DrinkShop.IsPresentationSuspended ||
                       !GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Gameplay)));
            Closing = gameObject.AddComponent<BarClosingController>();
            Closing.Initialize(this, barExit);
            GameLogPhases.Report("bar", "crowd", phaseTimer);
            totalTimer.Stop();
            GameLog.Info(
                "bar",
                "initialize_completed",
                GameLog.Field("bar_id", activeBarId),
                GameLog.Field(
                    "stable_seed",
                    (long)Layout.StableSeed),
                GameLog.Field(
                    "patron_count",
                    Patrons.Count),
                GameLog.Field(
                    "light_count",
                    Layout.LightAnchors.Count),
                GameLog.Field(
                    "audio_anchor_count",
                    Layout.AudioAnchors.Count),
                GameLog.Field(
                    "cash_balance",
                    GameSessionState.CashBalance),
                GameLog.Field(
                    "duration_ms",
                    totalTimer.ElapsedMilliseconds));
        }

        private void BuildRoom()
        {
            Room = SceneTransitionService.PreparedPassage?.TakeBarRoom(transform)
                ?? CreateRoom(transform, Layout);
            Room.Find("Counter Top").gameObject.AddComponent<BarCounterFilm>();
        }

        internal static Transform CreateRoom(Transform parent, BarInteriorLayoutPlan layout)
        {
            Transform room = BarInteriorWorldBuilder.Build(parent, layout);
            CityServiceLantern.Place(room, room.TransformPoint(new Vector3(.65f, 1.02f, 2.17f)));
            return room;
        }

        internal static BarInteriorAtmosphere CreateAtmosphere(Transform parent, BarInteriorLayoutPlan layout)
        {
            GameObject atmosphereObject =
                new GameObject("Bar Interior Atmosphere");
            atmosphereObject.transform.SetParent(parent, false);
            var atmosphere =
                atmosphereObject.AddComponent<BarInteriorAtmosphere>();

            var lights = new List<BarPracticalLightSpec>(
                layout.LightAnchors.Count);
            for (int index = 0;
                 index < layout.LightAnchors.Count;
                 index++)
            {
                BarInteriorLightAnchor anchor =
                    layout.LightAnchors[index];
                bool pendant =
                    anchor.Kind ==
                    BarInteriorLightKind.CounterPendant;
                Color color = pendant
                    ? BarPalette.PendantColor
                    : anchor.Color;
                float intensity = pendant
                    ? anchor.Intensity *
                      BarPalette.PendantIntensityScale
                    : anchor.Intensity;
                lights.Add(new BarPracticalLightSpec(
                    anchor.Id,
                    anchor.Position,
                    anchor.Direction,
                    color,
                    anchor.IsSpot ? LightType.Spot : LightType.Point,
                    intensity,
                    anchor.Range,
                    anchor.SpotAngle));
            }

            atmosphere.Initialize(lights, layout.RoomSize, layout.RoomHeight);
            return atmosphere;
        }

        private void BuildMusic()
        {
            Vector3 fallbackPosition =
                BarInteriorLayoutPlanner.JukeboxSpeakerPosition;
            float maximumDistance =
                BarMusicPlayer.DefaultMaximumDistance;
            float gain = 1f;
            for (int index = 0;
                 index < Layout.AudioAnchors.Count;
                 index++)
            {
                BarInteriorAudioAnchor anchor =
                    Layout.AudioAnchors[index];
                if (anchor.Kind != BarInteriorAudioKind.Music)
                {
                    continue;
                }

                fallbackPosition = anchor.Position;
                maximumDistance = anchor.Radius;
                gain = anchor.Gain;
                break;
            }

            GameObject musicObject = new GameObject("Bar Music");
            Transform jukebox = Room.Find("Bar Jukebox");
            if (jukebox != null)
            {
                musicObject.transform.SetParent(jukebox, false);
                Transform grille = jukebox.Find("Jukebox Grille");
                Renderer grilleRenderer = grille != null
                    ? grille.GetComponent<Renderer>()
                    : null;
                musicObject.transform.position = grilleRenderer != null
                    ? grilleRenderer.bounds.center
                    : transform.TransformPoint(fallbackPosition);
            }
            else
            {
                musicObject.transform.SetParent(transform, false);
                musicObject.transform.position =
                    transform.TransformPoint(fallbackPosition);
            }

            Music = musicObject.AddComponent<BarMusicPlayer>();
            Music.ConfigureJukebox(maximumDistance, gain);
            if (jukebox != null)
            {
                BarJukeboxInteraction interaction =
                    jukebox.GetComponentInChildren<
                        BarJukeboxInteraction>(true);
                interaction?.BindMusic(Music);
            }
        }

        private void BuildSoundscape()
        {
            Vector3 firstCrowdPosition =
                new Vector3(-6.8f, 1.35f, 0.5f);
            Vector3 secondCrowdPosition =
                new Vector3(3.4f, 1.35f, -1.2f);
            Vector3 cuePosition = Layout.CounterPosition;
            float firstCrowdRadius = 16f;
            float secondCrowdRadius = 16f;
            float firstCrowdGain = 0.8f;
            float secondCrowdGain = 0.8f;
            float cueRadius = 11f;
            float cueGain = 1f;
            int crowdAnchorCount = 0;
            for (int index = 0;
                 index < Layout.AudioAnchors.Count;
                 index++)
            {
                BarInteriorAudioAnchor anchor =
                    Layout.AudioAnchors[index];
                if (anchor.Kind == BarInteriorAudioKind.CrowdBed)
                {
                    if (crowdAnchorCount == 0)
                    {
                        firstCrowdPosition = anchor.Position;
                        firstCrowdRadius = anchor.Radius;
                        firstCrowdGain = anchor.Gain;
                    }
                    else if (crowdAnchorCount == 1)
                    {
                        secondCrowdPosition = anchor.Position;
                        secondCrowdRadius = anchor.Radius;
                        secondCrowdGain = anchor.Gain;
                    }

                    crowdAnchorCount++;
                }
                else if (
                    anchor.Kind == BarInteriorAudioKind.BarService)
                {
                    cuePosition = anchor.Position;
                    cueRadius = anchor.Radius;
                    cueGain = anchor.Gain;
                }
            }

            GameObject soundscapeObject =
                new GameObject("Bar Soundscape");
            soundscapeObject.transform.SetParent(transform, false);
            Soundscape =
                soundscapeObject.AddComponent<BarSoundscape>();
            Soundscape.Initialize(
                unchecked((int)Layout.StableSeed),
                transform.TransformPoint(firstCrowdPosition),
                transform.TransformPoint(secondCrowdPosition),
                transform.TransformPoint(cuePosition),
                firstCrowdRadius,
                firstCrowdGain,
                secondCrowdRadius,
                secondCrowdGain,
                cueRadius,
                cueGain);
        }

        private void BuildNpcCrowd(Camera camera)
        {
            // The sprite crowd is retired: the production 3D
            // pedestrians take the same authored anchors, and the
            // dedicated pass finally fills the bartender's spot.
            var passage = SceneTransitionService.PreparedPassage;
            Crowd = passage ? passage.TakeCrowd(transform) : gameObject.AddComponent<BarCrowdController>();
            if (passage) Crowd.BindService(IsPatronDockAvailable, CanPatronDepart);
            else Crowd.Initialize(Room, Layout, unchecked((int)Layout.StableSeed),
                IsPatronDockAvailable, CanPatronDepart);
            barExit.Crowd = Crowd;
            Crowd.HeroDoor = barExit.GetComponent<PlayerDoorActionTarget>();
            Crowd.ConfigureWashroom(Washroom, AisleTraffic);
            Player.Motor.Passing.Bar = Crowd;
            Patrons = Crowd.Patrons;
            Bartender = passage ? passage.TakeBartender(transform, Player.GameObject.transform) :
                BarBartenderWorldBuilder.TryBuild(transform,
                Layout,
                Player.GameObject.transform,
                Room.Find("Counter Top").GetComponent<Renderer>());
            if (Bartender) Bartender.CounterFilm = Room.Find("Counter Top").GetComponent<BarCounterFilm>();
            if (Bartender != null && DrinkShop != null)
            {
                if (DrinkShop.HasPhysicalMenuPresentation)
                {
                    DrinkShop.ConfigureMenuCarrier(
                        Bartender.Registry.LeftGripSocket);
                    DrinkShop.ConfigureBottleCarrier(
                        Bartender.Registry.BottleGripAnchor);
                }

                BarBartenderServiceChoreography choreography =
                    Bartender.gameObject.AddComponent<
                        BarBartenderServiceChoreography>();
                choreography.Initialize(Bartender, DrinkShop);
                choreography.ConfigureCleanup(Crowd);
                choreography.ConfigureTraffic(AisleTraffic);
                DrinkShop.ConfigureCounterPatronService(Patrons);
                Conversation = gameObject.AddComponent<BarConversationController>();
                Conversation.Initialize(Patrons, Bartender, DrinkShop, Player.GameObject.transform,
                    camera, transform, Layout, unchecked((int)Layout.StableSeed));
                Conversation.ConfigureKaraoke(Karaoke);
            }
            Crowd.PresenceChanged += RefreshCrowdPresence;
            RefreshCrowdPresence();
        }

        private bool IsPatronDockAvailable(string id) =>
            !patronCounterStations.TryGetValue(id, out BarCounterStation station) ||
            station.Seat == null || !station.Seat.OwnsActiveInteraction;

        private bool CanPatronDepart(BarPatron patron) =>
            (Conversation == null || Conversation.CanPatronLeave(patron)) &&
            (patron.Refill == null || DrinkShop == null || DrinkShop.CanPatronLeave(patron.Refill));

        private void RefreshCrowdPresence()
        {
            if (Crowd == null) return;
            Patrons = Crowd.Patrons;
            settledPatrons.Clear();
            foreach (BarPatron patron in Patrons)
                if (!patron.IsTemporarilyAway) settledPatrons.Add(patron);
            DrinkShop?.ConfigureCounterPatronService(settledPatrons);
            Conversation?.RefreshPatrons(settledPatrons);
            Soundscape?.ConfigureAttendance(settledPatrons);
            availableCounterStations.Clear();
            foreach (BarCounterStation station in allCounterStations)
            {
                bool occupied = false;
                foreach (KeyValuePair<string, BarCounterStation> pair in patronCounterStations)
                    if (pair.Value == station && Crowd.IsAnchorOccupied(pair.Key)) { occupied = true; break; }
                if (!occupied) availableCounterStations.Add(station);
            }
            CounterStation = availableCounterStations.Count > 0 ? availableCounterStations[0] : null;
        }

        private void ApplyBusinessHours()
        {
            lastBusinessMinute = GameSessionState.GameMinuteOfDay;
            RefreshMusicPlayback();
        }

        internal void RefreshMusicPlayback()
        {
            if (Music != null) Music.SetPlaybackSuppressed(
                !IsBusinessOpen || Karaoke != null && Karaoke.OwnsInteraction);
        }

        private void Update()
        {
            if (IsInitialized && lastBusinessMinute != GameSessionState.GameMinuteOfDay)
                ApplyBusinessHours();
        }

        private void OnDestroy()
        {
            if (Crowd != null) Crowd.PresenceChanged -= RefreshCrowdPresence;
        }

        private void BuildArrivalPresentation(
            Camera camera,
            PlayerCameraFollow follow)
        {
            if (SceneTransitionService.PreparedPassage) return;
            ArrivalPresentation =
                GetComponent<BarArrivalPresentation>() ?? gameObject.AddComponent<BarArrivalPresentation>();
            ArrivalPresentation.Initialize(
                camera,
                follow,
                transform.TransformPoint(
                    new Vector3(Layout.RoomSize.x * 0.30f,
                        Mathf.Min(2.45f, Layout.RoomHeight - 0.45f),
                        Layout.RoomBounds.yMin + 1.05f)),
                transform.TransformPoint(
                    new Vector3(-0.25f, 1.25f,
                        Layout.CounterPosition.z - 0.4f)),
                61f,
                1.35f);
        }

        private void BuildDrinkShop(
            GameObject ui,
            IntoxicationHudView intoxicationHud,
            PlayerCameraFollow follow)
        {
            DrinkServicePlan =
                BarDrinkServicePlan.FromLayout(Layout);
            DrinkServiceView =
                BarDrinkServiceWorldBuilder.Build(
                    Room,
                    DrinkServicePlan);
            BarDrinkShopView view =
                ui.AddComponent<BarDrinkShopView>();
            DrinkShop =
                ui.AddComponent<BarDrinkShopController>();
            DrinkShop.Initialize(
                view,
                intoxicationHud,
                follow,
                Player,
                DrinkServiceView);
        }

        private void BuildCounterStation(PlayerCameraFollow follow)
        {
            IReadOnlyList<BarCounterSeatDescriptor> descriptors =
                BarCounterSeatPlanner.CreateAvailable(Layout, _ => false);
            Transform cameraAnchor = Room.Find("HeroCamera");
            Transform cameraLookAnchor = Room.Find("HeroCameraLook");
            for (int index = 0; index < descriptors.Count; index++)
            {
                BarCounterSeatDescriptor descriptor = descriptors[index];
                GameObject station = new GameObject(
                    $"Bar Counter Seat {index + 1:00}");
                station.transform.SetParent(transform, false);
                station.transform.SetPositionAndRotation(
                    Room.TransformPoint(descriptor.TriggerLocalPosition),
                    Room.rotation);
                BoxCollider trigger = station.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = descriptor.TriggerSize;

                Vector3 entryWorld = Room.TransformPoint(
                    descriptor.EntryGroundLocalPosition);
                Vector3 seatWorld = Room.TransformPoint(
                    descriptor.SeatTopLocalPosition);
                Vector3 facing = Vector3.ProjectOnPlane(
                    seatWorld - entryWorld,
                    Vector3.up).normalized;
                Quaternion facingRotation = Quaternion.LookRotation(
                    facing,
                    Vector3.up);
                Vector3 worldServiceOffset = Room.TransformVector(
                    descriptor.ServiceLocalOffset);
                Pose? cameraPose = cameraAnchor != null
                    ? new Pose(
                        cameraAnchor.position + worldServiceOffset,
                        cameraAnchor.rotation)
                    : (Pose?)null;
                Vector3? cameraLook = cameraLookAnchor != null
                    ? cameraLookAnchor.position + worldServiceOffset
                    : (Vector3?)null;
                CounterSeatPlan seatPlan =
                    CounterSeatPlan.FromServicePoses(
                        DrinkServiceView.transform,
                        DrinkServicePlan,
                        new Pose(seatWorld, facingRotation),
                        Room.TransformPoint(
                            descriptor.ApproachGroundLocalPosition),
                        new Pose(entryWorld, facingRotation),
                        new Pose(entryWorld, facingRotation),
                        cameraPose,
                        cameraLook,
                        descriptor.StableId,
                        accessSide: descriptor.AccessSide);
                BarCounterStation counterStation =
                    station.AddComponent<BarCounterStation>();
                counterStation.ConfigureSeated(
                    DrinkShop,
                    Player,
                    seatPlan,
                    follow,
                    descriptor.ServiceLocalOffset,
                    descriptor.MirrorServiceHorizontally);
                string patronAnchor = null;
                foreach (BarNpcAnchor anchor in Layout.NpcAnchors)
                    if (anchor.Role == BarNpcRole.CounterPatron &&
                        Mathf.Abs(anchor.Position.x - descriptor.SeatTopLocalPosition.x) <= .3f)
                    { patronAnchor = anchor.Id; break; }
                string occupiedAnchor = patronAnchor;
                counterStation.SetAvailability(() => Crowd == null || occupiedAnchor == null ||
                    !Crowd.IsAnchorOccupied(occupiedAnchor));
                if (patronAnchor != null) patronCounterStations.Add(patronAnchor, counterStation);
                allCounterStations.Add(counterStation);
                availableCounterStations.Add(counterStation);
            }

            CounterStations = availableCounterStations.AsReadOnly();
            CounterStation = availableCounterStations.Count > 0 ? availableCounterStations[0] : null;

            // The authored sign belonged to the former single privileged
            // seat. Keep older generated prefabs loadable, but never render
            // either the emissive slab or its frame.
            SetAuthoredPartVisible(
                "Drink Order Sign",
                false,
                allowMissing: true);
            SetAuthoredPartVisible(
                "Drink Order Sign Frame",
                false,
                allowMissing: true);
            DrinkShop.ConfigureSceneMarkers();
        }

        private void BuildExit()
        {
            GameObject exit = new GameObject("Bar Exit");
            exit.transform.SetParent(transform, false);
            exit.transform.localPosition = Layout.ExitPosition;
            BoxCollider trigger = exit.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Layout.ExitTriggerSize;
            barExit = exit.AddComponent<BarExit>();
            Vector3 exitDock = Layout.ExitApproachPosition;
            exitDock.y = PlayerFactory.GroundedRootOffset;
            PlayerDoorActionTarget doorAction =
                exit.AddComponent<PlayerDoorActionTarget>();
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    exit.transform.position,
                    transform.TransformPoint(exitDock),
                    transform.TransformDirection(Vector3.back)));
            Vector3 sill = BarInteriorLayoutPlanner.EntranceDoorColliderCenter;
            sill.y = 0f;
            doorAction.BindTravel(DoorView.BarOut, transform.TransformPoint(sill - Vector3.forward * .0225f));

            if (Room.Find("Exit Header") == null)
            {
                GameLog.Warning("bar", "authored_exit_header_missing");
            }
        }

        private void SetAuthoredPartVisible(
            string partName,
            bool visible,
            bool allowMissing = false)
        {
            Transform part = Room.Find(partName);
            Renderer renderer = part != null
                ? part.GetComponent<Renderer>()
                : null;
            if (renderer != null)
            {
                renderer.enabled = visible;
                return;
            }

            if (allowMissing)
            {
                return;
            }

            GameLog.Warning(
                "bar",
                "authored_part_missing",
                GameLog.Field("part", partName));
        }

        private static void ReportLayout(
            BarInteriorLayoutPlan layout)
        {
            GameLog.Info(
                "bar",
                "layout_generated",
                GameLog.Field("bar_id", layout.BarId),
                GameLog.Field(
                    "stable_seed",
                    (long)layout.StableSeed),
                GameLog.Field(
                    "room_width",
                    layout.RoomSize.x),
                GameLog.Field(
                    "room_depth",
                    layout.RoomSize.y),
                GameLog.Field(
                    "room_height",
                    layout.RoomHeight),
                GameLog.Field(
                    "zone_count",
                    layout.Zones.Count),
                GameLog.Field(
                    "path_count",
                    layout.Paths.Count),
                GameLog.Field(
                    "furniture_count",
                    layout.FurnitureFootprints.Count),
                GameLog.Field(
                    "npc_anchor_count",
                    layout.NpcAnchors.Count),
                GameLog.Field(
                    "light_anchor_count",
                    layout.LightAnchors.Count),
                GameLog.Field(
                    "audio_anchor_count",
                    layout.AudioAnchors.Count),
                GameLog.Field(
                    "spawn_x",
                    layout.PlayerSpawn.x),
                GameLog.Field(
                    "spawn_z",
                    layout.PlayerSpawn.z),
                GameLog.Field(
                    "counter_station_x",
                    layout.CounterStationPosition.x),
                GameLog.Field(
                    "counter_station_z",
                    layout.CounterStationPosition.z));
        }
    }
}
