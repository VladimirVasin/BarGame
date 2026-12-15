using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, Timeout(180000)]
        public IEnumerator LiveCity_ResidentialBankCourtsAndHouseholds()
        {
            bool frames = System.Environment.GetEnvironmentVariable("BAR_PROMENADE_BANK_FRAMES") == "1" &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            Assert.That(GameSessionState.TryStartGameTimeAt(483), Is.True);
            yield return LoadProductionCity();
            var layout = city.Layout;
            bool Lower(BuildingLot lot) => CityResidentialBank.Applies(layout,lot);
            var lots = layout.BuildingLots.Where(Lower).ToArray();
            var blocks = layout.CourtyardBlocks.Where(c => Lower(c.Primary)).ToArray();
            var links = layout.CourtyardConnections.Where(c => Lower(c.First.Primary) && Lower(c.Second.Primary)).ToArray();
            var north = blocks.Where(c => c.Cell.y == 9 && c.Cell.x >= 7 && c.Cell.x <= 9).ToArray();
            var passage = north.Single(c => c.Cell.x == 8);
            Assert.That(north.Length,Is.EqualTo(3));
            Assert.That(links.Count(c => north.Contains(c.First) && north.Contains(c.Second)),Is.EqualTo(2));
            Assert.That(lots.Select(l => CityResidentialBank.Area(l.Cell)).Distinct().Count(), Is.EqualTo(4));
            Assert.That(lots.Select(l => new ResidentialAddress(l, layout.Seed).Family).Distinct().Count(),Is.EqualTo(3));
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            var clock = Object.FindAnyObjectByType<GameTimeRuntime>();
            bool running = clock && clock.enabled;
            float fov = camera.fieldOfView;
            if (clock) clock.enabled = false;
            follow.enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            var hidden = city.Player.GameObject.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (frames) foreach (var renderer in hidden) renderer.enabled = false;
            CityStreetErrands director = null;
            var issues = new List<string>();
            try
            {
                Weather(WeatherKind.Clear);
                var walkers = CityPedestrianPlanner.CreateWalkableArea(city.PedestrianPlan);
                foreach (var court in blocks)
                {
                    city.PrepareBankArrival(court.CourtCenter);
                    Physics.SyncTransforms();
                    VerifyCourt(court.Cell.ToString(),court.Route,court.Primary.SidewalkArrivalPosition,walkers,
                        court.PassageCenter,court.CourtCenter);
                }
                foreach (var link in links)
                {
                    city.PrepareBankArrival(link.First.CourtCenter);
                    Physics.SyncTransforms();
                    VerifyCourt($"{link.FirstCell} to {link.SecondCell}",link.Path,link.First.CourtCenter,walkers,
                        link.Second.CourtCenter);
                }
                Debug.Log($"Housing survey: {lots.Length} houses, {blocks.Length} courts, {links.Length} links, {issues.Count} faults.");
                var shells = Object.FindObjectsByType<CityBuildingAssetRegistry>(FindObjectsInactive.Include)
                    .Select(b => b.transform.Find(CityResidentialBank.RootName)).Where(t => t).ToArray();
                Assert.That(shells.Length,Is.GreaterThanOrEqualTo(lots.Length));
                foreach (var shell in shells)
                {
                    var mesh = shell.GetChild(0).GetComponent<MeshRenderer>();
                    Assert.That(mesh.bounds.size.y, Is.InRange(6f,26f),shell.position.ToString());
                    var label = shell.Find("House number").GetComponent<TMPro.TextMeshPro>();
                    Assert.That(int.TryParse(label.text,out var n) && n>0,Is.True);
                    Assert.That(Vector3.Dot(-label.transform.forward,shell.forward),Is.GreaterThan(.999f));
                    Assert.That(Vector3.Dot(label.transform.right,-shell.right),Is.GreaterThan(.999f));
                    Assert.That(label.GetPreferredValues(label.text).x,Is.LessThan(label.rectTransform.sizeDelta.x),label.text);
                    var door = shell.GetComponentInParent<CityBuildingAssetRegistry>().LocalEntranceThreshold;
                    Assert.That(label.transform.localPosition.x-door.x-label.rectTransform.sizeDelta.x*.5f,
                        Is.GreaterThan(1.13f),"Canopy pipe clips must not cover the address.");
                }
                foreach (var court in north.OrderBy(c => c.Cell.x))
                {
                    ViewHome(court.Primary);
                    for (int i=0;i<5;i++) yield return null;
                    if (frames && court == passage)
                    {
                        foreach (var shell in shells) shell.gameObject.SetActive(false);
                        Frame("north-without-fittings");
                        foreach (var shell in shells) shell.gameObject.SetActive(true);
                    }
                    Frame("north-" + court.Cell.x);
                }
                AdvanceTo(749);
                foreach (var band in lots.GroupBy(l => CityResidentialBank.Area(l.Cell)))
                {
                    var lot = band.First();
                    ViewHome(lot);
                    for (int i=0;i<4;i++) yield return null;
                    Frame("day-" + band.Key);
                }
                director = Object.FindObjectsByType<CityStreetErrands>()
                    .First(s => s.Sites.Any(t => t.Kind == StreetErrand.Linen));
                director.enabled = false;
                foreach (var s in director.Sites)
                    if (s.Visit != null) s.Visit.Root.gameObject.SetActive(false);
                foreach (var kind in new[] { StreetErrand.Stool, StreetErrand.Linen, StreetErrand.Chair })
                {
                    var site = director.Sites.Single(s => s.Kind == kind);
                    Assert.That(CityStreetDay.At(kind,layout.Seed,0,749).Open,Is.True);
                    foreach (var pose in site.Candidates)
                    {
                        if (site.Fitted) break;
                        Arrive(pose.position + pose.rotation * Vector3.right * 3);
                        director.Choose(site,pose.position);
                    }
                    Assert.That(site.Fitted,Is.True,kind.ToString());
                    var mark = site.Place;
                    var visit = site.Visit ??= new CityStreetVisit(director.transform,kind);
                    visit.Root.gameObject.SetActive(true);
                    Arrive(mark.position + mark.rotation * Vector3.right * 3);
                    var point = mark.position + mark.rotation * new Vector3(0,.84f,.48f);
                    View(point + mark.rotation * new Vector3(2.53f,.52f,kind == StreetErrand.Linen ? -.98f : 1.47f),point);
                    CheckSoles(visit,mark);
                    if (frames && kind != StreetErrand.Chair)
                    {
                        var sampler = visit.Root.gameObject.AddComponent<ResidentialVisitFrame>();
                        sampler.Visit = visit;
                        sampler.Place = mark;
                        foreach (var t in new [] { 4f,10f,18f,24f,34f,50f })
                        {
                            sampler.Seconds = t;
                            yield return AreaCaptureFixture.CaptureSkinnedFrame(camera,"ResidentialBank",kind + "-" + t);
                        }
                        sampler.Seconds = kind == StreetErrand.Stool ? 18 : 34;
                        var step = mark.position + mark.rotation * new Vector3(0,.51f,kind == StreetErrand.Stool ? .12f : .63f);
                        View(step + mark.rotation * new Vector3(1.78f,-.10f,-.22f),step);
                        yield return AreaCaptureFixture.CaptureSkinnedFrame(camera,"ResidentialBank",kind+"-shoes");
                        Object.Destroy(sampler);
                    }
                    visit.Root.gameObject.SetActive(false);
                }
                AdvanceTo(1260);
                Weather(WeatherKind.HeavyRain);
                ViewHome(passage.Primary);
                for (int i=0;i<12;i++) yield return null;
                Frame("north-night-rain");
                Assert.That(CityStreetDay.At(StreetErrand.Linen,layout.Seed,0,1260).Open,Is.False);
                Assert.That(CityStreetDay.At(StreetErrand.Stool,layout.Seed,0,1260).Open,Is.False);
                Assert.That(city.Night.Atmosphere.RealtimeLightCount,Is.LessThanOrEqualTo(CityNightAtmosphere.MaximumRealtimeLights));
                foreach (var issue in issues.Take(20)) Debug.Log("Residential check " + issue);
                Assert.That(issues,Is.Empty,string.Join("\n",issues.Take(10)));
            }
            finally
            {
                if (director) director.enabled = true;
                if (frames) foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
                if (clock) clock.enabled = running;
                follow.enabled = true;
                camera.fieldOfView = fov;
                city.Player.Motor.SetInputEnabled(true);
                GameSessionState.TrySetDebugWeather(null);
            }

            void CheckSoles(CityStreetVisit visit, Pose mark)
            {
                // Probe the equipped soles, including the small woman rig.
                // The actor origin or an ankle alone cannot prove floor contact.
                visit.Sample(mark,0,0);
                foreach (var body in visit.Root.GetComponentsInChildren<VillageResidentPresentation>())
                {
                    var skins = body.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
                    var left = skins.Where(r => r.name.EndsWith("Sole.L",System.StringComparison.Ordinal)).ToArray();
                    var right = skins.Where(r => r.name.EndsWith("Sole.R",System.StringComparison.Ordinal)).ToArray();
                    using var probe = Player3DFootGroundProbe.Create(left,right,body.transform);
                    var feet = new[] { CityPedestrianHandProps.FindSocket(body.ModelRoot,"foot.L"),
                        CityPedestrianHandProps.FindSocket(body.ModelRoot,"foot.R") };
                    float low = float.PositiveInfinity, high = float.NegativeInfinity;
                    string worst = "";
                    Transform Bone(string key) => CityPedestrianHandProps.FindSocket(body.ModelRoot,key);
                    var elbows = new[] { Bone("forearm.L"), Bone("forearm.R") };
                    var wrists = new[] { Bone("hand.L"), Bone("hand.R") };
                    var driver = visit.Root.Find("Driver");
                    var stool = visit.Root.Find("Stool");
                    var basket = visit.Root.Find("Basket");
                    var hands = body.GetComponent<NpcHandPose>();
                    float grip = 0, bit = 0, separation = 1;
                    string near = "";
                    for (float t=0; t<=56; t+=.25f)
                    {
                        visit.Sample(mark,t,t);
                        if (driver && t>=13.5f && t<=25.5f)
                        {
                            grip = Mathf.Max(grip, Vector3.Distance(hands.AnatomicalCylinderCentre(false),
                                driver.position-driver.forward*.06f));
                            bit = Mathf.Max(bit, Vector3.Distance(stool.TransformPoint(.152f,.47f,-.124f),
                                driver.position+driver.forward*.16f));
                        }
                        if (basket && t>=33f)
                        {
                            var linen = new Bounds(new Vector3(0,.29f,0),new Vector3(.344f,.144f,.36f));
                            for (int side=0;side<2;side++)
                            for (int i=0;i<=10;i++)
                            {
                                var point = Vector3.Lerp(elbows[side].position,wrists[side].position,i*.1f);
                                var distance = Mathf.Sqrt(linen.SqrDistance(basket.InverseTransformPoint(point)));
                                if (distance < separation) { separation = distance; near = $"{t}s arm {side} segment {i}"; }
                            }
                        }
                        for (int side=0;side<2;side++)
                        {
                            Assert.That(probe.TryGetSoleHeight((FootSide)side,out float sole),Is.True,body.name);
                            Vector3 heel = feet[side].position;
                            Assert.That(Physics.Raycast(heel+Vector3.up*.36f,Vector3.down,out var hit,.98f,
                                CityPedestrianCollision.NonPedestrianMask,QueryTriggerInteraction.Ignore),Is.True,visit.Kind.ToString());
                            float delta = sole-hit.point.y;
                            if (delta < low) { low = delta; worst = $"{side} at {t}s on {hit.collider.name}"; }
                            if (body.CurrentLocomotionSpeed < .001f) high = Mathf.Max(high,delta);
                        }
                    }
                    var result = $"{visit.Kind} lowest shoe {low:F3}m ({worst}), highest planted shoe {high:F3}m";
                    if (driver)
                    {
                        result += $", grip {grip:F4}m, tip {bit:F4}m";
                        if (grip > .012f || bit > .002f) issues.Add(result);
                    }
                    if (basket)
                    {
                        result += $", forearm axis to folded linen {separation:F4}m at {near}";
                        if (separation < .034f) issues.Add(result);
                    }
                    Debug.Log(result);
                    if (low < -.004f || high > .045f) issues.Add(result);
                }
            }

            void VerifyCourt(string name, CityRoadPath route, Vector3 start, RoadWalkableArea walkers, params Vector3[] goals)
            {
                // The mass planner predates the final ground mesh and bins.
                // Follow connected standing positions over the actual floor,
                // allowing the same short detours as a walker around furniture.
                const float spacing = .28f, radius = .35f;
                var hero = city.Player.GameObject.GetComponent<CharacterController>();
                var visited = new HashSet<Vector2Int>();
                var queue = new Queue<(Vector2Int point,float height)>();
                var origin = new Vector2(start.x,start.z);
                var reached = new bool[goals.Length];
                var directions = new[] { Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down };
                var obstacles = new Collider[32];
                var floors = new RaycastHit[16];
                int needed = goals.Length;
                for (int i=-2;i<=2;i++)
                for (int j=-2;j<=2;j++) TryStep(new Vector2Int(i,j),start.y,true);
                while (needed>0 && queue.Count>0)
                {
                    var (index,y) = queue.Dequeue();
                    foreach (var direction in directions) TryStep(index + direction,y,false);
                }
                for (int i=0;i<goals.Length;i++)
                    if (!reached[i]) issues.Add($"Court {name} cannot reach {goals[i]} from {start} ({visited.Count} probes).");

                void TryStep(Vector2Int key,float y,bool first)
                {
                    if (visited.Contains(key)) return;
                    Vector2 p = origin + (Vector2)key * spacing;
                    if (route.Project(p).DistanceSquared > 9f) return;
                    var from = new Vector3(p.x,y+(first ? 1.5f : .46f),p.y);
                    int count = Physics.RaycastNonAlloc(from,Vector3.down,floors,first ? 3f : .92f,
                        CityPedestrianCollision.NonPedestrianMask,QueryTriggerInteraction.Ignore);
                    if (count == floors.Length) throw new System.InvalidOperationException("Court floor buffer full");
                    float top = float.NegativeInfinity;
                    for (int i=0;i<count;i++)
                    {
                        var hit = floors[i];
                        if (hit.normal.y < .7f || hit.collider.transform.IsChildOf(hero.transform) ||
                            hit.collider.GetComponentInParent<DefaultNpcAppearance>()) continue;
                        top = Mathf.Max(top,hit.point.y);
                    }
                    if (float.IsNegativeInfinity(top) || !first && Mathf.Abs(top-y)>hero.stepOffset+.01f) return;
                    visited.Add(key);
                    Vector3 floor = new(p.x,top,p.y);
                    if (!city.World.WalkableArea.Contains(floor,radius) || !walkers.Contains(floor,radius)) return;
                    count = Physics.OverlapCapsuleNonAlloc(
                        floor+Vector3.up*(hero.stepOffset+radius+PlayerFactory.GroundedRootOffset),
                        floor+Vector3.up*(hero.height-radius+PlayerFactory.GroundedRootOffset),
                        radius,obstacles,CityPedestrianCollision.NonPedestrianMask,QueryTriggerInteraction.Ignore);
                    if (count == obstacles.Length) throw new System.InvalidOperationException("Court obstacle buffer full");
                    for (int i=0;i<count;i++)
                        if (!obstacles[i].transform.IsChildOf(hero.transform) &&
                            !obstacles[i].GetComponentInParent<DefaultNpcAppearance>()) return;
                    queue.Enqueue((key,top));
                    for (int i=0;i<goals.Length;i++)
                    {
                        if (reached[i] || (p-new Vector2(goals[i].x,goals[i].z)).sqrMagnitude > .64f) continue;
                        reached[i]=true;
                        needed--;
                    }
                }
            }

            void AdvanceTo(int minute)
            {
                GameSessionState.AdvanceGameTime((float)((minute-GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
            }
            void Weather(WeatherKind kind)
            {
                GameSessionState.TrySetDebugWeather(kind);
                city.Weather.ApplyCurrentWeather(true);
            }
            void Arrive(Vector3 arrival)
            {
                city.PrepareBankArrival(arrival);
                city.Player.Motor.Teleport(arrival);
                Physics.SyncTransforms();
            }
            void View(Vector3 eye,Vector3 target)
            {
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                camera.fieldOfView = 55f;
            }
            void ViewHome(BuildingLot lot)
            {
                Arrive(lot.SidewalkArrivalPosition);
                var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                var door = pose.TransformPoint(CityBuildingAssetProvider.GetExpectedEntranceThreshold(lot.BuildingVariant));
                View(door + pose.Rotation * new Vector3(2.86f,1.62f,7.1f),door + Vector3.up*2.55f);
            }
            void Frame(string label)
            {
                if (frames) AreaCaptureFixture.CaptureCurrentCamera(camera,"ResidentialBank",label,1024,576);
            }
        }
    }
}
