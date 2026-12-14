using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// One vehicle per lower lot. The negative and positive lips are handoff points with
    /// offscreen traffic. Their full swept volumes stay inside the surveyed parking apron.
    /// A crate delivered in one visit is picked up on the next, including across scene loads.
    /// </summary>
    [DefaultExecutionOrder(275)]
    internal sealed partial class CityParkingLife : MonoBehaviour
    {
        internal const int Bay = 2;
        internal const float VisitPeriod = 120f;
        internal const float DriveIn = 10f;
        internal const float TurnBack = 43f;
        internal const float DriveOut = 2f * TurnBack - DriveIn;
        internal const float ClearLot = 88f;
        private const float ReverseStop = DriveOut + 6.9f;
        private const float MouthInset = 2.34f; // rear bumper 2.09 m + clearance
        private const float Absent = 110f;
        private readonly CityRoadObstacleProbe probe = new();
        private CityGameRoot city;
        private LastRouteCarDrivePath entry, exit;
        private float start, end;
        private bool van, haveTime, blocked;
        private double previous;
        private int lastTrip;
        private Bounds hull;
        private Vector3 bayPosition;
        private Quaternion level, tilted;
        private int presentationFrame;

        internal DistrictParkingPlan Plan { get; private set; }
        internal Transform Vehicle { get; private set; }
        internal Transform Driver => actor.transform;
        internal bool HasCargo { get; private set; }
        internal Transform Cargo => crate;
        internal Transform Stand => stand;
        internal float Phase { get; private set; }
        internal bool AutoAdvance { get; set; } = true;

        internal static void Attach(DistrictParkingWorld parking, CityGameRoot city)
        {
            var root = new GameObject("Local delivery");
            root.transform.SetParent(parking.transform, false);
            var life = root.AddComponent<CityParkingLife>();
            life.Initialize(city, parking.Plan);
        }

        private void Initialize(CityGameRoot owner, DistrictParkingPlan site)
        {
            Plan = site;
            city = owner;
            van = site.District == CityDistrictKind.Industrial;
            entry = site.Manoeuvre(Bay, false);
            exit = site.Manoeuvre(Bay, true);
            // Stay entirely off the public junctions even when waiting for an out-of-view release.
            start = entry.FindNearestDistance(site.Point(DistrictParkingPlan.AisleX,
                -DistrictParkingPlan.MouthReach + MouthInset));
            end = exit.FindNearestDistance(site.Point(DistrictParkingPlan.AisleX,
                DistrictParkingPlan.MouthReach - MouthInset));
            bayPosition = site.ParkedPosition(Bay);
            level = Quaternion.LookRotation(site.BayForward);
            tilted = RoadFrame(site.BayForward);
            BuildModel();
            BuildDriver();
            BuildAudio();
            Refresh(true);
        }

        // One local visit every half game hour. Delivery and collection alternate, with
        // separate working hours and offsets so the two lots never run in lockstep.
        internal static float ScheduledPhase(double minute, bool industrial, out int trip)
        {
            double elapsed = (minute - (industrial ? 420d : 360d)) /
                GameTimeState.GameMinutesPerRealSecond + (industrial ? 26d : 32d);
            int count = industrial ? 22 : 32;
            if (elapsed < 0d || elapsed >= count * VisitPeriod)
            {
                trip = -1;
                return Absent;
            }
            trip = (int)(elapsed / VisitPeriod);
            return (float)(elapsed - trip * VisitPeriod);
        }

        private void OnDisable()
        {
            haveTime = false;
            if (engine) engine.Stop();
            if (latch) latch.Stop();
            audioPaused = false;
        }

        private void LateUpdate()
        {
            if (!AutoAdvance || !city || !city.IsInitialized || city.IsDormant ||
                GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning)
            {
                PauseAudio();
                return;
            }
            float before = Phase;
            Refresh(!haveTime);
            SampleAudio(before, Phase);
        }

        private bool Hidden(Vector3 position) => city.Visibility != null &&
            city.Visibility.CanChangeAmbientBodyAt(new Bounds(position + Vector3.up, new Vector3(5.3f, 3f, 5.3f)));

        private void Refresh(bool reset)
        {
            double minute = GameSessionState.GameTimeOfDayMinutes;
            double now = (GameSessionState.GameDayIndex * 1440d + minute) / GameTimeState.GameMinutesPerRealSecond;
            float dt = (float)(now - previous);
            previous = now;
            haveTime = true;
            float target = ScheduledPhase(minute, van, out int trip);
            float distance = city.Camera ? (city.Camera.transform.position - bayPosition).sqrMagnitude : 0f;
            float playerDistance = (city.Player.GameObject.transform.position - bayPosition).sqrMagnitude;
            bool remote = distance > 110f * 110f && playerDistance > 32f * 32f;

            // Calendar seeks and returns resample once. The live case never introduces a
            // vehicle at a visible mouth and never drives through a person who is in its way.
            bool seek = reset || dt < 0f || dt > 1f;
            if (seek || remote)
            {
                if (!seek && (Time.frameCount + (van ? 0 : 7)) % 16 != 0) return;
                if (!seek && target >= 100f && Phase >= 100f && lastTrip == trip && !blocked) return;
                if (playerDistance < 26f * 26f && (!CanOccupy(target) ||
                    (target > DriveIn && target < DriveOut && !ClearForDriver(target))))
                {
                    if (!reset) return;
                    target = Absent;
                }
                lastTrip = trip;
                blocked = false;
                Sample(target, true);
                return;
            }

            if (Phase >= ClearLot)
            {
                if (target >= ClearLot)
                {
                    if (lastTrip != trip || Phase < 100f)
                    {
                        lastTrip = trip;
                        Sample(target, false);
                    }
                    return;
                }
                // If a mouth was watched throughout the arrival, wait for the next trip.
                if (target >= DriveIn || !Hidden(EntryPosition())) return;
                if (!CanOccupy(0f)) return;
                lastTrip = trip;
                Sample(0f, true);
                return;
            }

            float next = Phase + Mathf.Min(dt, .12f);
            if (next >= ClearLot && !Hidden(Vehicle.position))
            {
                // At walking speed the forward bumper stops short of the sidewalk.
                next = ClearLot - .001f;
            }
            if ((next <= DriveIn || next >= DriveOut || blocked) && !CanOccupy(next))
            {
                blocked = true;
                return;
            }
            if (playerDistance < 9f * 9f && next > DriveIn && next < DriveOut &&
                !ClearForDriver(next)) return;
            blocked = false;
            int stride = distance < 25f * 25f ? 1 : distance < 50f * 50f ? 3 : 9;
            Sample(next, ++presentationFrame % stride == 0);
        }

        private Vector3 EntryPosition()
        {
            entry.Sample(start, out Vector3 position, out _);
            return position;
        }

        private bool CanOccupy(float phase)
        {
            if (phase >= ClearLot) return true;
            Travel(phase, out var position, out var rotation, out _, out _);
            return probe.Overlap(transform, hull, position, rotation, .13f) == null;
        }

        private bool ClearForDriver(float next)
        {
            Vector3 feet = city.Player.GameObject.transform.position;
            Vector3 local = Quaternion.Inverse(level) * (feet - bayPosition);
            if (Mathf.Abs(local.y) > 2.3f) return true;
            float t = Mathf.Min(next, 2f * TurnBack - next);
            if (t < 15.25f && local.x is < -.67f and > -2.33f && local.z is > -.64f and < 1.3f)
                return false;
            if (t > 18.2f && t < 23.6f && Mathf.Abs(local.x) < 1.06f &&
                local.z is < -1.70f and > -3.85f) return false;
            DriverRoute(next, out Vector3 route, out _, out _);
            Vector2 delta = new Vector2(local.x - route.x, local.z - route.z);
            return delta.sqrMagnitude > (HasCargo ? .85f * .85f : .56f * .56f);
        }

        internal void ApplyAt(float phase, bool collecting = false)
        {
            if (!float.IsFinite(phase) || phase < 0f || phase >= VisitPeriod)
                throw new ArgumentOutOfRangeException(nameof(phase));
            lastTrip = collecting ? 1 : 0;
            Sample(phase, true);
            haveTime = false;
        }

        private void Sample(float phase, bool animate)
        {
            Phase = phase;
            bool present = phase < ClearLot;
            bool collecting = lastTrip >= 0 && (lastTrip & 1) != 0;
            if (Vehicle.gameObject.activeSelf != present)
            {
                Vehicle.gameObject.SetActive(present);
                Driver.gameObject.SetActive(present);
                animate = true;
            }
            UpdateRainShadow(phase);
            if (!present)
            {
                HasCargo = false;
                bool delivered = !collecting && lastTrip >= 0;
                if (delivered) PlaceCrate(stand.position + Vector3.up * .753f, level);
                if (crate.gameObject.activeSelf != delivered) crate.gameObject.SetActive(delivered);
                return;
            }

            Travel(phase, out var position, out var rotation, out float roll, out float steer);
            Vehicle.SetPositionAndRotation(position, rotation);
            if (!crate.gameObject.activeSelf) crate.gameObject.SetActive(true);
            float t = Mathf.Min(phase, 2f * TurnBack - phase);
            SwingDoors(t);
            SampleWheels(roll, steer, phase);
            SampleDriver(phase, t, collecting, animate);
        }

        private Quaternion RoadFrame(Vector3 forward)
        {
            Vector3 tangent = Plan.Point(DistrictParkingPlan.ParkX, 2f) - Plan.Point(DistrictParkingPlan.ParkX, 0f);
            return Quaternion.LookRotation(forward, Vector3.Cross(tangent, Plan.BayForward));
        }

        private void Travel(float seconds, out Vector3 position, out Quaternion rotation, out float roll, out float steer)
        {
            bool incoming = seconds < DriveIn, reversing = seconds < ReverseStop;
            float intoBay = entry.Length - start;
            if (!incoming && seconds <= DriveOut)
            {
                position = bayPosition;
                rotation = tilted;
                roll = intoBay;
                steer = 0f;
                return;
            }
            LastRouteCarDrivePath path = incoming ? entry : exit;
            float station = incoming ? Mathf.Lerp(start, entry.Length, Ease(0f, DriveIn, seconds)) :
                reversing ? exit.ReverseLength * Ease(DriveOut, ReverseStop, seconds) :
                Mathf.Lerp(exit.ReverseLength, end, Ease(ReverseStop + .45f, ClearLot, seconds));
            roll = incoming ? station - start : reversing ? intoBay - station :
                intoBay + station - 2f * exit.ReverseLength;
            path.Sample(station, out position, out Vector3 forward);
            rotation = RoadFrame(forward);
            path.Sample(station - .36f, out _, out Vector3 before);
            path.Sample(station + .36f, out _, out Vector3 after);
            float curve = Vector3.SignedAngle(before, after, Vector3.up) * Mathf.Deg2Rad / .72f;
            steer = Mathf.Clamp(Mathf.Atan(curve * 2.52f) * Mathf.Rad2Deg, -32f, 32f);
            if (!incoming && reversing) steer = -steer;
        }

        private static float Ease(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
    }
}
