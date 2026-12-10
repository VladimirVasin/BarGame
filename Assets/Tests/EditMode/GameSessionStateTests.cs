using NUnit.Framework;

namespace BarPromenade.Tests.EditMode
{
    public sealed class GameSessionStateTests
    {
        [SetUp]
        public void SetUp()
        {
            ResetPublicState();
        }

        [TearDown]
        public void TearDown()
        {
            ResetPublicState();
        }

        [Test]
        public void EnterAndReturnLifecycle_PreservesSeedAndSelectedBar()
        {
            const int seed = -481516;
            const string barId = "bar-contract-test";

            GameSessionState.SetCitySeed(seed);
            GameSessionState.EnterBar(barId, BarActivityKind.BeerPong);

            Assert.That(GameSessionState.CitySeed, Is.EqualTo(seed));
            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo(barId));
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.BeerPong));
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(
                GameSessionState.TryGetReturnBarId(out _),
                Is.False,
                "Entering a bar must not look like a pending return to the city.");

            GameSessionState.PrepareCityReturn();

            Assert.That(GameSessionState.IsReturningToCity, Is.True);
            Assert.That(GameSessionState.TryGetReturnBarId(out string returnedBarId), Is.True);
            Assert.That(returnedBarId, Is.EqualTo(barId));
            Assert.That(GameSessionState.CitySeed, Is.EqualTo(seed));

            GameSessionState.CompleteCityReturn();

            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(GameSessionState.TryGetReturnBarId(out _), Is.False);
            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo(barId));
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.BeerPong));
            Assert.That(GameSessionState.CitySeed, Is.EqualTo(seed));
        }

        [Test]
        public void EnteringAnotherBar_CancelsAnEarlierPendingReturn()
        {
            GameSessionState.EnterBar(
                "bar-first",
                BarActivityKind.BeerPong);
            GameSessionState.PrepareCityReturn();
            Assert.That(GameSessionState.IsReturningToCity, Is.True);

            GameSessionState.EnterBar("bar-second");

            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo("bar-second"));
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.Cocktail),
                "The legacy overload must safely preserve cocktail behavior.");
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(GameSessionState.TryGetReturnBarId(out _), Is.False);
        }

        [Test]
        public void HomeReturn_PreservesRunStateAndUsesHomeDestination()
        {
            GameSessionState.EnterBar(
                "bar-before-home",
                BarActivityKind.BeerPong);
            GameSessionState.UpdateDrinkingProgress(
                37,
                DrinkId.RedWine,
                2);

            GameSessionState.EnterHome();

            Assert.That(GameSessionState.ActiveBarId, Is.Empty);
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.None));
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(37));

            GameSessionState.PrepareHomeReturn();

            Assert.That(GameSessionState.IsReturningToCity, Is.True);
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.PlayerHome));
            Assert.That(
                GameSessionState.TryGetReturnBarId(out _),
                Is.False);
            Assert.That(
                GameSessionState.TryGetCityReturnKind(
                    out CityReturnKind returnKind),
                Is.True);
            Assert.That(
                returnKind,
                Is.EqualTo(CityReturnKind.PlayerHome));

            GameSessionState.CompleteCityReturn();

            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(37));
        }

        [Test]
        public void StairwellArrival_IsConsumedAndResetsToStreetDoor()
        {
            GameSessionState.PrepareStairwellArrival(
                StairwellArrivalKind.ApartmentDoor);

            Assert.That(
                GameSessionState.StairwellArrival,
                Is.EqualTo(StairwellArrivalKind.ApartmentDoor));
            Assert.That(
                GameSessionState.ConsumeStairwellArrival(),
                Is.EqualTo(StairwellArrivalKind.ApartmentDoor));
            Assert.That(
                GameSessionState.StairwellArrival,
                Is.EqualTo(StairwellArrivalKind.StreetDoor));
            Assert.That(
                GameSessionState.ConsumeStairwellArrival(),
                Is.EqualTo(StairwellArrivalKind.StreetDoor));
        }

        [Test]
        public void StairwellArrival_RejectsUnknownValue()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => GameSessionState.PrepareStairwellArrival(
                    (StairwellArrivalKind)99));
        }

        [TestCase(HomeArrivalKind.OpeningSleep)]
        [TestCase(HomeArrivalKind.NewGameSleep)]
        public void HomeArrival_IsConsumedAndResetsToNormal(HomeArrivalKind arrival)
        {
            Assert.That(
                GameSessionState.HomeArrival,
                Is.EqualTo(HomeArrivalKind.Normal));
            Assert.That(
                GameSessionState.ConsumeHomeArrival(),
                Is.EqualTo(HomeArrivalKind.Normal));

            GameSessionState.PrepareHomeArrival(
                arrival);

            Assert.That(
                GameSessionState.HomeArrival,
                Is.EqualTo(arrival));
            Assert.That(
                GameSessionState.ConsumeHomeArrival(),
                Is.EqualTo(arrival));
            Assert.That(
                GameSessionState.HomeArrival,
                Is.EqualTo(HomeArrivalKind.Normal));
            Assert.That(
                GameSessionState.ConsumeHomeArrival(),
                Is.EqualTo(HomeArrivalKind.Normal));
        }

        [Test]
        public void HomeArrival_RejectsUnknownValue()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => GameSessionState.PrepareHomeArrival(
                    (HomeArrivalKind)99));
        }

        [Test]
        public void AlpineVillageArrival_IsConsumedAndResetsToDefault()
        {
            GameSessionState.PrepareAlpineVillageArrival(
                AlpineVillageArrivalKind.MothersHouseDoor);

            Assert.That(
                GameSessionState.AlpineVillageArrival,
                Is.EqualTo(AlpineVillageArrivalKind.MothersHouseDoor));
            Assert.That(
                GameSessionState.ConsumeAlpineVillageArrival(),
                Is.EqualTo(AlpineVillageArrivalKind.MothersHouseDoor));
            Assert.That(
                GameSessionState.AlpineVillageArrival,
                Is.EqualTo(AlpineVillageArrivalKind.Default));
            Assert.That(
                GameSessionState.ConsumeAlpineVillageArrival(),
                Is.EqualTo(AlpineVillageArrivalKind.Default));
        }

        [Test]
        public void AlpineVillageArrival_RejectsUnknownValue()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => GameSessionState.PrepareAlpineVillageArrival(
                    (AlpineVillageArrivalKind)99));
        }

        [Test]
        public void BeginNewGame_RestoresEverySessionContract()
        {
            GameSessionState.SetRidingTheCableway(true);
            System.IDisposable previousRide = GameSessionState.AcquireCablewayRide();
            GameSessionState.SetCitySeed(-7001);
            GameSessionState.SetCityBlueprint(
                CityBlueprintCatalog.LegacyBlueprintId);
            GameSessionState.EnterBar(
                "bar-active",
                BarActivityKind.BeerPong);
            GameSessionState.PrepareCityReturn();
            GameSessionState.PrepareStairwellArrival(
                StairwellArrivalKind.ApartmentDoor);
            GameSessionState.PrepareHomeArrival(
                HomeArrivalKind.OpeningSleep);
            GameSessionState.PrepareAlpineVillageArrival(
                AlpineVillageArrivalKind.MothersHouseDoor);
            GameSessionState.UpdateDrinkingProgress(
                67,
                DrinkId.CognacVsop,
                4);
            GameSessionState.UpdateFatigue(64);
            Assert.That(
                GameSessionState.TryPurchaseDrink(
                    DrinkId.Water).Succeeded,
                Is.True);
            GameSessionState.SetBalanceCheckDelay(14f);
            GameSessionState.ConsumeBalanceCheckSequence();
            Assert.That(
                GameSessionState.TryCollectWorldItem(
                    "home.refrigerator.test",
                    InventoryItemId.ChickenEgg),
                Is.True);

            GameSessionState.BeginNewGame();

            Assert.That(GameSessionState.IsRidingTheCableway, Is.False);
            Assert.That(GameSessionState.IsRidingAVehicle, Is.False);
            // A late scene teardown must not clear the next session's ride.
            System.IDisposable currentRide = GameSessionState.AcquireCablewayRide();
            previousRide.Dispose();
            previousRide.Dispose();
            Assert.That(GameSessionState.IsRidingTheCableway, Is.True);
            currentRide.Dispose();
            Assert.That(GameSessionState.IsRidingTheCableway, Is.False);

            Assert.That(
                GameSessionState.CitySeed,
                Is.EqualTo(GameSessionState.DefaultCitySeed));
            Assert.That(
                GameSessionState.CityBlueprintId,
                Is.EqualTo(
                    GameSessionState.DefaultCityBlueprintId));
            Assert.That(GameSessionState.ActiveBarId, Is.Empty);
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.None));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));
            Assert.That(
                GameSessionState.IsReturningToCity,
                Is.False);
            Assert.That(
                GameSessionState.StairwellArrival,
                Is.EqualTo(StairwellArrivalKind.StreetDoor));
            Assert.That(
                GameSessionState.HomeArrival,
                Is.EqualTo(HomeArrivalKind.Normal));
            Assert.That(
                GameSessionState.AlpineVillageArrival,
                Is.EqualTo(AlpineVillageArrivalKind.Default));
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.Zero);
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.None));
            Assert.That(
                GameSessionState.DrinksConsumed,
                Is.Zero);
            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(GameSessionState.DefaultFatigue));
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(GameSessionState.DefaultCash));
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.Zero);
            Assert.That(
                GameSessionState.BalanceCheckSequence,
                Is.Zero);
            Assert.That(
                GameSessionState.InventoryItems,
                Has.Count.EqualTo(2));
            Assert.That(
                GameSessionState.InventoryItems[0].ItemId,
                Is.EqualTo(InventoryItemId.ApartmentKeys));
            Assert.That(
                GameSessionState.InventoryItems[1].ItemId,
                Is.EqualTo(InventoryItemId.Lighter));
            Assert.That(
                GameSessionState.CollectedWorldItemCount,
                Is.Zero);
            Assert.That(
                GameSessionState.IsWorldItemCollected(
                    "home.refrigerator.test"),
                Is.False);
        }

        [TestCase(InventoryItemId.ChickenEgg, "home.refrigerator.shelf-middle-left")]
        [TestCase(InventoryItemId.Scarf, MothersHouseScarfPickupPlan.SourceId)]
        public void CollectWorldItem_IsAtomicAndRejectsDuplicateSource(
            InventoryItemId itemId,
            string sourceId)
        {
            Assert.That(
                GameSessionState.TryCollectWorldItem(
                    sourceId,
                    itemId),
                Is.True);
            Assert.That(
                GameSessionState.TryCollectWorldItem(
                    sourceId,
                    InventoryItemId.OpenStewCan),
                Is.False);

            Assert.That(
                GameSessionState.IsWorldItemCollected(sourceId),
                Is.True);
            Assert.That(
                GameSessionState.InventoryItems,
                Has.Count.EqualTo(3));
            Assert.That(
                GameSessionState.InventoryItems[2].ItemId,
                Is.EqualTo(itemId));
            Assert.That(GameSessionState.CollectedWorldItemCount, Is.EqualTo(1));
        }

        [Test]
        public void Equipment_ReportsChangesAndClearsWithInventoryAndSession()
        {
            int changes = 0;
            System.Action changed = () => changes++;
            GameSessionState.InventoryEquipmentChanged += changed;
            try
            {
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(
                    InventoryItemId.Scarf, true), Is.False);
                GameSessionState.TryCollectWorldItem(
                    MothersHouseScarfPickupPlan.SourceId, InventoryItemId.Scarf);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(
                    InventoryItemId.Scarf, true), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(
                    InventoryItemId.Scarf, true), Is.True);
                Assert.That(changes, Is.EqualTo(1));
                Assert.That(GameSessionState.GetInventoryItemCount(
                    InventoryItemId.Scarf), Is.EqualTo(1));

                GameSessionState.TryRemoveInventoryItem(InventoryItemId.Scarf);
                Assert.That(GameSessionState.IsInventoryItemEquipped(
                    InventoryItemId.Scarf), Is.False);
                Assert.That(changes, Is.EqualTo(2));
                Assert.That(GameSessionState.IsWorldItemCollected(
                    MothersHouseScarfPickupPlan.SourceId), Is.True);

                GameSessionState.TryAddInventoryItem(InventoryItemId.Scarf);
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.Scarf, true);
                GameSessionState.ResetInventoryState();
                Assert.That(GameSessionState.IsInventoryItemEquipped(
                    InventoryItemId.Scarf), Is.False);
                Assert.That(GameSessionState.IsWorldItemCollected(
                    MothersHouseScarfPickupPlan.SourceId), Is.False);

                GameSessionState.TryCollectWorldItem(
                    MothersHouseScarfPickupPlan.SourceId, InventoryItemId.Scarf);
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.Scarf, true);
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.IsInventoryItemEquipped(
                    InventoryItemId.Scarf), Is.False);
                Assert.That(GameSessionState.GetInventoryItemCount(
                    InventoryItemId.Scarf), Is.Zero);
                Assert.That(GameSessionState.IsWorldItemCollected(
                    MothersHouseScarfPickupPlan.SourceId), Is.False);
                Assert.That(changes, Is.EqualTo(6));
            }
            finally
            {
                GameSessionState.InventoryEquipmentChanged -= changed;
            }
        }

        [Test]
        public void InventoryQueries_ReportCountsAndRejectNonPositiveNeeds()
        {
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.OpenStewCan),
                Is.Zero);
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.OpenStewCan),
                Is.False);

            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.OpenStewCan,
                    2),
                Is.True);

            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.OpenStewCan),
                Is.EqualTo(2));
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.OpenStewCan),
                Is.True);
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.OpenStewCan,
                    2),
                Is.True);
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.OpenStewCan,
                    3),
                Is.False);
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.OpenStewCan,
                    0),
                Is.False);
        }

        [TestCase(null)]
        [TestCase("")]
        public void MissingBarId_CannotCreateReturnDestination(string barId)
        {
            GameSessionState.EnterBar(barId);
            GameSessionState.PrepareCityReturn();

            Assert.That(GameSessionState.ActiveBarId, Is.Empty);
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.None));
            Assert.That(GameSessionState.IsReturningToCity, Is.False);
            Assert.That(GameSessionState.TryGetReturnBarId(out string returnedBarId), Is.False);
            Assert.That(returnedBarId, Is.Empty);
        }

        [TestCase(BarActivityKind.None)]
        [TestCase((BarActivityKind)999)]
        public void EnterBar_UnsupportedActivityFallsBackToCocktail(
            BarActivityKind activity)
        {
            GameSessionState.EnterBar("bar-fallback", activity);

            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo("bar-fallback"));
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.Cocktail));
        }

        [TestCase(-25, 0, -4, 0)]
        [TestCase(48, 48, 7, 7)]
        [TestCase(140, 100, 12, 12)]
        public void UpdateDrinkingProgress_ClampsPublicValues(
            int intoxication,
            int expectedIntoxication,
            int drinksConsumed,
            int expectedDrinksConsumed)
        {
            const DrinkId drink = DrinkId.RedWine;

            GameSessionState.UpdateDrinkingProgress(
                intoxication,
                drink,
                drinksConsumed);

            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(expectedIntoxication));
            Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(drink));
            Assert.That(
                GameSessionState.DrinksConsumed,
                Is.EqualTo(expectedDrinksConsumed));
        }

        [Test]
        public void NewGame_StartsHungerStressAndFatigueAtZero()
        {
            GameSessionState.UpdateNeeds(73, 81);
            GameSessionState.UpdateFatigue(59);

            GameSessionState.BeginNewGame();

            Assert.That(GameSessionState.DefaultHunger, Is.Zero);
            Assert.That(GameSessionState.DefaultStress, Is.Zero);
            Assert.That(GameSessionState.DefaultFatigue, Is.Zero);
            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.StressLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);
        }

        [Test]
        public void NewGameAtTheVillageMorning_OpensAt0740WithoutAgeingNeeds()
        {
            GameSessionState.BeginNewGame();

            Assert.That(
                GameSessionState.TryStartGameTimeAt(
                    StartMenuRoot.VillageMorningMinuteOfDay),
                Is.True);

            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.GameHour, Is.EqualTo(7));
            Assert.That(GameSessionState.GameMinute, Is.EqualTo(40));
            // Reaching the hour by waking and then advancing a hundred
            // minutes would have aged hunger and fatigue with it, and a new
            // game has not been awake for those minutes.
            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.StressLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);
        }

        [TestCase(-5, 0, 130, 100)]
        [TestCase(44, 44, 67, 67)]
        public void UpdateNeeds_ClampsPublicValues(
            int hunger,
            int expectedHunger,
            int stress,
            int expectedStress)
        {
            GameSessionState.UpdateNeeds(hunger, stress);

            Assert.That(
                GameSessionState.HungerLevel,
                Is.EqualTo(expectedHunger));
            Assert.That(
                GameSessionState.StressLevel,
                Is.EqualTo(expectedStress));
        }

        [TestCase(-5, 0)]
        [TestCase(44, 44)]
        [TestCase(130, 100)]
        public void UpdateFatigue_ClampsPublicValue(
            int fatigue,
            int expectedFatigue)
        {
            GameSessionState.UpdateFatigue(fatigue);

            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(expectedFatigue));
        }

        [Test]
        public void ResetFatigueAfterSleep_ClearsLevelAndFractionalProgress()
        {
            GameSessionState.UpdateFatigue(73);
            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(5.5f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(73));

            GameSessionState.ResetFatigueAfterSleep();

            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(GameSessionState.DefaultFatigue));

            GameSessionState.AdvanceGameTime((float)(5.5f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);

            GameSessionState.AdvanceGameTime((float)(5.5f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(1));
        }

        [Test]
        public void AdvanceGameTime_ProgressesNeedsOnlyAfterWake()
        {
            GameSessionState.AdvanceGameTime(720f);

            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);

            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(360f / GameTimeState.GameMinutesPerRealSecond));

            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(25));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(33));
        }

        [Test]
        public void BeginNewGame_ClearsFractionalNeedsProgress()
        {
            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(7.3f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);

            GameSessionState.BeginNewGame();
            GameSessionState.AdvanceGameTime(720f);
            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);

            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(7.3f / GameTimeState.GameMinutesPerRealSecond));

            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.FatigueLevel, Is.Zero);

            GameSessionState.AdvanceGameTime((float)(7.2f / GameTimeState.GameMinutesPerRealSecond));

            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(1));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(1));
        }

        [TestCase(60, 25)]
        [TestCase(0, 0)]
        public void FoodUse_ClearsFractionalHungerProgress(int startingHunger, int hungerAfterMeal)
        {
            // Ordinary shop food keeps this arithmetic independent of
            // the unique refrigerator tin reserved for the cat.
            GameSessionState.UpdateNeeds(startingHunger, 0);
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.ClosedStewCan),
                Is.True);
            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(7.3f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(startingHunger));

            InventoryItemUseResult result =
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.ClosedStewCan);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(hungerAfterMeal));

            GameSessionState.AdvanceGameTime((float)(7.3f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(hungerAfterMeal));

            GameSessionState.AdvanceGameTime((float)(7.2f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(hungerAfterMeal + 1));
        }

        /// <summary>
        /// The finite refrigerator source must still feed the cat when
        /// its quest opens, even if the hero found it the previous day.
        /// </summary>
        [Test]
        public void StewReservation_PreservesUniqueSourceUntilCatQuestCompletes()
        {
            string sourceId = HomeRefrigeratorInventoryAdapter.GetSourceId(
                "shelf-middle-right");
            Assert.That(
                GameSessionState.IsQuestActive(QuestId.FeedTheCat),
                Is.False,
                "The first day still opens no feeding quest.");
            Assert.That(
                GameSessionState.TryStartGameTimeAt(7 * 60 + 40),
                Is.True);
            Assert.That(
                GameSessionState.TryCollectWorldItem(
                    sourceId, InventoryItemId.OpenStewCan), Is.True);
            GameSessionState.AdvanceGameTime(900f);
            Assert.That(GameSessionState.GameDayIndex, Is.Zero);
            GameSessionState.UpdateNeeds(60, GameSessionState.StressLevel);
            Assert.That(GameSessionState.TryConsumeInventoryItem(
                InventoryItemId.OpenStewCan).Status,
                Is.EqualTo(InventoryItemUseStatus.ReservedForQuest));
            Assert.That(GameSessionState.GetInventoryItemCount(
                InventoryItemId.OpenStewCan), Is.EqualTo(1));

            GameSessionState.EnterHome();
            double minutesUntilNextDay = 24 * 60 - GameSessionState.GameTimeOfDayMinutes + 1;
            GameSessionState.AdvanceGameTime((float)(minutesUntilNextDay / GameTimeState.GameMinutesPerRealSecond));
            GameSessionState.PrepareHomeReturn();
            Assert.That(GameSessionState.GameDayIndex, Is.EqualTo(1));
            Assert.That(GameSessionState.IsQuestActive(QuestId.FeedTheCat),
                Is.True, "The scheduled second day still opens the quest.");
            Assert.That(GameSessionState.IsWorldItemCollected(sourceId), Is.True);
            Assert.That(GameSessionState.TryCollectWorldItem(
                sourceId, InventoryItemId.OpenStewCan), Is.False,
                "Visiting another scene cannot replenish the unique source.");
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.OpenStewCan),
                Is.True);
            GameSessionState.UpdateNeeds(60, 0);

            Assert.That(
                GameSessionState.IsInventoryItemReservedForQuest(
                    InventoryItemId.OpenStewCan),
                Is.True);
            InventoryItemUseResult blocked =
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.OpenStewCan);
            Assert.That(blocked.Succeeded, Is.False);
            Assert.That(
                blocked.Status,
                Is.EqualTo(InventoryItemUseStatus.ReservedForQuest));
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.OpenStewCan),
                Is.EqualTo(2),
                "A refused use costs nothing.");

            // Feeding the cat ends the claim.
            Assert.That(
                GameSessionState.TryCompleteQuest(QuestId.FeedTheCat),
                Is.True);
            Assert.That(
                GameSessionState.IsInventoryItemReservedForQuest(
                    InventoryItemId.OpenStewCan),
                Is.False);
            Assert.That(
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.OpenStewCan).Succeeded,
                Is.True);

            // And nothing can hand the claim back afterwards.
            Assert.That(
                GameSessionState.TryActivateQuest(QuestId.FeedTheCat),
                Is.False);
            Assert.That(
                GameSessionState.GetQuestStatus(QuestId.FeedTheCat),
                Is.EqualTo(QuestStatus.Completed));
            Assert.That(
                GameSessionState.IsInventoryItemReservedForQuest(
                    InventoryItemId.OpenStewCan),
                Is.False);
        }

        [Test]
        public void FoodUse_ClampsPartialReliefAndConsumesAtZero()
        {
            GameSessionState.UpdateNeeds(60, 40);
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.ClosedStewCan,
                    3),
                Is.True);

            InventoryItemUseResult first =
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.ClosedStewCan);
            InventoryItemUseResult second =
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.ClosedStewCan);
            InventoryItemUseResult third =
                GameSessionState.TryConsumeInventoryItem(
                    InventoryItemId.ClosedStewCan);

            Assert.That(first.Succeeded, Is.True);
            Assert.That(first.ActualHungerRelief, Is.EqualTo(35));
            Assert.That(second.Succeeded, Is.True);
            Assert.That(second.ActualHungerRelief, Is.EqualTo(25));
            Assert.That(third.Succeeded, Is.True);
            Assert.That(third.ActualHungerRelief, Is.Zero);
            Assert.That(GameSessionState.HungerLevel, Is.Zero);
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(40));
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.ClosedStewCan),
                Is.Zero);
            Assert.That(GameSessionState.TryConsumeInventoryItem(InventoryItemId.ClosedStewCan).Status,
                Is.EqualTo(InventoryItemUseStatus.MissingItem));
        }

        [Test]
        public void VodkaBottleSips_CommitFourServingsWithoutRoundingDrift()
        {
            GameSessionState.UpdateNeeds(0, 60);
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.VodkaBottle),
                Is.True);

            Assert.That(GameSessionState.TryConsumeInventoryItem(InventoryItemId.VodkaBottle).Status,
                Is.EqualTo(InventoryItemUseStatus.RequiresEquipment));
            Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
            int bottleId = GameSessionState.VodkaBottleId;
            Assert.That(VodkaBottleState.FullBottleSipCount, Is.EqualTo(15));
            for (int sip = 0; sip < VodkaBottleState.FullBottleSipCount; sip++)
            {
                int before = GameSessionState.VodkaBottleRemainingMl;
                Assert.That(GameSessionState.TryDrinkVodkaSip(bottleId, before, out var result), Is.True);
                Assert.That(result.RemainingMl, Is.EqualTo(500 - (sip + 1) * 500 / 15));
                Assert.That(result.Emptied, Is.EqualTo(sip == VodkaBottleState.FullBottleSipCount - 1));
                Assert.That(GameSessionState.TryDrinkVodkaSip(bottleId, before, out _), Is.False,
                    "The same prepared swallow may not commit twice.");
            }
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(12));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(96));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.Vodka));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(4));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(96));
            Assert.That(GameSessionState.IsInventoryItemEquipped(InventoryItemId.VodkaBottle), Is.False);
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.VodkaBottle),
                Is.Zero);
        }

        [Test]
        public void VodkaBottleAtMaximumIntoxication_MutatesNothing()
        {
            GameSessionState.UpdateNeeds(0, 60);
            GameSessionState.UpdateDrinkingProgress(
                GameSessionState.BlackoutThreshold,
                DrinkId.RedWine,
                2);
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.VodkaBottle),
                Is.True);

            Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
            Assert.That(GameSessionState.CanDrinkVodkaSip, Is.False);
            Assert.That(GameSessionState.TryDrinkVodkaSip(GameSessionState.VodkaBottleId, out _), Is.False);
            Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.EqualTo(500));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(60));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(2));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.VodkaBottle),
                Is.EqualTo(1));
        }

        [Test]
        public void DuplicateDrinkCommit_DoesNotRelieveStressTwice()
        {
            GameSessionState.UpdateNeeds(0, 60);

            GameSessionState.CommitDrinkingProgress(
                8,
                DrinkId.LightBeer,
                1,
                DrinkRules.GetStressRelief(DrinkId.LightBeer));
            GameSessionState.CommitDrinkingProgress(
                80,
                DrinkId.Vodka,
                1,
                DrinkRules.GetStressRelief(DrinkId.Vodka));
            GameSessionState.CommitDrinkingProgress(
                0,
                DrinkId.None,
                0,
                DrinkRules.GetStressRelief(DrinkId.CognacVsop));

            Assert.That(GameSessionState.StressLevel, Is.EqualTo(54));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(8));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.LightBeer));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(1));
            Assert.That(GameSessionState.HeroCorruptionDose,
                Is.EqualTo(DrinkRules.GetIntoxicationGain(DrinkId.LightBeer)));
        }

        [Test]
        public void VodkaBottleAtSaturatedDrinkCount_CommitsOtherEffects()
        {
            GameSessionState.UpdateNeeds(0, 60);
            GameSessionState.UpdateDrinkingProgress(
                0,
                DrinkId.None,
                int.MaxValue);
            Assert.That(
                GameSessionState.TryAddInventoryItem(
                    InventoryItemId.VodkaBottle),
                Is.True);

            Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
            int bottleId = GameSessionState.VodkaBottleId;
            for (int sip = 0; sip < VodkaBottleState.FullBottleSipCount; sip++)
                Assert.That(GameSessionState.TryDrinkVodkaSip(bottleId, out _), Is.True);
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(12));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(96));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(96),
                "Consumed inventory servings retain their dose even when the legacy counter saturates.");
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.Vodka));
            Assert.That(
                GameSessionState.DrinksConsumed,
                Is.EqualTo(int.MaxValue));
            Assert.That(
                GameSessionState.GetInventoryItemCount(
                    InventoryItemId.VodkaBottle),
                Is.Zero);
        }

        [Test]
        public void BarReturnLifecycle_PreservesDrinkingProgress()
        {
            const DrinkId drink = DrinkId.CognacVs;
            GameSessionState.UpdateDrinkingProgress(63, drink, 4);
            DrinkPurchaseResult purchase =
                GameSessionState.TryPurchaseDrink(DrinkId.Water);
            GameSessionState.SetBalanceCheckDelay(18f);
            Assert.That(
                GameSessionState.ConsumeBalanceCheckSequence(),
                Is.Zero);

            GameSessionState.EnterBar("bar-drinking-state");
            GameSessionState.PrepareCityReturn();
            GameSessionState.CompleteCityReturn();

            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(63));
            Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(drink));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(5));
            Assert.That(purchase.Succeeded, Is.True);
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(GameSessionState.DefaultCash - 2));
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.EqualTo(18f));
            Assert.That(GameSessionState.BalanceCheckSequence, Is.EqualTo(1));
        }

        [Test]
        public void BalanceCheckSchedule_DelayAndSequence_AreClamped()
        {
            GameSessionState.SetBalanceCheckDelay(-3f);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.Zero);

            GameSessionState.SetBalanceCheckDelay(12f);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.EqualTo(12f));

            GameSessionState.AdvanceBalanceCheckDelay(-2f);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.EqualTo(12f));

            GameSessionState.AdvanceBalanceCheckDelay(4.5f);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.EqualTo(7.5f));

            GameSessionState.AdvanceBalanceCheckDelay(20f);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.Zero);

            Assert.That(
                GameSessionState.ConsumeBalanceCheckSequence(),
                Is.Zero);
            Assert.That(
                GameSessionState.ConsumeBalanceCheckSequence(),
                Is.EqualTo(1));
            Assert.That(GameSessionState.BalanceCheckSequence, Is.EqualTo(2));
        }

        [Test]
        public void ResetDrinkingState_ClearsOnlyDrinkingProgress()
        {
            GameSessionState.SetCitySeed(9876);
            GameSessionState.EnterBar("bar-reset-contract");
            GameSessionState.UpdateDrinkingProgress(84, DrinkId.Vodka, 6);
            Assert.That(
                GameSessionState.TryPurchaseDrink(DrinkId.Water).Succeeded,
                Is.True);
            int cashBeforeReset = GameSessionState.CashBalance;
            GameSessionState.SetBalanceCheckDelay(30f);
            GameSessionState.ConsumeBalanceCheckSequence();

            GameSessionState.ResetDrinkingState();

            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(DrinkId.None));
            Assert.That(GameSessionState.DrinksConsumed, Is.Zero);
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.Zero);
            Assert.That(GameSessionState.BalanceCheckSequence, Is.Zero);
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(cashBeforeReset));
            Assert.That(GameSessionState.CitySeed, Is.EqualTo(9876));
            Assert.That(GameSessionState.ActiveBarId, Is.EqualTo("bar-reset-contract"));
            Assert.That(
                GameSessionState.ActiveBarActivity,
                Is.EqualTo(BarActivityKind.Cocktail));
        }

        [Test]
        public void TryPurchaseDrink_CommitsSuccessfulResultAtomically()
        {
            GameSessionState.UpdateDrinkingProgress(
                89,
                DrinkId.RedWine,
                2);
            GameSessionState.UpdateNeeds(0, 20);

            DrinkPurchaseResult result =
                GameSessionState.TryPurchaseDrink(
                    DrinkId.LightBeer);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.CashBefore, Is.EqualTo(999));
            Assert.That(result.CashAfter, Is.EqualTo(991));
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(result.CashAfter));
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(99));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.LightBeer));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(3));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(14));

            DrinkPurchaseResult clamped =
                GameSessionState.TryPurchaseDrink(
                    DrinkId.DarkBeer);

            Assert.That(clamped.Succeeded, Is.True);
            Assert.That(clamped.ActualIntoxicationDelta, Is.EqualTo(1));
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(981));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.DarkBeer));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(4));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(6));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(22),
                "Both full authored doses count, including eleven dark-beer points beyond the live cap.");
        }

        [TestCase(DrinkId.LightBeer, 10, 6, 3, 6, 2, 4)]
        [TestCase(DrinkId.DarkBeer, 12, 8, 4, 8, 2, 5)]
        [TestCase(DrinkId.WhiteWine, 17, 10, 5, 11, 3, 6)]
        [TestCase(DrinkId.RedWine, 20, 12, 6, 13, 4, 8)]
        public void PaidDrinkOrder_DefersEffectsAndConsumesExactlyOnce(DrinkId drink,
            int fullDose, int fullRelief, int firstDose, int secondDose, int firstRelief, int secondRelief)
        {
            GameSessionState.UpdateDrinkingProgress(
                40,
                DrinkId.RedWine,
                2);
            GameSessionState.UpdateNeeds(0, 20);

            DrinkPurchaseResult result = GameSessionState.TryOrderDrink(
                drink,
                out DrinkOrderToken order);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(order, Is.Not.Null);
            Assert.That(order.IsConsumed, Is.False);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(999 - result.Offer.Price));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(40));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(2));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(20));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);

            // Consumption uses the current state, not the stale order-time
            // snapshot, because a full served drink may wait on the counter.
            GameSessionState.UpdateDrinkingProgress(
                39,
                DrinkId.RedWine,
                2);
            Assert.That(
                GameSessionState.TryConsumeOrderedDrink(order),
                Is.True);
            Assert.That(order.IsConsumed, Is.True);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(39 + fullDose));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(drink));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(3));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(20 - fullRelief));

            Assert.That(
                GameSessionState.TryConsumeOrderedDrink(order),
                Is.False);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(39 + fullDose));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(3));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(fullDose));

            GameSessionState.BeginNewGame();
            GameSessionState.UpdateDrinkingProgress(40, DrinkId.None, 0);
            GameSessionState.UpdateNeeds(0, 50);
            result = GameSessionState.TryOrderDrink(drink, out order);
            Assert.That(result.Succeeded, Is.True);
            Assert.That(order.PortionCount, Is.EqualTo(3));
            Assert.That(order.CompletedPortionCount, Is.Zero);
            int paidBalance = GameSessionState.CashBalance;
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(null, 1), Is.False);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 0), Is.False);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 2), Is.False);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 4), Is.False);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(40));
            Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(DrinkId.None));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(50));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);

            int[] expectedDoses = { firstDose, secondDose, fullDose };
            int[] expectedReliefs = { firstRelief, secondRelief, fullRelief };
            for (int portion = 1; portion <= 3; portion++)
            {
                if (portion == 2)
                {
                    Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 3), Is.False,
                        "The third sip cannot skip the second paid portion.");
                    GameSessionState.UpdateDrinkingProgress(25, drink, 0);
                }
                int intoxicationBefore = GameSessionState.IntoxicationLevel;
                int doseBefore = GameSessionState.HeroCorruptionDose;
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, portion), Is.True);
                Assert.That(order.CompletedPortionCount, Is.EqualTo(portion));
                Assert.That(order.IsConsumed, Is.EqualTo(portion == 3));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(paidBalance));
                Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(expectedDoses[portion - 1]));
                Assert.That(GameSessionState.IntoxicationLevel,
                    Is.EqualTo(intoxicationBefore + expectedDoses[portion - 1] - doseBefore));
                Assert.That(GameSessionState.StressLevel, Is.EqualTo(50 - expectedReliefs[portion - 1]));
                Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(drink));
                Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(portion == 3 ? 1 : 0));
                Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, portion), Is.False);
                Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(expectedDoses[portion - 1]));
            }
            Assert.That(GameSessionState.TryConsumeOrderedDrink(order), Is.False);

            // A legacy caller finishing a partial order receives only its
            // remaining dose, not another complete drink on top of its sip.
            Assert.That(GameSessionState.TryOrderDrink(drink, out order).Succeeded, Is.True);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
            Assert.That(GameSessionState.TryConsumeOrderedDrink(order), Is.True);
            Assert.That(order.CompletedPortionCount, Is.EqualTo(3));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(fullDose * 2));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(50 - fullRelief * 2));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(2));

            Assert.That(GameSessionState.TryOrderDrink(drink, out order).Succeeded, Is.True);
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.False);
            Assert.That(GameSessionState.TryConsumeOrderedDrink(order), Is.False);
            Assert.That(GameSessionState.DrinksConsumed, Is.Zero);
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);
        }

        [TestCase(-1, 1)]
        [TestCase(0, 1)]
        [TestCase(119, 1)]
        [TestCase(120, 2)]
        [TestCase(299, 2)]
        [TestCase(300, 3)]
        [TestCase(539, 3)]
        [TestCase(540, 4)]
        [TestCase(839, 4)]
        [TestCase(840, 5)]
        [TestCase(1199, 5)]
        [TestCase(1200, 6)]
        [TestCase(1619, 6)]
        [TestCase(1620, 7)]
        [TestCase(int.MaxValue, 7)]
        public void HeroCorruption_UsesSevenBoundedDoseSteps(int dose, int expectedLevel)
        {
            Assert.That(HeroCorruptionRules.ResolveLevel(dose), Is.EqualTo(expectedLevel));
            Assert.That(HeroCorruptionRules.AddDose(dose, -1), Is.EqualTo(System.Math.Max(0, dose)));
            Assert.That(HeroCorruptionRules.AddDose(int.MaxValue - 2, 3), Is.EqualTo(int.MaxValue));
            Assert.That(HeroCorruptionRules.Severity(expectedLevel), Is.InRange(0f, 1f));
        }

        [Test]
        public void HeroCorruption_SurvivesRecoveryHouseholdAndTravelWithExactDebugPreview()
        {
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
            GameSessionState.CommitDrinkingProgress(100, DrinkId.Vodka, 30, 0);
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(720));
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(4));

            GameSessionState.RelieveIntoxication(20, "corruption_regression");
            GameSessionState.AdvanceIntoxicationRecovery(100000f);
            GameSessionState.ResetFatigueAfterSleep();
            GameSessionState.SetHeroMouthSoiled(false, "corruption_regression");
            GameSessionState.TrySetDebugGameDay(7);
            GameSessionState.EnterHome();
            GameSessionState.PrepareHomeReturn();
            GameSessionState.CompleteCityReturn();
            GameSessionState.ResetDrinkingState();
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(720));
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(4));

            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(7), Is.True);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(7));
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(1), Is.True);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(0), Is.False);
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(8), Is.False);
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);
            GameSessionState.TrySetDebugHeroCorruptionLevel(7);
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
        }

        [TestCase(3, 4)]
        [TestCase(6, 7)]
        [TestCase(7, 7)]
        public void BlackoutWakeAdvancesAppearanceOnceAcrossCheckpoint(int startingLook, int expectedLook)
        {
            GameSessionState.TrySetDebugHeroCorruptionLevel(startingLook);
            GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
            Assert.That(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order).Succeeded, Is.True);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
            int dose = GameSessionState.HeroCorruptionDose;
            var beforeWake = GameSessionState.CaptureCheckpoint();
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(startingLook));
            GameSessionState.TryCommitBlackoutWake();
            var awake = GameSessionState.CaptureCheckpoint();
            GameSessionState.RestoreCheckpoint(beforeWake);
            GameSessionState.TryCommitBlackoutWake();
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(expectedLook));
            GameSessionState.RestoreCheckpoint(awake);
            Assert.That(GameSessionState.TryCommitBlackoutWake(), Is.False);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(expectedLook));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(dose));
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(HeroCorruptionRules.FirstLevel));
        }

        [Test]
        public void IntoxicationRecovery_ConsumesTimeAndStopsAtSober()
        {
            GameSessionState.UpdateDrinkingProgress(
                2,
                DrinkId.LightBeer,
                1);
            float firstInterval =
                IntoxicationStageRules.GetRecoverySecondsPerPoint(2);
            // An exactly representable binary step reconstructs the interval
            // without rounding a decimal split just below its boundary.
            const float remainingInterval = 1f / 64f;

            GameSessionState.AdvanceIntoxicationRecovery(
                firstInterval - remainingInterval);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(2));

            GameSessionState.AdvanceIntoxicationRecovery(remainingInterval);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(1));

            GameSessionState.AdvanceIntoxicationRecovery(
                IntoxicationStageRules.GetRecoverySecondsPerPoint(1));
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);

            GameSessionState.AdvanceIntoxicationRecovery(60f);
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.LightBeer));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(1));
        }

        [Test]
        public void RelieveIntoxication_ClampsAtZeroAndReturnsActualPoints()
        {
            GameSessionState.UpdateDrinkingProgress(12, DrinkId.Vodka, 2);

            Assert.That(
                GameSessionState.RelieveIntoxication(5, "test"),
                Is.EqualTo(5));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(7));
            Assert.That(
                GameSessionState.RelieveIntoxication(-3, "test"),
                Is.Zero,
                "Negative relief clamps to nothing.");
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(7));
            Assert.That(
                GameSessionState.RelieveIntoxication(20, "test"),
                Is.EqualTo(7),
                "Only the points that were there come off.");
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.Vodka));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(2));
        }

        [Test]
        public void RelieveIntoxication_LeavesRecoveryProgressIntact()
        {
            GameSessionState.UpdateDrinkingProgress(30, DrinkId.Vodka, 3);
            float halfInterval =
                IntoxicationStageRules.GetRecoverySecondsPerPoint(30) *
                0.5f;

            GameSessionState.AdvanceIntoxicationRecovery(halfInterval);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(30));

            Assert.That(
                GameSessionState.RelieveIntoxication(5, "test"),
                Is.EqualTo(5));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(25));

            // The half point earned before the relief is still earned:
            // the other half of the (now shorter) interval completes it.
            // Had the relief restarted the timer like a drink does, this
            // step would recover nothing and the level would stay at 25.
            GameSessionState.AdvanceIntoxicationRecovery(halfInterval);
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(24),
                "Relief must not reset the recovery timer.");
        }

        [Test]
        public void RelieveIntoxication_ClearsBalanceDelayAtOrBelowThreshold()
        {
            GameSessionState.UpdateDrinkingProgress(70, DrinkId.Vodka, 4);
            GameSessionState.SetBalanceCheckDelay(14f);

            GameSessionState.RelieveIntoxication(5, "test");
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(65));
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.EqualTo(14f),
                "Above the balance threshold the delay keeps running.");

            GameSessionState.RelieveIntoxication(5, "test");
            Assert.That(
                GameSessionState.IntoxicationLevel,
                Is.EqualTo(IntoxicationStageRules.BalanceThreshold));
            Assert.That(
                GameSessionState.BalanceCheckDelayRemaining,
                Is.Zero,
                "At the threshold the pending balance check is dropped.");
        }

        [Test]
        public void RelieveIntoxication_IsANoOpWhenSoberOrAskedForNothing()
        {
            Assert.That(
                GameSessionState.RelieveIntoxication(7, "test"),
                Is.Zero);
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);

            GameSessionState.UpdateDrinkingProgress(20, DrinkId.Vodka, 1);
            Assert.That(
                GameSessionState.RelieveIntoxication(0, "test"),
                Is.Zero);
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(20));
        }

        [Test]
        public void HeroMouthSoiled_IsSetAndClearedOnlyByWater()
        {
            Assert.That(GameSessionState.HeroMouthSoiled, Is.False);

            GameSessionState.SetHeroMouthSoiled(true, "test");
            Assert.That(GameSessionState.HeroMouthSoiled, Is.True);

            // The toilet relieves stress but puts no water on his face.
            GameSessionState.CommitBathroomStressRelief("toilet", 6);
            Assert.That(
                GameSessionState.HeroMouthSoiled,
                Is.True,
                "The toilet must not wash the mouth.");

            GameSessionState.CommitBathroomStressRelief("shower", 1);
            Assert.That(
                GameSessionState.HeroMouthSoiled,
                Is.False,
                "The shower washes the mouth.");
        }

        [Test]
        public void HeroMouthSoiled_IsClearedByTeethBrushingEvenWhenReliefIsGated()
        {
            GameSessionState.SetHeroMouthSoiled(true, "test");
            Assert.That(
                GameSessionState.TryCommitTeethBrushingRelief(5),
                Is.True);
            Assert.That(GameSessionState.HeroMouthSoiled, Is.False);

            GameSessionState.SetHeroMouthSoiled(true, "test");
            Assert.That(
                GameSessionState.TryCommitTeethBrushingRelief(5),
                Is.False,
                "The second brushing of the day earns no relief.");
            Assert.That(
                GameSessionState.HeroMouthSoiled,
                Is.False,
                "Water at the sink cleans regardless of the daily gate.");
        }

        [Test]
        public void HeroMouthSoiled_IsClearedBySleep()
        {
            GameSessionState.SetHeroMouthSoiled(true, "test");

            GameSessionState.ResetFatigueAfterSleep();

            Assert.That(GameSessionState.HeroMouthSoiled, Is.False);
        }

        [Test]
        public void HeroMouthSoiled_IsClearedByDrinkingResetEvenWhenSober()
        {
            // Nothing else about the drinking is set, so this exercises
            // the early return: the flag has to be cleared ahead of it.
            GameSessionState.SetHeroMouthSoiled(true, "test");

            GameSessionState.ResetDrinkingState();

            Assert.That(GameSessionState.HeroMouthSoiled, Is.False);
        }

        [Test]
        public void HeroMouthSoiled_IsClearedByANewGame()
        {
            GameSessionState.SetHeroMouthSoiled(true, "test");

            GameSessionState.BeginNewGame();

            Assert.That(GameSessionState.HeroMouthSoiled, Is.False);
        }

        [Test]
        public void TryPurchaseDrink_FailureDoesNotMutateSession()
        {
            GameSessionState.UpdateDrinkingProgress(
                GameSessionState.BlackoutThreshold,
                DrinkId.Vodka,
                5);
            int cashBefore = GameSessionState.CashBalance;

            DrinkPurchaseResult result =
                GameSessionState.TryPurchaseDrink(
                    DrinkId.LightBeer);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(
                result.Status,
                Is.EqualTo(
                    DrinkPurchaseStatus.MaximumIntoxication));
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(cashBefore));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.Vodka));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(5));
        }

        [Test]
        public void WaterAtMaximum_ChargesAndPreservesAlcoholContext()
        {
            GameSessionState.UpdateDrinkingProgress(
                100,
                DrinkId.CognacVsop,
                7);
            GameSessionState.UpdateNeeds(0, 30);

            DrinkPurchaseResult result =
                GameSessionState.TryPurchaseDrink(DrinkId.Water);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(GameSessionState.DefaultCash - 2));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.CognacVsop));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(8));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(30));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.Zero,
                "Water must not add the preserved LastAlcoholicDrink's dose.");
        }

        [Test]
        public void EconomyState_SurvivesSeedTransitionsAndDrinkingReset()
        {
            Assert.That(
                GameSessionState.TryPurchaseDrink(DrinkId.Water).Succeeded,
                Is.True);
            int expectedCash = GameSessionState.DefaultCash - 2;

            GameSessionState.SetCitySeed(776655);
            GameSessionState.EnterBar("bar-economy-contract");
            GameSessionState.PrepareCityReturn();
            GameSessionState.CompleteCityReturn();
            GameSessionState.ResetDrinkingState();

            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(expectedCash));
        }

        [Test]
        public void ResetEconomyState_RestoresOnlyDefaultCash()
        {
            GameSessionState.SetCitySeed(9988);
            GameSessionState.EnterBar("bar-economy-reset");
            GameSessionState.UpdateDrinkingProgress(
                42,
                DrinkId.RedWine,
                3);
            Assert.That(
                GameSessionState.TryPurchaseDrink(DrinkId.Water).Succeeded,
                Is.True);

            GameSessionState.ResetEconomyState();

            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(GameSessionState.DefaultCash));
            Assert.That(GameSessionState.CitySeed, Is.EqualTo(9988));
            Assert.That(
                GameSessionState.ActiveBarId,
                Is.EqualTo("bar-economy-reset"));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(42));
            Assert.That(
                GameSessionState.LastAlcoholicDrink,
                Is.EqualTo(DrinkId.RedWine));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(4));
        }

        [Test]
        public void SetCityBlueprint_KeepsThePendingReturnAndRejectsUnknownIds()
        {
            GameSessionState.EnterBar(
                "bar-pending-return",
                BarActivityKind.BeerPong);
            GameSessionState.PrepareCityReturn();
            GameSessionState.SetCityBlueprint(
                CityBlueprintCatalog.LegacyBlueprintId);

            Assert.That(
                GameSessionState.CityBlueprintId,
                Is.EqualTo(CityBlueprintCatalog.LegacyBlueprintId));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.Bar));
            Assert.That(
                GameSessionState.ActiveBarId,
                Is.EqualTo("bar-pending-return"));

            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                GameSessionState.SetCityBlueprint("missing-blueprint"));
            Assert.That(
                GameSessionState.CityBlueprintId,
                Is.EqualTo(CityBlueprintCatalog.LegacyBlueprintId));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.Bar));
        }

        private static void ResetPublicState()
        {
            GameSessionState.BeginNewGame();
        }
    }
}
