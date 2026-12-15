using UnityEngine;

namespace BarPromenade
{
    // Runs with balance, before the motor. Only measured supports can take
    // weight. A refusal by the navigation boundary has no visible surface.
    internal sealed class PlayerSurfaceContact
    {
        private const int Mask = Physics.DefaultRaycastLayers & ~(1 << CityPedestrianCollision.LayerIndex);
        private const float Reach = .58f;
        private Hand left, right;
        private float stationary, untilProbe, approachSpeed;
        private Vector3 previousRoot;
        private bool initialized;
        internal PlayerWallReachPose Primary { get; private set; }
        internal PlayerWallReachPose Secondary { get; private set; }
        internal Vector3 SupportNormal { get; private set; }
        internal bool Loaded { get; private set; }

        internal void Clear()
        {
            left = right = default;
            Primary = Secondary = default;
            SupportNormal = default;
            initialized = Loaded = false;
            stationary = untilProbe = approachSpeed = 0f;
        }

        internal void Advance(PlayerMotor motor, Player3DCharacterPresentation body,
            Vector3 forward, Vector3 across, in PlayerBalanceOutput balance, float dt)
        {
            if (dt <= 0f) return;
            Vector3 root = motor.transform.position;
            if (initialized && (root - previousRoot).sqrMagnitude > .81f) Clear();
            Vector3 travelDelta = initialized ? root - previousRoot : default;
            initialized = true;
            previousRoot = root;
            if (!motor.isActiveAndEnabled || !motor.IsGrounded || !body || !body.SurfaceContactAllowed ||
                balance.BraceWeight > 0f || balance.Phase == BalancePhase.Toppling)
            {
                Clear();
                return;
            }

            Vector3 velocity = motor.PlanarVelocity;
            float speed = velocity.magnitude;
            bool tipped = balance.Instability > PlayerBalanceRules.WallCatchInstability;
            bool moving = speed > .08f;
            bool collision = motor.LastContact.HasSideCollision;
            stationary = moving || tipped ? 0f : stationary + dt;
            approachSpeed = Mathf.Max(speed, approachSpeed - dt * 3.5f);
            bool active = Primary.Active;
            bool wants = moving || tipped || collision && stationary < .85f;
            if (!active && !wants) return;
            if (!active && !tipped && !collision && (untilProbe -= dt) > 0f) return;
            untilProbe = active ? 0f : speed > 2.4f ? .025f : .056f;

            bool canLeft = body.SurfaceHandFree(false), canRight = body.SurfaceHandFree(true);
            Candidate l = default, r = default;
            bool forwardMotion = Vector3.Dot(velocity, forward) > .08f;
            bool front = forwardMotion || collision || left.Front || right.Front;
            if (front && stationary < .85f)
            {
                // Separate shoulder rays keep the far hand out of a doorway.
                float range = .60f + Mathf.Min(.98f, speed * .18f);
                if (canRight) r = Ahead(root, forward, across, range);
                if (canLeft) l = Ahead(root, forward, -across, range);
                if (l.Valid && r.Valid && approachSpeed < 2.25f && !(left.Front && right.Front))
                {
                    if (left.Active || !right.Active && l.Distance + .035f < r.Distance) r = default;
                    else l = default;
                }
            }
            if (tipped && balance.CapturePoint.sqrMagnitude > .0001f)
            {
                var axis = (across * balance.CapturePoint.x + forward * balance.CapturePoint.y).normalized;
                bool useRight = Vector3.Dot(axis, across) >= 0f;
                if (useRight ? canRight : canLeft)
                {
                    var support = Probe(root, axis, .62f, SurfaceGesture.Catch);
                    if (support.Valid)
                    {
                        if (useRight) r = support;
                        else l = support;
                    }
                }
            }
            // A brush is incidental. Don't reach sideways during a sprint,
            // or keep grabbing the same wall while standing still.
            if (!l.Valid && !r.Valid && speed < 2.8f && stationary < .85f)
            {
                Vector3 travel = Vector3.Dot(velocity, forward) < -.1f ? -forward : forward;
                if (canLeft) l = Beside(root, travel, -across, left.Active);
                if (canRight) r = Beside(root, travel, across, right.Active);
                if (l.Valid && r.Valid)
                {
                    if (left.Active || !right.Active && (l.Rail && !r.Rail || l.Distance < r.Distance)) r = default;
                    else l = default;
                }
            }
            bool keep = moving || collision || tipped;
            var a = left.Advance(l, false, canLeft, keep, stationary, approachSpeed, travelDelta, dt);
            var b = right.Advance(r, true, canRight, keep, stationary, approachSpeed, travelDelta, dt);
            bool firstRight = b.Active && (!a.Active || b.Pressure >= a.Pressure);
            Primary = firstRight ? b : a;
            Secondary = firstRight ? a : b;
            // The outgoing arm can still be visible after losing its support.
            // Never extend the balance polygon to an empty patch of air.
            SupportNormal = firstRight ? right.Support : left.Support;
            Loaded = SupportNormal.sqrMagnitude > .5f && Primary.Weight > .90f && Primary.Pressure > .1f;
        }

        private static Candidate Ahead(Vector3 root, Vector3 forward, Vector3 side, float range)
        {
            var candidate = Probe(root + side * .21f, forward, range, SurfaceGesture.Brace);
            if (candidate.Valid && Vector3.Dot(candidate.Support, forward) < -.63f) return candidate;
            return default;
        }

