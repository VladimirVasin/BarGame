using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class DefaultNpcWomanAssetsSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            Type setup = Type.GetType("BarPromenade.Editor.DefaultNpcWomanAssetSetup, BarPromenade.Editor", true);
            setup.GetMethod("BuildOrThrow", Type.EmptyTypes).Invoke(null, null);
#endif
        }
    }

    public sealed partial class DefaultNpcFactoryPlayModeTests
    {
        [UnityTest]
        [PrebuildSetup(typeof(DefaultNpcWomanAssetsSetup))]
        public IEnumerator OrdinaryWomen_KeepVisibleAssignmentsAndRideTheBus()
        {
            var population = DefaultNpcPopulation.GetAssignments();
            var allWomen = population.Where(item => item.ModelId == DefaultNpcCatalog.OrdinaryWoman).ToArray();
            var women = allWomen.Where(item => item.CharacterId.StartsWith(
                DefaultNpcPopulation.PedestrianIdPrefix, StringComparison.Ordinal)).ToArray();
            Assert.That(women, Has.Length.EqualTo(48));
            foreach (int index in Enumerable.Range(0, DefaultNpcPopulation.AmbientAppearancesPerGender))
                Assert.That(allWomen.Any(a => a.CharacterId == DefaultNpcPopulation.AmbientPedestrianId(index, true)));
            Assert.That(allWomen.Select(a => a.WomanFeatures).Distinct().Count(), Is.EqualTo(allWomen.Length));
            Assert.That(allWomen.All(item => item.HeightCm >= 155 && item.HeightCm <= 178));
            Assert.That(allWomen.Select(item => item.VisibleSignature).Distinct().Count(), Is.EqualTo(allWomen.Length));
            Assert.That(women.Select(item => item.FaceId).Distinct().Count(), Is.EqualTo(4));
            var bareHeaded = women.Where(item => !item.ItemIds.Contains("headwear.everyday")).ToArray();
            CollectionAssert.AreEquivalent(new[] { "hair.loose", "hair.ponytail", "hair.braid" },
                bareHeaded.Select(item => item.ItemIds.Single(id => id.StartsWith("hair.", StringComparison.Ordinal))).Distinct());
            Assert.That(bareHeaded.Select(item => item.HairColorId).Distinct().Count(), Is.EqualTo(3));
            Assert.That(women.All(item => item.VisibleSignature.Contains("|hair.")));
            Assert.That(DefaultNpcPopulation.GetAssignment(DefaultNpcPopulation.PedestrianId(0)).ModelId,
                Is.EqualTo(DefaultNpcCatalog.OrdinaryWorker));
            Assert.That(DefaultNpcPopulation.GetAssignment(DefaultNpcPopulation.FairVisitorId(0)).ModelId,
                Is.EqualTo(DefaultNpcCatalog.OrdinaryWorker));

            host = new GameObject("Default woman regression");
            var apertures = new System.Collections.Generic.List<float>();
            var eyeCuts = new System.Collections.Generic.HashSet<string>();
            var landmarks = new System.Collections.Generic.List<Vector4>();
            foreach (var assignment in allWomen)
            {
                var actor = DefaultNpcFactory.CreateForAssignment(host.transform, assignment);
                actor.Apply(VillageResidentAction.Idle, .47f);
                var parts = actor.ModelRoot.GetComponentsInChildren<SkinnedMeshRenderer>();
                var face = parts.Single(p => p.name == "GEO_FaceSurface");
                var mesh = face.sharedMesh;
                float Weight(string key) => face.GetBlendShapeWeight(CharacterJointDeformation.FindShape(mesh, "Identity." + key));
                Assert.That(new Vector4(Weight("Eyes"), Weight("Bridge"), Weight("Lips"), Weight("Brow")),
                    Is.EqualTo(assignment.WomanFeatures), assignment.CharacterId);
                var appearance = actor.GetComponent<DefaultNpcAppearance>();
                foreach (string key in new[] { "Blink", "Open", "Round", "Wide", "Teeth", "Raise", "Frown" })
                    Assert.That(CharacterJointDeformation.FindShape(mesh, "Face." + key), Is.GreaterThanOrEqualTo(0), key);
                int blink = CharacterJointDeformation.FindShape(mesh, "Face.Blink");
                var cuts = DefaultNpcAppearance.EyeCuts.Select(eye =>
                    CharacterJointDeformation.FindShape(mesh, eye.Shape)).ToArray();
                int cut = cuts.Single(index => face.GetBlendShapeWeight(index) > 0f);
                eyeCuts.Add(mesh.GetBlendShapeName(cut));
                appearance.SetEyesClosed(true);
                Assert.That(face.GetBlendShapeWeight(cut), Is.Zero);
                Assert.That(face.GetBlendShapeWeight(blink), Is.EqualTo(100f));
                appearance.SetEyesClosed(false);
                Assert.That(face.GetBlendShapeWeight(blink), Is.Zero);
                Assert.That(face.GetBlendShapeWeight(cut), Is.EqualTo(100f));

                // Compare actual geometry independently of clothes, hair, pigmentation and height.
                var mouth = CityPedestrianHandProps.FindSocket(actor.ModelRoot, CityPedestrianHandProps.MouthSocketName);
                Vector3 up = Vector3.ProjectOnPlane(actor.Head.up, mouth.up).normalized;
                Vector3 across = Vector3.Cross(up, mouth.up);
                var points = SkinDefaultNpcWorldVertices(face);
                var crown = SkinDefaultNpcWorldVertices(parts.Single(p => p.name == "GEO_Scalp"));
                float Height(Vector3 p) => Vector3.Dot(p - actor.Head.position, up);
                float size = crown.Max(Height) - points.Min(Height);
                Assert.That(size / (assignment.HeightCm * .01f), Is.InRange(.130f, .147f), assignment.CharacterId);
                var uv = mesh.uv;
                var slots = points.Select((point, i) => (point, slot: Mathf.FloorToInt(uv[i].x * 12f)))
                    .ToLookup(v => v.slot, v => v.point);
                // Project the visible iris onto the local vertical independently of eye spacing.
                var iris = slots[1].Where(p => Vector3.Dot(p - actor.Head.position, across) > 0f);
                apertures.Add((iris.Max(Height) - iris.Min(Height)) / size);
                float Width(Vector3 p) => Mathf.Abs(Vector3.Dot(p - actor.Head.position, across));
                var features = new Vector4(2f * slots[1].Average(Width), 2f * slots[5].Max(Width),
                    slots[4].Max(Height) - slots[1].Average(Height),
                    slots[10].Max(p => Vector3.Dot(p - actor.Head.position, mouth.up))) / size;
                Assert.That(landmarks.Any(v => Vector4.Distance(v, features) < .001f), Is.False, assignment.CharacterId);
                landmarks.Add(features);
                NpcFootstepSources.Unregister(actor.transform);
                actor.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(actor.gameObject);
                if (host.transform.childCount >= 6) yield return null;
            }
            Assert.That(eyeCuts.Count, Is.EqualTo(DefaultNpcAppearance.EyeCuts.Length));
            Assert.That(apertures.Max() - apertures.Min(), Is.GreaterThan(.018f));
            Assert.That(landmarks.Max(v => v.x) - landmarks.Min(v => v.x), Is.GreaterThan(.065f));
            Assert.That(landmarks.Max(v => v.y) - landmarks.Min(v => v.y), Is.GreaterThan(.075f));
            foreach (var assignment in new[] { bareHeaded.First(), women.Except(bareHeaded).First() })
            {
                var resident = DefaultNpcFactory.CreateForCharacter(host.transform, assignment.CharacterId);
                var wardrobe = resident.GetComponent<NpcWardrobe>();
                var appearance = resident.GetComponent<DefaultNpcAppearance>();
                var body = resident.GetComponent<DefaultNpcBodyShape>();
                Assert.That(resident.GetComponent<CanneryWomanPresentation>(), Is.Null);
                Assert.That(appearance.CurrentAtlas, Is.Not.SameAs(wardrobe.Atlas));
                resident.gameObject.SetActive(false);
                yield return null;
                resident.gameObject.SetActive(true);
                var recreated = DefaultNpcFactory.CreateForCharacter(host.transform, assignment.CharacterId);
                CollectionAssert.AreEqual(wardrobe.EquippedItemIds, recreated.GetComponent<NpcWardrobe>().EquippedItemIds);
                CollectionAssert.AreEqual(assignment.ItemIds, wardrobe.EquippedItemIds);
                Assert.That(appearance.AppearanceKey, Is.EqualTo(assignment.CharacterId));
                Assert.That(appearance.CurrentFaceId, Is.EqualTo(assignment.FaceId));
                Assert.That(appearance.CurrentHairColorId, Is.EqualTo(assignment.HairColorId));
                Assert.That(body.HeightCm, Is.EqualTo(assignment.HeightCm));
                Assert.That(body.Build, Is.EqualTo(assignment.Build));
                var visibleHair = wardrobe.Items.Where(item => item.Slot == NpcWardrobe.HairStyleSlot)
                    .Where(item => item.Parts.Any(part => part.Renderer.enabled)).ToArray();
                Assert.That(visibleHair, Has.Length.EqualTo(1));
                Assert.That(visibleHair[0].Parts.All(part => part.Renderer.enabled));
                var speaker = new NpcSpeaker(resident, resident.Head, assignment.CharacterId, NpcEarshotProfile.Conversation,
                    NpcVoiceCatalog.ResolveGender(assignment.ModelId));
                Assert.That(speaker.Gender, Is.EqualTo(RussianVocalizerGender.Female));
            }

            // The tallest and shortest assigned silhouettes board at the front,
            // use the sprung seat, then walk through the rear doorway again.
            foreach (var assignment in new[] { women.OrderBy(item => item.HeightCm).First(), women.OrderByDescending(item => item.HeightCm).First() })
            {
                int index = int.Parse(assignment.CharacterId.Substring(DefaultNpcPopulation.PedestrianIdPrefix.Length),
                    System.Globalization.CultureInfo.InvariantCulture);
                CityBusNpcPassengerPlayModeTests.CheckPassengerFeet(index, true);
            }
        }
    }
}
