using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Fixed apartment views, in the same metres as the furniture and door plans.</summary>
    internal static class HomeCameraPlan
    {
        public static IReadOnlyList<HomeCameraShot> Create(
            HomeInteriorLayoutPlan layout, HomeBalconyLayoutPlan balcony)
        {
            Rect floor = layout.WalkableBounds;
            Rect bath = layout.BathroomBounds;
            Rect outside = balcony.BalconyBounds;
            // The two reverse angles share the south side of the walk. Cut beside
            // the dining chair, where both lenses show the same size of figure.
            const float chairSide = -1.30f;
            const float overlap = .22f;
            float kitchen = HomeLockedRoomPlan.CollisionBounds.yMin;
            float kitchenWall = HomeLockedRoomPlan.CollisionBounds.xMin;
            float bathEntry = layout.BathroomDoorway.yMax;

            return new[]
            {
                new HomeCameraShot(HomeCameraShotKind.MainRoom,
                    Rect.MinMaxRect(chairSide, floor.yMin, floor.xMax, bath.yMin),
                    Rect.MinMaxRect(chairSide - overlap, floor.yMin, floor.xMax, bathEntry),
                    new Vector3(-4.06f, 2.40f, -2.82f), new Vector3(17f, 69f, 0f), 52f)
                    .WithFocus(new FixedCameraFocus(18f, 12f, .80f, .16f)),

                new HomeCameraShot(HomeCameraShotKind.HomeSofa,
                    Rect.MinMaxRect(floor.xMin, floor.yMin, chairSide, kitchen),
                    Rect.MinMaxRect(floor.xMin, floor.yMin, chairSide + overlap, kitchen + overlap),
                    new Vector3(1.42f, 1.94f, -3.67f), new Vector3(13f, -49f, 0f), 46f)
                    .WithFocus(new FixedCameraFocus(22f, 10f, .80f, .16f)),

                // Look past the end of the sofa before the partition hides the stove.
                new HomeCameraShot(HomeCameraShotKind.HomeKitchen,
                    Rect.MinMaxRect(floor.xMin, kitchen, kitchenWall, floor.yMax),
                    Rect.MinMaxRect(floor.xMin, kitchen - overlap, kitchenWall, floor.yMax),
                    new Vector3(-3.67f, 2.43f, -3.05f), new Vector3(15f, -17f, 0f), 48f)
                    .WithFocus(FixedCameraFocus.Bounded(12f, 8f)),

                // The threshold passes directly below this mount. Tilt down here,
                // then recover the mirror and shower in the resting composition.
                new HomeCameraShot(HomeCameraShotKind.Bathroom,
                    Rect.MinMaxRect(bath.xMin, bathEntry, bath.xMax, bath.yMax),
                    Rect.MinMaxRect(bath.xMin, bath.yMin + .05f, bath.xMax, bath.yMax),
                    new Vector3(1.76f, 2.71f, .85f), new Vector3(36f, 43f, 0f), 78f)
                    .WithFocus(new FixedCameraFocus(22f, 26f, .86f, .12f)),

                // Clear the facade trim and look along the rail. The summit bridge
                // and the park must both remain inside the horizontal field.
                new HomeCameraShot(HomeCameraShotKind.Balcony,
                    balcony.BalconyCameraActivationBounds,
                    Rect.MinMaxRect(balcony.DoorCenter.x + .16f, outside.yMin + .04f,
                        outside.xMax - .08f, outside.yMax - .04f),
                    new Vector3(5.49f, 2.72f, 2.37f), new Vector3(25f, 139f, 0f), 62f)
            };
        }
    }
}
