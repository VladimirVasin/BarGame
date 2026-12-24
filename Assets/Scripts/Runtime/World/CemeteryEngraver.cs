using UnityEngine;
using static BarPromenade.CityPedestrianHandProps;

namespace BarPromenade
{
    /// <summary>Seated portrait artist. The workshop sockets own every contact in the work cycle.</summary>
    public sealed class CemeteryEngraver : MonoBehaviour
    {
        internal const string Art = "City/Engraver/Artist";
        private const float Cycle = 24f;
        internal const string Role = "cemetery.engraver";
        internal static readonly string[] Lines =
        {
            Role + ".line.01", Role + ".line.02", Role + ".line.03",
            Role + ".line.04", Role + ".line.05", Role + ".line.06"
        };
        private static int session = -1, nextLine;
        private readonly SpeechFaceAtlasPresenter faces = new();
        private NpcSpeechBubbleView bubbles;
        private NpcSpeaker speaker;
        private Transform listener;
        private bool declared;
        private float nextSpeech;
        private int faceCell = -1;
        private readonly Transform[] lead = new Transform[6];
        private Transform spine, chest, neck, head;
        private Quaternion spineBind, chestBind, neckBind, headRest, leadBind;
        private Vector3 rail, drawing, contact, leadEnd, leadScale;
        private Limb left, right;
        private Tool machine, brush;
        private SkinnedMeshRenderer body, face;
        private int gripL, gripR, brushGrip, sweep;
        private AudioSource sound;
        private CityWorkSoundPath soundPath;
        private Camera observer;
        private float nextSample, nextPowder;
        public bool Cutting { get; private set; }
        public Vector3 Needle => machine.Tip;

        public void Configure(Transform shell)
        {
            Transform Part(string id) => FindSocket(shell, id);
            Vector3 Anchor(string id) => transform.InverseTransformPoint(Part("ANCHOR_" + id).position);
            Vector3 seat = Anchor("Seat");
            rail = Anchor("HandLeft");
            contact = Anchor("Needle");
            drawing = Anchor("Drawing");
            leadEnd = Anchor("Lead");
            for (int i = 0; i < lead.Length; i++) lead[i] = Part("Lead" + i);
            leadBind = lead[0].rotation;
            leadScale = lead[0].localScale;
            machine = new Tool(Part("Engraver"), Part("ANCHOR_ToolRest"), .135f);
            brush = new Tool(Part("Brush"), Part("ANCHOR_BrushRest"), .206f);
            var artist = Instantiate(Resources.Load<GameObject>(Art), transform, false).transform;
            artist.localRotation = Quaternion.Euler(0, 180, 0);
            artist.localScale = Vector3.one * (1.60f / 1.754f);
            Transform Bone(string name) => FindSocket(artist, name);
            if (artist.TryGetComponent(out Animator animator)) animator.enabled = false;
            body = Bone("ArtistBody").GetComponent<SkinnedMeshRenderer>();
            face = Bone("GEO_FaceSurface").GetComponent<SkinnedMeshRenderer>();
            body.sharedMaterial = face.sharedMaterial = Resources.Load<Material>(Art);
            if (!faces.Configure(face, Art + "Faces", false))
                throw new System.InvalidOperationException("Missing engraver speech atlas.");
            gripL = body.sharedMesh.GetBlendShapeIndex("GripL");
            gripR = body.sharedMesh.GetBlendShapeIndex("GripR");
            brushGrip = body.sharedMesh.GetBlendShapeIndex("BrushGrip");
            sweep = body.sharedMesh.GetBlendShapeIndex("Sweep");
            var pelvis = Bone("pelvis");
            spine = Bone("spine"); chest = Bone("chest"); neck = Bone("neck"); head = Bone("head");
            spineBind = spine.localRotation; chestBind = chest.localRotation;
            neckBind = neck.localRotation;
            headRest = Quaternion.Inverse(artist.rotation) * head.rotation;
            var feet = Anchor("Feet");
            float ankle = transform.InverseTransformPoint(Bone("foot.L").position).y;
            artist.position += transform.TransformPoint(seat + new Vector3(0, .056f, .085f)) - pelvis.position;
            // The imported bounds describe the standing bind pose. Include the lean and far wrist.
            body.localBounds = SeatedBounds(body, new Vector3(.42f, .76f, -.13f), new Vector3(1.39f, 1.55f, 1.2f));
            face.localBounds = SeatedBounds(face, new Vector3(.33f, 1.24f, -.19f), new Vector3(.66f, .54f, .69f));
            foreach (var side in new[] { ".L", ".R" })
            {
                float sign = side == ".L" ? -1 : 1;
                var leg = new Limb(artist, side, false);
                leg.Solve(transform.TransformPoint(feet + new Vector3(sign * .124f, ankle, sign * .04f)),
                    Quaternion.AngleAxis(sign * 9, transform.up) * leg.End.rotation,
                    transform.TransformPoint(seat + new Vector3(sign * .21f, .18f, .66f)));
            }
            left = new Limb(artist, ".L", true);
            right = new Limb(artist, ".R", true);
            sound = Part("Engraver").gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.clip = Resources.Load<AudioClip>("City/Engraver/Needle");
            soundPath = new CityWorkSoundPath(sound, CityWorkAudio.Configure(sound, true, 7600, 10, false));
            Sample(0);
        }

