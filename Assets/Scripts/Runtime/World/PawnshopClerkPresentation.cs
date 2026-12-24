using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>The clerk keeps the cane in his left hand throughout the counter service.</summary>
    internal sealed class PawnshopClerkPresentation
    {
        internal static readonly Dictionary<string, Color> Dyes = LeatherAndCloth();
        private readonly VillageResidentPresentation actor;
        private readonly NpcHandPose hands;
        private readonly Transform wrist;
        private readonly SkinnedMeshRenderer face;
        private readonly int quote, profit, blink;
        private readonly Transform cane;
        private readonly Vector3 shaft;
        private const float HandleHeight = .96f;

        private static Dictionary<string, Color> LeatherAndCloth()
        {
            var dyes = new Dictionary<string, Color>
            {
                ["CLO_Shirt_workBody"] = new Color32(187, 170, 141, 255),
                ["CLO_Outer_everydayVest"] = new Color32(97, 56, 58, 255)
            };
            foreach (string side in new[] { ".L", ".R" })
                foreach (string piece in new[] { "Palm", "Thumb", "Finger0", "Finger1", "Finger2", "Finger3" })
                    dyes["CLO_Glove" + piece + side] = new Color32(77, 51, 38, 255);
            return dyes;
        }

        internal PawnshopClerkPresentation(VillageResidentPresentation resident)
        {
            actor = resident;
            hands = actor.GetComponent<NpcHandPose>();
            wrist = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "hand.L");
            var source = Resources.Load<GameObject>("Pawnshop/Pawnbroker");
            if (!source) throw new InvalidOperationException("Missing pawnbroker fittings.");

            var glass = new GameObject("MonocleGlass").AddComponent<SkinnedMeshRenderer>();
            glass.transform.SetParent(CityPedestrianHandProps.FindSocket(actor.ModelRoot, "GEO_FaceSurface"), false);
            face = CounterWorkerFittings.Fit(actor, source, "CLO_Shirt_work",
                "CLO_Shirt_workCollar.L", "CLO_Shirt_workCollar.R", "CLO_Shirt_workPlacket",
                "CLO_Outer_everydayPocket.L", "CLO_Outer_everydayPocket.R",
                "CLO_Outer_everydayPocketFlap.L", "CLO_Outer_everydayPocketFlap.R",
                "CLO_Outer_everydayButton0", "CLO_Outer_everydayButton1",
                "CLO_Outer_everydayButton2", "CLO_Outer_everydayButton3");
            quote = CharacterJointDeformation.FindShape(face.sharedMesh, "Quote");
            profit = CharacterJointDeformation.FindShape(face.sharedMesh, "Profit");
            blink = CharacterJointDeformation.FindShape(face.sharedMesh, "Face.Blink");
            glass.rootBone = face.rootBone;
            glass.localBounds = face.localBounds;
            glass.sharedMaterial = Resources.Load<Material>("Pawnshop/Materials/PawnshopGlass");
            glass.shadowCastingMode = ShadowCastingMode.Off;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", new Color(.54f, .58f, .51f, .13f));
            glass.SetPropertyBlock(properties);

            var mesh = CityPedestrianHandProps.FindSocket(source.transform, "ClerkCane").GetComponent<MeshFilter>().sharedMesh;
            cane = new GameObject("ClerkCane").transform;
            cane.SetParent(actor.transform, false);
            cane.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var finish = cane.gameObject.AddComponent<MeshRenderer>();
            finish.sharedMaterial = face.sharedMaterial;
            properties.Clear();
            face.GetPropertyBlock(properties);
            finish.SetPropertyBlock(properties);
            // The FBX origin is at the grip. Recover the long axis and unit scale after import.
            shaft = -mesh.bounds.center.normalized;
            float length = mesh.bounds.center.magnitude + Mathf.Max(mesh.bounds.extents.y, mesh.bounds.extents.z);
            cane.localScale = Vector3.one * (HandleHeight / (length * actor.transform.lossyScale.y));
            hands.PrepareGrip(true, NpcHandGripKind.Cylindrical);
            Support(0f);
        }

        internal void Support(float walk)
        {
            Transform root = actor.transform;
            // Plant before leaning over the tray. The base stays behind the rear counter lip.
            float step = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .84f, walk));
            float lift = .055f * Mathf.Sin(Mathf.PI * step);
            Vector3 centre = root.position - root.right * .34f + Vector3.up * (HandleHeight + lift)
                + root.forward * (.24f + .36f * step - .70f * walk);
            hands.SetGrip(true, 1f);
            Pose goal = hands.GetAnatomicalFrame(true).ResolveCylinderPose(centre, Vector3.up, root.right + .24f * root.forward);
            Vector3 offset = Quaternion.Inverse(wrist.rotation) * (actor.LeftGrip.position - wrist.position);
            actor.ApplyHandContacts(null, goal.position + goal.rotation * offset, null, goal.rotation);
            cane.SetPositionAndRotation(hands.AnatomicalCylinderCentre(true), Quaternion.FromToRotation(shaft, Vector3.up));
        }

        internal void Idle(float seconds, bool shopping, bool inspecting, bool scripted)
        {
            Support(0f);
            float phase = Mathf.Repeat(seconds, 4.7f);
            float glance = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .78f, phase))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.54f, 1.83f, phase)));
            float down = scripted ? 0f : inspecting ? .28f + .72f * glance : shopping ? .65f * glance : .16f * glance;
            face.SetBlendShapeWeight(quote, down * 100f);
            face.SetBlendShapeWeight(profit, shopping && !scripted ? 27f * (1f - glance) : 0f);
            if (scripted) return;
            face.SetBlendShapeWeight(blink, 100f * Mathf.Clamp01(1f - Mathf.Abs(phase - 1.7f) / .094f));
            Tilt(down);
        }

        internal void Sale(float walk, float appraisal, float smile)
        {
            Support(walk);
            face.SetBlendShapeWeight(quote, appraisal * 100f);
            face.SetBlendShapeWeight(profit, smile * 100f);
            face.SetBlendShapeWeight(blink, 0f);
            Tilt(appraisal);
        }

        private void Tilt(float down)
        {
            Transform root = actor.transform;
            actor.Head.rotation = Quaternion.AngleAxis(-3f - 4f * down, root.forward)
                * Quaternion.AngleAxis(12f * down, root.right) * actor.Head.rotation;
        }
    }
}
