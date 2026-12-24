using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Extra movement on a freshly sampled Ridge seller. The court still owns his route and trade.</summary>
    internal sealed class RidgeSellerWinter
    {
        internal static readonly Dictionary<string, Color> Dyes = Wardrobe();
        private readonly VillageResidentPresentation actor;
        private readonly Transform root, spine, neck, mouth, right, left, thigh, shin, boot;
        private readonly NpcHandPose hands;
        private readonly SkinnedMeshRenderer face;
        private readonly int notice, brow, blink, round, open;
        private readonly SkinnedMeshRenderer[] fingers = new SkinnedMeshRenderer[4];
        private readonly int[] pinch = new int[4];
        private float attention, free = 1f, replyTime;
        private string reply;
        private bool idleMouth;
        private Transform cigarette;
        private Vector3 filterLocal, axisLocal;

        private static Dictionary<string, Color> Wardrobe()
        {
            var colours = new Dictionary<string, Color>
            {
                ["CLO_Hat_warmCrown"] = new Color32(89,67,54,255),
                ["CLO_Hat_warmFrontFold"] = new Color32(129,100,76,255),
                ["CLO_Outer_workBody"] = new Color32(103,104,74,255),
                ["CLO_ScarfNeck"] = new Color32(203,194,170,255),
                ["CLO_ScarfTail"] = new Color32(121,61,64,255),
                ["CLO_Trousers_warmUpper"] = new Color32(86,84,72,255),
                ["CLO_Trousers_warmWaistband"] = new Color32(68,65,56,255)
            };
            for (int i = 0; i < 4; ++i) colours["CLO_Outer_workButton" + i] = new Color32(64,60,46,255);
            foreach (string side in new[] { ".L", ".R" })
            {
                colours["CLO_Hat_warmEarFlap" + side] = colours["CLO_Hat_warmFrontFold"];
                colours["CLO_Outer_workPocket" + side] = colours["CLO_Outer_workBody"];
                colours["CLO_Outer_workPocketFlap" + side] = new Color32(85,84,62,255);
                colours["CLO_Boot_warmShaft" + side] = new Color32(133,132,123,255);
                colours["CLO_Boot_warmShoe" + side] = new Color32(48,47,41,255);
                colours["CLO_Boot_warmSole" + side] = new Color32(36,36,32,255);
                colours["CLO_GlovePalm" + side] = new Color32(92,89,77,255);
                colours["CLO_GloveThumb" + side] = Color.white;
                for (int i = 0; i < 4; ++i) colours["CLO_GloveFinger" + i + side] = Color.white;
            }
            return colours;
        }

        internal RidgeSellerWinter(VillageResidentPresentation resident)
        {
            actor = resident;
            root = actor.transform;
            var source = Resources.Load<GameObject>("RidgeKiosk/WinterSeller");
            if (!source) throw new InvalidOperationException("Missing Ridge seller winter clothes.");
            face = CounterWorkerFittings.Fit(actor, source, "CLO_Outer_work",
                "CLO_Boot_warmEyestay.L", "CLO_Boot_warmEyestay.R");
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
            spine = Bone("spine");
            neck = Bone("neck");
            mouth = Bone(CityPedestrianHandProps.MouthSocketName);
            left = Bone("hand.L");
            right = Bone("hand.R");
            thigh = Bone("thigh.R");
            shin = Bone("shin.R");
            boot = Bone("foot.R");
            hands = actor.GetComponent<NpcHandPose>();
            for (int i = 0; i < fingers.Length; ++i)
            {
                fingers[i] = Bone("CLO_GloveFinger" + i + ".R").GetComponent<SkinnedMeshRenderer>();
                pinch[i] = CharacterJointDeformation.FindShape(fingers[i].sharedMesh, "WinterPinch");
            }
            int Shape(string key) => CharacterJointDeformation.FindShape(face.sharedMesh, key);
            notice = Shape("Notice");
            brow = Shape("Patience");
            blink = Shape("Face.Blink");
            round = Shape("Face.Round");
            open = Shape("Face.Open");
            hands.GetAnatomicalFrame(true);
            hands.GetAnatomicalFrame(false);
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a,b,t));

        private static float Pulse(float t, float start, float end, float fade) =>
            Ease(start, start + fade, t) * (1f - Ease(end - fade, end, t));

        private void Palm(bool isLeft, Vector3 centre, Vector3 normal, Vector3 distal, float weight, float curl)
        {
            if (weight <= 0f) return;
            var frame = hands.GetAnatomicalFrame(isLeft);
            var rotation = frame.ResolveHandRotation(normal, distal);
            var wrist = isLeft ? left : right;
            var grip = isLeft ? actor.LeftGrip : actor.RightGrip;
            var offset = Quaternion.Inverse(wrist.rotation) * (grip.position - wrist.position);
            Vector3 target = frame.ResolveHandPosition(centre, rotation) + rotation * offset;
            if (isLeft) actor.ApplyHandContacts(null, target, null, rotation, weight);
            else actor.ApplyHandContacts(target, null, rotation, null, weight);
            hands.SetGrip(isLeft, weight * curl);
        }

        // The eyes lift first. The existing attention layer then follows the customer.
        internal void Counter(float clock, float step, Transform focus, DialogueSessionController session,
            Vector3 service, float offer, NpcAttentionHeadLayer gaze)
        {
            bool talking = session && session.IsActive;
            bool busy = focus || talking || offer > 0f;
            attention = focus ? Mathf.Min(.7f, attention + step) : 0f;
            free = Mathf.MoveTowards(free, busy ? 0f : 1f, step * (busy ? 5f : 1.4f));
            gaze.SetFocus(focus && attention > .17f ? focus.position : null);
            face.SetBlendShapeWeight(notice, 100f * Pulse(attention,0f,.68f,.12f));
            string line = talking && session.Phase == DialoguePhase.Speaking ? session.CurrentNode?.Id : null;
            replyTime = line == reply ? replyTime + step : 0f;
            reply = line;
            float response = line is "piesReply" or "beerReply" ? Pulse(replyTime,0f,1.14f,.34f) : 0f;
            float nod = line == "piesReply" ? Pulse(replyTime,.04f,.65f,.24f) : 0f;
            face.SetBlendShapeWeight(brow, 85f * response);

            float t = Mathf.Repeat(clock, 22f);
            float rub = Pulse(t,2f,6.8f,.65f) * free;
            float blow = Pulse(t,4.1f,6.4f,.61f) * free;
            float hat = Pulse(t,9f,11.3f,.70f) * free;
            float pocket = Pulse(t,12.8f,15.7f,.66f) * free;
            float yawn = Pulse(t,17.3f,20.5f,1.05f) * free;
            float gust = Ease(.46f,.92f,CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(), Time.time).Strength01);
            spine.rotation = Quaternion.AngleAxis((2.4f + gust * 4f + blow * 4f) * free,root.right) * spine.rotation;
            float turn = line == "beerReply" ? -31f : 15f;
            neck.rotation = Quaternion.AngleAxis(turn * response,Vector3.up) *
                Quaternion.AngleAxis(10f * nod + 7f * blow - 7f * yawn + 5f * gust * free,root.right) * neck.rotation;
            if (!talking)
            {
                float lids = Pulse(Mathf.Repeat(clock,4.87f),.31f,.53f,.09f);
                face.SetBlendShapeWeight(blink, 100f * Mathf.Max(lids, .83f*yawn));
                face.SetBlendShapeWeight(round, 66f * blow);
                face.SetBlendShapeWeight(open, 82f * yawn);
                idleMouth = true;
            }
            else if (idleMouth)
            {
                if (session.Phase != DialoguePhase.Speaking) ClearIdleMouth();
                idleMouth = false;
            }

            Vector3 up = Vector3.up, f = root.forward, r = root.right;
            if (offer > 0f)
            {
                actor.ApplyHandContacts(service, null, 1f);
                hands.SetGrip(false,.46f*offer);
            }
            else
            {
                Palm(false, service + up*.023f, -up, f-.20f*r, 1f, .09f);
            }
            if (rub > 0f && offer <= 0f && !talking)
            {
                Vector3 mid = Vector3.Lerp(root.position + up*1.25f + f*.34f,
                    mouth.position + f*.114f - up*.061f, blow);
                Vector3 fingersUp = (f*.63f + up).normalized;
                Vector3 slide = fingersUp * (.032f * Mathf.Sin(t*14f) * (1f-blow));
                Vector3 separation = r*(.022f+.011f*blow);
                Palm(false,mid+separation+slide,-r-.4f*blow*f,fingersUp,rub,.14f);
                Palm(true,mid-separation-slide,r-.4f*blow*f,fingersUp,rub,.14f);
            }
            if (hat > 0f)
                Palm(true, mouth.position-r*.149f+up*.095f-f*.105f, r, up+f*.2f, hat, .17f);
            if (pocket > 0f)
                Palm(true,root.position-r*.109f+up*(1.078f+.014f*Mathf.Sin(t*11f))+f*.198f,
                    -f,r-.3f*up,pocket,.28f);
        }

        internal void Door(float progress) =>
            hands.SetGrip(false, .9f * Pulse(progress, .07f, .95f, .17f));

        private void ClearIdleMouth()
        {
            face.SetBlendShapeWeight(round,0f);
            face.SetBlendShapeWeight(open,0f);
            face.SetBlendShapeWeight(blink,0f);
            idleMouth = false;
        }

        internal void Reset()
        {
            if (!face) return;
            if (idleMouth) ClearIdleMouth();
            face.SetBlendShapeWeight(notice,0f);
            face.SetBlendShapeWeight(brow,0f);
            for (int i = 0; i < fingers.Length; ++i)
                if (fingers[i]) fingers[i].SetBlendShapeWeight(pinch[i], 0f);
            attention = 0f;
            free = 1f;
            reply = null;
        }

        internal void BindCigarette(CityPedestrianHandPropRegistry prop)
        {
            cigarette = prop.transform;
            var tube = prop.FindRenderer("ACC_Cigarette").GetComponent<MeshFilter>();
            Bounds b = tube.sharedMesh.bounds;
            int axis = b.size.x > b.size.y ? 0 : 1;
            if (b.size.z > b.size[axis]) axis = 2;
            Vector3 offset = Vector3.zero;
            offset[axis] = b.extents[axis];
            Vector3 a = tube.transform.TransformPoint(b.center - offset);
            Vector3 end = tube.transform.TransformPoint(b.center + offset);
            Vector3 ember = prop.FindRenderer("ACC_CigaretteEmber").bounds.center;
            if ((a - ember).sqrMagnitude < (end - ember).sqrMagnitude) (a, end) = (end, a);
            filterLocal = cigarette.InverseTransformPoint(a);
            axisLocal = cigarette.InverseTransformDirection((end - a).normalized);
        }

        // Authored finger pad centre in the hand's own grip frame, including stature.
        internal Vector3 PinchPoint
        {
            get
            {
                Vector3 palm = hands.PalmNormal(false);
                Vector3 distal = Vector3.ProjectOnPlane(hands.CylinderCentre(false) - right.position, palm);
                return right.position + distal * (.081f/.063f)
                    + (palm*.020f + hands.CylinderAxis(false)*.018f) * (distal.magnitude/.063f);
            }
        }

        internal void Smoke(float time, float progress, float weight, bool finishing)
        {
            Vector3 f = root.forward, r = root.right, up = Vector3.up;
            float sigh = finishing ? Mathf.Sin(weight * Mathf.PI) : 0f;
            float straighten = finishing ? 0f : Pulse(time, .04f, 2.4f, .68f);
            float wind = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(), Time.time).Strength01;
            spine.rotation = Quaternion.AngleAxis(4f*wind*weight - 6f*straighten + 5f*sigh, r) * spine.rotation;
            neck.rotation = Quaternion.AngleAxis(5f*wind*weight + 7f*sigh, r) * neck.rotation;
            face.SetBlendShapeWeight(open, 38f*sigh);
            idleMouth = true;
            float stamp = weight * (Pulse(time,2.7f,3.12f,.16f) + Pulse(time,3.24f,3.57f,.14f)
                + Pulse(time,10.15f,10.57f,.16f));
            if (stamp > 0f)
                LimbTwoBoneIk.Solve(thigh, shin, boot, boot.position + up * (.046f*stamp), boot.rotation,
                    shin.position + f*.41f, 1f, 1f, true);

            Palm(true,root.position - r*.143f + up*1.088f + f*.153f,-f,-up+r*.16f,weight,.06f);
            // The hero clip drives the draw. Align the filter to this face and keep the
            // paper between the same two gloved fingers while lowering the hand.
            for (int i = 0; i < fingers.Length; ++i)
                fingers[i].SetBlendShapeWeight(pinch[i],100f);
            Vector3 axis = -hands.CylinderAxis(false);
            Vector3 filter = PinchPoint - .0225f*axis;
            float frame = progress * HomeBalconySmokingPlan.LoopFrameCount;
            float draw = weight * Pulse(frame, HomeBalconySmokingPlan.InhaleHoldLoopFrame - 2f,
                HomeBalconySmokingPlan.BreathHoldLoopFrame + 3f, 3f);
            if (draw > 0f)
            {
                Vector3 outward = mouth.up;
                Quaternion turn = Quaternion.FromToRotation(axis,outward);
                Vector3 goal = mouth.position + .003f*outward + turn*(actor.RightGrip.position-filter);
                actor.ApplyHandContacts(goal,null,turn*right.rotation,null,draw);
            }
            if (finishing)
            {
                Vector3 low = root.position + r*.33f + f*.23f + up*.855f;
                actor.ApplyHandContacts(low,null,1f-weight);
            }
            axis = -hands.CylinderAxis(false);
            cigarette.rotation = Quaternion.FromToRotation(cigarette.TransformDirection(axisLocal),axis) * cigarette.rotation;
            cigarette.position += PinchPoint - axis*.0225f - cigarette.TransformPoint(filterLocal);
        }
    }
}
