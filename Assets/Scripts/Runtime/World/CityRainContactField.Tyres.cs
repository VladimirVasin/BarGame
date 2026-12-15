using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityRainContactField
    {
        private const int SprayQuadBudget = 48;
        private const int TrackCapacity = 24;
        private readonly Track[] tracks = new Track[TrackCapacity];
        private int trackCount, trackCursor;
        private CityHillsideQuarterBridge summit;

        private struct Track
        {
            internal Vector3 Left, Right;
            internal float Time, Load;
        }

        internal void BindRidgeDeck(CityHillsideQuarterPlan plan)
        {
            summit = null;
            foreach (var bridge in plan.Bridges)
                if (bridge.Id == "summit") summit = bridge;
        }

        // This span is straight and level. Keep the film swept by each passing rear
        // axle for a few seconds, independently of the pooled bus moving out of view.
        private void SweepDeck(Vector3 left, Vector3 right, float load)
        {
            if (summit == null || load <= 0 || !summit.DeckBounds.Contains(new Vector2(left.x, left.z)) ||
                Mathf.Abs(left.y - summit.DeckCenterWorld.y) > .45f) return;
            if (trackCount != 0 && (tracks[(trackCursor + TrackCapacity - 1) % TrackCapacity].Left - left).sqrMagnitude < .12f)
                return;
            left.y = right.y = summit.DeckCenterWorld.y + .009f;
            tracks[trackCursor] = new Track { Left = left, Right = right, Load = load, Time = Time.time };
            trackCursor = (trackCursor + 1) % TrackCapacity;
            trackCount = Mathf.Min(trackCount + 1, TrackCapacity);
        }

        private void DrawDeckFilm(Vector3 eye)
        {
            if (summit == null || (eye - summit.DeckCenterWorld).sqrMagnitude > 38f * 38f) return;
            var tint = new Color32(34, 40, 41, 94);
            var halfWidth = Vector3.forward * .14f;
            var halfLength = Vector3.right * .34f;
            for (int i = 0; i < trackCount; i++)
            {
                ref var mark = ref tracks[i];
                float gain = mark.Load * Mathf.Clamp01(1f - (Time.time - mark.Time) / 3.8f);
                if (gain <= 0f || (mark.Left - eye).sqrMagnitude > 26f * 26f) continue;
                Quad(mark.Left, halfWidth, halfLength, tint, gain);
                Quad(mark.Right, halfWidth, halfLength, tint, gain);
            }
        }

        // The existing dynamic contact batch owns these short trajectories.
        // No emitters or extra meshes for distant or parked vehicles.
        private void DrawTyreSpray(Vector3 eye)
        {
            if (ambientTraffic != null || buses?.Length > 0) CityStreetWake.Begin(this);
            float film = Mathf.InverseLerp(.16f, .90f, CityWetSurfaceRegistry.CurrentWetness);

            DrawDeckFilm(eye);
            int remaining = SprayQuadBudget;
            if (buses != null)
                foreach (var director in buses)
                {
                    var actor = director ? director.Actor : null;
                    var bus = actor?.Presentation;
                    if (!bus || !bus.isActiveAndEnabled || !bus.Registry || actor.Speed <= 1f) continue;
                    var axle = bus.Registry;
                    Pair(axle.RearLeftWheel, axle.RearRightWheel, axle.Dimensions.WheelRadius, actor.Speed, true);
                    if (remaining <= 0) return;
                }
            if (!ambientTraffic || !ambientTraffic.isActiveAndEnabled) return;
            for (int i = 0; i < ambientTraffic.Count && remaining > 0; ++i)
            {
                var vehicle = ambientTraffic.GetCar(i);
                var axle = vehicle.Registry;
                if (!axle || !vehicle.Driver || !vehicle.Driver.gameObject.activeInHierarchy || vehicle.Driver.Speed <= 1f) continue;
                Pair(axle.RearLeftWheel, axle.RearRightWheel, axle.Dimensions.WheelRadius, vehicle.Driver.Speed);
            }

            bool InPool(Vector3 foot) => film > .15f &&
                FootstepGroundOverlay.TryFind(foot, out var kind) && kind == FootstepGroundKind.Puddle;

            void Pair(Transform left, Transform right, float radius, float speed, bool bus = false)
            {
                if (!left || !right || (left.position - eye).sqrMagnitude > 400f) return;
                Vector3 side = (right.position - left.position).normalized;
                Vector3 forward = Vector3.Cross(side, Vector3.up).normalized;
                float load = film * Mathf.InverseLerp(1f, 8f, speed);
                Vector3 down = Vector3.down * radius;
                if (bus) SweepDeck(left.position + down, right.position + down, load);
                bool wetLeft = InPool(left.position + down);
                bool wetRight = InPool(right.position + down);
                CityStreetWake.Record(left.position + down, right.position + down, speed, wetLeft, wetRight);
                if (load <= 0f) return;
                for (int k = 0; k < 12 && remaining > 0; ++k)
                {
                    float sign = (k & 1) == 0 ? -1f : 1f;
                    bool splash = sign < 0f ? wetLeft : wetRight;
                    float fan = splash ? load * (1f - k / 26f) : 0f;
                    Vector3 centre = sign < 0 ? left.position : right.position;
                    float t = Mathf.Repeat(Time.time * (3.5f + k * .11f) + k * .618f, 1f);
                    Vector3 drift = side * (sign * (.12f + (.28f + fan * 1.85f) * t)) - forward * (.07f + speed * t * .16f);
                    Vector3 tip = centre + drift + Vector3.up * (.035f - radius + (.53f * load + 2.45f * fan) * t * (1f-t));
                    Vector3 velocity = side * (sign * (.28f + 1.85f * fan)) - forward * .18f + Vector3.up * ((.53f + 2.45f * fan) * (1f - 2f*t));
                    Streak(tip, velocity.normalized, .056f + .19f * fan,
                        .012f + .058f * fan, eye, FallingTint, Mathf.Clamp01(load + fan) * (1f - t));
                    remaining--;
                }
            }
        }
    }
}
