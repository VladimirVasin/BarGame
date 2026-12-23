using UnityEngine;

namespace BarPromenade
{
    /// <summary>Face the right aisle wall from the entrance crossing. One continuous world rig crosses its threshold.</summary>
    [DefaultExecutionOrder(80)]
    public sealed partial class ChurchConfessionInteraction : MonoBehaviour, IInteractable
    {
        private static readonly Vector3 Center = ChurchInteriorLayoutPlanner.BoothCenter;
        private static readonly Vector3 Dock = Center + new Vector3(-1.15f, PlayerFactory.GroundedRootOffset, .56f);
        private static readonly Vector3 Kneeling = Center + new Vector3(0, .488f, .42f);
        private static readonly PlayerAnimatedInteractionPose Standing = new PlayerAnimatedInteractionPose(
            Dock, Quaternion.Euler(0f, 90f, 0f), PlayerCharacterDimensions.GetUprightPelvisPosition(Dock));
        private static readonly PlayerAnimatedInteractionPelvisTransition Path =
            new PlayerAnimatedInteractionPelvisTransition(
                new Vector3(Kneeling.x, Standing.HipPosition.y, Kneeling.z),
                .66f, .73f, .27f, .34f, .26f, .96f, .04f, .74f);
        private static readonly string[] Clips = { "ConfessionEnter", "ConfessionLoop", "ConfessionExit" };
        // Slow only the entrance. The same normalized time drives the clip,
        // curtain folds, camera, kneeling and threshold audio.
        private const float EntrySeconds = 8f;
        internal const float BlackoutSeconds = 120f;
        private static readonly PlayerAnimatedInteractionDefinition Action =
            new PlayerAnimatedInteractionDefinition(Clips[0], Clips[1], Clips[2], 48, 48f / EntrySeconds, 48, 12f, 48, 12f);

        private ChurchInteriorRoot church;
        private PlayerAnimatedInteractionController controller;
        private PleatedCurtain curtain;
        private bool cameraOwned;
        private Pose orbit;
        private float lens, exitCrop;
        private Player3DCharacterPresentation hero;
        private Transform head, shoulder, elbow, wrist, grip;
        private float shotTime;
        private enum Shot { Listening, FirstReply, LastReply, Waiting }
        private Shot shot;
        private const float SubtitleInset = 10f;
        private readonly DialogueChoicePanel choices = new();
        private DialogueCursor conversation;
        private ChurchBlackout arrival;
        internal bool StreetPrepared => arrival?.Prepared == true;
        private PlayerCoordinatesHud coordinates;
        private bool restoreCoordinates, restoreStatus;
        internal bool Choosing => conversation?.Current.Kind == DialogueNodeKind.Choice;
        internal Rect ChoicesRect => choices.Bounds;
        internal int ChoiceCount => Choosing ? conversation.Current.Choices.Count : 0;
        private static readonly DialogueChoice Leave = new("church.leave", "exit");
        internal static readonly DialogueGraph Conversation = new("listen",
            DialogueNode.Line("listen", DialogueSpeaker.Npc, "church.confessor.listen", "start"),
            DialogueNode.Choice("start",
                new DialogueChoice("church.reply.first", "begin"),
                new DialogueChoice("church.reply.hear", "hear"),
                new DialogueChoice("church.reply.silence", "wait"), Leave),
            DialogueNode.Line("begin", DialogueSpeaker.Hero, "church.reply.first", "advice"),
            DialogueNode.Line("hear", DialogueSpeaker.Hero, "church.reply.hear", "yes"),
            DialogueNode.Line("advice", DialogueSpeaker.Npc, "church.confessor.begin", "answer"),
            DialogueNode.Line("yes", DialogueSpeaker.Npc, "church.confessor.hear", "answer"),
            DialogueNode.Choice("answer",
                new DialogueChoice("church.reply.last", "minute"),
                new DialogueChoice("church.reply.cannot", "cannot"),
                new DialogueChoice("church.reply.silence", "wait"), Leave),
            DialogueNode.Line("minute", DialogueSpeaker.Hero, "church.reply.last", "wait"),
            DialogueNode.Line("cannot", DialogueSpeaker.Hero, "church.reply.cannot", "wait"),
            DialogueNode.Choice("wait", Leave),
            DialogueNode.End("exit"));

