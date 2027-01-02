# Release notes archive — 2026-11

Player-visible notes retained verbatim from [release notes](../release-notes.md).
[Earlier notes](release-notes-2026-10.md)

### 2026-11-12

- За киоском Гребня три столика с зонтами и будка. Гости подходят пешком,
  несут покупку в руке и встают ближе к столу. Бытовые пары из бара звучат
  за столиками. Пустую тару бросают движением героя, затем идут за новой.
  Стартовая заполненность по часам, уход к 23. Продавец курит в перерывах.
- City/Home: брызги, круги на воде, капли с навесов и дворники автобуса.
  `CityRainContacts`.
- F9: морось, дождь, ливень, гроза; в горах снег. «Авто» возвращает расписание.
  `DebugWindow_SelectsLiveWeatherAndReturnsToSchedule`.
- Жительницы City с распущенными волосами, хвостом или косой ездят на автобусе.
  Пряди идут от макушки, бёдра покачиваются, кисти сбоку. Облик постоянный.
  `OrdinaryWomenLooseHair`, `OrdinaryWomenWalk`, `OrdinaryWomen_KeepVisibleAssignmentsAndRideTheBus`.
- Поток по району и часу, цель 60% мужчин и 40% женщин. Жители после смены идут
  на досуг и домой. `CityAmbientStreet`.
- Прохожие обходят героя боком, отступают и сходят за бордюр и с лестниц.
  Поток рассредоточен. Дом героя закрыт для прохожих.
  `Ridge encounter replay`.
- Цоколи Гребня в склоне, у подходов перила. У стеклотары тропа к окну и выходу.
  Двор с ящиками без травы.
  `CityAmbientStreet`.

### 2026-11-11

- В City 48 м на всех высотах. Силуэты тают в дымке и ночью. Тени фонарей
  сохраняют детализацию. `CityFogOutlineComparison`, `CityAltitudeAndNightStreet`,
  `CityRidgeNightFog`.
- City: объёмная трава по месту, камыш у пляжа. Ветер и шаги гнут листья.
  Мосты/мощение свободны; пробелы загрузки устранены. `CityGrassAcceptance`.
- В City смягчены стыки дворов, улиц, бордюров, фасадов и речных ступеней.
  Доски моста заканчиваются у каменной набережной. На горной дороге и в
  деревне мягче обочины и края троп. В интерьерах скруглены пороги,
  носики ступеней и ограждения. `CityGroundJointPilot`, `WorldJointSceneMigration`.
- На Гребне мощение у лавок и ломбарда плавно уходит в грунт.
  `LiveCity_UpperQuarterJoinsBothSlopesThroughTheLitCourt`.
- На Гребне новые деревья и кусты. Ветер двигает кроны, траву и провода.
  Дорожки и площадки киосков свободны. `CityRidgeWind`.
- Откосы Гребня плавно примыкают к тротуарам у домов.
  Рисованная карта обновлена. `CityRidgeRoadShoulders`.
- На Гребне сильнее порывы. Плафон в нише дома героя, балкон без нижних стоек.
  Лестница стыкуется с тротуаром. У восточного подъезда цоколь и оградка.
  В голубятне вытоптанная земля. Освещённый щит «Хвост и Чешуя» читается с улицы.

### 2026-11-09

- На западе и юге сколы видны до гребня. Земля поднимается к стенам
  неровными пологими осыпями с вросшими валунами; грунт и камень смешиваются
  у подножия. Проходы открыты, герой останавливается у скалы без отскока.
  CityFringeApproaches, CityMountainRockfaces, CityMountainTalusTransitions,
  CityRockfaceContactsStayLocal.
- Сапожник у Дворового моста чинит обувь с 11:00 до 20:30 без перерыва.
  Между автобусом и сиренью свалены старые автобусные колёса. CityCobbler.
- Сапожник выходит из дома за перекрывающей обзор стеной. Приёмщик стеклотары
  заканчивает задержанный путь через полночь. Разговор у края окна киоска
  использует доступность окна; отказ возвращает меню. На схеме видны голубятня
  и ограда с проходом. Cobbler_OccludedHomeAllowsDepartureWhileVisibleHomeWaits;
  GlassSorter_BlockedEveningTripResumesAcrossMidnight;
  LiveCity_RidgeKioskSideWindowKeepsMenuOnRefusedTalk;
  CitySchematic_ShowsPigeonLoftAndCourtyardGate.

- Электросеть связывает низину и все здания Гребня. Соседние дома передают
  питание напрямую; у столбов оставлено место для траверс. Провода обходят
  эркеры, балконы и крыши, в том числе на западной верхней улице.
  CityElectricalNetwork: проверка видимых моделей и вид из квартиры.
  LiveCity_EveryBusStopCanBeBoardedFromThePublicPavement.

