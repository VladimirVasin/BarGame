using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityCanneryWakeTests
    {
        [Test]
        public void Receiver_HairyArmsAndSculptedReplyYieldToSpeech()
        {
            var root = new GameObject("Receiver portrait");
            try
            {
                var actor = CanneryReceiverAssetProvider.Create(root.transform);
                actor.Apply(VillageResidentAction.Idle, 0f);
                var skins = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (string side in new[] { "L", "R" })
                {
                    var arm = skins.Single(renderer => renderer.name == "GEO_Arm." + side);
                    var uv = arm.sharedMesh.uv;
                    var indices = arm.sharedMesh.triangles;
                    int hairs = 0;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        Vector2 swatch = uv[indices[i]];
                        if (swatch != uv[indices[i + 1]] || swatch != uv[indices[i + 2]])
                            Assert.Fail("The receiver's arms must use solid skin and hair swatches.");
                        if (swatch == new Vector2(.005f, .995f)) continue;
                        Assert.That(swatch.y, Is.EqualTo(2f / 256f).Within(.00001f));
                        hairs++;
                    }
                    Assert.That(hairs, Is.GreaterThan(500), side);
                }

                var receiver = actor.GetComponent<CanneryReceiverPresentation>();
                var face = (SkinnedMeshRenderer)receiver.FaceRenderer;
                float Weight(string name) => face.GetBlendShapeWeight(
                    CharacterJointDeformation.FindShape(face.sharedMesh, "Face." + name));
                receiver.ObserveReply(0, "city.cannery.work.06.b", 0d, .8d);
                receiver.ApplyFaceAt(1d);
                Assert.That(Weight("Smirk"), Is.EqualTo(100f));
                receiver.ApplyFaceAt(1.6d);
                Assert.That(Weight("Smirk"), Is.Zero);
                Assert.That(Weight("Grin"), Is.EqualTo(100f));
                Assert.That(receiver.TrySetSpeechFace(this,
                    new SpeechFacePose(SpeechMouthPose.Open, SpeechFaceExpression.Emphasis)), Is.True);
                Assert.That(Weight("Grin"), Is.Zero);
                Assert.That(Weight("Open"), Is.GreaterThan(90f));
            }
            finally { Release(root); }
        }

        [Test]
        public void Crew_OneHiddenGraphPerFrameAndFullVisibilityOnSeek()
        {
            var root = new GameObject("Cannery preparation");
            try
            {
                var actors = new[] { CanneryReceiverAssetProvider.Create(root.transform),
                    CanneryWomanAssetProvider.Create(root.transform) };
                var wake = new CityCanneryWake(actors);
                var witness = actors[1].GetComponent<CanneryWomanPresentation>().FaceRenderer;
                bool initial = witness.forceRenderingOff;
                for (int i = 0; i < actors.Length; i++)
                {
                    wake.Bind(i);
                    actors[i].ReleaseAnimation();
                    actors[i].gameObject.SetActive(false);
                }
                var site = new Vector3(42f, 1f, -24f);
                void Approach(int frame) => wake.Apply(frame, false, false, true, false, site, default);
                Approach(1);
                Approach(1);
                Assert.That(actors[0].gameObject.activeSelf || actors[0].IsInitialized, Is.False);
                Assert.That(actors[1].IsInitialized && wake.Preparing(1), Is.True);
                Assert.That(actors[1].transform.position, Is.EqualTo(site));
                Assert.That(witness.forceRenderingOff, Is.True);
                Approach(2);
                Assert.That(actors[0].IsInitialized && wake.Preparing(0), Is.True);
                wake.CancelPreparation();
                Assert.That(actors[0].gameObject.activeSelf || actors[1].gameObject.activeSelf, Is.False);
                Assert.That(witness.forceRenderingOff, Is.EqualTo(initial));

                // A direct arrival before the approach queue drains.
                Approach(3);
                wake.Apply(3, true, false, false, false, default, default);
                Assert.That(actors[0].gameObject.activeSelf && actors[1].gameObject.activeSelf, Is.True);
                Assert.That(wake.Preparing(0) || wake.Preparing(1), Is.False);
                Assert.That(witness.forceRenderingOff, Is.EqualTo(initial));
            }
            finally { Release(root); }
        }

        [Test]
        public void MovingTruck_SlicedSeatFitRestoresRigAndMatchesImmediateBothWays()
        {
            var root = new GameObject("Cannery driver contact");
            try
            {
                var actor = DefaultNpcFactory.CreateForCharacter(root.transform, DefaultNpcPopulation.DeliveryDriver);
                CityPortCrew.AlignWorkerModelWithPlacement(actor);
                actor.Apply(VillageResidentAction.Idle, 0f);
                var truck = CityCanneryAssetProvider.Create("Truck", root.transform);
                Transform Joint(string name) => CityCanneryAssetProvider.FindPart(actor.ModelRoot.gameObject, name);
                Transform[] Pair(string name) => new[] { Joint(name + ".L"), Joint(name + ".R") };
                string trousers = actor.GetComponent<NpcWardrobe>().GetEquippedItem("trousers") ?? "body";
                string part = trousers == "body" ? "GEO_LegsUpper" :
                    "CLO_Trousers_" + trousers.Substring("trousers.".Length) + "Upper";
                var skin = Joint(part).GetComponent<SkinnedMeshRenderer>();
                Transform pelvis = Joint("pelvis");
                var thighs = Pair("thigh");
                var shins = Pair("shin");
                var feet = Pair("foot");
                var seat = CityCanneryAssetProvider.FindPart(truck, "ANCHOR_TruckDriver");
                var pedals = CityCanneryAssetProvider.FindPart(truck, "ANCHOR_DriverFoot");
                CityCanneryController.DriverSeatSearch Search() =>
                    new(actor.transform, skin, truck.transform, seat, pedals, pelvis, thighs, shins, feet);
                var full = Search();
                var sliced = Search();
                Vector3 position = actor.transform.position;
                Quaternion knee = shins[1].localRotation;
                Assert.That(full.Advance(int.MaxValue), Is.True);
                Assert.That(sliced.Advance(1), Is.False);
                truck.transform.SetPositionAndRotation(new Vector3(26f, .2f, 9f), Quaternion.Euler(0, 65f, 0));
                bool complete = false;
                for (int frame = 0; frame < 60 && !complete; frame++)
                {
                    complete = sliced.Advance(12);
                    Assert.That(actor.transform.position, Is.EqualTo(position));
                    Assert.That(Quaternion.Angle(knee, shins[1].localRotation), Is.LessThan(.05f));
                }
                Assert.That(complete, Is.True);
                Assert.That(sliced.Forward, Is.EqualTo(full.Forward));
                Assert.That(sliced.Reverse, Is.EqualTo(full.Reverse));
            }
            finally { Release(root); }
        }

        private static void Release(GameObject root)
        {
            foreach (var actor in root.GetComponentsInChildren<VillageResidentPresentation>(true))
            {
                NpcFootstepSources.Unregister(actor.transform);
                actor.ReleaseAnimation();
            }
            Object.DestroyImmediate(root);
        }
    }
}
