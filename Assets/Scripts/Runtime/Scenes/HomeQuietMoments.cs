using UnityEngine;

namespace BarPromenade
{
    // The room owns the response to what was seen. No story flag, clock
    // change or automatic escalation of the player's chosen apartment.
    [DefaultExecutionOrder(380)]
    internal sealed class HomeQuietMoments : MonoBehaviour
    {
        internal const string FloorId = "home-door-floor";
        internal static float Wear => Mathf.InverseLerp(1, 7, GameSessionState.HomeAppearanceDayNumber);
        internal CityBenchSitInteraction Floor { get; private set; }
        internal bool ByDoor => Floor && Floor.IsSeated;
        internal HomeMirrorPause Mirror { get; private set; }
        internal float Shock { get; private set; }
        internal float Miss { get; private set; }
        private HomeInteriorRoot home;
        private Player3DCharacterPresentation hero;
        private VillageWorkroomHandContacts hands;
        private BoxCollider trigger;
        private bool framing, lying, creak;
        private float age, lens;
        private Pose source;
        private readonly Vector3 floorHip = new(.68f, .125f, .46f);

        internal void Initialize(HomeInteriorRoot room)
        {
            home = room;
            hero = (Player3DCharacterPresentation)home.Player.Visual;
            hero.Quiet = this;
            var host = new GameObject("Rest against bedroom door");
            host.transform.SetParent(room.transform, false);
            var plan = new CityBenchSitPlan(new CityBenchSeat(FloorId,
                room.transform.TransformPoint(floorHip - Vector3.up * CityBenchSitPlan.SeatClearance),
                .84f, .34f, 0f, Vector3.back));
            trigger = host.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = host.transform.InverseTransformPoint(plan.EntryRootPosition) + Vector3.up * .7f;
            trigger.size = new Vector3(.85f, 1.55f, .85f);
            trigger.enabled = false;
            Floor = host.AddComponent<CityBenchSitInteraction>();
            Floor.Initialize(room.Player, room.AnimatedInteraction, plan);
            Floor.SeatedChanged += SeatChanged;
            var atSink = new GameObject("Mirror Pause");
            atSink.transform.SetParent(room.transform, false);
            Mirror = atSink.AddComponent<HomeMirrorPause>();
            Mirror.Initialize(room);
            recline = new Recline(home.Bed);
            home.Player.Interactor.RestAction = RestAction;
            gameObject.AddComponent<HomePracticalLighting>().Initialize(room);
        }

        internal void Remember(float strength)
        {
            Shock = Miss = strength;
        }

        internal float TakeMiss()
        {
            float strength = Miss;
            Miss = 0f;
            return strength;
        }

        private void SeatChanged(CityBenchSitInteraction seat, bool seated) => trigger.enabled = seated;

        // Hand equipment can defer F until the held item is put away.
        private Recline recline;
        private sealed class Recline : IInteractable
        {
            private readonly HomeBedInteraction bed;
            internal Recline(HomeBedInteraction bed) => this.bed = bed;
            public string PromptKey => bed.PromptKey;
            public Vector3 InteractionPosition => bed.InteractionPosition;
            public bool CanInteract(PlayerInteractor interactor) => bed && bed.CanInteract(interactor) && !bed.Resting;
            public void Interact(PlayerInteractor interactor) => bed.LieAwake();
        }

        private IInteractable RestAction(IInteractable target)
        {
            if (!isActiveAndEnabled || !home || !home.IsInitialized || home.AnimatedInteraction.IsActive ||
                !home.Player.Motor.InputEnabled || home.InteractionPrompt.HasHeldPage) return null;
            if (ReferenceEquals(target, home.LockedRoomDoor) && home.LockedRoomDoor.Inspection.Visits > 0)
                return Floor;
            if (ReferenceEquals(target, home.Bed)) return recline;
            return ReferenceEquals(target, home.TeethBrushing) ? Mirror : null;
        }

