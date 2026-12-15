using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    internal static class RidgeLifeChecks
    {
        internal static void Verify(CityGameRoot city)
        {
            GameObject ridge = city.World.RidgeRoot;
            // Bank geometry is reparented into additive scenes at publication.
            var box = Object.FindAnyObjectByType<RidgeCellarKeeper>(FindObjectsInactive.Include);
            var window = Object.FindAnyObjectByType<CityGlassReturnWorker>(FindObjectsInactive.Include);
            var cobbler = Object.FindAnyObjectByType<CityCobblerWorker>(FindObjectsInactive.Include);
            var loft = ridge.GetComponentInChildren<CityPigeonFlock>(true);
            Assert.That(loft.RoofCount, Is.EqualTo(2));
            Assert.That(loft.BirdCount, Is.EqualTo(6));
            var lodging = Object.FindAnyObjectByType<RidgeMotelCourtLife>(FindObjectsInactive.Include);
            Assert.That(CityPedestrianHandProps.FindSocket(lodging.transform, "Linen from guest room"), Is.Not.Null);
            var street = city.World.Root.GetComponentsInChildren<CityStreetErrands>(true)
                .Single(d => d.Sites.Any(p => p.Kind == StreetErrand.Garage));
            var bay = street.Sites.Single(p => p.Kind == StreetErrand.Garage);
            Assert.That(bay.Hinge, Is.Not.Null);
            Assert.That(bay.Hinge.GetComponentInChildren<BoxCollider>(true), Is.Not.Null);
            Assert.That(bay.Hinge.GetComponentInChildren<MeshRenderer>(true), Is.Not.Null);
            foreach (var kind in new[] { StreetErrand.EastSteps, StreetErrand.WestSteps })
            {
                var site = street.Sites.Single(p => p.Kind == kind);
                Assert.That(site.Candidates, Is.Not.Empty);
                Assert.That(CityStreetDay.At(kind, city.Layout.Seed, 1, 12 * 60).Open, Is.True);
                Assert.That(CityStreetDay.At(kind, city.Layout.Seed, 1, 23 * 60).Present, Is.False);
            }

            double now = GameSessionState.GameTimeOfDayMinutes;
            double rate = GameTimeState.GameMinutesPerRealSecond;
            double clock = (GameSessionState.GameDayIndex * 1440 + now) / rate;
            try
            {
                box.SampleAt(9 * 60 + (box.TravelSeconds + 55) * rate);
                Assert.That(box.Customer.Present && box.IsWorking, Is.True);
                var crate = box.Customer.Load;
                Assert.That(crate.localPosition.y, Is.GreaterThan(.75f));
                box.SampleAt(9 * 60 + (box.TravelSeconds + 60) * rate);
                Assert.That(crate.localPosition.y, Is.EqualTo(.542f).Within(.002f));
                Assert.That(crate.localPosition.x, Is.EqualTo(8.67f).Within(.002f));
                double opens = CityGlassReturnWorker.ShiftStartMinute / rate;
                window.ApplyAt(opens + 40.25);
                Assert.That(window.Customer.Present && window.IsWorking, Is.True);
                Assert.That(window.Customer.Load.localPosition.y, Is.EqualTo(1.02f).Within(.003f));
                Assert.That(window.Customer.Load, Is.Not.SameAs(window.Bottle));
                window.ApplyAt(opens + 45);
                Assert.That(window.Customer.Load.gameObject.activeSelf, Is.False);
                var start = CityCobblerWorker.ShiftStartMinute / rate;
                cobbler.ApplyAt(start + 57);
                Assert.That(cobbler.Customer.Present && cobbler.IsWorking, Is.True);
                Assert.That(cobbler.Customer.Load.localPosition.y, Is.GreaterThan(1.24f));
                cobbler.ApplyAt(start + 100);
                Assert.That(cobbler.Customer.Present, Is.False);
                Assert.That(cobbler.Customer.Load.localPosition.y, Is.EqualTo(1.192f).Within(.002f));
                cobbler.ApplyAt(start + 360);
                Assert.That(cobbler.Customer.Load.gameObject.activeSelf, Is.False);
            }
            finally
            {
                box.SampleAt(now, false);
                window.ApplyAt(clock);
                cobbler.ApplyAt(clock);
            }
        }
    }
}
