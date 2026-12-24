using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>The imported casting and jets use the same metre frame as the basin and collision.</summary>
    public static class CityFountainWaterBuilder
    {
        public const string RootName = "Park Fountain Water";

        // tools/build-city-park-fountain-3d-model.py. The disc meets the inside
        // wall at its vertices, with the edges buried just inside the stone.
        internal const float BasinInnerRadius = 2.72f;
        internal const int BasinSides = 48;
        internal const float BasinFloorTopY = 0.28f;
        internal const float BasinRimTopY = 0.82f;
        internal const float BasinWaterTopY = 0.58f;

        // The reflection probe point: over the water, stepped off the
        // statue's axis so the statue is IN its own mirror instead of
        // culled around the camera standing inside it.
        internal const float MirrorProbeHeight = 1.15f;
        internal const float MirrorProbeSetback = 1.9f;

        public static GameObject Build(
            Transform parent,
            CityLayout layout,
            CityDecorationPlan plan)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            Transform root = null;
            var basins = new List<BoundingSphere>();
            int ordinal = 0;
            for (int index = 0; index < plan.Descriptors.Count; index++)
            {
                CityDecorationDescriptor descriptor =
                    plan.Descriptors[index];
                if (descriptor.Kind !=
                    CityDecorationKind.ParkFountainAndStatue)
                {
                    continue;
                }

                if (root == null)
                {
                    root = new GameObject(RootName).transform;
                    root.SetParent(parent, false);
                }

                BuildFountainWater(
                    root,
                    layout,
                    descriptor,
                    ordinal,
                    basins);
                ordinal++;
            }

            return root != null ? root.gameObject : null;
        }

        private static void BuildFountainWater(
            Transform root,
            CityLayout layout,
            CityDecorationDescriptor descriptor,
            int ordinal,
            List<BoundingSphere> basins)
        {
            CityDecorationWorldBuilder.GetDecorationFrame(
                layout,
                descriptor,
                out Vector3 origin,
                out _,
                out Vector3 forward);

            var source = Resources.Load<GameObject>("City/ParkFountain");
            if (source == null) throw new InvalidOperationException("Missing City/ParkFountain model.");
            var casting = UnityEngine.Object.Instantiate(source, root, false);
            casting.name = $"Park Fountain {ordinal}";
            casting.transform.localPosition = origin;
            casting.transform.localRotation = Quaternion.LookRotation(forward);
            MeshRenderer stone = null, jets = null;
            foreach (var part in casting.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (part.name == "Masonry") stone = part;
                if (part.name == "Jets") jets = part;
            }
            if (stone == null || jets == null)
                throw new InvalidOperationException("Incomplete ParkFountain model.");
            stone.sharedMaterial = CityFountainWaterResources.MasonryMaterial;
            jets.sharedMaterial = CityFountainWaterResources.JetsMaterial;
            ConfigureRenderer(stone);
            ConfigureRenderer(jets);
            CityPowerGrid.Pump(jets);
            // In flight a droplet moves at most .20 m outward from the impact.
            var bounds = jets.localBounds;
            bounds.Expand(.46f / jets.transform.lossyScale.x);
            jets.localBounds = bounds;

            float top = origin.y + BasinWaterTopY;
            GameObject basin = CityWaterSurfaceFactory
                .CreateDiscSurface(
                    $"Fountain Basin Water {ordinal}",
                    root,
                    new Vector3(origin.x, top, origin.z),
                    BasinInnerRadius,
                    BasinSides,
                    CityFountainWaterResources.BasinMaterial);
            basin.transform.localRotation = casting.transform.localRotation;
            if (Application.isPlaying) basin.AddComponent<FountainMist>().Jets = jets;
            ConfigureRenderer(basin.GetComponent<MeshRenderer>());
            basins.Add(new BoundingSphere(basin.transform.position, BasinInnerRadius));

            // The Morrowind mirror, one per city: the basin material
            // is shared, so the first fountain's surroundings serve
            // every basin - an environment map has no parallax for a
            // second fountain to miss.
            if (ordinal == 0)
            {
                var mirror = new GameObject(
                    "Fountain Reflection Mirror");
                mirror.transform.SetParent(root, false);
                mirror.transform.localPosition =
                    origin +
                    forward * -MirrorProbeSetback +
                    Vector3.up * (BasinWaterTopY + MirrorProbeHeight);
                mirror
                    .AddComponent<CityFountainReflectionController>()
                    .Initialize(CityFountainWaterResources.BasinMaterial, basins, stone);
            }
        }

        private static void ConfigureRenderer(MeshRenderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage =
                ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode =
                MotionVectorGenerationMode.ForceNoMotion;
        }
    }
}
