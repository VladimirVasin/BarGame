using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityGlassReturnWorker
    {
        internal const string SorterPath = "City/GlassReturn/Sorter";
        internal static readonly Dictionary<string, Color> Dyes = WorkClothes();

        private static Dictionary<string, Color> WorkClothes()
        {
            Color coat = new Color32(71, 93, 108, 255);
            Color apron = new Color32(48, 79, 68, 255);
            Color boots = new Color32(51, 52, 45, 255);
            var dyes = new Dictionary<string, Color>
            {
                ["CLO_Outer_workBody"] = coat,
                ["CLO_Outer_workButton3"] = new Color32(161,153,132,255),
                ["CLO_ApronPanel"] = apron,
                ["CLO_ApronPocket"] = new Color32(63, 89, 73, 255),
                ["CLO_Trousers_workUpper"] = boots
            };
            foreach (string side in new[] { ".L", ".R" })
            {
                dyes["CLO_Outer_workPocket" + side] = coat;
                dyes["CLO_Outer_workPocketFlap" + side] = coat;
                dyes["CLO_ApronStrap" + side] = apron;
                dyes["CLO_Trousers_warmLower" + side] = boots;
                dyes["CLO_Trousers_warmUpper"] = boots;
                dyes["CLO_Trousers_workLower" + side] = boots;
                dyes["CLO_Trousers_workKneePatch" + side] = boots;
                foreach (string part in new[] { "Shoe", "Shaft", "Eyestay", "Sole" })
                    dyes["CLO_Boot_work" + part + side] = boots;
            }
            return dyes;
        }

        private Transform hour, minute, cup, rag, tin, tray, leftWrist, rightWrist;
        private Vector3 cupStart, ragStart, tinStart, trayStart;
        private SkinnedMeshRenderer portrait;
        private int blink, frown, lips;
        private AnatomicalHandFrame leftFrame, rightFrame;
        private int shownMinute = -1;

        private void FitSorter()
        {
            var source = Resources.Load<GameObject>(SorterPath);
            if (!source) throw new InvalidOperationException("Missing fitted glass sorter");
            portrait = CounterWorkerFittings.Fit(Worker, source, "CLO_Outer_work",
                "GEO_Neck", "GEO_Ear.L", "GEO_Ear.R", "GEO_EarFold.L", "GEO_EarFold.R");
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(Worker.ModelRoot, name);
            leftWrist = Bone("hand.L");
            rightWrist = Bone("hand.R");
            foreach (string side in new[] { ".L", ".R" })
                Bone("GEO_Arm" + side).GetComponent<Renderer>().enabled = true;
            var block = new MaterialPropertyBlock();
            foreach (var surface in Worker.ModelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (surface.forceRenderingOff || surface.name.StartsWith("CLO_Shirt_", StringComparison.Ordinal))
                {
                    surface.enabled = false;
                    continue;
                }
                if (!surface.name.StartsWith("GEO_Hand", StringComparison.Ordinal) ||
                    !surface.name.EndsWith(".L", StringComparison.Ordinal)) continue;
                surface.GetPropertyBlock(block);
                Color canvas = new Color32(104,88,66,255);
                block.SetColor("_BaseColor",canvas);
                block.SetColor("_Color",canvas);
                surface.SetPropertyBlock(block);
            }
            leftFrame = hands.GetAnatomicalFrame(true);
            rightFrame = hands.GetAnatomicalFrame(false);
            blink = CharacterJointDeformation.FindShape(portrait.sharedMesh,"Face.Blink");
            frown = CharacterJointDeformation.FindShape(portrait.sharedMesh,"Face.Frown");
            lips = CharacterJointDeformation.FindShape(portrait.sharedMesh,"Face.Open");
            if (blink < 0 || lips < 0 || frown < 0) throw new InvalidOperationException("Missing sorter expression");
            Transform Pivot(string name) => CityGlassReturnWorld.NormalizePivot(transform, "MOVE_" + name);
            tray = Pivot("Tray"); trayStart = tray.localPosition;
            cup = Pivot("Cup"); cupStart = cup.localPosition;
            rag = Pivot("Wipe"); ragStart = rag.localPosition;
            tin = Pivot("Tin"); tinStart = tin.localPosition;
            hour = Pivot("Hour"); minute = Pivot("Minute");
        }

        private void ResetCounter()
        {
            if (!cup) return;
            cup.SetLocalPositionAndRotation(cupStart, Quaternion.identity);
            tray.localPosition = trayStart;
            rag.localPosition = ragStart;
            tin.localPosition = tinStart;
            tin.localScale = Vector3.one;
        }

        private void SampleClock(double seconds)
        {
            int minutes = (int)(seconds * GameTimeState.GameMinutesPerRealSecond % 1440);
            if (minutes == shownMinute) return;
            shownMinute = minutes;
            hour.localRotation = Quaternion.Euler(0,0,minutes*.5f);
            minute.localRotation = Quaternion.Euler(0,0,minutes*6f);
        }

        private static float Hold(float t,float a,float b,float c,float d) =>
            Ease(t,a,b)*(1f-Ease(t,c,d));

        private void Expression(float time,float inspect = 0, float count = 0)
        {
            float lid = Mathf.Max(inspect*.46f, Hold(Mathf.Repeat(time,4.71f),.3f,.38f,.41f,.55f));
            portrait.SetBlendShapeWeight(blink,100*lid);
            portrait.SetBlendShapeWeight(frown,inspect*44);
            portrait.SetBlendShapeWeight(lips, count*(13+10*Mathf.Sin(time*13)));
        }

        // The legacy wrist socket is offset from the actual finger cylinder.
        // Solve for the measured centre, with the thumb toward the rim.
        private void Touch(bool left, Vector3 contact, float weight, float curl, bool flat = false)
        {
            if (weight <= 0) return;
            var frame = left ? leftFrame : rightFrame;
            Transform wrist = left ? leftWrist : rightWrist;
            Transform grip = left ? Worker.LeftGrip : Worker.RightGrip;
            Vector3 toward = (left ? transform.right : -transform.right) + transform.forward * .42f;
            Quaternion rotation = flat ? frame.ResolveHandRotation(Vector3.down,transform.forward) :
                frame.ResolveCylinderPose(contact,Vector3.up,toward).rotation;
            Vector3 socket = Quaternion.Inverse(wrist.rotation)*(grip.position-wrist.position);
            Vector3 goal = contact + rotation*(socket-(flat ? frame.PalmCentreInHand : frame.CylinderCentreInHand));
            if (left) Worker.ApplyHandContacts(null,goal,null,rotation,weight);
            else Worker.ApplyHandContacts(goal,null,rotation,null,weight);
            hands.SetGrip(left,weight*curl);
        }

        private void Receive(Vector3? glass, Vector3? can, float weight, float time, float look, float lean)
        {
            Vector3 customer = observer ? observer.position : transform.TransformPoint(0,1.65f,2.5f);
            if (customer.y < transform.position.y + 1) customer.y += 1.58f;
            Vector3 target = glass ?? can ?? rest.position;
            Worker.Apply(VillageResidentAction.Idle,time,Vector3.Lerp(target,customer,look));
            spine.rotation = Quaternion.AngleAxis(lean*weight,transform.right)*spine.rotation;
            Worker.Head.rotation = Quaternion.AngleAxis(Mathf.Lerp(16,-lean*weight,look),transform.right)*Worker.Head.rotation;
            if (glass.HasValue) Touch(true,glass.Value,weight,.95f);
            if (can.HasValue) Touch(false,can.Value,weight,.88f);
            Expression(time,look*.36f);
        }

        // Two gaps in each tray-to-crate cycle. Every routine starts and ends
        // at its support. Seeking to a phase does not require a running coroutine.
        private void BetweenTrips(float time, float phase, int cycle, bool closing)
        {
            bool second = phase >= ReturnAt;
            float duration = second ? SortingCycleSeconds-ReturnAt-3.25f : ReturnAt-3.25f;
            float u = Mathf.Clamp01((phase-(second ? ReturnAt : 0)-3.25f)/duration);
            float reach = Hold(u,0,.18f,.82f,1);
            float lift = Hold(u,.18f,.41f,.59f,.82f);
            float wave = Mathf.Sin(Mathf.PI*2*u);
            int action = closing ? (second ? 5 : 0) : second ? 3 + cycle%5 : cycle%3;
            Vector3 target = Bottle.position + Vector3.up*.2f;
            float lean = 0, pitch = 0;
            Vector3? left = null, right = null;
            bool flat = false;
            float curl = .85f;
            switch (action)
            {
                case 0: // Clear the ledge while the bottle is in the crate.
                    lean = 30*reach; flat = true; curl = .07f;
                    rag.localPosition = ragStart + new Vector3((.45f-.222f*Mathf.Cos(u*21))*lift, .026f*lift, .108f*lift);
                    target = rag.position;
                    left = target + Vector3.up*.031f;
                    break;
                case 1:
                    float sip = Hold(u,.4f,.49f,.57f,.68f);
                    Vector3 rim = Worker.transform.position + Vector3.up*1.514f + transform.forward*.203f;
                    Quaternion tilt = Quaternion.AngleAxis(-41*sip,transform.right);
                    Vector3 centre = rim - tilt*(Vector3.up*.10f-transform.forward*.041f);
                    cup.SetPositionAndRotation(Vector3.Lerp(transform.TransformPoint(cupStart),centre,lift) +
                        Vector3.up*(.108f*Mathf.Sin(lift*Mathf.PI)), tilt*transform.rotation);
                    left = cup.position + tilt*(Vector3.up*.053f-transform.right*.061f);
                    target = cup.position;
                    pitch = 9*reach-16*sip;
                    lean = 23*reach*(1-lift);
                    break;
                case 2: // Pinch a can, drop it behind the near lip of the bin.
                    lean = 19*reach;
                    float crush = Ease(u,.38f,.54f), drop = Ease(u,.67f,.83f);
                    float pick = Ease(u,.13f,.34f);
                    tin.localScale = new Vector3(1+.21f*crush,1-.68f*crush,1+.12f*crush);
                    tin.localPosition = tinStart + new Vector3(.456f*Ease(u,.52f,.70f),.41f*(pick-drop),-.345f*Ease(u,.47f,.58f));
                    target = tin.position;
                    right = target + Vector3.up*(.062f-.038f*crush+.41f*drop);
                    curl = .84f+.16f*crush;
                    reach = Hold(u,0,.13f,.68f,.93f);
                    break;
                case 3: // Wristwatch.
                    right = transform.TransformPoint(-.032f,1.33f,1.206f);
                    target = right.Value; pitch = 28*reach; curl = .38f;
                    break;
                case 4: // Roll a shoulder and ease the small of the back.
                    lean = -8*reach;
                    right = transform.TransformPoint(.185f,1.024f,.73f);
                    curl = .27f;
                    break;
                case 5: // Check the row, counting under his breath.
                    target = transform.TransformPoint(.38f+.25f*wave,1.2f,1.36f);
                    pitch = 24*reach;
                    break;
                case 6:
                    left = transform.TransformPoint(-.098f,1.327f,1.088f);
                    target = left.Value; pitch = 22*reach;
                    break;
                default:
                    lean = 26*reach; flat = true; curl = .04f;
                    if (observer && (observer.position-transform.position).sqrMagnitude < 10 &&
                        GameSessionState.IntoxicationLevel > 60)
                    {
                        // Move the change tray only while his palm rests on its near rim.
                        tray.localPosition = trayStart + Vector3.forward * (.085f * lift);
                        left = tray.TransformPoint(.058f, .031f, -.064f);
                    }
                    else left = transform.TransformPoint(-.15f,1.046f,1.55f);
                    right = transform.TransformPoint(.15f,1.046f,1.55f);
                    target = observer && (observer.position-transform.position).sqrMagnitude < 10 ?
                        observer.position : transform.TransformPoint(0,1.56f,5);
                    pitch = -lean;
                    break;
            }
            Worker.Apply(VillageResidentAction.Idle,time,target);
            spine.rotation = Quaternion.AngleAxis(lean,transform.right)*spine.rotation;
            Worker.Head.rotation = Quaternion.AngleAxis(pitch,transform.right)*Worker.Head.rotation;
            if (left.HasValue) Touch(true,left.Value,reach,curl,flat);
            if (right.HasValue) Touch(false,right.Value,reach,curl,flat);
            Expression(time,0,action == 5 ? reach : 0);
        }
    }
}
