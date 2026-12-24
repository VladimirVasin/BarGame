using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// How one item stands when the game holds it up to be looked at.
    ///
    /// The inventory portrait, the refrigerator's item examination and the
    /// world pickup screen all show the same object, so the angle it is
    /// turned to is one fact and lives here once. Two of those screens each
    /// carried their own copy of these eulers before, and the third would
    /// have made a copy that could disagree with both.
    /// </summary>
    public readonly struct InventoryItemPreviewPose
    {
        internal InventoryItemPreviewPose(
            InventoryItemId itemId,
            Quaternion baseRotation,
            float inspectionScale)
        {
            ItemId = itemId;
            BaseRotation = baseRotation;
            InspectionScale = inspectionScale;
        }

        public InventoryItemId ItemId { get; }

        /// <summary>
        /// Starting orientation relative to a camera-facing pivot, before
        /// any turning the screen or the player adds.
        /// </summary>
        public Quaternion BaseRotation { get; }

        /// <summary>
        /// Multiplier on the fit-to-frame scale a full-screen examination
        /// computes from the model's own bounds. Adjusts framing per item:
        /// small items can fill more space while long objects keep margins.
        /// </summary>
        public float InspectionScale { get; }
    }

    public static class InventoryItemPreviewPoses
    {
        private static readonly InventoryItemPreviewPose[] Poses =
        {
            new InventoryItemPreviewPose(InventoryItemId.CobblerBoots, Quaternion.Euler(-18f, -32f, 0f), 1.05f),
            new InventoryItemPreviewPose(InventoryItemId.CigarettePack, Quaternion.Euler(12f, -24f, -5f), 1.40f),
            new InventoryItemPreviewPose(InventoryItemId.CassettePlayer, Quaternion.Euler(-62f, -18f, -6f), 1.42f),
            new InventoryItemPreviewPose(InventoryItemId.ChildShoeLast, Quaternion.Euler(-38f, -18f, -5f), 1.05f),
            new InventoryItemPreviewPose(InventoryItemId.SilverBuckleShoes, Quaternion.Euler(-39f, -18f, -5f), 1.00f),
            new InventoryItemPreviewPose(InventoryItemId.MourningLocket, Quaternion.Euler(-66f, -18f, -5f), 1.28f),
            new InventoryItemPreviewPose(InventoryItemId.BracedBoot, Quaternion.Euler(-20f, -18f, -5f), 0.96f),
            new InventoryItemPreviewPose(InventoryItemId.ClampMirror, Quaternion.Euler(-15f, -18f, -5f), 0.97f),
            new InventoryItemPreviewPose(InventoryItemId.BedsideBell, Quaternion.Euler(-42f, -18f, -5f), 1.10f),
            new InventoryItemPreviewPose(InventoryItemId.TailorShears, Quaternion.Euler(-62f, -18f, -5f), 1.10f),
            new InventoryItemPreviewPose(InventoryItemId.NotchedGauge, Quaternion.Euler(-62f, -18f, -5f), 1.12f),
            new InventoryItemPreviewPose(InventoryItemId.CordedWeddingRings, Quaternion.Euler(-64f, -18f, -5f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.FoldingScrewdriver, Quaternion.Euler(-58f, -22f, -8f), 1.25f),
            new InventoryItemPreviewPose(InventoryItemId.Caliper, Quaternion.Euler(-58f, -22f, -8f), 1.16f),
            new InventoryItemPreviewPose(InventoryItemId.PocketRadio, Quaternion.Euler(-58f, -22f, -8f), 1.32f),
            new InventoryItemPreviewPose(InventoryItemId.MechanicalWatch, Quaternion.Euler(-58f, -22f, -8f), 1.36f),
            new InventoryItemPreviewPose(InventoryItemId.SilverRing, Quaternion.Euler(-58f, -22f, -8f), 1.65f),
            new InventoryItemPreviewPose(InventoryItemId.EmptyVodkaBottle, Quaternion.Euler(8f, -18f, 0f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.EmptyHawthornBottle, Quaternion.Euler(10f, -18f, 0f), 1.65f),
            new InventoryItemPreviewPose(InventoryItemId.EmptyWineBottle, Quaternion.Euler(8f, -18f, 0f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.WineBottleLastSip, Quaternion.Euler(8f, -18f, 0f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.EmptyBeerCan, Quaternion.Euler(20f, -18f, 0f), 1.45f),
            new InventoryItemPreviewPose(InventoryItemId.BeerCanLastSip, Quaternion.Euler(20f, -18f, 0f), 1.45f),
            new InventoryItemPreviewPose(InventoryItemId.BreadHeel, Quaternion.Euler(22f, -28f, -5f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.PotatoPirozhok, Quaternion.Euler(22f, -28f, -5f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.HawthornTincture, Quaternion.Euler(0f, 0f, 0f), 1.65f),
            new InventoryItemPreviewPose(InventoryItemId.BeerCan, Quaternion.Euler(12f, -18f, 0f), 1.45f),
            new InventoryItemPreviewPose(InventoryItemId.WineBottle, Quaternion.Euler(0f, -18f, 0f), 1.30f),
            new InventoryItemPreviewPose(InventoryItemId.ChestFlashlight, Quaternion.Euler(12f, 152f, -8f), 1.10f),
            new InventoryItemPreviewPose(InventoryItemId.WarehouseGateKey, Quaternion.Euler(18f, -22f, -12f), 1.45f),
            new InventoryItemPreviewPose(InventoryItemId.RottenFishTailCan, Quaternion.Euler(12f, 10f, -2f), 0.85f),
            new InventoryItemPreviewPose(InventoryItemId.RottenFishBellyCan, Quaternion.Euler(12f, 10f, -2f), 0.85f),
            new InventoryItemPreviewPose(InventoryItemId.RottenFishHeadCan, Quaternion.Euler(12f, 10f, -2f), 0.85f),
            new InventoryItemPreviewPose(
                InventoryItemId.ApartmentKeys,
                Quaternion.Euler(18f, -25f, -10f),
                1.45f),
            new InventoryItemPreviewPose(
                InventoryItemId.Lighter,
                Quaternion.Euler(6f, -18f, 0f),
                1.60f),
            new InventoryItemPreviewPose(
                InventoryItemId.VodkaBottle,
                Quaternion.Euler(0f, -18f, 0f),
                1.35f),
            new InventoryItemPreviewPose(
                InventoryItemId.ChickenEgg,
                Quaternion.Euler(10f, -24f, -6f),
                1.85f),
            new InventoryItemPreviewPose(
                InventoryItemId.OpenStewCan,
                Quaternion.Euler(8f, 22f, -4f),
                1.55f),
            new InventoryItemPreviewPose(
                InventoryItemId.ClosedStewCan,
                Quaternion.Euler(8f, -20f, -3f),
                1.55f),
            new InventoryItemPreviewPose(
                InventoryItemId.InstantNoodles,
                Quaternion.Euler(24f, -18f, -8f),
                1.40f),
            new InventoryItemPreviewPose(
                InventoryItemId.DayOldLoaf,
                Quaternion.Euler(12f, -28f, -5f),
                1.35f),
            new InventoryItemPreviewPose(
                InventoryItemId.Scarf,
                Quaternion.Euler(28f, -24f, -8f),
                1.20f),
            new InventoryItemPreviewPose(
                InventoryItemId.FirewoodLog,
                Quaternion.Euler(18f, -28f, -24f),
                0.90f),
            new InventoryItemPreviewPose(
                InventoryItemId.CombatCrowbar,
                Quaternion.Euler(5f, -18f, -30f),
                .85f),
            new InventoryItemPreviewPose(
                InventoryItemId.CombatPistol,
                Quaternion.Euler(8f, -60f, -8f),
                1.15f),
            new InventoryItemPreviewPose(
                InventoryItemId.CombatShotgun,
                Quaternion.Euler(8f, -60f, -15f),
                .85f),
            new InventoryItemPreviewPose(InventoryItemId.LastCartridge,
                Quaternion.Euler(-64f, 18f, -22f), .85f),
            new InventoryItemPreviewPose(
                InventoryItemId.CombatPistolAmmo,
                Quaternion.Euler(8f, -35f, -18f),
                .65f),
            new InventoryItemPreviewPose(
                InventoryItemId.CombatShotgunAmmo,
                Quaternion.Euler(20f, -30f, -12f),
                .65f),
            new InventoryItemPreviewPose(
                InventoryItemId.HomeBills,
                Quaternion.Euler(-64f, -15f, 3f),
                .82f),
            new InventoryItemPreviewPose(
                InventoryItemId.LodgeGroupPhotograph,
                Quaternion.Euler(12f, 180f, 0f),
                0.60f)
        };

        private static readonly IReadOnlyList<InventoryItemPreviewPose>
            PosesView = Array.AsReadOnly(Poses);

        public static IReadOnlyList<InventoryItemPreviewPose> All =>
            PosesView;

        public static bool TryGet(
            InventoryItemId itemId,
            out InventoryItemPreviewPose pose)
        {
            for (int index = 0; index < Poses.Length; index++)
            {
                if (Poses[index].ItemId == itemId)
                {
                    pose = Poses[index];
                    return true;
                }
            }

            pose = default;
            return false;
        }

        public static InventoryItemPreviewPose Get(InventoryItemId itemId)
        {
            if (TryGet(itemId, out InventoryItemPreviewPose pose))
            {
                return pose;
            }

            throw new ArgumentOutOfRangeException(
                nameof(itemId),
                itemId,
                "The item has no authored preview pose.");
        }

        /// <summary>
        /// The portrait's entry point. It throws on an item with no authored
        /// pose rather than quietly standing it at identity, because a thing
        /// that faces the wrong way in one screen and not another is the
        /// exact confusion this table exists to end.
        /// </summary>
        public static Quaternion GetBaseRotation(InventoryItemId itemId)
        {
            return Get(itemId).BaseRotation;
        }
    }
}
