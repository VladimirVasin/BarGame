using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        private static IEnumerator VerifyRidgePart(IEnumerator check, System.Collections.Generic.List<string> failures)
        {
            using var release = check as System.IDisposable;
            while (true)
            {
                bool more;
                try { more = check.MoveNext(); }
                catch (System.Exception error)
                {
                    Debug.Log("Ridge verification failure " + error);
                    failures.Add(error.ToString());
                    yield break;
                }
                if (!more) yield break;
                if (check.Current is IEnumerator child)
                {
                    int previous = failures.Count;
                    yield return VerifyRidgePart(child, failures);
                    if (previous != failures.Count) yield break;
                }
                else yield return check.Current;
            }
        }

        private IEnumerator WalkRidgePassages(CityHillsideAccessPlan access, CityMapCityTeleportGround ground,
            CityTerraceDistrictPlan district)
        {
            Assert.That(access.Passages.Count, Is.EqualTo(3));
            foreach (Rect wall in access.PassageWalls)
                Assert.That(ground.TryResolveStandingPosition(wall.center, out _), Is.False, "Arrival inside a flat");
            foreach (var stair in access.Passages)
            {
                var marker = city.Map.ActiveMapPoints.Single(p => p.StableId == "city:poi:" + stair.Id);
                Assert.That(ground.TryClampArrival(marker.WorldPosition, out var safe), Is.True, stair.Id);
                Assert.That(Vector3.Distance(safe, marker.WorldPosition), Is.LessThan(.06f), stair.Id);
                var links = city.PedestrianPlan.Links.Where(l => l.Kind == CityPedestrianLinkKind.Stair &&
                    l.Id.StartsWith("hill:" + stair.Bank + ":" + stair.Id, System.StringComparison.Ordinal)).ToList();
                Assert.That(links.Count, Is.GreaterThanOrEqualTo(stair.Flights.Count), stair.Id);
                var route = stair.RouteWorld;
                yield return Stand(route[0], route[1]);
                yield return CapturePlayerView(stair.Id + "-day", route[route.Count / 2] + Vector3.up * 1.65f);
                yield return WalkCityRoute(route, false, stair.Id + " up", district);
                yield return WalkCityRoute(route, true, stair.Id + " down", district);
            }

            var house = access.Passages.Single(p => p.Id == RidgePassagePlan.House);
            var gallery = access.Passages.Single(p => p.Id == RidgePassagePlan.Gallery);
            Assert.That(RidgeCoveredWalk.Contains(house.Floors[1].Center, true), Is.True);
            Assert.That(RidgeCoveredWalk.Contains(gallery.Floors[2].Center), Is.True);
            var view = house.Floors[1].Center + Vector3.up * 1.46f;
            yield return Stand(house.Floors[0].Center, view);
            yield return CaptureSurfaceWeather("west-entry-dry", view, 0f);
            yield return CaptureSurfaceWeather("west-entry-rain", view, 1f);
            var landing = gallery.Floors[2].Center;
            var target = landing + new Vector3(0f, -2f, 14f);
            yield return Stand(landing, target);
            foreach (float intensity in new[] { 0f, 1f })
            {
                int interval = OnDemandRendering.renderFrameInterval;
                try
                {
                    OnDemandRendering.renderFrameInterval = 1;
                    yield return CaptureSurfaceWeather("east-overlook-" + (intensity > 0 ? "rain" : "dry"),
                        target, intensity, measure: true);
                }
                finally { OnDemandRendering.renderFrameInterval = interval; }
            }
        }

        private IEnumerator PassageAtHour(CityHillsideAccessPlan access, int hour)
        {
            GameSessionState.AdvanceGameTime((float)((hour * 60 - GameSessionState.GameTimeOfDayMinutes + 1440) % 1440 /
                GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime(true);
            var house = access.Passages.Single(p => p.Id == RidgePassagePlan.House);
            var porch = house.RouteWorld[0];
            var view = porch + Vector3.up * 4.2f + Vector3.back * 2f;
            var road = CityHillsideStreetPlan.ForLayout(city.Layout).Routes.Single(r => r.Bank == house.Bank);
            var eye = new Vector2(porch.x + 2, porch.z + 9);
            Assert.That(road.TrySampleTop(eye, out float top, out _), Is.True);
            yield return Stand(new Vector3(eye.x, top, eye.y), view);
            yield return CapturePlayerView("ridge-house-" + hour, view);
        }
    }
}
