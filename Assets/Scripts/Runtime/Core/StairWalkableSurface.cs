using UnityEngine;

namespace BarPromenade
{
    // Horizontal metres per footfall. The capsule and both animation
    // clocks share these distances, including on diagonal approaches.
    internal readonly struct StairPace
    {
        internal readonly float WalkStep, RunStep, WalkSpeed, RunSpeed;
        internal bool Active => WalkStep > 0f;

        internal StairPace(BoxCollider tread, Vector3 heading)
        {
            this = default;
            if (!tread) return;
            float climb = Vector3.Dot(heading, tread.transform.forward);
            if (Mathf.Abs(climb) < .18f) return;
            float spacing = tread.size.z * tread.transform.lossyScale.z / Mathf.Abs(climb);
            // Push off over two short risers uphill. Downhill the next
            // foot takes the load on each tread before the knee yields.
            WalkStep = Mathf.Min(spacing, .42f);
            RunStep = Mathf.Min(spacing * (climb > 0f ? 2f : 1f), climb > 0f ? .61f : .38f);
            WalkSpeed = Mathf.Min(WalkStep * (climb > 0f ? 2.25f : 2.4f), .82f);
            RunSpeed = Mathf.Min(RunStep * (climb > 0f ? 3.2f : 4.35f), climb > 0f ? 1.85f : 1.45f);
        }

        internal float Blend(float speed, float scale) =>
            Mathf.InverseLerp(WalkSpeed * scale, RunSpeed * scale, speed);
    }

    /// <summary>Physical stair support, including the hidden ramp under visible treads.</summary>
    [DisallowMultipleComponent]
    public sealed class StairWalkableSurface : MonoBehaviour
    {
        // Every visible tread is a trigger box with local +Z uphill.
        // Read the tread itself so merged ramps/landings, including the
        // labyrinth, do not turn the whole collision mesh into a flight.
        internal static bool TryTread(Vector3 root, out BoxCollider tread, float extraHeight = 0f)
        {
            tread = null;
            if (!Physics.Raycast(root + Vector3.up * (.26f + extraHeight), Vector3.down, out var hit, .55f + 2f * extraHeight,
                    1 << FootProbeSurface.LayerIndex, QueryTriggerInteraction.Collide) ||
                !FootProbeSurface.IsProbeSurface(hit.collider)) return false;
            tread = hit.collider as BoxCollider;
            return tread != null;
        }

        public static void Stamp(Collider collider)
        {
            if (collider != null && !collider.TryGetComponent<StairWalkableSurface>(out _))
            {
                collider.gameObject.AddComponent<StairWalkableSurface>();
            }
        }
    }
}
