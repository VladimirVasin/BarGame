using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityRainContactField
    {
        private const int WalkerDripBudget = 12;
        internal CityAmbientPedestrians Walkers { get; set; }

        // A batch's coarse occlusion bounds can span an entire open quay.
        // Only a real overhead face can close the umbrella. Registered rain
        // volumes also work before their visual mesh is in the contact cache.
        internal bool CoversWalker(Ray ray)
        {
            const float reach = 2.55f;
            var roofs = rain.LocalShelters;
            for (int i = 0; i < roofs.Count; i++)
            {
                var roof = roofs[i];
                if (roof && roof.bounds.IntersectRay(ray, out float distance) && distance < reach &&
                    roof.Raycast(ray, out _, reach)) return true;
            }
            return !dirty && hasFocus && surfaces != null && surfaces.TraceStatic(ray, reach, out var hit) &&
                (hit.Kind is CityRainSurfaceKind.Stone or CityRainSurfaceKind.Metal or CityRainSurfaceKind.Timber
                    or CityRainSurfaceKind.Glass) &&
                hit.Point.y > ray.origin.y + .22f && Mathf.Abs(hit.Normal.y) > .55f;
        }

        private void DrawWalkerDrips(Vector3 eye)
        {
            if (!Walkers || !Walkers.isActiveAndEnabled || rain.Intensity <= .48f) return;
            int remaining = WalkerDripBudget;
            int slots = Walkers.DripSlots;
            for (int i = 0; i < slots && remaining > 0; ++i)
            {
                var body = Walkers.DripBody(i);
                if (!body || !body.isActiveAndEnabled || (body.transform.position-eye).sqrMagnitude > 100f ||
                    !body.StreetDrip(out var start, out float offset)) continue;
                float age = Mathf.Repeat(Time.time * 1.64f + offset, 1f);
                if (age > .77f) continue;
                float height = Mathf.Min(.73f, start.y - body.transform.position.y - .08f);
                if (height < .1f) continue;
                float t = age / .77f;
                Vector3 tip = start - Vector3.up * (height*t*t);
                Streak(tip, Vector3.down, .012f+.033f*t, .012f, eye, FallingTint, 1f-t*t);
                --remaining;
            }
        }
    }
}
