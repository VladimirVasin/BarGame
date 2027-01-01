using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The single inaccessible story room. All dimensions are Home-local metres.</summary>
    public static class HomeLockedRoomPlan
    {
        public static Rect Bounds => Rect.MinMaxRect(-2.80f, 0.82f, 1.46f, 3.88f);
        // Only the west wall thickens toward the stove; the sealed room and door stay put.
        public static Rect CollisionBounds => Rect.MinMaxRect(-3.28f, Bounds.yMin, Bounds.xMax, Bounds.yMax);
        // The bracing palm rests on the front of the middle bar's steel shoe.
        public static Vector3 DoorPosition => new Vector3(0.68f, 1.05f, 0.683f);
        public static Vector3 HandlePosition => new Vector3(.952f, 1.123f, .690f);
        internal static Vector3 Hinge => new(.68f, 1.729f, .727f);
        internal static Vector3 BoltGrip => new(.746f, 1.606f, .660f);
        internal static Vector3 Eye => new(.704f, 1.663f, .721f);
        internal static Vector3 Lens => new(.70f, 1.663f, .842f);
        internal static Vector3 Subject => new(-.67f, 1.38f, 2.35f);
        internal static Vector3 Suspension => new(-.627f, 1.70f, 2.39f);
        internal static Vector3 Waist => new(-.637f, 1.45f, 2.38f);
        internal static Vector3 Hips => new(-.653f, 1.17f, 2.403f);
        internal static Vector3 Neck => new(-.56f, 1.88f, 2.394f);
        internal static Vector3 EyeSocket => new(-.442f, 2.042f, 2.278f);
        internal static Vector3 Abdomen => new(-.61f, 1.293f, 2.011f);
        public static Vector3 DockPosition => new Vector3(0.68f, PlayerFactory.GroundedRootOffset, 0.30f);
        public static Vector3 TriggerPosition => new Vector3(0.68f, 1.0f, 0.28f);
        public static Vector3 TriggerSize => new Vector3(1.10f, 2f, 0.90f);

        public static void ValidateOrThrow(HomeInteriorLayoutPlan plan)
        {
            foreach (HomeFurnitureFootprint furniture in plan.Furniture)
                if (Overlaps(CollisionBounds, furniture.Bounds))
                    throw new InvalidOperationException($"'{furniture.Id}' intrudes into the locked room.");
            foreach (HomeInteriorPath path in plan.Paths)
                if (Overlaps(CollisionBounds, path.Bounds))
                    throw new InvalidOperationException($"The locked room blocks '{path.Id}'.");
            if (!plan.WalkableBounds.Contains(new Vector2(DockPosition.x, DockPosition.z)))
                throw new InvalidOperationException("The locked-room dock must be walkable.");
        }

        private static bool Overlaps(Rect a, Rect b) =>
            Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > 0.001f &&
            Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > 0.001f;

        public static void BuildCollision(Transform room, HomeInteriorLayoutPlan plan)
        {
            ValidateOrThrow(plan);
            var solid = new GameObject("Home Locked Room Collision");
            solid.transform.SetParent(room, false);
            BoxCollider collider = solid.AddComponent<BoxCollider>();
            Rect bounds = CollisionBounds;
            collider.center = new Vector3(bounds.center.x, plan.RoomHeight * 0.5f, bounds.center.y);
            collider.size = new Vector3(bounds.width, plan.RoomHeight, bounds.height);
        }
    }
}