### 2026-11-08

- Пункт стеклотары08–23 получил освещённую вывеску. Перед уходом домой приёмщик
  гасит свет/закрывает решётку тумблером;утром включает/открывает. Вывеска/прожектор горят,
  бетон стабилен. CityGlassReturn.
- Киоски:одна `E`→меню,сначала Продавец,далее Пирожок/Пиво/Водка.
  Киоск/магазин:карточка↙/баланс↗ в углах экрана;перенос по словам.
  Покупка возвращает из 3D-чека в меню;разговор только у 03-04.
  Вывески/неон/low-poly афиши. CityKioskSigns;
  проверка UI:LiveCity_KioskMenuUsesOneEntryAndFourFocusedTargets.
- Хозяин голубятни больше работает во дворе,ненадолго поднимается к птицам.
  Крышка бака и ручка тисков движутся в руках. Реплики о птицах звучат чаще,
  пузырь появляется над головой. Он чаще молча плачет во дворе,после паузы
  продолжает работу. CityPigeonLoft.
- Падение на лестнице освобождает шаг;отрезвление снимает застывшее падение.
  Проверено:StairExit_UnsupportedToppleReleasesTheStepAndPose;
  StairExit_LevelDropsBelowThresholdReleasesTheLatchedFallAndGait;
  StairExit_StairRampAllowsACompleteFallAndRecovery.

- Сапожная у Дворового моста 11–20:30, обед 14–14:30. Гравий к ступеням.
  На сиденье с подставкой можно сесть (`E`). Пол не рябит.
  На ночь мастер гасит лампу. «РЕМОНТ ОБУВИ» горит. CityCobbler.

### 2026-11-07

- Двор голубятни/купальня/тусклая лампа;будка наверху.
  Хозяин21→дом/06→работа;калитка `E`. CityPigeonLoft.
- Остановки:контур/свет посадки City/Home,постоянная мощность/мягкие тени.
  CityBusStopLighting;LiveCity_EveryBusStopCanBeBoardedFromThePublicPavement.
- Запад:жилые дома вместо дерева. CityWestRidgeInfillHouse.
- Подъезды низины/склонов/Гребня/Home освещены;эркерный прибор под плитой.
  Свет двери/фасада/низа балкона;навесы без дублей. CityEntranceLighting.
- Уличное окно горит постоянно;добавочное меняется по часам.
  Каждый горящий проём обычного дома подсвечивает стену;рама не излучает. Вид принят.
  CityStreetWindowMinimum;день/дальняя стабильность:CityLightingContinuity.
- Лестница ломбарда достигает верхней дороги;поворот/ветка скамьи проходимы,
  поручни вне тротуара;внизу прежняя зебра к двери.
  ImageGen-карта обоих домов/спуска;живые метки/XYZ.
  ImageGenCityMap_PreservesPlanAndLivePlaces;
  LiveCity_PawnshopDescentWalksBothWaysWithSupportedStepsRailsAndMapArrivals.
- Ларьки Жилого/Рабочего районов и Гребня:пиво/водка/пирожок,общие покупка/
  квитанция;разные лица/одежда,новые продавцы молчат. Жилой ларёк вдали от бара.
  Все доступны из списка перерисованной карты.
  LiveCity_DistrictKiosksKeepDistinctSellersSafeApproachesAndAtomicVodkaSales.

### 2026-11-06

- Ломбард/зебры/путь до двери;торговля:заглушка. Вывеска без блика/яркий зал.
  У скамей:асфальт/свет/лестница/голубь/клумбы.
  CityPawnshopLightingAndBenchPockets_UniformAndConnected;
  City final pawnshop map registration / fresh ImageGen bytes / terrace contract.
- NPC обходят занятый карман/помехи без смены цели. PassingActors_AtTurnoutCornerReachDestinationsWithoutTurningBack.
- Сцена/XYZ справа внизу; вкл.,флаг F9/полигонной F8.
  Coordinates_DefaultOnInvariantAndPassive_AcrossPlayerReplacement.
- Проходы:граффити/заплаты/коммуникации раздельно;плафоны→пол/стены.
  Лампы мигают независимо,соседний свет сохраняет путь.
  LiveCity_CoveredPassagesKeepUniqueDressingLightAndClearRoutes.
- Гребень: земля/дворы/обход дома открыты. Скамья у верхнего моста→нижний мост/лог/крыши;
  `E` — сесть/встать; на улицах видовые скамьи/баки/будки.
  LiveCity_RidgeGroundAndViewBenchesKeepSupportedWalksAndArrivals.
  Подходы/посадка: LiveCity_EveryBusStopCanBeBoardedFromThePublicPavement.
