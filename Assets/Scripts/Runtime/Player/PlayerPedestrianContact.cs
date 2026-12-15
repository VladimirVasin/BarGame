using System.Collections.Generic;
using UnityEngine;
using Walker = BarPromenade.CityPedestrianPersonalSpaceController.Walker;

namespace BarPromenade
{
    // Per motor, with the existing route, ambient and guest pools as the
    // broad phase. The hero never takes ownership of another actor's root.
    internal sealed class PlayerPedestrianContact
    {
        internal CityPedestrianPersonalSpaceController Street;
        internal BarCrowdController Bar;
        internal bool Bound => Street != null || Bar;
        private readonly List<Neighbour> nearby = new(12);
        private Neighbour focus;
        private Neighbour lastTouch;
        private int side;
        private bool changedSide, touched;
        private float peak, pause, steer, release, contactTime;
        private Vector3 origin, right, heading;
        private float radius;

        internal float Weight { get; private set; }
        internal float Impact { get; private set; }
        internal float Step { get; private set; }
        internal float Tuck { get; private set; }
        internal float Reach { get; private set; }
        internal float Look { get; private set; }
        internal bool Tight { get; private set; }
        internal bool RightHand => side < 0;
        internal CityPedestrianPresentation Partner => focus.Walker.Body;
        internal Transform Elbow { get; private set; }
        internal int Contacts { get; private set; }

        private readonly struct Neighbour
        {
            internal readonly Walker Walker;
            internal readonly Vector3 Position, Velocity;
            internal readonly float Clearance;
            internal readonly bool CanTouch;
            internal Neighbour(Walker walker, Vector3 position, Vector3 velocity, float clearance, bool canTouch)
            {
                Walker = walker;
                Position = position;
                Velocity = velocity;
                Clearance = clearance;
                CanTouch = canTouch;
            }
            internal bool Same(in Neighbour other) => Walker.Body == other.Walker.Body &&
                Walker.Generation == other.Walker.Generation;
        }

        internal void Clear()
        {
            nearby.Clear();
            lastTouch = default;
            ResetFocus();
        }

        internal void Consider(Walker walker, float width, Vector3 velocity, bool canTouch)
        {
            Vector3 at = walker.Position;
            if (Mathf.Abs(at.y - origin.y) > .52f) return;
            at.y = origin.y;
            if ((at - origin).sqrMagnitude > 25f) return;
            velocity.y = 0f;
            nearby.Add(new Neighbour(walker, at, velocity, radius + width, canTouch));
        }

