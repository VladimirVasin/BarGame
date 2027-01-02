using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(260)]
    public sealed class HomeWardrobeInteraction : MonoBehaviour, IInteractable
    {
        private const float Duration = 1.32f;
        private static float AdjustmentSeconds => Mathf.Lerp(.68f, 1.32f, HomeQuietMoments.Wear);
        private readonly BarMinigameModalLock modal = new BarMinigameModalLock();
        private HomeInteriorRoot home;
        private PlayerWardrobe clothes;
        private Player3DCharacterPresentation visual;
        private Transform left, right;
        private Vector3 stand, handles;
        private Quaternion towardDoors;
        private Pose approachView;
        private float approachLens, amount, yaw, progress, reveal, adjust;
        private bool positioned, closing, adjustCollar, dragging, fitting, atHandles;
        private VillageWorkroomHandContacts hands;
        private NpcHeroUpperBodyPose.Binding pose;
        private Transform rightHand, rightUpper;
        private int selected;
        private HeroOutfit preview;
        private GUIStyle title, label, normal, highlighted;
        private static readonly string[] Slots = { "jacket", "shirt", "trousers", "boots" };
        private readonly string[] items = new string[4];
        private readonly string[] slotLabels = new string[4], itemLabels = new string[4];
        private string heading, clearLabel, applyLabel, cancelLabel, rotateLabel;

        public string PromptKey => "interaction.open_wardrobe";
        public Vector3 InteractionPosition => transform.TransformPoint(0, .95f, .37f);
        public bool IsOpen => modal.IsLocked && fitting && !closing;
        public bool IsActive => modal.IsLocked;

        internal static HomeWardrobeInteraction Build(Transform room, Vector3 center, HomeFurnitureFootprint furniture)
        {
            var host = new GameObject("Home Wardrobe");
            host.transform.SetParent(room, false);
            host.transform.localPosition = center;
            var volume = host.AddComponent<BoxCollider>();
            volume.center = Vector3.up * (furniture.Height * .5f);
            volume.size = furniture.Size;
            var wardrobe = host.AddComponent<HomeWardrobeInteraction>();
            wardrobe.left = Hinge("Left", -.687f);
            wardrobe.right = Hinge("Right", .687f);
            foreach (var part in HomeInteriorModelLibrary.Load().Parts)
            {
                Transform parent = part.group switch
                {
                    "wardrobe.case" => host.transform,
                    "wardrobe.Left" => wardrobe.left,
                    "wardrobe.Right" => wardrobe.right,
                    _ => null
                };
                if (parent) HomeAuthoredVisualFactory.Place(part, part.name, parent, part.Position, Vector3.one);
            }
            return wardrobe;

            Transform Hinge(string side, float x)
            {
                Transform pivot = new GameObject(side + " Hinge").transform;
                pivot.SetParent(host.transform, false);
                pivot.localPosition = new Vector3(x, 0f, .292f);
                return pivot;
            }
        }

        internal void Initialize(HomeInteriorRoot owner)
        {
            home = owner;
            visual = (Player3DCharacterPresentation)home.Player.Visual;
            clothes = visual.Registry.GetComponent<PlayerWardrobe>();
            home.Player.GameObject.GetComponent<PlayerWatchController>()?.PrepareFitting();
            stand = transform.TransformPoint(0, 0, 1.53f);
            handles = transform.TransformPoint(0, 0, .966f);
            towardDoors = transform.rotation * Quaternion.Euler(0, 180, 0);
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (!home || !clothes || !isActiveAndEnabled || !interactor || interactor != home.Player.Interactor ||
                SceneTransitionService.IsTransitioning || BarMinigameModalLock.IsAnyLocked ||
                home.AnimatedInteraction.IsActive || clothes.IsVisibilityLocked || clothes.HasAppearanceLease)
                return false;
            Vector3 local = transform.InverseTransformPoint(interactor.transform.position);
            return local.z > .35f && Mathf.Abs(local.x) < 1.3f && Mathf.Abs(local.y) < .5f;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor) || !modal.TryCaptureAndDisable(interactor, home.CameraFollow, home.IntoxicationHud))
                return;
            home.InteractionPrompt.SetPrompt(string.Empty);
            positioned = closing = adjustCollar = dragging = fitting = atHandles = false;
            yaw = amount = progress = reveal = adjust = 0;
            if (hands == null)
            {
                var rig = visual.Registry;
                hands = new VillageWorkroomHandContacts(home.Player.GameObject.transform, rig);
                pose = new NpcHeroUpperBodyPose.Binding(rig.ModelRoot);
                rightHand = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "hand.R");
                rightUpper = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "upper_arm.R");
            }
            selected = 0;
            heading = Text("title");
            clearLabel = Text("clear");
            applyLabel = Text("apply");
            cancelLabel = Text("cancel");
            rotateLabel = Text("rotate");
            for (int i = 0; i < Slots.Length; i++) slotLabels[i] = Text(Slots[i]);
            SetPreview(GameSessionState.Outfit);
        }

        internal void SetPreview(HeroOutfit outfit)
        {
            if (!IsActive || closing) return;
            clothes.Wear(outfit);
            preview = outfit;
            items[0] = outfit.Jacket;
            items[1] = outfit.Shirt;
            items[2] = outfit.Trousers;
            items[3] = outfit.Boots;
            for (int i = 0; i < items.Length; i++)
            {
                bool slippers = i == 3 && items[i] == null && preview.Slippers;
                itemLabels[i] = "<   " + Text(items[i] ?? (slippers ? "slippers" : "empty")) + "   >";
            }
        }

        internal void Close(bool apply)
        {
            if (!IsActive || closing) return;
            // Commit on «Готово». A blocked step back to the handles must not undo dressing.
            if (apply && IsOpen)
            {
                var previous = GameSessionState.Outfit;
                adjustCollar = preview.Jacket != null && preview.Jacket != previous.Jacket;
                if (!preview.Equals(previous)) adjust = AdjustmentSeconds;
                GameSessionState.Outfit = preview;
            }
            else SetOriginal();
            closing = true;
            dragging = false;
        }

        private void SetOriginal()
        {
            if (clothes) clothes.RestoreSessionWhenAvailable();
        }

        private void Update()
        {
            if (!IsActive) return;
            if (SceneTransitionService.IsTransitioning || GameSessionState.BlackoutPending ||
                clothes.HasAppearanceLease || clothes.IsVisibilityLocked)
            {
                Release();
                return;
            }
            if (GameInput.WasPressed(GameInputAction.Cancel)) Close(false);
            if (GameTimeScaleRuntime.IsPaused) return;
            float dt = Time.deltaTime;
            var motor = home.Player.Motor;
            stand.y = handles.y = motor.transform.position.y;
            if (closing)
            {
                if (!positioned) { Release(); return; }
                if (adjust > 0f) { adjust = Mathf.Max(0f, adjust - dt); return; }
                if (!atHandles)
                {
                    reveal = Mathf.MoveTowards(reveal, 0f, dt / .76f);
                    atHandles = motor.MoveTowardsInteractionPose(handles, towardDoors, dt);
                    if (motor.InteractionPoseMoveStalled) Release();
                    return;
                }
                progress = Mathf.MoveTowards(progress, 0f, dt / Duration);
                Animate(Mathf.InverseLerp(.31f, .92f, progress));
                if (progress <= 0) Release();
                return;
            }
            if (!positioned)
            {
                positioned = atHandles = motor.MoveTowardsInteractionPose(handles, towardDoors, dt);
                if (motor.InteractionPoseMoveStalled) Release();
                if (positioned)
                {
                    var camera = home.CameraFollow.Camera;
                    approachView = new Pose(camera.transform.position, camera.transform.rotation);
                    approachLens = camera.fieldOfView;
                }
                return;
            }
            if (progress < 1f)
            {
                progress = Mathf.MoveTowards(progress, 1f, dt / Duration);
                Animate(Mathf.InverseLerp(.31f, .92f, progress));
                return;
            }
            if (!fitting)
            {
                atHandles = false;
                reveal = Mathf.MoveTowards(reveal, 1f, dt / .76f);
                fitting = motor.MoveTowardsInteractionPose(stand, transform.rotation, dt, walkBackward: true)
                    && reveal >= 1f;
                if (motor.InteractionPoseMoveStalled) Release();
                return;
            }
            int vertical = GameInput.ReadMenuVerticalSelectionDelta(GameInputContext.Menu);
            int horizontal = GameInput.ReadMenuHorizontalSelectionDelta(GameInputContext.Menu);
            selected = (selected + vertical + 7) % 7;
            if (horizontal != 0 && selected < 4) Cycle(selected, horizontal);
            else if (GameInput.WasPressed(GameInputAction.Confirm)) Activate(selected);
            if (GameInput.ModalPointerPressed) dragging = GameInput.ModalPointerPosition.x > Screen.width * .46f;
            if (!GameInput.ModalPointerHeld) dragging = false;
            if (dragging) yaw -= GameInput.ReadContextualMouseDelta().x * 290f / Mathf.Max(1, Screen.width);
            var motorForTurn = home.Player.Motor;
            if (dragging || Quaternion.Angle(motorForTurn.transform.rotation,
                transform.rotation * Quaternion.Euler(0, yaw, 0)) > .01f)
                motorForTurn.MoveTowardsInteractionPose(stand, transform.rotation * Quaternion.Euler(0, yaw, 0), dt);
        }

        private void Animate(float value, bool silent = false)
        {
            if (!silent) InteriorHingedDoorInteraction.PlayMotion(amount, value, left.position);
            bool changeCoverage = (amount > 0f) != (value > 0f);
            amount = value;
            if (visual) visual.FittingWeight = Mathf.SmoothStep(0f, 1f, value);
            // Weapon simulation stops during the modal. Refresh the holster
            // at both boundaries, including a cancelled fitting.
            if (changeCoverage && home && home.Player.GameObject &&
                home.Player.GameObject.TryGetComponent<CombatActor>(out var actor))
                actor.UpdateConcealedEquipment();
            float angle = Mathf.SmoothStep(0, 106, amount);
            left.localRotation = Quaternion.Euler(0, -angle, 0);
            right.localRotation = Quaternion.Euler(0, angle, 0);
        }

        private void LateUpdate()
        {
            if (!IsActive || !positioned) return;
            pose.Restore();
            float grip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.025f, .30f, progress)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.60f, .87f, progress)));
            if (grip > 0f)
            {
                pose.Capture();
                // Facing the cupboard, his right hand is on the left leaf.
                var r = left.TransformPoint(.60f, 1.115f, .076f);
                var l = right.TransformPoint(-.60f, 1.065f, .076f);
                hands.Spine.rotation = Quaternion.AngleAxis(-12f * grip * (1f - amount), transform.right) *
                    hands.Spine.rotation;
                Lead(rightHand, rightUpper, hands.RightGrip, r, grip);
                Lead(hands.LeftHand, hands.LeftUpperArm, hands.LeftGrip, l, grip);
                hands.Apply(r, l, grip);
                pose.IncludeContactCorrections();
            }
            else if (adjust > 0f)
            {
                pose.Capture();
                var actor = home.Player.GameObject.transform;
                float u = 1f - adjust / AdjustmentSeconds;
                float pull = Mathf.Sin(Mathf.PI * u);
                bool collar = HomeQuietMoments.Wear < .7f && adjustCollar;
                Vector3 hem = actor.position + Vector3.up * ((collar ? 1.38f : .99f) - u * .105f)
                    + actor.forward * .19f;
                Vector3 side = actor.right * (collar ? .105f : .16f);
                hands.Apply(hem + side, hem - side, pull);
                pose.IncludeContactCorrections();
            }
            // Shoulder to the pulls, then back down the clear aisle for fitting.
            float enter = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .40f, progress));
            float wide = Mathf.SmoothStep(0, 1, .42f * amount + .58f * reveal);
            Vector3 eye = Vector3.Lerp(transform.TransformPoint(.94f, 1.46f, 1.78f),
                stand + transform.TransformVector(.06f, 1.18f, 2.47f), wide);
            Vector3 focus = Vector3.Lerp(transform.TransformPoint(0f, 1.12f, .45f),
                stand + transform.TransformVector(.64f, .87f, 0), wide);
            home.CameraFollow.SetFixedPose(Vector3.Lerp(approachView.position, eye, enter),
                Quaternion.Slerp(approachView.rotation, Quaternion.LookRotation(focus - eye, transform.up), enter),
                Mathf.Lerp(approachLens, Mathf.Lerp(54f, 46f, wide), enter));
        }

        private static void Lead(Transform hand, Transform upper, Transform socket, Vector3 at, float weight)
        {
            var align = Quaternion.FromToRotation(socket.position - hand.position, at - upper.position);
            hand.rotation = Quaternion.Slerp(Quaternion.identity, align, weight) * hand.rotation;
        }

        private void OnDisable() => Release();

        private void Release()
        {
            if (!IsActive) return;
            pose?.Restore();
            if (!closing) SetOriginal();
            if (home && home.Player.Motor) home.Player.Motor.CancelInteractionPoseMove();
            if (left && right) Animate(0, silent: true);
            else if (visual) visual.FittingWeight = 0f;
            modal.Restore();
            if (home && home.FixedCamera) home.FixedCamera.RestoreGameplayCamera();
        }

        private void Cycle(int slot, int step)
        {
            if (slot == 3)
            {
                int choices = GameSessionState.OwnsMartens ? 4 : 3;
                int worn = items[3] == null ? (preview.Slippers ? 1 : 0)
                    : items[3] == HeroOutfit.Sneakers ? 2 : 3;
                int nextFootwear = (worn + step + choices) % choices;
                items[3] = nextFootwear switch
                {
                    2 => HeroOutfit.Sneakers,
                    3 => HeroOutfit.Martens,
                    _ => null
                };
                RetroAudio.Play(RetroSfxId.WardrobeBoot);
                SetPreview(new HeroOutfit(items[0], items[1], items[2], items[3], nextFootwear == 1));
                return;
            }
            // Empty is one choice. The base garment is never offered as an item.
            int count = 1, current = 0;
            foreach (var item in clothes.Garments)
            {
                if (item.Slot != Slots[slot] || item.Id == "hero_briefs") continue;
                if (items[slot] == item.Id) current = count;
                count++;
            }
            int next = (current + step + count) % count;
            items[slot] = null;
            foreach (var item in clothes.Garments)
                if (item.Slot == Slots[slot] && item.Id != "hero_briefs" && --next == 0)
                {
                    items[slot] = item.Id;
                    break;
                }
            if (count > 1)
                RetroAudio.Play(slot == 2 ? RetroSfxId.WardrobeBelt : RetroSfxId.FittingCloth);
            SetPreview(new HeroOutfit(items[0], items[1], items[2], items[3], preview.Slippers));
        }

        private void Activate(int index)
        {
            if (index < 4) Cycle(index, 1);
            else if (index == 4)
            {
                if (items[0] != null || items[1] != null || items[2] != null || items[3] != null)
                    RetroAudio.Play(RetroSfxId.FittingCloth);
                SetPreview(default);
            }
            else Close(index == 5);
        }

        private static string Text(string key) => LocalizationService.Get("wardrobe." + key);

        private void OnGUI()
        {
            if (!IsOpen) return;
            using var input = RetroUiInput.Begin();
            var canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Matrix4x4 old = RetroUiTheme.BeginCanvas(canvas);
            int depth = GUI.depth;
            try
            {
                GUI.depth = -260;
                title ??= RetroUiTheme.CreateLabelStyle(17, TextAnchor.MiddleLeft, RetroUiTheme.AccentPale, true);
                label ??= RetroUiTheme.CreateLabelStyle(11, TextAnchor.MiddleLeft, RetroUiTheme.Text);
                normal ??= RetroItemPanel.CreateActionStyle(false);
                highlighted ??= RetroItemPanel.CreateActionStyle(true);
                RetroUiTheme.DrawPanel(new Rect(22, 36, 244, 284), RetroUiTheme.Panel, RetroUiTheme.FrameOuter);
                GUI.Label(new Rect(38, 46, 206, 27), heading, title);
                Vector2 mouse = RetroUiTheme.LogicalMousePosition(canvas);
                for (int i = 0; i < 4; i++)
                {
                    float top = 81 + i * 34;
                    GUI.Label(new Rect(38, top, 78, 26), slotLabels[i], label);
                    Button(i, new Rect(114, top, 136, 26), itemLabels[i]);
                }
                Button(4, new Rect(38, 224, 212, 26), clearLabel);
                Button(5, new Rect(38, 264, 103, 26), applyLabel);
                Button(6, new Rect(147, 264, 103, 26), cancelLabel);
                GUI.Label(new Rect(38, 293, 216, 19), rotateLabel, label);

                void Button(int index, Rect rect, string text)
                {
                    if (RetroUiInput.PointerMoved && rect.Contains(mouse)) selected = index;
                    bool focus = selected == index;
                    if (focus) RetroUiTheme.DrawSelection(rect, true);
                    else RetroUiTheme.DrawPanel(rect, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
                    if (RetroUiInput.Button(rect, text, focus ? highlighted : normal))
                    {
                        if (index < 4 && mouse.x < rect.center.x) Cycle(index, -1);
                        else Activate(index);
                    }
                }
            }
            finally
            {
                GUI.depth = depth;
                RetroUiTheme.EndCanvas(old);
            }
        }
    }
}
