using System;
using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed class HomeDayNightController : MonoBehaviour
    {
        public const float DayWindowLightIntensity = 8.25f;
        // The apartment lives by its clock: by day the window carries
        // the room and the bulbs recede; by night the warm lamp pools
        // take over while the ambient sinks cold. Dusk passes through
        // a low amber sun on the window before the blue moon arrives.
        public const float DayMainLampIntensity = 2.90f;
        public const float NightMainLampIntensity = 4.40f;
        public const float DayKitchenLampIntensity = 1.1f;
        public const float NightKitchenLampIntensity = 1.6f;
        public const float DayEntryLightIntensity = 8.00f;
        public const float NightEntryLightIntensity = 9.40f;
        public const float DuskWindowBlend = 0.65f;
        public const float DaySunIntensity = 0.85f;
        public const float NightSunIntensity = 0.42f;

        public static readonly Color DayWindowLightColor =
            new Color(1f, 0.82f, 0.61f);
        public static readonly Color DuskWindowLightColor =
            new Color(1f, 0.56f, 0.30f);
        public static readonly Color DayMainLampColor =
            new Color(0.95f, 0.60f, 0.32f);
        public static readonly Color NightMainLampColor =
            new Color(0.95f, 0.50f, 0.20f);
        public static readonly Color DayKitchenLampColor =
            new Color(0.98f, 0.91f, 0.78f);
        public static readonly Color NightKitchenLampColor =
            new Color(0.96f, 0.86f, 0.70f);
        // The ambient floor keeps the whole flat and the player
        // readable between the lamp pools; the mood lives in the
        // color contrast of the practicals, not in raw darkness.
        public static readonly Color DayAmbientColor =
            new Color(0.260f, 0.235f, 0.205f);
        public static readonly Color NightAmbientColor =
            new Color(0.178f, 0.183f, 0.224f);
        public static readonly Color DaySunColor =
            new Color(0.92f, 0.84f, 0.70f);
        public static readonly Color NightSunColor =
            new Color(0.60f, 0.66f, 0.82f);

        private HomeInteriorAtmosphere interiorAtmosphere;
        private HomeBalconyExteriorAtmosphere exteriorAtmosphere;
        private CityNightWorldResult exteriorNight;
        private int lastDayIndex;
        private int lastMinuteOfDay;
        private bool lastBalconyVisibilityActive;
        private bool hasAppliedSample;

        public bool IsInitialized { get; private set; }
        public DayNightVisualSample CurrentSample { get; private set; }
        // The opening between the two panels shrinks at each authored curtain change.
        private int curtainDay = 1;
        internal void SetCurtainDay(int day)
        {
            if (curtainDay == day) return;
            curtainDay = day;
            RefreshImmediate();
        }

        public float WindowDayFactor { get; private set; }
        public int VisualApplicationCount { get; private set; }

        public void Initialize(
            HomeInteriorAtmosphere homeInteriorAtmosphere,
            HomeBalconyExteriorAtmosphere homeExteriorAtmosphere,
            CityNightWorldResult homeExteriorNight)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The Home day/night controller is already initialized.");
            }

            interiorAtmosphere = homeInteriorAtmosphere != null
                ? homeInteriorAtmosphere
                : throw new ArgumentNullException(
                    nameof(homeInteriorAtmosphere));
            exteriorAtmosphere = homeExteriorAtmosphere != null
                ? homeExteriorAtmosphere
                : throw new ArgumentNullException(
                    nameof(homeExteriorAtmosphere));
            exteriorNight = homeExteriorNight ??
                throw new ArgumentNullException(
                    nameof(homeExteriorNight));
            if (!interiorAtmosphere.IsInitialized ||
                interiorAtmosphere.WindowLight == null ||
                !exteriorAtmosphere.IsInitialized)
            {
                throw new InvalidOperationException(
                    "The Home day/night controller requires initialized " +
                    "interior and balcony atmosphere owners.");
            }

            IsInitialized = true;
            RefreshImmediate();
        }

        public void RefreshImmediate()
        {
            Refresh(true);
        }

        private int gridRevision = -1;
        private void Refresh(bool force)
        {
            if (gridRevision != CityPowerGrid.Revision)
            {
                gridRevision = CityPowerGrid.Revision;
                force = true;
            }
            if (!IsInitialized)
            {
                return;
            }

            int dayIndex = GameSessionState.GameDayIndex;
            int minuteOfDay = GameSessionState.GameMinuteOfDay;
            bool balconyVisibilityActive =
                exteriorAtmosphere.IsBalconyVisibilityActive;
            bool balconyVisibilityChanged =
                !hasAppliedSample ||
                balconyVisibilityActive !=
                lastBalconyVisibilityActive;
            if (!force &&
                hasAppliedSample &&
                dayIndex == lastDayIndex &&
                minuteOfDay == lastMinuteOfDay &&
                balconyVisibilityActive ==
                lastBalconyVisibilityActive)
            {
                return;
            }

            DayNightVisualSample nextSample =
                GameTimeDayNightRules.Evaluate(
                GameSessionState.GameTimeOfDayMinutes);
            bool shouldApplySample =
                force ||
                !hasAppliedSample ||
                !CurrentSample.IsVisuallyEquivalentTo(nextSample);
            CurrentSample = nextSample;
            lastDayIndex = dayIndex;
            lastMinuteOfDay = minuteOfDay;
            lastBalconyVisibilityActive =
                balconyVisibilityActive;
            hasAppliedSample = true;

            if (shouldApplySample)
            {
                ApplyVisualSample(force);
                VisualApplicationCount++;
            }

            // The Balcony shot borrows City's ambient and sun; the
            // indoor mood must not fight it mid-shot and reasserts
            // itself the moment the camera comes back inside.
            if ((shouldApplySample || balconyVisibilityChanged) &&
                !balconyVisibilityActive)
            {
                ApplyInteriorMood();
            }

            if (shouldApplySample || balconyVisibilityChanged)
            {
                exteriorAtmosphere.ApplyExteriorLighting(
                    CurrentSample,
                    force);
            }
        }

        private void ApplyVisualSample(bool force)
        {
            WindowDayFactor = 1f - CurrentSample.NightFactor;

            ApplyWindowLight();

            // By day the bulbs are pale leftovers; after dark they are
            // the room.
            Light mainLamp = interiorAtmosphere.MainLight;
            if (mainLamp != null)
            {
                mainLamp.intensity = CityPowerGrid.Room * Mathf.Lerp(
                    NightMainLampIntensity,
                    DayMainLampIntensity,
                    WindowDayFactor);
                mainLamp.color = Color.Lerp(
                    NightMainLampColor,
                    DayMainLampColor,
                    WindowDayFactor);
            }

            Light kitchenLamp = interiorAtmosphere.KitchenLight;
            if (kitchenLamp != null)
            {
                kitchenLamp.intensity = CityPowerGrid.Room * Mathf.Lerp(
                    NightKitchenLampIntensity,
                    DayKitchenLampIntensity,
                    WindowDayFactor);
                kitchenLamp.color = Color.Lerp(
                    NightKitchenLampColor,
                    DayKitchenLampColor,
                    WindowDayFactor);
            }

            interiorAtmosphere.RefreshBedsideLamp(WindowDayFactor);
            Light entryLight = interiorAtmosphere.EntryDoorLight;
            if (entryLight != null)
            {
                entryLight.intensity = CityPowerGrid.Room * Mathf.Lerp(
                    NightEntryLightIntensity,
                    DayEntryLightIntensity,
                    WindowDayFactor);
            }

            exteriorNight.SetNightFactor(
                CurrentSample.NightFactor,
                force);
        }

        private static readonly int PaneWeather = Shader.PropertyToID("_PaneWeather");
        private Renderer[] panes;
        private MaterialPropertyBlock paneBlock;
        private float rain = -1f, flash;

        internal void BindWindowPanes(Transform balcony, HomeBalconyFoldingDoorInteraction door)
        {
            panes = new Renderer[door.Panels.Length + 1];
            panes[0] = balcony.Find("Home Balcony Window Glass").GetComponent<Renderer>();
            for (int i = 0; i < door.Panels.Length; i++)
                panes[i + 1] = door.Panels[i].Find("Home Balcony Folding Glass").GetComponent<Renderer>();
            paneBlock = new MaterialPropertyBlock();
        }

        internal void ApplyWindowWeather(float intensity, LightningSample strike)
        {
            float pulse = strike.IsFlashing ? strike.FlashIntensity * Mathf.Lerp(1f, .45f, strike.DistanceFactor) : 0f;
            if (rain == intensity && flash == pulse) return;
            if (flash != pulse)
            {
                flash = pulse;
                if (interiorAtmosphere && interiorAtmosphere.WindowLight) ApplyWindowLight();
            }
            rain = intensity;
            if (panes == null) return;
            for (int i = 0; i < panes.Length; i++)
            {
                if (!panes[i]) continue;
                panes[i].GetPropertyBlock(paneBlock);
                paneBlock.SetVector(PaneWeather, new Vector4(rain, flash, i * 13.17f, 0f));
                panes[i].SetPropertyBlock(paneBlock);
            }
        }

        private void ApplyWindowLight()
        {
            // Zero at both endpoints, peaking mid-transition: dawn and
            // dusk pass through a low amber sun before day or the blue
            // moon takes the window.
            float duskWeight = 1f - Mathf.Abs(
                (2f * CurrentSample.NightFactor) - 1f);

            Light windowLight = interiorAtmosphere.WindowLight;
            Color windowColor = Color.Lerp(
                HomeInteriorAtmosphere.NightWindowLightColor,
                DayWindowLightColor,
                WindowDayFactor);
            windowColor = Color.Lerp(
                windowColor,
                DuskWindowLightColor,
                duskWeight * DuskWindowBlend);
            float transmission = curtainDay switch
            {
                3 => .91f,
                4 or 5 => .81f,
                6 => .66f,
                7 => .58f,
                _ => 1f
            };
            windowColor = Color.Lerp(windowColor, HomeInteriorAtmosphere.NightWindowLightColor,
                (1f - transmission) * WindowDayFactor);
            windowLight.color = Color.Lerp(windowColor, CityLightningFlashLight.FlashColor, Mathf.Clamp01(flash * 2f));
            windowLight.intensity = transmission * (36f * flash + CityPowerGrid.Room * Mathf.Lerp(
                HomeInteriorAtmosphere.NightWindowLightIntensity,
                DayWindowLightIntensity,
                WindowDayFactor));
        }

        private void ApplyInteriorMood()
        {
            SceneAmbientLight.Apply(Color.Lerp(
                NightAmbientColor,
                DayAmbientColor,
                WindowDayFactor));
            Light sun = RenderSettings.sun;
            if (sun != null && sun.type == LightType.Directional)
            {
                sun.intensity = Mathf.Lerp(
                    NightSunIntensity,
                    DaySunIntensity,
                    WindowDayFactor);
                sun.color = Color.Lerp(
                    NightSunColor,
                    DaySunColor,
                    WindowDayFactor);
            }
        }

        private void OnDisable() => ApplyWindowWeather(0f, LightningSample.None);

        private void Update()
        {
            Refresh(false);
            if (IsInitialized && exteriorAtmosphere)
                ApplyWindowWeather(exteriorAtmosphere.isActiveAndEnabled ? exteriorAtmosphere.RainField.Intensity : 0f,
                    exteriorAtmosphere.WindowStrike);
        }
    }
}
