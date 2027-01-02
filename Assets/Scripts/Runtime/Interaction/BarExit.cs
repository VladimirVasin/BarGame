using UnityEngine;
using System.Collections.Generic;

namespace BarPromenade
{
    public sealed class BarExit : MonoBehaviour, IInteractable
    {
        internal BarCrowdController Crowd { get; set; }
        public string PromptKey => "interaction.exit_bar";
        public Vector3 InteractionPosition => transform.position;

        public bool TryBeginClosingExit(PlayerInteractor interactor, IReadOnlyList<Vector3> waypoints, int count)
        {
            return CanInteract(interactor) && GetComponent<PlayerDoorActionTarget>().TryBegin(
                interactor, () => CompleteDoorAction(interactor), waypoints, count);
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            PlayerDoorActionTarget doorAction =
                GetComponent<PlayerDoorActionTarget>();
            return !SceneTransitionService.IsTransitioning && (!Crowd || !Crowd.UsingEntrance) &&
                   doorAction != null &&
                   doorAction.CanInteract(interactor);
        }

        public void Interact(PlayerInteractor interactor)
        {
            Vector3 playerPosition = interactor == null
                ? Vector3.zero
                : interactor.transform.position;
            GameLog.Info(
                "interaction",
                "bar_exit_requested",
                GameLog.Field(
                    "bar_id",
                    GameSessionState.ActiveBarId),
                GameLog.Field(
                    "intoxication",
                    GameSessionState.IntoxicationLevel),
                GameLog.Field(
                    "drinks_consumed",
                    GameSessionState.DrinksConsumed),
                GameLog.Field("player_x", playerPosition.x),
                GameLog.Field("player_z", playerPosition.z));
            if (!CanInteract(interactor))
            {
                GameLog.Info(
                    "interaction",
                    "bar_exit_result",
                    GameLog.Field("accepted", false),
                    GameLog.Field(
                        "reason",
                        "transition_busy"),
                    GameLog.Field("operation_id", string.Empty));
                return;
            }

            GetComponentInParent<BarArrivalPresentation>()?.Skip();
            PlayerDoorActionTarget doorAction =
                GetComponent<PlayerDoorActionTarget>();
            if (!doorAction.TryBegin(
                    interactor,
                    () => CompleteDoorAction(interactor)))
            {
                LogResult(false, string.Empty, "door_action_rejected");
            }
        }

        private void CompleteDoorAction(PlayerInteractor interactor)
        {
            bool accepted = SceneTransitionService.BeginBarPassage(
                GetComponent<PlayerDoorActionTarget>(), interactor, out string operationId);
            LogResult(
                accepted,
                operationId,
                accepted ? "accepted" : "transition_rejected");
        }

        private static void LogResult(
            bool accepted,
            string operationId,
            string reason)
        {
            GameLog.Info(
                "interaction",
                "bar_exit_result",
                GameLog.Field(
                    "bar_id",
                    GameSessionState.ActiveBarId),
                GameLog.Field("accepted", accepted),
                GameLog.Field(
                    "operation_id",
                    operationId),
                GameLog.Field("reason", reason));
        }
    }
}
