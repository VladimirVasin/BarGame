using UnityEngine;

namespace BarPromenade
{
    public abstract class PublicInteriorDoor : MonoBehaviour, IInteractable
    {
        private PlayerDoorActionTarget action;
        protected bool Enters { get; private set; }
        protected abstract string Interior { get; }
        protected abstract void CommitTransition();
        public abstract string PromptKey { get; }
        public Vector3 InteractionPosition => transform.position;

        protected static T Create<T>(Transform parent, PlayerDoorActionPlan plan, bool enters, string name)
            where T : PublicInteriorDoor
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.transform.position = plan.InteractionPosition;
            var trigger = host.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = .85f;
            var door = host.AddComponent<T>();
            door.Enters = enters;
            door.action = host.AddComponent<PlayerDoorActionTarget>();
            door.action.Configure(plan);
            if (door is TheaterDoor)
                door.action.BindTravel(enters ? DoorView.TheaterIn : DoorView.TheaterOut,
                    plan.InteractionPosition - new Vector3(.16f, 1.05f, .14f));
            else if (door is CityHallDoor)
                door.action.BindTravel(enters ? DoorView.HallIn : DoorView.HallOut,
                    plan.InteractionPosition - new Vector3(.45f, 1.05f, enters ? .41f : .17f));
            else throw new System.InvalidOperationException("Missing public door shot");
            return door;
        }

        public bool CanInteract(PlayerInteractor interactor) =>
            !SceneTransitionService.IsTransitioning && action.CanInteract(interactor);

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            action.TryBegin(interactor, () =>
            {
                var motor = interactor.GetComponent<PlayerMotor>();
                motor.SetInputEnabled(false);
                if (SceneTransitionService.RequestDoorLoad(Enters ? Interior : SceneIds.City,
                    Enters ? DoorTransitionDirection.EnterBuilding : DoorTransitionDirection.ExitBuilding))
                {
                    CommitTransition();
                }
                else motor.SetInputEnabled(true);
            });
        }
    }
}
