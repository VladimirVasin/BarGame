using System;
using UnityEngine;

namespace BarPromenade
{
    public static class CityBar
    {
        public static readonly Vector2Int DefaultHomeBarCell =
            new Vector2Int(12, 7);

        // Persistent identity survives the physical move to the next block.
        public const string DefaultHomeBarId = "bar-01352777-12-06";

        public const string DisplayNameKey = "bar.name";

        public static bool IsDefaultHomeBar(
            string blueprintId,
            int citySeed,
            Vector2Int cell)
        {
            return string.Equals(
                       blueprintId,
                       CityBlueprintCatalog.DefaultBlueprintId,
                       StringComparison.Ordinal) &&
                   citySeed == GameSessionState.DefaultCitySeed &&
                   cell == DefaultHomeBarCell;
        }
    }
}
