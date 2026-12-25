using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// One driveable centreline per district ring, shared by both buses, their
    /// forecasts, the timetable and the sedans. Keep the survey's station numbers
    /// so stops, conflict zones and restored phases still refer to the same place.
    /// </summary>
    internal static class CityBusMotionPath
    {
        private const float Spacing = .25f;

        internal static IReadOnlyList<CityBusRouteLink> Build(CityBusPlan route)
        {
            var links = new CityBusRouteLink[route.Links.Count];
            for (int i = 0; i < links.Length; i++) links[i] = route.Links[i];
            int count = 0;
            foreach (int index in route.OrderedLinkIndices) count += Steps(links[index]);
            if (count == 0) return route.Links;

            // Sample the entire closed ring before filtering. A junction and the
            // approach on either side must share exactly one pose at their seam.
            var lane = new Vector3[count];
            int start = 0;
            foreach (int index in route.OrderedLinkIndices)
            {
                var link = route.Links[index];
                int steps = Steps(link);
                Trace(link, lane, start, steps);
                start += steps;
            }

            int axle = Mathf.RoundToInt(route.Vehicle.Wheelbase * .5f / Spacing);
            var centres = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                // A short symmetric filter eases curvature changes without lag.
                centres[i] = (At(lane, i - 2) + 2f * lane[i] + At(lane, i + 2)) * .25f;
                // Spread short paving steps over the contact area of the vehicle.
                const int radius = 7;
                float height = 0f;
                for (int j = 1 - radius; j < radius; j++)
                    height += At(lane, i + j).y * (radius - Mathf.Abs(j));
                centres[i].y = height / (radius * radius);
            }

            start = 0;
            foreach (int index in route.OrderedLinkIndices)
            {
                var link = route.Links[index];
                int steps = Steps(link);
                var samples = new CityBusPathSample[steps + 1];
                for (int j = 0; j <= steps; j++)
                {
                    int i = start + j;
                    // A road lip seen by one tyre must not pitch the entire cabin
                    // to the instantaneous slope of a ten-centimetre segment.
                    Vector3 span = At(centres, i + axle) - At(centres, i - axle);
                    Vector3 heading = PlanarHeading(At(centres, i + 3) - At(centres, i - 3), span);
                    heading.y = span.y / route.Vehicle.Wheelbase;
                    samples[j] = new CityBusPathSample(At(centres, i), heading.normalized,
                        link.Length * (j / (float)steps));
                }
                links[index] = link.WithMotion(samples);
                start += steps;
            }
            return Array.AsReadOnly(links);
        }

        // Blend the local direction with a longer symmetric chord. Yaw eases
        // into and out of bends without moving the lane or lagging behind a probe.
        internal static Vector3 PlanarHeading(Vector3 local, Vector3 wide)
        {
            local.y = wide.y = 0f;
            return (local.normalized + wide.normalized).normalized;
        }

        private static Vector3 At(Vector3[] points, int i) =>
            points[(i % points.Length + points.Length) % points.Length];

        private static int Steps(CityBusRouteLink link) =>
            Mathf.Max(1, Mathf.RoundToInt(link.Length / Spacing));

        private static void Trace(CityBusRouteLink link, Vector3[] lane, int start, int steps)
        {
            // A turn arc can begin half a metre behind its entry and finish
            // beyond its exit. Skip each out-and-back leg. Ease the lost travel
            // across the bend, with unit speed at both ends of the link.
            float entry = Retrace(link.Samples, 1);
            float exit = Retrace(link.Samples, -1);
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                float distance = link.Length * t + Mathf.SmoothStep(entry, -exit, t);
                CityBusActor.EvaluateLink(link, distance, out lane[start + i], out _);
            }
        }

        private static float Retrace(IReadOnlyList<CityBusPathSample> samples, int direction)
        {
            int end = direction > 0 ? 0 : samples.Count - 1;
            int i = end;
            while (i + direction >= 0 && i + direction < samples.Count &&
                Vector3.Dot(samples[i + direction].Position - samples[i].Position,
                    samples[i].Forward) * direction < 0f)
                i += direction;
            return 2f * Mathf.Abs(samples[i].Distance - samples[end].Distance);
        }
    }
}
