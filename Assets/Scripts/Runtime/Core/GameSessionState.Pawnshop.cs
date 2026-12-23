using System;
using System.Collections.Generic;

namespace BarPromenade
{
    internal readonly struct PawnshopPurchaseOffer
    {
        internal PawnshopPurchaseOffer(InventoryItemId item, int price, string stockId)
        {
            Item = item;
            Price = price;
            StockId = stockId;
        }

        internal InventoryItemId Item { get; }
        internal int Price { get; }
        internal string StockId { get; }
    }

    public static partial class GameSessionState
    {
        // The remaining pool travels with the checkpoint, including across interiors.
        internal struct PistolRemarks
        {
            private const int All = (1 << 10) - 1;
            private int remaining, previousBit;
            private uint ordinal;

            private readonly uint seed;

            internal PistolRemarks(int sessionSeed)
            {
                this = default;
                seed = unchecked((uint)sessionSeed);
            }

            internal string Take()
            {
                if (remaining == 0) remaining = All;
                int choices = remaining & ~previousBit;
                int count = 0;
                for (int bits = choices; bits != 0; bits &= bits - 1) count++;
                uint draw = CitySoundStableHash.Combine(seed, ++ordinal);
                int skip = (int)(draw % (uint)count);
                while (skip-- > 0) choices &= choices - 1;
                previousBit = choices & -choices;
                remaining &= ~previousBit;
                int index = 0;
                for (int bit = previousBit; bit > 1; bit >>= 1) index++;
                return "pawnshop.pistol.remark." + index;
            }
        }

        private static PistolRemarks pistolRemarks;
        internal static string TakePistolRemark() => pistolRemarks.Take();

        internal const string PawnshopPistolStock = "city.pawnshop.pistol";
        internal static bool BoughtPawnshopPistol => IsWorldItemCollected(PawnshopPistolStock);

        internal static IReadOnlyList<PawnshopPurchaseOffer> PawnshopPurchaseOffers { get; } = Array.AsReadOnly(new[]
        {
            new PawnshopPurchaseOffer(InventoryItemId.CassettePlayer, 24, "city.pawnshop.cassette_player"),
            new PawnshopPurchaseOffer(InventoryItemId.ChestFlashlight, 18, "city.pawnshop.chest_flashlight"),
            new PawnshopPurchaseOffer(InventoryItemId.CombatPistol, 999, PawnshopPistolStock)
        });

        internal static string PawnshopPurchaseBlocker(PawnshopPurchaseOffer offer)
        {
            if (IsWorldItemCollected(offer.StockId)) return "pawnshop.trade.sold_out";
            if (CashBalance < offer.Price) return "supermarket.failure.insufficient_funds";
            if (!inventory.CanAdd(offer.Item)) return "pawnshop.trade.already_owned";
            return null;
        }

        internal static bool TryBuyPawnshopItem(PawnshopPurchaseOffer offer)
        {
            if (PawnshopPurchaseBlocker(offer) != null || !inventory.TryAdd(offer.Item)) return false;
            CashBalance -= offer.Price;
            if (offer.Item == InventoryItemId.CombatPistol) storyPistolState = PistolState.EmptySnapshot();
            collectedWorldItems.Add(offer.StockId);
            WorldItemsChanged?.Invoke();
            return true;
        }

        internal static bool CanSellPawnshopFind(PawnshopFindCatalog.Offer quote) =>
            quote.Price > 0 && inventory.GetCount(quote.Item) > 0 && quote.Price <= int.MaxValue - CashBalance;

        internal static bool TrySellPawnshopFind(PawnshopFindCatalog.Offer quote)
        {
            if (!CanSellPawnshopFind(quote) || !inventory.TryRemove(quote.Item)) return false;
            TryEarnCash(quote.Price, "pawnshop_find");
            WorldItemsChanged?.Invoke();
            return true;
        }
    }
}
