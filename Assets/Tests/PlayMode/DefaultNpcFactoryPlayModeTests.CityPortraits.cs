using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class DefaultNpcFactoryPlayModeTests
    {
        [UnityTest, Category("MaleNpcAppearance")]
        public IEnumerator CityPortraits()
        {
            host = new GameObject("City portrait inspection");
            var population = DefaultNpcPopulation.GetAssignments();
            var names = new HashSet<string>();
            var distinct = new HashSet<Mesh>();
            var contours = new HashSet<(Mesh, float, float)>();
            var eyes = new List<float>();
            var mouths = new List<float>();
            var landmarks = new Dictionary<string, Vector4>();
            var cases = population.Where(a => a.Portrait != null).ToArray();
            Assert.That(cases.Select(a => a.Portrait.Name).Distinct().Count(), Is.EqualTo(89));
            Assert.That(population.Single(a => a.CharacterId == DefaultNpcPopulation.PedestrianId(0)).Portrait, Is.Null);
            Assert.That(population.Single(a => a.CharacterId == DefaultNpcPopulation.CityLaundryWorker).Portrait, Is.Null);
            Assert.That(population.Any(a => a.Portrait != null && a.ModelId != DefaultNpcCatalog.OrdinaryWorker), Is.False);
            foreach (var a in cases)
            {
                var actor = DefaultNpcFactory.CreateForAssignment(host.transform, a);
                var wardrobe = actor.GetComponent<NpcWardrobe>();
                var appearance = actor.GetComponent<DefaultNpcAppearance>();
                Assert.That(appearance.HasPortrait, Is.True, a.CharacterId);
                CollectionAssert.AreEquivalent(a.ItemIds, wardrobe.EquippedItemIds);
                CityPortCrew.AlignWorkerModelWithPlacement(actor);
                actor.gameObject.SetActive(false);
                actor.gameObject.SetActive(true);
                actor.Apply(VillageResidentAction.Walk, .34f);
                actor.GetComponent<CharacterJointDeformation>().ApplyPose();
                var parts = actor.ModelRoot.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.That(parts.Any(p => p.name == "GEO_Head" || p.name.StartsWith("HAIR_")), Is.False, a.CharacterId);
                if (a.CharacterId != DefaultNpcPopulation.ChurchPreacher)
                {
                    string outer = wardrobe.GetEquippedItem("outerwear");
                    string cut = outer == null || outer == "outerwear.everyday"
                        ? "CLO_Shirt_" + wardrobe.GetEquippedItem("shirt").Split('.')[1]
                        : "CLO_Outer_" + outer.Split('.')[1];
                    var shell = parts.Single(p => p.name == cut + "Body");
                    Assert.That(shell.enabled, Is.True, a.CharacterId);
                    Assert.That(shell.bones.Any(b => b.name == "forearm.R"), Is.True);
                    Assert.That(shell.bones.Any(b => b.name == "forearm.L"), Is.True);
                    Assert.That(parts.Any(p => p.name.StartsWith(cut + "Sleeve.")), Is.False);
                }
                var face = parts.Single(p => p.name == "GEO_FaceSurface");
                Assert.That(face.enabled, Is.True);
                var mesh = face.sharedMesh;
                if (CityRolePortrait.HasCut(a.CharacterId)) Assert.That(distinct.Add(mesh), Is.True, a.CharacterId);
                Assert.That(mesh.name, Is.EqualTo(a.Portrait.Name));
                if (!CityRolePortrait.HasCut(a.CharacterId) && !a.CharacterId.StartsWith(DefaultNpcPopulation.BusDriverIdPrefix))
                {
                    float Weight(string key) => face.GetBlendShapeWeight(CharacterJointDeformation.FindShape(mesh, key));
                    Assert.That(contours.Add((mesh, Weight(DefaultNpcAppearance.AngularShape),
                        Weight(DefaultNpcAppearance.FullShape))), Is.True, a.CharacterId);
                }
                if (names.Add(a.Portrait.Name))
                {
                    foreach (string key in new[] { "Blink", "Open", "Round", "Wide", "Teeth", "Raise", "Frown" })
                        Assert.That(CharacterJointDeformation.FindShape(mesh, "Face." + key), Is.GreaterThanOrEqualTo(0), key);
                    int blink = CharacterJointDeformation.FindShape(mesh, "Face.Blink");
                    appearance.SetEyesClosed(true);
                    Assert.That(face.GetBlendShapeWeight(blink), Is.EqualTo(100f));
                    appearance.SetEyesClosed(false);
                    Assert.That(face.GetBlendShapeWeight(blink), Is.Zero);
                    foreach (var action in new[] { VillageResidentAction.Idle, VillageResidentAction.Walk })
                    {
                        actor.Apply(action, .47f);
                        // Check the skin, not just the pose. A reversed donor still has correct sockets.
                        var mouth = CityPedestrianHandProps.FindSocket(actor.ModelRoot, CityPedestrianHandProps.MouthSocketName);
                        var points = SkinDefaultNpcWorldVertices(face);
                        var uv = mesh.uv;
                        Vector3 lips = Vector3.zero;
                        Vector3 across = Vector3.Cross(actor.Head.up, mouth.up).normalized;
                        float pupilHalfGap = 0f, mouthHalfWidth = 0f, eyeHeight = 0f;
                        float tip = float.MinValue;
                        int irisCount = 0;
                        int count = 0;
                        float low = float.MaxValue, high = float.MinValue;
                        Vector3 up = Vector3.ProjectOnPlane(actor.Head.up, mouth.up).normalized;
                        for (int i = 0; i < points.Length; ++i)
                        {
                            float h = Vector3.Dot(points[i] - actor.Head.position, up);
                            // Measure skin from chin to crown, excluding beard, hair and hat.
                            if (Mathf.Abs(uv[i].x - (.75f + 10.5f / 48f)) < .001f)
                            {
                                low = Mathf.Min(low, h);
                                high = Mathf.Max(high, h);
                                tip = Mathf.Max(tip, Vector3.Dot(points[i] - actor.Head.position, mouth.up));
                            }
                            float lateral = Mathf.Abs(Vector3.Dot(points[i] - actor.Head.position, across));
                            if (Mathf.Abs(uv[i].x - (.75f + 1.5f / 48f)) < .001f)
                            {
                                pupilHalfGap += lateral;
                                eyeHeight += h;
                                irisCount++;
                            }
                            if (Mathf.Abs(uv[i].x - (.75f + 5.5f / 48f)) > .001f) continue;
                            mouthHalfWidth = Mathf.Max(mouthHalfWidth, lateral);
                            lips += points[i];
                            count++;
                        }
                        Assert.That(count, Is.Positive);
                        Assert.That(irisCount, Is.Positive);
                        if (action == VillageResidentAction.Idle)
                        {
                            // Compare landmarks in head space across the entire cast.
                            // Neither the scale of the rig nor a moustache changes these.
                            var features = new Vector4(2f * pupilHalfGap / irisCount, 2f * mouthHalfWidth,
                                eyeHeight / irisCount - low, tip) / (high - low);
                            foreach (var other in landmarks)
                                Assert.That(Vector4.Distance(features, other.Value), Is.GreaterThan(.005f),
                                    a.CharacterId + " resembles " + other.Key);
                            landmarks.Add(a.CharacterId, features);
                            eyes.Add(features.x);
                            mouths.Add(features.y);
                        }
                        Assert.That(Vector3.Dot(lips / count - actor.Head.position, mouth.up), Is.GreaterThan(.04f), a.CharacterId);
                        Assert.That((high - low) / (a.HeightCm * .01f), Is.InRange(.130f,.147f), a.CharacterId);
                    }
                }
                NpcFootstepSources.Unregister(actor.transform);
                actor.gameObject.SetActive(false);
                Object.Destroy(actor.gameObject);
                if (host.transform.childCount >= 6) yield return null;
            }
            Assert.That(distinct.Count, Is.EqualTo(77));
            // Reject identical underlying faces even with different hair, headwear and mesh names.
            Assert.That(eyes.Max() - eyes.Min(), Is.GreaterThan(.065f));
            Assert.That(mouths.Max() - mouths.Min(), Is.GreaterThan(.095f));
            Assert.That(eyes.Select(v => Mathf.RoundToInt(v * 100)).Distinct().Count(), Is.AtLeast(7));
            Assert.That(mouths.Select(v => Mathf.RoundToInt(v * 100)).Distinct().Count(), Is.AtLeast(9));
            yield return null;
        }
    }
}
