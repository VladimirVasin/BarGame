using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class PawnshopExit : MonoBehaviour, IInteractable
    {
        private InteriorHingedDoorInteraction door;
        public string PromptKey => "pawnshop.exit.prompt";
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

        private static void CompleteDoorAction(PlayerInteractor interactor)
        {
            var motor = interactor.GetComponent<PlayerMotor>();
            motor?.SetInputEnabled(false);
            if (SceneTransitionService.RequestDoorLoad(SceneIds.City, DoorTransitionDirection.ExitPawnshop))
                GameSessionState.PreparePawnshopReturn();
            else motor?.SetInputEnabled(true);
        }
    }
}
