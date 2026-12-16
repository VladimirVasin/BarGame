using UnityEngine;

namespace BarPromenade
{
    internal static class BlackoutStreetGround
    {
        internal const float MaximumRadius = 80f;

        // Sample an annulus around the first street position, never around the last jump.
        // The map supplies topology. Live probes reject traffic lanes, occupied ground,
        // ledges and platforms too small for a sideways fall and a supported rise.
        internal static bool TryChoose(ICityMapTeleportGround ground, System.Random random,
            Vector3 origin, Vector3 current, out Vector3 landing, Vector3 preferredSky = default)
        {
            landing = default;
            bool hasFallback = false;
            if (ground == null) return false;
            float angle = (float)random.NextDouble() * 2f * Mathf.PI;
            for (int i = 0; i < 24; i++, angle += 2.399963f)
            {
                float radius = Mathf.Lerp(15f, MaximumRadius, (float)random.NextDouble());
                Vector2 probe = new Vector2(origin.x + Mathf.Cos(angle) * radius, origin.z + Mathf.Sin(angle) * radius);
                if (!ground.TryResolveStandingPosition(probe, out Vector3 point)) continue;
                Vector2 offset = new Vector2(point.x - origin.x, point.z - origin.z);
                if (offset.sqrMagnitude < 225f || offset.sqrMagnitude > MaximumRadius * MaximumRadius ||
                    (point - current).sqrMagnitude < 36f || !HasSpace(point)) continue;
                if (preferredSky.sqrMagnitude > .5f && Physics.Raycast(point + Vector3.up * 1.6f,
                    preferredSky, 120f, layerMask: Physics.DefaultRaycastLayers, queryTriggerInteraction: QueryTriggerInteraction.Ignore))
                {
                    if (!hasFallback) landing = point;
                    hasFallback = true;
                    continue;
                }
                landing = point;
                return true;
            }
            return hasFallback;
        }

        private static bool HasSpace(Vector3 root)
        {
            const int mask = Physics.DefaultRaycastLayers & ~(1 << FootProbeSurface.LayerIndex);
            const float reach = 1.05f;
            // Cast from just above the predicted support, so an overpass never wins a lower dock.
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = i switch
                {
                    1 => Vector3.right * reach, 2 => Vector3.left * reach,
                    3 => Vector3.forward * reach, 4 => Vector3.back * reach, _ => Vector3.zero
                };
                if (!Physics.Raycast(root + offset + Vector3.up * .4f, Vector3.down, out RaycastHit hit,
                    .74f, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < .96f ||
                    Mathf.Abs(hit.point.y + PlayerFactory.GroundedRootOffset - root.y) > .15f ||
                    hit.collider.GetComponentInParent<CityTrafficRoadSurface>() != null) return false;
            }
            return !Physics.CheckBox(root + Vector3.up * 1.01f, new Vector3(reach, .87f, reach),
                Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
