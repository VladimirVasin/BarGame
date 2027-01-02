using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static class HomeInteriorLayoutPlanner
    {
        public const float RoomHeight = 2.9f;
        private const float RoomDepth = 8f;

        // The walkable rectangle already includes capsule clearance. Furniture
        // sits against the inner face of the shell, beyond that inset.
        private const float KitchenBack = (RoomDepth - PlayerHomeBalconyGeometry.WallThickness) * .5f;
        private const float CounterDepth = .82f;

        public static HomeInteriorLayoutPlan Generate()
        {
            Rect walkableBounds =
                new Rect(-7.85f, -3.65f, 12.50f, 7.30f);
            Rect entryCorridor =
                new Rect(-0.80f, -3.65f, 1.60f, 2.15f);
            Rect bathroomBounds =
                new Rect(1.55f, 0.65f, 3.10f, 3.00f);
            Rect bathroomDoorway =
                new Rect(1.72f, 0.50f, 1.10f, 0.32f);

            var zones = new List<HomeInteriorZone>
            {
                new HomeInteriorZone(
                    "main-room",
                    HomeInteriorZoneKind.MainRoom,
                    walkableBounds),
                new HomeInteriorZone(
                    "bathroom",
                    HomeInteriorZoneKind.Bathroom,
                    bathroomBounds)
            };
            var paths = new List<HomeInteriorPath>
            {
                new HomeInteriorPath(
                    "entry",
                    HomeInteriorPathKind.Entry,
                    entryCorridor,
                    1.60f),
                new HomeInteriorPath(
                    "main",
                    HomeInteriorPathKind.Main,
                    new Rect(-0.80f, -3.65f, 3.62f, 4.47f),
                    1.20f),
                new HomeInteriorPath(
                    "bathroom-access",
                    HomeInteriorPathKind.BathroomAccess,
                    new Rect(1.72f, 0.50f, 1.10f, 2.65f),
                    1.10f)
            };
            var furniture = new List<HomeFurnitureFootprint>
            {
                new HomeFurnitureFootprint(
                    "sleeping-sofa",
                    HomeFurnitureKind.Bed,
                    new Rect(-8.06f, -1.45f, HomeBedInteractionPlan.FurnitureDepth,
                        HomeBedInteractionPlan.FurnitureLength),
                    1.08f,
                    true),
                new HomeFurnitureFootprint(
                    "kitchen",
                    HomeFurnitureKind.Kitchen,
                    new Rect(-7.85f, KitchenBack - CounterDepth, 4.57f, CounterDepth),
                    1.08f,
                    true),
                new HomeFurnitureFootprint(
                    "table",
                    HomeFurnitureKind.Table,
                    new Rect(-2.65f, -0.45f, 1.45f, 1.20f),
                    0.83f,
                    true),
                new HomeFurnitureFootprint(
                    "wardrobe",
                    HomeFurnitureKind.Wardrobe,
                    new Rect(-4.62f, -3.81f, 1.44f, .64f),
                    2.21f,
                    true),
                new HomeFurnitureFootprint(
                    "bookcase",
                    HomeFurnitureKind.Bookcase,
                    new Rect(-8.06f, -3.76f, 1.10f, 0.65f),
                    2.35f,
                    true),
                new HomeFurnitureFootprint("entry-rack", HomeFurnitureKind.HallRack,
                    new Rect(-2.938f, -3.875f, 1.83f, .40f), 2.23f, true),
                new HomeFurnitureFootprint("kitchen-bin", HomeFurnitureKind.WasteBin,
                    new Rect(-7.98f, 1.69f, .38f, .38f), .395f, true),
                // South of the folding door. Keep the entry-to-bathroom aisle clear.
                new HomeFurnitureFootprint("tv-trolley", HomeFurnitureKind.Television,
                    new Rect(2.86f, -3.80f, 1.42f, .70f), .60f, true),
                new HomeFurnitureFootprint("armchair", HomeFurnitureKind.Armchair,
                    new Rect(2.924f, -2.34f, .952f, .93f), 1.061f, true),
                new HomeFurnitureFootprint("side-table", HomeFurnitureKind.SideTable,
                    new Rect(3.955f, -2.285f, .61f, .59f), .602f, true),
                new HomeFurnitureFootprint("radiator", HomeFurnitureKind.Radiator,
                    new Rect(4.686f, -3.065f, .15f, 1.32f), .814f, true),
                new HomeFurnitureFootprint(
                    "toilet",
                    HomeFurnitureKind.Toilet,
                    new Rect(3.65f, 0.85f, 1.00f, 1.10f),
                    0.85f,
                    true),
                new HomeFurnitureFootprint(
                    "shower",
                    HomeFurnitureKind.Shower,
                    new Rect(3.35f, 2.35f, 1.15f, 1.15f),
                    2.20f,
                    false),
                new HomeFurnitureFootprint(
                    "sink",
                    HomeFurnitureKind.Sink,
                    new Rect(1.65f, 3.25f, 0.85f, 0.35f),
                    0.95f,
                    true)
            };
            var plan = new HomeInteriorLayoutPlan(
                new Vector2(13.2f, RoomDepth),
                RoomHeight,
                walkableBounds,
                new Vector3(0f, 0.12f, -2.15f),
                new Vector3(0f, 1.05f, -3.48f),
                new Vector3(2.20f, 2.10f, 0.65f),
                entryCorridor,
                bathroomBounds,
                bathroomDoorway,
                zones,
                paths,
                furniture,
                new Vector2(-1.6f, 0f));
            HomeInteriorLayoutValidator.ValidateOrThrow(plan);
            return plan;
        }
    }
}
