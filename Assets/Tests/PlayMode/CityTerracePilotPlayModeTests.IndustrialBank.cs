using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, Timeout(180000)]
        public IEnumerator LiveCity_IndustrialBankFollowsWorkplacesAndClock()
        {
            bool frames = System.Environment.GetEnvironmentVariable("BAR_PROMENADE_BANK_FRAMES") == "1" &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            Assert.That(GameSessionState.TryStartGameTimeAt(721), Is.True);
            yield return LoadProductionCity();
            var plan = CityIndustrialPlan.For(city.Layout);
            var sites = plan.Sites.Values;
            Assert.That(sites.Count, Is.EqualTo(63));
            Assert.That(sites.GroupBy(s => (s.Purpose,s.Family)).Count(), Is.EqualTo(24));
            Assert.That(sites.GroupBy(s => s.Area).Count(), Is.EqualTo(5));
            Assert.That(sites.Count(s => s.Connection != null), Is.EqualTo(5));
            Assert.That(sites.Where(s => s.Worker != null).Select(s => s.Worker).Distinct().Count(), Is.EqualTo(8));
            var residents = city.Pedestrians.Residents;
            for (int i = 0; i < CityResidentLifeRules.ResidentCount; i++)
            {
                var workplace = residents.WorkEntrance(i);
                Assert.That(plan.Sites[workplace.Lot].Opens, Is.EqualTo(residents.Workday(i).Value.ShiftStart), workplace.WorkplaceId);
            }
            var sender = sites.Single(s => s.Connection?.Carrier == true);
            var link = sender.Connection;
            Assert.That(sites.Single(s => s.Receiving == link).Purpose, Is.EqualTo(CityIndustrialPurpose.DryWarehouse));
            Assert.That(link.Payload(link.Opens), Is.EqualTo(CityIndustrialPlan.Cargo.Packing));
            Assert.That(link.Payload(link.Opens + 1.5), Is.EqualTo(CityIndustrialPlan.Cargo.Travelling));
            Assert.That(link.Journey(link.Opens + 1.5), Is.EqualTo(.5f).Within(.001f));
            Assert.That(link.Payload(link.Opens + 4.5), Is.EqualTo(CityIndustrialPlan.Cargo.Receiving));
            Assert.That(link.Payload(link.Closes-.5), Is.EqualTo(CityIndustrialPlan.Cargo.None));
            Assert.That(link.Journey(link.Opens + 4.5), Is.EqualTo(.5f).Within(.001f));
            Assert.That(link.Journey(link.Closes), Is.Zero);
            Assert.That(city.Night.Atmosphere.RealtimeLightCount, Is.LessThanOrEqualTo(CityNightAtmosphere.MaximumRealtimeLights));

            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            var clock = Object.FindAnyObjectByType<GameTimeRuntime>();
            bool running = clock && clock.enabled;
            if (clock) clock.enabled = false;
            follow.enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            var hidden = city.Player.GameObject.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (frames) foreach (var renderer in hidden) renderer.enabled = false;
            try
            {
                GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                city.Weather.ApplyCurrentWeather(true);
                var pilot = sites.Where(s => s.Worker != null || s.Lot == CityMetalWorkshop.Select(city.Layout)).ToArray();
                Assert.That(pilot.Length, Is.EqualTo(9));
                foreach (var site in pilot)
                {
                    var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(site.Lot);
                    bool glass = site.Purpose == CityIndustrialPurpose.MetalWorkshop;
                    bool repair = site.Purpose == CityIndustrialPurpose.RepairWorkshop;
                    Vector3 point = pose.TransformPoint(glass ? CityMetalWorkshop.WindowLocal : site.Bay + Vector3.up*1.13f);
                    Vector3 axis = pose.Rotation * (glass ? Vector3.left : repair ? Vector3.back : Vector3.forward);
                    Arrive(site,point + axis*4.8f + Vector3.up*.36f,point);
                    for (int n = 0; n < 7; n++) yield return null;
                    var life = Find(site);
                    Assert.That(life.Station && life.Station.gameObject.activeInHierarchy, Is.True, site.Lot.Cell.ToString());
                    Assert.That(life.Staffed, Is.EqualTo(!glass), site.Worker);
                    Assert.That(Vector3.Distance(life.Station.position,pose.TransformPoint(site.Bay)), Is.LessThan(.02f));
                    var front = life.Station.parent.GetChild(0);
                    var mesh = front.GetComponentInChildren<MeshRenderer>();
                    Assert.That(mesh.sharedMaterial.shader.name, Is.EqualTo(CitySurfaceLibrary.ShaderName), mesh.name);
                    Assert.That(mesh.bounds.size.magnitude, Is.InRange(1f,30f), mesh.name);
                    Capture(site.Worker ?? "metal");
                    if (site.Worker != null)
                    {
                        var lamp = life.transform.Find("Apron light/BenchLamp/IndustrialTaskLight_WorkBay");
                        Assert.That(lamp && Vector3.Dot(lamp.forward,(point-lamp.position).normalized) > .9f, Is.True, site.Worker);
                    }
                }
                foreach (var works in sites.Where(s => s.Connection != null && !s.Connection.Carrier))
                {
                    var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(works.Lot);
                    Vector3 point = pose.TransformPoint((works.Connection.From+works.Connection.To)*.5f);
                    Vector3 cross = Vector3.Cross(pose.Rotation*(works.Connection.To-works.Connection.From),Vector3.up).normalized;
                    Arrive(works,point+cross*8+Vector3.down*1.74f,point);
                    for (int i = 0; i < 4; i++) yield return null;
                    var pipe = Find(works).transform.Find("Industrial frontage/District heating/Mains");
                    Assert.That(pipe && pipe.gameObject.activeInHierarchy, Is.True);
                    Assert.That(Vector3.Distance(pipe.TransformPoint(Vector3.forward),pose.TransformPoint(works.Connection.To)),
                        Is.LessThan(.02f));
                    if (works.Lot.Cell.y == 2) Capture("heating");
                }
                foreach (var cooler in Object.FindObjectsByType<CityIndustrialLife>(FindObjectsInactive.Include).Where(s => s.Layout == null))
                {
                    bool dock = cooler.name == "Dock";
                    var point = cooler.transform.TransformPoint(dock ? new Vector3(-5,5.9f,-14.58f) : new Vector3(-4,4.94f,-2.88f));
                    var near = sites.OrderBy(s => Vector3.Distance(s.Lot.SidewalkArrivalPosition,point)).First();
                    Arrive(near,point+cooler.transform.TransformDirection(new Vector3(4,2,9)),point);
                    for (int i = 0; i < 5; i++) yield return null;
                    if (!cooler.isActiveAndEnabled) continue;
                    var fan = cooler.transform.Find("Industrial frontage/Rotor");
                    Assert.That(fan && fan.gameObject.activeInHierarchy, Is.True, cooler.name);
                    Capture(dock ? "dock" : "hall");
                }
                var origin = CityBuildingPrototypePlacement.ResolveExpectedCityPose(sender.Lot);
                Vector3 middle = origin.TransformPoint((link.From+link.To)*.5f);
                Arrive(sender,middle+new Vector3(-7,-1.5f,2),middle);
                for (int n = 0; n < 6; n++) yield return null;
                var conveyor = Find(sender);
                Assert.That(conveyor.Carrier, Is.Not.Null);
                var from = conveyor.Carrier.position;
                GameSessionState.AdvanceGameTime(2f);
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(from,conveyor.Carrier.position), Is.GreaterThan(.1f));
                Capture("line");
                var arrived = conveyor.Carrier.position;
                conveyor.enabled = false;
                Assert.That(conveyor.Carrier.gameObject.activeInHierarchy, Is.False);
                conveyor.enabled = true;
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(conveyor.Carrier.position,arrived), Is.LessThan(.02f));
                GameSessionState.AdvanceGameTime((float)((21*60-GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
                city.Weather.ApplyCurrentWeather(true);
                city.DayNight.ApplyCurrentTime(true);
                var boiler = pilot.Single(s => s.Purpose == CityIndustrialPurpose.BoilerHouse);
                var building = CityBuildingPrototypePlacement.ResolveExpectedCityPose(boiler.Lot);
                Arrive(boiler, building.TransformPoint(new Vector3(7,2.2f,17)), building.TransformPoint(new Vector3(0,2.5f,6)));
                for (int n = 0; n < 12; n++) yield return null;
                Assert.That(Find(boiler).Staffed, Is.False);
                Capture("night-rain");
            }
            finally
            {
                if (frames) foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
                if (clock) clock.enabled = running;
                follow.enabled = true;
                city.Player.Motor.SetInputEnabled(true);
                GameSessionState.TrySetDebugWeather(null);
            }

            void Arrive(CityIndustrialPlan.Site site, Vector3 eye, Vector3 target)
            {
                var arrival = site.Lot.SidewalkArrivalPosition;
                city.PrepareBankArrival(arrival);
                city.Player.Motor.Teleport(arrival);
                Physics.SyncTransforms();
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                camera.fieldOfView = 49f;
            }

            CityIndustrialLife Find(CityIndustrialPlan.Site site) =>
                Object.FindObjectsByType<CityIndustrialLife>().Single(s => s.Layout == site);

            void Capture(string name)
            {
                if (frames) AreaCaptureFixture.CaptureCurrentCamera(camera,"IndustrialBank",name,1024,576);
            }
        }
    }
}
