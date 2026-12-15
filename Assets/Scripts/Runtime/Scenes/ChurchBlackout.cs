using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>The gap after confession is a city arrival, independent of the 120-dose collapse.</summary>
    internal static class ChurchBlackout
    {
        internal static bool TryStart()
        {
            if (SceneManager.GetActiveScene().name != SceneIds.ChurchInterior ||
                SceneTransitionService.IsTransitioning || GameSessionState.BlackoutPending ||
                !SceneTransitionService.RequestLoad(SceneIds.City, out _, Arrive)) return false;

            // Wake the lower city, with the usual safe doorstep available on a
            // layout where every street probe fails. The transition still covers it.
            GameSessionState.PrepareChurchReturn();
            return true;
        }

        private static void Arrive()
        {
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            if (city == null || !city.IsInitialized || city.Scene != SceneManager.GetActiveScene())
                throw new System.InvalidOperationException("Missing city for confession arrival.");

            // One independent draw per accepted visit. Checkpoint restore uses
            // the resulting position, item identity and fill without another roll.
            int seed = unchecked(GameSessionState.CitySeed * 397 ^ GameSessionState.GameMinuteOfDay ^
                Animator.StringToHash(SceneTransitionService.CurrentOperationId));
            var random = new System.Random(seed);
            InventoryItemId item = random.Next(3) switch
            {
                0 => InventoryItemId.BeerCan,
                1 => InventoryItemId.WineBottle,
                _ => InventoryItemId.VodkaBottle
            };
            city.PlaceAfterChurchBlackout(random);

            // Reuse an owned container, including its remaining volume. Never
            // manufacture a swallow, charge money or grant an extra stack.
            if ((!GameSessionState.HasInventoryItem(item) && !GameSessionState.TryAddInventoryItem(item)) ||
                !GameSessionState.TrySetInventoryItemEquipped(item, true) ||
                !GameSessionState.SetDrinkOpened(item, GameSessionState.DrinkContainerId(item), true))
                throw new System.InvalidOperationException($"Cannot hold {item} on confession arrival.");
            GameSessionState.UpdateDrinkingProgress(80,
                GameSessionState.LastAlcoholicDrink, GameSessionState.DrinksConsumed);
            GameTimeScaleRuntime.SetIntoxicationLevel(GameSessionState.IntoxicationLevel);
            city.Player.GameObject.GetComponent<PlayerVodkaBottleController>().ResumeCarryingOnArrival();
        }
    }
}
