using UnityEngine;

namespace BarPromenade
{
    // One hat throughout. The reversed boarding clip retraces the
    // same grip and arc, including after a scene starts with him seated.
    internal sealed class LastRouteFerrymanHat
    {
        private readonly Transform head, root, pivot;
        private readonly Vector3 centreInHead;
        private readonly Quaternion bind;
        private readonly AnatomicalHandFrame palm;
        private readonly LastRouteFerrymanRigAnchors rig;
        private const float Stowed = .435f;
        private readonly SkinnedMeshRenderer[] parts = new SkinnedMeshRenderer[3];
        private bool hidden, lifted;
        private readonly SkinnedMeshRenderer felt;
        private readonly int[] liftKeys = new int[8], dipKeys = new int[8];
        private readonly Vector3[] rim = new Vector3[8];
        private readonly float[] pressure = new float[8];
        private bool relaxed = true;

        internal LastRouteFerrymanHat(LastRouteFerrymanRigAnchors rig)
        {
            this.rig = rig;
            root = rig.transform;
            head = rig.HeadAnchor;
            palm = rig.HandPose.GetAnatomicalFrame(false);
            pivot = new GameObject("Ferryman felt hat").transform;
            pivot.SetParent(head, false);
            bind = Quaternion.Inverse(root.rotation) * head.rotation;
            int index = 0;
            foreach (string part in new[] { "Peak", "Band", "Crown" })
            {
                var skin = CityPedestrianHandProps.FindSocket(root, "CLO_Hat_everyday" + part)
                    .GetComponent<SkinnedMeshRenderer>();
                parts[index++] = skin;
                var points = CityPedestrianShoeContacts.SkinWorldVertices(skin);
                var bounds = new Bounds(head.InverseTransformPoint(points[0]), Vector3.zero);
                Vector3 sum = default;
                foreach (var point in points)
                {
                    var local = head.InverseTransformPoint(point);
                    bounds.Encapsulate(local);
                    sum += local;
                }
                if (part == "Peak")
                {
                    felt = skin;
                    centreInHead = sum / points.Length;
                    for (int j = 0; j < rim.Length; ++j)
                    {
                        liftKeys[j] = CharacterJointDeformation.FindShape(skin.sharedMesh, "FeltLift" + j);
                        dipKeys[j] = CharacterJointDeformation.FindShape(skin.sharedMesh, "FeltDip" + j);
                        if (liftKeys[j] < 0 || dipKeys[j] < 0)
                            throw new System.InvalidOperationException("Missing felt edge deformation.");
                        var direction = root.rotation * Quaternion.Euler(0, 45 * j, 0) * Vector3.forward;
                        float farthest = float.NegativeInfinity;
                        foreach (var point in points)
                        {
                            float distance = Vector3.Dot(point - head.position, direction);
                            if (distance <= farthest) continue;
                            farthest = distance;
                            rim[j] = head.InverseTransformPoint(point);
                        }
                    }
                    bounds.Expand(.062f / head.lossyScale.x);
                }
                var bones = skin.bones;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] == head) bones[i] = pivot;
                skin.bones = bones;
                skin.rootBone = pivot;
                skin.localBounds = bounds;
            }
        }

        private static float Ease(float t, float a, float b) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        // Soft felt against the hand and the front of the coat. Sample
        // the undeformed edge so that a crease cannot feed back on itself.
        private void Flex(float grip, Vector3 shoulders, Quaternion frame, bool atCoat)
        {
            if (relaxed && grip == 0f) return;
            bool active = false;
            var inverse = Quaternion.Inverse(frame);
            for (int j = 0; j < rim.Length; ++j)
            {
                float force = j == 3 ? .43f * grip : j == 4 ? -.18f * grip : 0f;
                if (atCoat)
                {
                    var p = inverse * (pivot.TransformPoint(rim[j]) - shoulders);
                    if (Mathf.Abs(p.x) < .23f && p.y < .015f)
                        force = Mathf.Max(force, Mathf.InverseLerp(.18f, .128f, p.z));
                }
                float old = pressure[j];
                float next = Mathf.MoveTowards(old, force, Time.deltaTime * (Mathf.Abs(force) > Mathf.Abs(old) ? 22f : 5f));
                active |= next != 0f;
                if (next == old) continue;
                pressure[j] = next;
                if (next >= 0f || old > 0f) felt.SetBlendShapeWeight(liftKeys[j], 100f * Mathf.Max(0f, next));
                if (next <= 0f || old < 0f) felt.SetBlendShapeWeight(dipKeys[j], 100f * Mathf.Max(0f, -next));
            }
            relaxed = !active;
        }

        internal void Apply(float t)
        {
            // The hand reaches inside the lapel before letting go. On
            // exit the same contact reveals all three pieces together.
            bool stow = t >= Stowed;
            if (hidden != stow)
            {
                hidden = stow;
                foreach (var skin in parts) skin.forceRenderingOff = hidden;
            }

            if (t <= .13f && lifted)
            {
                pivot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                lifted = false;
            }
            if (t >= .55f || (t <= 0f && relaxed)) return;

            var shoulders = (rig.LeftUpperArm.position + rig.RightUpperArm.position) * .5f;
            var up = (shoulders - rig.Pelvis.position).normalized;
            var frame = Quaternion.LookRotation(Vector3.ProjectOnPlane(root.forward, up), up);
            Vector3 centre = head.TransformPoint(centreInHead);
            Quaternion rotation = head.rotation * Quaternion.Inverse(bind);
            if (t > .13f)
            {
                lifted = true;
                // Clear the brow before turning the brim flat against the
                // chest. The wrist follows through after the felt disappears.
                float clear = Ease(t, .17f, .286f);
                float lower = Ease(t, .248f, .395f);
                float tuck = Ease(t, .34f, .455f);
                var reachOut = shoulders + root.forward * .465f;
                centre += Vector3.up * (.14f * Ease(t, .13f, .215f));
                centre = Vector3.Lerp(centre, new Vector3(reachOut.x, centre.y, reachOut.z), clear);
                centre.y = Mathf.Lerp(centre.y, shoulders.y - .31f, lower);
                var lapel = shoulders + frame * new Vector3(-.108f, -.36f, .095f);
                centre = Vector3.Lerp(centre, lapel, tuck);
                rotation = Quaternion.Slerp(rotation, root.rotation, clear);
                rotation = Quaternion.Slerp(rotation, frame * Quaternion.Euler(88f, 0f, 0f), Ease(t, .286f, .395f));
                pivot.SetPositionAndRotation(centre, rotation * bind);
                pivot.position += centre - pivot.TransformPoint(centreInHead);
            }

            float reach = LastRouteDoorHandContact.Hold(t, .004f, .13f, .455f, .55f);
            Flex(reach, shoulders, frame, t > .35f);
            if (reach <= 0f) return;
            var grip = centre + rotation * new Vector3(.092f, .029f, -.16f);
            var wrist = rig.RightHand;
            var wristRotation = palm.ResolveHandRotation(rotation * Vector3.down,
                rotation * new Vector3(-.5f, 0f, .866f));
            Vector3 goal = palm.ResolveHandPosition(grip, wristRotation);
            var hint = rig.RightUpperArm.position + root.right * .43f + Vector3.down * .18f;
            SeatedArmIk.SolveTwoBone(rig.RightUpperArm, rig.RightForearm, wrist,
                Vector3.Lerp(wrist.position, goal, reach), Quaternion.Slerp(wrist.rotation, wristRotation, reach),
                Vector3.Lerp(rig.RightForearm.position, hint, reach));
            rig.HandPose.SetGrip(false, .36f * reach, NpcHandGripKind.Cylindrical);
        }
    }
}
