using UnityEngine;

namespace BarPromenade
{
    public sealed class TheaterDoor : PublicInteriorDoor
    {
        protected override string Interior => SceneIds.TheaterInterior;
        public override string PromptKey => Enters ? "interaction.enter_theater" : "interaction.exit_theater";

        internal static TheaterDoor Build(Transform parent, PlayerDoorActionPlan plan, bool enters) =>
            Create<TheaterDoor>(parent, plan, enters, enters ? "Theater Entrance" : "Theater Exit");

        protected override void CommitTransition()
        {
            if (Enters) GameSessionState.EnterTheater();
            else GameSessionState.PrepareTheaterReturn();
        }
    }
}