        public bool Occupied { get; private set; }
        public string PromptKey => Occupied ? string.Empty : "interaction.confess";
        public Vector3 InteractionPosition => Dock;

        internal static ChurchConfessionInteraction Create(ChurchInteriorRoot root)
        {
            var anchor = new GameObject("Entrance confessional");
            anchor.transform.SetParent(root.Room, false);
            anchor.transform.position = Dock + Vector3.up * .8f;
            var trigger = anchor.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(.52f, 1.5f, .85f);
            var interaction = anchor.AddComponent<ChurchConfessionInteraction>();
            interaction.Initialize(root);
            return interaction;
        }

        private void Initialize(ChurchInteriorRoot root)
        {
            church = root;
            controller = root.Player.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            var rig = root.Player.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            foreach (ChurchRendererBinding part in root.World.Registry.RendererBindings)
                if (part.SourceName == "INT_ConfessionCurtain") curtain = new PleatedCurtain(part.Renderer.GetComponent<MeshFilter>());
            if (curtain == null || controller == null || !ChurchActionBank.Attach(
                rig, "Player/ChurchConfession",
                Clips, "church", Clips[1], 4f, 4f))
                throw new System.InvalidOperationException("Missing church curtain or Hero V2 confession clips.");
            hero = root.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
            head = rig.Anchors.Head;
            grip = rig.Anchors.LeftGrip;
            BindReaction(rig);
            if (!rig.TryGetPart(Player3DAnatomicalPart.LeftUpperArm, out var upper) ||
                !rig.TryGetPart(Player3DAnatomicalPart.LeftForearm, out var lower) ||
                !rig.TryGetPart(Player3DAnatomicalPart.LeftHand, out var hand))
                throw new System.InvalidOperationException("The curtain needs the left arm of Hero V2.");
            shoulder = upper.Bone;
            elbow = lower.Bone;
            wrist = hand.Bone;
            if (!root.Service.Answer.DeclareSpeaker(new NpcSpeaker(root.Player.Interactor, head,
                NpcVoiceCatalog.HeroMutterDesignId, NpcEarshotProfile.Conversation)))
                throw new System.InvalidOperationException("Missing confessional reply speaker.");
            controller.PhaseChanged += PhaseChanged;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (!isActiveAndEnabled || church == null || interactor == null || interactor != church.Player.Interactor ||
                !interactor.InputEnabled || controller == null || !controller.isActiveAndEnabled ||
                SceneTransitionService.IsTransitioning || CounterMenuInput.IsBlockedByOtherUi()) return false;
            if (Occupied) return false;
            Vector3 delta = interactor.transform.position - Dock;
            return ChurchServiceTime.ConfessionOpen(GameSessionState.GameTimeOfDayMinutes) &&
                !controller.IsActive && !church.CameraFollow.FixedPoseActive && Mathf.Abs(delta.y) < .34f &&
                Mathf.Abs(delta.z) <= .83f && delta.x >= -1.25f && delta.x <= .22f;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            if (!controller.BeginPositioned(Action, Standing, Kneeling, Standing, Path, .34f)) return;
            Occupied = true;
            coordinates = church.Player.GameObject.GetComponent<PlayerCoordinatesHud>();
            restoreCoordinates = coordinates && coordinates.enabled;
            restoreStatus = church.IntoxicationHud.Visible;
            if (coordinates) coordinates.enabled = false;
            church.IntoxicationHud.Visible = false;
            church.InteractionPrompt.SetPrompt(string.Empty);
            church.IntoxicationStatus.Mutter?.Silence();
            church.Service.Screen(true);
        }

