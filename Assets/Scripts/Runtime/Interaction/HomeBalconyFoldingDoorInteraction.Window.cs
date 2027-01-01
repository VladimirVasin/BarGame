using UnityEngine;

namespace BarPromenade
{
    public sealed partial class HomeBalconyFoldingDoorInteraction
    {
        private WindowLook window;
        internal bool LookingOutside => window != null && window.Active;
        internal bool WindowBraced => LookingOutside && window.Braced;
        private bool WindowAvailable => window != null && !LookingOutside && !IsOutside && !IsSealed &&
            IsClosed && GameSessionState.HomeAppearanceDayNumber < HomeApartmentDayRules.LastDayNumber;
        IInteractable IAlternateInteraction.Alternate => WindowAvailable ? window : null;

        // The clear lane is in front of the folding leaves. Keep the stance
        // off the radiator and side table and the camera inside the flat.
        private sealed class WindowLook : IInteractable
        {
            private readonly HomeBalconyFoldingDoorInteraction door;
            private readonly Player3DAssetRegistry rig;
            private readonly Player3DProceduralLocomotionLayer layer;
            private NpcHeroUpperBodyPose.Binding pose;
            private Pose source;
            private float lens;
            private bool framing;
            internal bool Active { get; private set; }
            internal bool Braced { get; private set; }
            public string PromptKey => door.PromptKey;
            public Vector3 InteractionPosition => door.InteractionPosition;

            internal WindowLook(HomeBalconyFoldingDoorInteraction owner, Player3DAssetRegistry registry)
            {
                door = owner;
                rig = registry;
                layer = ((Player3DCharacterPresentation)door.player.Visual).Layer;
            }

            public bool CanInteract(PlayerInteractor interactor) =>
                door.WindowAvailable && door.CanInteract(interactor) && door.follow &&
                !door.follow.PresentationSuspended && !door.follow.FixedPoseActive &&
                !door.follow.TargetLockActive && !door.follow.FreeAimActive;

            public void Interact(PlayerInteractor interactor)
            {
                if (!CanInteract(interactor) || !PlayerDialogueActions.TryAttach(rig)) return;
                pose ??= new NpcHeroUpperBodyPose.Binding(rig.ModelRoot);
                var dock = door.FloorPose(-.54f, door.width * .5f - .18f, 90f);
                var staging = NarrativeStagingPlan.Standing(
                    dock.position - Vector3.up * PlayerFactory.GroundedRootOffset, dock.rotation, default, default);
                if (!door.controller.BeginPositioned(PlayerDialogueActions.CreateListeningDefinition(1.95f, 1.55f),
                    staging.Entry, staging.ActionHip, staging.Exit)) return;
                Active = true;
                interactor.SetInteractionFilter(this, candidate => ReferenceEquals(candidate, door));
            }

            internal void Present()
            {
                var actor = door.controller;
                var follow = door.follow;
                if (!actor || !actor.IsActive || !follow || !follow.isActiveAndEnabled ||
                    SceneTransitionService.IsTransitioning)
                {
                    door.Cancel();
                    return;
                }
                if (actor.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
                float progress = actor.Phase switch
                {
                    PlayerAnimatedInteractionPhase.Entering => actor.PhaseProgress,
                    PlayerAnimatedInteractionPhase.Looping => 1f,
                    PlayerAnimatedInteractionPhase.Exiting => 1f - actor.ClipProgress,
                    _ => 0f
                };
                pose.Capture();
                // The left palm settles first on the central pair of wooden
                // stiles. Then the shoulders follow, with both feet planted.
                float reach = Smooth((progress - .05f) / .52f);
                float lean = Smooth((progress - .40f) / .55f);
                Transform frame = door.transform;
                var spine = rig.Anchors.Spine;
                var head = rig.Anchors.Head;
                spine.rotation = Quaternion.AngleAxis(-8f * lean, frame.forward) * spine.rotation;
                head.rotation = Quaternion.AngleAxis(6f * lean, frame.forward) * head.rotation;
                var stile = door.PanelColliders[2];
                var contact = stile.transform.TransformPoint(new Vector3(-stile.size.x * .5f, 1.34f, .008f));
                Braced = layer.BraceDoor(new PlayerWallReachPose(false, contact, -frame.right,
                    reach, SurfaceGesture.Brace, 0f, 0f), reach);
                pose.IncludeContactCorrections();
                if (follow.PresentationSuspended) return;
                if (!framing)
                {
                    source = new Pose(follow.Camera.transform.position, follow.Camera.transform.rotation);
                    lens = follow.Camera.fieldOfView;
                    framing = true;
                }
                // Arc around the room side of the head, never through it or
                // through the glass. The hand and exterior share the shot.
                float t = Smooth(progress);
                Vector3 pivot = frame.TransformPoint(new Vector3(-.54f, 1.44f, door.width * .5f - .18f));
                Vector3 start = frame.InverseTransformDirection(source.position - pivot);
                float angle = Mathf.Lerp(Mathf.Atan2(start.z, -start.x), 1.09f, t);
                float radius = Mathf.Lerp(new Vector2(start.x, start.z).magnitude, 1.06f, t);
                Vector3 eye = pivot + frame.TransformDirection(new Vector3(
                    -Mathf.Cos(angle) * radius, Mathf.Lerp(start.y, .065f, t), Mathf.Sin(angle) * radius));
                eye = follow.ConstrainContextualCamera(pivot, eye);
                Vector3 aim = pivot + frame.right * (.31f * t) - Vector3.up * (.045f * t);
                if ((aim - eye).sqrMagnitude < .0001f) return;
                Quaternion rotation = Quaternion.LookRotation(aim - eye) *
                    Quaternion.Euler(0f, 0f, -1.2f * Mathf.Sin(t * Mathf.PI));
                follow.SetFixedPose(eye, Quaternion.Slerp(source.rotation, rotation, Smooth(t * 3f)),
                    Mathf.Lerp(lens, 46f, t));
            }

            internal void Release()
            {
                if (!Active) return;
                Active = Braced = false;
                pose.Restore();
                if (door.player.Interactor) door.player.Interactor.SetInteractionFilter(this, null);
                if (framing && door.follow) door.follow.ResumeApartmentOrbit();
                framing = false;
            }
        }
    }
}