- Панели будок освещают вход/землю: LiveCity_PhoneBoothPanelsLightEntriesAndForecourts.
- Порог/ступени/тротуары моста/03-04/крытый двор освещены.
  Ларёк: видны продавец/полки, свет окна на прилавке/тротуаре/дороге.
  LiveCity_RidgeLightingKeepsDoorStairsAndBridgeLitAcrossTheClock.
  Детали лиц/одежды героя и продавца в разговоре сохранены:
  LiveCity_RidgeKioskDialogueRetainsFacesAndClothesWithBrightStreet.

### 2026-11-05

- От 03-04 к дому на Гребне вдоль тротуара тянутся щебень и трава, за низким каменным краем растёт куст.
  У торцов домов видны группы деревьев. На западе насыпи удерживают подпорки, у восточных галерей — дворовые бортики. Под крышей проходного двора сухо.
  LiveCity_UpperQuarterJoinsBothSlopesThroughTheLitCourt.
- На свободном тротуаре и лестнице Гребня пешеходы сохраняют шаг и доходят до конца маршрута.
  LiveCity_SummitResidentWalksSidewalkAndSharedStairsAtFrameCadence.
- От набережной к Гребню туман редеет. С верхнего моста проступают крыши над ущельем.
  Ночью тёмные участки улицы разделяют пятна света на мокром асфальте. CityAltitudeAndNightStreet.
- На всех автобусных остановках видны стыки крашеных стальных листов, следы брызг у земли и волокна дерева вдоль лавки. Светлые номера читаются на синей эмали.
  LiveCity_AllBusPlatformsHaveClearSheltersAndDoorApproaches.

- У дома на Гребне открылся ларёк. У окошка можно купить пиво, водку или пирожок с картошкой,
  а у продавца — спросить про товар. LiveCity_RidgeKioskTradesAndTalksOffTheSummitSidewalk.

- Прохожие расходятся на марше и уступают в тесном проходе. LiveCity_SharedStairPassesPlayerAndOpposingResidents.

### 2026-11-04

- Дом на Гребне у 03-04. Из окон и с балкона видны верхний мост, сухое ущелье и крыши в дымке.
- От берега мимо окон и Верхней площадки можно спуститься к нижнему дому:
  LiveCity_CoastalAscentAndStairShortcutShareSupportedRoutes.
- Серпантины ведут к жилью у горы; мосты над обрывом, освещённые лестницы,
  проходной двор нанесены на карту: ImageGenCityMap_PreservesPlanAndLivePlaces.
- Карта во весь экран, клик выделяет название с линией к месту, повтор скрывает;
  крупнее стрелка героя. ImageGenVillageBrochure_PreservesResortAndLivePlaces.
- По два автобуса на кольцо. У остановок зебры, на оба склона ведут пересадочные лестницы.
  Жители ездят на работу и домой вдали от героя. Сзади лавка на двоих, №07 для героя.
  Пассажиры входят и выходят одновременно через разные двери, стопы не проваливаются в пол. Девять сидят, трое у колец.
  Водитель обхватывает руль. На борту номер, на столбах и карте коды. В морось капли, в ливень потёки.
  LiveCity_EveryBusStopCanBeBoardedFromThePublicPavement.
- Бывшие тупики соединены с улицами, лестничный двор доступен пешком:
  LiveCity_OrdinaryStreetsContinuePastFormerFenceCaps.
- Прохожие уступают транспорту и возвращаются на свой маршрут после проезда. CityPedestrianVehicleYieldPlayModeTests.

### 2026-11-03

- Чекпойнт входа/Esc:откат сеанса.
  SessionCheckpointStateTests/SessionCheckpointPlayModeTests.

- Склад:падение/пауза→тела осыпаются,шорох/след.
  Warehouse_CorpseDecayPreservesDeathAndPoolLifecycle.
- Бар:предупреждение/просьба,доподача/допить/встать/выход;уборка.
  Пауза/камера;бармен:подача/салфетка/зал;поза→речь.
  LastGuest_ClosingPreservesMenuSipAndWalksToDoor.
- Пиво/вино:E по трети→стойка;оплата1/FX частями/зачёт в конце.
  Водка/коньяк разом.
  BeerService_ThreeSeparateSipsPreserveRemainderAndOnePayment/
  WineService_FullGlassTakesThreeSeparateSips.
- Shop:stock/door/materials/checkout;cashier hands/3D face.
  Drinks:buy/sip/remainder/ml-dose/can/audio.
  AreaCaptureFixture.Supermarket OK;
  rear-wall/checkout/face;bar/inventory doses.
