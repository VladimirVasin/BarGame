using System;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests
{
    public sealed class HandContactFinishTests
    {
        [Test]
        public void DoorAndSwitchChartsFollowTheirAuthoredContacts()
        {
            var root = new GameObject("Hand contact review");
            try
            {
                var host = root.transform;
                host.SetPositionAndRotation(new Vector3(2, 1, -4), Quaternion.Euler(0, 72, 0));
                foreach (DoorView view in Enum.GetValues(typeof(DoorView)))
                {
                    var shot = DoorShot.Get(view);
                    shot.Build(host, out _, out var pivot);
                    var grips = pivot.GetComponentsInChildren<MeshRenderer>();
                    Assert.That(grips, Is.Not.Empty, shot.id);
                    foreach (var grip in grips)
                        Check(grip, host.TransformPoint(shot.grip), "HandMetal");
                }
                var pavilion = CityGlassReturnAssetProvider.CreatePavilion(host);
                var finger = CityGlassReturnAssetProvider.FindPart(pavilion.transform, "ANCHOR_SwitchContact");
                Check(finger.parent.GetComponentInChildren<MeshRenderer>(true), finger.position, "HandSwitch");
                var bus = CityCobblerAssetProvider.Create(host, false, out _);
                var cap = CityCobblerAssetProvider.FindPart(bus, "ANCHOR_LampSwitch");
                Check(cap.parent.GetComponentInChildren<MeshRenderer>(true), cap.position, "HandButton");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Check(Renderer part, Vector3 point, string chart)
        {
            var block = new MaterialPropertyBlock();
            part.GetPropertyBlock(block);
            Assert.That(part.sharedMaterial, Is.SameAs(Resources.Load<Material>("WorldFinishes/RailContact")), part.name);
            Assert.That(block.GetTexture("_ContactFinishMap"), Is.SameAs(Resources.Load<Texture2D>("WorldFinishes/" + chart)), part.name);
            Vector4 p = part.transform.InverseTransformPoint(point);
            p.w = 1;
            foreach (string axis in new[] { "_ContactFinishU", "_ContactFinishV" })
                Assert.That(Vector4.Dot(block.GetVector(axis), p), Is.EqualTo(.5f).Within(.001f), part.name);
        }
    }
}
