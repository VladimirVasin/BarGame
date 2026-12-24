using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityLaundryController
    {
        internal const string PressmanPath = "City/LaundryPressman";
        private static readonly Color Glove = new Color32(193, 153, 58, 255);
        internal static readonly Dictionary<string, Color> Dyes = Uniform();
        private static readonly int Wind = Shader.PropertyToID("_CityWind");

        private static Dictionary<string, Color> Uniform()
        {
            Color blue = new Color32(126, 161, 176, 255);
            Color canvas = new Color32(222, 214, 185, 255);
            var dyes = new Dictionary<string, Color>
            {
                ["CLO_Outer_workBody"] = blue,
                ["CLO_Outer_workButton3"] = new Color32(239, 234, 213, 255),
                ["CLO_Outer_workButton2"] = new Color32(61, 69, 63, 255),
                ["CLO_Outer_workButton1"] = new Color32(122, 77, 45, 255),
                ["CLO_Outer_workButton0"] = new Color32(64, 48, 36, 255),
                ["CLO_ApronPanel"] = canvas,
                ["CLO_ApronPocket"] = new Color32(203, 198, 168, 255)
            };
            foreach (string side in new[] { ".L", ".R" })
            {
                dyes["CLO_ApronStrap" + side] = canvas;
                dyes["CLO_Outer_workPocket" + side] = Glove;
            }
            return dyes;
        }

        private Transform hour, minute, fan, towel;
        private readonly Transform[] sheets = new Transform[3];
        private Vector3 hook, leftSweep, rightSweep;
        private SkinnedMeshRenderer face;
        private int blink, frown;
        private int lastMinute = -1;
        private float nextSteam;

        private void FitPressman()
        {
            GameObject prefab = Resources.Load<GameObject>(PressmanPath);
            if (!prefab) throw new InvalidOperationException("Missing laundry worker fittings");
            face = CounterWorkerFittings.Fit(Worker, prefab, "CLO_Outer_work",
                "GEO_Ear.L", "GEO_Ear.R", "GEO_EarFold.L", "GEO_EarFold.R",
                "CLO_Outer_workPocketFlap.L", "CLO_Outer_workPocketFlap.R");
            blink = CharacterJointDeformation.FindShape(face.sharedMesh, "Face.Blink");
            frown = CharacterJointDeformation.FindShape(face.sharedMesh, "Face.Frown");
            if (blink < 0 || frown < 0) throw new InvalidOperationException("Missing pressman expressions");
            var block = new MaterialPropertyBlock();
            foreach (var skin in Worker.ModelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string id = skin.name;
                if (skin.forceRenderingOff || id.StartsWith("CLO_Shirt_", StringComparison.Ordinal) ||
                    id.Contains("CargoPocket", StringComparison.Ordinal))
                {
                    skin.enabled = false;
                    continue;
                }
                Color dye;
                if (id.StartsWith("GEO_Hand", StringComparison.Ordinal)) dye = Glove;
                else if (id.StartsWith("CLO_Trousers_", StringComparison.Ordinal)) dye = new Color32(53, 61, 68, 255);
                else if (id.StartsWith("CLO_Boot_", StringComparison.Ordinal)) dye = new Color32(37, 42, 40, 255);
                else if (id == "GEO_FaceSurface") dye = new Color32(243, 245, 232, 255);
                else continue;
                skin.GetPropertyBlock(block);
                block.SetColor("_BaseColor", dye);
                block.SetColor("_Color", dye);
                skin.SetPropertyBlock(block);
            }

            Transform Pivot(string key) => CityLaundryAssetProvider.FindPart(ModelRoot, "MOVE_" + key);
            hour = Pivot("Hour");
            minute = Pivot("Minute");
            fan = Pivot("Fan");
            towel = Pivot("OwnTowel");
            hook = towel.position;
            for (int i = 0; i < sheets.Length; ++i) sheets[i] = Pivot("Sheet" + i);
        }

        private void SampleFittings(double seconds)
        {
            int minutes = (int)(seconds * GameTimeState.GameMinutesPerRealSecond % 1440d);
            if (minutes != lastMinute)
            {
                lastMinute = minutes;
                hour.rotation = Plan.Rotation * Quaternion.Euler(0, 0, minutes * .5f);
                minute.rotation = Plan.Rotation * Quaternion.Euler(0, 0, minutes * 6f);
            }
            fan.rotation = Plan.Rotation * Quaternion.Euler(0, 0, (float)(seconds * 446d % 360d));
            towel.SetPositionAndRotation(hook, Plan.Rotation);
            towel.localScale = Vector3.one;
            Vector4 wind = Shader.GetGlobalVector(Wind);
            float pressure = Vector3.Dot(Plan.Forward, new Vector3(wind.x, 0, wind.y)) * wind.z;
            for (int i = 0; i < sheets.Length; ++i)
            {
                float flutter = Mathf.Sin((float)(seconds % 3600d) * 3.6f + i * .73f);
                float angle = Mathf.Clamp(-pressure * (9 + 3 * flutter), -19, 19);
                sheets[i].rotation = Plan.Rotation * Quaternion.Euler(angle, 0, 0);
            }
            if (!GameTimeScaleRuntime.IsPaused && Time.time >= nextSteam && seconds % 9 < 1.8)
            {
                nextSteam = Time.time + .17f;
                LocalAir.Plume(Plan.World(new Vector3(2.54f, 4.09f, -1.49f)), Vector3.up * .43f,
                    new Color(.79f, .82f, .8f, .23f), .28f, 1.35f, true);
            }
        }

        private static float Pulse(float t, float start, float up, float down, float end) =>
            Smooth((t - start) / (up - start)) * (1 - Smooth((t - down) / (end - down)));

        private float Scrutiny(float phase)
        {
            if (!PresentationObserver || phase < 2.5f || phase > 5.5f) return 0f;
            var delta = PresentationObserver.position - Worker.Head.position;
            return delta.sqrMagnitude < 10f && Vector3.Dot(delta, Worker.transform.forward) > .05f
                ? Pulse(phase, 2.5f, 3.1f, 4.75f, 5.5f) : 0f;
        }

        private void Express(double seconds, float phase, float inspect, float scrutiny)
        {
            float shut = Pulse((float)(seconds % 4.89), .5f, .59f, .61f, .74f);
            face.SetBlendShapeWeight(blink, 100f * Mathf.Max(shut, Mathf.Max(.44f * inspect, .32f * scrutiny)));
            face.SetBlendShapeWeight(frown, 55f * inspect + 64f * scrutiny);
            var head = Worker.Head;
            float tilt = 9f * inspect + 13f * Pulse(phase, 3f, 3.55f, 3.76f, 4.5f) * scrutiny - 7f * scrutiny;
            head.rotation = Quaternion.AngleAxis(7f * inspect - 5f * scrutiny, Worker.transform.forward) *
                Quaternion.AngleAxis(tilt, Worker.transform.right) * head.rotation;
            float press = Pulse(phase, 5.64f, 5.89f, 6.02f, 6.42f);
            float pat = Pulse(phase, 6.03f, 6.19f, 6.26f, 6.51f);
            Vector3 smooth = Worker.transform.forward * (.071f * press);
            Vector3 tap = Worker.transform.right * (.045f * pat);
            leftSweep = smooth + tap;
            rightSweep = smooth - tap + Worker.transform.right * (.019f * inspect * Mathf.Sin(phase * 23));
        }

        // The hands leave both handles only while the load rests on the trolley.
        // Absolute phases make a mid-action return from another area unambiguous.
        private void AtTrolley(float phase, int task, float lean, Quaternion upright)
        {
            float u = phase - 24f;
            float gesture = Pulse(u, .06f, 1.35f, 4.75f, 5.94f);
            Transform body = Worker.transform;
            spine.rotation = Quaternion.AngleAxis(lean, body.right) * upright;
            float wipe = Pulse(u, 1.49f, 2.33f, 3.73f, 4.63f);
            Vector3 forward = body.forward, across = body.right;
            Vector3 right, left;
            Vector3 rightNormal = -across, leftNormal = across;
            float wave = Mathf.Sin(u * 10);
            float adjust = task == 2 ? Pulse(u, 1.47f, 2.28f, 2.49f, 3.15f) : 0;
            Worker.Head.rotation = Quaternion.AngleAxis(gesture * 16 - 13 * adjust, body.right) * Worker.Head.rotation;
            float handleCurl = 1 - gesture;
            if (task == 0)
            {
                float lift = Pulse(u, 1.36f, 2.17f, 3.87f, 4.52f);
                float straighten = Pulse(u, 4.52f, 4.73f, 4.79f, 5.04f);
                Vector3 target = body.position + forward * .265f + Vector3.up * 1.345f + across * .078f;
                Vector3 cloth = Vector3.Lerp(hook, target, lift) +
                    Vector3.up * (.54f * lift * (1 - lift)) + .019f * straighten * forward;
                towel.SetPositionAndRotation(cloth, Plan.Rotation * Quaternion.Euler(0, 64 * lift, 0));
                towel.localScale = new Vector3(1 - .32f * wipe, 1 - .41f * wipe, 1 + .28f * wipe);
                right = cloth + across * .04f - forward * .041f;
                left = Vector3.Lerp(body.position + Vector3.up * 1.25f + forward * .25f - across * .14f,
                    cloth - across * .052f - Vector3.up * (.055f + .042f * wave), wipe);
                fingers.SetGrip(false, handleCurl + .67f * gesture);
                fingers.SetGrip(true, handleCurl + .24f * wipe);
            }
            else if (task == 1)
            {
                // Tug the cuff on a raised forearm, then brush lint from the bib.
                left = body.position + Vector3.up * 1.425f + forward * .345f - across * .055f;
                right = Vector3.Lerp(left - Vector3.up * (.14f + .024f * wave) - forward * .035f,
                    body.position + Vector3.up * (1.18f + .063f * wave) + forward * .201f + across * .07f,
                    Smooth((u - 3) / .68f));
                rightNormal = -forward;
                fingers.SetGrip(false, handleCurl + .58f * wipe);
                fingers.SetGrip(true, handleCurl);
            }
            else
            {
                // Raise a knuckle to the bridge, then inspect both palms.
                // Centre between the two hinge studs, in rotation-only head metres.
                Vector3 bridge = Worker.Head.position + Worker.Head.rotation * new Vector3(0, .121f, -.072f);
                left = body.position + Vector3.up * 1.308f + forward * .30f - across * .146f;
                right = Vector3.Lerp(left + across * .292f, bridge +
                    forward * .043f + across * .057f - Vector3.up * .043f, adjust);
                leftNormal = Vector3.up;
                rightNormal = Vector3.Lerp(Vector3.up, -across, adjust);
                fingers.SetGrip(false, handleCurl + .85f * adjust);
                fingers.SetGrip(true, handleCurl);
            }
            Pose Reach(HandContact hand, Vector3 centre, Vector3 normal, bool isLeft)
            {
                var resting = HandGoal(hand, isLeft, 1, forward, out _);
                var distal = Vector3.Lerp(forward + Vector3.up * .48f, Vector3.up - forward * .33f, isLeft ? 0 : adjust);
                var rotation = hand.Anatomy.ResolveHandRotation(normal, distal);
                return new Pose(Vector3.Lerp(resting.position,
                    centre + rotation * (hand.Socket - hand.Anatomy.PalmCentreInHand), gesture),
                    Quaternion.Slerp(resting.rotation, rotation, gesture));
            }
            var a = Reach(rightHand, right, rightNormal, false);
            var b = Reach(leftHand, left, leftNormal, true);
            Worker.ApplyHandContacts(a.position, b.position, a.rotation, b.rotation);
        }
    }
}