- Warehouse hawthorn:Use→close→sip,+30HP/+40intox;HP<100%/inventory.
  Red swell/freeze4s,rumble2s;head/toss→prior item;yellow loot.
CombatWarehouseHawthorn.
- Зеркало:стекло билда.
  HomeBathroomMirrorPlayModeTests.
- Душ:обзор/рука/контакт;держать ЛКМ/наводить.
  Shower_CancelMidWashDressesHimAndShutsTheWater.
- Туалет:штаны сняты→анатомия.
  SeatedAppearance_ShowsAttachedAnatomyAndHidesItOnExit.
Checks OK;frames.
- City/балкон:ночью бледнее;густой туман/ветер;город у КПП.
  CityNightSaturation/CityFogCheckpoint.
- Сутки ×2. GameTimeStateTests.
- City:мост/нижний проход;два яруса героя/NPC/карты,дождь/камера.
  LiveCity_StreetEntryAndBothTerraceRoutesKeepContactsArrivalsAndMap/
  ImageGenCityMap_PreservesPlanAndLivePlaces passed;frames reviewed.

### 2026-11-02

- Бар:Escape закрывает меню без заказа/паузы;водку достают из-под прилавка и возвращают туда же.
  CounterMenu_EscapeClosesBookBeforePause/VodkaService_FetchesAndReturnsBottleUnderCounter passed;frames reviewed.
- Холодильник:жидкость хранит свой материал,лишний круг исчез.
  Build_CreatesAnimatedHollowStorageWithoutLights passed;frame reviewed.
- Водка:ЛКМ1/держать раз/с;мокрые глотки. Остаток↓:бутылка/голова↑,последний=максимум.
  Убирает закрытой;пустую осмотр→встряски горлышком вниз→бросок.
  Остаток/хват/куртка сохранены;ходьба/сидя/автобус,инвентарь сидя.
  InventoryWalkingSipPersistenceAndLastSipThrow/
  SeatedBottlePreservesParentPoseInventoryAndExit passed;frames reviewed.
  Passenger_BoardsRidesAndExitsAtLaterStop passed;bus frames reviewed.
  Порция+24/бутылка номинально96;отрезвление4,5–18с/пункт растёт со стадией.
  Recovery_LowerLevelsLosePointsFaster/
  IntoxicationRecovery_ConsumesTimeAndStopsAtSober passed.
- Магазин:пять товаров не кончаются;цены/лимит9 прежние.
  Общая квитанция возвращает к товару;полки заполнены и при повторном входе.
  Purchases_KeepStockAndReceiptOwnershipAcrossRepeatReloadAndFailures passed;
  Game View receipt reviewed.
- Закрытые двери бара/квартиры/подъезда/церкви блокируют героя,подход E свободен.
  ClosedDoorCollisionTests passed.

### 2026-11-01

- 0.1.1 Win/Mac:пол лабиринта/укрытие кафе/беседка. MacStairwellAscent passed.
- Бутылки:фактурная плоть,судороги,быстрый натиск;пробоины/осколки/звон. BottleMonstersFractureFromCrowbar passed.
- Фонарик/лом/пистолет:катсцены/экипировка;толпа ждёт.
  StairwellPickupCinematics passed.
- Загадка3:пистолет/8+0;склад хранит оружие/патроны,без двустволки.
  StairwellThirdPuzzlePistol passed.
- 16:9;4:3 не поддержан;настройки сохранены. check-docs passed.
- Рычаги:крепления/A-D/контур.
  StairwellLabyrinthPuzzleModeAndFlashlight passed.
- Загадка1→тела,лом→подъём;одиночный старт/очередь атак/безопасная комната3;повтор хранит прогресс. StairwellSecondPuzzleCrowbar passed.
- Лом:вес/разгон/глубокие раны/череп/подъём живых.
  Range_CrowbarContactPresentsRecoilBeforeHitStop/
  Range_CrowbarHitsLeaveWoundsAndZombieRises/Range_CrowbarFatalHeadContactFracturesOnce passed.

- Комната подходит/атакует;ближний кадр.
  Range_StoryWarehouseRoomPursuesAndAttacksFromInitialSpawn passed.
- Грузчик:ящик последнего холодильника при любом порядке банок;раскрытие до третьей.
  Range_LastFridgeMimicAllOrders passed.

- Засада:без урона катсцены;герой↑первым/переворот/пистолет∞запас/R;
  затем крановщик↑/бой. Свет/3D-звук фаз;чан без растянутых стенок.
  DoorAmbush_HeroFirstPistolCombat/CombatWarehouseFishAssemblyCloseUp passed.
  Очистка:DoorAmbush_AncestorDisableRestoresWeaponAndMotorAudio passed.
