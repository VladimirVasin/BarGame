using UnityEngine;

namespace BarPromenade
{
    public sealed class HomeExit : MonoBehaviour, IInteractable, IAlternateInteraction
    {
        private float wardrobeHintUntil;

        public string PromptKey
        {
            get
            {
                var outfit = GameSessionState.Outfit;
                if (outfit.IsDressed)
                    return GameInputDevice.UsingGamepad ? "interaction.exit_apartment" : "interaction.apartment_door";
                if (GameInputDevice.UsingGamepad) return "interaction.apartment_dress";
                if (!outfit.HasTop && outfit.Trousers == null && Time.unscaledTime < wardrobeHintUntil)
                    return "interaction.apartment_confirm_clothes";
                if (outfit.HasTop) return "interaction.apartment_need_trousers";
                return outfit.Trousers != null ? "interaction.apartment_need_top" : "interaction.apartment_need_clothes";
            }
        }

        public Vector3 InteractionPosition => transform.position;
        internal HomePeephole Peephole { get; private set; }
        IInteractable IAlternateInteraction.Alternate => Peephole;

        internal void Initialize(HomeInteriorRoot home)
        {
            var viewer = new GameObject("Door Peephole");
            viewer.transform.SetParent(transform, false);
            Peephole = viewer.AddComponent<HomePeephole>();
            Peephole.Initialize(home);
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            PlayerDoorActionTarget doorAction =
                GetComponent<PlayerDoorActionTarget>();
            return isActiveAndEnabled && !SceneTransitionService.IsTransitioning &&
                   doorAction != null &&
                   doorAction.CanInteract(interactor);
        }

        internal void RemindToDress()
        {
            // A feedback page would swallow Q while the reminder is visible.
            wardrobeHintUntil = Time.unscaledTime + 2.5f;
            RetroAudio.Play(RetroSfxId.UiCancel);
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
