using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class PawnshopClerkTests
    {
        [Test]
        public void Clerk_PlantsCaneAndLeavesSaleHandFree()
        {
            var root = new GameObject("Pawnshop counter");
            try
            {
                var actor = DefaultNpcFactory.CreateForCharacter(root.transform, DefaultNpcPopulation.PawnshopClerk);
                actor.transform.SetPositionAndRotation(Vector3.forward * 2f, Quaternion.Euler(0f, 180f, 0f));
                CityPortCrew.AlignWorkerModelWithPlacement(actor);
                actor.ApplyIdleVariation(0f, false, 0f);
                var look = new PawnshopClerkPresentation(actor);
                actor.GetComponent<DefaultNpcBodyShape>().ValidateBindings();
                var hands = actor.GetComponent<NpcHandPose>();
                var cane = actor.transform.Find("ClerkCane").GetComponent<MeshRenderer>();
                var parts = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var face = parts.Single(p => p.name == "GEO_FaceSurface");
                foreach (string key in new[] { "Face.Open", "Face.Blink", "Quote", "Profit" })
                    Assert.That(CharacterJointDeformation.FindShape(face.sharedMesh, key), Is.GreaterThanOrEqualTo(0), key);
                var glass = parts.Single(p => p.name == "MonocleGlass");
                Assert.That(glass.sharedMaterial, Is.Not.Null);
                Assert.That(glass.bones, Does.Contain(actor.Head));
                foreach (string side in new[] { ".L", ".R" })
                {
                    Assert.That(parts.Single(p => p.name == "CLO_GlovePalm" + side).enabled, Is.True);
                    Assert.That(parts.Single(p => p.name == "GEO_HandPalm" + side).enabled, Is.False);
                    Assert.That(parts.Single(p => p.name == "CLO_Shirt_workSleeve" + side).forceRenderingOff, Is.True);
                    Assert.That(parts.Single(p => p.name == "CLO_Shirt_workBody").bones.Any(b => b.name == "forearm" + side), Is.True);
                }

                void Contact(bool planted)
                {
                    Assert.That(hands.LeftGripWeight, Is.EqualTo(1f));
                    Assert.That(Vector3.Distance(cane.transform.position, hands.AnatomicalCylinderCentre(true)), Is.LessThan(.001f));
                    var wrist = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "hand.L");
                    Vector3 thumb = wrist.rotation * hands.GetAnatomicalFrame(true).ThumbDirectionInHand;
                    Assert.That(Vector3.Dot(thumb, Vector3.up), Is.GreaterThan(.99f));
                    if (planted) Assert.That(cane.bounds.min.y, Is.EqualTo(0f).Within(.005f));
                    else Assert.That(cane.bounds.min.y, Is.GreaterThan(.01f));
                    Assert.That(cane.bounds.min.z, Is.GreaterThan(1.30f));
                }

                look.Idle(1f, true, true, false);
                Assert.That(hands.RightGripWeight, Is.Zero);
                Contact(true);
                Transform spine = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "spine");
                foreach (float walk in new[] { .5f, 1f, .5f, 0f })
                {
                    actor.transform.position = Vector3.forward * (2f - .70f * walk);
                    actor.ApplyLocomotion(.75f * Mathf.Sin(walk * Mathf.PI), false, walk * .94f);
                    if (walk == 1f)
                    {
                        spine.rotation = Quaternion.AngleAxis(19f, actor.transform.right) * spine.rotation;
                        hands.SetGrip(false, .72f);
                    }
                    var saleHand = actor.RightGrip.position;
                    look.Sale(walk, 0f, walk);
                    Contact(walk != .5f);
                    Assert.That(Vector3.Distance(actor.RightGrip.position, saleHand), Is.LessThan(.001f));
                    Assert.That(hands.RightGripWeight, Is.EqualTo(walk == 1f ? .72f : 0f));
                    Assert.That(face.GetBlendShapeWeight(CharacterJointDeformation.FindShape(face.sharedMesh, "Profit")),
                        Is.EqualTo(100f * walk));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void HallLots_ArePassiveAndBatchedByFinish()
        {
            var hall = Resources.Load<GameObject>("Pawnshop/PawnshopInterior3D");
            var lots = hall.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("PART_Lots")).ToArray();
            Assert.That(lots, Is.Not.Empty);
            Assert.That(lots.Select(r => r.sharedMaterial), Is.Unique);
            foreach (var lot in lots)
            {
                Assert.That(lot.GetComponent<Collider>(), Is.Null);
                Assert.That(lot.GetComponent<MonoBehaviour>(), Is.Null);
            }
        }
    }
}
