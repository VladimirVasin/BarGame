using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade.Tests.Infrastructure
{
    /// <summary>Metres. Each call checks one independent load path, never an object's aggregate bottom.</summary>
    public sealed class LocationIntegrity
    {
        public const float Foot = .005f;
        public const float Joint = .003f;
        public const float Floor = .01f;
        public const float Proxy = .05f;

        private readonly RaycastHit[] contacts = new RaycastHit[16];
        private readonly List<string> issues = new List<string>();
        public IReadOnlyList<string> Issues => issues;
        public int Samples { get; private set; }

        public void Check(bool valid, string id, Vector3 at, string reason)
        {
            Samples++;
            if (!valid)
                issues.Add(id + " " + at.ToString("F4") + " " + reason);
        }

        public void Offset(string id, Vector3 at, float metres, float tolerance)
        {
            Samples++;
            if (!(Mathf.Abs(metres) <= tolerance))
                issues.Add(FormattableString.Invariant($"{id} {at:F4} offset={metres * 1000:F2} mm, limit={tolerance * 1000:F2} mm"));
        }

        // The caller supplies the actual storey, surface family and (for a mount) outward normal.
        // A roof, another storey, a trigger or the object itself cannot substitute for the support.
        public bool Surface(Vector3 at, Vector3 outward, float range, Predicate<Collider> accept, out RaycastHit best)
        {
            best = default;
            var ray = new Ray(at + outward * range, -outward);
            int count = Physics.RaycastNonAlloc(ray, contacts, 2 * range, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = contacts;
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, 2 * range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float error = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                float distance = Mathf.Abs(hit.distance - range);
                if (distance >= error || Vector3.Dot(hit.normal, outward) < .65f || !accept(hit.collider)) continue;
                best = hit;
                error = distance;
            }
            return best.collider != null;
        }

        public void Support(string id, Vector3 at, Vector3 outward, Predicate<Collider> accept,
            float tolerance = Foot, float range = .18f)
        {
            if (Surface(at, outward, range, accept, out RaycastHit hit))
                Offset(id, at, Vector3.Dot(at - hit.point, outward), tolerance);
            else
                Check(false, id, at, "missing support");
        }

        // For box-shaped solids only. Both faces matter, including a shifted proxy with equal size.
        public void Box(string id, Bounds visible, Bounds solid)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                Offset(id + " min" + axis, visible.min, solid.min[axis] - visible.min[axis], Proxy);
                Offset(id + " max" + axis, visible.max, solid.max[axis] - visible.max[axis], Proxy);
            }
        }
    }
}
