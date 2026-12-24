using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPigeonKeeper
    {
        internal static readonly Dictionary<string, Color> Dyes = Outfit();

        private static Dictionary<string, Color> Outfit()
        {
            Color jacket = new Color32(105, 123, 132, 255);
            var colors = new Dictionary<string, Color>
            {
                ["CLO_Outer_workBody"] = jacket,
                ["CLO_Outer_workButton0"] = new Color32(69, 86, 96, 255),
                ["CLO_Outer_workButton1"] = new Color32(64, 59, 52, 255),
                ["CLO_Outer_workButton2"] = new Color32(230, 222, 198, 255),
                ["CLO_Outer_workButton3"] = new Color32(164, 148, 107, 255),
                ["CLO_Outer_workPocketFlap.L"] = new Color32(164, 125, 68, 255),
                ["CLO_Outer_workPocketFlap.R"] = new Color32(195, 179, 157, 255),
                ["CLO_Hat_everydayCrown"] = new Color32(117, 96, 77, 255),
                ["CLO_Hat_everydayBand"] = new Color32(80, 64, 52, 255),
                ["CLO_Hat_everydayPeak"] = new Color32(106, 86, 69, 255),
                ["CLO_Trousers_workUpper"] = new Color32(82, 79, 73, 255)
            };
            foreach (string side in new[] { ".L", ".R" })
            {
                colors["CLO_Outer_workPocket" + side] = jacket;
                colors["CLO_Trousers_workLower" + side] = colors["CLO_Trousers_workUpper"];
                colors["CLO_Trousers_workKneePatch" + side] = new Color32(78, 76, 71, 255);
                colors["CLO_Boot_workShaft" + side] = new Color32(150, 139, 119, 255);
                colors["CLO_Boot_workShoe" + side] = new Color32(56, 54, 50, 255);
                colors["CLO_Boot_workSole" + side] = new Color32(45, 43, 40, 255);
            }
            return colors;
        }

        private SkinnedMeshRenderer portrait, thumb;
        private int tender, strain, tremble, tears, whistle, blink, turnBand;
        private Transform hand, handful;
        private Vector3 spareRail;
        private CityPigeonFlock flock;
        private float lineStart, handCurl, seedWeight;
        private int lineNumber;
        private AnatomicalHandFrame palmFrame;
        private float palmDepth;
        private ShoulderStitch stitch;

        // A material point on the sewn right sleeve. Take one snapshot after
        // fitting and evaluate only its two skin weights during the landing.
        private readonly struct ShoulderStitch
        {
            private readonly Transform arm, chest;
            private readonly Vector3 onArm, onChest;
            private readonly float blend;
            internal Vector3 Point => Vector3.Lerp(chest.TransformPoint(onChest), arm.TransformPoint(onArm), blend);

            internal ShoulderStitch(SkinnedMeshRenderer jacket, Transform owner)
            {
                Mesh mesh = jacket.sharedMesh;
                var bones = jacket.bones;
                int upper = Array.FindIndex(bones, b => b.name == "upper_arm.R");
                int trunk = Array.FindIndex(bones, b => b.name == "chest");
                arm = bones[upper];
                chest = bones[trunk];
                var bind = mesh.bindposes;
                var points = mesh.vertices;
                var skin = mesh.boneWeights;
                DefaultNpcBodyShape.ApplyShapeDeltas(jacket, points);
                float best = float.NegativeInfinity;
                int chosen = -1;
                for (int i = 0; i < points.Length; i++)
                {
                    var w = skin[i];
                    if (w.weight2 > 0f || w.weight1 <= 0f ||
                        !(w.boneIndex0 == upper && w.boneIndex1 == trunk ||
                          w.boneIndex1 == upper && w.boneIndex0 == trunk)) continue;
                    Vector3 p = Vector3.Lerp(bones[w.boneIndex0].TransformPoint(bind[w.boneIndex0].MultiplyPoint3x4(points[i])),
                        bones[w.boneIndex1].TransformPoint(bind[w.boneIndex1].MultiplyPoint3x4(points[i])), w.weight1);
                    Vector3 gap = p - arm.position;
                    float x = Vector3.Dot(gap, owner.right), z = Vector3.Dot(gap, owner.forward);
                    float score = gap.y - 9f * (x*x + z*z);
                    if (score > best) { best = score; chosen = i; }
                }
                if (chosen < 0) throw new InvalidOperationException("Missing keeper shoulder seam");
                blend = skin[chosen].boneIndex0 == upper ? skin[chosen].weight0 : skin[chosen].weight1;
                onChest = bind[trunk].MultiplyPoint3x4(points[chosen]);
                onArm = bind[upper].MultiplyPoint3x4(points[chosen]);
            }
        }

        private void FitKeeper()
        {
            var donor = Resources.Load<GameObject>("City/PigeonLoft/Keeper");
            if (!donor) throw new InvalidOperationException("Missing Ridge pigeon keeper");
            portrait = CounterWorkerFittings.Fit(Worker, donor, "CLO_Outer_work",
                "CLO_Boot_workEyestay.L", "CLO_Boot_workEyestay.R",
                "CLO_Trousers_workCargoPocket.L", "CLO_Trousers_workCargoPocket.R");
            SkinnedMeshRenderer Part(string name) => Require(Worker.ModelRoot, name).GetComponent<SkinnedMeshRenderer>();
            stitch = new ShoulderStitch(Part("CLO_Outer_workBody"), Worker.transform);
            thumb = Part("GEO_HandThumb.R");
            turnBand = CharacterJointDeformation.FindShape(thumb.sharedMesh, "TurnBand");
            int Shape(string name) => CharacterJointDeformation.FindShape(portrait.sharedMesh, name);
            tender = Shape("Tender");
            strain = Shape("Strain");
            tremble = Shape("Tremble");
            tears = Shape("Tears");
            whistle = Shape("Whistle");
            blink = Shape("Face.Blink");
            hand = Require(Worker.ModelRoot, "hand.R");
            palmFrame = fingers.GetAnatomicalFrame(false);
            palmDepth = fingers.PalmThickness(false);
        }

        internal void BindBirds(CityPigeonFlock birds, Transform seeds, CityPigeonCourtyardPlan yard)
        {
            flock = birds;
            handful = seeds;
            var a = yard.FencePosts[1];
            var b = yard.FencePosts[2];
            Vector3 span = Vector3.ProjectOnPlane(b-a, Vector3.up).normalized;
            spareRail = Vector3.Lerp(a,b,.375f) + span*.26f + Vector3.Cross(Vector3.up, span)*.125f + Vector3.up*1.1575f;
            birds.BindKeeper(this);
        }

        internal Vector3 ShoulderPoint => stitch.Point;
        internal bool ShoulderReady => isActiveAndEnabled && present && !IsCrying && IsWorkingInYard &&
            CurrentDayTask == CityPigeonKeeperDayTask.Sweep && DayTaskTime >= 10.5f && DayTaskTime < 25.6f;
        internal bool InviteBird => ShoulderReady && DayTaskTime <= 16f;
        internal bool OfferingGrain => handful && handful.gameObject.activeSelf;

        internal void ReactToLine(int line)
        {
            lineNumber = line;
            lineStart = (float)DayActivitySeconds;
        }

        private void ResetKeeperGestures()
        {
            lineNumber = 0;
            seedWeight = handCurl = 0f;
            if (handful) handful.gameObject.SetActive(false);
            if (thumb) thumb.SetBlendShapeWeight(turnBand, 0f);
            if (flock) flock.ReleaseShoulder();
        }

        private void Reach(Vector3 centre, Vector3 normal, Vector3 distal, float amount, float curl)
        {
            if (amount <= 0f) return;
            Quaternion rotation = palmFrame.ResolveHandRotation(normal, distal);
            Vector3 grip = Quaternion.Inverse(hand.rotation) * (Worker.RightGrip.position - hand.position);
            Worker.ApplyHandContacts(centre + rotation * (grip - palmFrame.PalmCentreInHand),
                null, rotation, null, amount);
            fingers.SetGrip(false, Mathf.Lerp(fingers.RightGripWeight, curl, amount));
        }

        private void YardGesture(CityPigeonKeeperDayStop stop, float t)
        {
            Transform root = Worker.transform;
            Vector3 r = root.right, f = root.forward, up = Vector3.up;
            switch (stop.Task)
            {
                case CityPigeonKeeperDayTask.Sweep:
                    // The broom remains in his left hand throughout the visit.
                    float rest = Window(t, 9.7f, 10.7f, 24.7f, 25.9f);
                    if (rest <= 0f) return;
                    float offer = Window(t, 10.7f, 12.3f, 22.9f, 24.4f);
                    Vector3 low = root.position + r*.285f + up*1.01f + f*.15f;
                    Vector3 high = root.position + r*.27f + up*1.18f + f*.39f;
                    Reach(Vector3.Lerp(low, high, offer), up-r*.15f, f-r*.25f, rest, .12f);
                    seedWeight = offer;
                    break;
                case CityPigeonKeeperDayTask.Gate:
                    float touch = Window(t, 4f, 6f, 9f, 10.5f);
                    if (lineNumber == 6 && t < 12.6f)
                        touch = Mathf.Max(touch, Window((float)DayActivitySeconds - lineStart, 0f, .75f, 2.5f, 3.4f)
                            * (1f - Ease(t, 11.5f, 12.6f)));
                    Reach(spareRail + up*palmDepth + r*(.092f*Mathf.Sin((t-7f)*.94f)), -up, f, touch, .05f);
                    float tip = Window(t, 12.6f, 13.8f, 14.6f, 15.8f);
                    Reach(Worker.Head.position + f*.178f + r*.061f + up*(.143f+.013f*tip),
                        f, up-r*.38f, tip, .31f);
                    break;
                case CityPigeonKeeperDayTask.Workbench:
                    float back = Window(t, 18f, 19.6f, 21.3f, 22.6f);
                    Reach(root.position + r*.17f - f*.156f + up*1.087f, f, -r-.4f*up, back, .09f);
                    float ring = Window(t, 38f, 39.1f, 42f, 43.4f);
                    Reach(root.position + r*.072f + f*.29f + up*1.19f, up-f*.5f, f-r, ring, .23f);
                    handCurl = ring * (.82f+.18f*Mathf.Sin(7.1f*t));
                    break;
                case CityPigeonKeeperDayTask.GrainStore:
                    float measure = Window(t - CurrentDayWorkSeconds, -6.8f, -5.4f, -2.7f, -1.6f);
                    Reach(root.position + r*.09f + f*.348f + up*1.15f, up, f-r*.4f, measure, .20f);
                    seedWeight = measure;
                    break;
                case CityPigeonKeeperDayTask.Bath:
                    float dust = Window(t, 13f, 14f, 15.3f, 16.4f);
                    Reach(root.position - r*.19f + f*.187f + up*(1.346f-.139f*Ease(t,14f,15.3f)),
                        -f, -r+.25f*up, dust, .13f);
                    break;
            }
        }

        private void Expression(double seconds)
        {
            float t = (float)(DayActivitySeconds - lineStart);
            float answer = Window(t, 0f, .53f, 2.35f, 3.4f);
            float clock = dayActive ? (float)DayActivitySeconds : (float)(seconds % 1200d);
            float near = flock ? flock.ShoulderAttention : 0f;
            float smile = Mathf.Max(near, Mathf.Max(IsFeeding ? .72f : 0f, lineNumber == 5 ? answer : 0f));
            float lids = Window(Mathf.Repeat(clock, 5.7f), .32f,.43f,.46f,.62f);
            float tilt = 0f, nod = 0f, yaw = 0f;
            if (IsCrying)
            {
                smile = 0f;
                lids = Mathf.Max(Mathf.Max(Window(CryElapsed, .18f,.29f,.34f,.48f),
                    Window(CryElapsed,.60f,.72f,.81f,.97f)), Window(CryElapsed,1.08f,1.7f,CryDuration-2.7f,CryDuration-1.7f));
            }
            else
            {
                switch (lineNumber)
                {
                    case 1: nod = 12f*answer; break;
                    case 2: yaw = 6f*answer*Mathf.Sin(5.4f*t); break;
                    case 3: nod = -24f*answer; yaw = 20f*answer*Mathf.Sin(1.3f*t); break;
                    case 4: nod = 9f*Window(t,.41f,.83f,.92f,1.46f); break;
                    case 5: tilt = -6f*answer; break;
                    case 6: yaw = 16f*answer; break;
                    case 7: tilt = 9f*answer; lids = Mathf.Max(lids, .92f*answer); break;
                }
                if (near > 0f)
                {
                    yaw += 43f*near;
                    nod += 6f*near;
                    tilt -= 7f*near;
                }
                else if (IsFeeding && flock && flock.TryNearestBird(Worker.Head.position, out var bird))
                {
                    Vector3 delta = Worker.transform.InverseTransformDirection(bird - Worker.Head.position);
                    yaw += Mathf.Clamp(Mathf.Atan2(delta.x, Mathf.Abs(delta.z)+.12f)*Mathf.Rad2Deg, -26f,26f);
                    tilt += 5f;
                }
                Worker.Head.rotation = Quaternion.AngleAxis(yaw,Vector3.up) *
                    Quaternion.AngleAxis(nod,Worker.transform.right) *
                    Quaternion.AngleAxis(tilt,Worker.transform.forward) * Worker.Head.rotation;
            }
            void Morph(int index, float weight) => portrait.SetBlendShapeWeight(index, weight * 100f);
            Morph(tender, smile);
            Morph(strain, CryWeight);
            Morph(tremble, CryWeight*(.48f+.43f*Mathf.Sin(CryElapsed*19f)));
            Morph(tears, IsCrying ? Window(CryElapsed, 1.5f, 3.3f, CryDuration-3.4f, CryDuration-2f) : 0f);
            Morph(blink, lids);
            Morph(whistle, lineNumber == 2 ? Window(t, 2.62f, 3.02f, 3.31f, 3.75f) : 0f);
            thumb.SetBlendShapeWeight(turnBand, 100f*handCurl);
            if (handful)
            {
                bool shown = seedWeight > .02f && present && !insideHidden;
                if (shown != handful.gameObject.activeSelf) handful.gameObject.SetActive(shown);
                if (shown)
                {
                    handful.localScale = Vector3.one*seedWeight;
                    handful.SetPositionAndRotation(hand.position + hand.rotation*palmFrame.PalmCentreInHand +
                        fingers.AnatomicalPalmNormal(false)*palmDepth,
                        Quaternion.LookRotation(fingers.AnatomicalFingerDirection(false), fingers.AnatomicalPalmNormal(false)));
                }
            }
            seedWeight = handCurl = 0f;
        }
    }
}
