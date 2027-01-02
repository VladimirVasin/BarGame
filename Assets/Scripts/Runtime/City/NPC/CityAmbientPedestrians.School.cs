using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityAmbientPedestrians
    {
        private const int Pupils = DefaultNpcPopulation.AmbientChildCount;
        private CityWalkingPath[] schoolPaths;
        private CitySchoolWorld school;
        private readonly CityPedestrianPresentation[] attendance = new CityPedestrianPresentation[Pupils+2];
        private readonly CityChildStreetEncounter[] flights = new CityChildStreetEncounter[Pupils];
        private bool severe;
        internal int SchoolAttendance { get; private set; }
        internal int SchoolHomes => schoolPaths?.Length ?? 0;

        private void PrepareSchool()
        {
            if (CitySchoolPlan.ForLayout(city.Layout) is not { } site) return;
            var entrances = CityBuildingEntrancePlan.ForLayout(city.Layout);
            Vector3 Ground(Vector3 point)
            {
                var xz = new Vector2(point.x,point.z);
                if (!entrances.TrySampleTop(xz,out point.y) &&
                    !CityStreetSurfacePlanner.TrySamplePublicSidewalkTop(city.Layout,xz,out point.y))
                    point.y = site.Origin.y;
                return point;
            }
            var streets = CityHomeFootpaths.Create(city.Layout, Ground(site.Street), Pupils+2, Ground, plan);
            schoolPaths = new CityWalkingPath[streets.Length];
            for (int i=0; i<streets.Length; i++)
            {
                var points = new List<Vector3> {site.World(0,-1.34f,.34f),site.World(0,1.44f,.34f),
                    site.World(0,1.75f,.18f),site.World(0,2),site.World(0,8.2f)};
                points.AddRange(streets[i].Points);
                schoolPaths[i] = new CityWalkingPath(points);
            }
        }

        private bool PlayTime(int pupil)
        {
            if (schoolPaths == null || schoolPaths.Length == 0) return GameTimeDayNightRules.IsDaylight(GameSessionState.GameTimeOfDayMinutes);
            return !severe && CitySchoolSchedule.CanPlay(GameSessionState.GameDayNumber,
                GameSessionState.GameTimeOfDayMinutes,pupil);
        }

        private int Playmate(Vector3 position, bool basketball)
        {
            // Friends favour the same area. Fall back to another available pupil when one is occupied.
            int start = basketball ? 0 : position.z < -53 ? 4 : 2;
            for (int i=0; i<Pupils; i++)
            {
                int id = (start+i)%Pupils;
                if (PlayTime(id) && !looks[AdultLookCount+id].Leased) return id;
            }
            return -1;
        }

        private void SchoolDay(float delta)
        {
            if (schoolPaths == null) return;
            severe = city.Weather && city.Weather.CurrentSample.Kind is WeatherKind.HeavyRain or WeatherKind.Thunderstorm;
            if (!school)
            {
                Transform host = city.World.Root.transform.Find("School No. 3");
                if (!host || !host.TryGetComponent(out school)) return;
            }
            bool passing = false, created = false;
            SchoolAttendance = 0;
            float now = (float)GameSessionState.GameTimeOfDayMinutes;
            bool teaching = CitySchoolSchedule.TeachingDay(GameSessionState.GameDayNumber);
            var site = school.Plan;
            for (int id=0; id<attendance.Length; id++)
            {
                bool child = id < Pupils;
                var body = attendance[id];
                if (schoolPaths.Length == 0 || !teaching ||
                    !SampleSchool(id,now,site,out var feet,out var facing))
                {
                    Retire(id);
                    continue;
                }
                float distance = (feet-hero.position).sqrMagnitude;
                if (distance > 65*65 && (!body || city.Visibility.CanChangeAmbientBodyAt(body.transform.position)))
                {
                    Retire(id);
                    continue;
                }
                int look = AdultLookCount+id;
                bool entering = !body || !body.gameObject.activeSelf;
                if (entering)
                {
                    if (created) continue;
                    if (child)
                    {
                        if (looks[look].Leased) continue;
                        created = !looks[look].Body;
                        if (AcquireLook(look,1)<0) continue;
                        looks[look].Leased = true;
                        body = looks[look].Body;
                    }
                    else if (!body)
                    {
                        body = CityPedestrianFactory.CreateAmbientPresentation(transform,
                            id == Pupils ? DefaultNpcPopulation.SchoolCaretaker : DefaultNpcPopulation.SchoolTeacher,soleBuffer);
                        created = true;
                    }
                    attendance[id] = body;
                    body.gameObject.SetActive(true);
                    body.ConfigureCycle(1f,id*.113f);
                    body.transform.SetPositionAndRotation(feet,Quaternion.LookRotation(facing));
                }
                Vector3 previous = body.transform.position;
                if (child)
                {
                    SchoolAttendance++;
                    var reaction = CityPedestrianPersonalSpaceRules.ReactionFor(GameSessionState.IntoxicationLevel);
                    bool strong = reaction == CityPedestrianPersonalSpaceReaction.Shove;
                    ref var flight = ref flights[id];
                    float radius = flight.NoticeRadius(strong);
                    Vector3 local = school.transform.InverseTransformPoint(previous);
                    bool near = reaction != CityPedestrianPersonalSpaceReaction.None &&
                        (previous-hero.position).sqrMagnitude < radius*radius && local.z is > .35f and < 7.65f &&
                        local.x is > -4.6f and < 3.3f;
                    flight.Notice(strong,near);
                    if (flight.Fleeing)
                    {
                        float side = Vector3.Dot(previous-hero.position,school.transform.right) > 0 ? 1 : -1;
                        feet = site.World(side*3.1f,Mathf.Clamp(local.z,1f,4.6f));
                    }
                    body.SetChildRunning(near);
                }
                Vector3 move = feet-previous;
                if (move.sqrMagnitude < 36f)
                    feet = Vector3.MoveTowards(previous,feet,delta*(child && flights[id].Fleeing ? flights[id].Pace : 1.85f));
                move = feet-previous;
                bool walking = move.sqrMagnitude > .000001f;
                if (walking) facing = Vector3.ProjectOnPlane(move,Vector3.up);
                if (facing.sqrMagnitude > .00001f)
                    body.transform.rotation = Quaternion.RotateTowards(body.transform.rotation,Quaternion.LookRotation(facing),delta*420);
                body.transform.position = feet;
                body.SetStreetDetail(distance,false);
                body.AdvanceTravelled(delta,walking,move);
                passing |= (feet-site.Origin).sqrMagnitude < 1.6f*1.6f;
            }
            RecessGames(now);
            school.Refresh(passing,delta);
        }

        private readonly bool[] posing = new bool[Pupils];
        private Transform schoolBall;
        private const float ExitLine = 2.17f;

        private void RecessGames(float minute)
        {
            float second = minute%120 * GameTimeState.RealSecondsPerGameMinute;
            bool recess = CitySchoolSchedule.Recess((int)minute) && !severe;
            bool pair = recess && second is >= 12 and < 109 && Ready(0) && Ready(1);
            for (int id=0;id<4;id++)
            {
                bool sitting = id>=2 && recess && second is >= 19 and < 101 && Ready(id);
                if (!(id<2 && pair) && !sitting)
                {
                    if (posing[id] && attendance[id]) attendance[id].ClearAuthoredAction();
                    posing[id] = false;
                    continue;
                }
                posing[id] = true;
                if (!sitting) continue;
                var action = second < 21 ? CityFairChildAction.SitEnter :
                    second > 99 ? CityFairChildAction.SitExit : CityFairChildAction.SitLoop;
                float local = second - (second<21 ? 19 : second>99 ? 99 : 21);
                Pose(attendance[id],action,local);
            }
            if (!pair)
            {
                if (schoolBall && schoolBall.gameObject.activeSelf) schoolBall.gameObject.SetActive(false);
                return;
            }
            if (!schoolBall)
            {
                var asset = Resources.Load<GameObject>("City/Playground/RidgeBasketball");
                var source = CityGlassReturnAssetProvider.FindPart(asset.transform,"Ball");
                schoolBall = Instantiate(source,school.transform,false);
                schoolBall.localScale = source.lossyScale;
                foreach (var part in schoolBall.GetComponentsInChildren<MeshRenderer>()) RidgeBasketballCourt.Finish(part);
            }
            if (!schoolBall.gameObject.activeSelf) schoolBall.gameObject.SetActive(true);
            int thrower = (int)(second/3)%2;
            var a = attendance[thrower];
            var b = attendance[1-thrower];
            float t = second%3;
            const float release = .75f, flight = .74f;
            var actionA = t<1.34f ? CityFairChildAction.BallThrow : CityFairChildAction.Idle;
            Pose(a,actionA,t);
            Pose(b,CityFairChildAction.BallCarry,0);
            Vector3 first = Grip(a,CityFairChildAction.BallThrow,Mathf.Min(t,release));
            Vector3 last = Grip(b,CityFairChildAction.BallCarry,0);
            float progress = Mathf.Clamp01((t-release)/flight);
            schoolBall.position = Vector3.Lerp(first,last,progress)+Vector3.up*(4.905f*flight*flight*progress*(1-progress));

            bool Ready(int i) => attendance[i] && !flights[i].Fleeing &&
                (attendance[i].transform.position-Station(school.Plan,i)).sqrMagnitude < .008f;
        }

        private static Vector3 Grip(CityPedestrianPresentation child,CityFairChildAction action,float time)
        {
            var pose = CityFairChildActions.Sample(action,time);
            return child.transform.TransformPoint((pose.LeftGrip+pose.RightGrip)*.5f);
        }

        private static void Pose(CityPedestrianPresentation body, CityFairChildAction action, float time)
        {
            float phase = time/CityFairChildActions.Duration(action);
            CityPlaygroundVisit.SamplePose(body,action, CityFairChildActions.IsLoop(action)
                ? Mathf.Repeat(phase,1) : Mathf.Clamp01(phase),body.transform.position,body.transform.rotation,false);
        }

        private static Vector3 Station(CitySchoolPlan site,int id) => id switch
        {
            0 => site.World(-3.46f,3.31f), 1 => site.World(2.63f,3.31f),
            2 => site.World(-6.53f,1.64f), 3 => site.World(-6.53f,3.86f),
            _ => site.World(3.08f,.67f)
        };

        private void Retire(int id)
        {
            var body = attendance[id];
            if (!body || !body.gameObject.activeSelf) return;
            if (id < Pupils && posing[id]) { body.ClearAuthoredAction(); posing[id] = false; }
            body.gameObject.SetActive(false);
            if (id < Pupils)
            {
                body.SetChildRunning(false);
                flights[id] = default;
                looks[AdultLookCount+id].Leased = false;
                attendance[id] = null;
            }
        }

        // Absolute calendar positions survive pause, hidden streets, scene returns and time skips.
        private bool SampleSchool(int id,float minute,CitySchoolPlan site,out Vector3 feet,out Vector3 facing)
        {
            var path = schoolPaths[id%schoolPaths.Length];
            float speed = (1.15f+.05f*(id%3))*GameTimeState.RealSecondsPerGameMinute;
            bool staff = id>=Pupils;
            float start = staff ? id==Pupils ? 420 : 438 : CitySchoolSchedule.LeaveHome(id);
            float end = staff ? id==Pupils ? 1010 : 904 : CitySchoolSchedule.LeaveClass(id);
            float travel = path.Length/speed;
            feet = default;
            facing = site.Rotation * Vector3.forward;
            if (minute<start) return false;
            if (minute<start+travel)
            {
                feet = path.Sample(path.Length-(minute-start)*speed,out facing);
                facing = -facing;
                return true;
            }
            if (minute>=end)
            {
                if (minute<end+travel)
                {
                    feet = path.Sample((minute-end)*speed,out facing);
                    return true;
                }
                if (staff || severe) return false;
                float returning = (minute-CitySchoolSchedule.ReturnHome(id))*speed;
                if (returning<0 || returning>=path.Length-9.54f) return false;
                feet = path.Sample(9.54f+returning,out facing);
                return true;
            }
            if (id==Pupils)
            {
                float metres = Mathf.Min(minute-start-travel,end-minute)*speed;
                feet = metres < 3.55f ? path.Sample(metres,out facing)
                    : Vector3.MoveTowards(site.World(0,ExitLine),site.World(-2.32f,1.75f),metres-3.55f);
                return true;
            }
            if (!CitySchoolSchedule.Recess((int)minute) || severe) return false;
            float elapsed = (minute%120)*GameTimeState.RealSecondsPerGameMinute;
            float stagger = (staff ? 0 : id+1)*1.65f;
            float remaining = 120-elapsed-stagger;
            elapsed -= stagger;
            if (elapsed<=0 || remaining<=0) return false;
            float clock = Mathf.Max(0,elapsed-8);
            Vector3 target = Station(site,id);
            if (id is 4 or 5)
            {
                float angle = clock*.76f+id*2.7f;
                target = site.World(.16f+Mathf.Cos(angle)*1.78f,4.73f+Mathf.Sin(angle)*.61f);
            }
            float distance = Mathf.Min(elapsed,remaining)*1.32f;
            if (distance<3.56f)
            {
                feet = path.Sample(distance,out facing);
                if (remaining<elapsed) facing = -facing;
                return true;
            }
            Vector3 junction = site.World(0,ExitLine);
            if (id is 2 or 3)
            {
                feet = Vector3.MoveTowards(junction,site.World(-5,2.65f),distance-3.56f);
                feet = Vector3.MoveTowards(feet,target,Mathf.Max(0,distance-8.59f));
            }
            else feet = Vector3.MoveTowards(junction,target,distance-3.56f);
            facing = site.Rotation * (id switch
            {
                0 => Vector3.right, 1 => Vector3.left, 2 => Vector3.forward,
                3 => Vector3.back, _ => new Vector3(-.73f,0,.66f)
            });
            return true;
        }
    }
}