        internal void PoseFloor(PlayerAnimatedInteractionPhase phase, float t, Transform left, Transform right)
        {
            float amount = phase == PlayerAnimatedInteractionPhase.Looping ? 1 :
                phase == PlayerAnimatedInteractionPhase.Entering ? Ease(.51f, .98f, t) : 1 - Ease(.01f, .46f, t);
            if (amount <= 0f) return;
            var anchors = hero.Registry.Anchors;
            var root = home.Player.GameObject.transform;
            float breath = Mathf.Sin(age * 1.3f);
            anchors.Spine.rotation = Quaternion.AngleAxis(amount * (-4 + 9 * Wear + breath), root.right) *
                anchors.Spine.rotation;
            anchors.Head.rotation = Quaternion.AngleAxis(amount * (15 + Wear * 9 + 2 * breath), root.right) *
                anchors.Head.rotation;
            Bend(left, -.17f, .39f);
            Bend(right, .18f, .755f);
            hands ??= new VillageWorkroomHandContacts(root, hero.Registry);
            if (hero.SeatHandFree(false))
                hands.Apply(null, left.parent.position + root.forward * .055f + Vector3.up * .035f,
                    Ease(.62f, 1f, amount));
            if (hero.SeatHandFree(true))
                hands.Apply(anchors.Pelvis.position + root.right * .235f + root.forward * .16f -
                    Vector3.up * .062f, null, amount);

            void Bend(Transform foot, float side, float depth)
            {
                var shin = foot.parent;
                Vector3 sole = Floor.Plan.ActionHipPosition + root.right * side + root.forward * depth;
                sole.y = .105f;
                var rotation = root.rotation * Quaternion.Euler(depth > .6f ? -52 : 0, side * 43, 0);
                // Preserve the imported ankle basis. Extend the far leg heel first.
                var pivot = Vector3.Lerp(foot.position, sole, amount);
                pivot.y = Mathf.Max(.10f, pivot.y);
                LimbTwoBoneIk.Solve(shin.parent, shin, foot, pivot,
                    Quaternion.Slerp(Quaternion.identity, rotation * Quaternion.Inverse(root.rotation), amount) * foot.rotation,
                    sole + Vector3.up + root.right * side, 1f, .995f, true);
            }
        }

        private static float Ease(float start, float end, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        private void LateUpdate()
        {
            if (!home || !home.IsInitialized) return;
            var action = home.AnimatedInteraction;
            if (!home.Bed.Resting && !Floor.OwnsActiveInteraction)
            {
                Release();
                return;
            }
            if (action.Phase == PlayerAnimatedInteractionPhase.Positioning || GameTimeScaleRuntime.IsPaused ||
                home.CameraFollow.PresentationSuspended) return;
            if (!framing)
            {
                var camera = home.CameraFollow.Camera;
                source = new Pose(camera.transform.position, camera.transform.rotation);
                lens = camera.fieldOfView;
                lying = home.Bed.Resting;
                age = 0;
                creak = false;
                framing = true;
            }
            bool loop = action.Phase == PlayerAnimatedInteractionPhase.Looping;
            float w = loop ? 1f : action.Phase == PlayerAnimatedInteractionPhase.Entering ?
                Ease(.03f, .96f, action.PhaseProgress) : 1f - Ease(.08f, .98f, action.PhaseProgress);
            if (loop) age += Time.deltaTime;
            var anchors = hero.Registry.Anchors;
            Vector3 eye, aim;
            float fov, roll;
            if (lying)
            {
                float breathe = Mathf.Sin(age * 1.46f);
                float turn = Ease(4, 7, age % 22) - Ease(13, 18, age % 22);
                var center = home.Bed.Plan.ActionHipPosition;
                eye = center + new Vector3(.68f - .37f * turn, 1.82f, .3f + .13f * breathe);
                aim = center + Vector3.forward * .09f;
                fov = 61 - 6 * turn;
                roll = -1.5f * turn;
                if (loop)
                {
                    hero.TrySetSleepBodyPresentation(this, 0, 0, age);
                    hero.TrySetContextualFacialExpression(this, age % 7.6f > 6.45f ?
                        PlayerFacialExpression.ClosedBlink : PlayerFacialExpression.Watchful);
                    anchors.Chest.rotation = Quaternion.AngleAxis(11 * turn, Vector3.forward) * anchors.Chest.rotation;
                    anchors.Head.rotation = Quaternion.AngleAxis(23 * turn, Vector3.forward) * anchors.Head.rotation;
                }
            }
            else
            {
                float drift = Ease(0, 20, age);
                eye = Floor.Plan.ActionHipPosition + new Vector3(-.46f - drift * .34f, .48f, -1.58f - 1.33f * drift);
                aim = Floor.Plan.ActionHipPosition + Vector3.up * (.48f + .13f * drift);
                fov = 51 + drift * 5;
                roll = -1.5f + drift;
                if (age > 5.5f && !creak)
                {
                    creak = true;
                    RetroAudio.PlayAt(RetroSfxId.RopeCreak, home.LockedRoomDoor.transform.position, .095f);
                }
            }
            var rotation = Quaternion.LookRotation(aim - eye, lying ? Vector3.right : Vector3.up)
                * Quaternion.Euler(0, 0, roll);
            home.CameraFollow.SetFixedPose(Vector3.Lerp(source.position, eye, w),
                Quaternion.Slerp(source.rotation, rotation, w), Mathf.Lerp(lens, fov, w));
        }

        private void Release()
        {
            if (!framing) return;
            framing = false;
            if (hero && lying)
            {
                hero.ReleaseSleepBodyPresentation(this);
                hero.ReleaseContextualFacialExpression(this);
            }
            if (home && home.FixedCamera) home.FixedCamera.RestoreGameplayCamera();
        }

        private void OnDisable()
        {
            Release();
            if (trigger) trigger.enabled = false;
        }
        private void OnDestroy()
        {
            if (home && home.Player.Interactor) home.Player.Interactor.RestAction = null;
            if (Floor) Floor.SeatedChanged -= SeatChanged;
            if (hero) hero.Quiet = null;
        }
    }
}
