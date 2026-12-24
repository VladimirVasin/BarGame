using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal sealed class CityBroadcastAcoustics
    {
        internal readonly struct Horn
        {
            internal readonly Vector3 Mouth, Axis;
            internal readonly bool Industrial;

            internal readonly Vector2Int? Cell;

            internal Horn(Vector3 mouth, Vector3 forward, bool industrial, Vector2Int? cell = null)
            {
                Cell = cell;
                Mouth = mouth;
                Axis = (forward - .19f * Vector3.up).normalized;
                Industrial = industrial;
            }

            internal float Beam(Vector3 ray) =>
                Mathf.Lerp(.24f, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.65f, .83f,
                    Vector3.Dot(Axis, ray.normalized))));
        }

        internal readonly struct Path
        {
            internal readonly Vector3 Point;
            internal readonly float Gain, Cutoff, Distance;
            internal readonly int Id;
            internal float Delay => Distance / 343f;
            internal Path(int id, Vector3 point, float distance, float gain, float cutoff)
            {
                Id = id;
                Point = point;
                Distance = distance;
                Gain = gain;
                Cutoff = cutoff;
            }
        }

        private readonly struct Wall
        {
            internal readonly Vector3 Start, Normal, Along;
            internal readonly float Width, Height;
            internal Wall(Vector2 a, Vector2 b, BuildingLot lot)
            {
                Start = new Vector3(a.x, lot.Center.y, a.y);
                Width = (b - a).magnitude;
                Along = new Vector3(b.x - a.x, 0, b.y - a.y).normalized;
                Normal = new Vector3(Along.z, 0, -Along.x);
                Height = lot.Height;
            }

            // Image source in the vertical facade plane. Reject the back of the wall,
            // extensions beyond a corner, grazing hits, and paths above the roof.
            internal bool Reflect(Vector3 mouth, Vector3 ear, out Vector3 point)
            {
                point = default;
                float a = Vector3.Dot(mouth - Start, Normal);
                float b = Vector3.Dot(ear - Start, Normal);
                if (a < 2 || b < .6f || a > 62 || b > 62) return false;
                var image = mouth - Normal * (2 * a);
                var hit = Vector3.Lerp(image, ear, a / (a + b));
                float u = Vector3.Dot(hit - Start, Along);
                if (u < .15f || u > Width - .15f || hit.y < Start.y || hit.y > Start.y + Height)
                    return false;
                point = hit + .12f * Normal;
                return true;
            }
        }

        internal readonly List<Horn> Horns = new();
        private readonly List<Wall> walls = new();
        private readonly CitySoundOcclusion.Geometry geometry;
        private readonly CityParkPlan park;
        private readonly Rect port;
        // Three direct arrivals, two first-order reflections, one diffuse return.
        internal readonly Path[] Paths = new Path[6];
        internal float Decay { get; private set; }

        internal CityBroadcastAcoustics(CityLayout layout, List<BuildingLot> lots,
            CitySoundOcclusion.Geometry geometry, CityPortPlan harbour)
        {
            this.geometry = geometry;
            park = layout.Park;
            if (harbour != null) port = harbour.LandBounds;
            foreach (var site in CityWatchPlan.ForLayout(layout).Towers)
            {
                if (!CityWatchKit.TowerHorn(site)) continue;
                Vector3 back = site.Facing * Vector3.back;
                Horns.Add(new Horn(site.Position + site.Facing * CityWatchKit.TowerPlate + back * .728f,
                    back, false));
            }
            foreach (var lot in lots)
            {
                if (!lot.HasBuilding) continue;
                if (lot.IsOrdinaryBuilding && CityWatchKit.HasHorn(lot.Cell))
                {
                    var registry = CityBuildingPrototypeWorldBuilder.GetSourceRegistry(lot);
                    var pose = CityBuildingPrototypePlacement.ResolveCityPose(lot, registry);
                    foreach (var face in registry.FacadeAttachments)
                    {
                        if (face.Side != "Right") continue;
                        Vector3 outward = pose.Rotation * Vector3.right;
                        Horns.Add(new Horn(pose.TransformPoint(CityWatchKit.HornMount(lot.Cell, face.LocalBounds, out _)) +
                            outward * .728f, outward, lot.District == CityDistrictKind.Industrial, lot.Cell));
                        break;
                    }
                }
                foreach (var polygon in lot.CreateCollisionPolygons())
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        var wall = new Wall(polygon[i], polygon[(i + 1) % polygon.Length], lot);
                        if (wall.Width >= 3f) walls.Add(wall);
                    }
            }
        }

        internal static float Attenuation(float distance) =>
            .88f * Mathf.InverseLerp(120, 65, distance) / (1f + Mathf.Pow(distance / 21f, 1.6f));

        internal void Sample(Vector3 ear)
        {
            System.Array.Clear(Paths, 0, Paths.Length);
            float wash = 0;
            for (int i = 0; i < Horns.Count; i++)
            {
                Horn h = Horns[i];
                Vector3 ray = ear - h.Mouth;
                if (ray.sqrMagnitude >= 120 * 120) continue;
                float d = ray.magnitude;
                var path = geometry.Evaluate(h.Mouth, ear);
                float gain = Attenuation(d);
                float axis = h.Beam(ray);
                wash += gain * Mathf.Sqrt(path.VolumeMultiplier);
                float tone = Mathf.Lerp(4600, 1150, Mathf.InverseLerp(12, 105, d)) * (.55f + .45f * axis);
                Rank(new Path(i, h.Mouth, d, gain * axis * path.VolumeMultiplier,
                    Mathf.Min(tone, path.MaximumCutoffFrequency)), 0, 3);
            }
            var primary = Paths[0];
            if (primary.Gain <= 0) return;
            var horn = Horns[primary.Id];
            int nearby = 0;
            for (int i = 0; i < walls.Count; i++)
            {
                Wall wall = walls[i];
                if ((ear - wall.Start).sqrMagnitude < 22 * 22) nearby++;
                if (!wall.Reflect(horn.Mouth, ear, out var point)) continue;
                Vector3 leg = point - horn.Mouth;
                float d = leg.magnitude + Vector3.Distance(point, ear);
                if (d < primary.Distance + 3.4f || d > 117) continue;
                float gain = .46f * Attenuation(d) * horn.Beam(leg) * Mathf.Clamp01(wall.Width / 8);
                if (gain <= Paths[4].Gain || geometry.Evaluate(horn.Mouth, point).IsOccluded ||
                    geometry.Evaluate(point, ear).IsOccluded) continue;
                Rank(new Path(100 + i, point, d, gain, Mathf.Lerp(3100, 1250, d / 120f)), 3, 5);
            }
            Vector2 xz = new(ear.x, ear.z);
            bool green = false;
            if (park != null)
                for (int i = 0; i < park.Regions.Count; i++)
                    if (park.Regions[i].WalkableBounds.Contains(xz)) { green = true; break; }
            Decay = ear.z < -180 ? 4.5f : green ? 1.35f : port.Contains(xz) ? 2.45f :
                horn.Industrial ? 3.95f : nearby >= 14 ? 3.65f : nearby >= 7 ? 2.95f : 2.15f;
            Paths[5] = new Path(-1, primary.Point, primary.Distance,
                Mathf.Min(.32f, wash * (green ? .18f : .34f)), 2700);
        }

        private void Rank(Path path, int first, int end)
        {
            for (int i = first; i < end; i++)
                if (path.Gain > Paths[i].Gain)
                    (path, Paths[i]) = (Paths[i], path);
        }
    }
}
