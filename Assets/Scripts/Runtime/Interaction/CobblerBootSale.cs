using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class CobblerBootSale : MonoBehaviour, IInteractable
    {
        private CityCobblerWorker master;
        private WorldItemFoundScreen screen;
        private Transform display;
        private PlayerWardrobe wardrobe;

        public string PromptKey => "interaction.cobbler_boots";
        public Vector3 InteractionPosition => transform.position + Vector3.up*.78f;
        internal void Bind(CityCobblerWorker owner) => master = owner;

        private bool OnShift => master && master.isActiveAndEnabled && master.IsWorking &&
            !GameSessionState.OwnsMartens && !SceneTransitionService.IsTransitioning;

        public bool CanInteract(PlayerInteractor player)
        {
            if (!isActiveAndEnabled || !OnShift || !player || !player.isActiveAndEnabled || !player.InputEnabled ||
                display || player.InteractKeyClaimed || CounterMenuInput.IsBlockedByOtherUi()) return false;
            // Only the inside of the bus, on the customer's side of the chair.
            // The shell and windows can be closer than the interaction radius.
            var local = master.transform.InverseTransformPoint(player.transform.position);
            if (local.x < -.43f || local.x > 1.08f || local.z < 1.55f || local.z > 3.21f ||
                local.y < .35f || local.y > 1.65f) return false;
            Vector3 from = player.transform.position + Vector3.up*1.08f;
            Vector3 toward = InteractionPosition - from;
            if (toward.sqrMagnitude > PlayerInteractor.InteractionRadius*PlayerInteractor.InteractionRadius)
                return false;
            if (Physics.Raycast(from,toward,out var hit,toward.magnitude,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform) &&
                !hit.transform.IsChildOf(player.transform)) return false;
            return true;
        }

        public void Interact(PlayerInteractor player)
        {
            if (!CanInteract(player)) return;
            screen = WorldItemFoundScreen.For(player);
            wardrobe = player.GetComponentInChildren<PlayerWardrobe>(true);
            if (!screen || !screen.IsInitialized || !wardrobe || wardrobe.IsVisibilityLocked ||
                wardrobe.HasAppearanceLease) return;
            display = InventoryItemModelFactory.BuildPreviewModel(InventoryItemId.CobblerBoots,master.transform);
            try
            {
                string buy = string.Format(LocalizationService.Get("pawnshop.trade.buy_price"),GameSessionState.MartensPrice);
                if (!screen.TryPresentPurchaseOfferWithin(null,player,InventoryItemId.CobblerBoots,display,
                    buy,"cobbler.received","cobbler.refused",Buy,Release)) Release(false);
            }
            catch
            {
                Release(false);
                throw;
            }
        }

        private bool Buy()
        {
            if (!OnShift || !wardrobe || wardrobe.IsVisibilityLocked || wardrobe.HasAppearanceLease ||
                !GameSessionState.TryBuyMartens()) return false;
            wardrobe.RestoreSessionWhenAvailable();
            return true;
        }

        private void Release(bool taken)
        {
            if (display)
            {
                display.gameObject.SetActive(false);
                Destroy(display.gameObject);
            }
            display = null;
            screen = null;
            wardrobe = null;
        }

        private void OnDisable()
        {
            if (!display) return;
            if (screen && screen.ActiveItemId == InventoryItemId.CobblerBoots) screen.Abandon();
            Release(false);
        }
    }
}