        // Forecast in the input frame so a sidestep does not immediately
        // cancel its own prediction. Only rotate requested forward motion.
        internal Vector3 Guide(CharacterController capsule, IWalkableArea area,
            Vector3 request, Vector3 velocity, float dt)
        {
            origin = capsule.transform.position;
            heading = capsule.transform.forward;
            right = capsule.transform.right;
            radius = capsule.radius;
            nearby.Clear();
            float speed = velocity.magnitude;
            float forward = Vector3.Dot(request, heading);
            if (forward > .01f || speed > .01f || Weight > 0f || lastTouch.Walker.Body)
            {
                Street?.CollectNeighbours(this, origin);
                if (Bar && Bar.isActiveAndEnabled) Bar.CollectNeighbours(this);
            }
            float drunk = Mathf.InverseLerp(20f, 92f, GameSessionState.IntoxicationLevel);
            float run = Mathf.InverseLerp(1.75f, 5.6f, Mathf.Max(speed, peak));
            float horizon = Mathf.Lerp(.78f, .61f, run) * (1f - .47f * drunk);
            float pace = Mathf.Max(speed, Mathf.Min(forward, 1.5f));
            int index = -1, previous = -1;
            float best = float.MaxValue;
            bool closeLeft = false, closeRight = false;
            bool stillNear = false;
            for (int i = 0; i < nearby.Count; ++i)
            {
                var person = nearby[i];
                Vector3 gap = person.Position - origin;
                if (person.Same(lastTouch) && gap.sqrMagnitude < 1.35f * 1.35f) stillNear = true;
                float z = Vector3.Dot(gap, heading);
                float x = Vector3.Dot(gap, right);
                bool same = person.Same(focus);
                if (same) previous = i;
                if (z < -.16f || z > 4.6f) continue;
                if (z < 1.1f && Mathf.Abs(x) < person.Clearance + .26f)
                {
                    closeLeft |= x < 0f;
                    closeRight |= x >= 0f;
                }
                Vector3 closing = heading * pace - person.Velocity;
                float time = Mathf.Clamp(Vector3.Dot(gap, closing) / Mathf.Max(.01f, closing.sqrMagnitude), 0f, horizon);
                float range = person.Clearance + (same ? .32f : .19f);
                if ((gap - closing * time).sqrMagnitude > range * range) continue;
                if (Vector3.Dot(gap, closing) <= 0f && !same) continue;
                float score = time + gap.sqrMagnitude * .021f - (same ? .26f : 0f);
                if (score < best) { index = i; best = score; }
            }

            if (!stillNear) lastTouch = default;
            if (side != 0 && previous < 0) ResetFocus();
            if (index < 0 || forward <= .01f && speed < .08f)
            {
                Fade(dt);
                return request;
            }
            var candidate = nearby[index];
            Vector3 offset = candidate.Position - origin;
            float distance = offset.magnitude;
            if (!candidate.Same(focus))
            {
                if (Weight > .12f) { Fade(dt); return request; }
                ResetFocus();
                float lateral = Vector3.Dot(offset + candidate.Velocity * Mathf.Min(best, .35f), right);
                float yielding = Vector3.Dot(candidate.Walker.Root.right, right) * candidate.Walker.Body.Pass.PassingSide;
                side = Mathf.Abs(lateral) > .09f ? (lateral > 0f ? -1 : 1) : yielding > .1f ? -1 : 1;
            }
            focus = candidate;
            if (focus.Same(lastTouch)) contactTime += dt;
            else contactTime = 0f;
            release = 0f;
            peak = Mathf.Max(speed, peak - dt * 2.5f);
            float along = Vector3.Dot(offset, heading);
            float remaining = distance - candidate.Clearance;
            float lateralRoom = -side * Vector3.Dot(offset, right);
            float anticipation = Mathf.InverseLerp(.18f + pace * horizon, .12f, remaining);
            Weight = Mathf.MoveTowards(Weight, Mathf.SmoothStep(.14f, 1f, anticipation), dt * (4.6f + run * 4f));
            Tight = closeLeft && closeRight;
            Look = Mathf.MoveTowards(Look, Mathf.Clamp(Vector3.SignedAngle(heading, offset, Vector3.up),
                -36f, 36f) * Weight, dt * 125f);
            float need = Mathf.Clamp01((candidate.Clearance + .065f - lateralRoom) / .60f);
            float width = Mathf.Lerp(.26f, .46f, run) * (1f - drunk * .34f);
            bool room = !Tight && need > .01f && Fits(side, width, area, index);
            if (!room && !Tight && !changedSide && !touched && lateralRoom < .14f &&
                along > candidate.Clearance && Fits(-side, width, area, index))
            {
                side = -side;
                changedSide = true;
                room = true;
            }
            float avoid = room && forward > .01f ? side * need * Mathf.SmoothStep(.28f, 1f, anticipation) *
                Mathf.InverseLerp(-.08f, .42f, along) * (1f - drunk * .48f) : 0f;
            steer = Mathf.MoveTowards(steer, avoid, dt * 5.4f);
            Step = steer * Mathf.Clamp01(speed / 1.2f);
            Tuck = Mathf.MoveTowards(Tuck, Mathf.InverseLerp(.78f + .68f * run, .12f, remaining), dt * (6f + run * 3f));
            // Raise the arm on approach, before the last sprint stride.
            // If the path stays blocked, release the sleeve even with W held.
            float palm = candidate.CanTouch && !Tight && along > -.03f
                ? Mathf.InverseLerp(.53f + .74f * run, .09f, remaining) *
                    Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.24f, .56f, contactTime)) : 0f;
            Reach = Mathf.MoveTowards(Reach, palm, dt * (palm > Reach ? 6f + run * 3f : 4.5f));
            if (!candidate.CanTouch || Reach <= 0f) Elbow = null;
            else if (!Elbow) Elbow = Partner.PassingElbow(origin - right * (.20f * side) + Vector3.up * 1.32f);
            Impact = Mathf.MoveTowards(Impact, 0f, dt * 2.25f);
            pause = Mathf.Max(0f, pause - dt);
            if (forward <= .01f) return request;
            float angle = Mathf.Lerp(33f, 25f, run) * steer;
            float brake = !room && need > .05f ? Mathf.InverseLerp(.10f, 1.35f, remaining) : 1f;
            float scale = Mathf.Lerp(.26f, 1f, brake) * (1f - Impact * .54f);
            return Quaternion.AngleAxis(angle, Vector3.up) * request * (pause > 0f ? 0f : scale);
        }

        private bool Fits(int sign, float width, IWalkableArea area, int skip)
        {
            Vector3 move = right * (sign * width) + heading * .46f;
            Vector3 to = origin + move;
            if (area != null && !area.Contains(to, radius) || Street != null && !Street.SafePassingStep(origin, to, radius))
                return false;
            for (int i = 0; i < nearby.Count; ++i)
            {
                if (i == skip) continue;
                var peer = nearby[i];
                Vector3 gap = to - peer.Position - peer.Velocity * .22f;
                if (gap.sqrMagnitude < peer.Clearance * peer.Clearance) return false;
            }
            return !Physics.CapsuleCast(origin + Vector3.up * .43f, origin + Vector3.up * 1.33f,
                radius, move.normalized, move.magnitude, CityPedestrianCollision.NonPedestrianMask,
                QueryTriggerInteraction.Ignore);
        }

        // Sweep against the current positions. Route actors retain their
        // native capsules. Ambient walkers have no physical player collider.
        internal Vector3 Limit(Vector3 start, Vector3 delta, bool slide = false)
        {
            if (nearby.Count == 0) return delta;
            float length2 = delta.sqrMagnitude;
            if (length2 < .00000001f) return delta;
            float fraction = 1f;
            Vector3 normal = default;
            foreach (var person in nearby)
            {
                Vector3 gap = person.Position - start;
                gap.y = 0f;
                float into = Vector3.Dot(gap, delta);
                if (into <= 0f) continue;
                float c = gap.sqrMagnitude - person.Clearance * person.Clearance;
                float disc = into * into - length2 * c;
                if (disc <= 0f) continue;
                float hit = Mathf.Max(0f, (into - Mathf.Sqrt(disc)) / length2);
                if (hit >= fraction) continue;
                fraction = hit;
                normal = (gap - delta * hit).normalized;
            }
            if (slide && fraction < 1f)
            {
                // Keep only tangential travel. Check the new direction
                // against the second neighbour as well, with no recursion.
                var tangent = Vector3.ProjectOnPlane(delta, normal);
                if (tangent.sqrMagnitude > length2 * .02f)
                    return Vector3.Lerp(delta, tangent, 1f - fraction);
            }
            return delta * fraction;
        }

        internal void Finish(Vector3 position, Vector3 incoming, PlayerBalanceController balance)
        {
            if (!Partner || touched || release > 0f || Tight || focus.Same(lastTouch)) return;
            Vector3 gap = focus.Position - position;
            gap.y = 0f;
            float distance = gap.magnitude;
            if (distance > focus.Clearance + .095f || distance < .01f) return;
            float closing = Vector3.Dot(incoming - focus.Velocity, gap / distance);
            if (closing < .18f || incoming.sqrMagnitude < .045f) return;
            touched = true;
            lastTouch = focus;
            contactTime = 0f;
            ++Contacts;
            float force = Mathf.InverseLerp(.2f, 5.2f, Mathf.Max(closing, peak * .78f));
            float direct = Mathf.Clamp01(Vector3.Dot(heading, gap / distance));
            Impact = Mathf.Lerp(.17f, 1f, force) * Mathf.Lerp(.35f, 1f, direct);
            if (Impact > .56f) pause = .08f;
            if (focus.CanTouch) Street?.OnPassingContact(focus.Walker, -right * side, Impact);
            if (focus.CanTouch && balance && balance.Intoxication > .40f)
                balance.InjectPerturbation(new Vector2(side, -.48f) *
                    (Impact * Mathf.InverseLerp(.4f, 1f, balance.Intoxication) * .38f));
        }

        private void Fade(float dt)
        {
            release += dt;
            Step = Mathf.MoveTowards(Step, 0f, dt * 4f);
            Look = Mathf.MoveTowards(Look, 0f, dt * 130f);
            steer = Mathf.MoveTowards(steer, 0f, dt * 5f);
            Reach = Mathf.MoveTowards(Reach, 0f, dt * 5f);
            Tuck = Mathf.MoveTowards(Tuck, 0f, dt * 3.6f);
            Weight = Mathf.MoveTowards(Weight, 0f, dt * 3.6f);
            Impact = Mathf.MoveTowards(Impact, 0f, dt * 2.25f);
            if (release > .46f || Weight <= 0f && Reach <= 0f && !touched) ResetFocus();
        }

        private void ResetFocus()
        {
            focus = default;
            Elbow = null;
            side = 0;
            touched = Tight = changedSide = false;
            pause = steer = release = peak = Weight = Impact = Tuck = Look = Step = Reach = 0f;
        }
    }
}
