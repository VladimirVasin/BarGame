using UnityEngine;

namespace BarPromenade
{
    public sealed class StairwellApartmentEntrance :
        MonoBehaviour,
        IInteractable
    {
        public string PromptKey => "interaction.enter_apartment";
        public Vector3 InteractionPosition => transform.position;

        public bool CanInteract(PlayerInteractor interactor)
        {
            PlayerDoorActionTarget doorAction =
                GetComponent<PlayerDoorActionTarget>();
            return !SceneTransitionService.IsTransitioning &&
                   doorAction != null &&
                   doorAction.CanInteract(interactor);
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor))
            {
                return;
            }

            SceneTransitionService.BeginApartmentPassage(GetComponent<PlayerDoorActionTarget>(), interactor);
        }
    }
}
