using UnityEngine;

namespace BarPromenade
{
    // Sample over DialogueTalk/Listen once the normal clip and both faces have settled.
    [DefaultExecutionOrder(320)]
    internal sealed partial class PawnshopArgument : MonoBehaviour
    {
        internal static readonly DialogueGraph Exchange = new DialogueGraph("empty",
            DialogueNode.Line("empty", DialogueSpeaker.Hero, "pawnshop.argument.empty", "hurry"),
            DialogueNode.Line("hurry", DialogueSpeaker.Npc, "pawnshop.argument.hurry", "enemy"),
            DialogueNode.Line("enemy", DialogueSpeaker.Hero, "pawnshop.argument.enemy", "elsewhere"),
            DialogueNode.Line("elsewhere", DialogueSpeaker.Npc, "pawnshop.argument.elsewhere", "last"),
            DialogueNode.Line("last", DialogueSpeaker.Hero, "pawnshop.argument.last", "end"),
            DialogueNode.End("end"));

        private CounterDialogue dialogue;
        private PlayerInteractor listener;
        private Player3DCharacterPresentation visual;
        private Transform root, chest, head, upper, elbow, wrist, leftUpper;
        private NpcHandPose hands;
        private AnatomicalHandFrame palm;
        private Quaternion chestBase, headBase, upperBase, elbowBase, wristBase, leftBase;
        private bool posed;
        private DialogueNode spoken;
        private float onset, firstWord;
        internal DialogueSessionController Session => dialogue?.Session;

        internal void Initialize(PlayerRuntime player, VillageResidentPresentation clerk)
        {
            dialogue = new CounterDialogue(this, clerk, DefaultNpcPopulation.PawnshopClerk);
            shop = GetComponentInParent<PawnshopInteriorRoot>();
            controller = player.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            listener = player.Interactor;
            root = player.GameObject.transform;
            visual = (Player3DCharacterPresentation)player.Visual;
            var registry = visual.Registry;
            chest = registry.Anchors.Chest;
            head = registry.Anchors.Head;
            upper = Bone(Player3DAnatomicalPart.RightUpperArm);
            elbow = Bone(Player3DAnatomicalPart.RightForearm);
            wrist = Bone(Player3DAnatomicalPart.RightHand);
            leftUpper = Bone(Player3DAnatomicalPart.LeftUpperArm);
            hands = registry.GetComponent<NpcHandPose>();
            palm = hands.GetAnatomicalFrame(false);
            Transform Bone(Player3DAnatomicalPart part) =>
                registry.TryGetPart(part, out var binding) ? binding.Bone : null;
        }

        internal bool Begin()
        {
            // Leave room in front of the counter for the forward lean and open palm.
            Vector3 approach = transform.position - transform.forward * .47f;
            return isActiveAndEnabled && GameSessionState.IsQuestActive(QuestId.FindAmmunition) &&
                dialogue.Begin(Exchange, listener, approach, transform.rotation, partitioned: true,
                    onLineCompleted: OnLineCompleted);
        }

        private void OnLineCompleted(DialogueNode next)
        {
            // The session's general close callback also fires for Escape and unload.
            if (next.Kind == DialogueNodeKind.End && GameSessionState.TryCompleteQuest(QuestId.FindAmmunition))
                ChangeAct(Act.WaitForRelease);
        }

