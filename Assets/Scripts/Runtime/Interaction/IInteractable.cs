using UnityEngine;

namespace BarPromenade
{
    public interface IInteractable
    {
        string PromptKey { get; }
        Vector3 InteractionPosition { get; }
        bool CanInteract(PlayerInteractor interactor);
        void Interact(PlayerInteractor interactor);
    }

    // A temporary E action can leave the original action on Q at the same trigger.
    internal interface IContextualInteractionOverride
    {
        IInteractable PrimaryOverride { get; }
    }

    // An additional Q action with no trigger of its own. E and prompt clicks stay on the owner.
    internal interface IAlternateInteraction
    {
        IInteractable Alternate { get; }
    }

    /// <summary>
    /// The nearest eligible target chooses a shared family identity, then
    /// its highest-priority action. Null keeps distance-only selection.
    /// </summary>
    public interface IPrioritizedInteractable
    {
        object InteractionPriorityGroup { get; }
        int InteractionPriority { get; }
    }

    /// <summary>
    /// Lets a seat retain the ordinary interaction prompt while a seated
    /// activity temporarily changes what E does. The seat stays the sole
    /// input consumer, so one press cannot both close a menu and stand up.
    /// </summary>
    public interface ISeatedInteractionHandler
    {
        string SeatedPromptKey { get; }
        bool CanHandleSeatedInteraction(PlayerInteractor interactor);
        void HandleSeatedInteraction(PlayerInteractor interactor);
    }

    /// <summary>A seat can preserve a held item while its own timeline moves the body.</summary>
    public interface IHandEquipmentSeat
    {
        bool AllowsHandEquipment { get; }
    }
}
