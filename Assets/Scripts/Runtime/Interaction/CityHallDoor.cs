using UnityEngine;

namespace BarPromenade
{
    public sealed class CityHallDoor : PublicInteriorDoor
    {
        protected override string Interior => SceneIds.CityHallInterior;
        public override string PromptKey => Enters ? "interaction.enter_city_hall" : "interaction.exit_city_hall";

        internal static CityHallDoor Build(Transform parent, PlayerDoorActionPlan plan, bool enters) =>
            Create<CityHallDoor>(parent, plan, enters, enters ? "City Hall Entrance" : "Vestibule Exit");

        protected override void CommitTransition()
        {
            if (Enters) GameSessionState.EnterCityHall();
            else GameSessionState.PrepareCityHallReturn();
        }
    }
}
