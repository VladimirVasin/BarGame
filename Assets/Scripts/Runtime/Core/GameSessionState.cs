using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public enum HomeArrivalKind
    {
        Normal = 0,
        OpeningSleep = 1,
        NewGameSleep = 2,
        DebugSleep = 3
    }

    public enum AlpineVillageArrivalKind
    {
        Default = 0,
        MothersHouseDoor = 1
    }

    public enum InventoryItemUseStatus
    {
        Success = 0,
        NotConsumable,
        MissingItem,
        NoEffect,
        MaximumIntoxication,
        ReservedForQuest,
        RequiresEquipment,
        RequiresPresentation
    }

    public readonly struct InventoryItemUseResult
    {
        internal InventoryItemUseResult(
            InventoryItemUseStatus status,
            InventoryItemId itemId,
            InventoryConsumableKind kind,
            int itemCountBefore,
            int itemCountAfter,
            int hungerBefore,
            int hungerAfter,
            int stressBefore,
            int stressAfter,
            int intoxicationBefore,
            int intoxicationAfter,
            int drinksConsumedBefore,
            int drinksConsumedAfter,
            int requestedStressRelief)
        {
            Status = status;
            ItemId = itemId;
            Kind = kind;
            ItemCountBefore = itemCountBefore;
            ItemCountAfter = itemCountAfter;
            HungerBefore = hungerBefore;
            HungerAfter = hungerAfter;
            StressBefore = stressBefore;
            StressAfter = stressAfter;
            IntoxicationBefore = intoxicationBefore;
            IntoxicationAfter = intoxicationAfter;
            DrinksConsumedBefore = drinksConsumedBefore;
            DrinksConsumedAfter = drinksConsumedAfter;
            RequestedStressRelief = requestedStressRelief;
        }

        public bool Succeeded => Status == InventoryItemUseStatus.Success;
        public InventoryItemUseStatus Status { get; }
        public InventoryItemId ItemId { get; }
        public InventoryConsumableKind Kind { get; }
        public int ItemCountBefore { get; }
        public int ItemCountAfter { get; }
        public int HungerBefore { get; }
        public int HungerAfter { get; }
        public int ActualHungerRelief => HungerBefore - HungerAfter;
        public int StressBefore { get; }
        public int StressAfter { get; }
        public int ActualStressRelief => StressBefore - StressAfter;
        public int IntoxicationBefore { get; }
        public int IntoxicationAfter { get; }
        public int ActualIntoxicationGain =>
            IntoxicationAfter - IntoxicationBefore;
        public int DrinksConsumedBefore { get; }
        public int DrinksConsumedAfter { get; }
        public int RequestedStressRelief { get; }
    }

    public static partial class GameSessionState
    {
        public const int DefaultCitySeed = 20260727;
        public const string DefaultCityBlueprintId =
            CityBlueprintCatalog.DefaultBlueprintId;
        public const int DefaultCash = 999;
        internal const int MaxDebugCash = 9999;
        public const int DefaultHunger = 0;
        public const int DefaultStress = 0;
        public const int DefaultFatigue = 0;
        public const int FirstDebugGameDayNumber = HomeApartmentDayRules.FirstDayNumber;
        public const int LastDebugGameDayNumber = HomeApartmentDayRules.LastDayNumber;
        public const string WarehouseFishKeySourceId = "warehouse.fish.key";

        private static readonly HashSet<string> collectedWorldItems =
            new HashSet<string>(StringComparer.Ordinal);
        private static readonly InventoryState inventory =
            new InventoryState();
        private static readonly WarehouseFishAssemblyState warehouseFishAssembly = new WarehouseFishAssemblyState();
        private static readonly WarehouseGateState warehouseGate = new WarehouseGateState();
        private static readonly StairwellLabyrinthPuzzleState stairwellLabyrinthPuzzles = new StairwellLabyrinthPuzzleState();
        private static readonly StairwellEncounterState stairwellEncounter = new StairwellEncounterState();
        private static readonly WarehouseFishLampState warehouseFishLamp = new WarehouseFishLampState();
        private static readonly QuestLogState questLog =
            new QuestLogState();
        private static readonly HashSet<GameDayEventId> firedDayEvents =
            new HashSet<GameDayEventId>();
        private static readonly CemeteryGraveWorkLedger graveWork =
            new CemeteryGraveWorkLedger();
        private static readonly VehicleActivityState vehicleActivity =
            new VehicleActivityState();
        private static readonly VillageHouseholdProgress villageHousehold =
            new VillageHouseholdProgress();
        private static readonly GameTimeState gameTime =
            new GameTimeState();
        private static readonly PlayerNeedsProgressionState needsProgression =
            new PlayerNeedsProgressionState();
        private static float intoxicationRecoveryElapsed;
        private static int sessionGeneration;
        internal static int SessionGeneration => sessionGeneration;
        internal static int CigarettesInCurrentPack => inventory.CigarettesInCurrentPack;
        internal static bool TryLightCigarette(int generation) =>
            generation == sessionGeneration && inventory.TryLightCigarette();
        private static long nextDrinkOrderSequence;

        public static int CitySeed { get; private set; } = DefaultCitySeed;
        internal static WeatherKind? DebugWeatherOverride { get; private set; }
        public static WarehouseFishAssemblyState WarehouseFishAssembly => warehouseFishAssembly;
        public static WarehouseGateState WarehouseGate => warehouseGate;
        public static StairwellLabyrinthPuzzleState StairwellLabyrinthPuzzles => stairwellLabyrinthPuzzles;
        public static StairwellEncounterState StairwellEncounter => stairwellEncounter;
        public static int? WarehouseStorySeed { get; private set; }
        public static bool WarehouseDoorAmbushPlayed { get; private set; }
        internal static void MarkWarehouseDoorAmbushPlayed() => WarehouseDoorAmbushPlayed = true;
        public static WarehouseFishLampState WarehouseFishLamp => warehouseFishLamp;
        public static VillageHouseholdProgress VillageHousehold => villageHousehold;
        public static string CityBlueprintId { get; private set; } =
            DefaultCityBlueprintId;
        public static string ActiveBarId { get; private set; } = string.Empty;
        public static CityReturnKind ReturnKind { get; private set; }
        public static bool IsReturningToCity =>
            ReturnKind != CityReturnKind.None;
        public static StairwellArrivalKind StairwellArrival
        {
            get;
            private set;
        } = StairwellArrivalKind.StreetDoor;
        public const int MartensPrice = 100;
        public static bool OwnsMartens { get; private set; }
        internal static bool TryBuyMartens()
        {
            if (OwnsMartens || CashBalance < MartensPrice) return false;
            CashBalance -= MartensPrice;
            OwnsMartens = true;
            Outfit = new HeroOutfit(Outfit.Jacket, Outfit.Shirt, Outfit.Trousers, HeroOutfit.Martens);
            return true;
        }

        public static HeroOutfit Outfit { get; internal set; } = HeroOutfit.Workwear;

        public static HomeArrivalKind HomeArrival
        {
            get;
            private set;
        } = HomeArrivalKind.Normal;
        /// <summary>Calendar-driven world progression, including late days.</summary>
        public static int CalendarAppearanceDayNumber => HomeApartmentDayRules.ResolveDay(GameDayNumber);
        /// <summary>The sleep cut unlocks the altered stairwell route independently of the apartment.</summary>
        public static bool HomeSleepAppearanceActive { get; private set; }
        // The authored 1–7 ranges are appearance presets selected in F9.
        public static int HomeAppearanceDayNumber { get; private set; } = HomeApartmentDayRules.FirstDayNumber;

        public static AlpineVillageArrivalKind AlpineVillageArrival
        {
            get;
            private set;
        } = AlpineVillageArrivalKind.Default;
        public const int BlackoutThreshold = 120;
        internal static int AlcoholLoad { get; private set; }
        private static AlcoholCourse alcoholCourse;
        internal static AlcoholCourse DrinkingCourse => alcoholCourse;
        internal static float JacketSpill { get; private set; }
        public static int IntoxicationLevel => Math.Min(AlcoholLoad, IntoxicationStageRules.MaximumLevel);
        internal enum BlackoutWake { None, BeforeWake, Awake }
        private static BlackoutWake blackoutWake;
        private static int blackoutAppearanceSteps;
        internal static bool BlackoutPending => blackoutWake != BlackoutWake.None;
        internal static bool CanSwallowAlcohol => !BlackoutPending && AlcoholLoad < BlackoutThreshold;
        internal static int OrderingAlcoholLoad => BlackoutPending ? BlackoutThreshold : AlcoholLoad;
        // Left and right contacts retain the heaviest deposit from each fall (0 clean, 1 dust, 2 mud).
        private static Vector2Int streetSoiling;
        internal static event Action StreetSoilingChanged;
        internal static Vector2Int StreetSoiling
        {
            get => streetSoiling;
            private set
            {
                if (streetSoiling == value) return;
                streetSoiling = value;
                StreetSoilingChanged?.Invoke();
            }
        }
        internal static void AddStreetSoil(int side, bool damp)
        {
            var soil = StreetSoiling;
            int deposit = damp ? 2 : 1;
            if (side < 0) soil.x = Math.Max(soil.x, deposit);
            else soil.y = Math.Max(soil.y, deposit);
            StreetSoiling = soil;
        }

        private static HangoverState hangover;
        internal static HangoverState Hangover => hangover;
        internal static HangoverState PerceivedHangover => blackoutWake == BlackoutWake.BeforeWake ? default : hangover;
        public static bool IsHungover => hangover.NeedsDrink;
        internal static bool PlantHangoverFoot() => !BlackoutPending && hangover.PlantFoot();
        // The street hero can go several scenes without a combat rig. Transfer
        // just living HP into each newly created body, never its action state.
        internal static MeleeCombatant StreetVitals { get; private set; } = new MeleeCombatant();

        internal static void BindStreetVitals(MeleeCombatant body)
        {
            if (body == StreetVitals) return;
            body.RestoreVitals(Math.Max(1f, StreetVitals.Health), body.Stamina);
            StreetVitals = body;
        }

        internal static HangoverBreath AdvanceHangover(float seconds, bool running, bool canShowMigraine = true)
        {
            var breath = hangover.Advance(seconds, running, canShowMigraine && !BlackoutPending, out bool contact);
            if (contact) StreetVitals.ApplyHangoverSpasm();
            return breath;
        }

        internal static void CompleteBlackoutRise()
        {
            if (blackoutWake != BlackoutWake.Awake) return;
            EndBlackout();
        }

        internal static void StartHangover()
        {
            hangover = HangoverState.AfterRise();
            TryActivateQuest(QuestId.EaseHangover);
        }

        internal static void EndBlackout() => blackoutWake = BlackoutWake.None;

        // The dose still measures what he drank. A completed blackout advances
        // the same seven looks independently, once the real street body wakes.
        internal static bool TryCommitBlackoutWake()
        {
            if (blackoutWake != BlackoutWake.BeforeWake) return false;
            blackoutWake = BlackoutWake.Awake;
            // The quest and symptoms begin together, before the player stands.
            StartHangover();
            if (HeroCorruptionLevel < HeroCorruptionRules.LastLevel) blackoutAppearanceSteps++;
            inventory.UnequipAll();
            ScarfRestingLowered = false;
            ClearHawthornUse();
            InventoryEquipmentChanged?.Invoke();
            return true;
        }

        /// <summary>Retained decay dose; drinking and the technical sleep cut raise it, recovery never lowers it.</summary>
        public static int HeroCorruptionDose { get; private set; }
        public static int HeroCorruptionLevel =>
            Math.Min(HeroCorruptionRules.LastLevel, HeroCorruptionRules.ResolveLevel(HeroCorruptionDose) + blackoutAppearanceSteps);

        /// <summary>Exact developer preview, independent of calendar and current intoxication.</summary>
        public static bool TrySetDebugHeroCorruptionLevel(int level)
        {
            if (level < HeroCorruptionRules.FirstLevel || level > HeroCorruptionRules.LastLevel)
                return false;
            blackoutAppearanceSteps = 0;
            HeroCorruptionDose = HeroCorruptionRules.MinimumDoseForLevel(level);
            return true;
        }

        /// <summary>
        /// The hero threw up and has not washed since: the face wears
        /// its soiled atlas twin until a completed shower. Session state
        /// rather than a presentation flag because the dirt has to
        /// survive an area change - he walks home from the bar with it.
        /// </summary>
        public static bool HeroMouthSoiled { get; private set; }

        /// <summary>Resting scarf posture survives travel; temporary mouth access does not.</summary>
        public static bool ScarfRestingLowered { get; internal set; }
        public static int LastTeethBrushingDayIndex
        {
            get;
            private set;
        } = -1;
        public static int HungerLevel => needsProgression.HungerLevel;
        public static int StressLevel { get; private set; } = DefaultStress;
        public static int FatigueLevel => needsProgression.FatigueLevel;
        public static DrinkId LastAlcoholicDrink { get; private set; } = DrinkId.None;
        public static int DrinksConsumed { get; private set; }
        public static int CashBalance { get; private set; } = DefaultCash;

        /// <summary>
        /// Every grave the cemetery watchman has sent the hero to,
        /// with how far the work on each has got and the line cut
        /// into its board. It is carried here rather than in the
        /// quest log because the log only knows taken and finished,
        /// and each grave has three separate acts in between.
        /// </summary>
        public static IReadOnlyList<CemeteryGraveWorkRecord>
            GraveWork => graveWork.Records;

        /// <summary>How many graves he is holding open at once: taken
        /// and not yet closed with a stone at the head.</summary>
        public static int UnfinishedGraveWorkCount =>
            graveWork.UnfinishedCount;

        /// <summary>
        /// The plot id of the first grave the hero ever closed with a
        /// stone, or null while none has been. It survives every area
        /// change and dies with the session, exactly like the grave
        /// itself — the cemetery's raven pair keys its claim off this
        /// one value and nothing else.
        /// </summary>
        public static string FirstSealedGravePlotId =>
            graveWork.FirstSealedPlotId;

        /// <summary>
        /// Where the Ferryman and his car are, and which way they are going.
        /// Both areas build him from this and nothing else, so he is never in
        /// two places and never in none.
        /// </summary>
        public static LastRouteFerrymanRideStage FerrymanRide
        {
            get;
            private set;
        } = LastRouteFerrymanRideStage.NotTaken;

        /// <summary>
        /// True while the hero is sitting in the Ferryman's moving car.
        ///
        /// The map may be opened and read throughout - watching your own
        /// marker climb the mountain is worth having - but nothing that MOVES
        /// him may fire: he is strapped into a scene, and a teleport out of a
        /// car doing eight metres a second leaves the car, the driver and the
        /// journey behind without him.
        /// </summary>
        public static bool IsRidingTheFerryman =>
            FerrymanRide == LastRouteFerrymanRideStage.InTransit ||
            FerrymanRide == LastRouteFerrymanRideStage.Returning;

        /// <summary>
        /// True while the hero is on a cableway cabin's bench and the line is
        /// running.
        ///
        /// Same rule as the car, and for the same reason. Unlike the car this
        /// is owned by a disposable ride lease, rather than a story stage: the
        /// cableway is a two-way, repeatable link, so there is nothing
        /// permanent to remember - where he is IS which scene is loaded.
        /// </summary>
        public static bool IsRidingTheCableway => vehicleActivity.IsRidingCableway;

        public static void SetRidingTheCableway(bool riding)
        {
            vehicleActivity.SetCablewayActive(riding);
        }

        public static IDisposable AcquireCablewayRide()
        {
            return vehicleActivity.AcquireCablewayRide();
        }

        /// <summary>
        /// What the passenger has done to the Ferryman's dash: the radio,
        /// where its tuning knob stands, and the glovebox lid. On the
        /// session rather than the car because the ride crosses an area
        /// boundary and the mountain raises a NEW car from the ride stage -
        /// a radio switched on at the island has to still be on when the
        /// lights come back.
        /// </summary>
        public static LastRouteCarDashboardState CarDashboard
        {
            get;
            private set;
        } = LastRouteCarDashboardState.Default;

        public static void SetCarDashboard(LastRouteCarDashboardState state)
        {
            bool powerChanged = CarDashboard.RadioOn != state.RadioOn;
            bool tuningChanged = CarDashboard.TuningDetent != state.TuningDetent;
            CarDashboard = state;
            // Close the gate before loading a station while switching off;
            // open it only after choosing the station while switching on.
            if (powerChanged && !state.RadioOn)
                LastRouteRadioMusicPlayer.ApplyPowerState(false);
            if (tuningChanged)
                LastRouteRadioMusicPlayer.ApplyTuningState(state.TuningDetent);
            if (powerChanged && state.RadioOn)
            {
                LastRouteRadioMusicPlayer.ApplyPowerState(true);
            }
        }

        /// <summary>Either vehicle, for the gates that do not care which.
        /// </summary>
        public static bool IsRidingAVehicle =>
            IsRidingTheFerryman || IsRidingTheCableway;
        public static float BalanceCheckDelayRemaining { get; private set; }
        public static int BalanceCheckSequence { get; private set; }
        internal static float FallPressure { get; set; }
        public static IReadOnlyList<InventoryItemStack> InventoryItems =>
            inventory.Items;
        public static event Action InventoryEquipmentChanged;
        /// <summary>Committed finite world stock changed, including a new session reset.</summary>
        public static event Action WorldItemsChanged;
        public static IReadOnlyList<QuestLogEntry> Quests =>
            questLog.Entries;

        /// <summary>Raised whenever a quest goes up or comes down, so
        /// the corner notice does not have to poll the log.</summary>
        public static event Action QuestLogChanged;

        /// <summary>A quest has gone up that the player has not opened
        /// the journal since.</summary>
        public static bool HasUnreadQuests { get; private set; }

        /// <summary>Whether the journal has ever been opened this
        /// session. The first notice waits for that; later ones do
        /// not, because by then he knows the key.</summary>
        public static bool HasOpenedJournal { get; private set; }

        /// <summary>Unscaled time of the last activation, which is what
        /// the later, timed notice counts from. Unscaled because the
        /// journal and the pause menu stop the scaled clock.</summary>
        public static float LastQuestActivatedUnscaledTime
        {
            get;
            private set;
        }
        public static int CollectedWorldItemCount =>
            collectedWorldItems.Count;
        public static bool IsGameTimeRunning => gameTime.IsRunning;
        public static int GameDayIndex => gameTime.DayIndex;
        public static int GameDayNumber => gameTime.DayNumber;
        public static int GameHour => gameTime.Hour;
        public static int GameMinute => gameTime.Minute;
        public static int GameMinuteOfDay => gameTime.MinuteOfDay;
        public static double GameTimeOfDayMinutes =>
            gameTime.TimeOfDayMinutes;
        public static double GameDayFraction => gameTime.DayFraction;
        public static bool DebugCityMapOnArrivalRequested
        {
            get;
            private set;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            SessionCheckpointService.Clear();
            InventoryEquipmentChanged = null;
            WorldItemsChanged = null;
            QuestLogChanged = null;
            ResetToDefaults();
        }

        public static void BeginNewGame(string reason = "new_game_start")
        {
            SessionCheckpointService.Clear();
            Rendering.HawthornHealingPulse.Clear();
            HawthornHealingAudio.ResetSession();
            ResetToDefaults();
            ThrownVodkaBottle.ClearForNewSession();
            GameTimeScaleRuntime.ResetSession();
            IntoxicationAudioDriver.ResetSession();
            GameLog.Info(
                "session",
                "new_game_started",
                GameLog.Field("reason", reason),
                GameLog.Field("city_seed", CitySeed),
                GameLog.Field(
                    "city_blueprint_id",
                    CityBlueprintId),
                GameLog.Field("cash_balance", CashBalance),
                GameLog.Field("hunger", HungerLevel),
                GameLog.Field("stress", StressLevel),
                GameLog.Field("fatigue", FatigueLevel),
                GameLog.Field(
                    "home_arrival",
                    HomeArrival.ToString()));
        }

        public static bool TryStartGameTimeFromWake()
        {
            return gameTime.TryStartFromWake();
        }

        /// <summary>
        /// Starts a fresh run's clock at a chosen minute of day one. This is
        /// not a wake plus an advance: advancing also ages hunger and fatigue,
        /// and a new game has not been awake for those minutes.
        /// </summary>
        public static bool TryStartGameTimeAt(int minuteOfDay)
        {
            return gameTime.TryStartAt(minuteOfDay);
        }

        public static bool TryPrepareGameTimeAt(int minuteOfDay) => gameTime.TryPrepareAt(minuteOfDay);
        public static bool TryStartPreparedGameTime() => gameTime.TryStartPrepared();

        internal static bool TrySetDebugWeather(WeatherKind? kind)
        {
            if (kind == DebugWeatherOverride ||
                (kind.HasValue && (uint)kind.Value > (uint)WeatherKind.Thunderstorm))
            {
                return false;
            }

            DebugWeatherOverride = kind;
            return true;
        }

        public static bool TrySetDebugGameDay(int dayNumber)
        {
            if (dayNumber < FirstDebugGameDayNumber ||
                dayNumber > LastDebugGameDayNumber)
            {
                return false;
            }

            int previousDayNumber = gameTime.DayNumber;
            if (!gameTime.TrySetDayNumber(dayNumber) &&
                !(HomeSleepAppearanceActive && previousDayNumber == dayNumber))
            {
                return false;
            }

            // Re-selecting today's date also restores the ordinary stairwell.
            HomeSleepAppearanceActive = false;
            // A debug jump to a later day must land on that day's world,
            // not on day one's with a different number on it.
            SyncDayEvents();
            GameLog.Info(
                "session",
                "debug_game_day_changed",
                GameLog.Field(
                    "previous_day_number",
                    previousDayNumber),
                GameLog.Field("day_number", gameTime.DayNumber),
                GameLog.Field("hour", gameTime.Hour),
                GameLog.Field("minute", gameTime.Minute));
            return true;
        }

        internal static bool TrySetDebugHomeAppearance(int level)
        {
            if (level < HomeApartmentDayRules.FirstDayNumber || level > HomeApartmentDayRules.LastDayNumber ||
                level == HomeAppearanceDayNumber) return false;
            HomeAppearanceDayNumber = level;
            return true;
        }

        internal static void CommitHomeSleepAppearance()
        {
            // Preserve any dose already beyond the last presentation threshold.
            HomeSleepAppearanceActive = true;
            HeroCorruptionDose = Math.Max(HeroCorruptionDose,
                HeroCorruptionRules.MinimumDoseForLevel(HeroCorruptionRules.LastLevel));
        }

        public static void AdvanceGameTime(float scaledDelta)
        {
            double advancedGameMinutes = gameTime.Advance(scaledDelta);
            SyncDayEvents();
            PlayerNeedsProgressionResult progression =
                needsProgression.Advance(advancedGameMinutes);
            if (!progression.Changed)
            {
                return;
            }

            GameLog.Info(
                "needs",
                "passive_progressed",
                GameLog.Field(
                    "elapsed_game_minutes",
                    advancedGameMinutes),
                GameLog.Field(
                    "previous_hunger",
                    progression.HungerBefore),
                GameLog.Field("hunger", progression.HungerAfter),
                GameLog.Field(
                    "previous_fatigue",
                    progression.FatigueBefore),
                GameLog.Field("fatigue", progression.FatigueAfter));
        }

        /// <summary>
        /// True once the calendar has opened this event in this
        /// session. It stays true afterwards: an event is a thing that
        /// happened, not a thing that is happening, so a debug jump
        /// back to an earlier day does not un-happen it.
        /// </summary>
        public static bool HasDayEventFired(GameDayEventId id)
        {
            return firedDayEvents.Contains(id);
        }

        /// <summary>
        /// Opens whatever the calendar has reached. Called from the one
        /// place the clock rolls a day over and from the debug day
        /// jump, so a day cannot arrive without the work that belongs
        /// to it.
        ///
        /// Each event fires exactly once per session, tracked here
        /// rather than left to each event to be idempotent on its own.
        /// Quest activation happens to be safe to repeat; the next
        /// event somebody dates will not be, and that is not the kind
        /// of thing that should have to be remembered.
        /// </summary>
        private static void SyncDayEvents()
        {
            int dayNumber = gameTime.DayNumber;
            IReadOnlyList<GameDayScheduleEntry> schedule =
                GameDaySchedule.All;
            for (int index = 0; index < schedule.Count; index++)
            {
                GameDayScheduleEntry entry = schedule[index];
                if (dayNumber < entry.FirstDayNumber ||
                    !firedDayEvents.Add(entry.Id))
                {
                    continue;
                }

                ApplyDayEvent(entry.Id);
                GameLog.Info(
                    "session",
                    "day_event_opened",
                    GameLog.Field("event_id", entry.Id.ToString()),
                    GameLog.Field(
                        "scheduled_day_number",
                        entry.FirstDayNumber),
                    GameLog.Field("day_number", dayNumber));
            }
        }

        /// <summary>
        /// The one place an event on the calendar turns into a change
        /// in the world. Add a case here when a row is added to
        /// <see cref="GameDaySchedule"/>; the schedule itself stays
        /// pure data.
        /// </summary>
        private static void ApplyDayEvent(GameDayEventId id)
        {
            switch (id)
            {
                case GameDayEventId.FeedTheCatOpens:
                    TryActivateQuest(QuestId.FeedTheCat);
                    return;
                default:
                    return;
            }
        }

        private static void ResetToDefaults()
        {
            Array.Clear(kioskTableProgress, 0, kioskTableProgress.Length);
            ClearHawthornUse();
            stairwellLabyrinthPuzzles.Reset();
            stairwellEncounter.Reset();
            CityFishSupplySession.ResetForNewGame();
            CityResidentTransitSession.RestoreCheckpoint(null);
            WarehouseStoryEntryService.ResetPending();
            WarehouseStorySeed = null;
            sessionGeneration = sessionGeneration == int.MaxValue
                ? 1
                : sessionGeneration + 1;
            dumpsterRun = sessionGeneration;
            nextDrinkOrderSequence = 0L;
            vehicleActivity.Reset();
            villageHousehold.Reset();
            CityWetSurfaceRegistry.ResetForNewSession();
            HeroRain.Set(default);
            ChurchGardenPotSessionState.ResetForNewSession();
            LodgeStoveSessionState.ResetForNewSession();
            LodgeShelterSessionState.ResetForNewSession();
            HomeUrineEffect.ResetSession();
            AlpineColdExposure.ResetSession();
            // A new game gets a new salt, so the street does not open with
            // the insult the last playthrough opened with.
            CityPedestrianInsultSessionState.ResetForNewSession();
            CitySeed = DefaultCitySeed;
            DebugWeatherOverride = null;
            CityBlueprintId = DefaultCityBlueprintId;
            ActiveBarId = string.Empty;
            ReturnKind = CityReturnKind.None;
            StairwellArrival = StairwellArrivalKind.StreetDoor;
            OwnsMartens = false;
            Outfit = HeroOutfit.Workwear;
            HomeArrival = HomeArrivalKind.Normal;
            HomeAppearanceDayNumber = HomeApartmentDayRules.FirstDayNumber;
            HomeSleepAppearanceActive = false;
            AlpineVillageArrival = AlpineVillageArrivalKind.Default;
            DebugCityMapOnArrivalRequested = false;
            AlcoholLoad = 0;
            alcoholCourse = default;
            EndBlackout();
            hangover = default;
            StreetVitals = new MeleeCombatant();
            blackoutAppearanceSteps = 0;
            HeroCorruptionDose = 0;
            // A new game starts with a clean face; assigned directly
            // because nothing here is a change worth a log line.
            HeroMouthSoiled = false;
            JacketSpill = 0;
            StreetSoiling = default;
            ScarfRestingLowered = false;
            needsProgression.Reset();
            StressLevel = DefaultStress;
            intoxicationRecoveryElapsed = 0f;
            LastAlcoholicDrink = DrinkId.None;
            DrinksConsumed = 0;
            CashBalance = DefaultCash;
            graveWork.Reset();
            FerrymanRide = LastRouteFerrymanRideStage.NotTaken;
            CarDashboard = LastRouteCarDashboardState.Default;
            CityMusicPlayer.ResetSession();
            LastRouteRadioMusicPlayer.ResetSession();
            LastRouteRideSpeechSession.ResetSession();
            MothersHouseMotherSpeechSession.ResetSession();
            gameTime.Reset();
            BalanceCheckDelayRemaining = 0f;
            BalanceCheckSequence = 0;
            FallPressure = 0;
            LastTeethBrushingDayIndex = -1;
            collectedWorldItems.Clear();
            dumpsterSearches.Clear();
            inventory.ResetWithStarterItems();
            storyPistolState = null;
            PistolBeltWorn = false;
            warehouseFishAssembly.Reset();
            warehouseGate.Reset();
            WarehouseDoorAmbushPlayed = false;
            warehouseFishLamp.Reset();
            WorldItemsChanged?.Invoke();
            InventoryEquipmentChanged?.Invoke();
            questLog.ResetWithStarterQuests();
            pistolRemarks = new PistolRemarks(System.Guid.NewGuid().GetHashCode());
            firedDayEvents.Clear();
            HasUnreadQuests = false;
            HasOpenedJournal = false;
            LastQuestActivatedUnscaledTime = 0f;
            // Day one of a new game is still a day, so anything the
            // calendar dates to it opens right here rather than
            // waiting for the first tick of the clock.
            SyncDayEvents();
            GameLog.SetCitySeed(CitySeed);
        }

        public static QuestStatus GetQuestStatus(QuestId questId)
        {
            return questLog.GetStatus(questId);
        }

        public static bool IsQuestActive(QuestId questId)
        {
            return questLog.GetStatus(questId) == QuestStatus.Active;
        }

        internal static void AdvanceInsurance(int expected)
        {
            if (questLog.Advance(QuestId.MedicalInsurance, expected))
                QuestLogChanged?.Invoke();
        }

        public static bool TryActivateQuest(QuestId questId)
        {
            bool activated = questLog.TryActivate(questId);
            if (activated)
            {
                HasUnreadQuests = true;
                LastQuestActivatedUnscaledTime = Time.unscaledTime;
                GameLog.Info(
                    "quest",
                    "quest_activated",
                    GameLog.Field("quest_id", questId.ToString()));
                QuestLogChanged?.Invoke();
            }

            return activated;
        }

        public static bool TryCompleteQuest(QuestId questId)
        {
            bool completed = questLog.TryComplete(questId);
            if (completed)
            {
                GameLog.Info(
                    "quest",
                    "quest_completed",
                    GameLog.Field("quest_id", questId.ToString()));
                QuestLogChanged?.Invoke();
            }

            return completed;
        }

        /// <summary>
        /// The journal has been read: the corner stops asking for it.
        ///
        /// Completing a quest deliberately does NOT raise the unread
        /// flag. The player is standing in the thing he just finished,
        /// so a corner blinking at him about it is telling him what he
        /// can already see; only work he has not been told about yet
        /// is worth interrupting for.
        /// </summary>
        public static void MarkQuestsRead()
        {
            HasUnreadQuests = false;
            HasOpenedJournal = true;
        }

        /// <summary>How far the work on one plot has got. Unclaimed
        /// for a plot he was never sent to.</summary>
        public static CemeteryGraveWorkStage GetGraveWorkStage(
            string plotId)
        {
            return graveWork.GetStage(plotId);
        }

        /// <summary>
        /// Moves one grave one or more rungs up its ladder, opening a
        /// record for it the first time. Refuses anything that is not
        /// forward: each worksite is rebuilt from its own record
        /// alone, so a stage that could go back would be a grave that
        /// closes and opens again.
        ///
        /// The quest log is kept in step here rather than by the
        /// worksites, because it is one entry over however many holes
        /// are open: taking any grave puts it up, and only the last
        /// unfinished one takes it down again.
        /// </summary>
        public static bool TryAdvanceGraveWork(
            string plotId,
            CemeteryGraveWorkStage stage)
        {
            CemeteryGraveWorkStage previous =
                graveWork.GetStage(plotId);
            string firstSealedBefore = graveWork.FirstSealedPlotId;
            if (!graveWork.TryAdvance(plotId, stage))
            {
                return false;
            }

            GameLog.Info(
                "quest",
                "grave_work_advanced",
                GameLog.Field("plot", plotId),
                GameLog.Field("previous_stage", previous.ToString()),
                GameLog.Field("stage", stage.ToString()));
            // The null-to-id transition happens once per session, and
            // only the live build in which it happens can observe it —
            // which is why it is logged here and not derived later.
            if (firstSealedBefore == null &&
                graveWork.FirstSealedPlotId != null)
            {
                GameLog.Info(
                    "city",
                    "cemetery_first_grave_sealed",
                    GameLog.Field("plot", plotId));
            }

            if (stage == CemeteryGraveWorkStage.Marked)
            {
                TryActivateQuest(QuestId.DigTheGrave);
            }
            else if (graveWork.UnfinishedCount == 0)
            {
                TryCompleteQuest(QuestId.DigTheGrave);
            }

            return true;
        }

        /// <summary>
        /// Moves the one journey out of the city one rung up its ladder.
        /// Refuses anything that is not the next thing that can happen. Both
        /// areas are rebuilt from this value alone, so a stage that could be
        /// set to anything would be a car that arrives at the cafe and then
        /// reappears on the island it left.
        ///
        /// The ring closes at exactly one place and it is the only step that
        /// is not an increment: <see cref="LastRouteFerrymanRideStage.Returning"/>
        /// back to <see cref="LastRouteFerrymanRideStage.NotTaken"/>, which is
        /// the car reaching the island again. Everything else still only ever
        /// goes forwards.
        /// </summary>
        public static bool TryAdvanceFerrymanRide(
            LastRouteFerrymanRideStage stage)
        {
            bool closesTheRing =
                stage == LastRouteFerrymanRideStage.NotTaken &&
                FerrymanRide == LastRouteFerrymanRideStage.Returning;
            if (!closesTheRing && stage <= FerrymanRide)
            {
                return false;
            }

            LastRouteFerrymanRideStage previous = FerrymanRide;
            FerrymanRide = stage;
            GameLog.Info(
                "lastroute",
                "ferryman_ride_advanced",
                GameLog.Field("previous_stage", previous.ToString()),
                GameLog.Field("stage", stage.ToString()));
            return true;
        }

        /// <summary>The line standing on one grave's board, or empty
        /// while it is bare.</summary>
        public static string GetGraveEpitaph(string plotId)
        {
            return graveWork.GetEpitaph(plotId);
        }

        /// <summary>
        /// Cuts the hero's line into one plaque. It is written once:
        /// a second attempt is refused rather than allowed to correct
        /// the first, because the board has already been nailed on and
        /// the whole point of the thing is that it is final.
        ///
        /// Whatever is handed in is trimmed to what a plaque holds
        /// before it is kept, so the stored value and the rendered one
        /// are the same string.
        /// </summary>
        public static bool TrySetGraveEpitaph(
            string plotId,
            string text)
        {
            if (!graveWork.TrySetEpitaph(plotId, text))
            {
                return false;
            }

            GameLog.Info(
                "quest",
                "grave_epitaph_written",
                GameLog.Field("plot", plotId),
                GameLog.Field(
                    "words",
                    CemeteryEpitaph.CountWords(
                        graveWork.GetEpitaph(plotId))));
            return true;
        }

        internal static bool TrySetDebugCash(int balance)
        {
            if (balance < 0 || balance > MaxDebugCash) return false;
            if (balance == CashBalance) return true;
            int previousCash = CashBalance;
            CashBalance = balance;
            GameLog.Info("session", "debug_cash_set",
                GameLog.Field("cash_before", previousCash),
                GameLog.Field("cash_balance", CashBalance));
            return true;
        }

        /// <summary>All gameplay earnings pass through this logged gate.</summary>
        public static bool TryEarnCash(int amount, string reason)
        {
            if (amount <= 0)
            {
                return false;
            }

            int previousCash = CashBalance;
            CashBalance = (int)Math.Min(
                (long)CashBalance + amount,
                int.MaxValue);
            GameLog.Info(
                "session",
                "cash_earned",
                GameLog.Field(
                    "reason",
                    string.IsNullOrWhiteSpace(reason)
                        ? string.Empty
                        : reason),
                GameLog.Field("amount", CashBalance - previousCash),
                GameLog.Field("cash_before", previousCash),
                GameLog.Field("cash_balance", CashBalance));
            return true;
        }

        public static bool IsInventoryItemReservedForQuest(
            InventoryItemId itemId)
        {
            return itemId == InventoryItemId.OpenStewCan &&
                   GetQuestStatus(QuestId.FeedTheCat) !=
                       QuestStatus.Completed;
        }

        public static bool TryAddInventoryItem(
            InventoryItemId itemId,
            int count = 1)
        {
            bool added = inventory.TryAdd(itemId, count);
            if (added)
            {
                GameLog.Info(
                    "inventory",
                    "item_added",
                    GameLog.Field("item_id", itemId.ToString()),
                    GameLog.Field("count", count),
                    GameLog.Field(
                        "total_count",
                        inventory.GetCount(itemId)));
            }

            return added;
        }

        public static int GetInventoryItemCount(
            InventoryItemId itemId)
        {
            return inventory.GetCount(itemId);
        }

        public static bool HasInventoryItem(
            InventoryItemId itemId,
            int count = 1)
        {
            return count > 0 &&
                   inventory.GetCount(itemId) >= count;
        }

        public static bool TryRemoveInventoryItem(
            InventoryItemId itemId,
            int count = 1)
        {
            bool wasEquipped = inventory.IsEquipped(itemId);
            bool removed = inventory.TryRemove(itemId, count);
            if (removed)
            {
                if (wasEquipped && !inventory.IsEquipped(itemId))
                {
                    if (itemId == InventoryItemId.Scarf) ScarfRestingLowered = false;
                    InventoryEquipmentChanged?.Invoke();
                }

                GameLog.Info(
                    "inventory",
                    "item_removed",
                    GameLog.Field("item_id", itemId.ToString()),
                    GameLog.Field("count", count),
                    GameLog.Field(
                        "remaining_count",
                        inventory.GetCount(itemId)));
            }

            return removed;
        }

        /// <summary>The prepared table takes all three finite cans together, once per game.</summary>
        public static bool TryBeginWarehouseFishAssembly()
        {
            if (warehouseFishAssembly.HasTransferredCans || !inventory.TryRemoveThreeDistinct(
                InventoryItemId.RottenFishTailCan, InventoryItemId.RottenFishBellyCan,
                InventoryItemId.RottenFishHeadCan)) return false;
            warehouseFishAssembly.BeginPouring();
            GameLog.Info("inventory", "warehouse_fish_cans_transferred");
            return true;
        }

        /// <summary>Completion grants the unique key before its receipt, which can be retried independently.</summary>
        public static bool TryGrantWarehouseFishKey()
        {
            if (warehouseFishAssembly.Phase != WarehouseFishAssemblyPhase.Complete) return false;
            if (warehouseFishAssembly.RewardGranted) return true;
            if (!IsWorldItemCollected(WarehouseFishKeySourceId) &&
                !TryCollectWorldItem(WarehouseFishKeySourceId, InventoryItemId.WarehouseGateKey)) return false;
            warehouseFishAssembly.MarkRewardGranted();
            return true;
        }

        /// <summary>The fish key unlocks this session's valve without consuming or duplicating the key.</summary>
        public static bool TryUnlockWarehouseGate()
        {
            bool alreadyUnlocked = warehouseGate.Unlocked;
            if (!warehouseGate.TryUnlock(inventory.GetCount(InventoryItemId.WarehouseGateKey) > 0)) return false;
            if (!alreadyUnlocked) GameLog.Info("combat", "warehouse_gate_unlocked");
            return true;
        }

        private static PistolState.Snapshot? storyPistolState;
        // Putting the gun back frees a hand, but leaves its harness on the body.
        internal static bool PistolBeltWorn { get; private set; }

        internal static void PrepareDebugPistol()
        {
            storyPistolState = PistolState.EmptySnapshot();
            TryCollectWorldItem("debug.last_cartridge", InventoryItemId.LastCartridge);
        }

        internal static bool TryLoadLastCartridge(CombatActor actor)
        {
            var pistol = actor.Pistol;
            if (!HasInventoryItem(InventoryItemId.CombatPistol) || pistol == null ||
                !pistol.CanLoadSingleRound || !TryRemoveInventoryItem(InventoryItemId.LastCartridge)) return false;
            // No callbacks during removal of this non-equippable item.
            pistol.TryLoadSingleRound();
            storyPistolState = pistol.Capture();
            return true;
        }

        internal static void ApplyStoryPistolState(CombatActor actor)
        {
            if (!HasInventoryItem(InventoryItemId.CombatPistol) ||
                actor?.CarriedFirearm(CombatWeaponId.Pistol) is not PistolState pistol) return;
            if (storyPistolState.HasValue) pistol.Restore(storyPistolState.Value);
            else storyPistolState = pistol.Capture();
            if (HasInventoryItem(InventoryItemId.LastCartridge))
                actor.PrepareLastCartridge();
        }

        internal static void CaptureStoryPistolState(CombatActor actor)
        {
            if (HasInventoryItem(InventoryItemId.CombatPistol) &&
                actor?.CarriedFirearm(CombatWeaponId.Pistol) is PistolState pistol)
                storyPistolState = pistol.Capture();
        }

        public static InventoryItemId RightHandItem => inventory.RightHand;
        public static InventoryItemId LeftHandItem => inventory.LeftHand;
        internal static bool SwapHands() => LeftHandItem != InventoryItemId.None &&
            TrySetInventoryItemEquipped(LeftHandItem, true);

        public static bool IsInventoryItemEquipped(InventoryItemId itemId)
        {
            return inventory.IsEquipped(itemId);
        }

        public static bool TrySetInventoryItemEquipped(
            InventoryItemId itemId,
            bool equipped)
        {
            bool previous = inventory.IsEquipped(itemId);
            var right = RightHandItem;
            var left = LeftHandItem;
            // The warehouse/polygon has a dedicated loadout (including the two-handed shotgun).
            bool single = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == SceneIds.CombatTest;
            if (!inventory.TrySetEquipped(itemId, equipped, single))
            {
                return false;
            }

            if (itemId == InventoryItemId.CombatPistol && equipped) PistolBeltWorn = true;
            if (previous != equipped || right != RightHandItem || left != LeftHandItem)
            {
                if (itemId is InventoryItemId.CombatCrowbar or InventoryItemId.CombatPistol || DrinkContainerCatalog.IsDrink(itemId))
                    ClearHawthornUse();
                if (itemId == InventoryItemId.Scarf) ScarfRestingLowered = false;
                InventoryEquipmentChanged?.Invoke();
                GameLog.Info(
                    "inventory",
                    "equipment_changed",
                    GameLog.Field("item_id", itemId.ToString()),
                    GameLog.Field("equipped", equipped));
            }

            return true;
        }

        public static void UpdateNeeds(int hunger, int stress)
        {
            int nextHunger = Mathf.Clamp(
                hunger,
                PlayerNeedsRules.MinimumLevel,
                PlayerNeedsRules.MaximumLevel);
            int nextStress = Mathf.Clamp(
                stress,
                PlayerNeedsRules.MinimumLevel,
                PlayerNeedsRules.MaximumLevel);
            if (HungerLevel == nextHunger && StressLevel == nextStress)
            {
                return;
            }

            int previousHunger = HungerLevel;
            int previousStress = StressLevel;
            if (previousHunger != nextHunger)
            {
                needsProgression.SetHunger(nextHunger);
            }

            StressLevel = nextStress;
            GameLog.Info(
                "needs",
                "levels_changed",
                GameLog.Field("previous_hunger", previousHunger),
                GameLog.Field("hunger", HungerLevel),
                GameLog.Field("previous_stress", previousStress),
                GameLog.Field("stress", StressLevel));
        }

        public static void UpdateFatigue(int fatigue)
        {
            int nextFatigue = Mathf.Clamp(
                fatigue,
                PlayerNeedsRules.MinimumLevel,
                PlayerNeedsRules.MaximumLevel);
            int previousFatigue = FatigueLevel;
            needsProgression.SetFatigue(nextFatigue);
            if (previousFatigue == nextFatigue)
            {
                return;
            }

            GameLog.Info(
                "needs",
                "fatigue_changed",
                GameLog.Field("previous_fatigue", previousFatigue),
                GameLog.Field("fatigue", FatigueLevel));
        }

        public static void ResetFatigueAfterSleep()
        {
            UpdateFatigue(DefaultFatigue);
        }

        /// <summary>
        /// A completed bathroom ritual (toilet, shower) relieves a
        /// little stress. Ungated: every completed scene commits.
        /// </summary>
        public static void CommitBathroomStressRelief(
            string sourceId,
            int relief)
        {
            // Only the shower washes the face; the toilet relieves the
            // same stress but puts no water on him, so a soiled mouth
            // stays soiled through it.
            if (string.Equals(sourceId, "shower", StringComparison.Ordinal))
            {
                SetHeroMouthSoiled(false, sourceId);
                JacketSpill = 0;
                StreetSoiling = default;
            }

            PlayerNeedReliefResult result =
                PlayerNeedsRules.ApplyStressRelief(
                    StressLevel,
                    relief);
            UpdateNeeds(HungerLevel, result.LevelAfter);
            GameLog.Info(
                "needs",
                "bathroom_stress_relief",
                GameLog.Field(
                    "source_id",
                    sourceId ?? string.Empty),
                GameLog.Field("requested_relief", relief),
                GameLog.Field(
                    "actual_relief",
                    result.ActualRelief),
                GameLog.Field("stress_after", result.LevelAfter));
        }

        /// <summary>
        /// Teeth brushing relieves stress once per game day; the scene
        /// stays replayable, only the relief is gated.
        /// </summary>
        public static bool TryCommitTeethBrushingRelief(int relief)
        {
            if (GameDayIndex == LastTeethBrushingDayIndex)
            {
                GameLog.Info(
                    "needs",
                    "teeth_brushing_relief_ignored",
                    GameLog.Field("day_index", GameDayIndex));
                return false;
            }

            LastTeethBrushingDayIndex = GameDayIndex;
            PlayerNeedReliefResult result =
                PlayerNeedsRules.ApplyStressRelief(
                    StressLevel,
                    relief);
            UpdateNeeds(HungerLevel, result.LevelAfter);
            GameLog.Info(
                "needs",
                "teeth_brushing_relief",
                GameLog.Field("day_index", GameDayIndex),
                GameLog.Field("requested_relief", relief),
                GameLog.Field(
                    "actual_relief",
                    result.ActualRelief),
                GameLog.Field("stress_after", result.LevelAfter));
            return true;
        }

        public static InventoryItemUseResult EvaluateInventoryItemUse(
            InventoryItemId itemId)
        {
            int itemCount = inventory.GetCount(itemId);
            if (!InventoryConsumableCatalog.TryGet(
                    itemId,
                    out InventoryConsumableDefinition definition))
            {
                return CreateInventoryItemUseResult(
                    InventoryItemUseStatus.NotConsumable,
                    itemId,
                    default,
                    itemCount,
                    itemCount);
            }

            if (itemCount <= 0)
            {
                return CreateInventoryItemUseResult(
                    InventoryItemUseStatus.MissingItem,
                    itemId,
                    definition.Kind,
                    itemCount,
                    itemCount);
            }

            if (itemId == InventoryItemId.HawthornTincture)
                return CreateInventoryItemUseResult(InventoryItemUseStatus.RequiresPresentation, itemId,
                    definition.Kind, itemCount, itemCount);
            if (DrinkContainerCatalog.IsDrink(itemId))
                return CreateInventoryItemUseResult(InventoryItemUseStatus.RequiresEquipment, itemId,
                    definition.Kind, itemCount, itemCount);

            if (IsInventoryItemReservedForQuest(itemId))
            {
                return CreateInventoryItemUseResult(
                    InventoryItemUseStatus.ReservedForQuest,
                    itemId,
                    definition.Kind,
                    itemCount,
                    itemCount);
            }

            if (definition.Kind == InventoryConsumableKind.Food)
            {
                PlayerNeedReliefResult relief =
                    PlayerNeedsRules.ApplyFoodRelief(
                        HungerLevel,
                        definition.HungerRelief);
                return new InventoryItemUseResult(
                    InventoryItemUseStatus.Success,
                    itemId,
                    definition.Kind,
                    itemCount,
                    itemCount - 1,
                    HungerLevel,
                    relief.LevelAfter,
                    StressLevel,
                    StressLevel,
                    IntoxicationLevel,
                    IntoxicationLevel,
                    DrinksConsumed,
                    DrinksConsumed,
                    0);
            }

            if (!CanSwallowAlcohol)
            {
                return CreateInventoryItemUseResult(
                    InventoryItemUseStatus.MaximumIntoxication,
                    itemId,
                    definition.Kind,
                    itemCount,
                    itemCount);
            }

            int requestedStressRelief = definition.StressRelief;
            PlayerNeedReliefResult stressRelief =
                PlayerNeedsRules.ApplyStressRelief(
                    StressLevel,
                    requestedStressRelief);
            int intoxicationGain = PlayerNeedsRules.ScaleRelief(
                DrinkRules.GetIntoxicationGain(definition.DrinkId),
                definition.Servings);
            int servingCount = PlayerNeedsRules.ScaleRelief(
                1,
                definition.Servings);
            int intoxicationAfter = Math.Min(
                IntoxicationStageRules.MaximumLevel,
                IntoxicationLevel + intoxicationGain);
            int drinksAfter = DrinksConsumed <= int.MaxValue - servingCount
                ? DrinksConsumed + servingCount
                : int.MaxValue;
            return new InventoryItemUseResult(
                InventoryItemUseStatus.Success,
                itemId,
                definition.Kind,
                itemCount,
                itemCount - 1,
                HungerLevel,
                HungerLevel,
                StressLevel,
                stressRelief.LevelAfter,
                IntoxicationLevel,
                intoxicationAfter,
                DrinksConsumed,
                drinksAfter,
                requestedStressRelief);
        }

        public static InventoryItemUseResult TryConsumeInventoryItem(
            InventoryItemId itemId)
        {
            InventoryItemUseResult result =
                EvaluateInventoryItemUse(itemId);
            if (!result.Succeeded)
            {
                LogInventoryItemUse(result);
                return result;
            }

            if (!inventory.TryRemove(itemId))
            {
                result = EvaluateInventoryItemUse(itemId);
                LogInventoryItemUse(result);
                return result;
            }

            InventoryConsumableDefinition definition =
                InventoryConsumableCatalog.Get(itemId);
            if (definition.Kind == InventoryConsumableKind.Food)
            {
                if (result.ActualHungerRelief == 0)
                    needsProgression.SetHunger(result.HungerAfter);
                else
                    UpdateNeeds(result.HungerAfter, result.StressAfter);
            }
            else
            {
                CommitAcceptedDrinkingProgress(
                    result.IntoxicationAfter,
                    definition.DrinkId,
                    result.DrinksConsumedAfter,
                    result.RequestedStressRelief,
                    PlayerNeedsRules.ScaleRelief(
                        DrinkRules.GetIntoxicationGain(definition.DrinkId),
                        definition.Servings));
            }

            LogInventoryItemUse(result);
            return result;
        }

        public static bool TryCollectWorldItem(
            string sourceId,
            InventoryItemId itemId,
            int count = 1,
            int initialVodkaMl = VodkaBottleState.FullMl)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
            {
                return false;
            }

            string normalizedSourceId = sourceId.Trim();
            if (collectedWorldItems.Contains(normalizedSourceId) ||
                !inventory.TryAdd(itemId, count, initialVodkaMl))
            {
                return false;
            }

            collectedWorldItems.Add(normalizedSourceId);
            WorldItemsChanged?.Invoke();
            GameLog.Info(
                "inventory",
                "world_item_collected",
                GameLog.Field("source_id", normalizedSourceId),
                GameLog.Field("item_id", itemId.ToString()),
                GameLog.Field("count", count),
                GameLog.Field(
                    "collected_world_item_count",
                    collectedWorldItems.Count));
            return true;
        }

        public static SupermarketPurchaseResult TryPurchaseWorldItem(
            string sourceId,
            InventoryItemId itemId,
            RetailStock stock = RetailStock.Supermarket)
        {
            string normalizedSourceId = string.IsNullOrWhiteSpace(sourceId)
                ? string.Empty
                : sourceId.Trim();
            int itemCountBefore = inventory.GetCount(itemId);
            SupermarketPurchaseResult result =
                SupermarketPurchaseRules.Evaluate(
                    normalizedSourceId,
                    itemId,
                    CashBalance,
                    itemCountBefore, stock);
            if (!result.Succeeded)
            {
                LogWorldItemPurchase(result);
                return result;
            }

            if (!inventory.TryAdd(itemId))
            {
                result = SupermarketPurchaseRules.Evaluate(
                    normalizedSourceId,
                    itemId,
                    CashBalance,
                    inventory.GetCount(itemId), stock);
                LogWorldItemPurchase(result);
                return result;
            }

            CashBalance = result.CashAfter;
            LogWorldItemPurchase(result);
            return result;
        }

        public static bool IsWorldItemCollected(string sourceId)
        {
            return !string.IsNullOrWhiteSpace(sourceId) &&
                   collectedWorldItems.Contains(sourceId.Trim());
        }

        internal static int GetOrCreateWarehouseStorySeed()
        {
            // Pin the authored layout on first accepted arrival, including later retries/reloads.
            if (!WarehouseStorySeed.HasValue) WarehouseStorySeed = CitySeed ^ 0x57415245;
            return WarehouseStorySeed.Value;
        }

        public static void ResetInventoryState()
        {
            int previousStackCount = inventory.Items.Count;
            int previousCollectedCount = collectedWorldItems.Count;
            collectedWorldItems.Clear();
            dumpsterSearches.Clear();
            inventory.ResetWithStarterItems();
            storyPistolState = null;
            PistolBeltWorn = false;
            warehouseFishAssembly.Reset();
            warehouseGate.Reset();
            WarehouseDoorAmbushPlayed = false;
            warehouseFishLamp.Reset();
            WorldItemsChanged?.Invoke();
            ScarfRestingLowered = false;
            InventoryEquipmentChanged?.Invoke();
            GameLog.Info(
                "inventory",
                "inventory_reset",
                GameLog.Field(
                    "previous_stack_count",
                    previousStackCount),
                GameLog.Field(
                    "previous_collected_world_item_count",
                    previousCollectedCount));
        }

        public static void SetCitySeed(int seed)
        {
            if (CitySeed == seed)
            {
                GameLog.SetCitySeed(seed);
                return;
            }

            int previousSeed = CitySeed;
            CitySeed = seed;
            dumpsterSearches.Clear();
            GameLog.SetCitySeed(seed);
            GameLog.Info(
                "session",
                "city_seed_changed",
                GameLog.Field("previous_seed", previousSeed),
                GameLog.Field("new_seed", CitySeed));
        }

        public static void SetCityBlueprint(string blueprintId)
        {
            CityBlueprint blueprint =
                CityBlueprintCatalog.Resolve(blueprintId);
            string resolvedId = blueprint.Id;
            if (string.Equals(
                    CityBlueprintId,
                    resolvedId,
                    StringComparison.Ordinal))
            {
                return;
            }

            string previousBlueprintId = CityBlueprintId;
            CityBlueprintId = resolvedId;
            GameLog.Info(
                "session",
                "city_blueprint_changed",
                GameLog.Field(
                    "previous_blueprint_id",
                    previousBlueprintId),
                GameLog.Field(
                    "new_blueprint_id",
                    CityBlueprintId));
        }

        public static void EnterBar(string barId)
        {
            string nextBarId = barId ?? string.Empty;
            if (string.Equals(
                    ActiveBarId,
                    nextBarId,
                    StringComparison.Ordinal) &&
                ReturnKind == CityReturnKind.None)
            {
                return;
            }

            ActiveBarId = nextBarId;
            ReturnKind = CityReturnKind.None;
            GameLog.Info(
                "session",
                "bar_entered",
                GameLog.Field("bar_id", ActiveBarId));
        }

        public static void PrepareCityReturn()
        {
            CityReturnKind nextKind =
                string.IsNullOrEmpty(ActiveBarId)
                    ? CityReturnKind.None
                    : CityReturnKind.Bar;
            if (ReturnKind == nextKind)
            {
                return;
            }

            ReturnKind = nextKind;
            GameLog.Info(
                "session",
                "city_return_prepared",
                GameLog.Field("bar_id", ActiveBarId),
                GameLog.Field(
                    "return_kind",
                    ReturnKind.ToString()),
                GameLog.Field(
                    "is_returning",
                    IsReturningToCity));
        }

        public static void EnterHome()
        {
            ActiveBarId = string.Empty;
            ReturnKind = CityReturnKind.None;
            GameLog.Info(
                "session",
                "home_entered");
        }

        public static void EnterSupermarket()
        {
            ActiveBarId = string.Empty;
            ReturnKind = CityReturnKind.None;
            GameLog.Info(
                "session",
                "supermarket_entered");
        }

        public static void EnterPawnshop() => EnterCityInterior("pawnshop_entered");
        internal static void EnterCityHall() => EnterCityInterior("city_hall_entered");
        internal static void EnterTheater() => EnterCityInterior("theater_entered");

        private static void EnterCityInterior(string eventName)
        {
            ActiveBarId = string.Empty;
            ReturnKind = CityReturnKind.None;
            GameLog.Info("session", eventName);
        }

        public static void EnterChurch()
        {
            ActiveBarId = string.Empty;
            ReturnKind = CityReturnKind.None;
            GameLog.Info(
                "session",
                "church_entered");
        }

        public static void EnterMothersHouse()
        {
            AlpineVillageArrival = AlpineVillageArrivalKind.Default;
            GameLog.Info(
                "session",
                "mothers_house_entered");
        }

        public static void PrepareHomeReturn()
        {
            if (ReturnKind == CityReturnKind.PlayerHome)
            {
                return;
            }

            ReturnKind = CityReturnKind.PlayerHome;
            GameLog.Info(
                "session",
                "city_return_prepared",
                GameLog.Field(
                    "return_kind",
                    ReturnKind.ToString()),
                GameLog.Field("is_returning", true));
        }

        public static bool RequestDebugCityMapOnArrival()
        {
            if (DebugCityMapOnArrivalRequested)
            {
                return false;
            }

            DebugCityMapOnArrivalRequested = true;
            GameLog.Info(
                "session",
                "debug_city_map_on_arrival_requested");
            return true;
        }

        public static bool CompleteDebugCityMapOnArrival()
        {
            if (!DebugCityMapOnArrivalRequested)
            {
                return false;
            }

            DebugCityMapOnArrivalRequested = false;
            GameLog.Info(
                "session",
                "debug_city_map_on_arrival_completed");
            return true;
        }

        public static void PrepareSupermarketReturn()
        {
            if (ReturnKind == CityReturnKind.Supermarket)
            {
                return;
            }

            ReturnKind = CityReturnKind.Supermarket;
            GameLog.Info(
                "session",
                "city_return_prepared",
                GameLog.Field(
                    "return_kind",
                    ReturnKind.ToString()),
                GameLog.Field("is_returning", true));
        }

        public static void PreparePawnshopReturn() => PrepareDoorReturn(CityReturnKind.Pawnshop);
        internal static void PrepareCityHallReturn() => PrepareDoorReturn(CityReturnKind.CityHall);
        internal static void PrepareTheaterReturn() => PrepareDoorReturn(CityReturnKind.Theater);

        private static void PrepareDoorReturn(CityReturnKind kind)
        {
            if (ReturnKind == kind) return;
            ReturnKind = kind;
            GameLog.Info("session", "city_return_prepared",
                GameLog.Field("return_kind", ReturnKind.ToString()), GameLog.Field("is_returning", true));
        }

        public static void PrepareChurchReturn()
        {
            if (ReturnKind == CityReturnKind.Church)
            {
                return;
            }

            ReturnKind = CityReturnKind.Church;
            GameLog.Info(
                "session",
                "city_return_prepared",
                GameLog.Field(
                    "return_kind",
                    ReturnKind.ToString()),
                GameLog.Field("is_returning", true));
        }

        public static void PrepareStairwellArrival(
            StairwellArrivalKind arrival)
        {
            if (arrival != StairwellArrivalKind.StreetDoor &&
                arrival != StairwellArrivalKind.ApartmentDoor)
            {
                throw new ArgumentOutOfRangeException(nameof(arrival));
            }

            StairwellArrival = arrival;
            GameLog.Info(
                "session",
                "stairwell_arrival_prepared",
                GameLog.Field(
                    "arrival",
                    StairwellArrival.ToString()));
        }

        public static StairwellArrivalKind ConsumeStairwellArrival()
        {
            StairwellArrivalKind arrival = StairwellArrival;
            StairwellArrival = StairwellArrivalKind.StreetDoor;
            GameLog.Info(
                "session",
                "stairwell_arrival_consumed",
                GameLog.Field("arrival", arrival.ToString()));
            return arrival;
        }

        public static void PrepareHomeArrival(
            HomeArrivalKind arrival)
        {
            if (arrival != HomeArrivalKind.Normal &&
                arrival != HomeArrivalKind.OpeningSleep &&
                arrival != HomeArrivalKind.NewGameSleep &&
                arrival != HomeArrivalKind.DebugSleep)
            {
                throw new ArgumentOutOfRangeException(nameof(arrival));
            }

            if (arrival != HomeArrivalKind.Normal)
                Outfit = new HeroOutfit(null, null, null, null, slippers: true);
            HomeArrival = arrival;
            GameLog.Info(
                "session",
                "home_arrival_prepared",
                GameLog.Field(
                    "arrival",
                    HomeArrival.ToString()));
        }

        public static HomeArrivalKind ConsumeHomeArrival()
        {
            HomeArrivalKind arrival = HomeArrival;
            HomeArrival = HomeArrivalKind.Normal;
            GameLog.Info(
                "session",
                "home_arrival_consumed",
                GameLog.Field("arrival", arrival.ToString()));
            return arrival;
        }

        public static void PrepareAlpineVillageArrival(
            AlpineVillageArrivalKind arrival)
        {
            if (arrival != AlpineVillageArrivalKind.Default &&
                arrival != AlpineVillageArrivalKind.MothersHouseDoor)
            {
                throw new ArgumentOutOfRangeException(nameof(arrival));
            }

            AlpineVillageArrival = arrival;
            GameLog.Info(
                "session",
                "alpine_village_arrival_prepared",
                GameLog.Field(
                    "arrival",
                    AlpineVillageArrival.ToString()));
        }

        public static AlpineVillageArrivalKind ConsumeAlpineVillageArrival()
        {
            AlpineVillageArrivalKind arrival = AlpineVillageArrival;
            AlpineVillageArrival = AlpineVillageArrivalKind.Default;
            GameLog.Info(
                "session",
                "alpine_village_arrival_consumed",
                GameLog.Field("arrival", arrival.ToString()));
            return arrival;
        }

        public static bool TryGetReturnBarId(out string barId)
        {
            barId = ActiveBarId;
            return ReturnKind == CityReturnKind.Bar &&
                   !string.IsNullOrEmpty(barId);
        }

        public static bool TryGetCityReturnKind(
            out CityReturnKind returnKind)
        {
            returnKind = ReturnKind;
            return returnKind != CityReturnKind.None;
        }

        public static void CompleteCityReturn()
        {
            if (!IsReturningToCity)
            {
                return;
            }

            CityReturnKind completedKind = ReturnKind;
            ReturnKind = CityReturnKind.None;
            GameLog.Info(
                "session",
                "city_return_completed",
                GameLog.Field("bar_id", ActiveBarId),
                GameLog.Field(
                    "return_kind",
                    completedKind.ToString()));
        }

        public static void UpdateDrinkingProgress(
            int intoxication,
            DrinkId lastDrink,
            int drinksConsumed)
        {
            int nextIntoxication = Mathf.Clamp(intoxication, 0, BlackoutThreshold);
            int nextDrinksConsumed = Mathf.Max(0, drinksConsumed);
            bool resetBalanceDelay =
                nextIntoxication <=
                IntoxicationStageRules.BalanceThreshold &&
                BalanceCheckDelayRemaining > 0f;
            if (AlcoholLoad == nextIntoxication &&
                LastAlcoholicDrink == lastDrink &&
                DrinksConsumed == nextDrinksConsumed &&
                !resetBalanceDelay)
            {
                return;
            }

            int previousIntoxication = IntoxicationLevel;
            DrinkId previousDrink = LastAlcoholicDrink;
            int previousDrinksConsumed = DrinksConsumed;
            bool loadChanged = AlcoholLoad != nextIntoxication;
            AlcoholLoad = nextIntoxication;
            if (AlcoholLoad == 0) alcoholCourse = default;
            if (loadChanged)
            {
                intoxicationRecoveryElapsed = 0f;
            }

            LastAlcoholicDrink = lastDrink;
            DrinksConsumed = nextDrinksConsumed;
            if (IntoxicationLevel <=
                IntoxicationStageRules.BalanceThreshold)
            {
                BalanceCheckDelayRemaining = 0f;
            }

            GameLog.Info(
                "session",
                "drinking_changed",
                GameLog.Field(
                    "previous_intoxication",
                    previousIntoxication),
                GameLog.Field(
                    "intoxication",
                    IntoxicationLevel),
                GameLog.Field(
                    "previous_drink",
                    previousDrink.ToString()),
                GameLog.Field(
                    "last_drink",
                    LastAlcoholicDrink.ToString()),
                GameLog.Field(
                    "previous_drinks_consumed",
                    previousDrinksConsumed),
                GameLog.Field(
                    "drinks_consumed",
                    DrinksConsumed),
                GameLog.Field(
                    "balance_delay_reset",
                    resetBalanceDelay));
        }

        public static void CommitDrinkingProgress(
            int intoxication,
            DrinkId lastDrink,
            int drinksConsumed,
            int requestedStressRelief)
        {
            int normalizedDrinksConsumed = Math.Max(0, drinksConsumed);
            if (normalizedDrinksConsumed <= DrinksConsumed)
            {
                GameLog.Info(
                    "needs",
                    "alcohol_stress_relief_ignored",
                    GameLog.Field("drink", lastDrink.ToString()),
                    GameLog.Field(
                        "current_drinks_consumed",
                        DrinksConsumed),
                    GameLog.Field(
                        "snapshot_drinks_consumed",
                        normalizedDrinksConsumed),
                    GameLog.Field("reason", "stale_or_duplicate"));
                return;
            }

            CommitAcceptedDrinkingProgress(
                intoxication,
                lastDrink,
                normalizedDrinksConsumed,
                requestedStressRelief,
                (int)Math.Min(int.MaxValue,
                    (long)DrinkRules.GetIntoxicationGain(lastDrink) *
                    (normalizedDrinksConsumed - DrinksConsumed)));
        }

        private static void CommitAcceptedDrinkingProgress(
            int intoxication,
            DrinkId lastDrink,
            int drinksConsumed,
            int requestedStressRelief,
            int swallowedAlcoholDose)
        {
            int previousDrinksConsumed = DrinksConsumed;
            int before = AlcoholLoad;
            // Legacy callers supply a projected public reading. At saturation the
            // actual committed dose still counts, including partial bar servings.
            int after = intoxication >= IntoxicationStageRules.MaximumLevel
                ? (int)Math.Min(BlackoutThreshold, Math.Max(intoxication, (long)before + swallowedAlcoholDose))
                : intoxication;
            if (before < BlackoutThreshold && after >= BlackoutThreshold && swallowedAlcoholDose > 0)
                blackoutWake = BlackoutWake.BeforeWake;
            UpdateDrinkingProgress(
                after,
                lastDrink,
                drinksConsumed);
            HeroCorruptionDose = HeroCorruptionRules.AddDose(
                HeroCorruptionDose, swallowedAlcoholDose);
            if (swallowedAlcoholDose > 0)
            {
                alcoholCourse.Swallow();
                // A rushed swallow or a very unsteady hand leaves a mark, without losing a dose.
                float spill = AlcoholMotion.Smooth(60, 98, before) * (.65f + .35f * alcoholCourse.RapidSips);
                JacketSpill = Mathf.Max(JacketSpill, spill);
            }
            if (swallowedAlcoholDose > 0 && hangover.Swallow())
                TryCompleteQuest(QuestId.EaseHangover);
            int normalizedRelief = Math.Max(0, requestedStressRelief);
            PlayerNeedReliefResult relief =
                PlayerNeedsRules.ApplyStressRelief(
                    StressLevel,
                    normalizedRelief);
            if (relief.Changed)
            {
                UpdateNeeds(HungerLevel, relief.LevelAfter);
            }

            GameLog.Info(
                "needs",
                "alcohol_stress_relief_committed",
                GameLog.Field("drink", lastDrink.ToString()),
                GameLog.Field(
                    "drink_count_delta",
                    DrinksConsumed - previousDrinksConsumed),
                GameLog.Field(
                    "requested_stress_relief",
                    normalizedRelief),
                GameLog.Field(
                    "actual_stress_relief",
                    relief.ActualRelief),
                GameLog.Field("stress", StressLevel));
        }

        public static void AdvanceIntoxicationRecovery(
            float unscaledDeltaTime)
        {
            float remainingTime = Mathf.Max(0f, unscaledDeltaTime);
            JacketSpill = Mathf.Max(0, JacketSpill - remainingTime / 90f);
            if (IntoxicationLevel <= 0 || remainingTime <= 0f)
            {
                return;
            }

            int previousIntoxication = IntoxicationLevel;
            alcoholCourse.Advance(remainingTime);
            while (IntoxicationLevel > 0)
            {
                float secondsPerPoint =
                    IntoxicationStageRules.GetRecoverySecondsPerPoint(
                        IntoxicationLevel);
                float timeUntilNextPoint = Mathf.Max(
                    0f,
                    secondsPerPoint - intoxicationRecoveryElapsed);
                if (remainingTime < timeUntilNextPoint)
                {
                    intoxicationRecoveryElapsed += remainingTime;
                    break;
                }

                remainingTime -= timeUntilNextPoint;
                intoxicationRecoveryElapsed = 0f;
                AlcoholLoad--;
                if (remainingTime <= 0f)
                {
                    break;
                }
            }

            if (IntoxicationLevel == 0)
            {
                alcoholCourse = default;
                intoxicationRecoveryElapsed = 0f;
            }

            if (IntoxicationLevel <=
                IntoxicationStageRules.BalanceThreshold)
            {
                BalanceCheckDelayRemaining = 0f;
            }

            if (IntoxicationLevel != previousIntoxication)
            {
                GameLog.Debug(
                    "intoxication",
                    "recovered",
                    GameLog.Field(
                        "previous_level",
                        previousIntoxication),
                    GameLog.Field("level", IntoxicationLevel),
                    GameLog.Field(
                        "recovered_points",
                        previousIntoxication - IntoxicationLevel));
            }
        }

        /// <summary>
        /// Takes intoxication points off at once - the body throwing
        /// the drink back up rather than metabolising it. Unlike a
        /// drink this does not restart the recovery timer: the point
        /// that was half earned before the bout stays half earned, so
        /// relief only ever brings sobriety closer. Returns the points
        /// actually removed, which is fewer than asked near zero.
        /// </summary>
        public static int RelieveIntoxication(int points, string reason)
        {
            int requestedPoints = Math.Max(0, points);
            if (requestedPoints == 0 || IntoxicationLevel <= 0)
            {
                return 0;
            }

            int previousIntoxication = AlcoholLoad;
            AlcoholLoad = Math.Max(
                0,
                AlcoholLoad - requestedPoints);
            if (IntoxicationLevel == 0)
            {
                alcoholCourse = default;
                intoxicationRecoveryElapsed = 0f;
            }

            if (IntoxicationLevel <=
                IntoxicationStageRules.BalanceThreshold)
            {
                BalanceCheckDelayRemaining = 0f;
            }

            GameLog.Info(
                "intoxication",
                "relieved",
                GameLog.Field(
                    "previous_level",
                    previousIntoxication),
                GameLog.Field("level", IntoxicationLevel),
                GameLog.Field("points", requestedPoints),
                GameLog.Field("reason", reason ?? string.Empty));
            if (AlcoholLoad == 0) alcoholCourse = default;
            return previousIntoxication - AlcoholLoad;
        }

        /// <summary>
        /// Marks or clears the sick on the hero's face. Logs only a
        /// change, because every wash and every wake-up calls it
        /// whether or not there was anything to clean.
        /// </summary>
        public static void SetHeroMouthSoiled(bool soiled, string reason)
        {
            if (HeroMouthSoiled == soiled)
            {
                return;
            }

            HeroMouthSoiled = soiled;
            GameLog.Info(
                "session",
                soiled ? "mouth_soiled" : "mouth_cleaned",
                GameLog.Field("reason", reason ?? string.Empty));
        }

        public static DrinkPurchaseResult TryPurchaseDrink(
            DrinkId drinkId)
        {
            DrinkPurchaseResult result = TryOrderDrink(
                drinkId,
                out DrinkOrderToken order);
            if (result.Succeeded && !TryConsumeOrderedDrink(order))
            {
                throw new InvalidOperationException(
                    "A newly paid drink could not be consumed.");
            }

            return result;
        }

        /// <summary>
        /// Validates and pays for a drink without applying any drinking
        /// effects. Physical service owns the returned token until a real sip
        /// reaches its deterministic completion point. The result's *After
        /// fields remain the validated projection of eventual consumption;
        /// current session state changes only by the paid cash amount.
        /// </summary>
        public static DrinkPurchaseResult TryOrderDrink(
            DrinkId drinkId,
            out DrinkOrderToken order)
        {
            DrinkPurchaseResult result =
                DrinkPurchaseRules.Evaluate(
                    drinkId,
                    CashBalance,
                    OrderingAlcoholLoad,
                    LastAlcoholicDrink,
                    DrinksConsumed);
            order = null;
            if (result.Succeeded)
            {
                CashBalance = result.CashAfter;
                order = new DrinkOrderToken(
                    sessionGeneration,
                    ++nextDrinkOrderSequence,
                    drinkId);
            }

            LogDrinkPurchase(result);
            return result;
        }

        /// <summary>
        /// Applies the remaining paid drink to the current recovered state once.
        /// This deliberately recomputes the delta rather than replaying the
        /// order-time snapshot because intoxication may recover while a full
        /// glass waits on the counter.
        /// </summary>
        public static bool TryConsumeOrderedDrink(DrinkOrderToken order)
        {
            return TryCommitOrderedDrinkPortions(order, order?.PortionCount ?? 0, consumeRemaining: true);
        }

        /// <summary>Commits only the next visible sip of this session's paid drink.</summary>
        public static bool TryConsumeOrderedDrinkPortion(DrinkOrderToken order, int portionIndex)
        {
            return TryCommitOrderedDrinkPortions(order, portionIndex, consumeRemaining: false);
        }

        private static bool TryCommitOrderedDrinkPortions(DrinkOrderToken order, int portionIndex,
            bool consumeRemaining)
        {
            if (order == null || order.IsConsumed || (BlackoutPending && DrinkRules.IsAlcoholic(order.DrinkId)) ||
                order.SessionGeneration != sessionGeneration ||
                DrinksConsumed == int.MaxValue || portionIndex <= order.CompletedPortionCount ||
                portionIndex > order.PortionCount)
            {
                return false;
            }

            int completed = order.CompletedPortionCount;
            int fullRelief = DrinkRules.GetStressRelief(order.DrinkId);
            // Cumulative integer shares retain the complete authored dose,
            // including the final remainder, without duplicating earlier sips.
            int dose = order.AlcoholDoseThrough(portionIndex);
            int relief = (int)((long)fullRelief * portionIndex / order.PortionCount -
                (long)fullRelief * completed / order.PortionCount);
            int intoxication = IntoxicationLevel;
            DrinkId lastDrink = LastAlcoholicDrink;
            if (DrinkRules.IsAlcoholic(order.DrinkId))
            {
                intoxication = Math.Min(
                    IntoxicationStageRules.MaximumLevel,
                    intoxication + dose);
                lastDrink = order.DrinkId;
            }

            bool accepted = consumeRemaining
                ? order.TryMarkConsumed(sessionGeneration)
                : order.TryMarkPortionConsumed(sessionGeneration, portionIndex);
            if (!accepted)
            {
                return false;
            }

            CommitAcceptedDrinkingProgress(
                intoxication,
                lastDrink,
                DrinksConsumed + (order.IsConsumed ? 1 : 0),
                relief,
                dose);
            if (order.IsConsumed)
                GameLog.Info(
                    "session",
                    "paid_drink_consumed",
                    GameLog.Field("order_sequence", order.Sequence),
                    GameLog.Field("drink", order.DrinkId.ToString()));
            return true;
        }

        public static void SetBalanceCheckDelay(float seconds)
        {
            float nextValue = Mathf.Max(0f, seconds);
            if (BalanceCheckDelayRemaining == nextValue)
            {
                return;
            }

            float previousValue = BalanceCheckDelayRemaining;
            BalanceCheckDelayRemaining = nextValue;
            GameLog.Debug(
                "balance",
                "delay_changed",
                GameLog.Field("previous_seconds", previousValue),
                GameLog.Field(
                    "remaining_seconds",
                    BalanceCheckDelayRemaining));
        }

        public static void AdvanceBalanceCheckDelay(
            float unscaledDeltaTime)
        {
            BalanceCheckDelayRemaining = Mathf.Max(
                0f,
                BalanceCheckDelayRemaining -
                Mathf.Max(0f, unscaledDeltaTime));
        }

        public static int ConsumeBalanceCheckSequence()
        {
            int sequence = BalanceCheckSequence;
            BalanceCheckSequence++;
            GameLog.Debug(
                "balance",
                "sequence_consumed",
                GameLog.Field("sequence", sequence),
                GameLog.Field(
                    "next_sequence",
                    BalanceCheckSequence));
            return sequence;
        }

        public static void ResetDrinkingState()
        {
            EndBlackout();
            if (IntoxicationLevel == 0 &&
                LastAlcoholicDrink == DrinkId.None &&
                DrinksConsumed == 0 &&
                BalanceCheckDelayRemaining <= 0f &&
                BalanceCheckSequence == 0 && FallPressure <= 0)
            {
                return;
            }

            int previousIntoxication = IntoxicationLevel;
            int previousDrinksConsumed = DrinksConsumed;
            AlcoholLoad = 0;
            alcoholCourse = default;
            intoxicationRecoveryElapsed = 0f;
            LastAlcoholicDrink = DrinkId.None;
            DrinksConsumed = 0;
            BalanceCheckDelayRemaining = 0f;
            BalanceCheckSequence = 0;
            FallPressure = 0;
            GameLog.Info(
                "session",
                "drinking_reset",
                GameLog.Field(
                    "previous_intoxication",
                    previousIntoxication),
                GameLog.Field(
                    "previous_drinks_consumed",
                    previousDrinksConsumed));
        }

        public static void ResetEconomyState()
        {
            if (CashBalance == DefaultCash)
            {
                return;
            }

            int previousCash = CashBalance;
            CashBalance = DefaultCash;
            GameLog.Info(
                "session",
                "economy_reset",
                GameLog.Field("previous_cash", previousCash),
                GameLog.Field("cash_balance", CashBalance));
        }

        private static InventoryItemUseResult CreateInventoryItemUseResult(
            InventoryItemUseStatus status,
            InventoryItemId itemId,
            InventoryConsumableKind kind,
            int itemCountBefore,
            int itemCountAfter)
        {
            return new InventoryItemUseResult(
                status,
                itemId,
                kind,
                itemCountBefore,
                itemCountAfter,
                HungerLevel,
                HungerLevel,
                StressLevel,
                StressLevel,
                IntoxicationLevel,
                IntoxicationLevel,
                DrinksConsumed,
                DrinksConsumed,
                0);
        }

        private static void LogInventoryItemUse(
            InventoryItemUseResult result)
        {
            GameLog.Info(
                "inventory",
                "item_use_resolved",
                GameLog.Field("accepted", result.Succeeded),
                GameLog.Field("status", result.Status.ToString()),
                GameLog.Field("item_id", result.ItemId.ToString()),
                GameLog.Field("kind", result.Kind.ToString()),
                GameLog.Field(
                    "item_count_before",
                    result.ItemCountBefore),
                GameLog.Field(
                    "item_count_after",
                    result.ItemCountAfter),
                GameLog.Field(
                    "hunger_relief",
                    result.ActualHungerRelief),
                GameLog.Field(
                    "stress_relief",
                    result.ActualStressRelief),
                GameLog.Field(
                    "intoxication_gain",
                    result.ActualIntoxicationGain));
        }

        private static void LogDrinkPurchase(
            DrinkPurchaseResult result)
        {
            GameLog.Info(
                "session",
                "drink_purchase_resolved",
                GameLog.Field("accepted", result.Succeeded),
                GameLog.Field("status", result.Status.ToString()),
                GameLog.Field(
                    "drink",
                    result.RequestedDrink.ToString()),
                GameLog.Field("price", result.Offer.Price),
                GameLog.Field("cash_before", result.CashBefore),
                GameLog.Field("cash_after", result.CashAfter),
                GameLog.Field(
                    "intoxication_before",
                    result.IntoxicationBefore),
                GameLog.Field(
                    "intoxication_after",
                    result.IntoxicationAfter),
                GameLog.Field(
                    "actual_intoxication_delta",
                    result.ActualIntoxicationDelta),
                GameLog.Field(
                    "drinks_before",
                    result.DrinksConsumedBefore),
                GameLog.Field(
                    "drinks_after",
                    result.DrinksConsumedAfter));
        }

        private static void LogWorldItemPurchase(
            SupermarketPurchaseResult result)
        {
            GameLog.Info(
                "session",
                "world_item_purchase_resolved",
                GameLog.Field("accepted", result.Succeeded),
                GameLog.Field("status", result.Status.ToString()),
                GameLog.Field("source_id", result.SourceId),
                GameLog.Field(
                    "item_id",
                    result.RequestedItemId.ToString()),
                GameLog.Field("price", result.Offer.Price),
                GameLog.Field("cash_before", result.CashBefore),
                GameLog.Field("cash_after", result.CashAfter),
                GameLog.Field(
                    "item_count_before",
                    result.ItemCountBefore),
                GameLog.Field(
                    "item_count_after",
                    result.ItemCountAfter));
        }

    }
}
