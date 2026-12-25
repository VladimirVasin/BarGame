using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityWomenPortraitTests
    {
        [TestCase(0, null)]
        [TestCase(1, "Portrait.North")]
        [TestCase(2, "Portrait.Smoker")]
        [TestCase(3, "Portrait.Board")]
        public void Courtyard_PortraitContinuesAcrossTheTemples(int slot, string shape)
        {
            string path = slot == 3 ? CityPedestrianResources.WeighAttendantPrefabResourcePath :
                CityPedestrianResources.BabushkaPrefabResourcePath;
            var actor = Object.Instantiate(Resources.Load<GameObject>(path));
            try
            {
                var registry = actor.GetComponent<CityPedestrianAssetRegistry>();
                registry.ApplyPaletteVariant(slot == 3 ? 2 : slot);
                _ = new CourtyardPortrait(registry, slot == 3 ? -1 : slot);
                var face = CheckSkin(actor, new Color32(181, 150, 132, 255));
                foreach (var part in new[] {face, Skin(actor, "GEO_Head")})
                {
                    foreach (string key in slot == 3 ? new[] {"Portrait.Board"} :
                             new[] {"Portrait.North", "Portrait.Smoker"})
                        Assert.That(Weight(part, key), Is.EqualTo(key == shape ? 100f : 0f));
                }
                if (slot < 3)
                    Assert.That(Weight(Skin(actor, "GEO_Hand.R"), "Portrait.Smoker"),
                        Is.EqualTo(slot == 2 ? 100f : 0f));
            }
            finally { Object.DestroyImmediate(actor); }
        }

        [Test]
        public void Seamer_QuietSmileUsesTheContinuousFace()
        {
            var root = new GameObject("Seamer review");
            try
            {
                var actor = CanneryWomanAssetProvider.Create(root.transform).gameObject;
                var seamer = actor.GetComponent<CanneryWomanPresentation>();
                var face = CheckSkin(actor, new Color32(183, 154, 135, 255));
                seamer.ObserveReply("city.cannery.wait.07.b", 0, .5);
                for (double time = 1.4; time < 3 && !seamer.IsSmiling; time += .05)
                    seamer.ApplyFaceAt(time);
                Assert.That(Weight(face, "Face.Grin"), Is.EqualTo(100f));
                seamer.ResetSocialFace();
                Assert.That(Weight(face, "Face.Grin"), Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static SkinnedMeshRenderer Skin(GameObject actor, string name) =>
            actor.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == name);

        private static float Weight(SkinnedMeshRenderer skin, string name)
        {
            int index = CharacterJointDeformation.FindShape(skin.sharedMesh, name);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), name);
            return skin.GetBlendShapeWeight(index);
        }

        private static SkinnedMeshRenderer CheckSkin(GameObject actor, Color expected)
        {
            var face = Skin(actor, "GEO_FaceSurface");
            var block = new MaterialPropertyBlock();
            face.GetPropertyBlock(block);
            Assert.That(block.GetTexture("_BaseMap").width, Is.EqualTo(12));
            foreach (string part in new[] {"GEO_Head", "GEO_Neck"})
            {
                Skin(actor, part).GetPropertyBlock(block);
                Color tint = block.GetColor("_BaseColor");
                Assert.That(Vector4.Distance(tint, expected), Is.LessThan(.005f), part);
            }
            // A legacy blend-shape import can reverse only the front normals.
            var mesh = new Mesh();
            try
            {
                face.BakeMesh(mesh);
                var normals = mesh.normals;
                float facing = normals.Average(n => Vector3.Dot(actor.transform.forward,
                    face.transform.TransformDirection(n).normalized));
                Assert.That(facing, Is.GreaterThan(.12f));
                // The FBX axis conversion is already baked. Only the actor height scale remains.
                mesh.RecalculateBounds();
                float widthMetres = mesh.bounds.size.x * actor.transform.lossyScale.x;
                Assert.That(widthMetres, Is.InRange(.13f, .20f));
            }
            finally { Object.DestroyImmediate(mesh); }
            return face;
        }
    }
}
