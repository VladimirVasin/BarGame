using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(240000)]
        [Explicit("Street weather, five distances, shared loads, deliveries and clocked facade visits in a single City.")]
        public IEnumerator CityStreetDayLife() => StreetSamples(false);

        [UnityTest, Timeout(180000)]
        [Explicit("Quay rain cover and the actual right-hand contact under the board.")]
        public IEnumerator CityStreetLoadContacts() => StreetSamples(true);

        private static IEnumerator StreetSamples(bool loadsOnly)
        {
            const string area = "StreetDayLife";
            float previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = .05f;
            CityGameRoot city = null;
            PlayerCameraFollow follow = null;
            var hidden = new List<Renderer>();
            CityPedestrianPresentation walker = null;
            CityStreetErrands director = null;
            try
            {
                foreach (StreetErrand task in System.Enum.GetValues(typeof(StreetErrand)))
                {
                    Assert.That(CityStreetDay.At(task, 77, 1, 123).Present, Is.False);
                    var slot = CityStreetDay.At(task, 77, 1, 935.25);
                    Assert.That(slot.Open, Is.True, task.ToString());
                    Assert.That(slot.Second, Is.InRange(0f, (float)slot.Period));
                    Assert.That(slot.Second, Is.EqualTo(CityStreetDay.At(task, 77, 1, 935.25).Second));
                }
                GameSessionState.BeginNewGame("City street day");
                Assert.That(GameSessionState.TryStartGameTimeAt(483), Is.True);
                GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
                yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
                float deadline = Time.realtimeSinceStartup + 105f;
                while (!(city = Object.FindAnyObjectByType<CityGameRoot>()) ||
                       !city.IsInitialized || CompositionDriver.IsComposing)
                {
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Street day City did not compose");
                    yield return null;
                }
                Debug.Log("Street proof City ready");
                GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
                city.Weather.ApplyCurrentWeather(true);
                Camera camera = city.Camera;
                follow = camera.GetComponent<PlayerCameraFollow>();
                follow.enabled = false;
                city.Player.Motor.SetInputEnabled(false);
                foreach (Renderer part in city.Player.GameObject.GetComponentsInChildren<Renderer>(true))
                    if (part.enabled) { part.enabled = false; hidden.Add(part); }
                void View(Vector3 eye, Vector3 point, float fov)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(point - eye));
                    camera.fieldOfView = fov;
                }
                void Arrive(Vector3 position)
                {
                    city.PrepareBankArrival(position);
                    city.Player.Motor.Teleport(position);
                    Physics.SyncTransforms();
                }
                void Frame(string name) => CaptureCurrentCamera(camera, area, name, 1024, 576);

                bool inside = false;
                if (!loadsOnly)
                {
                    var workshop = CityMetalWorkshop.Select(city.Layout);
                    Assert.That(workshop, Is.Not.Null);
                    Arrive(workshop.SidewalkArrivalPosition);
                    yield return null;
                    var factory = Object.FindObjectsByType<CityFacadeLife>(FindObjectsInactive.Include)
                        .First(s => s.IsWorkshop);
                    Vector3 focus = factory.Focus;
                    Vector3 window = focus + factory.Outward * 3.8f;
                    View(window, focus, 44f);
                    for (int i = 0; i < 7; i++) yield return null;
                    Frame("01-workshop");
                    inside = factory.IsPresented && factory.ResidentVisible;
                    Debug.Log($"Street proof workshop active={factory.IsPresented} worker={factory.ResidentVisible} lift={factory.LiftMetres}");

                    var lots = Object.FindObjectsByType<CityParkingLife>(FindObjectsInactive.Include);
                    Assert.That(lots.Length, Is.EqualTo(2));
                    foreach (var parking in lots)
                    {
                        var plan = parking.Plan;
                        Arrive(plan.PedestrianArrival);
                        parking.AutoAdvance = false;
                        yield return null;
                        parking.ApplyAt(26);
                        Vector3 aim = plan.ParkedPosition(2) - plan.BayForward * 1.42f + Vector3.up;
                        View(plan.Point(-1.8f, -3f) + Vector3.up * 1.65f, aim, 42f);
                        Assert.That(parking.Vehicle.gameObject.activeSelf && parking.Driver.gameObject.activeSelf, Is.True);
                        Frame("02-delivery-" + plan.District);
                        parking.ApplyAt(32);
                        Frame("03-crate-" + plan.District);
                        parking.ApplyAt(100);
                        Assert.That(parking.Cargo.gameObject.activeSelf, Is.True);
                        parking.ApplyAt(100, true);
                        Assert.That(parking.Cargo.gameObject.activeSelf, Is.False);
                        Assert.That(parking.Vehicle.gameObject.activeSelf, Is.False);
                        parking.AutoAdvance = true;
                    }
                }

                director = Object.FindObjectsByType<CityStreetErrands>()
                    .First(s => s.Sites.Count > 1);
                director.enabled = false;
                foreach (var s in director.Sites)
                    if (s.Visit != null) s.Visit.Root.gameObject.SetActive(false);
                var missed = new List<StreetErrand>();
                float open = -1f, error = 0f;
                foreach (var s in director.Sites)
                {
                    if (s.Kind == StreetErrand.Garage || loadsOnly && s.Kind != StreetErrand.Quay) continue;
                    Vector3? lastArrival = null;
                    foreach (var pose in s.Candidates)
                    {
                        if (s.Fitted) break;
                        if (lastArrival.HasValue && (pose.position - lastArrival.Value).sqrMagnitude < 12f * 12f) continue;
                        lastArrival = pose.position;
                        Vector3 side = pose.rotation * (Vector3.right * 3.5f);
                        View(pose.position + side + Vector3.up * 1.6f, pose.position + Vector3.up, 46f);
                        Arrive(pose.position + side);
                        yield return null;
                        Physics.SyncTransforms();
                        director.Choose(s, pose.position);
                    }
                    if (!s.Fitted) { missed.Add(s.Kind); continue; }
                    var place = s.Place;
                    if (!loadsOnly)
                    {
                        var visit = s.Visit ??= new CityStreetVisit(director.transform, s.Kind);
                        visit.Root.gameObject.SetActive(true);
                        float seconds = s.Kind == StreetErrand.Groceries ? 11.6f : 18f;
                        visit.Sample(place, seconds, seconds);
                        var point = place.position + Vector3.up * (s.Kind == StreetErrand.Groceries ||
                            s.Kind == StreetErrand.Salvage ? .58f : .96f);
                        Debug.Log($"Street proof {s.Kind} at {place.position:F2}");
                        Vector3 relative = s.Kind switch
                        {
                            StreetErrand.Quay => new Vector3(.2f, .92f, -3.3f),
                            StreetErrand.Coins or StreetErrand.Salvage or StreetErrand.Groceries => new Vector3(2f, 1f, .72f),
                            StreetErrand.Cart => new Vector3(-3f, .84f, 1f),
                            _ => new Vector3(3.35f, .84f, 1.72f)
                        };
                        View(point + place.rotation * relative, point, 44f);
                        yield return null;
                        Frame("05-" + s.Kind);
                        visit.Sample(place, 37f, 37f);
                        visit.Sample(place, 56f, 56f);
                        visit.Root.gameObject.SetActive(false);
                    }
                    if (s.Kind != StreetErrand.Quay) continue;
                    // An outdoor mark on the same paving for every load. This
                    // capture also works when no ambient walker is near spawn.
                    walker = CityPedestrianFactory.CreateAmbientPresentation(director.transform,
                        DefaultNpcPopulation.AmbientPedestrianId(0, false));
                    Transform feet = walker.transform;
                    feet.SetPositionAndRotation(place.position - place.rotation * Vector3.forward * 1.25f,
                        place.rotation * Quaternion.Euler(0, 90, 0));
                    feet.gameObject.SetActive(true);
                    walker.ConfigureCycle(1f, .23f);
                    var sampler = walker.gameObject.AddComponent<CityStreetLoadFrame>();
                    sampler.Walker = walker;
                    View(feet.position + Vector3.up * 1.53f + feet.forward * 3.15f + feet.right * 2.32f,
                        feet.position + Vector3.up * 1.17f, 43f);
                    var loads = loadsOnly ? new[] { CityWalkerLoad.Umbrella, CityWalkerLoad.Board }
                        : new[] { CityWalkerLoad.Umbrella, CityWalkerLoad.Cycle, CityWalkerLoad.Cart,
                            CityWalkerLoad.Board, CityWalkerLoad.Market };
                    foreach (var load in loads)
                    {
                        walker.BindStreetLoad(city, null, load, 2u);
                        for (int i = 0; i < 7; i++) yield return null;
                        yield return CaptureSkinnedFrame(camera, area, "04-" + load);
                        if (load == CityWalkerLoad.Umbrella) open = walker.StreetCanopyOpen;
                        error = Mathf.Max(error, sampler.MeasureGrip());
                        Debug.Log($"Street proof {load} open={walker.StreetCanopyOpen} covered={walker.StreetSheltered}");
                    }
                    walker.gameObject.SetActive(false);
                }
                Debug.Log("Street proof active candidates " + string.Join(",", director.Sites.Select(s => s.Kind)) +
                    " no fit " + string.Join(",", missed));
                Debug.Log($"Street proof open={open:F3} grip error={error:F4}m rain={city.Weather.CurrentSample.RainIntensity:F2}");
                Assert.That(open, Is.GreaterThan(.95f), "A clear overhead stretch of quay in heavy rain");
                Assert.That(error, Is.LessThan(.025f), "The rendered hand meets the board and umbrella");
                if (loadsOnly) yield break;
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                city.Weather.ApplyCurrentWeather(true);
                var facadePlan = CityFacadeLifePlan.For(city.Layout);
                Debug.Log($"Street proof balconies={facadePlan.Visits.Count} flights={facadePlan.Flights.Count}");
                foreach (var lot in city.Layout.BuildingLots.Where(l => facadePlan.Visits.ContainsKey(l.Cell)))
                {
                    Arrive(lot.SidewalkArrivalPosition);
                    yield return null;
                    var facade = Object.FindObjectsByType<CityFacadeLife>()
                        .Where(s => s.IsBalcony).OrderBy(s => (s.Focus - lot.Center).sqrMagnitude).FirstOrDefault();
                    if (!facade) continue;
                    double advance = facade.ChoreMinute - GameSessionState.GameTimeOfDayMinutes;
                    if (advance > 0) GameSessionState.AdvanceGameTime((float)(advance / GameTimeState.GameMinutesPerRealSecond));
                    View(facade.Focus + facade.Outward * 8f - Vector3.up * 1.67f, facade.Focus, 42f);
                    for (int i = 0; i < 7; i++) yield return null;
                    Frame("06-balcony");
                    Debug.Log($"Street proof balcony active={facade.IsPresented} worker={facade.ResidentVisible}");
                    break;
                }
                if (RidgeGaragePlan.ForLayout(city.Layout) is { } garage)
                {
                    city.EnsureDistrictAt(garage.LowerArrival);
                    Arrive(garage.LowerArrival);
                    var ridge = Object.FindObjectsByType<CityStreetErrands>(FindObjectsInactive.Include)
                        .First(s => s.Sites.Any(p => p.Kind == StreetErrand.Garage));
                    var spot = ridge.Sites.First(s => s.Kind == StreetErrand.Garage);
                    if (ridge.Choose(spot, garage.LowerArrival))
                    {
                        var visit = spot.Visit ??= new CityStreetVisit(ridge.transform, spot.Kind);
                        visit.Root.gameObject.SetActive(true);
                        visit.Sample(spot.Place, 18f, 18f);
                        Vector3 centre = spot.Place.position + Vector3.up * .74f;
                        View(centre + new Vector3(2f, .93f, 1.71f), centre, 44f);
                        Frame("07-garage");
                    }
                    else missed.Add(StreetErrand.Garage);
                }
                Assert.That(inside, Is.True, "Working shift must be visible behind the glass");
                Assert.That(facadePlan.Visits.Count, Is.Positive);
                Assert.That(missed, Is.Empty);
            }
            finally
            {
                if (walker) Object.Destroy(walker.gameObject);
                if (director) director.enabled = true;
                foreach (var part in hidden) if (part) part.enabled = true;
                if (follow) follow.enabled = true;
                if (city && city.IsInitialized) city.Player.Motor.SetInputEnabled(true);
                GameSessionState.TrySetDebugWeather(null);
                Time.captureDeltaTime = previousDelta;
            }
        }
    }
}
