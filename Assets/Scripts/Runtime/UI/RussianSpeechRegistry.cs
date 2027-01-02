using System;
using System.Collections.Generic;
using Npcs = BarPromenade.DefaultNpcPopulation;

namespace BarPromenade
{
    // Only constructed by the lab. A key may belong to several different speakers.
    internal sealed class RussianSpeechRegistry
    {
        internal sealed class Role
        {
            internal readonly string Id, Name, Group;
            internal readonly bool Female;
            internal readonly List<string> Keys = new();

            internal Role(string id, string name, string group, bool female)
            {
                Id = id;
                Name = name;
                Group = group;
                Female = female;
            }

            internal Role Add(params string[] keys)
            {
                foreach (string key in keys)
                    if (!Keys.Contains(key)) Keys.Add(key);
                return this;
            }
        }

        internal readonly List<List<Role>> Groups = new();
        internal readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal);
        internal int RoleCount { get; private set; }
        internal int PairCount { get; private set; }
        private readonly Role hero;

        internal RussianSpeechRegistry()
        {
            var ru = LocalizationService.ReadRussianCatalog();
            void Family(Role role, string prefix)
            {
                foreach (string key in ru.Keys)
                    if (key.StartsWith(prefix, StringComparison.Ordinal)) role.Add(key);
            }

            const string main = "Основные";
            hero = Register(main, "hero", "Главный герой").Add(HeroMutterLines.UnsteadyLineKeys)
                .Add(HeroMutterLines.VeryDrunkLineKeys).Add("pawnshop.pistol.empty", "pawnshop.argument.ambrosia");
            Family(hero, "pawnshop.pistol.remark.");
            Register(main, "mothers_house.mother", "Мать", true)
                .Add(MothersHouseMotherQuips.GreetingLineKey, MothersHouseMotherQuips.RequestLineKey)
                .Add(MothersHouseMotherQuips.LineKeys);
            var driver = Register(main, Npcs.LastRouteFerryman, "Перевозчик")
                .Add(LastRouteFerrymanQuips.LineKeys).Add(LastRouteFerrymanQuips.MountainLineKeys)
                .Add(LastRouteFerrymanQuips.RefusalLineKey, LastRouteRideController.RadioReactionKey,
                    LastRouteRideController.GloveboxReactionKey);
            Family(driver, "lastroute.ride.quip.");

            const string city = "Город";
            var clerk = Register(city, Npcs.PawnshopClerk, "Ломбардист")
                .Add("pawnshop.argument.shout", "pawnshop.argument.out");
            Dialogue(PawnshopArgument.Exchange, clerk);
            Family(Register(city, Npcs.TheaterKeeper, ru["npc.name.theater_keeper"]), "theater.");
            Family(Register(city, Npcs.CityPigeonKeeper, "Голубятник"), "city.pigeon_keeper.line.");
            Register(city, CemeteryEngraver.Role, "Гравёрша", true).Add(CemeteryEngraver.Lines).Add("encore.engraver");
            Register(city, "cemetery.watchman", "Сторож кладбища").Add(CemeteryWatchmanQuips.LineKeys)
                .Add(CemeteryWatchmanInteraction.AcceptedFeedbackKey, CemeteryWatchmanInteraction.DeclinedFeedbackKey,
                    CemeteryWatchmanInteraction.PaidFeedbackKey);
            Register(city, "seacoast.fisherman", "Рыбак").Add(SeacoastFishermanQuips.LineKeys);
            Family(Register(city, Npcs.ParkChessPlayer, "Шахматист").Add(ParkQuarrelTaunts.ChessLineKeys), "park.board.chess.");
            Family(Register(city, Npcs.ParkCheckersPlayer, "Шашист").Add(ParkQuarrelTaunts.CheckersLineKeys), "park.board.checkers.");

            var preacher = Register("Церковь", Npcs.ChurchPreacher, "Проповедник");
            Family(preacher, "church.noon.");
            Family(preacher, "church.evening.");
            Dialogue(ChurchConfessionInteraction.Conversation, Register("Церковь", Npcs.ChurchConfessor, "Духовник"));

            Bar();
            Port();
            Factory();
            var guards = new[] { Register("Восточный пост", Npcs.EastWatchId(0), "Старший"),
                Register("Восточный пост", Npcs.EastWatchId(1), "Младший") };
            Family(guards[0], "city.east.guard.senior.reply.");
            Family(guards[1], "city.east.guard.junior.reply.");
            for (int i = 0; i < CityEastGuardController.PairCount; i++)
            {
                int first = CityEastGuardController.FirstSpeaker(i);
                guards[first].Add(CityEastGuardController.PairKey(i, false));
                guards[1 - first].Add(CityEastGuardController.PairKey(i, true));
            }
            Shelter();
            Kiosk();
            for (int i = 0; i < 4; i++)
                Family(Register("Мотель", Npcs.MotelGuestId(i), "Постоялец " + (i + 1)), "motel.court.");

            const string cafe = "Горное кафе";
            Register(cafe, Npcs.CafeCharacterId(MountainRoadCafeCastRole.LonePatron), "Муж")
                .Add(MountainRoadCafeConversationLines.LonePatronLineKeys);
            Register(cafe, Npcs.CafeCharacterId(MountainRoadCafeCastRole.PairWoman), "Жена", true)
                .Add(MountainRoadCafeConversationLines.PairWomanLineKeys);
            Register(cafe, Npcs.CafeCharacterId(MountainRoadCafeCastRole.PairMan), "Сосед")
                .Add(MountainRoadCafeConversationLines.PairManLineKeys);

            string[] people = { "station-worker", "wood-woman", "repair-neighbor", "sewing-woman", "snow-neighbor", "basket-visitor" };
            string[] jobs = { "station", "wood", "repair", "sewing", "snow", "visitor" };
            for (int i = 0; i < people.Length; i++)
                Family(Register("Деревня", "village." + people[i], ru["village.resident." + people[i] + ".name"], i % 2 == 1),
                    "village.life." + jobs[i] + ".");

            for (int i = 0; i < Npcs.PedestrianCount; i++)
            {
                bool woman = Npcs.IsWomanPedestrian(i);
                Register("Жители", Npcs.PedestrianId(i), (woman ? "Жительница " : "Житель ") + i.ToString("D2"), woman)
                    .Add(CityPedestrianInsultLines.LineKeys);
            }
            foreach (bool woman in new[] { false, true })
                for (int i = 0; i < Npcs.AmbientAppearancesPerGender; i++)
                    Register("Прохожие", Npcs.AmbientPedestrianId(i, woman),
                        (woman ? "Прохожая " : "Прохожий ") + i.ToString("D2"), woman).Add(CityPedestrianInsultLines.LineKeys);

            Register("Партер", Npcs.TheaterGuest(4), "Зритель у прохода").Add("encore.bravo", "encore.performance");
            Register("Партер", Npcs.TheaterGuest(11), "Зрительница", true).Add("encore.bis", "encore.expression", "encore.believe");
            Register("Партер", Npcs.TheaterGuest(17), "Зритель в первом ряду").Add("encore.bravo", "encore.bis", "encore.acting");

            Family(Register("Городское радио", "broadcast.f", "Диктор", true), "broadcast.f.");
            Family(Register("Городское радио", "broadcast.m", "Дежурный"), "broadcast.m.");
            Register("Новогодний огонёк", NewYearScript.Guest, "Поля", true);

            const string hall = "Управление";
            Family(hero, "hall.say.hero.");
            Family(Register(hall, Npcs.HallClerk, "Справочная", true), "hall.say.counter.");
            for (int i = 0; i < CityHallInquiry.Names.Length; ++i)
                Family(Register(hall, Npcs.HallId(i), CityHallInquiry.Names[i], Npcs.HallWoman(i)), "hall.say." + i + ".");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in Groups)
            foreach (Role role in group)
            {
                int actor = Array.IndexOf(NewYearScript.Roles, role.Id);
                if (actor >= 0)
                    foreach (var section in NewYearScript.Sections)
                    foreach (var cue in section)
                        if (cue.Actor == actor || cue.Actor == NewYearScript.All) role.Add(cue.Key);
                if (!ids.Add(role.Id) || role.Keys.Count == 0) throw new InvalidOperationException(role.Id);
                RoleCount++;
                PairCount += role.Keys.Count;
                foreach (string key in role.Keys)
                {
                    if (Lines.ContainsKey(key)) continue;
                    string text = ru[key];
                    // The wage after the closing quote is a HUD reward, not spoken text.
                    if (key == CemeteryWatchmanInteraction.PaidFeedbackKey) text = text.Split('+')[0].TrimEnd();
                    Lines.Add(key, text);
                }
            }
        }

        private Role Register(string group, string id, string name, bool female = false)
        {
            if (Groups.Count == 0 || Groups[^1][0].Group != group) Groups.Add(new List<Role>());
            var role = new Role(id, name, group, female);
            Groups[^1].Add(role);
            return role;
        }

        private void Dialogue(DialogueGraph graph, Role first, Role second = null)
        {
            foreach (var node in graph.Nodes)
            {
                if (node.Kind != DialogueNodeKind.Line) continue;
                Role actor = node.Speaker == DialogueSpeaker.Hero ? hero :
                    node.Speaker == DialogueSpeaker.SecondNpc ? second : first;
                actor.Add(node.TextKey);
            }
        }

        private void Bar()
        {
            var bartender = Register("Бар", Npcs.BarBartender, "Бармен")
                .Add(BarConversationController.ClosingWarningKey, BarConversationController.ClosingRequestKey);
            foreach (BarBartenderCommentKind kind in Enum.GetValues(typeof(BarBartenderCommentKind)))
                for (int i = 0; i < BarBartenderCommentCatalog.Count(kind); i++)
                    bartender.Add(BarBartenderCommentCatalog.Key(kind, i));
            string[] names = { "Стойка · слева", "Стойка · справа", "Стол 1 · ближе", "Стол 1 · дальше",
                "Стол 2 · ближе", "Стол 2 · дальше" };
            var seats = new Role[names.Length];
            for (int i = 0; i < seats.Length; i++)
                seats[i] = Register("Бар", "bar." + BarConversationCatalog.RoleId(i), names[i]);
            foreach (BarConversationKind kind in Enum.GetValues(typeof(BarConversationKind)))
            {
                if (!BarConversationCatalog.IsEnabled(kind)) continue;
                for (int i = 0; i < BarConversationCatalog.Count(kind); i++)
                {
                    var pair = BarConversationCatalog.Get(kind, i);
                    seats[pair.FirstRole].Add(pair.FirstKey);
                    seats[pair.SecondRole].Add(pair.SecondKey);
                }
            }
        }

        private void Port()
        {
            string[] names = { "Капитан", "Матрос", "Крановщик · запад", "Крановщик · восток", "Докер" };
            var crew = new Role[7];
            for (int i = 0; i < names.Length; i++) crew[i] = Register("Порт", Npcs.PortWorkerId(i), names[i]);
            crew[CityPortConversationCatalog.DockerRole].Add(CityPortConversationController.AccessWaitLineKey);
            crew[CityPortConversationCatalog.DriverRole] = Register("Порт", Npcs.DeliveryDriver, "Водитель")
                .Add(CityPortConversationController.AccessWaitLineKey);
            var boss = crew[CityPortConversationCatalog.ForemanRole] = Register("Порт", "port.foreman", "Бригадир");
            Dialogue(CityPortForemanInteraction.Graph, boss);
            Dialogue(CityPortForemanInteraction.closedShift, boss);
            foreach (CityPortConversationKind kind in Enum.GetValues(typeof(CityPortConversationKind)))
                for (int i = 0; i < CityPortConversationCatalog.Count(kind); i++)
                {
                    var pair = CityPortConversationCatalog.Get(kind, i);
                    crew[pair.FirstRole].Add(pair.FirstKey);
                    crew[pair.SecondRole].Add(pair.SecondKey);
                }
        }

        private void Factory()
        {
            const string factory = "Консервный завод";
            var crew = new[] { Register(factory, "cannery.receiver", "Приёмщик"),
                Register(factory, Npcs.CanneryPreparation, "Заготовщик"),
                Register(factory, "cannery.woman", "Работница", true),
                Register(factory, Npcs.CanneryRetort, "Автоклавщик") };
            foreach (CityCanneryConversationKind kind in Enum.GetValues(typeof(CityCanneryConversationKind)))
                for (int i = 0; i < CityCanneryConversationCatalog.Count(kind); i++)
                {
                    var pair = CityCanneryConversationCatalog.Get(kind, i);
                    crew[pair.FirstRole].Add(pair.Key(false));
                    crew[pair.SecondRole].Add(pair.Key(true));
                }
        }

        private void Shelter()
        {
            var crew = new[] { Register("Под аркой", Npcs.ArchHost, "Хозяин").Add(CityArchShelterConversationCatalog.HushKey),
                Register("Под аркой", Npcs.ArchProfessor, "Профессор"), Register("Под аркой", Npcs.ArchSleeper, "Спящий") };
            foreach (CityArchShelterConversationKind kind in Enum.GetValues(typeof(CityArchShelterConversationKind)))
                for (int i = 0; i < CityArchShelterConversationCatalog.Count(kind); i++)
                {
                    var pair = CityArchShelterConversationCatalog.Get(kind, i);
                    crew[pair.FirstRole].Add(pair.FirstKey);
                    crew[pair.SecondRole].Add(pair.SecondKey);
                }
        }

        private void Kiosk()
        {
            const string kiosk = "Киоск на гребне";
            Dialogue(RidgeKioskVendor.Conversation, Register(kiosk, Npcs.RidgeKioskSeller, "Продавец"));
            string[] topics = { "Политика", "Философия", "О женщинах" };
            for (int table = 0; table < RidgeKioskCourtPlan.TableCount; table++)
            {
                // These are seats, not fixed residents. Either person may start a casual exchange.
                int seat = table * RidgeKioskCourtPlan.PlacesPerTable;
                var opener = RidgeKioskCourtLife.Opener(table);
                var first = Register(kiosk, QwenSpeechBank.KioskRole(seat), topics[table] + " · А").Add(opener.First);
                var second = Register(kiosk, QwenSpeechBank.KioskRole(seat + 1), topics[table] + " · Б").Add(opener.Reply);
                Dialogue(RidgeKioskDialogueCatalog.ForTable(table), first, second);
                foreach (var pair in RidgeKioskCourtLife.SpeechPool)
                {
                    first.Add(pair.First, pair.Reply);
                    second.Add(pair.First, pair.Reply);
                }
            }
        }
    }
}
