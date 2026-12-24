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
        private float stationary, untilProbe, approachSpeed, restHold, backTarget;
        private Collider rearWall;
        private Vector3 rearPosition;
        private Quaternion rearRotation;
        internal float BackRest { get; private set; }
        internal float Strength { get; private set; }
        internal bool Catching { get; private set; }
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
            stationary = untilProbe = approachSpeed = restHold = Strength = 0f;
            rearWall = null;
            backTarget = BackRest = 0;
            Catching = false;
        }

        internal void Advance(PlayerMotor motor, Player3DCharacterPresentation body,
            Vector3 forward, Vector3 across, in PlayerBalanceOutput balance, float dt, float level, bool resting, float pressure)
        {
            if (dt <= 0f) return;
            Vector3 root = motor.transform.position;
            if (initialized && (root - previousRoot).sqrMagnitude > .81f) Clear();
            Vector3 travelDelta = initialized ? root - previousRoot : default;
            initialized = true;
            previousRoot = root;
            if (!motor.isActiveAndEnabled || !motor.IsGrounded || !body || !body.SurfaceContactAllowed ||
                balance.Phase == BalancePhase.Fallen)
            {
                Clear();
                return;
            }

            Vector3 velocity = motor.WalkingVelocity;
            float speed = velocity.magnitude;
            bool toppling = balance.Phase == BalancePhase.Toppling;
            bool tipped = toppling || pressure >= 75f || balance.Instability > Mathf.Lerp(
                PlayerBalanceRules.WallCatchInstability, .12f, AlcoholMotion.Smooth(.4f, 1f, level));
            bool moving = !resting && speed > .035f;
            // At high levels he seeks a rest even before a lurch. At rest
            // a supported shoulder can stay down between breaths.
            bool lean = resting && level > .8f;
            if (tipped && level > .6f) restHold = 1.1f;
            else restHold = Mathf.Max(0, restHold - dt);
            bool seek = lean || restHold > 0 || pressure >= 60f;
            bool collision = motor.LastContact.HasSideCollision;
            stationary = moving ? 0f : stationary + dt;
            approachSpeed = Mathf.Max(speed, approachSpeed - dt * 3.5f);
            bool active = Primary.Active;
            bool wants = moving || tipped || seek || collision && stationary < .85f;
            // Probes are spaced out at rest. Never wait for the next probe
            // to release a disabled surface or a door swinging away.
            if (!lean || active || !rearWall || !rearWall.enabled || !rearWall.gameObject.activeInHierarchy ||
                rearWall.transform.position != rearPosition || rearWall.transform.rotation != rearRotation)
                backTarget = 0;
            BackRest = Mathf.MoveTowards(BackRest, backTarget, dt * (backTarget > BackRest ? 2.5f : 6f));
            if (!active && !wants) return;
            if (!active && !toppling && !collision && (untilProbe -= dt) > 0f) return;
            untilProbe = active ? 0f : resting && !tipped ? .20f : speed > 2.4f ? .025f : .056f;

            bool canLeft = body.SurfaceHandFree(false), canRight = body.SurfaceHandFree(true);
            Candidate l = default, r = default;
            bool forwardMotion = Vector3.Dot(velocity, forward) > .08f;
            bool front = forwardMotion || collision || left.Front || right.Front || seek;
            if (front && (stationary < .85f || seek))
            {
                // Separate shoulder rays keep the far hand out of a doorway.
                float range = .60f + Mathf.Min(.98f, Mathf.Max(speed, approachSpeed) * .18f);
                if (canRight) r = Ahead(root, forward, across, range);
                if (canLeft) l = Ahead(root, forward, -across, range);
                if (l.Valid && r.Valid && !toppling && !lean && pressure < 85f && approachSpeed < 2.25f && !(left.Front && right.Front))
                {
                    if (left.Active || !right.Active && l.Distance + .035f < r.Distance) r = default;
                    else l = default;
                }
            }
            Vector2 tip = toppling ? balance.FallAxis : balance.CapturePoint;
            if (tipped && tip.sqrMagnitude > .0001f)
            {
                var axis = (across * tip.x + forward * tip.y).normalized;
                bool useRight = Vector3.Dot(axis, across) >= 0f;
                if (Mathf.Abs(tip.normalized.x) < .25f && !(useRight ? canRight : canLeft)) useRight = !useRight;
                if ((useRight ? canRight : canLeft) && !(useRight ? r.Valid : l.Valid) &&
                    Vector3.Dot(axis, forward) > -.55f)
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
            if (!l.Valid && !r.Valid && (speed < 2.8f || toppling || level > .8f) &&
                (stationary < .85f || seek || tipped))
            {
                Vector3 travel = Vector3.Dot(velocity, forward) < -.1f ? -forward : forward;
                if (canLeft) l = Beside(root, travel, -across, left.Active, level, tipped);
                if (canRight) r = Beside(root, travel, across, right.Active, level, tipped);
                if (l.Valid && r.Valid)
                {
                    if (left.Active || !right.Active && (l.Rail && !r.Rail || l.Distance < r.Distance)) r = default;
                    else l = default;
                }
            }
            // A rear wall can rest the upper back, never provide an
            // invisible handhold. Only lean into a close, upright face.
            if (lean && !active && !l.Valid && !r.Valid &&
                Physics.Raycast(root + Vector3.up * 1.27f, -forward, out var back, .39f, Mask, QueryTriggerInteraction.Ignore) &&
                Vector3.Dot(back.normal, forward) > .92f && !back.rigidbody && back.collider is not CharacterController &&
                !back.transform.GetComponentInParent<DefaultNpcAppearance>() &&
                !back.transform.GetComponentInParent<CityPedestrianActor>())
            {
                if (rearWall == back.collider && back.transform.position == rearPosition &&
                    back.transform.rotation == rearRotation)
                    backTarget = Mathf.InverseLerp(.39f, .32f, back.distance);
                else backTarget = 0;
                rearWall = back.collider;
                rearPosition = back.transform.position;
                rearRotation = back.transform.rotation;
            }
            else
            {
                rearWall = null;
                backTarget = 0;
            }
            bool keep = moving || collision || tipped || seek;
            var a = left.Advance(l, false, canLeft, keep, stationary, approachSpeed, travelDelta, dt, level, tipped);
            var b = right.Advance(r, true, canRight, keep, stationary, approachSpeed, travelDelta, dt, level, tipped);
            float la = left.Load(a, body.PalmLoaded(false));
            float lb = right.Load(b, body.PalmLoaded(true));
            bool firstRight = b.Active && (!a.Active || lb > la || lb == la && b.Pressure >= a.Pressure);
            Primary = firstRight ? b : a;
            Secondary = firstRight ? a : b;
            // The outgoing arm can still be visible after losing its support.
            // Never extend the balance polygon to an empty patch of air.
            SupportNormal = firstRight ? right.Support : left.Support;
            Strength = Mathf.Max(la, lb);
            if (la > 0 && lb > 0 && Vector3.Dot(left.Support, right.Support) > .65f)
                Strength = Mathf.Min(.92f, Strength + .62f * Mathf.Min(la, lb));
            if (!Loaded && Strength > 0f)
                RetroAudio.PlayAt(Primary.Gesture == SurfaceGesture.Rail ? RetroSfxId.RailTouch : RetroSfxId.PalmCatch,
                    root + Vector3.up * 1.15f, Mathf.Clamp(.32f + approachSpeed * .18f, .32f, 1f));
            Loaded = Strength > 0f;
            Catching = !Loaded && (firstRight ? r : l).Distance <= .60f &&
                SupportNormal.sqrMagnitude > .5f && Primary.Active;
        }

        private static Candidate Ahead(Vector3 root, Vector3 forward, Vector3 side, float range)
        {
            var candidate = Probe(root + side * .21f, forward, range, SurfaceGesture.Brace);
            if (candidate.Valid && Vector3.Dot(candidate.Support, forward) < -.63f) return candidate;
            return default;
        }

        private static Candidate Beside(Vector3 root, Vector3 travel, Vector3 side, bool held, float level, bool tipped)
        {
            float range = held ? .65f : Reach + .055f * AlcoholMotion.Smooth(.4f, .95f, level);
            Vector3 origin = root + travel * .14f;
            Candidate hit = Probe(origin, side, range, SurfaceGesture.Brush);
            if (!hit.Valid && (tipped || level > .8f))
                hit = Probe(root, side, range, SurfaceGesture.Brush);
            if (StairwellHandrail.TryFind(origin, side, range, out var top, out var normal, out var beam))
            {
                float distance = Vector3.Dot(top - origin, side);
                if (!hit.Valid || hit.Rail && distance <= hit.Distance + .13f || distance <= hit.Distance)
                    return new Candidate(beam, top, normal, -side, distance, SurfaceGesture.Rail, curl: .13f);
            }
            if (!hit.Valid || Vector3.Dot(hit.Support, side) > -.68f) return default;
            // At a stagger a post is enough. An ordinary passing brush
            // still needs a continuous surface ahead of the shoulder.
            if (!held && !tipped && level <= .6f && !Physics.Raycast(origin + travel * .25f + Vector3.up * hit.Height,
                side, range + .04f, Mask, QueryTriggerInteraction.Ignore)) return default;
            return hit;
        }

        private static Candidate Probe(Vector3 origin, Vector3 direction, float range, SurfaceGesture gesture)
        {
            // Use the nearest physical face, including a thin rail between the
            // two heights. Ground, triggers, people and dynamic props are not supports.
            const float radius = .046f;
            if (!Physics.CapsuleCast(origin + Vector3.up * .695f, origin + Vector3.up * 1.31f,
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
                return new Candidate(solid.transform, cap.point, cap.normal, normal, distance, SurfaceGesture.Rail,
                    cap.point.y - origin.y - .025f, wide ? 0f : .13f);
            }
            float height = gesture == SurfaceGesture.Brush ? 1.13f : 1.27f;
            if (!solid.Raycast(new Ray(origin + Vector3.up * height, direction), out var face, range) ||
                Mathf.Abs(face.normal.y) > .35f) return default;
            return new Candidate(solid.transform, face.point, face.normal, normal, face.distance, gesture, height);
        }

        private readonly struct Candidate
        {
            internal readonly Transform Source;
            internal readonly Vector3 Point, Normal, Support;
            internal readonly float Distance, Height, Curl;
            internal readonly SurfaceGesture Gesture;
            internal bool Valid => Gesture != SurfaceGesture.None;
            internal bool Rail => Gesture == SurfaceGesture.Rail;
            internal Candidate(Transform source, Vector3 point, Vector3 normal, Vector3 support, float distance,
                SurfaceGesture gesture, float height = 0f, float curl = 0f)
            {
                Source = source;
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
            private Vector3 followThrough, sourcePosition;
            private Quaternion sourceRotation;
            private bool stable;
            private float progress, intensity;
            internal Vector3 Support { get; private set; }
            internal bool Active => progress > 0f;
            internal bool Front => Active && target.Gesture == SurfaceGesture.Brace;

            internal float Load(in PlayerWallReachPose pose, bool palmTouching)
            {
                if (!stable || !palmTouching || pose.Weight < .90f || pose.Pressure <= 0f) return 0;
                // Fractions of travel impulse absorbed along the contact normal.
                float strength = pose.Gesture switch
                {
                    SurfaceGesture.Rail => pose.Curl > 0 ? .70f : .76f,
                    SurfaceGesture.Brush when pose.Pressure < .5f => Mathf.Lerp(.13f, .31f, Mathf.InverseLerp(.1f, .32f, pose.Pressure)),
                    _ => .56f
                };
                return strength * Mathf.InverseLerp(.74f, .51f, target.Distance);
            }

            internal PlayerWallReachPose Advance(Candidate next, bool right, bool free,
                bool keep, float still, float speed, Vector3 travelDelta, float dt, float level, bool tipped)
            {
                if (!free) { this = default; return default; }
                bool same = Active && next.Valid && next.Source == target.Source;
                // A swinging leaf or a vehicle pulling away cannot take weight.
                // Reject people once on acquisition, without walking parents per tick.
                if (next.Valid && !same && (next.Source.GetComponentInParent<DefaultNpcAppearance>() ||
                    next.Source.GetComponentInParent<CityPedestrianActor>())) next = default;
                bool continuous = !Active || same && Vector3.Dot(next.Normal, target.Normal) > .78f &&
                    (next.Point - target.Point).sqrMagnitude < .16f &&
                    (next.Source.position - sourcePosition).sqrMagnitude < .000001f &&
                    Quaternion.Dot(next.Source.rotation, sourceRotation) > .999999f;
                bool hold = next.Valid && continuous && (keep || Active && still < .70f);
                stable = hold && same;
                Support = hold ? next.Support : default;
                if (hold)
                {
                    // Anchor a loaded palm. While walking, slide only along the
                    // surface. Never drag a fixed hand round a corner or across a gap.
                    sourcePosition = next.Source.position;
                    sourceRotation = next.Source.rotation;
                    if (!Active || keep && still < .03f || progress < .93f ||
                        (next.Point - target.Point).sqrMagnitude > .0225f || next.Gesture != target.Gesture) target = next;
                    followThrough = default;
                    intensity = Mathf.Max(intensity, Mathf.InverseLerp(1.75f, 4.5f, speed));
                }
                else if (Active)
                {
                    // Beyond the end of a rail the wrist follows the stride.
                    // Leaving it behind the shoulder would flip the elbow up.
                    followThrough += Vector3.ProjectOnPlane(travelDelta, target.Support);
                }
                bool fast = tipped || target.Gesture is SurfaceGesture.Brace or SurfaceGesture.Catch;
                float duration = hold ? tipped ? .10f : fast ? .145f : .36f : fast ? .30f : .38f;
                float goal = hold ? Mathf.InverseLerp(1.55f, fast ? .53f : .61f, next.Distance) : 0f;
                progress = Mathf.MoveTowards(progress, goal, dt / duration);
                if (!Active) { this = default; return default; }
                float weight = Mathf.SmoothStep(0f, 1f, progress);
                float pressure = target.Gesture switch
                {
                    SurfaceGesture.Catch => 1f,
                    SurfaceGesture.Brace => .55f + .45f * intensity,
                    SurfaceGesture.Rail => .52f,
                    _ => tipped && level > .6f ? .65f : Mathf.Lerp(.20f, .46f, AlcoholMotion.Smooth(.2f, .8f, level))
                };
                return new PlayerWallReachPose(right, target.Point + followThrough, target.Normal, weight,
                    target.Gesture, pressure * weight * Mathf.InverseLerp(.74f, .45f, target.Distance), target.Curl);
            }
        }
    }
}
