using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Only the stairwell's timber caps lack collision. Use their authored
    // spans without adding triggers to the stair, ragdoll or camera layers.
    internal sealed class StairwellHandrail : MonoBehaviour
    {
        private static readonly List<StairwellHandrail> active = new();
        private bool alongZ;
        internal static void Bind(Transform beam, bool alongZ)
        {
            beam.gameObject.AddComponent<StairwellHandrail>().alongZ = alongZ;
        }

        private void OnEnable() => active.Add(this);
        private void OnDisable() => active.Remove(this);

        internal static bool TryFind(Vector3 origin, Vector3 side, float range,
            out Vector3 top, out Vector3 normal, out Transform beam)
        {
            beam = null;
            top = normal = default;
            // A single loaded stairwell has six sloping runs and four landing caps.
            foreach (var rail in active)
            {
                Transform t = rail.transform;
                var axis = rail.alongZ ? Vector3.forward : Vector3.right;
                Vector3 a = t.TransformPoint((Vector3.up - axis) * .5f);
                Vector3 span = t.TransformVector(axis);
                Vector3 horizontal = Vector3.ProjectOnPlane(span, Vector3.up);
                if (horizontal.sqrMagnitude < .01f) continue;
                float u = Vector3.Dot(origin - a, horizontal) / horizontal.sqrMagnitude;
                if (u < 0f || u > 1f) continue;
                Vector3 point = a + span * u;
                float height = point.y - origin.y;
                float distance = Vector3.Dot(point - origin, side);
                if (distance < .25f || distance > range || height < .71f || height > 1.28f ||
                    Mathf.Abs(Vector3.Dot(horizontal.normalized, side)) > .42f) continue;
                range = distance;
                beam = t;
                top = point;
                normal = t.up;
            }
            return normal.y > 0f;
        }
    }
}
