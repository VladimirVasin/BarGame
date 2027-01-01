using System;
using UnityEngine;

namespace BarPromenade
{
    public static class InteriorSoundscapeAnchorPlanner
    {
        public static StairwellSoundscapeAnchors
            CreateStairwellLocal(StairwellLayoutPlan plan)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (!plan.IsCorrupted)
            {
                // The window and fuse box own the two loops. Keep the intermittent
                // pipe and water cues on the same riser, one storey apart.
                Vector3 riser = new Vector3(1.68f, plan.MiddleElevation + .636f, 3.04f);
                return new StairwellSoundscapeAnchors(
                    new Vector3(0f, plan.MiddleElevation + 1.79f, 3.375f),
                    new Vector3(-2.87f, plan.ApartmentElevation + 1.445f, -2.392f),
                    riser,
                    plan.UpperBlockerBounds.center,
                    riser + Vector3.up * plan.ApartmentElevation,
                    new Vector3(plan.ApartmentLandingBounds.xMin + .04f, plan.ApartmentElevation + 1.1f, -3.5f),
                    windowDraft: true);
            }

            float backWall =
                plan.RoomSize.y * 0.5f - 0.145f;
            float leftWall =
                plan.RoomSize.x * -0.5f + 0.19f;
            return new StairwellSoundscapeAnchors(
                new Vector3(0.72f, 3.92f, backWall),
                StairwellInteriorAtmosphere.CorruptedMiddleEmitterPosition,
                new Vector3(leftWall, 3.0f, 1.72f),
                plan.UpperBlockerBounds.center,
                new Vector3(-2.80f, 0.12f, -3.05f),
                plan.ApartmentEntrancePosition);
        }

        public static StairwellSoundscapeAnchors
            CreateStairwellWorld(
                StairwellLayoutPlan plan,
                Transform sceneRoot)
        {
            return ToWorld(
                CreateStairwellLocal(plan),
                sceneRoot);
        }

        public static HomeSoundscapeAnchors
            CreateHomeLocal(
                HomeInteriorLayoutPlan plan,
                HomeBalconyLayoutPlan balcony)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (balcony == null)
            {
                throw new ArgumentNullException(nameof(balcony));
            }

            HomeFurnitureFootprint bed =
                GetRequiredFurniture(
                    plan,
                    HomeFurnitureKind.Bed);
            HomeFurnitureFootprint bookcase =
                GetRequiredFurniture(
                    plan,
                    HomeFurnitureKind.Bookcase);
            HomeFurnitureFootprint heater =
                GetRequiredFurniture(plan, HomeFurnitureKind.Radiator);

            Vector3 refrigerator =
                HomeRefrigeratorPlan.Create(plan).SoundAnchor;
            Vector3 balconyNightAir =
                balcony.WindowCenter + Vector3.right * 0.18f;
            Vector3 softWood =
                new Vector3(
                    bed.Bounds.center.x,
                    0.28f,
                    bed.Bounds.center.y);
            Vector3 radiator =
                new Vector3(
                    heater.Bounds.center.x,
                    heater.Height * .5f,
                    heater.Bounds.center.y);
            Vector3 radio =
                new Vector3(
                    bookcase.Bounds.center.x,
                    HomeInteriorWorldBuilder
                        .BookcaseDressingSurfaceHeight +
                    0.15f,
                    bookcase.Bounds.center.y);
            Vector3 bathroom =
                new Vector3(
                    plan.BathroomBounds.center.x,
                    0.10f,
                    plan.BathroomBounds.center.y);
            Vector3 bathroomLight =
                HomeInteriorAtmosphere.BathroomEmitterPosition;

            return new HomeSoundscapeAnchors(
                refrigerator,
                balconyNightAir,
                softWood,
                radiator,
                radio,
                bathroom,
                bathroomLight);
        }

        public static HomeSoundscapeAnchors CreateHomeWorld(
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony,
            Transform sceneRoot)
        {
            return ToWorld(
                CreateHomeLocal(plan, balcony),
                sceneRoot);
        }

        private static HomeFurnitureFootprint
            GetRequiredFurniture(
                HomeInteriorLayoutPlan plan,
                HomeFurnitureKind kind)
        {
            if (!plan.TryGetFurniture(
                    kind,
                    out HomeFurnitureFootprint furniture))
            {
                throw new InvalidOperationException(
                    $"Home soundscape requires {kind}.");
            }

            return furniture;
        }

        private static StairwellSoundscapeAnchors ToWorld(
            StairwellSoundscapeAnchors local,
            Transform sceneRoot)
        {
            if (sceneRoot == null)
            {
                throw new ArgumentNullException(nameof(sceneRoot));
            }

            return new StairwellSoundscapeAnchors(
                sceneRoot.TransformPoint(local.Ventilation),
                sceneRoot.TransformPoint(local.Electrical),
                sceneRoot.TransformPoint(local.PipeKnock),
                sceneRoot.TransformPoint(local.MetalStress),
                sceneRoot.TransformPoint(local.DistantWater),
                sceneRoot.TransformPoint(local.DistantMovement),
                local.WindowDraft);
        }

        private static HomeSoundscapeAnchors ToWorld(
            HomeSoundscapeAnchors local,
            Transform sceneRoot)
        {
            if (sceneRoot == null)
            {
                throw new ArgumentNullException(nameof(sceneRoot));
            }

            return new HomeSoundscapeAnchors(
                sceneRoot.TransformPoint(local.Refrigerator),
                sceneRoot.TransformPoint(local.BalconyNightAir),
                sceneRoot.TransformPoint(local.SoftWood),
                sceneRoot.TransformPoint(local.Radiator),
                sceneRoot.TransformPoint(local.Radio),
                sceneRoot.TransformPoint(local.Bathroom),
                sceneRoot.TransformPoint(local.BathroomLight));
        }
    }
}
