using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // One entry per fixed source, including lights spanning several cells.
    // The union of the actual reach of all members bounds each cell, so a
    // source outside the camera can still illuminate a visible receiver.
    internal sealed class CityLightGrid
    {
        private const float CellSize = 16f;
        private sealed class Cell
        {
            internal Bounds Bounds;
            internal readonly List<int> Sources = new();
        }

        private readonly Dictionary<Vector2Int, int> slots = new();
        private readonly List<Cell> cells = new();

        internal void Clear() => slots.Clear();

        internal void Add(int index, Vector3 anchor, Bounds reach)
        {
            var key = new Vector2Int(Mathf.FloorToInt(anchor.x / CellSize), Mathf.FloorToInt(anchor.z / CellSize));
            if (!slots.TryGetValue(key, out int slot))
            {
                slot = slots.Count;
                slots.Add(key, slot);
                if (slot == cells.Count) cells.Add(new Cell());
                cells[slot].Bounds = reach;
                cells[slot].Sources.Clear();
            }
            else cells[slot].Bounds.Encapsulate(reach);
            cells[slot].Sources.Add(index);
        }

        internal int Collect(Plane[] frustum, int[] indices, int start)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Cell cell = cells[i];
                if (!GeometryUtility.TestPlanesAABB(frustum, cell.Bounds)) continue;
                cell.Sources.CopyTo(indices, start);
                start += cell.Sources.Count;
            }
            return start;
        }

        internal int Collect(Vector3 eye, float range, int[] indices, int start)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Cell cell = cells[i];
                if (cell.Bounds.SqrDistance(eye) > range * range) continue;
                cell.Sources.CopyTo(indices, start);
                start += cell.Sources.Count;
            }
            return start;
        }
    }

    // Bounds of a sphere clipped by the outer spot cone. Evaluate the support
    // along each signed world axis once. No dependence on the current player,
    // day/night multiplier, shadow strength or presence of a moving receiver.
    internal readonly struct CityFixedLight
    {
        private const float Margin = .08f;
        internal readonly Vector3 Position;
        internal readonly float Range;
        internal readonly Bounds Receivers;
        private readonly Vector3 axis;
        private readonly float cosine, sine;

        internal CityFixedLight(Vector3 position, Vector3 forward, float range, float spotAngle)
        {
            Position = position;
            Range = range;
            axis = forward;
            float angle = spotAngle * .5f * Mathf.Deg2Rad;
            cosine = Mathf.Cos(angle);
            sine = Mathf.Sin(angle);
            if (spotAngle <= 0f)
            {
                Receivers = new Bounds(position, Vector3.one * (2f * (range + Margin)));
                return;
            }
            var positive = new Vector3(Support(axis.x, cosine, sine), Support(axis.y, cosine, sine),
                Support(axis.z, cosine, sine));
            var negative = new Vector3(Support(-axis.x, cosine, sine), Support(-axis.y, cosine, sine),
                Support(-axis.z, cosine, sine));
            Receivers = new Bounds(position + (positive - negative) * (.5f * range),
                (positive + negative) * range + Vector3.one * (2f * Margin));
        }

        private static float Support(float dot, float cosine, float sine)
        {
            if (dot >= cosine) return 1f;
            return Mathf.Max(0f, dot * cosine + Mathf.Sqrt(Mathf.Max(0f, 1f - dot * dot)) * sine);
        }

        internal enum Visibility { Offscreen, MissedCone, PotentialReceiver }

        // A light can be safely excluded only if its entire volume misses
        // the view. The fixture itself need not be on screen.
        internal Visibility Classify(Plane[] frustum)
        {
            bool missedCone = false;
            for (int i = 0; i < frustum.Length; i++)
            {
                Plane plane = frustum[i];
                float distance = plane.GetDistanceToPoint(Position) + Margin;
                if (distance >= 0f) continue;
                if (distance < -Range) return Visibility.Offscreen;
                if (sine > 0f && distance + Range * Support(Vector3.Dot(plane.normal, axis), cosine, sine) < 0f)
                    missedCone = true;
            }
            return missedCone ? Visibility.MissedCone : Visibility.PotentialReceiver;
        }
    }
}
