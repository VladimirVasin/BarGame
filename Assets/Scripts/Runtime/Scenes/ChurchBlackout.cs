using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>The gap after confession is a city arrival, independent of the 120-dose collapse.</summary>
    internal sealed class ChurchBlackout : System.IDisposable
    {
        private readonly System.Random random = new(System.Guid.NewGuid().GetHashCode());
        private RuntimeComposition preparation;
        private CityLayout layout;
        private Vector3 origin;

        internal bool Prepared { get; private set; }

        internal ChurchBlackout() => preparation = new RuntimeComposition(Prepare());

        internal void Advance()
        {
            if (preparation == null || SceneTransitionService.IsTransitioning) return;
            try
            {
                if (preparation.AdvanceFrame(null, CityBankStreaming.FrameBudgetMilliseconds)) return;
                Prepared = true;
            }
            catch (System.Exception error)
            {
                // An optional preload must never interrupt the conversation.
                GameLog.Warning("church", "street_preload_failed", GameLog.Field("error", error.Message));
            }
            Dispose();
        }

        public void Dispose()
        {
            preparation?.Dispose();
            preparation = null;
        }

        private IEnumerator Prepare()
        {
            var city = LocationResidency.Find(SceneIds.City)?.Exterior as CityGameRoot;
            if (city != null && city.IsDormant)
            {
                ChooseStreet(city.Layout, city.World.ChurchPlan.ReturnPosition);
                yield return city.PreloadBankSteps(origin, BlackoutStreetGround.MaximumRadius);
                yield break;
            }

            // A save opened inside the church has no dormant exterior. Prime the
            // same worker and plans the City bootstrap will consume on arrival.
            var blueprint = CityBlueprintCatalog.Resolve(GameSessionState.CityBlueprintId);
            var settings = CityGenerationSettings.Default;
            int seed = GameSessionState.CitySeed;
            CityLayoutCache.PrimeCityPlans(blueprint, settings, seed, "church_confession");
            yield return CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
            var planned = CityLayoutCache.GetOrGenerate(blueprint, settings, seed);
            ChooseStreet(planned, CityChurchPlanner.Create(planned).ReturnPosition);
        }

        private void ChooseStreet(CityLayout target, Vector3 door)
        {
            var nodes = target.Nodes;
            int start = random.Next(nodes.Count);
            origin = door;
            for (int i = 0; i < nodes.Count; i++)
            {
                Vector3 node = target.GetNodeWorldPosition(nodes[(start + i) % nodes.Count]);
                if ((node - door).sqrMagnitude < 115f * 115f) continue;
                origin = node;
                break;
            }
            layout = target;
        }

        internal bool TryStart()
        {
            if (SceneManager.GetActiveScene().name != SceneIds.ChurchInterior ||
                SceneTransitionService.IsTransitioning || GameSessionState.BlackoutPending ||
                !SceneTransitionService.RequestLoad(SceneIds.City, out _, Arrive)) return false;

            // Wake the lower city, with the usual safe doorstep available on a
            // layout where every street probe fails. The transition still covers it.
            GameSessionState.PrepareChurchReturn();
            return true;
        }

        private void Arrive()
        {
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            if (city == null || !city.IsInitialized || city.Scene != SceneManager.GetActiveScene())
                throw new System.InvalidOperationException("Missing city for confession arrival.");

            if (layout != city.Layout) ChooseStreet(city.Layout, city.Player.GameObject.transform.position);
            city.PlaceAfterChurchBlackout(random, origin);
            if (!GameSessionState.EquipChurchReturnVodka())
                throw new System.InvalidOperationException("Cannot hold full vodka on confession arrival.");
            GameSessionState.UpdateDrinkingProgress(80,
                GameSessionState.LastAlcoholicDrink, GameSessionState.DrinksConsumed);
            GameTimeScaleRuntime.SetIntoxicationLevel(GameSessionState.IntoxicationLevel);
            city.Player.GameObject.GetComponent<PlayerVodkaBottleController>().ResumeCarryingOnArrival();
        }
    }
}
