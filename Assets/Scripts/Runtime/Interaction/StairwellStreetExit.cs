using UnityEngine;

namespace BarPromenade
{
    public sealed class StairwellStreetExit :
        MonoBehaviour,
        IInteractable
    {
        public string PromptKey => "interaction.exit_building";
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

            SceneTransitionService.BeginStreetPassage(GetComponent<PlayerDoorActionTarget>(), interactor);
        }
    }
}