        private Bounds SeatedBounds(SkinnedMeshRenderer skin, Vector3 centre, Vector3 size)
        {
            var toBone = skin.rootBone.worldToLocalMatrix * transform.localToWorldMatrix;
            var result = new Bounds(toBone.MultiplyPoint3x4(centre), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) - .5f, ((i >> 1) & 1) - .5f, ((i >> 2) & 1) - .5f);
                result.Encapsulate(toBone.MultiplyPoint3x4(centre + Vector3.Scale(corner, size)));
            }
            return result;
        }

        private void LateUpdate()
        {
            if (!body) return;
            if (GameTimeScaleRuntime.IsPaused || Time.timeScale == 0f)
            {
                Silence();
                return;
            }
            if (Time.time < nextSample) return;
            if (!observer || !observer.isActiveAndEnabled) observer = Camera.main;
            float distance = observer ? (observer.transform.position - transform.position).sqrMagnitude : float.MaxValue;
            if (distance > 18 * 18)
            {
                Silence();
                Withdraw();
                nextSample = Time.time + .2f;
                return;
            }
            nextSample = Time.time + (distance > 64 ? .1f : 0f);
            AdvanceSpeech();
            Sample(Time.time);
            bool brushing = Mathf.Repeat(Time.time, Cycle) is > 14f and < 16f;
            if ((Cutting || brushing) && Time.time >= nextPowder)
            {
                nextPowder = Time.time + (brushing ? .085f : .155f);
                Vector3 normal = transform.TransformDirection(new Vector3(0f, .809f, -.588f));
                Vector3 point = (brushing ? brush.Tip : Needle) + normal * .008f;
                CityContactAir.Dust(point, normal + Vector3.up * .35f,
                    brushing ? .082f : .056f, 2, stone: true);
            }
            if (!Cutting || distance > 100) Silence();
            else
            {
                soundPath.Apply(.48f, transform);
                if (!sound.isPlaying) sound.Play();
            }
        }

        public void Bind(NpcSpeechBubbleView view, Transform player, Camera camera)
        {
            bubbles = view;
            listener = player;
            observer = camera;
            speaker = new NpcSpeaker(this, head, Role, NpcEarshotProfile.Room, RussianVocalizerGender.Female);
            if (session == GameSessionState.SessionGeneration) return;
            session = GameSessionState.SessionGeneration;
            nextLine = (int)((uint)GameSessionState.CitySeed % Lines.Length);
        }

        private void AdvanceSpeech()
        {
            var local = listener ? transform.InverseTransformPoint(listener.position) : Vector3.positiveInfinity;
            if (!bubbles || !bubbles.isActiveAndEnabled || !bubbles.RenderEnabled ||
                SceneTransitionService.IsTransitioning || BarMinigameModalLock.IsAnyLocked ||
                Mathf.Abs(local.x) > 2.1f || local.z < -2.6f || local.z > 1.8f || Mathf.Abs(local.y) > 2.5f)
            {
                Withdraw();
                return;
            }
            // Speak during a break in the work. A missed admission never spends a line.
            float phase = Mathf.Repeat(Time.time, Cycle);
            if (Time.time < nextSpeech || phase < 10.4f || phase > 17.2f || AudioListener.pause ||
                NpcSpeechBubbleView.IsPresentingAt(head)) return;
            string key = Lines[nextLine];
            string line = LocalizationService.Get(key);
            if (line == key) return;
            if (!declared) declared = bubbles.DeclareSpeaker(speaker);
            if (!declared || !bubbles.ShowAt(this, line, Time.unscaledTime, 6.3f)) return;
            nextLine = (nextLine + 1) % Lines.Length;
            nextSpeech = Time.time + 29f;
        }

        private void Withdraw()
        {
            if (declared && bubbles) bubbles.WithdrawSpeaker(this);
            declared = false;
            if (face && faceCell != 0 && faces.ApplyCell(0)) faceCell = 0;
        }

        private void OnDisable()
        {
            Silence();
            Withdraw();
        }

        private void Silence()
        {
            if (sound && sound.isPlaying) sound.Stop();
        }

        private static float Ease(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        private static float Window(float t, float a, float b, float c, float d) =>
            Ease(t, a, b) - Ease(t, c, d);

        public void Sample(float seconds)
        {
            float t = Mathf.Repeat(seconds, Cycle);
            float glance = Window(t, 4, 4.65f, 5.25f, 6);
            float rest = Window(t, 17, 18.1f, 20.6f, 21.7f);
            float tuck = Window(t, 17.5f, 18.3f, 18.75f, 19.44f);
            float reach = Window(t, 10, 11.65f, 22.35f, 24);
            float dust = Window(t, 13, 14, 16, 17);
            float change = reach - dust;
            float breath = Mathf.Sin(seconds * 1.93f);
            float lean = 30 - 3 * glance - 9 * change - 17 * rest + breath * .8f;
            float turn = 19 * (change - rest) - 13 * glance - 8 * (1 - change);
            spine.localRotation = spineBind;
            chest.localRotation = chestBind;
            neck.localRotation = neckBind;
            spine.rotation = Quaternion.AngleAxis(turn, transform.up) *
                Quaternion.AngleAxis(lean * .51f, transform.right) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(lean * .49f, transform.right) * chest.rotation;

            // Draw short, overlapping strokes along the inclined face of the slab.
            Vector3 up = Quaternion.AngleAxis(-36, Vector3.right) * Vector3.forward;
            Vector3 normal = Vector3.Cross(up, Vector3.right);
            float stroke = Mathf.Repeat(t, 6) * Mathf.PI / 3;
            var point = contact + Vector3.right * (.04f + .018f * Mathf.Sin(stroke * 4) + .002f * Mathf.Sin(stroke * 40))
                + up * (-.105f + .024f * Mathf.Sin(stroke) + .003f * Mathf.Sin(stroke * 16));
            Cutting = reach == 0 && glance == 0;
            Vector3 shaft = new Vector3(.49f, .66f, -.57f).normalized;
            var grip = point + normal * (.078f * glance) + machine.Length * shaft;
            machine.Place(transform, grip, shaft, 1 - reach);
            FlexLead(machine.Tip + machine.Direction * .31f);
            Vector3 bristles = contact + Vector3.right * (.033f + .095f * Mathf.Cos(7 * t)) - up * .09f + normal * .010f;
            brush.Place(transform, bristles + shaft * brush.Length, shaft, dust);
            float swap = Window(t, 12, 12.8f, 17.25f, 18);
            float open = Window(t, 11.66f, 12, 12.77f, 13) + Window(t, 17, 17.26f, 22, 22.34f);
            Vector3 hand = Vector3.Lerp(machine.Centre, brush.Centre, swap);
            hand += transform.up * (.066f * open + .025f * Mathf.Sin(swap * Mathf.PI));
            hand = Vector3.Lerp(hand, transform.TransformPoint(new Vector3(.51f, rail.y, rail.z)), rest);
            var axis = Vector3.Slerp(machine.Direction, brush.Direction, swap);
            // The grip axis runs from thumb to little finger. Close from the artist's
            // right, rolling the knuckles over the handle on the way to the cradle.
            var inward = Vector3.Slerp(-transform.right, transform.forward, change);
            var grasp = Quaternion.LookRotation(-axis, inward);
            var relaxed = Quaternion.LookRotation(transform.right, -transform.up);
            right.Hold(hand, Quaternion.Slerp(grasp, relaxed, rest),
                transform.TransformPoint(new Vector3(.93f, .58f, -.34f)));

            var focus = Vector3.Lerp(Vector3.Lerp(point, transform.InverseTransformPoint(hand), change), drawing, glance);
            var eye = transform.InverseTransformPoint(head.position) + new Vector3(0, .09f, .056f);
            var look = Vector3.Slerp(focus - eye, new Vector3(-.21f, -.13f, 1), rest);
            var aim = Quaternion.LookRotation(look);
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, aim.eulerAngles.x), 4, 45);
            float yaw = Mathf.Clamp(Mathf.DeltaAngle(0, aim.eulerAngles.y), -54, 61);
            neck.rotation = transform.rotation * Quaternion.Euler((pitch - lean) * .46f, (yaw - turn) * .5f, 0) *
                Quaternion.Inverse(transform.rotation) * neck.rotation;
            head.rotation = transform.rotation * Quaternion.Euler(pitch, yaw, -6 + 9 * glance) *
                Quaternion.Euler(0, 180, 0) * headRest;
            Vector3 temple = head.position + transform.TransformDirection(
                Quaternion.Euler(pitch, yaw, -6) * new Vector3(-.118f, .089f, .055f - .09f * Ease(t, 18.25f, 18.84f)));
            var palm = Vector3.Lerp(transform.TransformPoint(rail), temple, tuck);
            left.Hold(palm, Quaternion.LookRotation(Vector3.Slerp(transform.right, -transform.forward, tuck),
                Vector3.Slerp(-transform.up, transform.right, tuck)),
                transform.TransformPoint(new Vector3(-.06f, .61f, -.46f)));
            float closure = 100 - open * (83 + 14 * Mathf.Sin(t * 9));
            body.SetBlendShapeWeight(gripR, closure * (1 - swap));
            body.SetBlendShapeWeight(brushGrip, closure * swap);
            body.SetBlendShapeWeight(gripL, 14 + 15 * tuck);
            body.SetBlendShapeWeight(sweep, 13 + 10 * breath + 72 * Window(t, 18.25f, 18.85f, 20, 22));
            var expression = declared && bubbles && bubbles.TryGetSpeechFaceSample(this, out var sample)
                ? SpeechFaceAnimation.Resolve(sample, SpeechFaceProfile.CanneryWoman, seconds)
                : SpeechFaceAnimation.ResolveListening(SpeechFaceProfile.CanneryWoman, seconds);
            if (faceCell != expression.AtlasCell && faces.Apply(expression)) faceCell = expression.AtlasCell;
        }

        private void FlexLead(Vector3 start)
        {
            Vector3 end = transform.TransformPoint(leadEnd);
            Vector3 last = start;
            for (int i = 0; i < lead.Length; i++)
            {
                float t = (i + 1f) / lead.Length;
                var next = Vector3.Lerp(start, end, t) + transform.TransformDirection(new Vector3(.048f, .07f, -.054f))
                    * (4 * t * (1 - t));
                var span = next - last;
                lead[i].SetPositionAndRotation(last, Quaternion.FromToRotation(transform.right, span) * leadBind);
                lead[i].localScale = new Vector3(leadScale.x * (span.magnitude + .001f) / .1f, leadScale.y, leadScale.z);
                last = next;
            }
        }

        private sealed class Tool
        {
            private readonly Transform tool, dock;
            private readonly Quaternion bind;
            private readonly Vector3 offset;
            internal readonly float Length;
            internal Vector3 Centre, Direction;
            internal Vector3 Tip => Centre - Direction * Length;

            internal Tool(Transform tool, Transform dock, float length)
            {
                this.tool = tool; this.dock = dock; Length = length;
                bind = tool.rotation;
                offset = tool.position - dock.position;
            }

            internal void Place(Transform site, Vector3 grip, Vector3 shaft, float weight)
            {
                Centre = Vector3.Lerp(dock.position, site.TransformPoint(grip), weight)
                    + site.up * (.115f * Mathf.Sin(weight * Mathf.PI));
                Direction = site.TransformDirection(Vector3.Slerp(Vector3.right, shaft, weight));
                var rotation = Quaternion.FromToRotation(site.right, Direction);
                tool.SetPositionAndRotation(Centre + rotation * offset, rotation * bind);
            }
        }

        private sealed class Limb
        {
            private readonly Transform upper, lower;
            private readonly Quaternion upperBind, lowerBind, palmBind;
            private readonly Vector3 toGrip;
            internal readonly Transform End;

            internal Limb(Transform model, string side, bool arm)
            {
                Transform Bone(string key) => FindSocket(model, key + side);
                upper = Bone(arm ? "upper_arm" : "thigh");
                lower = Bone(arm ? "forearm" : "shin");
                End = Bone(arm ? "hand" : "foot");
                upperBind = upper.localRotation;
                lowerBind = lower.localRotation;
                if (!arm) return;
                var centre = Bone("ANCHOR_HandGripCentre").position;
                var axis = Bone("ANCHOR_HandGripAxis").position - centre;
                var palm = Bone("ANCHOR_HandGripPalm").position - centre;
                palmBind = Quaternion.Inverse(Quaternion.LookRotation(axis, palm)) * End.rotation;
                toGrip = Quaternion.Inverse(End.rotation) * (centre - End.position);
            }

            internal void Hold(Vector3 grip, Quaternion frame, Vector3 hint)
            {
                Quaternion rotation = frame * palmBind;
                Solve(grip - rotation * toGrip, rotation, hint);
            }

            internal void Solve(Vector3 target, Quaternion rotation, Vector3 hint)
            {
                upper.localRotation = upperBind;
                lower.localRotation = lowerBind;
                // Start on the bend plane so identical samples are independent of frame rate.
                Vector3 reach = target - upper.position;
                float a = Vector3.Distance(upper.position, lower.position);
                float b = Vector3.Distance(lower.position, End.position);
                float along = Mathf.Clamp((a * a - b * b + reach.sqrMagnitude) / (2 * reach.magnitude), 0, a);
                Vector3 bend = reach.normalized * along + Vector3.ProjectOnPlane(hint - upper.position, reach).normalized
                    * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, bend) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(End.position - lower.position, target - lower.position) * lower.rotation;
                LimbTwoBoneIk.Solve(upper, lower, End, target, rotation, hint);
            }
        }
    }
}