        private static Candidate Beside(Vector3 root, Vector3 travel, Vector3 side, bool held)
        {
            float range = held ? .65f : Reach;
            Vector3 origin = root + travel * .14f;
            Candidate hit = Probe(origin, side, range, SurfaceGesture.Brush);
            if (StairwellHandrail.TryFind(origin, side, range, out var top, out var normal))
            {
                float distance = Vector3.Dot(top - origin, side);
                if (!hit.Valid || hit.Rail && distance <= hit.Distance + .13f || distance <= hit.Distance)
                    return new Candidate(top, normal, -side, distance, SurfaceGesture.Rail, curl: .13f);
            }
            if (!hit.Valid || Vector3.Dot(hit.Support, side) > -.68f) return default;
            // A post or the last few centimetres of a wall do not start a stroke.
            if (!held && !Physics.Raycast(origin + travel * .25f + Vector3.up * hit.Height,
                side, range + .04f, Mask, QueryTriggerInteraction.Ignore)) return default;
            return hit;
        }

        private static Candidate Probe(Vector3 origin, Vector3 direction, float range, SurfaceGesture gesture)
        {
            // Use the nearest physical face, including a thin rail between the
            // two heights. Ground, triggers, people and dynamic props are not supports.
            const float radius = .046f;
            if (!Physics.CapsuleCast(origin + Vector3.up * .76f, origin + Vector3.up * 1.31f,
                radius, direction, out var hit, range, Mask, QueryTriggerInteraction.Ignore)) return default;
            Collider solid = hit.collider;
            if (solid is CharacterController || hit.rigidbody || Mathf.Abs(hit.normal.y) > .75f) return default;
            var normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            float distance = Vector3.Dot(hit.point - origin, direction);
            if (distance < .18f || distance > range || Vector3.Dot(normal, direction) > -.50f) return default;
            // Probe the same collider from above. Keep the grade of a sloping
            // cap and place the palm inside its lip instead of on the vertical face.
            Vector3 edge = origin + direction * distance;
            if (solid.Raycast(new Ray(edge - normal * .037f + Vector3.up * 1.48f, Vector3.down),
                out var cap, .78f) && cap.normal.y > .68f && cap.point.y < origin.y + 1.27f)
            {
                // Leave the fingers open on a broad sill. Curl them only if
                // the far edge lies under the distal part of the hand.
                bool wide = solid.Raycast(new Ray(cap.point - normal * .075f + Vector3.up * .12f,
                    Vector3.down), out _, .22f);
                return new Candidate(cap.point, cap.normal, normal, distance, SurfaceGesture.Rail,
                    cap.point.y - origin.y - .025f, wide ? 0f : .13f);
            }
            float height = gesture == SurfaceGesture.Brush ? 1.13f : 1.27f;
            if (!solid.Raycast(new Ray(origin + Vector3.up * height, direction), out var face, range) ||
                Mathf.Abs(face.normal.y) > .35f) return default;
            return new Candidate(face.point, face.normal, normal, face.distance, gesture, height);
        }

        private readonly struct Candidate
        {
            internal readonly Vector3 Point, Normal, Support;
            internal readonly float Distance, Height, Curl;
            internal readonly SurfaceGesture Gesture;
            internal bool Valid => Gesture != SurfaceGesture.None;
            internal bool Rail => Gesture == SurfaceGesture.Rail;
            internal Candidate(Vector3 point, Vector3 normal, Vector3 support, float distance,
                SurfaceGesture gesture, float height = 0f, float curl = 0f)
            {
                Point = point;
                Normal = normal;
                Support = support;
                Distance = distance;
                Gesture = gesture;
                Height = height;
                Curl = curl;
            }
        }

        private struct Hand
        {
            private Candidate target;
            private Vector3 followThrough;
            private float progress, intensity;
            internal Vector3 Support { get; private set; }
            internal bool Active => progress > 0f;
            internal bool Front => Active && target.Gesture == SurfaceGesture.Brace;

            internal PlayerWallReachPose Advance(Candidate next, bool right, bool free,
                bool keep, float still, float speed, Vector3 travelDelta, float dt)
            {
                if (!free) { this = default; return default; }
                bool continuous = !Active || Vector3.Dot(next.Normal, target.Normal) > .78f &&
                    (next.Point - target.Point).sqrMagnitude < .16f;
                bool hold = next.Valid && continuous && (keep || Active && still < .70f);
                Support = hold ? next.Support : default;
                if (hold)
                {
                    // Anchor a loaded palm. While walking, slide only along the
                    // surface. Never drag a fixed hand round a corner or across a gap.
                    if (!Active || keep && still < .03f || progress < .93f) target = next;
                    followThrough = default;
                    intensity = Mathf.Max(intensity, Mathf.InverseLerp(1.75f, 4.5f, speed));
                }
                else if (Active)
                {
                    // Beyond the end of a rail the wrist follows the stride.
                    // Leaving it behind the shoulder would flip the elbow up.
                    followThrough += Vector3.ProjectOnPlane(travelDelta, target.Support);
                }
                bool fast = target.Gesture is SurfaceGesture.Brace or SurfaceGesture.Catch;
                float duration = hold ? fast ? .145f : .36f : fast ? .30f : .38f;
                float goal = hold ? Mathf.InverseLerp(1.55f, fast ? .53f : .61f, next.Distance) : 0f;
                progress = Mathf.MoveTowards(progress, goal, dt / duration);
                if (!Active) { this = default; return default; }
                float weight = Mathf.SmoothStep(0f, 1f, progress);
                float pressure = target.Gesture switch
                {
                    SurfaceGesture.Catch => 1f,
                    SurfaceGesture.Brace => .55f + .45f * intensity,
                    SurfaceGesture.Rail => .52f,
                    _ => .20f
                };
                return new PlayerWallReachPose(right, target.Point + followThrough, target.Normal, weight,
                    target.Gesture, pressure * weight * Mathf.InverseLerp(.74f, .45f, target.Distance), target.Curl);
            }
        }
    }
}
