using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class RidgeSellerWinterTests
    {
        [Test]
        public void WinterSeller_KeepsFittingsAndContactsAcrossCounterDoorAndSmoke()
        {
            var root = new GameObject("Ridge seller test");
            try
            {
                var actor = DefaultNpcFactory.CreateForCharacter(root.transform, DefaultNpcPopulation.RidgeKioskSeller);
                CityPortCrew.AlignWorkerModelWithPlacement(actor);
                var winter = new RidgeSellerWinter(actor);
                actor.GetComponent<DefaultNpcBodyShape>().ValidateBindings();
                var wardrobe = actor.GetComponent<NpcWardrobe>();
                Assert.That(wardrobe.GetEquippedItem("headwear"), Is.EqualTo("headwear.warm"));
                Assert.That(wardrobe.GetEquippedItem("apron"), Is.Null);
                Assert.That(wardrobe.GetEquippedItem("gloves"), Is.EqualTo("gloves.work"));
                Assert.That(wardrobe.GetEquippedItem("boots"), Is.EqualTo("boots.warm"));
                var parts = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                SkinnedMeshRenderer Visible(string name)
                {
                    var part = parts.Single(p => p.name == name);
                    Assert.That(part.enabled && !part.forceRenderingOff && part.gameObject.activeInHierarchy, Is.True, name);
                    return part;
                }
                float Shape(SkinnedMeshRenderer part, string name)
                {
                    int index = CharacterJointDeformation.FindShape(part.sharedMesh, name);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0), name);
                    return part.GetBlendShapeWeight(index);
                }
                var face = Visible("GEO_FaceSurface");
                Visible("CLO_ScarfNeck");
                foreach (string side in new[] { ".L", ".R" })
                {
                    Visible("CLO_Hat_warmEarFlap" + side);
                    Visible("CLO_GlovePalm" + side);
                    var boot = Visible("CLO_Boot_warmShaft" + side);
                    Assert.That(boot.bones.Any(b => b.name == "shin" + side), Is.True);
                    Shape(Visible("CLO_Outer_workBody"), "JointVolume.Elbow" + side);
                    Shape(Visible("CLO_Trousers_warmUpper"), "JointVolume.Knee" + side);
                }

                var gaze = new NpcAttentionHeadLayer();
                gaze.Bind(actor.transform, actor.Head, actor.Animator);
                var hands = actor.GetComponent<NpcHandPose>();
                Vector3 rest = actor.transform.TransformPoint(.24f, 1.05f, .31f);
                void Sample(float clock, Transform focus = null, float offer = 0f)
                {
                    gaze.Restore();
                    actor.ApplyIdleVariation(clock, true, 0f);
                    winter.Counter(clock, .1f, focus, null, rest, offer, gaze);
                    gaze.Apply(.1f);
                }
                Sample(5.2f);
                Assert.That(Shape(face, "Face.Round"), Is.GreaterThan(50f));
                Assert.That(Vector3.Distance(actor.RightGrip.position, actor.LeftGrip.position), Is.LessThan(.19f));
                Sample(10f);
                Assert.That(Vector3.Distance(actor.LeftGrip.position, actor.Head.position), Is.LessThan(.32f));
                Sample(19f);
                Assert.That(Shape(face, "Face.Open"), Is.GreaterThan(70f));
                Sample(19.1f, root.transform);
                Assert.That(gaze.Focus.HasValue, Is.False);
                Assert.That(Shape(face, "Notice"), Is.GreaterThan(0f));
                Sample(19.2f, root.transform, 1f);
                Assert.That(gaze.Focus.HasValue, Is.True);
                Assert.That(Shape(face, "Face.Open"), Is.Zero);
                Assert.That(hands.RightGripWeight, Is.GreaterThan(.4f));
                gaze.Restore();
                winter.Reset();
                actor.ApplyDoor(VillageResidentAction.DoorOpen, 1.75f, rest);
                winter.Door(.5f);
                Assert.That(hands.RightGripWeight, Is.GreaterThan(.8f));

                var hero = Player3DResources.LoadPrefab().GetComponent<Player3DAssetRegistry>();
                var smoke = CityBalconySmokerPresentation.CreateAnimationDefinition();
                Assert.That(hero.TryGetAnimation(smoke.LoopClipName, out var motion), Is.True);
                Transform Bone(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
                var socket = Bone(CityPedestrianHandProps.CigaretteRightSocketName);
                if (!socket)
                {
                    socket = new GameObject(CityPedestrianHandProps.CigaretteRightSocketName).transform;
                    socket.SetParent(Bone("hand.R"), false);
                }
                var prop = CityPedestrianHandProps.Attach(socket, CityPedestrianHandPropId.Cigarette,
                    face.sharedMaterial, 0);
                winter.BindCigarette(prop);
                actor.ApplyIdleVariation(2.91f, true, 0f);
                float inhale = (HomeBalconySmokingPlan.InhaleHoldLoopFrame + 1f) / HomeBalconySmokingPlan.LoopFrameCount;
                var pose = new NpcHeroUpperBodyPose.Binding(actor.ModelRoot);
                new NpcHeroUpperBodyPose(root.transform).Apply(pose, motion.Clip, motion.Clip.length * inhale, 1f, false);
                winter.Smoke(2.91f, inhale, 1f, false);
                var indexFinger = Visible("CLO_GloveFinger0.R");
                Assert.That(Shape(indexFinger, "WinterPinch"), Is.EqualTo(100f));
                Assert.That(hands.RightGripWeight, Is.Zero);
                var filter = winter.PinchPoint + hands.CylinderAxis(false) * .0225f;
                Assert.That(Vector3.Distance(filter, Bone(CityPedestrianHandProps.MouthSocketName).position), Is.LessThan(.025f));
                var ember = prop.FindRenderer("ACC_CigaretteEmber").bounds.center;
                Assert.That(Vector3.Dot((ember - filter).normalized, -hands.CylinderAxis(false)), Is.GreaterThan(.99f));
                winter.Reset();
                Assert.That(Shape(indexFinger, "WinterPinch"), Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
