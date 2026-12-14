using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityParkingLife
    {
        private VillageResidentPresentation actor;
        private NpcHandPose fingers;
        private CapsuleCollider pedestrian;
        private Transform pelvis, spine;
        private readonly Transform[] ankles = new Transform[2];
        private readonly Quaternion[] flat = new Quaternion[2];
        private readonly float[] footLift = new float[2];

        private void BuildDriver()
        {
            actor = DefaultNpcFactory.CreateForCharacter(transform,
                van ? "parking.industrial.driver" : "parking.residential.driver");
            actor.name = van ? "Parcel van driver" : "Estate driver";
            Driver.SetPositionAndRotation(bayPosition, level);
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            fingers = actor.GetComponent<NpcHandPose>();
            Transform Joint(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
            pelvis = Joint("pelvis");
            spine = Joint("spine");
            for (int i = 0; i < ankles.Length; ++i)
            {
                ankles[i] = Joint(i == 0 ? "foot.L" : "foot.R");
                flat[i] = Quaternion.Inverse(level) * ankles[i].rotation;
                footLift[i] = ankles[i].position.y - bayPosition.y;
            }
            pedestrian = actor.gameObject.AddComponent<CapsuleCollider>();
            pedestrian.radius = .206f;
            pedestrian.height = 1.66f;
            pedestrian.center = Vector3.up * .88f;
        }

        // Driver offsets are in the parked car's horizontal frame. The same route is
        // walked back in reverse order (with a turn of the body, never a reversed gait).
        private void DriverRoute(float seconds, out Vector3 offset, out float yaw, out float speed)
        {
            bool returning = seconds > TurnBack;
            float t = Mathf.Min(seconds, 2f * TurnBack - seconds);
            float angle = 0f;
            float rate = 0f;
            Vector3 spot = new(-1.325f, 0f, -.135f);
            void Leg(float begin, float finish, float dx, float dz)
            {
                float progress = Mathf.InverseLerp(begin, finish, t);
                // Short acceleration at each end leaves the long carry at walking speed.
                const float ramp = .12f;
                float derivative = Mathf.Min(1f, Mathf.Min(progress, 1f - progress) / ramp);
                float metres = progress < ramp ? progress * progress * .5f / ramp :
                    progress > 1f - ramp ? 1f - ramp - (1f - progress) * (1f - progress) * .5f / ramp :
                    progress - .5f * ramp;
                Vector3 delta = new(dx, 0f, dz);
                spot += delta * (metres / (1f - ramp));
                rate += delta.magnitude * derivative / ((finish - begin) * (1f - ramp));
            }
            Leg(15.3f, 18f, .105f, -2.38f);
            Leg(18f, 19.25f, 1.03f, .025f);
            float hatchReach = Mathf.Sin(Mathf.Deg2Rad * Mathf.Min(90f, 112f * Ease(19.3f, 21.8f, t)));
            float reach = hatchReach * (1f - Ease(21.8f, 23.7f, t));
            spot.z -= (van ? 1.26f : .88f) * reach;
            Leg(21.8f, 23.65f, .19f, .14f);
            Leg(25.15f, 27f, 0f, -.55f);
            float across = StandZ - DistrictParkingPlan.BayZ(Bay);
            Leg(28.05f, 34.25f, -across, 0f);
            Leg(35.2f, 40.2f, 0f, StandX - DistrictParkingPlan.ParkX - .455f + 2.9f);

            if (!returning)
            {
                angle = 72f + 108f * Ease(14.74f, 15.65f, t) - 90f * Ease(17.63f, 18.42f, t)
                    - 90f * Ease(18.93f, 19.32f, t) - 90f * Ease(27f, 28.16f, t)
                    + 90f * Ease(34.15f, 35.28f, t);
            }
            else
            {
                angle = 72f - 72f * Ease(14.73f, 15.56f, t) - 90f * Ease(17.68f, 18.37f, t)
                    + 90f * Ease(18.96f, 19.35f, t) + 90f * Ease(27f, 28.16f, t)
                    + 90f * Ease(34.15f, 35.28f, t) - 180f * Ease(40.23f, 41.51f, t);
            }
            offset = spot;
            yaw = angle;
            speed = Mathf.Max(rate, .64f * Mathf.Sin(reach * Mathf.PI));
        }

        private void SampleDriver(float seconds, float t, bool collecting, bool animate)
        {
            // The rack stores the box through the entire gap between a delivery and pickup.
            bool transfer = (seconds > TurnBack) == collecting;
            float grip = transfer ? Ease(23.75f, 25f, t) * (1f - Ease(41.5f, 42.65f, t)) : 0f;
            HasCargo = grip > .999f;
            bool onRack = !transfer ? !collecting : t >= 41.5f;
            bool inBoot = !transfer ? collecting : t <= 25f;
            float cabin = 1f - Ease(11.57f, 13.41f, t);
            if (pedestrian.enabled != (cabin <= .001f)) pedestrian.enabled = cabin <= .001f;
            DriverRoute(seconds, out Vector3 offset, out float yaw, out float speed);
            Vector3 feet = Plan.Point(DistrictParkingPlan.ParkX + offset.z, DistrictParkingPlan.BayZ(Bay) - offset.x);
            Quaternion facing = level * Quaternion.AngleAxis(yaw, Vector3.up);
            if (cabin > .001f)
            {
                var seatRoot = Vehicle.TransformPoint(new Vector3(-.411f, 0, .279f));
                feet = Vector3.Lerp(feet, seatRoot, cabin);
                Quaternion exiting = Vehicle.rotation * Quaternion.AngleAxis(-85f * Ease(11.38f, 12.37f, t), Vector3.up);
                facing = Quaternion.Slerp(facing, exiting, Ease(0f, .34f, cabin));
            }
            Driver.SetPositionAndRotation(feet, facing);
            var stowed = Vehicle.TransformPoint(CrateRest);
            var shelf = stand.position + Vector3.up * .753f;
            if (inBoot) PlaceCrate(stowed, Vehicle.rotation);
            else if (onRack) PlaceCrate(shelf, level);
            else
            {
                // In the reverse transfer the driver turns at the stand, crosses the aisle
                // carrying the box, then turns to face the rear sill.
                Vector3 hold = feet + facing * new Vector3(0f, .902f + .008f * speed *
                    Mathf.Sin(seconds * 11.2f), .431f);
                float lift = Ease(25f, 26.54f, t);
                float deposit = Ease(40.22f, 41.5f, t);
                var moving = Vector3.Lerp(stowed, hold, lift);
                Quaternion angle = Quaternion.Slerp(Vehicle.rotation, facing, lift);
                PlaceCrate(Vector3.Lerp(moving, shelf, deposit), Quaternion.Slerp(angle, level, deposit));
            }

            if (!animate) return;
            actor.ApplyLocomotion(speed, grip > 0f, seconds, grip > 0f ? crate.position : null);
            if (cabin > 0f) SeatDriver(cabin, t);
            if (grip > 0f) LiftBox(grip, t);
            else if (t < 15.3f) AtWheelAndDoor(t);
            else if (t > 18.8f && t < 22.2f) OpenHatch(t);
        }

        private void SeatDriver(float cabin, float t)
        {
            // One foot crosses the sill before the other. Keep the seated pelvis on the cushion
            // until the outboard foot bears weight; duck during the passage under the roof.
            float seated = Ease(.01f, .55f, cabin);
            var seat = Vehicle.TransformPoint(new Vector3(-.411f, .791f, .296f));
            Vector3 startPelvis = pelvis.position;
            Vector3 target = Vector3.Lerp(startPelvis, seat, seated);
            target.x = Mathf.Lerp(startPelvis.x, seat.x, cabin);
            target.z = Mathf.Lerp(startPelvis.z, seat.z, cabin);
            pelvis.position = target;
            spine.rotation = Quaternion.AngleAxis(7f * cabin + 25f * Mathf.Sin(Mathf.PI * cabin),
                Driver.right) * spine.rotation;
            for (int i = 0; i < ankles.Length; i++)
            {
                Transform ankle = ankles[i], shin = ankle.parent, thigh = shin.parent;
                float outStep = Ease(11.55f + i * .47f, 12.65f + i * .47f, t);
                float s = i == 0 ? -1f : 1f;
                Vector3 pedal = Vehicle.TransformPoint(new Vector3(-.411f + s * .128f, .379f + footLift[i], .716f));
                Vector3 pavement = Plan.Point(DistrictParkingPlan.ParkX - .135f - s * .11f,
                    DistrictParkingPlan.BayZ(Bay) + 1.246f) + Vector3.up * footLift[i];
                Vector3 sole = Vector3.Lerp(pedal, pavement, outStep) +
                    Vector3.up * (.243f * Mathf.Sin(Mathf.PI * outStep));
                Quaternion footRotation = Quaternion.Slerp(Vehicle.rotation, Driver.rotation, outStep) * flat[i];
                LimbTwoBoneIk.Solve(thigh, shin, ankle, sole, footRotation,
                    thigh.position + Driver.forward * .63f, Ease(0f, .22f, cabin), .994f, true);
            }
        }

        private void AtWheelAndDoor(float t)
        {
            float steer = 1f - Ease(10.06f, 10.63f, t);
            if (steer > 0f)
            {
                Vector3 centre = Vehicle.TransformPoint(new Vector3(-.411f, 1.038f, .708f));
                Vector3 axis = (Vehicle.up * .824f + Vehicle.forward * .563f).normalized;
                Pose left = fingers.GetSocketPose(true, centre - Vehicle.right * .176f, axis, Vehicle.right);
                Pose right = fingers.GetSocketPose(false, centre + Vehicle.right * .176f, axis, -Vehicle.right);
                actor.ApplyHandContacts(right.position, left.position, right.rotation, left.rotation, steer);
                fingers.SetGrip(true, steer);
                fingers.SetGrip(false, steer);
            }

            float inside = Ease(10.05f, 10.5f, t) * (1f - Ease(11.23f, 11.67f, t));
            if (inside > 0f)
            {
                Vector3 pull = door.TransformPoint(new Vector3(.053f, .41f, -.605f));
                Pose hand = fingers.GetSocketPose(true, pull, door.forward, -door.right);
                actor.ApplyHandContacts(null, hand.position, null, hand.rotation, inside);
                fingers.SetGrip(true, inside);
            }
            float outside = Ease(13.08f, 13.65f, t) * (1f - Ease(14.7f, 15.23f, t));
            if (outside > 0f)
            {
                Vector3 pull = door.TransformPoint(new Vector3(-.057f, .423f, -.958f));
                Pose hand = fingers.GetSocketPose(true, pull, door.forward, door.right);
                actor.ApplyHandContacts(null, hand.position, null, hand.rotation, outside);
                fingers.SetGrip(true, outside);
            }
        }

        private void OpenHatch(float t)
        {
            // The final lift is assisted, so fingers release as the pull passes shoulder height.
            float grip = Ease(18.81f, 19.33f, t) * (1f - Ease(20.58f, 21.19f, t));
            if (grip <= 0f) return;
            Vector3 pull = hatch.TransformPoint(new Vector3(0f, .884f - hatch.localPosition.y, -.066f));
            Pose hand = fingers.GetSocketPose(false, pull, hatch.right, hatch.forward);
            spine.rotation = Quaternion.AngleAxis(18f * grip, Driver.right) * spine.rotation;
            actor.ApplyHandContacts(hand.position, null, hand.rotation, null, grip);
            fingers.SetGrip(false, grip);
        }

        private void LiftBox(float grip, float t)
        {
            Vector3 rail = crate.position + crate.up * .105f;
            Pose right = fingers.GetSocketPose(false, rail + .227f * crate.right, crate.forward, -crate.right);
            Pose left = fingers.GetSocketPose(true, rail - .227f * crate.right, crate.forward, crate.right);
            Quaternion upright = spine.rotation;
            float bend = 9f + 29f * (1f - Ease(25f, 26.75f, t)) + 23f * Ease(40.2f, 41.45f, t);
            for (int i = 0; i < 5; ++i)
            {
                spine.rotation = Quaternion.AngleAxis(grip * (bend + 4f * i), Driver.right) * upright;
                if (actor.ApplyHandContacts(right.position, left.position, right.rotation, left.rotation, grip)
                    || grip < .999f) break;
            }
            fingers.SetGrip(false, grip);
            fingers.SetGrip(true, grip);
        }
    }
}