        private void PhaseChanged(PlayerAnimatedInteractionPhase phase)
        {
            if (!Occupied) return;
            if (phase == PlayerAnimatedInteractionPhase.Looping)
            {
                seatedSeconds = 0f;
                arrival = new ChurchBlackout();
                nextSob = FirstSobSeconds;
                conversation = new DialogueCursor(Conversation);
                PresentNode();
            }
            if (phase == PlayerAnimatedInteractionPhase.Exiting)
            {
                exitCrop = church.CameraFollow.FixedPoseCrop;
                StopReaction();
                church.Music.SetPlaybackSuppressed(true);
                EndConversation();
            }
            if (phase == PlayerAnimatedInteractionPhase.Idle) Release();
        }

        private static float Ease(float start, float end, float time) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

        // One continuous acceleration. At 16:9 a quarter of the frame is
        // masked at 52 seconds (4:3), with no hold or cut at that point.
        internal static float CropAt(float seconds)
        {
            float t = Mathf.Clamp01(seconds / BlackoutSeconds);
            return t * (.25f + .75f * t);
        }

        private void FrameDialogue(float crop)
        {
            var canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            float width = Screen.width;
            if (GraphicsEffectsSettings.AspectRatio43Enabled)
                width = Mathf.Min(width, Screen.height * (4f / 3f));
            // Contract the panels with the picture, then keep the text and
            // hit targets legible over the matte until the very last frame.
            float available = Mathf.Floor(width * (1f - crop) / canvas.Scale - 16f);
            church.Service.Answer.SubtitleWidth = Mathf.Clamp(available, 204f, 412f);
            if (Choosing && shot != Shot.Waiting)
                choices.SetWidth(Mathf.Clamp(available, 204f, 328f));
        }