        private static float Ease(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        private void LateUpdate()
        {
            if (!Session || !Session.IsActive || Session.Phase == DialoguePhase.Exiting)
            {
                if (spoken != null) ResetGesture();
                if (act != Act.Idle && !Session.IsActive) FrameAftermath();
                return;
            }
            if (Session.Phase == DialoguePhase.Speaking && spoken != Session.CurrentNode)
            {
                if (spoken == null) firstWord = Session.SpeechClock;
                spoken = Session.CurrentNode;
                onset = Session.SpeechClock;
            }
            if (spoken == null) return;
            float t = Session.SpeechClock - onset;
            float Beat(float a, float b, float c, float d) => Ease(a, b, t) * (1 - Ease(c, d, t));
            bool hero = spoken.Speaker == DialogueSpeaker.Hero;
            float demand = spoken.Id == "empty" ? Beat(0, .35f, 1.72f, 2.35f) : 0;
            float fist = spoken.Id == "enemy" ? Beat(.18f, .55f, 1.65f, 2.28f) : 0;
            float dismiss = spoken.Id == "last" ? Beat(0, .21f, .64f, 1.1f) : 0;
            float sweep = Ease(.22f, .62f, t);
            float jab = demand * (Beat(.28f,.44f,.55f,.8f) + Beat(1.12f,1.26f,1.43f,1.68f));
            float recoil = hero ? 0 : Beat(0,.24f,.39f,.8f);
            float pressure = Ease(0, .38f, Session.SpeechClock - firstWord) *
                (spoken.Id == "last" ? 1 - Ease(.61f, 1.36f, t) : 1);
            if (!posed)
            {
                chestBase = chest.localRotation;
                headBase = head.localRotation;
                upperBase = upper.localRotation;
                elbowBase = elbow.localRotation;
                wristBase = wrist.localRotation;
                leftBase = leftUpper.localRotation;
                posed = true;
            }

            Vector3 right = root.right, up = root.up, forward = root.forward;
            float lean = pressure * 6 + 7 * demand + 4 * jab + 3 * fist - 6 * recoil + dismiss * (12 - 21 * sweep);
            float turn = -6 * demand + 9 * fist + dismiss * Mathf.Lerp(-12, 20, sweep);
            chest.rotation = Quaternion.AngleAxis(turn, up) * Quaternion.AngleAxis(lean, right) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(-turn * .82f, up) *
                Quaternion.AngleAxis(-lean * .72f + jab * 4, right) * head.rotation;
            leftUpper.rotation = Quaternion.AngleAxis(-pressure * 9 - fist * 12, forward) * leftUpper.rotation;
            if (hands.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical))
                hands.SetOwnedGrip(this, true, pressure * .9f);
            if (hands.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical))
            {
                hands.SetOwnedGrip(this, false, Mathf.Clamp01(pressure * .55f + fist - demand - dismiss));
                float weight = demand + fist + dismiss;
                if (weight > 0) PoseArm(weight, fist > 0, dismiss > 0, jab, sweep);
            }
            var face = visual.CurrentSpeechFace;
            if (pressure > .5f && face.Expression == SpeechFaceExpression.Rest)
                visual.TrySetSpeechFace(Session, new SpeechFacePose(face.Mouth, SpeechFaceExpression.Skeptical));
        }

        private void PoseArm(float weight, bool fist, bool dismiss, float jab, float sweep)
        {
            Vector3 right = root.right, up = root.up, forward = root.forward;
            Vector3 offset = fist ? new Vector3(-.12f, -.12f, .27f) :
                dismiss ? Vector3.Lerp(new Vector3(-.11f, .03f, .35f), new Vector3(.32f, -.24f, .27f), sweep) :
                new Vector3(-.05f, -.15f + .055f * jab, .43f + .08f * jab);
            Vector3 centre = upper.position + root.rotation * offset;
            Vector3 normal = fist ? -right : dismiss ? forward : up;
            Vector3 fingers = fist ? up : dismiss ? Vector3.Slerp(up, right, sweep) : forward + up * .18f;
            var rotation = palm.ResolveHandRotation(normal, fingers);
            LimbTwoBoneIk.Solve(upper, elbow, wrist, palm.ResolveHandPosition(centre, rotation), rotation,
                upper.position + right * .24f - up * .38f - forward * .09f, weight, .98f, true);
        }

        internal void Unpose()
        {
            if (!posed) return;
            posed = false;
            if (!chest) return;
            chest.localRotation = chestBase;
            head.localRotation = headBase;
            upper.localRotation = upperBase;
            elbow.localRotation = elbowBase;
            wrist.localRotation = wristBase;
            leftUpper.localRotation = leftBase;
        }

        private void ResetGesture()
        {
            Unpose();
            if (hands)
            {
                hands.ReleaseGrip(this, false);
                hands.ReleaseGrip(this, true);
            }
            spoken = null;
        }

        internal void Stop()
        {
            ResetGesture();
            if (Session) Session.RestoreImmediate();
            StopAftermath();
        }

        private void OnDisable() => Stop();
    }
}
