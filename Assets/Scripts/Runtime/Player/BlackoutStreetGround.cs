using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    internal static class BlackoutStreetGround
    {
        internal const float MaximumRadius = 80f;
        private const int Mask = Physics.DefaultRaycastLayers & ~(1 << FootProbeSurface.LayerIndex);

        // In rooms use the same walkable area as the motor. A straight reach within
        // the current storey keeps a cut from bypassing a closed door or puzzle gate.
        internal static bool TryChooseIndoor(PlayerMotor motor, System.Random random, int batch,
            out Vector3 landing, out float yaw)
        {
            Vector3 here = motor.transform.position;
            Scene scene = motor.gameObject.scene;
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float far = batch < 2 ? 7f : 3.5f;
            float near = batch < 2 ? 1.65f : .9f;
            for (int i = 0; i < 24; i++, angle += 2.399963f)
            {
                float radius = Mathf.Lerp(near, far, (float)random.NextDouble());
                Vector3 point = here + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!Physics.Raycast(point + Vector3.up * .32f, Vector3.down, out var floor, .85f,
                        Mask, QueryTriggerInteraction.Ignore) || floor.collider.gameObject.scene != scene ||
                    floor.normal.y < .96f) continue;
                point = floor.point + Vector3.up * PlayerFactory.GroundedRootOffset;
                if (!motor.IsInteractionApproachSupported(point) ||
                    Physics.Linecast(here + Vector3.up * .72f, point + Vector3.up * .72f,
                        Mask, QueryTriggerInteraction.Ignore)) continue;

                // Fit the lying body lengthwise in narrow aisles, then retain this
                // facing when placing the rig. The camera can still turn independently.
                float heading = random.Next(4) * 90f;
                for (int axis = 0; axis < 2; axis++, heading += 90f)
                {
                    Quaternion rotation = Quaternion.Euler(0f, heading, 0f);
                    if (HasSpace(point, scene, rotation, .51f))
                    {
                        landing = point;
                        yaw = heading;
                        return true;
                    }
                }
            }
            landing = default;
            yaw = 0f;
            return false;
        }

        // Sample an annulus around the first street position, never around the last jump.
        // The map supplies topology. Live probes reject traffic lanes, occupied ground,
        // ledges and platforms too small for a sideways fall and a supported rise.
        internal static bool TryChoose(ICityMapTeleportGround ground, System.Random random,
            Vector3 origin, Vector3 current, out Vector3 landing, Vector3 preferredSky = default, Scene scene = default)
        {
            landing = default;
            bool hasFallback = false;
            if (ground == null) return false;
            // The city's upper district streams into a separate physics hierarchy.
            // Its ground still belongs to the same map and the same player.
            Scene ridge = scene.IsValid() && scene.name == SceneIds.City
                ? SceneManager.GetSceneByName(SceneIds.CityRidge) : default;
            float angle = (float)random.NextDouble() * 2f * Mathf.PI;
            for (int i = 0; i < 24; i++, angle += 2.399963f)
            {
                float radius = Mathf.Lerp(15f, MaximumRadius, (float)random.NextDouble());
                Vector2 probe = new Vector2(origin.x + Mathf.Cos(angle) * radius, origin.z + Mathf.Sin(angle) * radius);
                if (!ground.TryResolveStandingPosition(probe, out Vector3 point)) continue;
                Vector2 offset = new Vector2(point.x - origin.x, point.z - origin.z);
                if (offset.sqrMagnitude < 225f || offset.sqrMagnitude > MaximumRadius * MaximumRadius ||
                    (point - current).sqrMagnitude < 36f || !HasSpace(point, scene, Quaternion.identity, 1.05f, ridge)) continue;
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

        private static bool HasSpace(Vector3 root, Scene scene, Quaternion rotation, float halfWidth, Scene ridge = default)
        {
            const float reach = 1.05f;
            // Cast from just above the predicted support, so an overpass never wins a lower dock.
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = i switch
                {
                    1 => Vector3.right * halfWidth, 2 => Vector3.left * halfWidth,
                    3 => Vector3.forward * reach, 4 => Vector3.back * reach, _ => Vector3.zero
                };
                if (!Physics.Raycast(root + rotation * offset + Vector3.up * .4f, Vector3.down, out RaycastHit hit,
                    .74f, Mask, QueryTriggerInteraction.Ignore) || hit.normal.y < .96f ||
                    (scene.IsValid() && hit.collider.gameObject.scene != scene && hit.collider.gameObject.scene != ridge) ||
                    Mathf.Abs(hit.point.y + PlayerFactory.GroundedRootOffset - root.y) > .15f ||
                    hit.collider.GetComponentInParent<CityTrafficRoadSurface>() != null) return false;
            }
            return !Physics.CheckBox(root + Vector3.up * 1.01f, new Vector3(halfWidth, .87f, reach),
                rotation, Mask, QueryTriggerInteraction.Ignore);
        }
    }
}
