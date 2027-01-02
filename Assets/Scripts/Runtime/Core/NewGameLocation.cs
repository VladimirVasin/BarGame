using System;

namespace BarPromenade
{
    public enum NewGameLocation
    {
        AlpineVillage = 0,
        MothersHouse = 1,
        City = 2,
        Ridge = 3,
        Docks = 4,
        Cannery = 5,
        MountainRoad = 6,
        Home = 7,
        Stairwell = 8,
        Bar = 9,
        Supermarket = 10,
        Church = 11,
        SkiLodge = 12,
        Theater = 13,
        CityHall = 14,
        Count = 15
    }

    /// <summary>Launch choices, independent of travel areas and build indices.</summary>
    public static class NewGameLocationCatalog
    {
        public const int Count = (int)NewGameLocation.Count;

        public static NewGameLocation Get(int index)
        {
            if (index < 0 || index >= Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return (NewGameLocation)index;
        }

        public static bool IsSupported(NewGameLocation location) =>
            (int)location >= 0 && (int)location < Count;

        /// <summary>Only locations with an authored working day restrict launch time.</summary>
        public static bool IsAvailableAt(NewGameLocation location, int minuteOfDay) =>
            IsSupported(location) && minuteOfDay >= 0 && minuteOfDay < 24 * 60 &&
            (location != NewGameLocation.Bar || BarBusinessHours.IsOpen(minuteOfDay));

        public static string UnavailableMessageKey(NewGameLocation location, int minuteOfDay) =>
            location == NewGameLocation.Bar && !BarBusinessHours.IsOpen(minuteOfDay)
                ? "opening.location.bar_closed" : string.Empty;

        public static string LabelKey(NewGameLocation location)
        {
            switch (location)
            {
                case NewGameLocation.AlpineVillage: return "opening.location.village";
                case NewGameLocation.MothersHouse: return "opening.location.mothers_house";
                case NewGameLocation.City: return "opening.location.city";
                case NewGameLocation.Ridge: return "opening.location.ridge";
                case NewGameLocation.Docks: return "opening.location.docks";
                case NewGameLocation.Cannery: return "opening.location.cannery";
                case NewGameLocation.MountainRoad: return "opening.location.mountain_road";
                case NewGameLocation.Home: return "opening.location.home";
                case NewGameLocation.Stairwell: return "opening.location.stairwell";
                case NewGameLocation.Bar: return "opening.location.bar";
                case NewGameLocation.Supermarket: return "opening.location.supermarket";
                case NewGameLocation.Church: return "opening.location.church";
                case NewGameLocation.SkiLodge: return "opening.location.ski_lodge";
                case NewGameLocation.Theater: return "opening.location.theater";
                case NewGameLocation.CityHall: return "map.poi.city_hall";
                default: throw new ArgumentOutOfRangeException(nameof(location));
            }
        }

        public static string SceneName(NewGameLocation location)
        {
            switch (location)
            {
                case NewGameLocation.AlpineVillage:
                case NewGameLocation.SkiLodge: return SceneIds.AlpineVillage;
                case NewGameLocation.Theater: return SceneIds.TheaterInterior;
                case NewGameLocation.CityHall: return SceneIds.CityHallInterior;
                case NewGameLocation.MothersHouse: return SceneIds.MothersHouseInterior;
                case NewGameLocation.City:
                case NewGameLocation.Ridge:
                case NewGameLocation.Docks:
                case NewGameLocation.Cannery: return SceneIds.City;
                case NewGameLocation.MountainRoad: return SceneIds.MountainRoad;
                case NewGameLocation.Home: return SceneIds.HomeInterior;
                case NewGameLocation.Stairwell: return SceneIds.StairwellInterior;
                case NewGameLocation.Bar: return SceneIds.BarInterior;
                case NewGameLocation.Supermarket: return SceneIds.SupermarketInterior;
                case NewGameLocation.Church: return SceneIds.ChurchInterior;
                default: throw new ArgumentOutOfRangeException(nameof(location));
            }
        }
    }
}
