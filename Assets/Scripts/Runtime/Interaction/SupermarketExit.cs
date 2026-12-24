using UnityEngine;

namespace BarPromenade
{
    public sealed class SupermarketExit :
        MonoBehaviour,
        IInteractable
    {
        private InteriorHingedDoorInteraction door;
        public string PromptKey => "interaction.exit_supermarket";
        public Vector3 InteractionPosition => transform.position;
        public void Initialize(InteriorHingedDoorInteraction entranceDoor) => door = entranceDoor;

        public bool CanInteract(PlayerInteractor interactor) =>
            isActiveAndEnabled && (!door || (door.IsClosed && door.CanInteract(interactor))) &&
            TryGetComponent(out PlayerDoorActionTarget target) && target.CanInteract(interactor);

        public void Interact(PlayerInteractor interactor)
        {
            if (CanInteract(interactor))
                GetComponent<PlayerDoorActionTarget>().TryBegin(interactor, () => CompleteDoorAction(interactor));
        }

        private static void CompleteDoorAction(
            PlayerInteractor interactor)
        {
            PlayerMotor motor = interactor == null
                ? null
                : interactor.GetComponent<PlayerMotor>();
            motor?.SetInputEnabled(false);
            bool accepted = SceneTransitionService.RequestDoorLoad(
                SceneIds.City,
                DoorTransitionDirection.ExitBuilding,
                out string operationId);
            if (accepted)
            {
                GameSessionState.PrepareSupermarketReturn();
            }
            else
            {
                motor?.SetInputEnabled(true);
            }

            GameLog.Info(
                "interaction",
                "supermarket_exit_result",
                GameLog.Field("accepted", accepted),
                GameLog.Field("operation_id", operationId));
        }
    }
}
