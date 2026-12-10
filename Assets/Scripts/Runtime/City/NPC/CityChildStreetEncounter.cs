using UnityEngine;

namespace BarPromenade
{
    // A child keeps the street route. Only a predicted meeting on that route
    // can change its pace; the playground owns the whole visit through return.
    internal struct CityChildStreetEncounter
    {
        internal readonly struct Path
        {
            internal readonly Vector3 Forward;
            internal readonly float Speed;
            internal readonly bool CanWait, Narrow;

            internal Path(Vector3 forward, float speed, bool canWait, bool narrow)
            {
                Forward = forward;
                Speed = speed;
                CanWait = canWait;
                Narrow = narrow;
            }

            internal bool MeetsHero(Vector3 gap, Vector3 heroVelocity, bool strong, bool waiting)
            {
                float range = strong ? 3f : 2f;
                if (gap.sqrMagnitude > range * range) return false;
                float along = Vector3.Dot(gap, Forward);
                // Hold until the two shoulders have cleared on a close pass.
                if (along <= 0f) return waiting && along > -.55f && gap.sqrMagnitude < .75f * .75f;
                Vector3 relative = heroVelocity - Forward * Speed;
                relative.y = 0f;
                float closing = -Vector3.Dot(gap, relative);
                if (closing <= 0f) return false;
                float time = Mathf.Min(closing / Mathf.Max(.001f, relative.sqrMagnitude), 4f);
                return (gap + relative * time).sqrMagnitude <= .83f * .83f;
            }
        }

        private float age, waitingTime, stationaryTime;
        private bool yielded, strongLastStep;
        private int turnSide;
        internal bool WatchFeet => age < .55f;
        internal bool Waiting { get; private set; }
        internal float Pace { get; private set; }
        internal float Turn => Waiting ? turnSide * 13f : 0f;

        internal void Advance(Path path, Vector3 gap, Vector3 heroVelocity, bool strong, float delta)
        {
            if (turnSide == 0)
                turnSide = Vector3.Dot(gap, Vector3.Cross(Vector3.up, path.Forward)) >= 0f ? -1 : 1;
            age += delta;
            if (strong != strongLastStep)
            {
                yielded = false;
                stationaryTime = waitingTime = 0f;
                strongLastStep = strong;
            }
            bool prepare = path.CanWait && !yielded && (strong || path.Narrow);
            Waiting = prepare && age >= .28f;
            if (Waiting)
            {
                waitingTime += delta;
                stationaryTime = heroVelocity.sqrMagnitude < .25f * .25f ? stationaryTime + delta : 0f;
                // If the hero stays in the opening, use the ordinary walkable
                // shoulder. A moving hero gets the passage until the tracks clear.
                if (strong ? stationaryTime >= .85f : waitingTime >= .3f)
                {
                    yielded = true;
                    Waiting = false;
                }
            }
            Pace = Waiting ? 0f : prepare && !yielded ? .65f : 1f;
        }
    }
}
