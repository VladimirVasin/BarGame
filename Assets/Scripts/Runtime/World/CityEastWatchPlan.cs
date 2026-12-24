using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Follow only the public face from the last dry bank to the spur.
    /// The return behind the yard and the submerged bays are not another frontage.</summary>
    internal sealed class CityEastWatchPlan
    {
        internal const int Count = 7;
        internal const float Reach = 70f;
        internal const float Acquire = 6f, Release = 10f;
        internal readonly struct Station
        {
            internal readonly Vector3 Base;
            internal readonly Quaternion Facing;
            internal readonly float Period, Phase;
            internal Station(Vector3 foot, Vector3 direction, int index)
            {
                Base = foot;
                Facing = Quaternion.LookRotation(direction);
                Period = 42f + index * 5 % 9;
                Phase = Mathf.Repeat(.19f + index * .382f, 1f);
            }

            // Sample in seconds, with a soft stop at each end and a shorter
            // return arc. No per-frame random walk or synchronized reversals.
            internal Vector3 Sweep(float seconds)
            {
                float t = (seconds / Period + Phase) * (2f * Mathf.PI);
                // Slow the pass under the tower, where a metre on the ground
                // takes much more pan than it does at either end of the patrol.
                float s = Mathf.Sin(t);
                float along = s * (.26f + .74f * s * s);
                return Facing * new Vector3(46f * along, -10.77f,
                    11f + 3f * Mathf.Cos(t) + 1.5f * Mathf.Sin(t * 2f));
            }
        }

        internal readonly Station[] Stations = new Station[Count];
        // Used by both the grass scatter and the authored border weeds.
        internal readonly Rect[] ClearGround = new Rect[Count + 1];
        private readonly Vector2 shore, corner, post, bend, end;
        private readonly float front;

        internal CityEastWatchPlan(CityEastExitPlan exit)
        {
            front = exit.CheckpointPosition.x;
            float north = exit.NorthYardBounds.yMax, south = exit.YardBounds.yMin;
            float rear = exit.InlandClosedBounds.xMin + CityEastExitPlan.FenceThickness * .5f;
            float ground = exit.CheckpointPosition.y - CityEastExitPlan.RoadSurfaceLift;
            shore = new Vector2(exit.ShoreFootprint.xMax, north);
            corner = new Vector2(front, north);
            post = new Vector2(front, south);
            bend = new Vector2(rear, south);
            end = new Vector2(rear, exit.InlandClosedBounds.yMin + CityEastExitPlan.MountainEmbedLength);

            const float arm = 3.45f;
            Add(0, new Vector2(exit.NorthYardBounds.xMax - 7f, north - arm), Vector3.forward);
            // Leave the spoil banks, shed entrance and its approach trace open.
            Add(1, new Vector2(front + arm, north - 25f), Vector3.left);
            Add(2, new Vector2(front + arm, north - 68f), Vector3.left);
            Add(3, new Vector2(front + arm, exit.CheckpointPosition.z + 84f), Vector3.left);
            Add(4, new Vector2(front + arm, exit.CheckpointPosition.z + 26f), Vector3.left);
            // Before the mainland road curves south. The old corner lies on its shoulder.
            Add(5, new Vector2(front + 10f, south + 4f), Vector3.back);
            // The last pad is keyed into the outside of the cemetery wall.
            Add(6, new Vector2(rear + arm, end.y + 39f), Vector3.left, ground);

            ClearGround[Count] = new Rect(exit.BoothPosition.x - 4f, exit.BoothPosition.z - 4.2f, 8f, 8.4f);

            void Add(int index, Vector2 foot, Vector3 facing, float? level = null)
            {
                Vector3 position = new Vector3(foot.x, level ?? exit.SampleGroundTop(foot), foot.y);
                if (!exit.ClosedGroundBounds.Contains(foot) && !exit.InlandClosedBounds.Contains(foot))
                    throw new InvalidOperationException("East watch must stand outside the public wall.");
                Stations[index] = new Station(position, facing, index);
                ClearGround[index] = new Rect(foot.x - 4.6f, foot.y - 4.6f, 9.2f, 9.2f);
            }
        }

        internal float DistanceSquared(Vector3 hero)
        {
            if (hero.x < front - Release) return float.PositiveInfinity;
            var p = new Vector2(hero.x, hero.z);
            return Mathf.Min(Mathf.Min(Segment(shore, corner), Segment(corner, post)),
                Mathf.Min(Segment(post, bend), Segment(bend, end)));

            float Segment(Vector2 a, Vector2 b)
            {
                Vector2 d = b - a;
                float fraction = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                return (p - (a + d * fraction)).sqrMagnitude;
            }
        }
    }
}
