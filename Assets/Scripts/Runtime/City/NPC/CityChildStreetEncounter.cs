using UnityEngine;

namespace BarPromenade
{
    internal struct CityChildStreetEncounter
    {
        internal bool Fleeing { get; private set; }
        internal float Pace { get; private set; }

        internal float NoticeRadius(bool strong) => (strong ? 4.5f : 3f) + (Fleeing ? 2f : 0f);

        internal void Notice(bool strong, bool visible)
        {
            Fleeing = visible;
            Pace = strong ? 2.65f : 1.85f;
        }

        internal static int EscapeDirection(Vector3 axis, Vector3 away, int direction)
        {
            // Keep the existing direction on a perpendicular approach.
            float along = Vector3.Dot(axis, away);
            return Mathf.Abs(along) < .18f ? direction : along > 0f ? 1 : -1;
        }
    }
}
