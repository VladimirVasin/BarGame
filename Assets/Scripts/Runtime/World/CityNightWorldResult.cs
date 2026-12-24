using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace BarPromenade
{
    public sealed class CityNightWorldResult
    {
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId =
            Shader.PropertyToID("_Color");

        private readonly IReadOnlyList<Vector3> barLightPositions;
        private readonly Color streetLampBulbNightColor;
        private readonly MaterialPropertyBlock bulbColorProperties =
            new MaterialPropertyBlock();
        private float nightFactor = 1f;
        private bool hasAppliedNightFactor;

        internal CityNightWorldResult(
            GameObject root,
            CityNightFixturePlan plan,
            IList<Transform> lampAnchors,
            IList<TrafficSignalController> trafficSignals,
            IList<Vector3> barPositions,
            IList<Renderer> streetLampBulbRenderers,
            Color streetLampBulbColor)
        {
            Root = root != null
                ? root
                : throw new ArgumentNullException(nameof(root));
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            LampAnchors = new ReadOnlyCollection<Transform>(
                new List<Transform>(lampAnchors));
            TrafficSignals =
                new ReadOnlyCollection<TrafficSignalController>(
                    new List<TrafficSignalController>(trafficSignals));
            barLightPositions = new ReadOnlyCollection<Vector3>(
                new List<Vector3>(barPositions));
            StreetLampBulbRenderers =
                new ReadOnlyCollection<Renderer>(
                    new List<Renderer>(streetLampBulbRenderers));
            streetLampBulbNightColor = streetLampBulbColor;
        }

        public GameObject Root { get; }
        public CityNightFixturePlan Plan { get; }
        public IReadOnlyList<Transform> LampAnchors { get; }
        public IReadOnlyList<TrafficSignalController> TrafficSignals { get; }
        public IReadOnlyList<Renderer> StreetLampBulbRenderers { get; }
        public CityNightAtmosphere Atmosphere { get; private set; }
        internal Transform BusStopPoles { private get; set; }
        public CityFogField FogField { get; private set; }
        public float NightFactor => nightFactor;
        internal void ShareFog(CityFogField fog) => FogField = fog;

        public void SetNightFactor(
            float factor,
            bool force = false)
        {
            float clampedFactor = Mathf.Clamp01(factor);
            if (!force &&
                hasAppliedNightFactor &&
                clampedFactor.Equals(nightFactor))
            {
                return;
            }

            bool sameSky = hasAppliedNightFactor && nightFactor.Equals(clampedFactor);
            nightFactor = clampedFactor;
            hasAppliedNightFactor = true;

            // The lit facade windows follow the same clock as the lamp
            // bulbs: five shared family materials dim instead of
            // thousands of pane renderers. The registered electric
            // glows (neon, sign lightboxes, porch and site lamps)
            // follow it too.
            CityWindowAppearance.SetNightFactor(nightFactor);
            CityNightGlowRegistry.SetNightFactor(nightFactor);
            CityNightSiteLightRegistry.SetNightFactor(nightFactor);

            // Through the fixture floor, not the raw factor: multiplied
            // straight by the night factor every mast bulb in the city
            // rendered pure black from seven to eighteen, and §20 is
            // explicit that a street lamp is the first thing the law is
            // about.
            float bulbFactor =
                GameTimeDayNightRules.FixtureFactor(nightFactor);
            Color displayedBulbColor = new Color(
                streetLampBulbNightColor.r * bulbFactor,
                streetLampBulbNightColor.g * bulbFactor,
                streetLampBulbNightColor.b * bulbFactor,
                streetLampBulbNightColor.a);
            for (int index = 0;
                 index < StreetLampBulbRenderers.Count;
                 index++)
            {
                Renderer renderer = StreetLampBulbRenderers[index];
                if (renderer == null)
                {
                    continue;
                }

                int line = CityPowerGrid.Line(renderer.bounds.center);
                if (sameSky && !CityPowerGrid.Changed(line)) continue;
                var bulb = Color.Lerp(new Color(.08f,.085f,.08f), displayedBulbColor,
                    CityPowerGrid.Supply(line));
                bulbColorProperties.Clear();
                renderer.GetPropertyBlock(bulbColorProperties);
                bulbColorProperties.SetColor(
                    BaseColorId,
                    bulb);
                bulbColorProperties.SetColor(
                    ColorId,
                    bulb);
                renderer.SetPropertyBlock(bulbColorProperties);
            }

            if (Atmosphere != null)
            {
                Atmosphere.SetNightFactor(nightFactor, force);
            }
        }

        public void InitializeLighting(
            Transform player,
            int citySeed,
            IReadOnlyList<CityFringePracticalAnchor>
                fringePracticalAnchors = null,
            IReadOnlyList<Transform> quayLampAnchors = null, Transform taskRoot = null,
            bool initializeFixtures = true, bool initializeFog = true)
        {
            if (initializeFixtures) InitializeAtmosphere(
                player,
                barLightPositions,
                fringePracticalAnchors,
                quayLampAnchors, taskRoot);
            if (!initializeFog || FogField != null)
            {
                return;
            }

            FogField = Root.AddComponent<CityFogField>();
            FogField.InitializeStreet(player, citySeed);
        }

        public void InitializeAtmosphere(
            Transform player,
            IReadOnlyList<Vector3> lightPositions,
            IReadOnlyList<CityFringePracticalAnchor>
                fringePracticalAnchors = null,
            IReadOnlyList<Transform> quayLampAnchors = null, Transform taskRoot = null)
        {
            if (Atmosphere != null)
            {
                return;
            }

            if (lightPositions == null)
            {
                throw new ArgumentNullException(nameof(lightPositions));
            }

            Atmosphere = Root.AddComponent<CityNightAtmosphere>();
            Atmosphere.Initialize(
                player,
                LampAnchors,
                lightPositions,
                fringePracticalAnchors,
                quayLampAnchors,
                BusStopPoles, taskRoot);
            Atmosphere.SetNightFactor(nightFactor);
        }
    }
}
