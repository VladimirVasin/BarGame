using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Each kiosk keeps replenishable samples and its own stable till sources.</summary>
    public static class RidgeKioskOffers
    {
        internal const int OfferCount = 4;

        public static IReadOnlyList<RidgeKioskPurchase> Build(Transform kiosk, Transform beerAnchor, Transform vodkaAnchor,
            Transform foodAnchor, Transform approachAnchor, bool interactive, string siteStableId = "ridge-kiosk")
        {
            if (string.IsNullOrWhiteSpace(siteStableId))
                throw new ArgumentException("A kiosk needs its permanent site ID.", nameof(siteStableId));
            string sourcePrefix = siteStableId == "ridge-kiosk" ? "city.ridge.kiosk" : "city.kiosk." + siteStableId;
            var offers = new List<RidgeKioskPurchase>(OfferCount);
            Add(foodAnchor.position, InventoryItemId.PotatoPirozhok, "pirozhok");
            Add(beerAnchor.position, InventoryItemId.BeerCan, "beer");
            Add(vodkaAnchor.position, InventoryItemId.VodkaBottle, "vodka");
            // Clear counter space between the bottle and pastry at the same sill height.
            Add(vodkaAnchor.position + kiosk.right * .56f, InventoryItemId.CigarettePack, "cigarettes");
            return offers.AsReadOnly();
            void Add(Vector3 position, InventoryItemId item, string key)
            {
                var offer = BuildOffer(kiosk, position, item, key, interactive, sourcePrefix);
                if (offer) offers.Add(offer);
            }
        }

        private static RidgeKioskPurchase BuildOffer(Transform kiosk, Vector3 position,
            InventoryItemId item, string key, bool interactive, string sourcePrefix)
        {
            // FBX anchors can carry the importer's unit scale. The product and trigger use metres.
            var host = new GameObject("Kiosk offer " + item).transform;
            host.SetParent(kiosk, true);
            host.SetPositionAndRotation(position, kiosk.rotation);
            Transform display = InventoryItemModelFactory.BuildWorldModel(item, host, Vector3.one * .4f);
            // Counter samples cannot move. The view already set their full fill/closed lid;
            // gravity-plane updates are needed only on movable models, such as the receipt.
            if (display.TryGetComponent(out VodkaBottleView bottle)) bottle.enabled = false;
            if (!interactive) return null;
            float height = DrinkContainerCatalog.IsDrink(item) ? DrinkContainerCatalog.Get(item).Height :
                item == InventoryItemId.CigarettePack ? .087f : .06f;
            var focus = new GameObject("Product centre").transform;
            focus.SetParent(host, false);
            focus.localPosition = Vector3.up * (height * .5f);
            var purchase = host.gameObject.AddComponent<RidgeKioskPurchase>();
            purchase.Initialize(item, key, focus, display, sourcePrefix);
            return purchase;
        }
    }
}