        private void LateUpdate()
        {
            if (!Occupied || controller.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
            // Present a completely black frame before committing the City
            // arrival. A normal exit always unwinds the crop it started from.
            if (controller.Phase == PlayerAnimatedInteractionPhase.Looping &&
                church.CameraFollow.FixedPoseCrop >= 1f)
            {
                if (!GameTimeScaleRuntime.IsPaused && !SceneTransitionService.IsTransitioning &&
                    !arrival.TryStart()) controller.RequestExit();
                return;
            }
            if (!cameraOwned)
            {
                Camera camera = church.CameraFollow.Camera;
                orbit = new Pose(camera.transform.position, camera.transform.rotation);
                lens = camera.fieldOfView;
                cameraOwned = true;
            }
            float t = controller.Phase == PlayerAnimatedInteractionPhase.Looping ? 1f :
                controller.Phase == PlayerAnimatedInteractionPhase.Exiting ? 1f - controller.ClipProgress :
                controller.ClipProgress;
            church.Service.SetCurtain(Ease(.28f, .425f, t));
            church.Service.Cast.SetBoothLight(t >= .425f);
            // The pelvis crosses the curtain at 42% of the entrance. A cancelled
            // approach or an open curtain alone must never start the theme.
            if (t >= .425f && controller.Phase != PlayerAnimatedInteractionPhase.Exiting &&
                church.Music.IsPlaybackSuppressed) church.Music.SetPlaybackSuppressed(false);
            // The camera follows the shoulder through the open fabric before it drops back.
            curtain.Sample(t);

            float hold = Ease(.075f, .13f, t) * (1f - Ease(.27f, .34f, t));
            if (hold > 0f)
            {
                Vector3 target = curtain.HandContact + (wrist.position - grip.position);
                LimbTwoBoneIk.Solve(shoulder, elbow, wrist, target, wrist.rotation,
                    elbow.position, hold, .985f, true);
            }

            float frame = Ease(0f, .16f, t);
            float step = Ease(.30f, .63f, t);
            float turn = Ease(.50f, .78f, t);
            float kneel = Ease(.73f, .96f, t);
            float reveal = Mathf.Lerp(1.49f, .75f, Ease(.29f, .51f, t));
            Vector3 eye = Center + Vector3.Lerp(new Vector3(-2.49f, 1.60f, reveal),
                new Vector3(-.505f, 1.61f, .75f), step) + new Vector3(0f, -.21f, -.025f) * kneel;
            Vector3 focus = Center + Vector3.Lerp(new Vector3(-.76f + step * .87f, 1.39f, .44f),
                new Vector3(0f, 1.43f - .09f * kneel, -.76f), turn);
            float fov = 59f + 15f * step - 26f * kneel;
            float roll = -1.7f * turn * (1f - kneel);
            if (controller.Phase == PlayerAnimatedInteractionPhase.Looping)
            {
                if (!GameTimeScaleRuntime.IsPaused)
                {
                    AdvanceShot();
                    if (controller.Phase == PlayerAnimatedInteractionPhase.Looping)
                    {
                        AdvanceReaction(Time.deltaTime);
                        if (seatedSeconds >= 12f) arrival.Advance();
                    }
                }
                if (shot == Shot.FirstReply || shot == Shot.LastReply)
                {
                    // Cut inside the grille. Short-side framing leaves space behind
                    // his head. The second, lower reverse angle closes in on him.
                    bool first = shot == Shot.FirstReply;
                    eye = Center + (first ? new Vector3(-.465f, 1.315f, -.13f)
                        : new Vector3(.445f, 1.04f, -.112f));
                    focus = head.position + new Vector3(0f, first ? .111f : .094f, -.068f);
                    fov = (first ? 46f : 42f) - 2f * Ease(0, 4f, shotTime);
                    roll = first ? -2.6f : 3.1f;
                }
                if (Wiping) FrameReaction(ref eye, ref focus, ref fov, ref roll);
                Sway(ref eye, ref roll);
            }
            float crop = controller.Phase == PlayerAnimatedInteractionPhase.Exiting
                ? exitCrop * Ease(0f, 1f, t)
                : CropAt(controller.Phase == PlayerAnimatedInteractionPhase.Looping
                    ? EntrySeconds + seatedSeconds : EntrySeconds * t);
            church.CameraFollow.FixedPoseCrop = crop;
            if (conversation != null) FrameDialogue(crop);
            float offset = controller.Phase != PlayerAnimatedInteractionPhase.Looping ? 0f :
                Wiping ? 6f : shot == Shot.FirstReply ? -12.5f : shot == Shot.LastReply ? 11.5f : 0f;
            offset *= 1f - Ease(.28f, .76f, crop);
            Quaternion view = Quaternion.LookRotation(focus - eye) * Quaternion.Euler(0f, offset, roll);
            church.CameraFollow.SetFixedPose(Vector3.Lerp(orbit.position, eye, frame),
                Quaternion.Slerp(orbit.rotation, view, frame), Mathf.Lerp(lens, fov, frame));
        }

        private void PresentNode(string question = null)
        {
            var lines = church.Service.Answer;
            shotTime = 0;
            var node = conversation.Current;
            if (node.Kind == DialogueNodeKind.Choice)
            {
                if (node.Id == "wait") shot = Shot.Waiting;
                choices.Open(node, SubtitleInset, shot == Shot.Waiting ? 102f : 328f);
                lines.SubtitleBottom = choices.Bounds.yMin - 6f;
                lines.HeldSubtitle = question;
                GameCursor.Capture(this, CursorLockMode.None, true);
                return;
            }
            lines.HeldSubtitle = null;
            lines.SubtitleBottom = RetroUiTheme.LogicalHeight - SubtitleInset;
            bool own = node.Speaker == DialogueSpeaker.Hero;
            shot = !own ? Shot.Listening : node.NextId == "wait" ? Shot.LastReply : Shot.FirstReply;
            Object speaker = own ? church.Player.Interactor : church.Service.Cast.ConfessorHead;
            string text = LocalizationService.Get(node.TextKey);
            if (!lines.ShowAt(speaker, text, Time.unscaledTime,
                    SpeechDelivery.ResolveSpokenDuration(text, SpeechDelivery.ReadingTailSeconds)))
            {
                conversation = new DialogueCursor(Conversation, "wait");
                PresentNode();
            }
        }

        internal bool Choose(int index)
        {
            if (!Choosing || !choices.Ready || GameTimeScaleRuntime.IsPaused || church.CameraFollow.FixedPoseCrop >= 1f ||
                controller.Phase != PlayerAnimatedInteractionPhase.Looping || index < 0 || index >= ChoiceCount)
                return false;
            if (conversation.Current.Choices[index] == Leave)
                return Wiping ? controller.RequestExitWithPoseTransition(1f, .26f) : controller.RequestExit();
            if (!conversation.Select(index)) return false;
            StopReaction();
            GameCursor.Release(this);
            PresentNode();
            return true;
        }

        private void OnGUI()
        {
            if (Occupied && church.CameraFollow.FixedPoseCrop >= 1f && !GameTimeScaleRuntime.IsPaused)
            {
                TransitionBlackoutOverlay.Draw(1f);
                return;
            }
            if (Choosing && choices.Draw()) Choose(choices.Selected);
        }

        private void AdvanceShot()
        {
            shotTime += Time.unscaledDeltaTime;
            if (conversation == null) return;
            if (Choosing)
            {
                // Entry input never doubles as a command to leave.
                if (choices.ReadConfirm() && !GameInput.WasPressed(GameInputAction.Interact, GameInputContext.Menu))
                    Choose(choices.Selected);
                return;
            }
            var lines = church.Service.Answer;
            var node = conversation.Current;
            bool own = node.Speaker == DialogueSpeaker.Hero;
            Object speaker = own ? church.Player.Interactor : church.Service.Cast.ConfessorHead;
            if (!lines.IsShowing(speaker))
            {
                if (own) hero.ReleaseSpeechFace(this);
                conversation.CompleteLine();
                PresentNode(own ? null : LocalizationService.Get(node.TextKey));
            }
            else if (own && lines.TryGetSpeechFaceSample(speaker, out var sample))
                hero.TrySetSpeechFace(this, SpeechFaceAnimation.Resolve(sample, SpeechFaceProfile.Hero, shotTime));
        }

        private void EndConversation()
        {
            arrival?.Dispose();
            arrival = null;
            conversation = null;
            shot = Shot.Waiting;
            shotTime = 0;
            GameCursor.Release(this);
            if (hero) hero.ReleaseSpeechFace(this);
            if (church && church.Service && church.Service.Answer)
            {
                church.Service.Answer.HeldSubtitle = null;
                church.Service.Answer.DismissAll();
            }
        }

        private void Release()
        {
            Occupied = false;
            StopReaction();
            EndConversation();
            if (coordinates) coordinates.enabled = restoreCoordinates;
            if (church && church.IntoxicationHud) church.IntoxicationHud.Visible = restoreStatus;
            curtain?.Sample(0f);
            if (church && church.Service && church.Service.Cast) church.Service.Cast.SetBoothLight(false);
            if (church != null)
            {
                if (church.Music != null) church.Music.SetPlaybackSuppressed(true);
                if (cameraOwned && church.CameraFollow != null) church.CameraFollow.ReleaseFixedPoseToOrbit();
                if (church.Service != null) church.Service.Screen(false);
            }
            cameraOwned = false;
        }

        private void OnDisable()
        {
            if (!Occupied) return;
            if (controller != null) controller.CancelActiveInteraction();
            if (Occupied) Release();
        }

        private void OnDestroy()
        {
            if (controller != null) controller.PhaseChanged -= PhaseChanged;
        }

        // Match the 24 pleats in church_metric_geometry. Keep the textile's
        // original UVs as each pleat trades width for depth around the hand.
        private sealed class PleatedCurtain
        {
            private const int Columns = 25, Rows = 6, Side = Columns * Rows;
            private const float Pitch = .0525f, Depth = .036f;
            private readonly MeshFilter filter;
            private readonly Mesh closed, moving;
            private readonly Vector3[] points = new Vector3[2 * Side];
            private readonly Matrix4x4 boothToMesh;
            private float last;
            public Vector3 HandContact { get; private set; } = Center + new Vector3(-.72f, 1.245f, .43f);

            public PleatedCurtain(MeshFilter filter)
            {
                this.filter = filter;
                closed = filter.sharedMesh;
                // Imported mesh axes and scale can differ from the room's metres.
                boothToMesh = filter.transform.worldToLocalMatrix *
                    Matrix4x4.Translate(Center + new Vector3(-.74f, 0, 1.06f));
                moving = new Mesh { name = "Gathered confessional curtain" };
                moving.MarkDynamic();
                filter.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(moving);
                var uv = new Vector2[points.Length];
                var indices = new int[12 * (Rows - 1) * (Columns - 1)];
                int i = 0;
                for (int row = 0; row < Rows; ++row)
                for (int col = 0; col < Columns; ++col)
                {
                    int a = row * Columns + col;
                    uv[a] = uv[a + Side] = new Vector2(Center.z + 1.06f - col * Pitch, Height(row)) / .55f;
                    if (row == Rows - 1 || col == Columns - 1) continue;
                    int b = a + Columns;
                    indices[i++] = a; indices[i++] = b; indices[i++] = a + 1;
                    indices[i++] = b; indices[i++] = b + 1; indices[i++] = a + 1;
                    indices[i++] = Side + a; indices[i++] = Side + a + 1; indices[i++] = Side + b;
                    indices[i++] = Side + b; indices[i++] = Side + a + 1; indices[i++] = Side + b + 1;
                }
                moving.vertices = points;
                moving.uv = uv;
                moving.triangles = indices;
            }

            private static float Height(int row) => Mathf.Lerp(.056f, 2.161f, row / (Rows - 1f));

            public void Sample(float time)
            {
                if (!filter) return;
                float t = Mathf.Clamp(time, .13f, .84f);
                if (t == last || (t >= .31f && t <= .65f && last >= .31f && last <= .65f)) return;
                last = t;
                float handPitch = Mathf.Lerp(Pitch, .0078f, Ease(.13f, .27f, t));
                HandContact = Center + new Vector3(-.72f, 1.245f, 1.06f - 12 * handPitch);
                if (t <= .13f || t >= .84f)
                {
                    filter.sharedMesh = closed;
                    return;
                }
                for (int row = 0; row < Rows; ++row)
                {
                    float y = Height(row);
                    float lag = .022f * Mathf.Abs(y - 1.245f);
                    float pull = Ease(.13f + lag, .27f + lag, t) * (1 - Ease(.65f + lag, .81f + lag, t));
                    float pitch = Mathf.Lerp(Pitch, .0078f, pull);
                    float depth = Mathf.Sqrt(Pitch * Pitch + Depth * Depth - pitch * pitch);
                    for (int col = 0; col < Columns; ++col)
                    {
                        int a = row * Columns + col;
                        float x = .02f + (col & 1) * depth;
                        points[a] = boothToMesh.MultiplyPoint3x4(new Vector3(x, y, -col * pitch));
                        points[a + Side] = boothToMesh.MultiplyPoint3x4(new Vector3(x + .01f, y, -col * pitch));
                    }
                }
                moving.SetVertices(points);
                moving.RecalculateBounds();
                moving.RecalculateNormals();
                moving.RecalculateTangents();
                filter.sharedMesh = moving;
            }
        }
    }
}
