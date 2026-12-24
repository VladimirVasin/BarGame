using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    public sealed partial class CityCobblerWorker
    {
        internal static readonly Dictionary<string, Color> Dyes = Outfit();
        private static Dictionary<string, Color> Outfit()
        {
            var dyes = new Dictionary<string, Color>
            {
                ["CLO_Outer_cardiganBody"] = new Color32(150,117,71,255),
                ["CLO_Outer_cardiganButton0"] = new Color32(203,191,159,255),
                ["CLO_Outer_cardiganButton1"] = new Color32(161,126,81,255),
                ["CLO_Outer_cardiganButton2"] = new Color32(206,153,70,255),
                ["CLO_Outer_cardiganButton3"] = new Color32(183,159,118,255),
                ["CLO_ApronPanel"] = new Color32(95,64,48,255),
                ["CLO_ApronPocket"] = new Color32(89,57,45,255),
                ["CLO_Trousers_workUpper"] = new Color32(81,79,71,255)
            };
            foreach (string side in new[] { ".L", ".R" })
            {
                dyes["CLO_Outer_cardiganPocket"+side] = new Color32(205,191,168,255);
                dyes["CLO_Outer_cardiganFrontBinding"+side] = new Color32(115,84,53,255);
                dyes["CLO_ApronStrap"+side] = dyes["CLO_ApronPanel"];
                dyes["CLO_Trousers_workLower"+side] = dyes["CLO_Trousers_workUpper"];
                dyes["CLO_Trousers_workKneePatch"+side] = new Color32(76,73,65,255);
                foreach (string part in new[] {"Shoe","Shaft","Eyestay","Sole"})
                    dyes["CLO_Boot_work"+part+side] = new Color32(67,51,41,255);
            }
            return dyes;
        }

        private Transform glasses, wrist;
        private Vector3 bridge, temple, welt, lastListener;
        private AnatomicalHandFrame rightPalm;
        private SkinnedMeshRenderer portrait;
        private int blink, peer;
        private double heardAt = double.NegativeInfinity;
        private bool sampledListener;
        private float slip, push, remove, rub, trace, search, listen, rest, workTime;
        internal float GlassesOff => remove;
        internal float Listening => listen;
        internal float RailWeight { get; private set; }
        internal float RailError { get; private set; }

        private void FitMaster(Transform shell)
        {
            var source = Resources.Load<GameObject>("City/Cobbler/Master");
            if (!source) throw new InvalidOperationException("Missing cobbler fittings.");
            Transform Part(string name) => CityCobblerWorkerPlan.Anchor(Worker.ModelRoot, name);
            var parent = Part("GEO_FaceSurface");
            SkinnedMeshRenderer NewSkin(string name)
            {
                var skin = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
                skin.transform.SetParent(parent, false);
                return skin;
            }
            var horn = NewSkin("CobblerHorn");
            var lenses = NewSkin("CobblerLenses");
            portrait = CounterWorkerFittings.Fit(Worker, source, "CLO_Outer_cardigan",
                "GEO_Ear.L","GEO_Ear.R","GEO_EarFold.L","GEO_EarFold.R",
                "CLO_Trousers_workCargoPocket.L","CLO_Trousers_workCargoPocket.R");
            blink = CharacterJointDeformation.FindShape(portrait.sharedMesh,"Face.Blink");
            peer = CharacterJointDeformation.FindShape(portrait.sharedMesh,"Peer");
            wrist = Part("hand.R");
            rightPalm = Worker.GetComponent<NpcHandPose>().GetAnatomicalFrame(false);
            welt = CityCobblerWorkerPlan.Anchor(shell,"ANCHOR_Welt").position;
            glasses = new GameObject("Cobbler spectacles pivot").transform;
            glasses.SetParent(Worker.Head, false);
            // The rim and lenses share one rigid transform even when removed.
            foreach (var skin in new[] { horn, lenses })
            {
                var bones = skin.bones;
                for (int i=0; i<bones.Length; i++)
                    if (bones[i] == Worker.Head) bones[i] = glasses;
                skin.bones = bones;
                skin.rootBone = glasses;
                skin.localBounds = new Bounds(portrait.localBounds.center, Vector3.one * 1.35f);
            }
            horn.sharedMaterial = portrait.sharedMaterial;
            var block = new MaterialPropertyBlock();
            portrait.GetPropertyBlock(block);
            horn.SetPropertyBlock(block);
            lenses.sharedMaterial = Resources.Load<Material>("Pawnshop/Materials/PawnshopGlass");
            lenses.shadowCastingMode = ShadowCastingMode.Off;
            block.Clear();
            block.SetColor("_BaseColor", new Color(.58f,.57f,.48f,.105f));
            lenses.SetPropertyBlock(block);
            // Derive the bridge from both lens centres, independent of FBX units.
            Vector3 sum = default;
            var vertices = CityPedestrianShoeContacts.SkinWorldVertices(lenses);
            foreach (Vector3 p in vertices) sum += p;
            Vector3 centre = sum / vertices.Length;
            bridge = glasses.InverseTransformPoint(centre);
            temple = glasses.InverseTransformPoint(centre + Worker.transform.right*.082f - Worker.transform.forward*.014f);
        }

        private static float Window(float t, float a, float b, float c, float d) =>
            Smooth(a,b,t) * (1f-Smooth(c,d,t));

        // All pauses are between visits. The resident leaves a pair, then
        // returns for it on the same 228 s rhythm as RidgeParcelVisit.
        private void HandsAtRest(double seconds, float elapsed, bool seek)
        {
            workTime = Mathf.Repeat(elapsed,RidgeParcelVisit.ShoeVisitSeconds);
            float t = workTime;
            rest = push = remove = rub = trace = search = slip = listen = 0f;
            if (seek || !IsWorking || hidden)
            {
                sampledListener = false;
                heardAt = double.NegativeInfinity;
            }
            if (!IsWorking || hidden) return;
            slip = Window(t, 68f,92f,96f,96.7f);
            push = Window(t, 95.1f,96f,96.8f,97.65f);
            remove = Window(t, 162f,163.3f,166.7f,168f);
            rub = Window(t, 163.45f,164.25f,165.78f,166.56f);
            trace = Window(t, 29f,30.1f,32.5f,33.5f);
            search = Window(t, 98f,98.6f,99.2f,100f);
            rest = Window(t,27f,28.6f,34f,35.6f) + Window(t,93f,94.6f,100.3f,101.9f)
                + Window(t,159f,160.6f,169.65f,171.25f);
            // Sound cue from approaching footfalls, with a short response delay.
            if (!seek && viewer)
            {
                Vector3 delta = viewer.position - Worker.transform.position;
                float distance = delta.sqrMagnitude;
                if (sampledListener && distance < 4.6f*4.6f && Mathf.Abs(delta.y)<2.6f &&
                    (lastListener - Worker.transform.position).sqrMagnitude >= 4.6f*4.6f &&
                    (viewer.position-lastListener).sqrMagnitude < 1f && seconds-heardAt>12d)
                    heardAt = seconds;
                lastListener = viewer.position;
                sampledListener = true;
            }
            float footsteps = Window((float)(seconds-heardAt),.31f,.85f,1.9f,2.72f);
            listen = Mathf.Max(Window(t,48.3f,49.1f,52.6f,54.6f),
                footsteps * (1f-Window(t,51f,53f,61f,63f))) * (1f-rest);
        }

        private void Touch(bool left, Vector3 palm, Vector3 normal, Vector3 axis, float weight, float curl)
        {
            if (weight<=0f) return;
            var anatomy = left ? leftPalm : rightPalm;
            Transform hand = left ? leftHand : wrist;
            Vector3 grip = (left ? Worker.LeftGrip : Worker.RightGrip).position;
            var offset = Quaternion.Inverse(hand.rotation)*(grip-hand.position);
            Quaternion rotation = anatomy.ResolveHandRotation(normal,axis);
            var socket = palm + rotation*(offset-anatomy.PalmCentreInHand);
            if (left) Worker.ApplyHandContacts(null,socket,null,rotation,weight);
            else Worker.ApplyHandContacts(socket,null,rotation,null,weight);
            fingers.SetGrip(left,Mathf.Lerp(left ? fingers.LeftGripWeight : fingers.RightGripWeight,curl,weight));
        }

        private void LookAndFeel(double seconds, float walking, bool morning, float inspect, Vector3 pair)
        {
            var root = Worker.transform;
            Vector3 r=root.right, f=root.forward, up=Vector3.up;
            float time=(float)(seconds%1200d), t=workTime;
            float blinkTime = Mathf.Repeat(time,4.9f);
            float shut = Mathf.Max(Window(blinkTime,.08f,.2f,.24f,.39f),rub);
            float check = IsWorking ? Window(Mathf.Repeat(t,12.8f),2f,3.1f,5.2f,6.1f) : 0f;
            float focus = Mathf.Max(check,Mathf.Max(inspect,listen));
            portrait.SetBlendShapeWeight(blink,100f*shut);
            portrait.SetBlendShapeWeight(peer,100f*focus*(1f-shut));
            float yaw = 0f;
            if (listen>0f)
            {
                Vector3 direction = viewer && seconds-heardAt < 3d ? viewer.position-root.position : r;
                yaw = Mathf.Clamp(Vector3.SignedAngle(f,Vector3.ProjectOnPlane(direction,up),up),-54f,54f);
            }
            var head = Worker.Head;
            float down = IsWorking ? (16f+8f*check)*(1f-rest)*(1f-inspect) : walking>0f ? 15f : 0f;
            head.rotation = Quaternion.AngleAxis((yaw-6f)*listen,up)
                * Quaternion.AngleAxis(Mathf.Lerp(down,-19f,listen)+11f*trace+7f*inspect,r)
                * Quaternion.AngleAxis(6f*focus-5f*listen,f)*head.rotation;
            glasses.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            var nose = glasses.TransformPoint(bridge);
            glasses.position += (f*.011f-up*.016f)*slip;
            float hold = Window(t,161f,162f,168f,169.2f)*rest;
            if (remove>0f)
            {
                // Clear both ears before lowering the rims, and reverse when putting them back.
                float draw = Smooth(0f,.60f,remove), lower = Smooth(.6f,1f,remove);
                Vector3 hinge = glasses.TransformPoint(temple);
                glasses.rotation = Quaternion.AngleAxis(28f*lower,r)*glasses.rotation;
                Vector3 target = hinge + f*.19f*draw + (r*.13f-up*.17f)*lower;
                glasses.position += target-glasses.TransformPoint(temple);
            }
            Vector3 atTemple = glasses.TransformPoint(temple);
            float shake = .0025f*Mathf.Sin(time*24f);
            Touch(false,atTemple+r*(.031f+shake)-up*.023f,-r,up+f*.25f,Mathf.Max(push,hold),.51f);
            Touch(true,nose+f*.044f-up*(.019f+shake*2f),-f,up+.25f*r,rub,.27f);
            Touch(false,welt+r*.057f+up*.041f+f*(.03f*Mathf.Sin((t-30f)*2.4f)),
                -up,-r+f*.23f,trace,.14f);
            Touch(false,awlRest.position+up*.042f+r*(.051f*Mathf.Sin((t-99f)*5f)),
                -up,f,search,.12f);
            if (inspect>0f)
                Touch(true,pair-r*.082f-up*.075f,up,f+r*.18f,inspect,.29f);
            RailWeight = RailError = 0f;
            if (walking<=0f) return;
            Vector3 p = Quaternion.Inverse(site.Rotation)*(root.position-site.Origin);
            if (Mathf.Abs(p.z-2.47f)>.15f) return;
            RailWeight = Window(p.x,.99f,1.33f,2.07f,2.43f);
            if (RailWeight<=0f) return;
            // Shift the shoulders over the supporting hand, keeping the feet
            // on the sampled step. He looks down for the next edge.
            spine.rotation = Quaternion.AngleAxis((morning ? -10f : 10f)*RailWeight,f)*spine.rotation;
            float u = Mathf.InverseLerp(2.113f,1.275f,p.x+(morning ? -.075f : .075f));
            Vector3 rail = site.ToWorld(new Vector3(Mathf.Lerp(2.113f,1.275f,u),
                Mathf.Lerp(1.105f,1.409f,u),3.066f));
            Vector3 railAxis = site.Rotation*new Vector3(-.838f,.304f,0f);
            bool left = !morning;
            var hand = left ? leftHand : wrist;
            var frame = left ? leftPalm : rightPalm;
            Pose palm = frame.ResolveCylinderPose(rail,morning ? railAxis : -railAxis,-up);
            Vector3 grip = (left ? Worker.LeftGrip : Worker.RightGrip).position;
            var socket = palm.position+palm.rotation*(Quaternion.Inverse(hand.rotation)*(grip-hand.position));
            if (left) Worker.ApplyHandContacts(null,socket,null,palm.rotation,RailWeight);
            else Worker.ApplyHandContacts(socket,null,palm.rotation,null,RailWeight);
            fingers.SetGrip(left,RailWeight);
            RailError = Vector3.Distance(fingers.AnatomicalCylinderCentre(left),rail);
        }
    }
}
