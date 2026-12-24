using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>All motion is sampled from the service clock, including a mid-service arrival.</summary>
    public sealed class ChurchCast : MonoBehaviour
    {
        private static readonly Vector2[] Seats =
        {
            new(1.85f, ChurchInteriorLayoutPlanner.EntrancePewZ),
            new(-1.52f, ChurchInteriorLayoutPlanner.EntrancePewZ), new(-2.43f, ChurchInteriorLayoutPlanner.EntrancePewZ),
            new(1.35f, -2.3f), new(2.14f, -2.3f), new(-2.46f, -.9f),
            new(1.9f, -.9f), new(-1.53f, .5f), new(-2.35f, .5f),
            new(1.62f, 1.9f), new(2.48f, 1.9f), new(-1.6f, 1.9f),
            // Keep the second left pew and its entry lane free even during dismissal.
            new(-2.34f, 1.9f), new(2.64f, -.9f)
        };
        // Enter the far seats of each pair first. Reverse it at dismissal.
        private static readonly int[] Arrival = { 13, 12, 11, 9, 7, 8, 10, 5, 4, 2, 0, 3, 1, 6 };
        private readonly Seated[] parish = new Seated[DefaultNpcPopulation.ParishionerCount];
        private readonly Singer[] singers = new Singer[DefaultNpcPopulation.ChurchChoirCount];
        private IReadOnlyList<DefaultNpcPopulation.Assignment> population;
        private Transform room, castRoot, observer;
        private VillageResidentPresentation preacher;
        private Seated confessor;
        private KioskVisitorFace preachingFace;
        private CanneryReceiverPresentation listeningFace;
        private Renderer[] boothParts;
        private MaterialPropertyBlock shade;
        private Renderer cabinet;
        private MaterialPropertyBlock oak, darkOak;
        private Light screenLight;
        internal Light GrilleLight => screenLight;
        private MeshRenderer lenses;
        private NpcHandPose hands;
        private float lastTime = float.NaN;
        private ChurchPhase lastPhase;
        private bool assembled;
        public Transform PreacherHead => preacher.Head;
        public Transform ConfessorHead => confessor.Actor.Head;

        public void Initialize(ChurchInteriorRoot church)
        {
            room = church.Room;
            observer = church.CameraFollow.Camera.transform;
            castRoot = new GameObject("Parish").transform;
            castRoot.SetParent(room, false);
            population = DefaultNpcPopulation.GetAssignments();
            // The grille reveals the receiver's build and wire frames in silhouette.
            // This instance has its own shading. The worker in City stays untouched.
            var clerk = CanneryReceiverAssetProvider.Create(castRoot);
            clerk.name = DefaultNpcPopulation.ChurchConfessor;
            CityPortCrew.AlignWorkerModelWithPlacement(clerk);
            confessor = new Seated(clerk);
            listeningFace = clerk.GetComponent<CanneryReceiverPresentation>();
            shade = new MaterialPropertyBlock();
            boothParts = clerk.GetComponentsInChildren<Renderer>(true);
            clerk.gameObject.SetActive(false);
            foreach (ChurchRendererBinding part in church.World.Registry.RendererBindings)
            {
                if (part.SourceName == "INT_Confessionals") cabinet = part.Renderer;
            }
            oak = new MaterialPropertyBlock();
            cabinet.GetPropertyBlock(oak);
            darkOak = new MaterialPropertyBlock();
            cabinet.GetPropertyBlock(darkOak);
            darkOak.SetColor("_BaseColor", new Color(.112f, .065f, .048f));
            darkOak.SetFloat("_Smoothness", .08f);
            // A narrow spill through the top of the grille catches the lenses.
            screenLight = new GameObject("Grille spill").AddComponent<Light>();
            screenLight.enabled = false;
            screenLight.transform.SetParent(room, false);
            screenLight.transform.localPosition = ChurchInteriorLayoutPlanner.BoothCenter + new Vector3(.15f, 1.51f, -.36f);
            screenLight.type = LightType.Point;
            screenLight.shadows = LightShadows.None;
            screenLight.range = .69f;
            screenLight.color = new Color(1f, .80f, .57f);
            screenLight.intensity = .09f;
            InstallLenses();
            preacher = Adult(DefaultNpcPopulation.ChurchPreacher);
            hands = preacher.GetComponent<NpcHandPose>();
            preachingFace = new KioskVisitorFace(preacher);
            preacher.gameObject.SetActive(false);
        }

        private VillageResidentPresentation Adult(string id)
        {
            var actor = DefaultNpcFactory.CreateForCharacter(castRoot, id, population);
            actor.name = id;
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            return actor;
        }

        private void Assemble()
        {
            if (assembled) return;
            for (int i = 0; i < singers.Length; ++i)
            {
                string id = DefaultNpcPopulation.ChurchChoirId(i);
                var actor = DefaultNpcFactory.CreateForCharacter(castRoot, id, population);
                actor.name = id;
                singers[i] = new Singer(actor, i);
            }
            for (int i = 0; i < parish.Length; ++i)
                parish[i] = new Seated(Adult(DefaultNpcPopulation.ParishionerId(i)));
            assembled = true;
        }

        private void InstallLenses()
        {
            // The source actor models open panto frames. Only this copy needs
            // glass. Match the arcs and bridge in build-cannery-receiver-3d-model.
            Transform bridge = listeningFace.GlassesRoot;
            var glass = new GameObject("Confessional lenses");
            Vector3 forward = bridge.up;
            if (Vector3.Dot(forward, listeningFace.transform.forward) < .85f)
                forward = listeningFace.transform.forward;
            glass.transform.SetPositionAndRotation(bridge.position, Quaternion.LookRotation(forward, room.up));
            glass.transform.SetParent(bridge, true);
            const int segments = 24;
            var vertices = new Vector3[2 * (segments + 1)];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[segments * 6];
            int index = 0;
            for (int side = 0; side < 2; side++)
            {
                int first = side * (segments + 1);
                int sign = 2 * side - 1;
                for (int j = 0; j <= segments; ++j)
                {
                    float angle = (j - 1) * (Mathf.PI * 2 / segments);
                    float u = j == 0 ? 0 : Mathf.Cos(angle);
                    float v = j == 0 ? 0 : Mathf.Sin(angle);
                    float x = sign * .054f + u * .042f;
                    vertices[first + j] = new Vector3(x, -.008f + v * .030f,
                        .002f - .12f * Mathf.Abs(x) + (j == 0 ? .009f : 0));
                    normals[first + j] = new Vector3(.43f * u + .12f * sign, .60f * v, 1).normalized;
                    if (j == 0) continue;
                    triangles[index++] = first;
                    triangles[index++] = first + j;
                    triangles[index++] = first + j % segments + 1;
                }
            }
            var mesh = new Mesh { name = glass.name, vertices = vertices, normals = normals, triangles = triangles };
            glass.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            glass.AddComponent<MeshFilter>().sharedMesh = mesh;
            lenses = glass.AddComponent<MeshRenderer>();
            lenses.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lenses.sharedMaterial = Resources.Load<Material>("Church/ConfessionalLenses");
            shade.Clear();
            shade.SetVector("_SpillPosition", screenLight.transform.position);
            shade.SetVector("_SpillColor", screenLight.color.linear * (1.95f * screenLight.intensity));
            lenses.SetPropertyBlock(shade);
            lenses.enabled = false;
        }

        internal void SetBoothLight(bool inside)
        {
            if (!screenLight || screenLight.enabled == inside) return;
            screenLight.enabled = inside;
            if (lenses) lenses.enabled = inside;
            if (cabinet) cabinet.SetPropertyBlock(inside ? darkOak : oak);
            if (inside) ShadeConfessor();
        }

        private void ShadeConfessor()
        {
            foreach (Renderer part in boothParts)
            {
                if (part.name is "CLO_SkiBeanie" or "CLO_BeanieCuff")
                {
                    part.enabled = false;
                    continue;
                }
                part.GetPropertyBlock(shade);
                bool glasses = part.name.StartsWith("GEO_Glasses", System.StringComparison.Ordinal);
                if (part != listeningFace.FaceRenderer)
                {
                    shade.SetTexture("_BaseMap", Texture2D.whiteTexture);
                    shade.SetTexture("_MainTex", Texture2D.whiteTexture);
                }
                Color tone = glasses ? new Color(.012f, .010f, .008f) :
                    part == listeningFace.FaceRenderer ? new Color(.019f, .014f, .013f) :
                    new Color(.028f, .023f, .022f);
                shade.SetColor("_BaseColor", tone);
                shade.SetColor("_Color", tone);
                shade.SetFloat("_Smoothness", 0f);
                shade.SetFloat("_SpecularHighlights", 0f);
                part.SetPropertyBlock(shade);
            }
        }

        public void Sample(ChurchServiceTime time, NpcSpeechBubbleView sermon, NpcSpeechBubbleView confession,
            bool listening)
        {
            float t = time.Seconds;
            bool changed = listening != confessor.Actor.gameObject.activeSelf;
            if (changed)
            {
                if (!listening) listeningFace.ReleaseSpeechFace(ConfessorHead);
                if (Show(confessor.Actor, listening)) ShadeConfessor();
            }
            bool update = changed || lastPhase != time.Phase || float.IsNaN(lastTime) || Mathf.Abs(t - lastTime) >= 1f / 24;
            if (update)
            {
                bool transition = lastPhase != time.Phase || float.IsNaN(lastTime) || Mathf.Abs(t - lastTime) > .4f;
                lastTime = t;
                lastPhase = time.Phase;
                if (listening)
                    confessor.Sit(ChurchInteriorLayoutPlanner.BoothCenter - Vector3.forward * .76f,
                        0, .46f, t + 5800, 1, .27f, .03f);
                if (time.Attended)
                {
                    Assemble();
                    float end = (float)(ChurchServiceTime.DurationMinutes / GameTimeState.GameMinutesPerRealSecond);
                    float remaining = end - t;
                    Preach(time, Mathf.Min(t + 7, remaining + 6));
                    for (int i = 0; i < singers.Length; i++)
                        singers[i].Sample(time, Mathf.Min(t + 18, remaining + 16));
                    for (int i = 0; i < parish.Length; i++)
                        Attend(i, t, remaining, transition);
                }
                else
                {
                    Show(preacher, false);
                    if (assembled)
                    {
                        foreach (var actor in parish) Show(actor.Actor, false);
                        foreach (var singer in singers) Show(singer.Actor, false);
                    }
                }
            }
            if (listening)
                Speak(listeningFace, ConfessorHead, confession, t, SpeechFaceProfile.CanneryReceiver);
            Speak(preachingFace, PreacherHead, sermon, t);
        }

        private static void Speak(ISpeechFaceActor face, Transform owner, NpcSpeechBubbleView view, float seconds,
            SpeechFaceProfile profile = SpeechFaceProfile.Foreman)
        {
            if (view != null && view.TryGetSpeechFaceSample(owner, out var speech))
                face.TrySetSpeechFace(owner, SpeechFaceAnimation.Resolve(speech, profile, seconds));
            else face.ReleaseSpeechFace(owner);
        }

        private static bool Show(VillageResidentPresentation actor, bool visible)
        {
            if (actor.gameObject.activeSelf != visible) actor.gameObject.SetActive(visible);
            return visible;
        }

        private void Preach(ChurchServiceTime time, float near)
        {
            if (!Show(preacher, near > 0)) return;
            float t = time.Seconds;
            bool leaving = time.Phase == ChurchPhase.Dismissal;
            Vector3 home = new(-2.18f, 0, 9.12f);
            Vector3 entry = new(-3.19f, 0, 9.68f);
            float step = Mathf.Clamp01(near / 1.5f);
            var root = preacher.transform;
            root.localPosition = Vector3.Lerp(entry, home, step);
            root.localRotation = Quaternion.Slerp(Quaternion.LookRotation(leaving ? entry - home : home - entry),
                Quaternion.Euler(0, 180, 0), Mathf.SmoothStep(0, 1, step));
            bool reading = time.Phase == ChurchPhase.Reading;
            float homily = time.Response >= 0 ? 0f : Window(t, ChurchServiceTime.Homily, ChurchServiceTime.Silence);
            float raise = homily * Mathf.SmoothStep(0, 1,
                Mathf.Clamp01(.3f + .8f * Mathf.Sin((t - ChurchServiceTime.Homily) * .91f)));
            float trace = reading ? Mathf.SmoothStep(0, 1, Mathf.Clamp01(1 - Mathf.Abs(t - 51f) / 1.8f)) : 0;
            float glance = Window(t, ChurchServiceTime.Reading, ChurchServiceTime.Homily);
            preacher.ApplyLocomotion(step < 1 ? .82f : 0, false, t + 25);
            PreacherHead.rotation = Quaternion.AngleAxis(6 + 14 * glance + 2 * Mathf.Sin(t * 2.1f), root.right) *
                Quaternion.AngleAxis((1 - glance) * 11 * Mathf.Sin(t * .41f), root.up) * PreacherHead.rotation;
            float contact = Mathf.SmoothStep(0, 1, Mathf.Clamp01(near - 1.35f));
            if (contact <= 0) return;
            Vector3 right = new(-2.43f - .055f * raise + .28f * trace, 1.106f + .29f * raise + .052f * trace,
                8.59f + .21f * raise - .025f * trace);
            Vector3 left = new(-1.93f, 1.106f, 8.59f);
            Quaternion Palm(bool isLeft, float emphasis) => hands.GetAnatomicalFrame(isLeft)
                .ResolveHandRotation(Vector3.Slerp(-root.up, -root.right, emphasis),
                    Vector3.Slerp(root.forward, root.up, emphasis * .7f));
            preacher.ApplyHandContacts(room.TransformPoint(right), room.TransformPoint(left),
                Palm(false, raise), Palm(true, 0), contact);
            hands.SetGrip(false, .13f + .2f * trace);
            hands.SetGrip(true, .12f);
        }

        private static float Window(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(t - start, end - t) * 1.35f));

        private void Attend(int i, float t, float remaining, bool transition)
        {
            var person = parish[i];
            int order = Arrival[i];
            float entering = t + 39 - order * 1.69f;
            float departing = remaining + 49 - order * 2.1f;
            float elapsed = Mathf.Min(entering, departing);
            if (!Show(person.Actor, elapsed >= 0)) return;
            Vector2 seat = Seats[i];
            float lane = Mathf.Sign(seat.x) * .34f;
            Vector3 entrance = new(lane, 0, -11.9f);
            Vector3 bend = new(lane, 0, seat.y + .62f);
            Vector3 front = new(seat.x, 0, seat.y + .62f);
            float distance = elapsed * 1.23f;
            float first = bend.z - entrance.z;
            float second = Mathf.Abs(seat.x - lane);
            float seated = (distance - first - second) / 1.32f;
            if (seated >= 0)
            {
                // Never throttle an approach or rise. Stagger quieter distant listeners.
                if (seated > 1.2f && !transition && person.CanHold(observer.position, t)) return;
                person.Remember(t);
                person.Sit(new Vector3(seat.x, 0, seat.y), 0, .52f, t + 73 + i * 3.53f,
                    Mathf.SmoothStep(0, 1, Mathf.Clamp01(seated)), .525f, .215f);
                return;
            }
            var root = person.Actor.transform;
            root.localPosition = distance < first ? Vector3.MoveTowards(entrance, bend, distance)
                : Vector3.MoveTowards(bend, front, distance - first);
            float yaw = Mathf.Sign(seat.x) * 90f;
            float facing = Mathf.LerpAngle(entering < departing ? 0 : 180,
                entering < departing ? yaw : -yaw, Mathf.InverseLerp(first - .31f, first + .27f, distance));
            root.localRotation = Quaternion.Euler(0, Mathf.LerpAngle(facing, 0, Mathf.InverseLerp(-.33f, 0, seated)), 0);
            person.Actor.ApplyLocomotion(1.23f, false, entering < departing ? elapsed : 60 - elapsed);
        }

        private sealed class Seated
        {
            public readonly VillageResidentPresentation Actor;
            private readonly Transform pelvis;
            private readonly Transform[] thighs = new Transform[2], shins = new Transform[2], feet = new Transform[2];
            private readonly Quaternion[] planted = new Quaternion[2];
            private readonly float[] ankleHeight = { .093f, .093f };

            private float lastPose = float.NaN;

            public bool CanHold(Vector3 observer, float now)
            {
                float distance = (Actor.Head.position - observer).sqrMagnitude;
                return Mathf.Abs(lastPose - now) < (distance > 100 ? .125f : distance > 25 ? .076f : 0);
            }

            public void Remember(float now) => lastPose = now;

            public Seated(VillageResidentPresentation actor)
            {
                Actor = actor;
                Transform Joint(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
                pelvis = Joint("pelvis");
                for (int i = 0; i < 2; ++i)
                {
                    string side = i == 0 ? ".L" : ".R";
                    thighs[i] = Joint("thigh" + side);
                    shins[i] = Joint("shin" + side);
                    feet[i] = Joint("foot" + side);
                    planted[i] = Quaternion.Inverse(actor.transform.rotation) * feet[i].rotation;
                }
                // Measure each assigned pair of shoes once, including the resident's stature.
                foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled) continue;
                    int side = skin.name.EndsWith("Sole.L", System.StringComparison.Ordinal) ? 0 :
                        skin.name.EndsWith("Sole.R", System.StringComparison.Ordinal) ? 1 : -1;
                    if (side < 0) continue;
                    float sole = float.PositiveInfinity;
                    foreach (Vector3 point in CityPedestrianShoeContacts.SkinWorldVertices(skin))
                        sole = Mathf.Min(sole, point.y);
                    if (float.IsFinite(sole)) ankleHeight[side] = feet[side].position.y - sole + .002f;
                }
            }

            public void Sit(Vector3 seat, float yaw, float height, float seconds, float weight, float reach, float inset)
            {
                var root = Actor.transform;
                Quaternion orientation = Quaternion.Euler(0, yaw, 0);
                root.localRotation = orientation;
                root.localPosition = seat + orientation * new Vector3(0, 0, .62f);
                Actor.Apply(VillageResidentAction.Idle, seconds);
                Vector3 support = root.parent.TransformPoint(seat);
                // The pew is deeper than a chair. Sit on the front part of its
                // plank so short shins can drop clear of the carved edge.
                Vector3 point = support + root.up * (height + .127f) + root.forward * inset;
                Vector3 left = feet[0].position, right = feet[1].position;
                root.position += (point - pelvis.position) * weight;
                for (int j = 0; j < 2; ++j)
                {
                    Vector3 foot = support + root.right * (j == 0 ? -.124f : .124f) + root.up * ankleHeight[j]
                        + root.forward * (reach + .034f * j);
                    Vector3 target = Vector3.Lerp(j == 0 ? left : right, foot, weight);
                    LimbTwoBoneIk.Solve(thighs[j], shins[j], feet[j], target, root.rotation * planted[j],
                        thighs[j].position + root.forward, 1f, .999f, true);
                }
                float bow = Mathf.Max(0, Mathf.Sin(.57f * seconds)) * 11f;
                Actor.Head.rotation = Quaternion.AngleAxis(bow, root.right) *
                    Quaternion.AngleAxis(7f * Mathf.Sin(.38f * seconds), root.up) * Actor.Head.rotation;
                Vector3 lap = point + root.forward * .256f + root.up * (.087f + .019f * Mathf.Sin(seconds));
                float open = .079f + .05f * Mathf.Sin(.42f * seconds);
                Actor.ApplyHandContacts(lap + root.right * open, lap - root.right * open + root.up * .023f, weight);
            }
        }

        private sealed class Singer
        {
            public readonly VillageResidentPresentation Actor;
            private readonly CityFairChildPresentation rig;
            private readonly Transform score;
            private readonly Renderer face;
            private readonly int index;
            private readonly MaterialPropertyBlock block = new();
            private readonly float station;

            public Singer(VillageResidentPresentation actor, int i)
            {
                Actor = actor;
                index = i;
                station = (i % 2 == 0 ? -1 : 1) * (.53f + .82f * (i / 2));
                rig = CityFairChildPresentation.Attach(actor.gameObject);
                score = actor.transform.Find("ChoirScore");
                face = CityFairChildAssetProvider.FindPart(actor.gameObject, CityFairChildAssetProvider.FaceRendererName)
                    .GetComponent<Renderer>();
            }

            public void Sample(ChurchServiceTime time, float near)
            {
                float walk = near - (index / 2) * 1.52f - (index % 2) * .36f;
                if (!Show(Actor, walk >= 0)) return;
                float sign = Mathf.Sign(station);
                float distance = 3.8f - Mathf.Abs(station);
                float travelled = Mathf.Clamp(.86f * walk, 0, distance);
                float moving = Mathf.Clamp01((distance - travelled) * 3.2f);
                bool leaving = time.Phase == ChurchPhase.Dismissal;
                Transform root = Actor.transform;
                root.localPosition = new Vector3(sign * (3.8f - travelled), 3.22f, -10.11f);
                root.localRotation = Quaternion.Euler(0, (leaving ? 90 : -90) * sign * moving, 0);
                float t = time.Seconds + 28 + index * .93f;
                if (moving > 0)
                    rig.Sample(CityFairChildAction.StreetWalk, (leaving ? distance - travelled : travelled)
                        / CityFairChildActions.StreetCycleMetres * CityFairChildActions.Duration(CityFairChildAction.StreetWalk));
                else rig.Sample(CityFairChildAction.Idle, t);
                bool singing = time.Sings(index);
                float lift = singing ? 1f : .1f;
                // Anticipate a pickup and let the book settle after a release.
                if (!singing)
                {
                    float beat = Mathf.Repeat(time.Seconds - ChurchServiceTime.Reading, 3f);
                    if (time.Sings(index, .7f))
                    {
                        float until = time.Phase == ChurchPhase.Organ ? ChurchServiceTime.Opening - time.Seconds :
                            time.Phase == ChurchPhase.Silence ? ChurchServiceTime.Closing - time.Seconds : 3f - beat;
                        lift += .9f * Mathf.SmoothStep(1, 0, until / .7f);
                    }
                    else if (time.Sings(index, -.7f))
                    {
                        float since = time.Phase == ChurchPhase.Silence ? time.Seconds - ChurchServiceTime.Silence :
                            leaving ? time.Seconds - ChurchServiceTime.Length : beat;
                        lift += .9f * Mathf.SmoothStep(1, 0, since / .7f);
                    }
                }
                float drift = Mathf.Sin(t * 1.85f);
                score.localPosition = new Vector3(0, .72f + .11f * lift + .009f * drift, .226f);
                score.localRotation = Quaternion.Euler(-24f - lift * 9f, 0, 1.5f * drift);
                rig.ApplyHandContacts(score.TransformPoint(.129f, -.043f, .013f),
                    score.TransformPoint(-.129f, -.043f, .013f));
                float glance = lift * Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Sin(t * .85f) + 1));
                rig.ApplyLook(Vector3.Lerp(score.position, root.TransformPoint(0, 1.2f, 3), glance), 1 - moving);
                int cell = rig.FaceCell == 2 ? 2 : !singing ? 0 : Mathf.Sin(t * 4.3f) > .18f ? 3 : 1;
                CityFairChildAssetProvider.SetFace(face, block, cell, choir: true);
            }
        }

        private void OnDestroy()
        {
            if (!castRoot) return;
            for (int i = 0; i < castRoot.childCount; i++) NpcFootstepSources.Unregister(castRoot.GetChild(i));
            Destroy(castRoot.gameObject);
        }

        private void OnDisable()
        {
            lastTime = float.NaN;
            if (preacher) preachingFace.ReleaseSpeechFace(PreacherHead);
            if (confessor != null && confessor.Actor) listeningFace.ReleaseSpeechFace(ConfessorHead);
        }
    }
}
