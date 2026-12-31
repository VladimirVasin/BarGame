using System.Collections.Generic;
using UnityEngine;
using static BarPromenade.NewYearCut;
using static BarPromenade.NewYearEpilogueTiming;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // A passive second copy of the man on the tape. Neither his appearance nor
    // the contents of his bottle belong to the player's current session.
    internal sealed class NewYearViewer
    {
        private readonly Transform viewer, leftEye, rightEye, socket;
        private readonly Joint waist, chest, neck, skull;
        private readonly Arm freeArm, bottleArm;
        private readonly NpcHandPose fingers;
        private readonly AnatomicalHandFrame palm, grip;
        private readonly VodkaBottleView bottle;
        private readonly Vector3 gripLocal, spoutLocal;
        private readonly PlayerCorruptionAppearance appearance;
        private readonly Player3DFaceDeformation face;
        private readonly Player3DFaceAtlasPresenter atlas = new();
        private readonly Renderer cheek;
        private readonly MaterialPropertyBlock water = new();
        private readonly List<Material> layers = new(2);
        private readonly Material tear;
        private static readonly int TearId = Shader.PropertyToID("_Tear");
        private PlayerFacialExpression? lastExpression;

        internal Transform Head => skull.Bone;
        internal Vector3 Eyes => (leftEye.position + rightEye.position) * .5f;
        internal Vector3 Mouth
        {
            get
            {
                // V2's cigarette socket sits beyond and above the lip seam.
                // Resolve in the live face plane as the head tips back.
                Vector3 forward = socket.up;
                Vector3 up = Vector3.ProjectOnPlane(Eyes-socket.position,forward).normalized;
                return socket.position - forward*.035f - up*.0096f;
            }
        }
        internal float LipGap => Vector3.Distance(Mouth, bottle.Mouth.position);
        internal Vector3 BottleNeck => Vector3.Lerp(bottle.Mouth.position, bottle.Grip.position, .32f);
        internal float GripGap => Vector3.Distance(bottle.Grip.position,
            bottleArm.Wrist.position + bottleArm.Wrist.rotation * grip.CylinderCentreInHand);
        internal bool TearVisible { get; private set; }
        internal int Level => appearance.AppliedLevel;

        internal NewYearViewer(Transform parent)
        {
            // The product factory binds the live glass cells before we put
            // this group into the dormant apartment.
            viewer = new GameObject("Viewer").transform;
            try { bottle = VodkaBottleView.Create(viewer); }
            finally { viewer.SetParent(parent, false); }
            bottle.SetOpened(true);
            gripLocal = bottle.transform.InverseTransformPoint(bottle.Grip.position);
            spoutLocal = bottle.transform.InverseTransformPoint(bottle.Mouth.position);

            var rig = Player3DResources.Instantiate(viewer);
            rig.Animator.enabled = false;
            var clothes = HeroOutfit.Workwear;
            rig.GetComponent<PlayerWardrobe>().Wear(new HeroOutfit(null, clothes.Shirt, clothes.Trousers, null));
            foreach (var renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                renderer.updateWhenOffscreen = true;
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(rig.transform, name);
            var across = Bone("upper_arm.R").position - Bone("upper_arm.L").position;
            rig.transform.Rotate(Vector3.up, Vector3.SignedAngle(Vector3.ProjectOnPlane(across, Vector3.up),
                Vector3.right, Vector3.up), Space.World);
            fingers = rig.GetComponent<NpcHandPose>();
            palm = fingers.GetAnatomicalFrame(true);
            grip = fingers.GetAnatomicalFrame(false, NpcHandGripKind.Bottle);
            fingers.PrepareGrip(false, NpcHandGripKind.Bottle);
            appearance = PlayerCorruptionAppearance.Ensure(rig);
            appearance.ApplyLevel(HeroCorruptionRules.LastLevel);
            atlas.Configure(rig.FaceAtlas);
            face = new Player3DFaceDeformation(rig.FaceAtlas);
            cheek = rig.FaceAtlas.Renderer;
            cheek.GetSharedMaterials(layers);
            tear = Resources.Load<Material>("Church/ConfessionTear");
            water.SetVector("_SpillPosition", new Vector3(0, 1.02f, 2.60f));
            water.SetColor("_SpillColor", new Color(1.54f, 2.2f, 3.1f));

            waist = new Joint(rig.Anchors.Spine);
            chest = new Joint(rig.Anchors.Chest);
            neck = new Joint(Bone("neck"));
            skull = new Joint(rig.Anchors.Head);
            leftEye = Head.Find("face.eye.L");
            rightEye = Head.Find("face.eye.R");
            socket = rig.Anchors.Mouth;
            freeArm = new Arm(Bone("clavicle.L"), Bone("upper_arm.L"), Bone("forearm.L"), Bone("hand.L"));
            bottleArm = new Arm(Bone("clavicle.R"), Bone("upper_arm.R"), Bone("forearm.R"), Bone("hand.R"));

            // Preserve the standing sole heights and splay the knees. The
            // chair supports the pelvis throughout the shot.
            var leftFoot = Bone("foot.L");
            var rightFoot = Bone("foot.R");
            float sole = leftFoot.position.y;
            rig.Anchors.Pelvis.position = new Vector3(-.014f, .479f, -.043f);
            LimbTwoBoneIk.Solve(Bone("thigh.L"), Bone("shin.L"), leftFoot,
                new Vector3(-.215f, sole, .408f), Quaternion.AngleAxis(-21, Vector3.up) * leftFoot.rotation,
                new Vector3(-.32f, .60f, .63f));
            LimbTwoBoneIk.Solve(Bone("thigh.R"), Bone("shin.R"), rightFoot,
                new Vector3(.237f, sole, .497f), Quaternion.AngleAxis(14, Vector3.up) * rightFoot.rotation,
                new Vector3(.38f, .60f, .63f));
            Pose(0);
        }

        internal void Pose(float t)
        {
            float reach = Smooth(Raise, FirstGulp - .35f, t);
            float swallow = 0, drunk = 0;
            for (int i = 0; i < Gulps; ++i)
            {
                float age = t - At(i);
                swallow += Smooth(-.13f, .045f, age) - Smooth(.045f, .35f, age);
                drunk += Smooth(-.095f, .22f, age) / Gulps;
            }
            float breath = Sin(t * 1.48f + .45f * Sin(.84f * t));
            float hitch = Smooth(Tear - .24f, Tear + .12f, t) - Smooth(Tear + .12f, Tear + .61f, t);
            float slack = Smooth(Tear + .3f, Raise - .1f, t) * (1 - reach);
            float tip = Smooth(FirstGulp - .78f, FirstGulp, t);
            // Absolute joint frames keep the slouch curved, and keep the eyes
            // on the glass independently of the heaving ribs.
            waist.Turn(-14 + reach, -4, 5);
            chest.Turn(23 + .9f * breath + hitch + 4 * slack - 25 * reach, -2, 5 - 4 * reach);
            neck.Turn(32 + breath + 6 * slack - 34 * reach - 12 * drunk - 3 * swallow, 1, 4);
            skull.Turn(4 + .5f * breath + 5 * slack - 10 * reach - 12 * tip - 20 * drunk - 3.7f * swallow,
                1 + .45f * Sin(.94f * t) + 6 * reach, 3.5f - 4 * reach - 1.3f * hitch);
            float blink = Max(hitch, Smooth(7.31f, 7.49f, t) - Smooth(7.54f, 7.92f, t));
            blink = Max(blink, Smooth(FirstGulp - .25f, FirstGulp, t) - Smooth(FirstGulp + .24f, FirstGulp + .59f, t));
            var expression = blink > .78f ? PlayerFacialExpression.ClosedBlink :
                blink > .29f || swallow > .6f ? PlayerFacialExpression.HalfBlink : PlayerFacialExpression.Glazed;
            if (lastExpression != expression)
            {
                atlas.Apply(expression, true, appearance.FaceTexture);
                face.Apply(expression);
                lastExpression = expression;
            }
            face.SetMouth(8 + 4 * breath + 14 * reach + 15 * swallow, 53 * reach + 19 * swallow);
            TearDownCheek(t - Tear);

            var rest = palm.ResolveHandRotation(Vector3.down, new Vector3(.15f, -.21f, 1));
            freeArm.Place(palm.ResolveHandPosition(new Vector3(-.36f, .658f, .256f), rest), rest,
                new Vector3(-.43f, .53f, -.12f), 11f);
            if (fingers.LeftGripWeight == 0) fingers.SetGrip(true, .17f);
            if (fingers.RightGripWeight != 1 || fingers.GetGripKind(false) != NpcHandGripKind.Bottle)
                fingers.SetGrip(false, 1, NpcHandGripKind.Bottle);
            Drink(t, reach, tip, swallow, drunk);
        }

        private void Drink(float t, float reach, float tip, float swallow, float drunk)
        {
            float shake = .54f * Sin(32 * t) + .31f * Sin(47 * t);
            float pitch = 6 + 81 * Smooth(.12f, 1, reach) + 17 * tip + 24 * drunk + 4 * swallow + shake;
            var rotation = Quaternion.AngleAxis(13 + 6 * reach, Vector3.up) *
                Quaternion.AngleAxis(-pitch, Vector3.right) * Quaternion.AngleAxis(90, Vector3.up);
            // The base swings clear of the knees first. Once the rim reaches
            // the mouth the same live point is its hinge through every gulp.
            var lap = new Vector3(.107f + .002f * shake, .764f, .31f);
            var arc = new Vector3(.056f, -.022f, .18f) * (4 * reach * (1 - reach));
            var position = Vector3.Lerp(lap - rotation * gripLocal, Mouth - rotation * spoutLocal, reach) + arc;
            bottle.transform.SetPositionAndRotation(position, rotation);
            var wrist = grip.ResolveCylinderPose(bottle.Grip.position, bottle.transform.up, -bottle.transform.forward);
            bottleArm.Place(wrist.position, wrist.rotation,
                new Vector3(.35f, .52f + .31f * reach, .02f + .43f * reach), -15 + 15 * reach);
            bottle.SetRemaining(.42f * (1 - drunk));
        }

        private void TearDownCheek(float age)
        {
            // Use the same UV-bound water film as the confession. It stays on
            // the hollow cheek even when the lids and jaw change underneath.
            bool visible = age > 0 && age < 5.3f;
            if (visible != TearVisible)
            {
                if (visible) layers.Add(tear);
                else
                {
                    cheek.SetPropertyBlock(null, layers.Count - 1);
                    layers.RemoveAt(layers.Count - 1);
                }
                cheek.SetSharedMaterials(layers);
                TearVisible = visible;
            }
            if (!visible) return;
            float descent = Smooth(.41f, 3.82f, age);
            float size = Smooth(0, .62f, age) * (1 - Smooth(3.52f, 5.3f, age));
            water.SetVector(TearId, new Vector4(2.27f * descent * descent, .81f * size, 0, 0));
            cheek.SetPropertyBlock(water, layers.Count - 1);
        }

        internal void Dispose()
        {
            if (viewer) Object.Destroy(viewer.gameObject);
        }

        private readonly struct Joint
        {
            internal readonly Transform Bone;
            private readonly Quaternion bind;
            internal Joint(Transform bone) { Bone = bone; bind = bone.rotation; }
            internal void Turn(float pitch, float yaw, float roll) =>
                Bone.rotation = Quaternion.Euler(pitch, yaw, roll) * bind;
        }

        private readonly struct Arm
        {
            private readonly Transform shoulder, upper, lower;
            private readonly Quaternion shoulderRest, upperRest, lowerRest, forearmInHand;
            private readonly Vector3 axisInHand;
            internal readonly Transform Wrist;
            internal Arm(Transform shoulder, Transform upper, Transform lower, Transform wrist)
            {
                this.shoulder = shoulder;
                this.upper = upper;
                this.lower = lower;
                Wrist = wrist;
                shoulderRest = shoulder.localRotation;
                upperRest = upper.localRotation;
                lowerRest = lower.localRotation;
                forearmInHand = Quaternion.Inverse(wrist.rotation) * lower.rotation;
                axisInHand = Quaternion.Inverse(wrist.rotation) * (wrist.position - lower.position);
            }

            internal void Place(Vector3 position, Quaternion rotation, Vector3 elbow, float slump)
            {
                shoulder.localRotation = shoulderRest;
                shoulder.rotation = Quaternion.Euler(0, .75f * slump, slump) * shoulder.rotation;
                upper.localRotation = upperRest;
                lower.localRotation = lowerRest;
                LimbTwoBoneIk.Solve(upper, lower, Wrist, position, rotation, elbow);
                // Carry pronation through the forearm. Rotating around the
                // solved elbow-to-wrist axis preserves the grip at the neck.
                var align = Quaternion.FromToRotation(rotation * axisInHand, Wrist.position - lower.position);
                lower.rotation = align * rotation * forearmInHand;
                Wrist.rotation = rotation;
            }
        }
    }
}
