using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Couples one explicit door dock/facing plan to an ordinary interactable.
    /// The trigger transform itself is intentionally not treated as facing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerDoorActionTarget : MonoBehaviour
    {
        private PlayerDoorActionController activeController;
        private PlayerDoorActionPlan plan;
        private float initialVerticalTolerance =
            PlayerMotor.InteractionVerticalTolerance;

        internal DoorShot Shot { get; private set; }
        public Vector3 HandlePosition { get; private set; }
        internal PlayerDoorActionPlan Gesture => Shot != null ? gesture : plan;
        private PlayerDoorActionPlan gesture;
        public bool IsPerforming => activeController && activeController.IsOwnedBy(this);

        // Map the same local hardware point used by the insert into the
        // physical opening. The dock remains grounded on its original floor.
        internal void BindTravel(DoorView view, Vector3 sill, bool keepDock = false)
        {
            if (!IsConfigured) throw new InvalidOperationException("Configure the dock first.");
            Shot = DoorShot.Get(view);
            Quaternion outward = Quaternion.LookRotation(-plan.EntryFacingDirection);
            HandlePosition = sill + outward * Shot.grip;
            gesture = plan;
            if (keepDock) return;
            // Right-handed DoorUse. The elbow keeps some flex at contact.
            // At a left-hand latch the body turns inwards instead of standing
            // beyond the jamb. Keep the plan axis for destination arrivals.
            bool cross = Shot.grip.x > 0f;
            Vector3 dock = HandlePosition + outward * (cross
                ? new Vector3(-.09f, 0f, .56f) : new Vector3(.265f, 0f, .515f));
            dock.y = plan.EntryRootPosition.y;
            Vector3 facing = Quaternion.Euler(0f, cross ? -36f : 0f, 0f) * plan.EntryFacingDirection;
            gesture = PlayerDoorActionPlan.CreateStationary(plan.InteractionPosition, dock, facing);
        }

        // Door space looks out towards the actor. Pick a spot on the solid
        // stile above the latch or just inside the shoulder on a wide panel.
        internal static Vector3 PalmOffset(DoorShot shot)
        {
            // At a crossed grip the left shoulder is already over the latch.
            float reach = shot.grip.x > 0f ? .065f : .46f;
            float x = Mathf.Min(shot.grip.x + reach, shot.width * .5f - .095f);
            float depth = Mathf.Clamp(shot.grip.z - .077f, .022f, .065f);
            switch (shot.id)
            {
                case nameof(DoorView.BarIn): x = .18f; depth = .0425f; break;
                case nameof(DoorView.BarOut): x = .47f; depth = .0785f; break;
                case nameof(DoorView.StreetOut): x = -.14f; depth = .065f; break;
                case nameof(DoorView.StreetIn): x = .06f; depth = .05f; break;
                case nameof(DoorView.FlatIn): x = .025f; depth = .065f; break;
                case nameof(DoorView.FlatOut): x = .47f; depth = .026f; break;
                // The warehouse dock stands outside the latch stile. Brace
                // on the projecting architrave of the shared apartment door.
                case nameof(DoorView.WarehouseIn): x = .698f; depth = .15f; break;
            }
            return new Vector3(x, Mathf.Max(1.38f, shot.grip.y + .21f), depth);
        }

        internal PlayerWallReachPose Support(float weight)
        {
            Vector3 normal = -plan.EntryFacingDirection;
            Vector3 point;
            if (Shot != null)
                point = HandlePosition + Quaternion.LookRotation(normal) * (PalmOffset(Shot) - Shot.grip);
            else
            {
                point = plan.InteractionPosition + Vector3.Cross(Vector3.up, normal) * .17f;
                point.y = plan.EntryRootPosition.y + 1.34f;
            }
            return new PlayerWallReachPose(false, point, normal, weight, SurfaceGesture.Brace, 0f, 0f);
        }

        public bool IsConfigured { get; private set; }
        public PlayerDoorActionPlan Plan => plan;
        public float InitialVerticalTolerance =>
            initialVerticalTolerance;

        public void Configure(PlayerDoorActionPlan configuredPlan)
        {
            Configure(
                configuredPlan,
                PlayerMotor.InteractionVerticalTolerance);
        }

        public void Configure(
            PlayerDoorActionPlan configuredPlan,
            float configuredInitialVerticalTolerance)
        {
            configuredPlan.Validate(nameof(configuredPlan));
            if (float.IsNaN(configuredInitialVerticalTolerance) ||
                float.IsInfinity(configuredInitialVerticalTolerance) ||
                configuredInitialVerticalTolerance < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(configuredInitialVerticalTolerance));
            }

            CancelOwnedAction();
            Shot = null;
            plan = configuredPlan;
            initialVerticalTolerance =
                configuredInitialVerticalTolerance;
            IsConfigured = true;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (Shot == null && !TryGetComponent<LockedDoorInteraction>(out _) &&
                GetComponent<IInteractable>() != null)
                throw new InvalidOperationException("Unregistered scene door " + name);
            if (activeController != null &&
                !activeController.IsOwnedBy(this))
            {
                activeController = null;
            }

            if (!isActiveAndEnabled ||
                !IsConfigured ||
                interactor == null ||
                activeController != null)
            {
                return false;
            }

            PlayerDoorActionController controller =
                interactor.GetComponent<PlayerDoorActionController>();
            return controller != null && controller.CanBegin(this);
        }

        public bool TryBegin(
            PlayerInteractor interactor,
            Action completed,
            IReadOnlyList<Vector3> approachWaypoints = null,
            int approachWaypointCount = 0)
        {
            if (completed == null)
            {
                throw new ArgumentNullException(nameof(completed));
            }

            if (!CanInteract(interactor))
            {
                return false;
            }

            PlayerDoorActionController controller =
                interactor.GetComponent<PlayerDoorActionController>();
            activeController = controller;
            bool accepted = controller.TryBegin(
                this,
                Gesture,
                initialVerticalTolerance,
                () =>
                {
                    if (Shot == null && activeController == controller)
                    {
                        activeController = null;
                    }

                    completed();
                }, approachWaypoints, approachWaypointCount);
            if (!accepted)
            {
                activeController = null;
            }

            return accepted;
        }

        private void OnDisable()
        {
            CancelOwnedAction();
        }

        private void OnDestroy()
        {
            CancelOwnedAction();
        }

        private void CancelOwnedAction()
        {
            if (activeController == null)
            {
                return;
            }

            PlayerDoorActionController controller = activeController;
            activeController = null;
            controller.Cancel(this);
        }
    }
}
