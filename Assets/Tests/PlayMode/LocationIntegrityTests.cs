using BarPromenade.Tests.Infrastructure;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class LocationIntegrityTests
    {
        [Test]
        public void DistinguishesIndependentFeetTriggersAndShiftedSolids()
        {
            var ground = new GameObject("Integrity reference floor");
            var trigger = new GameObject("Integrity trigger");
            try
            {
                var floor = ground.AddComponent<BoxCollider>();
                floor.center = Vector3.down * .5f;
                var volume = trigger.AddComponent<BoxCollider>();
                volume.isTrigger = true;
                volume.center = Vector3.down * .47f;
                Physics.SyncTransforms();

                var audit = new LocationIntegrity();
                bool Owner(Collider c) => c == floor || c == volume;
                audit.Support("planted", Vector3.left * .2f, Vector3.up, Owner);
                audit.Box("matching", floor.bounds, floor.bounds);
                Assert.That(audit.Issues, Is.Empty);
                audit.Support("lifted", new Vector3(.2f, .03f, 0f), Vector3.up, Owner);
                audit.Support("buried", Vector3.down * .011f, Vector3.up, Owner);
                audit.Support("gap", Vector3.forward, Vector3.up, Owner);
                audit.Offset("joint", Vector3.zero, .004f, LocationIntegrity.Joint);
                audit.Offset("floor", Vector3.zero, -.011f, LocationIntegrity.Floor);
                var shifted = floor.bounds;
                shifted.center += Vector3.right * .06f;
                audit.Box("shift", floor.bounds, shifted);
                Assert.That(audit.Issues.Count, Is.EqualTo(7), string.Join("\n", audit.Issues));
                Assert.That(audit.Issues[0], Does.StartWith("lifted"));
                Assert.That(audit.Issues[2], Does.Contain("missing support"));
            }
            finally
            {
                Object.DestroyImmediate(trigger);
                Object.DestroyImmediate(ground);
            }
        }
    }
}
