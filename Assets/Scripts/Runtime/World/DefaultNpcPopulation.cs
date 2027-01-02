using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Whole-world identities and appearances, allocated before any scene creates its cast.</summary>
    public static class DefaultNpcPopulation
    {
        public const string CanneryPreparation = "cannery.preparation";
        public const string CanneryRetort = "cannery.retort";
        public const string DeliveryDriver = "cannery.delivery-driver";
        public const string VillageStationWorker = "village.station-worker";
        public const string Severin = "village.repair-neighbor";
        public const string Marta = "village.sewing-woman";
        private static Dictionary<string, Color> MendedCoat(string style, Color cloth, Color repair)
        {
            string prefix = "CLO_Outer_" + style;
            return new Dictionary<string, Color>
            {
                [prefix + (style == "everyday" ? "Vest" : "Body")] = cloth,
                [prefix + "Sleeve.L"] = cloth, [prefix + "Sleeve.R"] = Color.Lerp(cloth, repair, .45f),
                [prefix + "Pocket.L"] = repair, [prefix + "Pocket.R"] = cloth
            };
        }

        private static readonly Dictionary<string, Dictionary<string, Color>> ArchDyes = new()
        {
            [ArchHost] = MendedCoat("warm", new Color32(80, 93, 76, 255), new Color32(143, 96, 58, 255)),
            [ArchProfessor] = MendedCoat("overshirt", new Color32(97, 69, 59, 255), new Color32(135, 122, 91, 255)),
            [ArchSleeper] = MendedCoat("work", new Color32(59, 75, 96, 255), new Color32(90, 107, 99, 255)),
            [ArchListener] = MendedCoat("coat", new Color32(114, 87, 57, 255), new Color32(68, 65, 51, 255)),
            [ArchConductor] = MendedCoat("everyday", new Color32(94, 50, 49, 255), Color.gray),
            [ArchTailor] = MendedCoat("cardigan", new Color32(69, 91, 89, 255), new Color32(139, 122, 84, 255)),
            [ArchRelief] = MendedCoat("work", new Color32(120, 94, 52, 255), new Color32(69, 71, 63, 255))
        };

        private static readonly Dictionary<string, Color> CarpenterDyes = new Dictionary<string, Color>
        {
            ["CLO_ApronPanel"] = new Color32(113, 88, 62, 255), ["CLO_ApronPocket"] = new Color32(97, 99, 74, 255),
            ["CLO_ApronStrap.L"] = new Color32(83, 66, 49, 255), ["CLO_ApronStrap.R"] = new Color32(83, 66, 49, 255)
        };
        private static readonly Dictionary<string, Color> SeamstressDyes = new Dictionary<string, Color>
        {
            ["CLO_Cardigan"] = new Color32(77, 89, 103, 255), ["CLO_CardiganPlacket"] = new Color32(119, 111, 103, 255),
            ["CLO_CardiganSleeve.L"] = new Color32(77, 89, 103, 255), ["CLO_CardiganSleeve.R"] = new Color32(77, 89, 103, 255),
            ["CLO_CardiganCuff.L"] = new Color32(104, 106, 105, 255), ["CLO_CardiganCuff.R"] = new Color32(104, 106, 105, 255),
            ["CLO_CardiganCollar"] = new Color32(95, 100, 103, 255)
        };
        // Added after existing allocation identities: preserve their appearances.
        public static string CafeCharacterId(MountainRoadCafeCastRole role) => role switch
        {
            MountainRoadCafeCastRole.LonePatron => "city.cafe.husband",
            MountainRoadCafeCastRole.PairMan => "city.cafe.neighbour",
            MountainRoadCafeCastRole.PairWoman => "city.cafe.wife",
            MountainRoadCafeCastRole.Attendant => "city.cafe.attendant",
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };

        public const string ChurchPreacher = "church.preacher";
        public const string ChurchConfessor = "church.confessor";
        internal const string ChurchChoirPrefix = "church.choir.";
        public const int ChurchChoirCount = 6;
        public const int ParishionerCount = 14;
        public static string ChurchChoirId(int index) => ChurchChoirPrefix + index;
        public static string ParishionerId(int index) => "church.parishioner." + index;

        public const string BarBartender = "zzz.bar.bartender";
        public const string RidgeKioskSeller = "ridge.kiosk.seller";
        public const string PawnshopClerk = "city.pawnshop.clerk";
        public const string CityResidentialKioskSeller = "city.kiosk.residential.seller";
        public const string CityIndustrialKioskSeller = "city.kiosk.industrial.seller";
        public const string CityPigeonKeeper = "city.ridge.pigeon-keeper";
        public const string CityGlassReturnWorker = "city.ridge.glass-return.worker";
        internal static string MotelGuestId(int slot) => "zzzzzzzzz.city.motel.guest." + slot;
        internal const string DreamCabinDrinker = "dream.cableway.drinker";
        internal const string DreamCabinPartner = "dream.cableway.partner";
        internal const string DreamCabinToast = "dream.cableway.toast";
        internal const string MotelHousekeeper = "zzzzzzzzz.city.motel.housekeeper";
        internal const string TheaterKeeper = "city.theater.keeper";
        internal const int TheaterSeatCount = 24;
        internal static string TheaterGuest(int seat) => "city.theater.guest." + seat;
        internal static bool TheaterGuestFemale(int seat) => seat % 5 is 1 or 3 || seat == 22;
        internal const int TheaterKeeperHeightCm = 172;
        internal const string RidgeCellarKeeper = "city.ridge.cellar-keeper";
        public const string CourtDoorResident = "zzzzzzzz.city.passage-court.resident";
        public const string CourtDoorNeighbour = "zzzzzzzz.city.passage-court.neighbour";
        internal const string SchoolCaretaker = "city.school.caretaker";
        internal const string SchoolTeacher = "city.school.teacher";
        // Sort after the previous permanent cast. Staff 0–29, visitors 30–40.
        internal const string HallPrefix = "zzzzzzzzzzz.city.hall.";
        internal const string HallClerk = HallPrefix + "counter";
        internal static string HallId(int i) => HallPrefix + i;
        internal static bool HallWoman(int i) => i is 1 or 4 or 6 or 9 or 12 or 14 or 16 or 19 or 20 or
            22 or 25 or 28 or 29 or 31 or 33 or 34 or 37 or 40;
        public const string CityHallGuardLeft = "city.hall.guard.left";
        public const string CityHallGuardRight = "city.hall.guard.right";
        internal const string CityMilitaryPrefix = "zzzzzzzzzz.city.duty.";
        internal static string CityMilitaryId(int slot) => CityMilitaryPrefix + slot;
        internal const string CityTowerPrefix = "zzzzzzzzzz.city.tower.";
        internal static string CityTowerId(int station) => CityTowerPrefix + station;
        internal const string EastWatchPrefix = "city.east.watch.";
        internal static string EastWatchId(int station) => EastWatchPrefix + station;
        public const string CityCobbler = "city.ridge.cobbler";
        public const string CityLaundryWorker = "zzzz.city.laundry.worker";
        public const string CityDogParkStandingOwner = "zzzzz.city.dog-park.standing";
        public const string CityDogParkSeatedOwner = "zzzzz.city.dog-park.seated";
        // Append after every existing identity to retain their allocated looks.
        public const string CityResidentialCourtyardCarrier = "zzzzzz.city.residential-courtyard.carrier";
        public const string CityJanitorFirst = "city.janitor.first";
        public const string CityJanitorSecond = "city.janitor.second";
        private static readonly Color JanitorCanvas = new Color32(64, 101, 103, 255);
        private static readonly Color JanitorTrim = new Color32(161, 131, 83, 255);
        private static readonly Dictionary<string, Color> JanitorDyes = new Dictionary<string, Color>
        {
            ["CLO_Outer_workBody"] = JanitorCanvas,
            ["CLO_Outer_workSleeve.L"] = JanitorCanvas, ["CLO_Outer_workSleeve.R"] = JanitorCanvas,
            ["CLO_Outer_workPocket.L"] = JanitorCanvas, ["CLO_Outer_workPocket.R"] = JanitorCanvas,
            ["CLO_Outer_workPocketFlap.L"] = JanitorTrim, ["CLO_Outer_workPocketFlap.R"] = JanitorTrim,
            ["CLO_Hat_workCrown"] = JanitorCanvas, ["CLO_Hat_workFold"] = JanitorTrim
        };
        public const string ParkChessPlayer = "park.chess-player";
        private const string ArchPrefix = "city.arch.";
        internal const string ArchHost = ArchPrefix + "host";
        internal const string ArchProfessor = ArchPrefix + "professor";
        internal const string ArchSleeper = ArchPrefix + "sleeper";
        internal const string ArchListener = ArchPrefix + "listener";
        internal const string ArchConductor = ArchPrefix + "conductor";
        internal const string ArchTailor = ArchPrefix + "tailor";
        internal const string ArchRelief = ArchPrefix + "relief";
        public const string ParkCheckersPlayer = "park.checkers-player";
        public const string LastRouteFerryman = "last-route.ferryman";
        public static string AmbientDriverId(int index)
        {
            if ((uint)index >= AmbientTrafficRules.Capacity) throw new ArgumentOutOfRangeException(nameof(index));
            return "city.ambient-driver." + index;
        }
        public const string FerrymanCoatItem = "outerwear.ferryman";
        // Append-only allocation: these bespoke enemy bases must not reshuffle living residents.
        public static string StairwellEnemyId(int index)
        {
            if ((uint)index >= StairwellEncounterState.Population) throw new ArgumentOutOfRangeException(nameof(index));
            return "zzzzzzz.stairwell.degraded." + index.ToString("D2");
        }
        // Sort after the narrative population so these test participants cannot reshuffle it.
        public const string CombatTestOpponent = "zz.combat-test.opponent";
        public const int CombatTestOpponentCount = CombatEncounterSettings.OpponentCapacity;
        public const string CombatTestCraneEnemy = "zz.combat-test.suspended-crane";
        public const string CombatTestRoomEnemy = "zz.combat-test.room";
        public const string CombatTestImprintEnemy = "zz.combat-test.imprint";
        public const string CombatTestLongExposureEnemy = "zz.combat-test.long-exposure";
        public static string CombatTestAuthoredEnemyId(CombatEnemyKind kind, int slot)
        {
            if (slot != 0 && slot != 3 && slot != 4) throw new ArgumentOutOfRangeException(nameof(slot));
            string identity = kind switch
            {
                CombatEnemyKind.Room => CombatTestRoomEnemy,
                CombatEnemyKind.Imprint => CombatTestImprintEnemy,
                CombatEnemyKind.LongExposure => CombatTestLongExposureEnemy,
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            return slot == 0 ? identity : identity + "." + slot;
        }
        private static readonly string[] FairIds = { "fair.vendor.0", "fair.vendor.1", "fair.vendor.2", "fair.vendor.3" };
        public const int FairVisitorCount = 3;
        private static readonly string[] PortIds = { "port.captain", "port.deckhand", "port.crane.west", "port.crane.east", "port.docker", "port.docker.east" };
        /// <summary>
        /// The street population: permanent identities outlive the smaller
        /// presentation cache, so a repeat encounter meets the same person.
        /// </summary>
        public const string PedestrianIdPrefix = "city.pedestrian.";
        internal const int AmbientAppearancesPerGender = 24;
        private const string AmbientChildPrefix = "city.ambient.child.";
        private const string AmbientGirlPrefix = "city.ambient.girl.";
        internal const int AmbientChildCount = 6;
        private const int OriginalPedestrianCount = 13;
        // A fixed subset of the newer residential schedules, spread by the
        // stable ID hash. Enlarging the roster must not move these assignments.
        private static readonly int[] WomenPedestrians =
        {
            14, 17, 24, 27, 31, 36, 37, 39, 40, 44, 50, 53, 54, 55, 56, 57,
            59, 60, 61, 82, 85, 90, 97, 98, 114, 115, 117, 118, 125, 127, 131, 132,
            133, 135, 142, 147, 153, 157, 158, 160, 166, 169, 170, 172, 176, 180, 181, 187
        };
        private static readonly SlotConstraint[] WorkerStreetClothes =
        {
            new SlotConstraint("apron", new string[] { null }),
            new SlotConstraint("gloves", null, "gloves.work"),
            new SlotConstraint("scarf", null, "scarf.warm"),
            new SlotConstraint("headwear", null, "headwear.everyday", "headwear.work", "headwear.warm")
        };
        private static readonly SlotConstraint[] WomanStreetClothes =
        {
            new SlotConstraint("outerwear", null, "outerwear.cardigan", "outerwear.everyday"),
            new SlotConstraint("gloves", null, "gloves.work"),
            new SlotConstraint("scarf", null, "scarf.warm"),
            new SlotConstraint("headwear", null, "headwear.everyday")
        };
        internal const int BalconyResidentCount = 8;
        internal static string BalconyResidentId(int index) => "city.balcony.resident." + index;
        public static int PedestrianCount => CityResidentLifeRules.ResidentCount;
        /// <summary>A character whose model the population picks from the whole catalog.</summary>
        public const string AnyCatalogModel = null;

        public sealed class SlotConstraint
        {
            public string Slot { get; }
            public IReadOnlyList<string> AllowedItemIds { get; }
            public SlotConstraint(string slot, params string[] allowedItemIds)
            {
                Slot = slot;
                AllowedItemIds = Array.AsReadOnly((string[])allowedItemIds.Clone());
            }
        }

        public sealed class CharacterDefinition
        {
            public string Id { get; }
            /// <summary>A catalog model, or <see cref="AnyCatalogModel"/> to let the population choose one.</summary>
            public string ModelId { get; }
            public bool UsesAnyCatalogModel => ModelId == AnyCatalogModel;
            public bool UsesRandomBody { get; }
            public IReadOnlyList<SlotConstraint> Slots { get; }
            public CharacterDefinition(string id, string modelId, params SlotConstraint[] slots)
                : this(id, modelId, true, slots) { }
            public CharacterDefinition(string id, string modelId, bool usesRandomBody, params SlotConstraint[] slots)
            {
                Id = id; ModelId = modelId; UsesRandomBody = usesRandomBody;
                Slots = Array.AsReadOnly((SlotConstraint[])slots.Clone());
            }
        }

        public sealed class Assignment
        {
            public string CharacterId { get; }
            public string ModelId { get; }
            public string FaceId { get; }
            public string HairColorId { get; }
            public IReadOnlyList<string> ItemIds { get; }
            public string VisibleSignature { get; }
            public int HeightCm { get; }
            public float Build { get; }
            public float Breadth { get; }
            public ResidentPosture Posture { get; }
            public ResidentGait Gait { get; }
            internal float BreathPhase { get; }
            public bool UsesRandomBody { get; }
            internal CityRolePortrait Portrait { get; }
            internal Vector2 PortraitWeights { get; set; }
            internal Vector4 WomanFeatures { get; set; }
            internal Assignment(CharacterDefinition character, string modelId, string face, string hairColor, string[] items,
                string signature, int referenceHeightCm, int minHeightCm, int maxHeightCm)
            {
                CharacterId = character.Id; ModelId = modelId; FaceId = face; HairColorId = hairColor;
                ItemIds = Array.AsReadOnly((string[])items.Clone()); VisibleSignature = signature;
                UsesRandomBody = character.UsesRandomBody;
                if (modelId == DefaultNpcCatalog.OrdinaryWorker)
                    Portrait = CityRolePortrait.Resolve(character.Id, face);
                if (character.Id == CityLaundryWorker)
                {
                    HeightCm = 181;
                    Build = .17f;
                    Breadth = .08f;
                    Posture = ResidentPosture.Calm;
                    Gait = ResidentGait.Careful;
                    BreathPhase = 1.55f;
                    return;
                }
                if (character.Id == CityGlassReturnWorker)
                {
                    HeightCm = referenceHeightCm;
                    Build = .90f;
                    Breadth = .87f;
                    Posture = ResidentPosture.Tired;
                    Gait = ResidentGait.Heavy;
                    BreathPhase = 2.8f;
                    return;
                }
                if (character.Id == CityCobbler)
                {
                    HeightCm = 169;
                    Build = .23f;
                    Breadth = .30f;
                    Posture = ResidentPosture.Tired;
                    Gait = ResidentGait.Careful;
                    BreathPhase = 1.7f;
                    return;
                }
                if (character.Id == CityPigeonKeeper)
                {
                    HeightCm = 175;
                    Build = .23f;
                    Breadth = .35f;
                    Posture = ResidentPosture.Tired;
                    Gait = ResidentGait.Careful;
                    BreathPhase = 3.7f;
                    return;
                }
                if (character.Id == RidgeKioskSeller)
                {
                    HeightCm = 171;
                    Build = .74f;
                    Breadth = .27f;
                    Posture = ResidentPosture.Tired;
                    Gait = ResidentGait.Heavy;
                    BreathPhase = 2.3f;
                    return;
                }
                // Independent channels never enter the existing face/hair/garment traversal.
                HeightCm = character.Id == TheaterKeeper ? TheaterKeeperHeightCm : UsesRandomBody ? minHeightCm + DefaultNpcAppearanceSelection.Index(
                    character.Id, "height-cm", maxHeightCm - minHeightCm + 1) : referenceHeightCm;
                Build = character.Id == BarBartender ? .68f : UsesRandomBody ? DefaultNpcAppearanceSelection.Index(character.Id, "body-build", 10001) / 10000f : .5f;
                bool adult = UsesRandomBody && !DefaultNpcCatalog.IsStreetChild(modelId);
                if (adult)
                {
                    Posture = (ResidentPosture)(1 + DefaultNpcAppearanceSelection.Index(character.Id, "posture", 5));
                    Gait = (ResidentGait)(1 + DefaultNpcAppearanceSelection.Index(character.Id, "gait", 8));
                    BreathPhase = DefaultNpcAppearanceSelection.Index(character.Id, "breathing", 1024) * (2f * Mathf.PI / 1024f);
                }
                Breadth = character.Id == BarBartender ? .95f : adult
                    ? DefaultNpcAppearanceSelection.Index(character.Id, "shoulder-breadth", 10001) / 10000f : 0f;
                // Keep the allocated stature (and all fixed contact rigs) unchanged.
                if (adult && Portrait != null && CityRolePortrait.HasCut(character.Id))
                {
                    Build = Portrait.Build;
                    Breadth = Portrait.Breadth;
                    Gait = Portrait.Gait;
                    Posture = Gait switch
                    {
                        ResidentGait.Confident => ResidentPosture.Confident,
                        ResidentGait.Heavy => ResidentPosture.Heavy,
                        ResidentGait.Tired or ResidentGait.Slow => ResidentPosture.Tired,
                        ResidentGait.Restless => ResidentPosture.Restless,
                        _ => ResidentPosture.Calm
                    };
                }
            }
        }

        private sealed class ModelDefinition
        {
            public readonly SortedDictionary<string, string[]> Slots = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, NpcWardrobe.ItemBinding> Items = new Dictionary<string, NpcWardrobe.ItemBinding>(StringComparer.Ordinal);
            public string[] Faces;
            public string[] TransitFaces;
            public string[] HairColors;
            public int ReferenceHeightCm;
            public int MinHeightCm, MaxHeightCm;
            public bool HasHairStyles;
        }

        public static IReadOnlyList<CharacterDefinition> Characters { get; } = Array.AsReadOnly(BuildCharacters());
        internal const string BusDriverIdPrefix = "city.bus.driver.";
        private static string cachedCatalog;
        private static IReadOnlyList<Assignment> assignments;
        private static ulong visitSerial;
        public const int MaximumVisitGroupSize = 32;

        internal static ulong CaptureCheckpointVisits() => visitSerial;
        internal static void RestoreCheckpointVisits(ulong serial) => visitSerial = serial;

        public static string FairVendorId(int index) => FairIds[index];
        public static string FairVisitorId(int index)
        {
            if (index < 0 || index >= FairVisitorCount) throw new ArgumentOutOfRangeException(nameof(index));
            return "fair.visitor." + index;
        }
        public static string PortWorkerId(int index) => PortIds[index];

        public static string BusDriverId(int routeNumber, int busSlot)
        {
            if (routeNumber < 1 || routeNumber > CityBusDirector.MaximumLines)
                throw new ArgumentOutOfRangeException(nameof(routeNumber));
            if (busSlot < 0 || busSlot >= CityBusDirector.VehiclesPerLine)
                throw new ArgumentOutOfRangeException(nameof(busSlot));
            return BusDriverIdPrefix + routeNumber + "." + busSlot;
        }

        public static string CombatTestOpponentId(int index)
        {
            if (index < 0 || index >= CombatTestOpponentCount) throw new ArgumentOutOfRangeException(nameof(index));
            return index == 0 ? CombatTestOpponent : CombatTestOpponent + "." + index;
        }

        public static string PedestrianId(int index)
        {
            if (index < 0 || index >= PedestrianCount)
                throw new ArgumentOutOfRangeException(nameof(index), "The street population holds " + PedestrianCount + " permanent walkers.");
            return PedestrianIdPrefix + index.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        // Independent of clothes, hair and the four existing skull IDs. A prime
        // number of steps keeps adjacent roster IDs from sharing the same traits.
        private static readonly string[] FeatureSteps = { "0", "4", "2", "1", "3" };
        private static readonly string[][] FeatureAxes = { FeatureSteps, FeatureSteps, FeatureSteps, FeatureSteps };

        internal static Vector4 ChooseWomanFeatures(string key, IDictionary<string, int> usage = null)
        {
            string[] choice = DefaultNpcAppearanceSelection.Choose(key, FeatureAxes, c => string.Concat(c),
                usage ?? new Dictionary<string, int>(StringComparer.Ordinal));
            float Weight(int i) => (choice[i][0] - '0') * 25f;
            return new Vector4(Weight(0), Weight(1), Weight(2), Weight(3));
        }

        internal static bool IsWomanPedestrian(int index) => Array.BinarySearch(WomenPedestrians, index) >= 0;

        internal static string AmbientPedestrianId(int index, bool woman) =>
            (woman ? "city.ambient.woman." : "city.ambient.man.") +
            index.ToString("00", System.Globalization.CultureInfo.InvariantCulture);

        internal static string AmbientChildId(int index) =>
            (index % 2 == 0 ? AmbientChildPrefix : AmbientGirlPrefix) + (index / 2 + 1);

        /// <summary>
        /// Allocates a fresh, bounded temporary cast through the same catalog,
        /// face and wardrobe selector as permanent characters. These identities
        /// are never registered or retained; existing world assignments do not
        /// change. Within the visit an appearance is reused only after the
        /// available visible combinations are exhausted.
        /// </summary>
        public static IReadOnlyList<Assignment> AllocateVisitGroup(
            string scope, int count, string modelId, params SlotConstraint[] constraints)
        {
            if (string.IsNullOrWhiteSpace(scope))
                throw new ArgumentException("A visit group needs a scope.", nameof(scope));
            if (count <= 0 || count > MaximumVisitGroupSize)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (constraints == null) throw new ArgumentNullException(nameof(constraints));
            Prepare();
            var models = new SortedDictionary<string, ModelDefinition>(StringComparer.Ordinal);
            var signature = new StringBuilder();
            foreach (string available in modelId == AnyCatalogModel ? DefaultNpcCatalog.AdultModelIds : new[] { modelId })
            {
                ModelDefinition candidate = ReadModel(available, signature);
                if (modelId != AnyCatalogModel || SupportsConstraints(candidate, constraints)) models.Add(available, candidate);
            }
            if (models.Count == 0) throw new InvalidOperationException("No catalog model supports the visit wardrobe: " + scope);
            string[] catalogModels = new List<string>(models.Keys).ToArray();
            var usage = new Dictionary<string, int>(StringComparer.Ordinal);
            var expandedUsage = new Dictionary<string, int>(StringComparer.Ordinal);
            var modelUsage = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Assignment assigned in assignments)
            {
                modelUsage[assigned.ModelId] = modelUsage.TryGetValue(assigned.ModelId,
                    out int modelUsed) ? modelUsed + 1 : 1;
            }
            string visit = scope + ".visit." + checked(++visitSerial).ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            var visitors = new Assignment[count];
            for (int index = 0; index < count; index++)
                visitors[index] = SelectAppearance(new CharacterDefinition(
                    visit + ".guest." + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    modelId, constraints), models, catalogModels, usage, expandedUsage, modelUsage);
            return Array.AsReadOnly(visitors);
        }

        private static CharacterDefinition[] BuildCharacters()
        {
            var roster = new List<CharacterDefinition>();
            const string model = DefaultNpcCatalog.OrdinaryWorker;
            foreach (string id in FairIds)
                roster.Add(new CharacterDefinition(id, model,
                    new SlotConstraint("apron", new string[] { null }),
                    new SlotConstraint("gloves", null, "gloves.work"),
                    new SlotConstraint("scarf", null, "scarf.warm")));
            for (int i = 0; i < FairVisitorCount; i++)
                roster.Add(new CharacterDefinition(FairVisitorId(i), model,
                    new SlotConstraint("outerwear", "outerwear.everyday", "outerwear.warm"),
                    new SlotConstraint("boots", "boots.everyday", "boots.warm"),
                    new SlotConstraint("headwear", null, "headwear.everyday", "headwear.warm"),
                    new SlotConstraint("apron", new string[] { null }),
                    new SlotConstraint("gloves", null, "gloves.work"),
                    new SlotConstraint("scarf", null, "scarf.warm")));
            for (int i = 0; i < PortIds.Length; i++)
                roster.Add(new CharacterDefinition(PortIds[i], model,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work", "boots.warm"),
                    new SlotConstraint("headwear", i < 2 ? new[] { "headwear.warm" } :
                        new[] { "headwear.everyday", "headwear.work", "headwear.warm" }),
                    new SlotConstraint("gloves", "gloves.work"),
                    new SlotConstraint("scarf", i < 2 ? new[] { "scarf.warm" } : new[] { null, "scarf.warm" }),
                    new SlotConstraint("apron", new string[] { null })));
            foreach (string id in new[] { CanneryPreparation, CanneryRetort })
                roster.Add(new CharacterDefinition(id, model,
                    new SlotConstraint("outerwear", "outerwear.work"), new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", "headwear.work"), new SlotConstraint("gloves", "gloves.work"),
                    new SlotConstraint("scarf", new string[] { null }), new SlotConstraint("apron", "apron.work")));
            roster.Add(new CharacterDefinition(DeliveryDriver, model,
                new SlotConstraint("outerwear", "outerwear.everyday", "outerwear.work"),
                new SlotConstraint("boots", "boots.everyday", "boots.work"),
                new SlotConstraint("scarf", new string[] { null }), new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(VillageStationWorker, model,
                new SlotConstraint("outerwear", "outerwear.warm"), new SlotConstraint("boots", "boots.warm"),
                new SlotConstraint("headwear", "headwear.warm"), new SlotConstraint("scarf", "scarf.warm"),
                new SlotConstraint("gloves", "gloves.work"), new SlotConstraint("apron", new string[] { null })));
            for (int i = 0; i < PedestrianCount; i++)
                roster.Add(IsWomanPedestrian(i)
                    ? new CharacterDefinition(PedestrianId(i), DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes)
                    : new CharacterDefinition(PedestrianId(i), model, WorkerStreetClothes));
            for (int i = 0; i < CombatTestOpponentCount; i++)
                roster.Add(new CharacterDefinition(CombatTestOpponentId(i), model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("gloves", "gloves.work"),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            for (int i = 0; i < StairwellEncounterState.Population; i++)
                roster.Add(new CharacterDefinition(StairwellEnemyId(i), model, false,
                    new SlotConstraint("outerwear", "outerwear.work"), new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", new string[] { null }), new SlotConstraint("gloves", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null }), new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(CombatTestCraneEnemy, model, false,
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", "gloves.work"),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            foreach (string id in new[] { CombatTestRoomEnemy, CombatTestImprintEnemy, CombatTestLongExposureEnemy })
            foreach (int slot in new[] { 0, 3, 4 })
                roster.Add(new CharacterDefinition(slot == 0 ? id : id + "." + slot, model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("gloves", "gloves.work"),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(BarBartender, model,
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", "apron.work")));
            roster.Add(new CharacterDefinition(CityLaundryWorker, model, false,
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", "apron.work")));
            foreach (string id in new[] { CityDogParkStandingOwner, CityDogParkSeatedOwner })
                roster.Add(new CharacterDefinition(id, model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("gloves", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(CityResidentialCourtyardCarrier, model, false,
                new SlotConstraint("outerwear", "outerwear.everyday", "outerwear.work"),
                new SlotConstraint("boots", "boots.everyday", "boots.work"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            // Preserve the complete original allocation order, including the
            // Home balcony's first eight walkers. Additional residents allocate
            // after the existing cast rather than reshuffling its appearances.
            roster.Sort((a, b) =>
            {
                bool addedA = IsAdditionalPedestrian(a.Id);
                bool addedB = IsAdditionalPedestrian(b.Id);
                return addedA != addedB
                    ? (addedA ? 1 : -1)
                    : string.CompareOrdinal(a.Id, b.Id);
            });
            // Append after the complete original cast, including additional walkers.
            roster.Add(new CharacterDefinition(RidgeKioskSeller, model,
                new SlotConstraint("shirt", "shirt.warm"),
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("trousers", "trousers.warm"),
                new SlotConstraint("boots", "boots.warm"),
                new SlotConstraint("headwear", "headwear.warm"),
                new SlotConstraint("gloves", "gloves.work"),
                new SlotConstraint("scarf", "scarf.warm"),
                new SlotConstraint("apron", new string[] { null })));
            // Append after the complete allocated cast: a new shop cannot change existing faces.
            roster.Add(new CharacterDefinition(PawnshopClerk, model,
                new SlotConstraint("shirt", "shirt.work"),
                new SlotConstraint("outerwear", "outerwear.everyday"),
                new SlotConstraint("boots", "boots.everyday"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", "gloves.work"),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            // Append after every existing identity: district kiosks never reshuffle their neighbours.
            roster.Add(new CharacterDefinition(CityResidentialKioskSeller, model,
                new SlotConstraint("outerwear", "outerwear.cardigan"),
                new SlotConstraint("boots", "boots.everyday"),
                new SlotConstraint("headwear", "headwear.work"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", "scarf.warm"),
                new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(CityIndustrialKioskSeller, model,
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", "headwear.everyday"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(CityPigeonKeeper, model,
                new SlotConstraint("shirt", "shirt.warm"),
                new SlotConstraint("trousers", "trousers.work"),
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", "headwear.everyday"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(CityGlassReturnWorker, model, false,
                new SlotConstraint("outerwear", "outerwear.work"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", "apron.work")));
            roster.Add(new CharacterDefinition(CityCobbler, model,
                new SlotConstraint("trousers", "trousers.work"),
                new SlotConstraint("outerwear", "outerwear.cardigan"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", "apron.work")));
            // These looks have no calendar slot and allocate after the entire cast.
            for (int i = 0; i < AmbientAppearancesPerGender; i++)
            {
                roster.Add(new CharacterDefinition(AmbientPedestrianId(i, false), model, WorkerStreetClothes));
                roster.Add(new CharacterDefinition(AmbientPedestrianId(i, true), DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            }
            // Allocated after the ambient looks as well. A fitted coat and
            // the reference stature keep both of his vehicle contacts stable.
            roster.Add(new CharacterDefinition(LastRouteFerryman, model, false,
                new SlotConstraint("outerwear", FerrymanCoatItem),
                new SlotConstraint("shirt", "shirt.work"),
                new SlotConstraint("trousers", "trousers.everyday"),
                new SlotConstraint("boots", "boots.work"),
                new SlotConstraint("headwear", "headwear.everyday"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            // Append after the Ferryman: adding traffic must not change any existing identity.
            for (int i = 0; i < AmbientTrafficRules.CirculatingCapacity; i++) RegisterAmbientDriver(i);
            for (int route = 1; route <= CityBusDirector.MaximumLines; route++)
                for (int slot = 0; slot < CityBusDirector.VehiclesPerLine; slot++)
                    roster.Add(new CharacterDefinition(BusDriverId(route, slot), model, false,
                        new SlotConstraint("outerwear", "outerwear.transit"),
                        new SlotConstraint("shirt", "shirt.everyday"),
                        new SlotConstraint("trousers", "trousers.everyday", "trousers.work", "trousers.warm"),
                        new SlotConstraint("boots", "boots.work"),
                        new SlotConstraint("headwear", "headwear.transit"),
                        new SlotConstraint("gloves", new string[] { null }),
                        new SlotConstraint("scarf", new string[] { null }),
                        new SlotConstraint("apron", new string[] { null })));
            RegisterAmbientDriver(AmbientTrafficRules.CirculatingCapacity);
            RegisterParkPlayer(ParkChessPlayer, "parkKing", "parkChecks", "outerwear.coat");
            RegisterParkPlayer(ParkCheckersPlayer, "parkDisc", "parkSpots", "outerwear.cardigan");
            RegisterCafeMan(MountainRoadCafeCastRole.LonePatron, "outerwear.coat", "headwear.everyday", null);
            RegisterCafeMan(MountainRoadCafeCastRole.PairMan, "outerwear.overshirt", null, null);
            RegisterCafeMan(MountainRoadCafeCastRole.Attendant, null, "headwear.work", "apron.work");
            roster.Add(new CharacterDefinition(CafeCharacterId(MountainRoadCafeCastRole.PairWoman),
                DefaultNpcCatalog.OrdinaryWoman, false,
                new SlotConstraint("outerwear", "outerwear.cardigan"), new SlotConstraint("hair", "hair.braid"),
                new SlotConstraint("scarf", "scarf.warm"), new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("trousers", "trousers.everyday"), new SlotConstraint("boots", "boots.everyday"),
                new SlotConstraint("gloves", new string[] { null })));
            roster.Add(new CharacterDefinition(Severin, model, false,
                new SlotConstraint("shirt", "shirt.warm"), new SlotConstraint("outerwear", new string[] { null }),
                new SlotConstraint("headwear", "headwear.everyday"), new SlotConstraint("apron", "apron.work"),
                new SlotConstraint("gloves", new string[] { null }), new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("boots", "boots.work"), new SlotConstraint("trousers", "trousers.work")));
            roster.Add(new CharacterDefinition(Marta, DefaultNpcCatalog.OrdinaryWoman, false,
                new SlotConstraint("outerwear", "outerwear.cardigan"), new SlotConstraint("hair", "hair.braid"),
                new SlotConstraint("headwear", new string[] { null }), new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null }), new SlotConstraint("shirt", "shirt.everyday"),
                new SlotConstraint("trousers", "trousers.work"), new SlotConstraint("boots", "boots.everyday")));
            for (int i = 0; i < BalconyResidentCount; i++)
                roster.Add(i % 2 == 0
                    ? new CharacterDefinition(BalconyResidentId(i), model, WorkerStreetClothes)
                    : new CharacterDefinition(BalconyResidentId(i), DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            foreach (string id in new[] { CityJanitorFirst, CityJanitorSecond })
                roster.Add(new CharacterDefinition(id, model,
                    new SlotConstraint("outerwear", "outerwear.work"), new SlotConstraint("shirt", "shirt.work"),
                    new SlotConstraint("trousers", "trousers.work"), new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", "headwear.work"), new SlotConstraint("gloves", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null }), new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(AmbientChildId(0), DefaultNpcCatalog.StreetChild, false,
                new SlotConstraint("outfit", "outfit.raincoat")));
            roster.Add(new CharacterDefinition(AmbientChildId(2), DefaultNpcCatalog.StreetChild, false,
                new SlotConstraint("outfit", "outfit.quilted")));
            roster.Add(new CharacterDefinition(AmbientChildId(4), DefaultNpcCatalog.StreetChild, false,
                new SlotConstraint("outfit", "outfit.vest")));
            roster.Add(new CharacterDefinition(AmbientChildId(1), DefaultNpcCatalog.StreetGirl, false,
                new SlotConstraint("outfit", "outfit.bobjacket")));
            roster.Add(new CharacterDefinition(AmbientChildId(3), DefaultNpcCatalog.StreetGirl, false,
                new SlotConstraint("outfit", "outfit.braidedcoat")));
            roster.Add(new CharacterDefinition(AmbientChildId(5), DefaultNpcCatalog.StreetGirl, false,
                new SlotConstraint("outfit", "outfit.biboveralls")));
            roster.Add(new CharacterDefinition(CourtDoorResident, model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition(CourtDoorNeighbour, DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            for (int slot = 0; slot < 4; slot++)
                roster.Add(new CharacterDefinition(MotelGuestId(slot), model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition(MotelHousekeeper, DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            roster.Add(new CharacterDefinition(RidgeCellarKeeper, model, false,
                new SlotConstraint("outerwear", "outerwear.work", "outerwear.everyday"),
                new SlotConstraint("boots", "boots.work", "boots.everyday"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
            foreach (string id in new[] { CityHallGuardLeft, CityHallGuardRight })
                roster.Add(new CharacterDefinition(id, model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", "headwear.work", "headwear.everyday"),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            for (int i = 0; i < CityEastWatchPlan.Count; i++)
                roster.Add(new CharacterDefinition(EastWatchId(i), model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", "headwear.work"),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            for (int i = 0; i < CityMilitaryDuty.MaximumSoldiers + CityWatchPlan.TowerSlots; i++)
            {
                int tower = i - CityMilitaryDuty.MaximumSoldiers;
                roster.Add(new CharacterDefinition(tower < 0 ? CityMilitaryId(i) : CityTowerId(tower), model, false,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("headwear", "headwear.work"),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            }
            // Dream passengers allocate last, after all waking-world identities.
            roster.Add(new CharacterDefinition(DreamCabinDrinker, model, false,
                new SlotConstraint("shirt", "shirt.everyday"), new SlotConstraint("outerwear", "outerwear.overshirt"),
                new SlotConstraint("apron", new string[] { null }), new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("headwear", new string[] { null }), new SlotConstraint("scarf", new string[] { null })));
            foreach (string id in new[] { DreamCabinPartner, DreamCabinToast })
                roster.Add(new CharacterDefinition(id, DefaultNpcCatalog.OrdinaryWoman, false,
                    new SlotConstraint("hair", id == DreamCabinPartner ? "hair.loose" : "hair.ponytail"),
                    new SlotConstraint("outerwear", id == DreamCabinPartner ? null : "outerwear.cardigan"),
                    new SlotConstraint("gloves", new string[] { null }), new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null })));
            // Allocate after the established population so a new street role cannot redraw it.
            foreach (string id in new[] { "city.facade.line.0", "city.facade.line.1", "city.street.groceries",
                "city.street.table.1", "city.street.dog", "city.street.coins", "city.street.quay.1" })
                roster.Add(new CharacterDefinition(id, DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            foreach (string id in new[] { "city.facade.rail.0", "city.facade.rail.1", "parking.residential.driver",
                "parking.industrial.driver", "city.street.chair.0", "city.street.chair.1", "city.street.table.0",
                "city.street.rug.0", "city.street.rug.1", "city.street.garage", "city.street.salvage", "city.street.quay.0" })
                roster.Add(new CharacterDefinition(id, model, WorkerStreetClothes));
            foreach (string id in new[] { "city.facade.machinist", "city.street.cart" })
                roster.Add(new CharacterDefinition(id, model,
                    new SlotConstraint("outerwear", "outerwear.work"),
                    new SlotConstraint("boots", "boots.work"),
                    new SlotConstraint("apron", new string[] { null })));
            foreach (string role in new[] { "weststeps", "returns", "shoes", "watcher" })
                roster.Add(new CharacterDefinition("city.street." + role, DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            foreach (string role in new[] { "eaststeps", "cellar", "garage.neighbour",
                "works.DryWarehouse", "works.ColdStorage", "works.RepairWorkshop", "works.PackagingWorkshop",
                "works.Return", "works.BoilerHouse", "works.CompressorHouse", "works.RepairGarage" })
                roster.Add(new CharacterDefinition("city.street." + role, model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition("city.street.stool", model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition("city.street.linen", DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            RegisterArchGuest(ArchHost, "warm", null, null);
            RegisterArchGuest(ArchProfessor, "overshirt", "scarf.warm", null);
            RegisterArchGuest(ArchSleeper, "work", null, "gloves.work");
            RegisterArchGuest(ArchListener, "coat", "scarf.warm", null);
            RegisterArchGuest(ArchConductor, "everyday", null, null);
            RegisterArchGuest(ArchTailor, "cardigan", null, null);
            RegisterArchGuest(ArchRelief, "work", "scarf.warm", null);
            RegisterCleric(ChurchPreacher, "vestment.chasuble");
            string[] choirOutfits = { "vest", "bobjacket", "quilted", "braidedcoat", "raincoat", "biboveralls" };
            for (int i = 0; i < ChurchChoirCount; ++i)
                roster.Add(new CharacterDefinition(ChurchChoirId(i),
                    i % 2 == 0 ? DefaultNpcCatalog.StreetChild : DefaultNpcCatalog.StreetGirl, false,
                    new SlotConstraint("outfit", "outfit." + choirOutfits[i]),
                    new SlotConstraint("vestment", "vestment.choir")));
            for (int i = 0; i < ParishionerCount; ++i)
                roster.Add(new CharacterDefinition(ParishionerId(i),
                    i % 3 == 1 || i == 2 || i == 6 || i == 11 ? model : DefaultNpcCatalog.OrdinaryWoman,
                    new SlotConstraint("outerwear", null, "outerwear.cardigan", "outerwear.everyday"),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("gloves", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));
            roster.Add(new CharacterDefinition(TheaterKeeper, model, false,
                new SlotConstraint("shirt", "shirt.everyday"),
                new SlotConstraint("trousers", "trousers.everyday"),
                new SlotConstraint("boots", "boots.everyday"),
                new SlotConstraint("outerwear", new string[] { null }),
                new SlotConstraint("headwear", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null }),
                new SlotConstraint("gloves", new string[] { null })));
            for (int i = 0; i < TheaterSeatCount; ++i)
                roster.Add(TheaterGuestFemale(i)
                    ? new CharacterDefinition(TheaterGuest(i), DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes)
                    : new CharacterDefinition(TheaterGuest(i), model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition(SchoolCaretaker, model, WorkerStreetClothes));
            roster.Add(new CharacterDefinition(SchoolTeacher, DefaultNpcCatalog.OrdinaryWoman, WomanStreetClothes));
            SlotConstraint[] office =
            {
                new("outerwear", null, "outerwear.cardigan", "outerwear.everyday"),
                new("headwear", new string[] { null }), new("scarf", new string[] { null }),
                new("gloves", new string[] { null })
            };
            var men = new List<SlotConstraint>(office) { new("apron", new string[] { null }) }.ToArray();
            for (int i = 0; i < 41; ++i)
                roster.Add(HallWoman(i)
                    ? new CharacterDefinition(HallId(i), DefaultNpcCatalog.OrdinaryWoman, i < 30 ? office : WomanStreetClothes)
                    : new CharacterDefinition(HallId(i), model, i < 30 ? men : WorkerStreetClothes));
            return roster.ToArray();

            void RegisterCleric(string id, string vestment) =>
                roster.Add(new CharacterDefinition(id, model, false,
                    new SlotConstraint("vestment", vestment),
                    new SlotConstraint("shirt", "shirt.everyday"),
                    new SlotConstraint("trousers", "trousers.everyday"),
                    new SlotConstraint("boots", "boots.everyday"),
                    new SlotConstraint("outerwear", new string[] { null }),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("scarf", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null }),
                    new SlotConstraint("gloves", new string[] { null })));

            void RegisterArchGuest(string id, string coat, string scarf, string gloves) =>
                roster.Add(new CharacterDefinition(id, model,
                    id != ArchHost && id != ArchProfessor && id != ArchSleeper,
                    new SlotConstraint("outerwear", "outerwear." + coat),
                    new SlotConstraint("headwear", new string[] { null }),
                    new SlotConstraint("scarf", new[] { scarf }), new SlotConstraint("apron", new string[] { null }),
                    new SlotConstraint("boots", "boots.warm", "boots.work"),
                    new SlotConstraint("gloves", new[] { gloves })));

            void RegisterCafeMan(MountainRoadCafeCastRole role, string coat, string hat, string apron) =>
                roster.Add(new CharacterDefinition(CafeCharacterId(role), model, false,
                    new SlotConstraint("outerwear", new[] { coat }), new SlotConstraint("headwear", new[] { hat }),
                    new SlotConstraint("scarf", new string[] { null }), new SlotConstraint("apron", new[] { apron }),
                    new SlotConstraint("gloves", new string[] { null }), new SlotConstraint("shirt", "shirt.work"),
                    new SlotConstraint("trousers", "trousers.everyday"), new SlotConstraint("boots", "boots.work")));

            void RegisterParkPlayer(string id, string hat, string scarf, string coat) =>
                roster.Add(new CharacterDefinition(id, model, false,
                    new SlotConstraint("headwear", "headwear." + hat),
                    new SlotConstraint("scarf", "scarf." + scarf),
                    new SlotConstraint("outerwear", coat),
                    new SlotConstraint("boots", "boots.everyday"),
                    new SlotConstraint("shirt", "shirt.warm"),
                    new SlotConstraint("trousers", "trousers.everyday"),
                    new SlotConstraint("gloves", new string[] { null }),
                    new SlotConstraint("apron", new string[] { null })));

            void RegisterAmbientDriver(int index) => roster.Add(new CharacterDefinition(AmbientDriverId(index), model, false,
                new SlotConstraint("outerwear", "outerwear.work", "outerwear.everyday"),
                new SlotConstraint("boots", "boots.work", "boots.everyday"),
                new SlotConstraint("headwear", null, "headwear.everyday"),
                new SlotConstraint("gloves", new string[] { null }),
                new SlotConstraint("scarf", new string[] { null }),
                new SlotConstraint("apron", new string[] { null })));
        }

        private static bool IsAdditionalPedestrian(string characterId)
        {
            return characterId.StartsWith(PedestrianIdPrefix, StringComparison.Ordinal) &&
                int.TryParse(characterId.Substring(PedestrianIdPrefix.Length),
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int index) &&
                index >= OriginalPedestrianCount;
        }

        public static CharacterDefinition GetCharacter(string characterId)
        {
            foreach (CharacterDefinition character in Characters)
                if (character.Id == characterId) return character;
            throw new ArgumentException("Unknown default NPC character: " + characterId + ". Register its stable identity and appearance constraints.", nameof(characterId));
        }

        /// <summary>Refreshes on catalog/coverage changes; scene load order never participates.</summary>
        public static void Prepare()
        {
            var models = new SortedDictionary<string, ModelDefinition>(StringComparer.Ordinal);
            var signature = new StringBuilder();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (CharacterDefinition character in Characters)
            {
                if (string.IsNullOrWhiteSpace(character.Id) || !identities.Add(character.Id))
                    throw new InvalidOperationException("Default NPC character IDs must be unique.");
                // A free choice ranges over the whole catalog, so every model is
                // read and every model's authored bindings enter the signature.
                foreach (string modelId in character.UsesAnyCatalogModel ? DefaultNpcCatalog.AdultModelIds : new[] { character.ModelId })
                {
                    string key = DefaultNpcCatalog.WardrobeKey(modelId, character.Id);
                    if (!models.ContainsKey(key)) models.Add(key, ReadModel(key, signature));
                }
                signature.Append(character.Id).Append(':').Append(character.ModelId ?? "<any>")
                    .Append(character.UsesRandomBody ? ":body;" : ":authored;");
                foreach (SlotConstraint slot in character.Slots)
                {
                    signature.Append(slot.Slot).Append('=');
                    foreach (string id in slot.AllowedItemIds) signature.Append(id ?? "<none>").Append(',');
                }
            }
            string catalog = signature.ToString();
            if (catalog == cachedCatalog && assignments != null) return;
            var next = new Assignment[Characters.Count];
            var usage = new Dictionary<string, int>(StringComparer.Ordinal);
            var expandedUsage = new Dictionary<string, int>(StringComparer.Ordinal);
            var modelUsage = new Dictionary<string, int>(StringComparer.Ordinal);
            string[] catalogModels = new List<string>(DefaultNpcCatalog.AdultModelIds).ToArray();
            // Reserve the earlier street tuples in their original order. A
            // converted slot otherwise releases a tuple to a later man and
            // can change the look of another resident or a named character.
            int permanentCount = 0;
            while (permanentCount < Characters.Count &&
                   Characters[permanentCount].Id != AmbientPedestrianId(0, false))
                permanentCount++;
            for (int i = 0; i < permanentCount; i++)
            {
                CharacterDefinition character = Characters[i];
                CharacterDefinition baseline = IsConvertedStreetSlot(character)
                    ? new CharacterDefinition(character.Id, DefaultNpcCatalog.OrdinaryWorker, WorkerStreetClothes)
                    : character;
                next[i] = SelectAppearance(baseline, models, catalogModels, usage, expandedUsage, modelUsage);
            }
            for (int i = 0; i < permanentCount; i++)
                if (IsConvertedStreetSlot(Characters[i]))
                    next[i] = SelectAppearance(Characters[i], models, catalogModels, usage, expandedUsage, modelUsage);
            for (int i = permanentCount; i < Characters.Count; i++)
                next[i] = SelectAppearance(Characters[i], models, catalogModels, usage, expandedUsage, modelUsage);
            // Allocate after wardrobe selection so no existing draw can move.
            CityRolePortrait.AssignContours(next);
            var usedFeatures = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var assignment in next)
                if (assignment.ModelId == DefaultNpcCatalog.OrdinaryWoman)
                    assignment.WomanFeatures = ChooseWomanFeatures(assignment.CharacterId, usedFeatures);
            assignments = Array.AsReadOnly(next); cachedCatalog = catalog;
        }

        private static bool IsConvertedStreetSlot(CharacterDefinition character) =>
            character.ModelId == DefaultNpcCatalog.OrdinaryWoman && character.Id.StartsWith(PedestrianIdPrefix, StringComparison.Ordinal);

        private static bool AllowsMissingSlot(SlotConstraint slot) =>
            slot.AllowedItemIds.Count == 1 && slot.AllowedItemIds[0] == null;

        private static bool SupportsConstraints(ModelDefinition model, SlotConstraint[] constraints)
        {
            foreach (SlotConstraint slot in constraints)
            {
                if (!model.Slots.TryGetValue(slot.Slot, out string[] choices))
                {
                    if (!AllowsMissingSlot(slot)) return false;
                    continue;
                }
                foreach (string id in slot.AllowedItemIds)
                    if (id != null && Array.IndexOf(choices, id) < 0) return false;
            }
            return true;
        }

        private static Assignment SelectAppearance(CharacterDefinition character,
            IDictionary<string, ModelDefinition> models, string[] catalogModels,
            IDictionary<string, int> usage, IDictionary<string, int> expandedUsage, IDictionary<string, int> modelUsage)
        {
            // The model is the first choice and follows the same rule as the
            // rest: an unused catalog model first, then the least used one, so
            // a second model splits the pavement instead of waiting its turn.
            string modelId = character.UsesAnyCatalogModel
                ? DefaultNpcAppearanceSelection.Choose(character.Id, new[] { catalogModels }, choice => choice[0], modelUsage)[0]
                : character.ModelId;
            ModelDefinition model = models[DefaultNpcCatalog.WardrobeKey(modelId, character.Id)];
            bool transit = character.Id.StartsWith(BusDriverIdPrefix, StringComparison.Ordinal);
            bool parkPlayer = character.Id == ParkChessPlayer || character.Id == ParkCheckersPlayer;
            string[] faces = character.Id.StartsWith(ChurchChoirPrefix, StringComparison.Ordinal)
                ? new[] { character.Id }
                : character.Id.StartsWith(AmbientChildPrefix, StringComparison.Ordinal)
                ? new[] { "street-child-" + character.Id.Substring(AmbientChildPrefix.Length) }
                : character.Id.StartsWith(AmbientGirlPrefix, StringComparison.Ordinal)
                ? new[] { "street-girl-" + character.Id.Substring(AmbientGirlPrefix.Length) }
                : parkPlayer ? new[] { character.Id == ParkChessPlayer ? "face-02" : "face-03" } :
                transit ? model.TransitFaces : model.Faces;
            bool gray = character.Id == ChurchPreacher || parkPlayer || character.Id == Severin || character.Id == Marta ||
                character.Id.StartsWith(ArchPrefix, StringComparison.Ordinal);
            var dimensions = new List<string[]> { faces, gray ? new[] { "gray" } : model.HairColors };
            int outerwearDimension = -1;
            var addedOuterwear = new List<string>();
            var constraints = new Dictionary<string, SlotConstraint>(StringComparer.Ordinal);
            foreach (SlotConstraint slot in character.Slots)
            {
                if ((!model.Slots.ContainsKey(slot.Slot) && !AllowsMissingSlot(slot)) || constraints.ContainsKey(slot.Slot))
                    throw new InvalidOperationException("Character constraints must name unique authored slots: " + character.Id);
                constraints.Add(slot.Slot, slot);
            }
            foreach (var slot in model.Slots)
            {
                string[] choices = slot.Value;
                if (constraints.TryGetValue(slot.Key, out SlotConstraint constraint))
                {
                    var allowed = new SortedSet<string>(StringComparer.Ordinal);
                    foreach (string id in constraint.AllowedItemIds)
                    {
                        if (id != null && Array.IndexOf(slot.Value, id) < 0)
                            throw new InvalidOperationException("Character allows an unauthored item: " + character.Id + "/" + id);
                        allowed.Add(id ?? string.Empty);
                    }
                    choices = new List<string>(allowed).ToArray();
                }
                else if (modelId == DefaultNpcCatalog.OrdinaryWorker)
                {
                    if (slot.Key == "outerwear")
                        choices = Array.FindAll(choices, id => id != FerrymanCoatItem && id != "outerwear.transit");
                    if (slot.Key == "headwear")
                        choices = Array.FindAll(choices, id => id != "headwear.transit" && !IsParkWardrobeItem(id));
                    if (slot.Key == "scarf")
                        choices = Array.FindAll(choices, id => !IsParkWardrobeItem(id));
                }
                if (modelId == DefaultNpcCatalog.OrdinaryWorker && slot.Key == "outerwear")
                {
                    outerwearDimension = dimensions.Count;
                    var baseline = new List<string>();
                    foreach (string id in choices)
                        if (IsAddedOuterwear(id)) addedOuterwear.Add(id);
                        else baseline.Add(id);
                    // Preserve the original mixed-radix space. An explicitly
                    // new-only role has no historical outfit to retain.
                    if (baseline.Count > 0) choices = baseline.ToArray();
                    else addedOuterwear.Clear();
                }
                dimensions.Add(choices);
            }
            string Visible(string[] candidate) => VisibleSignature(modelId, model, candidate);
            string[] chosen = DefaultNpcAppearanceSelection.Choose(character.Id, dimensions, Visible, usage);
            if (addedOuterwear.Count > 0)
            {
                // A separate channel may replace only this top. Its usage map
                // never changes the historical allocation of later identities.
                var candidates = new List<string> { chosen[outerwearDimension] };
                candidates.AddRange(addedOuterwear);
                int start = DefaultNpcAppearanceSelection.Index(character.Id, "outerwear-expansion", candidates.Count);
                string best = null;
                int bestCount = int.MaxValue;
                for (int offset = 0; offset < candidates.Count; offset++)
                {
                    chosen[outerwearDimension] = candidates[(start + offset) % candidates.Count];
                    string signature = Visible(chosen);
                    int used = expandedUsage.TryGetValue(signature, out int count) ? count : 0;
                    if (used >= bestCount) continue;
                    best = chosen[outerwearDimension]; bestCount = used;
                    if (used == 0) break;
                }
                chosen[outerwearDimension] = best;
            }
            string finalSignature = Visible(chosen);
            expandedUsage[finalSignature] = expandedUsage.TryGetValue(finalSignature, out int finalCount) ? finalCount + 1 : 1;
            var equipped = new List<string>();
            for (int i = 2; i < chosen.Length; i++) if (!string.IsNullOrEmpty(chosen[i])) equipped.Add(chosen[i]);
            return new Assignment(character, modelId, chosen[0], chosen[1], equipped.ToArray(), finalSignature,
                model.ReferenceHeightCm, model.MinHeightCm, model.MaxHeightCm);
        }

        internal static bool IsParkWardrobeItem(string id) => id.StartsWith("headwear.park", StringComparison.Ordinal) ||
            id.StartsWith("scarf.park", StringComparison.Ordinal);

        private static bool IsAddedOuterwear(string id) => id == "outerwear.cardigan" || id == "outerwear.coat" || id == "outerwear.overshirt";

        private static ModelDefinition ReadModel(string modelId, StringBuilder signature)
        {
            GameObject prefab = DefaultNpcCatalog.GetWardrobePrefab(modelId);
            var wardrobe = prefab.GetComponent<NpcWardrobe>();
            var appearance = prefab.GetComponent<DefaultNpcAppearance>();
            var bodyShape = prefab.GetComponent<DefaultNpcBodyShape>();
            if (wardrobe == null || !wardrobe.IsModular || appearance == null || appearance.Faces.Count == 0 || bodyShape == null)
                throw new InvalidOperationException("A population model requires modular clothing, face and body-shape bindings: " + modelId);
            wardrobe.ValidateBindings();
            bodyShape.ValidateBindings();
            var model = new ModelDefinition
            {
                ReferenceHeightCm = Mathf.RoundToInt(bodyShape.ReferenceHeightMetres * 100f),
                MinHeightCm = bodyShape.MinHeightCm,
                MaxHeightCm = bodyShape.MaxHeightCm
            };
            signature.Append(modelId).Append(':').Append(model.ReferenceHeightCm)
                .Append('/').Append(model.MinHeightCm).Append('/').Append(model.MaxHeightCm).Append(';');
            var faces = new SortedSet<string>(StringComparer.Ordinal);
            var transitFaces = new SortedSet<string>(StringComparer.Ordinal);
            var faceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (DefaultNpcAppearance.FaceBinding face in appearance.Faces)
            {
                if (face == null || string.IsNullOrWhiteSpace(face.Id) || face.Atlas == null || !faceIds.Add(face.Id))
                    throw new InvalidOperationException("Population faces require unique IDs and atlases: " + modelId);
                (face.TransitOnly ? transitFaces : faces).Add(face.Id);
            }
            model.Faces = new List<string>(faces).ToArray();
            model.TransitFaces = new List<string>(transitFaces).ToArray();
            var hairColors = new SortedSet<string>(StringComparer.Ordinal);
            foreach (DefaultNpcAppearance.HairColorBinding hair in appearance.HairColors)
            {
                if (hair == null || string.IsNullOrWhiteSpace(hair.Id) || !hairColors.Add(hair.Id))
                    throw new InvalidOperationException("Population hair colors require unique IDs: " + modelId);
            }
            if (hairColors.Count == 0) throw new InvalidOperationException("Population model has no hair colors: " + modelId);
            model.HairColors = new List<string>(hairColors).ToArray();
            signature.Append(modelId).Append(':').Append(string.Join(",", model.Faces)).Append('/')
                .Append(string.Join(",", model.TransitFaces)).Append('/')
                .Append(string.Join(",", model.HairColors)).Append(';');
            var slots = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (NpcWardrobe.ItemBinding item in wardrobe.Items)
            {
                model.Items.Add(item.Id, item);
                if (!slots.TryGetValue(item.Slot, out List<string> choices)) slots.Add(item.Slot, choices = new List<string>());
                choices.Add(item.Id);
            }
            foreach (var slot in slots)
            {
                slot.Value.Sort(StringComparer.Ordinal); model.Slots.Add(slot.Key, slot.Value.ToArray());
                foreach (string id in slot.Value)
                {
                    NpcWardrobe.ItemBinding item = model.Items[id];
                    signature.Append(slot.Key).Append(':').Append(id).Append('=');
                    foreach (NpcWardrobe.GarmentBinding part in item.Parts) signature.Append(RendererPath(part.Renderer, prefab.transform)).Append(',');
                    signature.Append('>');
                    foreach (Renderer covered in item.CoveredRenderers) signature.Append(RendererPath(covered, prefab.transform)).Append(',');
                    signature.Append(';');
                }
            }
            model.HasHairStyles = model.Slots.ContainsKey(NpcWardrobe.HairStyleSlot);
            return model;
        }

        private static string RendererPath(Renderer renderer, Transform root)
        {
            string path = renderer.name;
            for (Transform parent = renderer.transform.parent; parent != null && parent != root; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }

        private static string VisibleSignature(string modelId, ModelDefinition model, string[] candidate)
        {
            var covered = new HashSet<Renderer>();
            for (int i = 2; i < candidate.Length; i++)
                if (!string.IsNullOrEmpty(candidate[i]))
                    foreach (Renderer renderer in model.Items[candidate[i]].CoveredRenderers) covered.Add(renderer);
            var signature = new StringBuilder(modelId).Append('|').Append(candidate[0]);
            if (!model.HasHairStyles) signature.Append('|').Append(candidate[1]);
            bool visibleHair = false;
            for (int i = 2; i < candidate.Length; i++)
            {
                if (string.IsNullOrEmpty(candidate[i])) continue;
                NpcWardrobe.ItemBinding item = model.Items[candidate[i]];
                foreach (NpcWardrobe.GarmentBinding part in item.Parts)
                    if (!covered.Contains(part.Renderer))
                    {
                        signature.Append('|').Append(item.Id);
                        visibleHair |= item.Slot == NpcWardrobe.HairStyleSlot;
                        break;
                    }
            }
            if (model.HasHairStyles && visibleHair) signature.Append('|').Append(candidate[1]);
            return signature.ToString();
        }

        // Runtime wardrobes are instances. The authored catalogue is constant for
        // one Play session, including additive districts and pooled arrivals.
        // Keep authoring queries and explicit Prepare() calls fully validating.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPopulation()
        {
            assignments = null;
            cachedCatalog = null;
        }

        public static IReadOnlyList<Assignment> GetAssignments()
        {
            if (assignments == null || !Application.isPlaying) Prepare();
            return assignments;
        }

        public static Assignment GetAssignment(string characterId)
        {
            GetCharacter(characterId);
            var population = GetAssignments();
            for (int i = 0; i < population.Count; i++)
                if (population[i].CharacterId == characterId) return population[i];
            throw new InvalidOperationException("A registered default NPC has no assignment: " + characterId);
        }

        public static void Apply(VillageResidentPresentation actor, string characterId)
            => Apply(actor, GetAssignment(characterId));

        public static void Apply(VillageResidentPresentation actor, Assignment assignment)
        {
            if (actor == null) throw new ArgumentNullException(nameof(actor));
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));
            var appearance = actor.GetComponent<DefaultNpcAppearance>();
            if (appearance == null) throw new InvalidOperationException("The default NPC has no appearance owner.");
            var bodyShape = actor.GetComponent<DefaultNpcBodyShape>();
            if (bodyShape == null) throw new InvalidOperationException("The default NPC has no body-shape owner.");
            var wardrobe = actor.GetComponent<NpcWardrobe>();
            wardrobe.SetGarmentDyes(assignment.CharacterId switch
            {
                CityLaundryWorker => CityLaundryController.Dyes,
                CityGlassReturnWorker => BarPromenade.CityGlassReturnWorker.Dyes,
                BarBartender => BarBartenderFittings.Dyes,
                PawnshopClerk => PawnshopClerkPresentation.Dyes,
                RidgeKioskSeller => RidgeSellerWinter.Dyes,
                CityPigeonKeeper => BarPromenade.CityPigeonKeeper.Dyes,
                CityCobbler => CityCobblerWorker.Dyes,
                LastRouteFerryman => LastRouteFerrymanPortrait.Dyes,
                Severin => CarpenterDyes, Marta => SeamstressDyes,
                CityJanitorFirst or CityJanitorSecond => JanitorDyes,
                _ => ArchDyes.TryGetValue(assignment.CharacterId, out var dyes) ? dyes : assignment.Portrait?.Dyes
            });
            appearance.ApplySelection(assignment.CharacterId, assignment.FaceId, assignment.HairColorId, assignment.ItemIds,
                assignment.WomanFeatures);
            if (assignment.ModelId == DefaultNpcCatalog.OrdinaryWoman)
                actor.SetPortraitBlink(appearance, DefaultNpcAppearanceSelection.Index(assignment.CharacterId, "blink", 1000) * .001f);
            if (assignment.Portrait != null && !appearance.HasPortrait)
            {
                assignment.Portrait.Fit(actor, appearance, wardrobe, assignment.PortraitWeights);
                if (assignment.CharacterId != ArchSleeper && !assignment.CharacterId.StartsWith(BusDriverIdPrefix, StringComparison.Ordinal))
                    actor.SetPortraitBlink(appearance, DefaultNpcAppearanceSelection.Index(assignment.CharacterId, "blink", 1000) * .001f);
            }
            actor.SelectPosture(assignment.Posture, assignment.BreathPhase, assignment.Gait,
                assignment.HeightCm, assignment.Build, assignment.Breadth);
            if (assignment.UsesRandomBody || assignment.CharacterId == CityLaundryWorker)
                bodyShape.Apply(assignment.HeightCm, assignment.Build, assignment.Breadth);
            else bodyShape.PreserveAuthoredAnatomy();
        }
    }
}
