using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BarPromenade
{
    public sealed class InventoryState
    {
        public const int CigarettesPerPack = 20;
        private int openPackRemaining;
        public int CigarettesInCurrentPack => openPackRemaining > 0 ? openPackRemaining :
            GetCount(InventoryItemId.CigarettePack) > 0 ? CigarettesPerPack : 0;
        private readonly List<InventoryItemStack> items =
            new List<InventoryItemStack>();
        private readonly ReadOnlyCollection<InventoryItemStack> itemsView;
        private readonly HashSet<InventoryItemId> equippedItems =
            new HashSet<InventoryItemId>();
        private readonly VodkaBottleState vodkaBottles = new VodkaBottleState();
        private readonly VodkaBottleState beerCans = new VodkaBottleState(500, 10);
        private readonly VodkaBottleState wineBottles = new VodkaBottleState(750, 15);
        private readonly VodkaBottleState hawthornBottles = new VodkaBottleState(50, 1);
        private readonly VodkaBottleState foundBeerCans = new VodkaBottleState(500, 10);
        private readonly VodkaBottleState foundWineBottles = new VodkaBottleState(750, 15);
        public InventoryItemId RightHand { get; private set; }
        public InventoryItemId LeftHand { get; private set; }
        public InventoryItemId EquippedDrinkItem => DrinkContainerCatalog.IsDrink(RightHand) ? RightHand : InventoryItemId.None;

        internal static bool Weapon(InventoryItemId id) => id is InventoryItemId.CombatPistol or InventoryItemId.CombatCrowbar;
        private static bool HandItem(InventoryItemId id) => Weapon(id) || DrinkContainerCatalog.IsDrink(id);

        // One stack per hand. A second weapon replaces the first, even when it was
        // the older item. Selecting the left stack promotes it without reselecting a bottle.
        private void TakeInRight(InventoryItemId id, bool single)
        {
            if (single) LeftHand = InventoryItemId.None;
            else if (id != RightHand && !(Weapon(id) && Weapon(RightHand))) LeftHand = RightHand;
            RightHand = id;
        }

        private void RemoveEquipment(InventoryItemId id)
        {
            if (id == RightHand) { RightHand = LeftHand; LeftHand = InventoryItemId.None; }
            else if (id == LeftHand) LeftHand = InventoryItemId.None;
            else equippedItems.Remove(id);
        }

        private VodkaBottleState Containers(InventoryItemId item) => item switch
        {
            InventoryItemId.VodkaBottle => vodkaBottles, InventoryItemId.BeerCan => beerCans,
            InventoryItemId.WineBottle => wineBottles, InventoryItemId.HawthornTincture => hawthornBottles,
            InventoryItemId.BeerCanLastSip => foundBeerCans,
            InventoryItemId.WineBottleLastSip => foundWineBottles, _ => null
        };
        public int DrinkContainerId(InventoryItemId item) => Containers(item)?.ActiveId ?? 0;
        public int DrinkRemainingMl(InventoryItemId item) => Containers(item)?.ActiveRemainingMl ?? 0;
        public int DrinkPreviewRemainingMl(InventoryItemId item) => Containers(item)?.PreviewRemainingMl ?? 0;
        public bool DrinkOpened(InventoryItemId item) => Containers(item)?.ActiveOpened ?? false;
        public bool DrinkPreviewOpened(InventoryItemId item) => Containers(item)?.PreviewOpened ?? false;
        public bool SetDrinkOpened(InventoryItemId item, int id, bool opened) =>
            Containers(item)?.SetOpened(id, opened || DrinkContainerCatalog.IsLastSip(item) ||
                item == InventoryItemId.BeerCan && DrinkOpened(item)) ?? false;
        public int VodkaBottleId => vodkaBottles.ActiveId;
        public int VodkaBottleRemainingMl => vodkaBottles.ActiveRemainingMl;
        public int VodkaBottlePreviewRemainingMl => vodkaBottles.PreviewRemainingMl;

        public InventoryState()
        {
            itemsView = items.AsReadOnly();
        }

        public IReadOnlyList<InventoryItemStack> Items => itemsView;

        internal sealed class Checkpoint
        {
            internal readonly InventoryItemStack[] Items;
            internal readonly InventoryItemId[] Equipped;
            internal readonly InventoryItemId Right, Left;
            internal readonly int OpenPackRemaining;
            internal readonly VodkaBottleState.Checkpoint Vodka, Beer, Wine, Hawthorn, FoundBeer, FoundWine;
            internal Checkpoint(InventoryState state)
            {
                Items = state.items.ToArray();
                Right = state.RightHand; Left = state.LeftHand;
                OpenPackRemaining = state.openPackRemaining;
                Equipped = new InventoryItemId[state.equippedItems.Count]; state.equippedItems.CopyTo(Equipped);
                Vodka = state.vodkaBottles.CaptureCheckpoint(); Beer = state.beerCans.CaptureCheckpoint();
                Wine = state.wineBottles.CaptureCheckpoint(); Hawthorn = state.hawthornBottles.CaptureCheckpoint();
                FoundBeer = state.foundBeerCans.CaptureCheckpoint();
                FoundWine = state.foundWineBottles.CaptureCheckpoint();
            }
        }
        internal Checkpoint CaptureCheckpoint() => new Checkpoint(this);
        internal void RestoreCheckpoint(Checkpoint saved)
        {
            if (saved == null) throw new ArgumentNullException(nameof(saved));
            items.Clear(); items.AddRange(saved.Items);
            openPackRemaining = saved.OpenPackRemaining;
            RightHand = saved.Right; LeftHand = saved.Left;
            equippedItems.Clear(); equippedItems.UnionWith(saved.Equipped);
            vodkaBottles.RestoreCheckpoint(saved.Vodka); beerCans.RestoreCheckpoint(saved.Beer);
            wineBottles.RestoreCheckpoint(saved.Wine); hawthornBottles.RestoreCheckpoint(saved.Hawthorn);
            foundBeerCans.RestoreCheckpoint(saved.FoundBeer);
            foundWineBottles.RestoreCheckpoint(saved.FoundWine);
        }

        public void ResetWithStarterItems()
        {
            Clear();
            TryAdd(InventoryItemId.ApartmentKeys, 1);
            TryAdd(InventoryItemId.Lighter, 1);
        }

        public void Clear()
        {
            items.Clear();
            openPackRemaining = 0;
            UnequipAll();
            vodkaBottles.Clear(); beerCans.Clear(); wineBottles.Clear(); hawthornBottles.Clear();
            foundBeerCans.Clear(); foundWineBottles.Clear();
        }

        public bool IsEquipped(InventoryItemId itemId)
        {
            return itemId != InventoryItemId.None && (RightHand == itemId || LeftHand == itemId || equippedItems.Contains(itemId));
        }

        internal void UnequipAll() { ClearHandEquipment(); equippedItems.Clear(); }

        public bool TrySetEquipped(InventoryItemId itemId, bool equipped, bool singleHand = false)
        {
            if (!InventoryItemCatalog.TryGet(itemId, out var definition) ||
                !definition.IsEquippable || GetCount(itemId) <= 0)
            {
                return false;
            }

            if (equipped)
            {
                if (Containers(itemId) is VodkaBottleState drink && !drink.SelectBottle()) return false;
                if (HandItem(itemId)) TakeInRight(itemId, singleHand);
                else equippedItems.Add(itemId);
            }
            else RemoveEquipment(itemId);

            return true;
        }

        public bool CanAdd(InventoryItemId itemId, int count = 1)
        {
            if (count <= 0 ||
                !InventoryItemCatalog.TryGet(
                    itemId,
                    out InventoryItemDefinition definition))
            {
                return false;
            }

            int index = FindIndex(itemId);
            int currentCount = index >= 0 ? items[index].Count : 0;
            return currentCount <= definition.MaximumStack - count;
        }

        internal bool SelectFullVodka() => vodkaBottles.SelectOrRefillFullBottle();

        internal bool SelectHawthornForUse() => GetCount(InventoryItemId.HawthornTincture) > 0 && hawthornBottles.SelectBottle();

        internal void ClearHandEquipment() => RightHand = LeftHand = InventoryItemId.None;

        public bool TryAdd(InventoryItemId itemId, int count = 1, int initialVodkaMl = VodkaBottleState.FullMl)
        {
            if (!CanAdd(itemId, count))
            {
                return false;
            }

            if (Containers(itemId) is VodkaBottleState drink)
            {
                bool lastSip = DrinkContainerCatalog.IsLastSip(itemId);
                int initialMl = itemId == InventoryItemId.VodkaBottle ? initialVodkaMl : -1;
                if (lastSip)
                {
                    DrinkContainerProfile profile = DrinkContainerCatalog.Get(itemId);
                    initialMl = profile.FullMl / profile.SipCount;
                }
                if (!drink.TryAdd(count, initialMl, initiallyOpened: lastSip)) return false;
            }

            int index = FindIndex(itemId);
            int currentCount = index >= 0 ? items[index].Count : 0;
            InventoryItemStack next =
                new InventoryItemStack(itemId, currentCount + count);
            if (index >= 0)
            {
                items[index] = next;
            }
            else
            {
                items.Add(next);
            }

            return true;
        }

        public bool TryRemove(InventoryItemId itemId, int count = 1)
        {
            if (count <= 0)
            {
                return false;
            }

            int index = FindIndex(itemId);
            if (index < 0 || items[index].Count < count)
            {
                return false;
            }

            if (Containers(itemId) is VodkaBottleState drink)
            {
                if (!drink.TryRemove(count)) return false;
                if (drink.ActiveId == 0) RemoveEquipment(itemId);
            }

            if (itemId == InventoryItemId.CigarettePack && count == items[index].Count)
                openPackRemaining = 0;
            DecreaseStack(index, count);
            return true;
        }

        internal bool TryDropHeldDrink(InventoryItemId item, int id)
        {
            int index = FindIndex(item);
            if (index < 0 || Containers(item)?.TryRemoveActive(id) != true) return false;
            RemoveEquipment(item);
            DecreaseStack(index, 1);
            return true;
        }

        internal bool TryLightCigarette()
        {
            int pack = FindIndex(InventoryItemId.CigarettePack);
            if (pack < 0 || GetCount(InventoryItemId.Lighter) == 0) return false;
            if (openPackRemaining == 0) openPackRemaining = CigarettesPerPack;
            if (--openPackRemaining == 0) DecreaseStack(pack, 1);
            return true;
        }

        internal int FindSealedDrink(InventoryItemId item, int exceptId = 0) =>
            Containers(item)?.FindSealedFull(exceptId) ?? 0;

        internal bool HasSealedDrink(InventoryItemId item, int id) =>
            Containers(item)?.IsSealedFull(id) == true;

        internal bool TryTransferSealedDrinks(InventoryItemId first, int firstId, InventoryItemId second, int secondId)
        {
            int a = FindIndex(first), b = FindIndex(second);
            if (a < 0 || b < 0 || items[a].Count < 1 || items[b].Count < 1 ||
                !HasSealedDrink(first, firstId) || !HasSealedDrink(second, secondId)) return false;
            if (first == second) return TryDebitSealed(first, a, firstId, secondId);

            // Both identities were checked before mutation. No callbacks are
            // raised here, so the second debit cannot observe another state.
            if (!TryDebitSealed(first, a, firstId)) return false;
            if (!TryDebitSealed(second, FindIndex(second), secondId))
                throw new InvalidOperationException("A preflighted sealed drink was lost during transfer.");
            return true;
        }

        private bool TryDebitSealed(InventoryItemId item, int index, int firstId, int secondId = 0)
        {
            int count = secondId == 0 ? 1 : 2;
            VodkaBottleState drink = Containers(item);
            if (items[index].Count < count || !drink.TryRemoveSealedFull(firstId, secondId)) return false;
            if (drink.ActiveId == 0) RemoveEquipment(item);
            DecreaseStack(index, count);
            return true;
        }

        private void DecreaseStack(int index, int count)
        {
            InventoryItemId itemId = items[index].ItemId;
            int remaining = items[index].Count - count;
            if (remaining == 0)
            {
                items.RemoveAt(index);
                RemoveEquipment(itemId);
            }
            else
            {
                items[index] =
                    new InventoryItemStack(itemId, remaining);
            }
        }

        internal bool TryPreviewFinalDrinkDose(InventoryItemId item, int expectedId, out int dose)
        {
            dose = 0;
            var drink = Containers(item);
            if (drink == null) return false;
            return drink.TryPreviewFinalDose(expectedId, FullAlcoholDose(InventoryConsumableCatalog.Get(item)), out dose);
        }

        private static int FullAlcoholDose(InventoryConsumableDefinition drink) =>
            PlayerNeedsRules.ScaleRelief(DrinkRules.GetIntoxicationGain(drink.DrinkId), drink.Servings);

        public bool TryDrinkVodkaSip(int expectedBottleId, out VodkaBottleSipResult result) =>
            TryDrinkContainerSip(InventoryItemId.VodkaBottle, expectedBottleId, out result);

        public bool TryDrinkContainerSip(InventoryItemId itemId, int expectedId, out VodkaBottleSipResult result,
            bool ownedMedicineUse = false)
        {
            result = default;
            VodkaBottleState drink = Containers(itemId);
            if (drink == null || (itemId == InventoryItemId.HawthornTincture ? !ownedMedicineUse : RightHand != itemId)) return false;
            InventoryConsumableDefinition definition = InventoryConsumableCatalog.Get(itemId);
            if (!drink.TrySip(expectedId,
                FullAlcoholDose(definition),
                definition.StressRelief, PlayerNeedsRules.ScaleRelief(1, definition.Servings), out result)) return false;
            if (!result.Emptied) return true;
            int index = FindIndex(itemId);
            int count = items[index].Count - 1;
            if (count == 0) items.RemoveAt(index);
            else items[index] = new InventoryItemStack(itemId, count);
            RemoveEquipment(itemId);
            return true;
        }

        /// <summary>Preflights a fixed three-item transfer before any mutation; no callbacks observe a partial debit.</summary>
        public bool TryRemoveThreeDistinct(InventoryItemId first, InventoryItemId second, InventoryItemId third)
        {
            if (first == second || first == third || second == third ||
                GetCount(first) < 1 || GetCount(second) < 1 || GetCount(third) < 1) return false;
            TryRemove(first);
            TryRemove(second);
            TryRemove(third);
            return true;
        }

        public int GetCount(InventoryItemId itemId)
        {
            int index = FindIndex(itemId);
            return index >= 0 ? items[index].Count : 0;
        }

        private int FindIndex(InventoryItemId itemId)
        {
            for (int index = 0; index < items.Count; index++)
            {
                if (items[index].ItemId == itemId)
                {
                    return index;
                }
            }

            return -1;
        }
    }
}
