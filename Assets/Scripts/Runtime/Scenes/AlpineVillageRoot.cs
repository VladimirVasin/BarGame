using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>
    /// Runtime composition root for the separately loaded village above the
    /// cableway. Built line for line on <see cref="MountainRoadRoot"/>, which
    /// is the working shape for an outdoor area: it reconstructs only pure map
    /// data for the tabs it is not standing in, and keeps no other area's world
    /// alive behind it. It is itself kept alive behind the mother's house
    /// door: see <see cref="EnterDormant"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AlpineVillageRoot : MonoBehaviour, IResidentExteriorRoot
    {
        private readonly List<GameObject> dormantObjects =
            new List<GameObject>();
        private readonly List<Behaviour> dormantBehaviours =
            new List<Behaviour>();
        private AudioListener dormantListener;

        public bool IsInitialized { get; private set; }

        /// <summary>
        /// True while the built village sleeps behind the mother's house
        /// door: hierarchy, camera and listener off, this object awake so
        /// the bootstrap and the transition still find it.
        /// </summary>
        public bool IsDormant { get; private set; }

        public string SceneName => gameObject.scene.name;
        public Scene Scene => gameObject.scene;
        bool IResidentExteriorRoot.EnterDormant() => EnterDormant();
        void IResidentExteriorRoot.ResumeFromDormant() => ResumeFromDormant();
        public AlpineVillagePlan Plan { get; private set; }
        public AlpineVillageWorldResult World { get; private set; }
        public PlayerRuntime Player { get; private set; }
        public PlayerCameraFollow CameraFollow { get; private set; }
        public RetroAudioService Audio { get; private set; }
        public AlpineVillageMusicPlayer Music { get; private set; }
        public AlpineVillageSoundscape Soundscape { get; private set; }
        public AlpineVillageLightingPresentation Lighting { get; private set; }
        public AlpineVillageLifeController Life { get; private set; }
        public VillageWorkroomController Workroom { get; private set; }
        public VillageOutdoorHelpController OutdoorHelp { get; private set; }

        /// <summary>The dense, wind-stretched snowfall through the full
        /// camera volume.</summary>
        public CityRainField Snow { get; private set; }

        /// <summary>Terrain-hugging spindrift that makes each gale readable
        /// against the lane instead of only against the sky.</summary>
        public AlpineVillageStormField BlowingSnow { get; private set; }

        /// <summary>
        /// Soft whiteout sheets outside the trodden network and behind the
        /// mother's house. They preserve the direct landmark aperture and
        /// provide presentation-only pressure when the hero leaves a route.
        /// </summary>
        public AlpineVillagePeripheralStormField PeripheralBlizzard
        {
            get;
            private set;
        }

        /// <summary>The shared mountain-air bed, driven from the village's
        /// already-normalized gale rather than the road's tree sway.</summary>
        public MountainRoadWindSoundPlayer WindSound { get; private set; }

        /// <summary>The city's drifting fog sheets, unchanged. The village
        /// argues with the city in COLOUR - its Exp2 haze is the one warm one
        /// in the game - and not in whether the air has anything in it.
        /// </summary>
        public CityFogField Fog { get; private set; }

        public AlpineVillageWeatherShaper WeatherShaper { get; private set; }
        public CityWeatherController Weather { get; private set; }

        /// <summary>Carries the shaped wind to the conifer crowns.</summary>
        public MountainRoadWindDriver Wind { get; private set; }
        public InteractionPromptView InteractionPrompt { get; private set; }
        public IntoxicationHudView IntoxicationHud { get; private set; }
        public IntoxicationStatusController IntoxicationStatus
        {
            get;
            private set;
        }

        public CityMapController Map { get; private set; }
        public MinigameDebugWindow DebugWindow { get; private set; }
        public InventoryController Inventory { get; private set; }
        public InventoryTargetInteractionController TargetInteraction { get; private set; }
        public WoodpileInteraction Woodpile { get; private set; }
        public WoodpileInteraction MothersHouseWoodpile { get; private set; }
        public LodgeStoveInteraction Stove { get; private set; }
        public LodgeShelterController LodgeShelter { get; private set; }
        public LodgeInteriorInteractions LodgeInterior { get; private set; }
        public VillageInteriorAcoustics InteriorAcoustics { get; private set; }
        public JournalController Journal { get; private set; }
        public PauseMenuController PauseMenu { get; private set; }
        public AreaArrivalToken ArrivalToken { get; private set; }
        public bool HadAreaArrival { get; private set; }
        public AlpineVillageArrivalKind VillageArrival { get; private set; }
        public MothersHouseEntrance MothersHouseEntrance { get; private set; }

        /// <summary>The offer to board the cabin back down.</summary>
        public AlpineCablewayCabinSeat CabinSeat { get; private set; }

        /// <summary>The descent, while it is being ridden - and, on a visit
        /// that arrived by cabin, the arrival that put him here.</summary>
        public AlpineCablewayRideController CablewayRide
        {
            get;
            private set;
        }

        /// <summary>
        /// The village's raven roost pairs, hunched against the gale —
        /// or <c>null</c> when the plan yields no legal roost.
        /// </summary>
        public RavenRoostController RavenRoosts { get; private set; }

        /// <summary>
        /// How far the village has gone out, `0` warm and `1` an ordinary
        /// mountain village at dusk.
        ///
        /// Nothing drives this yet and it must stay at zero until the prologue
        /// exists. It is here now, wired through the lighting apply rather
        /// than written over it from outside, because that is the one shape
        /// that survives: the atmosphere re-applies the grade every game
        /// minute, and the mountain road already paid for learning that.
        /// </summary>
        public float WarmthGrade { get; private set; }

        /// <summary>
        /// How far the gale has closed the haze this frame, `0` the base
        /// density and `1` the storm peak. Smoothed from
        /// <see cref="StormWaveTarget"/> on `Time.deltaTime`.
        ///
        /// It is keyed on the RAW shared gust rhythm and not on the shaped
        /// gale pulse the spindrift reads, because the shaped strength
        /// saturates: in a thunderstorm slot the pulse's trough is `0.72` at
        /// the lane foot and pinned at `1` at the head for the whole ninety
        /// minutes, and a wave on it would close the lane and never reopen
        /// it. On the raw rhythm the trough returns to the base by
        /// construction, so the top house comes back every cycle.
        /// </summary>
        public float StormWave { get; private set; }

        /// <summary>Where the wave is heading: the raw gust through
        /// <see cref="AlpineVillageStormFieldRules.EvaluateStormWaveTarget"/>.
        /// </summary>
        public float StormWaveTarget { get; private set; }

        private Camera areaCamera;
        private int appliedAtmosphereDay = int.MinValue;
        private int appliedAtmosphereMinute = int.MinValue;
        private MaterialPropertyBlock warmthProperties;

        private void Awake()
        {
            Initialize();
        }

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

            GameAudioMixer.ApplyProfile(GameAudioProfile.City);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            Stopwatch timer = Stopwatch.StartNew();
            Stopwatch phaseTimer = Stopwatch.StartNew();
            areaCamera = RuntimeSceneSetup.EnsureAlpineVillage();
            Audio = RetroAudioService.EnsureInstalled();
            GameLogPhases.Report("alpine_village", "runtime_setup", phaseTimer);
            yield return new CompositionStep("runtime_setup", 0.03f);
            CityBlueprint blueprint = CityBlueprintCatalog.Resolve(GameSessionState.CityBlueprintId);
            CityGenerationSettings settings = CityGenerationSettings.Default;
            int seed = GameSessionState.CitySeed;
            CityLayoutCache.PrimeMapPlans(blueprint, settings, seed);
            yield return CityLayoutCache.WaitForForeignAreaPlan(GameAreaId.AlpineVillage, seed);
            phaseTimer.Restart();
            Plan = CityLayoutCache.GetOrCreateAlpineVillage(
                GameSessionState.CitySeed);
            GameLogPhases.Report("alpine_village", "layout", phaseTimer);
            yield return new CompositionStep("layout", 0.10f);
            phaseTimer.Restart();
            yield return RuntimeComposition.Range(AlpineVillageWorldBuilder.BuildSteps(
                transform, Plan, value => World = value), 0.10f, 0.72f);
            GameLogPhases.Report("alpine_village", "world_build", phaseTimer);
            phaseTimer.Restart();
            MothersHouseEntrance = World.MothersHouseEntrance;

            var ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform, false);
            InteractionPrompt = ui.AddComponent<InteractionPromptView>();
            IntoxicationHud = ui.AddComponent<IntoxicationHudView>();

            var (spawnPosition, rotation, spawnSource) = ResolveArrival();

            GameLog.Info(
                "alpine_village",
                "spawn_selected",
                GameLog.Field("source", spawnSource),
                GameLog.Field("arrival", ArrivalToken.ToString()),
                GameLog.Field("x", spawnPosition.x),
                GameLog.Field("y", spawnPosition.y),
                GameLog.Field("z", spawnPosition.z));
            GameLogPhases.Report("alpine_village", "spawn_selection", phaseTimer);
            phaseTimer.Restart();
            // The raised station must be present in physics before the hero
            // measures neutral foot clearance, even during paused construction.
            Physics.SyncTransforms();
            Player = PlayerFactory.Create(
                transform,
                spawnPosition,
                areaCamera,
                World.WalkableArea,
                InteractionPrompt);

            Player.GameObject.transform.rotation = rotation;

            CameraFollow = areaCamera.GetComponent<PlayerCameraFollow>();
            if (CameraFollow == null)
            {
                CameraFollow = areaCamera.gameObject
                    .AddComponent<PlayerCameraFollow>();
            }

            CameraFollow.Initialize(
                areaCamera,
                Player.GameObject.transform,
                false);

            // The snow gets its walker and its refill rate now that both
            // exist: the builder has no player, and the snowfall it fills
            // back in with is the same intensity the storm is drawn at.
            if (World.SnowTreading != null)
            {
                World.SnowTreading.AttachWalker(
                    Player.GameObject.transform,
                    () => Snow == null ? 1f : Snow.Intensity);
                Player.Motor.SetFootstepSurface(World.SnowTreading);
            }
            GameLogPhases.Report("alpine_village", "player_and_camera", phaseTimer);
            yield return new CompositionStep("player_and_camera", 0.78f);
            phaseTimer.Restart();
            BuildAtmosphere();
            if (Player.Visual is Player3DCharacterPresentation coldHero)
            {
                // Enclosed rooms and the closed cabin stop this exterior profile.
                coldHero.ConfigureCold(
                    () => !GameSessionState.IsRidingAVehicle &&
                          (CabinSeat == null || !CabinSeat.IsSeated) &&
                          (Workroom == null || !Workroom.Environment.IsInside) &&
                          !IsWarmedByStove() &&
                          !SceneTransitionService.IsTransitioning &&
                          !Player.PresentationVisibility.RenderersHidden,
                    () => Weather.CurrentWind);
            }
            GameLogPhases.Report("alpine_village", "atmosphere", phaseTimer);
            yield return new CompositionStep("player_and_atmosphere", 0.85f);
            phaseTimer.Restart();
            BuildCableway();
            GameLogPhases.Report("alpine_village", "cableway", phaseTimer);
            yield return new CompositionStep("cableway", 0.86f);
            phaseTimer.Restart();
            Life = AlpineVillageLifeController.Create(transform, Plan, World.WalkableArea,
                Player.GameObject.transform, areaCamera, World.ResidentDoors, World.SnowTreading);
            Workroom = VillageWorkroomController.Create(this);
            OutdoorHelp = VillageOutdoorHelpController.Create(this);
            GameLogPhases.Report("alpine_village", "life", phaseTimer);
            yield return new CompositionStep("life", 0.89f);
            phaseTimer.Restart();
            var ready = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
            if (ready != null) yield return ready;
            yield return BuildCommonUi(ui, CityLayoutCache.GetOrGenerate(blueprint, settings, seed));
            GameLogPhases.Report("alpine_village", "common_ui", phaseTimer);
            phaseTimer.Restart();
            ApplyCurrentAtmosphere(true);
            ApplyVisibility();
            var lightingObject = new GameObject("Village Lighting Presentation");
            lightingObject.transform.SetParent(transform, false);
            Lighting = lightingObject.AddComponent<AlpineVillageLightingPresentation>();
            Lighting.Initialize(this);
            IsInitialized = true;
            BindColdExposure();
            GameLogPhases.Report("alpine_village", "ready", phaseTimer);
            yield return new CompositionStep("ready", 1f);
            Map.ScheduleIdleAreaWarm();

            timer.Stop();
            GameLog.Info(
                "alpine_village",
                "initialize_completed",
                GameLog.Field("duration_ms", timer.ElapsedMilliseconds),
                GameLog.Field("seed", Plan.Seed),
                GameLog.Field("lane_length", Plan.Lane.Length),
                GameLog.Field("lane_climb", Plan.Lane.ElevationGain),
                GameLog.Field("lane_grade", Plan.Lane.AverageGrade),
                GameLog.Field("plot_count", Plan.Plots.Count),
                GameLog.Field("arrival", ArrivalToken.ToString()));
        }

        /// <summary>
        /// Sets how far the village has gone out and re-applies the grade at
        /// once, so a caller never has to know that the atmosphere owns the
        /// clock.
        /// </summary>
        public void SetWarmthGrade(float grade)
        {
            WarmthGrade = Mathf.Clamp01(grade);
            Soundscape?.SetWarmthGrade(WarmthGrade);
            // A dormant village writes nothing to the active scene's
            // atmosphere; the resume re-applies the grade it holds.
            if (IsDormant)
            {
                return;
            }

            ApplyCurrentAtmosphere(true);
            ApplyVisibility();
        }

        /// <summary>
        /// The frost driver is process-wide and the mother's house takes it
        /// over on the way in, so the village binds it at the end of the
        /// build and again on a resume.
        /// </summary>
        private void BindColdExposure()
        {
            AlpineColdExposure.Bind(this, areaCamera,
                () => IsInitialized && !IsDormant,
                () => GameSessionState.IsRidingAVehicle ||
                      (CabinSeat != null && CabinSeat.IsSeated) ||
                      (Workroom != null && Workroom.Environment.IsInside) || IsWarmedByStove());
        }

        /// <summary>
        /// Puts the built village to sleep behind the mother's house door
        /// instead of unloading it: every other root object of the scene
        /// (the authored camera, sun and volume) and every child of this one
        /// off - the house is built at the same origin, so village
        /// colliders, renderers and voices must be gone, not hidden - the
        /// weather controller on this object disabled so it stops writing
        /// the active scene's snow, and the listener switched off by hand so
        /// the house's listener setup finds nothing to disable and the
        /// resume knows which to give back. This object stays active: the
        /// bootstrap finds the root by it, its own per-frame atmosphere
        /// writer is gated on <see cref="IsDormant"/>, and the resume is
        /// driven from it.
        /// </summary>
        internal bool EnterDormant()
        {
            if (!IsInitialized || IsDormant)
            {
                return false;
            }

            IsDormant = true;
            dormantObjects.Clear();
            dormantBehaviours.Clear();
            dormantListener = areaCamera != null
                ? areaCamera.GetComponent<AudioListener>()
                : null;
            if (dormantListener != null && dormantListener.enabled)
            {
                dormantListener.enabled = false;
            }
            else
            {
                dormantListener = null;
            }

            GameObject[] roots = gameObject.scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                Sleep(roots[index]);
            }

            for (int index = 0; index < transform.childCount; index++)
            {
                Sleep(transform.GetChild(index).gameObject);
            }

            if (areaCamera != null)
            {
                Sleep(areaCamera.gameObject);
            }

            Sleep(Weather);
            GameLog.Info(
                "alpine_village",
                "dormant_entered",
                GameLog.Field("deactivated_objects", dormantObjects.Count),
                GameLog.Field(
                    "disabled_behaviours",
                    dormantBehaviours.Count));
            return true;
        }

        /// <summary>
        /// Wakes the dormant village behind the door back out of the
        /// mother's house, in the state a fresh build would have reached:
        /// the hierarchy and the weather controller back, the build's own
        /// camera/fog/lighting call (which also re-adopts the listener) with
        /// the held warmth grade and storm wave re-applied over it, the
        /// weather forced to the session's minute, the hero at the house's
        /// return dock by the build's own mother's-house branch - the
        /// session's arrival token consumed exactly as the build consumes
        /// it - facing away from the door with the chase camera re-seeded
        /// behind him, the motor's input back, the drunk presentation
        /// re-initialised (disabling shut it down), the frost driver bound
        /// to the village again after the house took it, and the map's
        /// idle warm restarted.
        /// </summary>
        internal void ResumeFromDormant()
        {
            if (!IsDormant)
            {
                return;
            }

            if (dormantListener != null)
            {
                dormantListener.enabled = true;
                dormantListener = null;
            }

            for (int index = dormantObjects.Count - 1; index >= 0; index--)
            {
                GameObject sleeper = dormantObjects[index];
                if (sleeper != null)
                {
                    sleeper.SetActive(true);
                }
            }

            dormantObjects.Clear();
            for (int index = 0; index < dormantBehaviours.Count; index++)
            {
                Behaviour sleeper = dormantBehaviours[index];
                if (sleeper != null)
                {
                    sleeper.enabled = true;
                }
            }

            dormantBehaviours.Clear();
            IsDormant = false;

            GameAudioMixer.ApplyProfile(GameAudioProfile.City);
            GameLog.SetScene(gameObject.scene.name);
            GameLog.SetCitySeed(GameSessionState.CitySeed);
            areaCamera = RuntimeSceneSetup.EnsureAlpineVillage();
            ApplyCurrentAtmosphere(true);
            ApplyVisibility();
            if (Weather != null)
            {
                Weather.ApplyCurrentWeather(true);
            }

            var (spawnPosition, rotation, spawnSource) = ResolveArrival();
            LocationArrival.PlacePlayer(Player, spawnPosition, rotation);
            CablewayRide.ResumeAtTerminal(Plan.Station.Cableway, ArrivalToken == AreaArrivalToken.Cableway);

            CameraFollow = areaCamera.GetComponent<PlayerCameraFollow>();
            if (CameraFollow == null)
            {
                CameraFollow = areaCamera.gameObject
                    .AddComponent<PlayerCameraFollow>();
            }

            CameraFollow.Initialize(
                areaCamera,
                Player.GameObject.transform,
                false);
            if (IntoxicationStatus != null)
            {
                IntoxicationStatus.Initialize(
                    Player,
                    CameraFollow,
                    IntoxicationHud);
            }

            // The door's outgoing theme detaches and destroys its own carrier.
            // Restore it on return, as City does for its resident exterior.
            if (Music == null || Music.IsDetachedForSceneExit)
            {
                BuildMusic();
            }

            SceneMusicPlayer[] themes =
                GetComponentsInChildren<SceneMusicPlayer>(true);
            for (int index = 0; index < themes.Length; index++)
            {
                themes[index].CancelSceneExitFade();
            }

            Music.ResumeWithFadeIn();

            BindColdExposure();
            if (Map != null)
            {
                Map.ScheduleIdleAreaWarm();
            }

            GameLog.Info(
                "alpine_village",
                "spawn_selected",
                GameLog.Field("source", spawnSource),
                GameLog.Field("arrival", ArrivalToken.ToString()),
                GameLog.Field("x", spawnPosition.x),
                GameLog.Field("y", spawnPosition.y),
                GameLog.Field("z", spawnPosition.z));
            GameLog.Info(
                "alpine_village",
                "dormant_resumed",
                GameLog.Field("spawn_source", spawnSource),
                GameLog.Field(
                    "day_index",
                    GameSessionState.GameDayIndex),
                GameLog.Field(
                    "minute_of_day",
                    GameSessionState.GameMinuteOfDay));
        }

        private void Sleep(GameObject target)
        {
            if (target == null || target == gameObject || !target.activeSelf)
            {
                return;
            }

            dormantObjects.Add(target);
            target.SetActive(false);
        }

        private void Sleep(Behaviour target)
        {
            if (target == null || !target.enabled)
            {
                return;
            }

            dormantBehaviours.Add(target);
            target.enabled = false;
        }

        /// <summary>
        /// The per-minute half of the atmosphere: lighting and the warmth
        /// presentation. Visibility is NOT here any more - it moves every
        /// frame with the storm wave and has its own writer,
        /// <see cref="ApplyVisibility"/>.
        /// </summary>
        private void ApplyCurrentAtmosphere(bool force = false)
        {
            if (areaCamera == null)
            {
                return;
            }

            int day = GameSessionState.GameDayIndex;
            int minute = GameSessionState.GameMinuteOfDay;
            if (!force &&
                day == appliedAtmosphereDay &&
                minute == appliedAtmosphereMinute)
            {
                return;
            }

            RuntimeSceneSetup.ApplyAlpineVillageLighting(
                GameTimeDayNightRules.Evaluate(
                    GameSessionState.GameTimeOfDayMinutes),
                WarmthGrade,
                force);
            ApplyVillageWarmthPresentation();
            appliedAtmosphereDay = day;
            appliedAtmosphereMinute = minute;
        }

        /// <summary>
        /// The one writer of the village's fog, background, far plane and
        /// the wall's own haze term, every frame. The wall is told what was
        /// just written to `RenderSettings` rather than re-deriving it, so
        /// the two can never disagree by a frame; and this stays on while
        /// the hero rides - the ride's fade covers whatever the wave does.
        /// </summary>
        private void ApplyVisibility()
        {
            if (areaCamera == null)
            {
                return;
            }

            RuntimeSceneSetup.ApplyAlpineVillageVisibility(
                areaCamera,
                WarmthGrade,
                StormWave);
            AlpineVillageRidgeAppearance.SetHaze(
                RenderSettings.fogColor,
                RenderSettings.fogDensity);
            PeripheralBlizzard?.SetVisibility(
                RenderSettings.fogColor,
                StormWave);
            AlpineVillageDistanceWorldBuilder.SetVisibility(RenderSettings.fogColor, StormWave);
        }

        /// <summary>
        /// The prologue will drive one value, and this one pass turns it into
        /// the four quiet losses the bibles name: fewer cords, darker rooms,
        /// dirtier snow and weaker practicals. At the current playable
        /// baseline the value remains zero, so every window is still warm.
        /// </summary>
        private void ApplyVillageWarmthPresentation()
        {
            if (World == null || World.Root == null)
            {
                return;
            }

            if (warmthProperties == null)
            {
                warmthProperties = new MaterialPropertyBlock();
            }

            Renderer[] renderers = World.Root.GetComponentsInChildren<
                Renderer>(true);
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer.name == "Lit Window" ||
                    renderer.name == "Lit Window Shade")
                {
                    float power = EvaluateWindowWarmth(renderer);
                    if (renderer.name == "Lit Window Shade")
                    {
                        power *= 0.58f;
                    }
                    ApplyWarmthColor(
                        renderer,
                        ScaleRgb(
                            AlpineVillageWorldBuilder.WarmWindowTint,
                            power));
                    continue;
                }

                if (renderer.name.StartsWith("Garland Bulbs "))
                {
                    int span = ParseTrailingNumber(renderer.name);
                    float power = EvaluateGarlandWarmth(span);
                    ApplyWarmthColor(
                        renderer,
                        ScaleRgb(
                            AlpineVillageWorldBuilder.GarlandBulbTint,
                            power));
                    continue;
                }

                if (renderer.name.EndsWith(" Snow"))
                {
                    Color dirtySnow = new Color(
                        0.43f,
                        0.405f,
                        0.355f,
                        1f);
                    ApplyWarmthColor(
                        renderer,
                        Color.Lerp(
                            AlpineVillageWorldBuilder.CleanSnowTint,
                            dirtySnow,
                            WarmthGrade * 0.68f));
                }
            }

            // The ground carries floor, enclosing rise and asphalt slots.
            // Only the floor dirties as the place
            // goes out - a wall of snow in its own shadow does not - and a
            // renderer-wide block would leak this tint onto the rise, so
            // the write is indexed.
            foreach (Renderer terrain in World.TerrainRoot.GetComponentsInChildren<Renderer>())
            {
                ApplyWarmthColor(
                    terrain,
                    Color.Lerp(
                        Color.white,
                        new Color(0.72f, 0.68f, 0.60f, 1f),
                        WarmthGrade * 0.55f),
                    AlpineVillageWorldBuilder.TerrainFloorMaterialIndex);
            }

            Light[] lights = World.Root.GetComponentsInChildren<Light>(true);
            for (int index = 0; index < lights.Length; index++)
            {
                Light light = lights[index];
                float baseIntensity;
                float power;
                if (light.name.StartsWith("Garland Lamp "))
                {
                    baseIntensity =
                        AlpineVillageWorldBuilder.GarlandLampIntensity;
                    power = EvaluateGarlandWarmth(
                        ParseTrailingNumber(light.name));
                }
                else if (light.name == "Summit Window Snow Pool")
                {
                    baseIntensity = AlpineVillageWorldBuilder
                        .SummitWindowSnowPoolIntensity;
                    power = Mathf.Lerp(1f, 0.18f, WarmthGrade);
                }
                else if (light.name == "Window Snow Pool")
                {
                    baseIntensity = AlpineVillageWorldBuilder
                        .WindowSnowPoolIntensity;
                    power = Mathf.Lerp(1f, 0.06f, WarmthGrade);
                }
                else
                {
                    continue;
                }

                light.intensity = baseIntensity * power;
                light.enabled = power > 0.025f;
            }
        }

        private float EvaluateWindowWarmth(Renderer renderer)
        {
            Transform owner = renderer.transform.parent;
            // Both pane groups are direct plot children, emitted next to one
            // another. A veiled pane belongs to exactly the same room/cutoff
            // as its preceding bright group, including the summit house.
            int windowIndex = renderer.transform.GetSiblingIndex();
            if (renderer.name == "Lit Window Shade")
            {
                windowIndex--;
            }

            string key = owner.name + "/" +
                         windowIndex;
            float unit = CitySoundStableHash.ToUnitFloat(
                CitySoundStableHash.SourceEvent(Plan.Seed, key, 0u));
            bool summit = owner.name ==
                          "Village Plot - village-mothers-house";
            float cutoff = summit
                ? Mathf.Lerp(0.62f, 1.10f, unit)
                : Mathf.Lerp(0.18f, 0.90f, unit);
            return Mathf.Lerp(
                0.04f,
                1f,
                EvaluateRemainingWarmth(WarmthGrade, cutoff, 0.10f));
        }

        private float EvaluateGarlandWarmth(int span)
        {
            // Authored out of spatial order so the village loses isolated
            // cords, not a visible wipe travelling up the street.
            float cutoff;
            switch (span)
            {
                case 0: cutoff = 0.22f; break;
                case 1: cutoff = 0.68f; break;
                case 2: cutoff = 0.36f; break;
                case 3: cutoff = 0.84f; break;
                case 4: cutoff = 0.48f; break;
                case 5: cutoff = 0.14f; break;
                case 6: cutoff = 0.74f; break;
                case 7: cutoff = 0.56f; break;
                default: cutoff = 0.92f; break;
            }

            return EvaluateRemainingWarmth(
                WarmthGrade,
                cutoff,
                0.075f);
        }

        private static float EvaluateRemainingWarmth(
            float grade,
            float cutoff,
            float feather)
        {
            float fade = Mathf.InverseLerp(
                cutoff - feather,
                cutoff + feather,
                Mathf.Clamp01(grade));
            return 1f - Mathf.SmoothStep(0f, 1f, fade);
        }

        private void ApplyWarmthColor(Renderer renderer, Color color)
        {
            warmthProperties.Clear();
            renderer.GetPropertyBlock(warmthProperties);
            warmthProperties.SetColor("_BaseColor", color);
            warmthProperties.SetColor("_Color", color);
            renderer.SetPropertyBlock(warmthProperties);
        }

        /// <summary>
        /// The same write, into one submesh's own block. A renderer-wide
        /// block would sit under every slot's block and tint them all.
        /// </summary>
        private void ApplyWarmthColor(
            Renderer renderer,
            Color color,
            int materialIndex)
        {
            warmthProperties.Clear();
            renderer.GetPropertyBlock(warmthProperties, materialIndex);
            warmthProperties.SetColor("_BaseColor", color);
            warmthProperties.SetColor("_Color", color);
            renderer.SetPropertyBlock(warmthProperties, materialIndex);
        }

        private static Color ScaleRgb(Color color, float power)
        {
            return new Color(
                color.r * power,
                color.g * power,
                color.b * power,
                color.a);
        }

        private static int ParseTrailingNumber(string value)
        {
            if (value.Length >= 2 &&
                int.TryParse(
                    value.Substring(value.Length - 2),
                    out int parsed))
            {
                return parsed;
            }

            return 0;
        }

        private void Update()
        {
            // Dormant, this object is the one thing of the village left
            // active, and it must not write the house's fog.
            if (!IsInitialized || IsDormant)
            {
                return;
            }

            // The wave first, on the same delta the game clock advanced on
            // this frame, so a pause freezes the rhythm and the haze
            // together; then the per-minute pass; then the one visibility
            // write that both feed.
            StormWaveTarget = AlpineVillageStormFieldRules
                .EvaluateStormWaveTarget(
                    GameWeatherRules.EvaluateCurrentGust());
            StormWave = AlpineVillageStormFieldRules.AdvanceStormWave(
                StormWave,
                StormWaveTarget,
                Time.deltaTime);
            ApplyCurrentAtmosphere();
            ApplyVisibility();
            if (!GameTimeScaleRuntime.IsPaused) UpdateLooseSnow();
        }

        private float nextSpindrift;
        private int treeCursor, roofCursor;
        private bool trackedSnow;

        private void UpdateLooseSnow()
        {
            Vector3 transport = BlowingSnow ? BlowingSnow.AppliedTransport : Vector3.zero;
            Vector3 drift = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(transport, Vector3.up), 5f);
            LocalAir.Wind(drift * .11f);
            bool inside = Workroom != null && Workroom.Environment.IsInside;
            if (inside && trackedSnow)
            {
                LocalAir.ShedSnow(Player);
                trackedSnow = false;
            }
            if (!inside && !IsSheltered()) trackedSnow = true;
            if (inside || GameSessionState.IsRidingAVehicle || Time.time < nextSpindrift) return;
            nextSpindrift = Time.time + .36f;
            if (GameWeatherRules.EvaluateCurrentGust() < .58f || drift.sqrMagnitude < .25f) return;
            var trees = Plan.Trees.ForestTrees;
            for (int i = 0; i < Mathf.Min(trees.Count, 48); i++)
            {
                treeCursor = (treeCursor + 1) % trees.Count;
                var tree = trees[treeCursor];
                Vector3 branch = tree.Position + Vector3.up * (tree.Height * .53f) + drift.normalized * .52f;
                if (!LocalAir.Near(branch, 14f)) continue;
                LocalAir.Snowfall(branch, drift * .29f - Vector3.up * .34f);
                break;
            }
            var plots = Plan.Plots;
            for (int i = 0; i < Mathf.Min(plots.Count, 12); ++i)
            {
                roofCursor = (roofCursor + 1) % plots.Count;
                var house = plots[roofCursor];
                Vector3 eave = house.GroundCenter + house.Facing * (house.FootprintSize.y * .5f + .23f)
                    + Vector3.up * house.Height + Vector3.Cross(Vector3.up, house.Facing)
                    * (.35f * house.FootprintSize.x * Mathf.Sin(Time.time * .93f));
                if (!LocalAir.Near(eave, 14f) || Vector3.Dot(house.Facing, drift) < .1f) continue;
                LocalAir.Snowfall(eave, drift * .52f);
                break;
            }
            var cable = Plan.Station.Cableway;
            Vector3 support = cable.UpperCableCenter + cable.LineRight * cable.TurnRadius;
            if (LocalAir.Near(support, 15f))
                LocalAir.Snowfall(support, drift * .33f - Vector3.up * .48f);
        }

        private (Vector3 Position, Quaternion Rotation, string Source) ResolveArrival()
        {
            // The loading service arms this before destination activation, so
            // consume it before any spawn decision or PlayerFactory call.
            HadAreaArrival = AreaTravelService.TryConsumeArrival(
                GameAreaId.AlpineVillage,
                out AreaArrivalToken token,
                out Vector3 arrivalPoint,
                out bool hasArrivalPoint);
            ArrivalToken = HadAreaArrival
                ? token
                : AreaArrivalToken.Default;
            VillageArrival = GameSessionState.ConsumeAlpineVillageArrival();
            bool startedAtSkiLodge = NewGameStartService.TryConsumeArrival(NewGameLocation.SkiLodge);

            Vector3 spawnPosition = Plan.SpawnPosition +
                                    Vector3.up *
                                    PlayerFactory.GroundedRootOffset;
            string spawnSource = "lane_foot";
            bool arrivedAtChartedPlace = false;
            PlayerDoorArrivalPose? exteriorDoorArrival = null;

            if (HadAreaArrival && ArrivalToken == AreaArrivalToken.Cableway)
            {
                // He arrives in the cabin and the ride seats him, but he has
                // to be built somewhere first - put him on the platform he is
                // about to step onto, so a seat that fails leaves him beside
                // the station rather than up the lane.
                spawnPosition = Plan.Station.BoardingDockPosition +
                                Vector3.up * PlayerFactory.GroundedRootOffset;
                spawnSource = "cableway_platform";
            }

            if (HadAreaArrival &&
                hasArrivalPoint &&
                new CityMapAlpineVillageTeleportGround(World.WalkableArea)
                    .TryClampArrival(
                        arrivalPoint,
                        out Vector3 pointSpawn))
            {
                // The map asked for a place, not for the area. A point it
                // cannot hold falls back to the station rather than dropping
                // the hero into the slope.
                spawnPosition = pointSpawn;
                spawnSource = "map_point";
                arrivedAtChartedPlace = true;
            }

            bool arrivedFromMothersHouse =
                !HadAreaArrival &&
                VillageArrival ==
                    AlpineVillageArrivalKind.MothersHouseDoor;
            if (arrivedFromMothersHouse)
            {
                spawnPosition = MothersHouseEntrance.ReturnPosition;
                exteriorDoorArrival =
                    PlayerDoorArrivalPose.FromDestinationDoor(
                        spawnPosition,
                        MothersHouseEntrance.GetComponent<
                            PlayerDoorActionTarget>());
                spawnSource = "mothers_house_return";
            }

            if (startedAtSkiLodge)
            {
                // Resolve from this world's lodge after composition; keep the
                // fresh start outside the moving doors and grounded on its approach.
                Vector3 approach = Plan.Expansion.LodgeEntrance - Plan.Expansion.LodgeForward * 3f;
                if (!new CityMapAlpineVillageTeleportGround(World.WalkableArea)
                    .TryClampArrival(approach, out spawnPosition))
                    throw new System.InvalidOperationException("The ski lodge start needs a clear approach.");
                spawnSource = "new_game_ski_lodge";
            }

            // Facing up the lane. The composition only works from the bottom
            // looking up, and that is the first thing an arrival should see.
            //
            // EXCEPT off the cabin, where he is standing on a `1.37 m` strip
            // with a `0.64 m` drop off both long sides. The lane bears
            // `19.9°` off the flight's own axis here, so pointing him up it
            // walks him off the side of his own staircase after two metres and
            // `0.48 m` down onto the pad - which he then cannot climb back.
            // From the cabin he is turned down the steps; the lane is what he
            // sees the moment he is off them.
            //
            // And EXCEPT off the chart, where the lane is the wrong answer
            // for the same kind of reason: the map names a place, he is put
            // down on the route to it, and what he should be looking at is
            // the place he asked for - not up a street that, at the head of
            // the lane, points into the wall of the house at the top.
            Vector3 facing = ArrivalToken == AreaArrivalToken.Cableway
                ? -Plan.Station.Cableway.LineForward
                : Plan.SpawnForward;
            if (startedAtSkiLodge) facing = Plan.Expansion.LodgeForward;
            if (arrivedAtChartedPlace)
            {
                Vector3 towards = arrivalPoint - spawnPosition;
                towards.y = 0f;
                if (towards.sqrMagnitude > 0.0001f)
                {
                    facing = towards.normalized;
                }
            }
            if (exteriorDoorArrival.HasValue)
            {
                PlayerDoorArrivalPose arrival = exteriorDoorArrival.Value;
                return (arrival.RootPosition, arrival.Rotation, spawnSource);
            }

            return (spawnPosition, Quaternion.LookRotation(facing, Vector3.up), spawnSource);
        }

        /// <summary>
        /// The village end of the line: the way back down, and the arrival if
        /// this visit came up in a cabin.
        /// </summary>
        private void BuildCableway()
        {
            bool arrivingByCabin =
                HadAreaArrival && ArrivalToken == AreaArrivalToken.Cableway;
            AlpineCablewayRideFactory.Installation installation =
                AlpineCablewayRideFactory.Install(
                    transform,
                    Player,
                    areaCamera,
                    World.Cableway,
                    Plan.Station.Cableway,
                    GameAreaId.MountainRoad,
                    arrivingByCabin);
            CabinSeat = installation.Seat;
            CablewayRide = installation.Ride;
        }

        private void BuildMusic()
        {
            var musicObject = new GameObject("Alpine Village Music");
            musicObject.transform.SetParent(transform, false);
            Music = musicObject.AddComponent<AlpineVillageMusicPlayer>();
            Music.Initialize(this);
        }

        private void BuildAtmosphere()
        {
            BuildMusic();
            Soundscape = AlpineVillageSoundscape.Create(
                transform,
                AlpineVillageSoundscapePlanner.Create(Plan),
                World.SemanticObjects,
                WarmthGrade);

            // The city's schedule, read through a permanent alpine storm.
            // Nothing here re-rolls the weather: the slot and bearing stay
            // shared, while high local floors guarantee dense snow and gale
            // transport in every one of those slots.
            WeatherShaper = new AlpineVillageWeatherShaper(
                Player.GameObject.transform,
                Plan.Lane.Start.y,
                Plan.Lane.End.y);

            var snowObject = new GameObject("Village Snow Field");
            snowObject.transform.SetParent(transform, false);
            Snow = snowObject.AddComponent<CityRainField>();
            Snow.Initialize(
                Player.GameObject.transform,
                CityNightResources.AtmosphereMaterial,
                Plan.Seed,
                WeatherShaper
                    .ShapePrecipitation(GameWeatherRules.EvaluateCurrent())
                    .RainIntensity,
                AlpineVillageWeatherRules.PrecipitationKind,
                IsSheltered());

            // The village weather still sets the distance haze and shelter state.
            var fogObject = new GameObject("Village Fog Field");
            fogObject.transform.SetParent(transform, false);
            Fog = fogObject.AddComponent<CityFogField>();
            Fog.Initialize(
                Player.GameObject.transform,
                CityNightResources.AtmosphereMaterial,
                Plan.Seed);
            Fog.BindOutdoorVolume(areaCamera, Rendering.OutdoorFogProfile.AlpineVillage);

            Weather = gameObject.AddComponent<CityWeatherController>();
            Weather.Initialize(
                Snow,
                null,
                null,
                null,
                areaCamera.transform,
                IsSheltered,
                WeatherShaper,
                Fog);
            Player.GameObject.GetComponent<PlayerCoordinatesHud>().BindWeather(Weather);

            // The garland meshes were built before the player and weather.
            // Bind them now to the one shaped wind sample already driving
            // snow and cloth; the builder cannot invent a second wind owner.
            AlpineVillageGarlandWind[] garlands =
                World.Root.GetComponentsInChildren<
                    AlpineVillageGarlandWind>(true);
            for (int index = 0; index < garlands.Length; index++)
            {
                garlands[index].BindWeather(Weather);
            }

            // A second, low layer is what makes wind legible against snow and
            // stone. It samples the real village terrain for every strip, so
            // the uphill half cannot float while the downhill half clips.
            var stormObject = new GameObject("Village Blowing Snow");
            stormObject.transform.SetParent(transform, false);
            WindSound = stormObject
                .AddComponent<MountainRoadWindSoundPlayer>();
            BlowingSnow = stormObject.AddComponent<AlpineVillageStormField>();
            BlowingSnow.Initialize(
                Player.GameObject.transform,
                Plan,
                Weather,
                CityNightResources.AtmosphereMaterial,
                Plan.Seed,
                IsSheltered,
                WindSound);

            // The conifers bend on the same shaped wind. The sound channel is
            // deliberately null: the storm field above already drives the wind
            // bed, and a second writer on that player has no defined winner.
            // The profile is the STAND's own foot range, not the lane's - see
            // MountainRoadWindDriver.Initialize for why the lane would flatten
            // the amplitude the shader exists to carry.
            if (Plan.Trees != null)
            {
                var windObject = new GameObject("Village Wind Driver");
                windObject.transform.SetParent(transform, false);
                Wind = windObject.AddComponent<MountainRoadWindDriver>();
                Wind.Initialize(
                    Weather,
                    WeatherShaper,
                    null,
                    Plan.Trees.WindFootY,
                    Plan.Trees.WindSummitY,
                    MountainRoadSurfaceAppearance.GetRecipe(
                        MountainRoadSurfaceKind.ConiferNeedles).MetersPerTile);
            }

            // Large, soft sheets close the untouched snow at the sides and
            // the ridge behind the top house. Their pure spatial plan keeps
            // every trodden route and the station-to-house sightline open;
            // unlike global fog this layer can therefore say "stay on the
            // path" without changing what the hero is allowed to traverse.
            var peripheralObject = new GameObject(
                "Village Peripheral Blizzard");
            peripheralObject.transform.SetParent(transform, false);
            PeripheralBlizzard = peripheralObject
                .AddComponent<AlpineVillagePeripheralStormField>();
            PeripheralBlizzard.Initialize(
                Player.GameObject.transform,
                Plan,
                Weather,
                CityNightResources.AtmosphereMaterial,
                Plan.Seed);

            // The raven pairs, hunched against the gale. The session
            // closure must read CabinSeat LAZILY per poll —
            // BuildAtmosphere runs before BuildCableway, so the seat
            // is still null at this moment, and a captured value would
            // gate the birds on nothing for the whole scene;
            // IsRidingAVehicle covers the ride itself either way.
            RavenRoosts = RavenRoostController.Create(
                transform,
                AlpineVillageRavenRoostPlanner.Create(
                    Plan,
                    new CityMapAlpineVillageTeleportGround(
                        World.WalkableArea),
                    Plan.Seed),
                RavenRoostSettings.AlpineVillage,
                Player.GameObject.transform,
                () => GameSessionState.IsRidingAVehicle ||
                      (CabinSeat != null && CabinSeat.IsSeated),
                Plan.Seed);
        }

        private IEnumerator BuildCommonUi(GameObject ui, CityLayout cityMapLayout)
        {
            Stopwatch uiTimer = Stopwatch.StartNew();
            IntoxicationStatus =
                ui.AddComponent<IntoxicationStatusController>();
            IntoxicationStatus.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            GameLogPhases.Report("alpine_village", "ui_status", uiTimer);
            uiTimer.Restart();

            CityMountainBoundaryPlan cityMountains =
                CityMountainBoundaryPlanner.Create(cityMapLayout);
            GameLogPhases.Report("alpine_village", "map_city_layout", uiTimer);
            yield return new CompositionStep("map_city_layout", .90f);
            uiTimer.Restart();
            Map = ui.AddComponent<CityMapController>();
            yield return Map.InitializeNetworkSteps(cityMapLayout, Player, CameraFollow, IntoxicationHud,
                CityDistrictBusPlanner.Create(cityMapLayout), cityMountains, null,
                CityLayoutCache.GetOrCreatePedestrianPlan(cityMapLayout, cityMapLayout.Seed), .94f);
            GameLogPhases.Report("alpine_village", "map_initialize", uiTimer);
            uiTimer.Restart();

            // Every tab charts pure data, so the area that is not loaded
            // costs a planner run and no GameObject at all - and nobody
            // looks at it until the map is open, so the charting waits for
            // the first M press, or for the map's own idle warm a few
            // seconds after the village is ready. The road plan comes
            // through the cache so the ride down reuses it. The teleport
            // ground handed over is THIS scene's, because the lattice
            // measures against the mask of the place the player is actually
            // standing in.
            int citySeed = GameSessionState.CitySeed;
            var arrivalGround = new CityMapAlpineVillageTeleportGround(World.WalkableArea);
            Map.ConfigureAreasOnFirstUse(arrivalGround, () =>
            {
                Stopwatch areaTimer = Stopwatch.StartNew();
                MountainRoadPlan mountainRoadMapPlan =
                    CityLayoutCache.GetOrCreateMountainRoad(citySeed);
                GameLogPhases.Report(
                    "alpine_village",
                    "map_mountain_road_plan",
                    areaTimer);
                areaTimer.Restart();
                Map.ConfigureAreas(
                    GameAreaId.AlpineVillage,
                    CityMapMountainRoadOverlayBuilder.Create(mountainRoadMapPlan),
                    request => AreaTravelService.Request(request),
                    arrivalGround,
                    CityMapAlpineVillageOverlayBuilder.Create(Plan),
                    Plan.Plots);
                GameLogPhases.Report(
                    "alpine_village",
                    "map_configure_areas",
                    areaTimer);
            });

            DebugWindow = ui.AddComponent<MinigameDebugWindow>();
            DebugWindow.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud,
                Map,
                weatherIsSnow: true);

            Inventory = ui.AddComponent<InventoryController>();
            Inventory.Initialize(
                Player,
                CameraFollow,
                IntoxicationHud);
            TargetInteraction = ui.AddComponent<InventoryTargetInteractionController>();
            TargetInteraction.Initialize(Player, CameraFollow, IntoxicationHud);
            foreach (WoodpileInteraction pile in World.Root.GetComponentsInChildren<WoodpileInteraction>(true))
            {
                pile.Initialize(TargetInteraction);
                if (pile.transform.parent.name == AlpineVillageWoodpilePlan.LodgeName) Woodpile = pile;
                if (pile.transform.parent.name == AlpineVillageWoodpilePlan.MothersHouseName) MothersHouseWoodpile = pile;
            }
            if (Woodpile == null || MothersHouseWoodpile == null)
                throw new System.InvalidOperationException("The village requires both firewood sources.");
            foreach (Transform part in World.Root.GetComponentsInChildren<Transform>(true))
            {
                if (part.name != "Ski Lodge") continue;
                Stove = part.gameObject.AddComponent<LodgeStoveInteraction>();
                Stove.Initialize(this, part);
                LodgeShelter = part.gameObject.AddComponent<LodgeShelterController>();
                LodgeShelter.Initialize(this);
                LodgeInterior = part.gameObject.AddComponent<LodgeInteriorInteractions>();
                LodgeInterior.Initialize(this);
                break;
            }
            if (Stove == null) throw new System.InvalidOperationException("Missing lodge stove.");
            InteriorAcoustics = gameObject.AddComponent<VillageInteriorAcoustics>();
            InteriorAcoustics.Initialize(this, LodgeShelter);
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
            GameLogPhases.Report("alpine_village", "ui_controllers", uiTimer);
        }

        private bool IsWarmedByStove() => Stove != null && Player.GameObject != null &&
            Stove.ProvidesWarmth(Player.GameObject.transform.position);

        /// <summary>
        /// The station/cabin use the moving shelter profile. Built rooms cull
        /// particles in their actual volume, preserving weather outside windows.
        /// </summary>
        private bool IsSheltered()
        {
            // The cabin is a closed local interior even while its root crosses
            // open village air. Treat the whole ride as shelter so neither
            // snowfall layer is born through its roof before the blackout.
            if (GameSessionState.IsRidingAVehicle)
            {
                return true;
            }

            if (Player.GameObject == null || Plan == null)
            {
                return false;
            }

            Vector3 position = Player.GameObject.transform.position;
            MountainRoadTerminalRect pad = Plan.Station.PadArea;
            return pad.ContainsXZ(position, 0.2f) &&
                   position.y >= pad.Center.y - 0.3f &&
                   position.y <= pad.Center.y + 5.4f;
        }
    }
}
