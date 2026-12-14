using UnityEngine;

namespace BarPromenade
{
    internal enum CityWalkerLoad { None, Umbrella, Market, Work, Case, Paper, Crate, Board, Cycle, Cart }

    public sealed partial class CityPedestrianPresentation
    {
        private CityStreetCarrier carrier;
        internal string StreetLoadName => carrier?.Name ?? string.Empty;
        internal float StreetCanopyOpen => carrier?.Openness ?? 0f;
        internal bool StreetSheltered => carrier?.Sheltered == true;
        internal CityWalkerLoad StreetCargo => carrier?.Kind ?? CityWalkerLoad.None;
        internal bool HasStreetWheels => StreetCargo is CityWalkerLoad.Cart or CityWalkerLoad.Cycle;
        internal float StreetPace => carrier?.Pace ?? 1f;

        internal void BindStreetLoad(CityGameRoot city, CityPedestrianActor actor, CityWalkerLoad load, uint seed)
        {
            if (streetChild || resident == null || !city) return;
            carrier ??= new CityStreetCarrier(this);
            carrier.Bind(city, actor, load, seed);
        }

        internal bool StreetDrip(out Vector3 source, out float phase)
        {
            source = default;
            phase = 0f;
            return carrier != null && carrier.Drip(out source, out phase);
        }
    }

    // Loads belong to an existing body. Scheduled residents may board with
    // their things. Large cargo belongs only to the sidewalk-only population.
    internal static class CityWalkerErrands
    {
        internal static uint Seed(uint citySeed, int id) =>
            CityPedestrianStableHash.Combine(citySeed ^ 0x4c4f4144u, unchecked((uint)id));

        internal static CityWalkerLoad Resident(uint seed)
        {
            return (seed % 12) switch
            {
                < 4 => CityWalkerLoad.Umbrella,
                4 => CityWalkerLoad.Market,
                5 or 6 => CityWalkerLoad.Work,
                _ => CityWalkerLoad.None
            };
        }

        internal static CityWalkerLoad Ambient(uint seed, double minute)
        {
            // The day and the outing pick errands, never wardrobe or identity.
            // Keep some hands free at every hour, even during a storm.
            uint roll = seed % 20;
            if (roll < 5) return CityWalkerLoad.Umbrella;
            if (roll >= 16) return CityWalkerLoad.None;
            if (minute < 300 || minute >= 1320) return roll < 9 ? CityWalkerLoad.Case : CityWalkerLoad.None;
            if (minute < 480 && roll < 10) return CityWalkerLoad.Work;
            if (minute >= 900 && minute < 1200 && roll < 9) return CityWalkerLoad.Market;
            return roll switch
            {
                5 => CityWalkerLoad.Board,
                6 => CityWalkerLoad.Paper,
                7 => CityWalkerLoad.Market,
                8 => CityWalkerLoad.Work,
                9 or 10 => CityWalkerLoad.Cart,
                11 => CityWalkerLoad.Crate,
                12 => CityWalkerLoad.Case,
                13 => CityWalkerLoad.Cycle,
                14 => CityWalkerLoad.Paper,
                _ => CityWalkerLoad.Market
            };
        }
    }
}
