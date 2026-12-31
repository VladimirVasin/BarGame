using System;
using System.Collections.Generic;
using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// Gives the reconstructed exterior the real City visibility profile
    /// without applying that profile to the apartment's interior shots.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    public sealed class HomeBalconyExteriorAtmosphere : MonoBehaviour
    {
        /// <summary>
        /// How far past the facade the rain's follow point stands. The
        /// field is a <see cref="CityRainField.FieldExtent"/> box centred
        /// on its target, so half an extent puts the near edge ON the
        /// facade plane: the balcony camera stands inside the footprint
        /// and streaks fall past the lens, as they do around the hero in
        /// the street.
        /// </summary>
        public const float RainAnchorDepth =
            CityRainField.FieldExtent * 0.5f;

        /// <summary>
        /// Slack around the hero's building in the rain shelter volume, so
        /// a streak entering the wall is killed at the wall rather than a
        /// radius past it.
        /// </summary>
        public const float RainShelterMargin = 0.5f;

        /// <summary>
        /// How many AudioSources the weather outside the window adds to the
        /// Home scene: the rain and the two thunder voices behind the glass.
        /// Composed from the players' own constants rather than counted
        /// here, so re-voicing either one keeps the scene's audio budget
        /// assertions honest instead of stale.
        /// </summary>
        public const int OwnedSourceCount =
            CityRainSoundPlayer.OwnedSourceCount +
            CityThunderSoundPlayer.OwnedSourceCount;

        private Camera targetCamera;
        private HomeFixedCameraController fixedCamera;
        private VisibilitySnapshot homeVisibility;
        private LightingSnapshot homeLighting;
        private VolumeProfile runtimeCityProfile;
        private ColorAdjustments cityColorAdjustments;
        private ShadowsMidtonesHighlights cityTones;
        private DayNightVisualSample exteriorLightingSample;
        private bool hasExteriorLightingSample;
        private long lastThunderStrikeId = long.MinValue;
        private BuildingLot homeLot;
        private CityStreetViewRange streetViewRange;
        private CityLightingPresentation localLighting;

        public bool IsInitialized { get; private set; }
        public bool IsBalconyVisibilityActive { get; private set; }
        internal Vector3 CurrentWindVelocity { get; private set; }
        internal LightningSample WindowStrike { get; private set; } = LightningSample.None;
        public Transform ExteriorRoot { get; private set; }
        public CityFogField FogField { get; private set; }
        public Transform RainAnchor { get; private set; }
        public CityRainField RainField { get; private set; }
        public BoxCollider RainShelter { get; private set; }
        public CityRainSoundPlayer RainSound { get; private set; }
        public CityLightningFlashLight LightningFlash
        {
            get;
            private set;
        }
        public CityThunderSoundPlayer ThunderSound
        {
            get;
            private set;
        }
        public CityNightAtmosphere ExteriorLighting { get; private set; }
        public CityPedestrianDirector Pedestrians { get; private set; }
        public CityBalconySmokerRuntime BalconySmokers
        {
            get;
            private set;
        }
        public Volume CityPostProcessVolume { get; private set; }
        public VolumeProfile RuntimeCityProfile => runtimeCityProfile;

        public void Initialize(
            Camera camera,
            HomeFixedCameraController cameraController,
            Transform exteriorRoot,
            CityNightWorldResult exteriorNight,
            HomeExteriorContextPlan exteriorContext,
            Transform player,
            HomeBalconyLayoutPlan balcony,
            HomeInteriorLayoutPlan interior,
            int citySeed)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The Home balcony exterior atmosphere is already initialized.");
            }

            targetCamera = camera != null
                ? camera
                : throw new ArgumentNullException(nameof(camera));
            fixedCamera = cameraController != null
                ? cameraController
                : throw new ArgumentNullException(nameof(cameraController));
            ExteriorRoot = exteriorRoot != null
                ? exteriorRoot
                : throw new ArgumentNullException(nameof(exteriorRoot));
            if (exteriorNight == null)
            {
                throw new ArgumentNullException(nameof(exteriorNight));
            }
            if (exteriorContext == null)
            {
                throw new ArgumentNullException(nameof(exteriorContext));
            }
            if (player == null)
            {
                throw new ArgumentNullException(nameof(player));
            }
            if (balcony == null)
            {
                throw new ArgumentNullException(nameof(balcony));
            }
            if (interior == null)
            {
                throw new ArgumentNullException(nameof(interior));
            }

            homeLot = exteriorContext.PlayerHome;
            streetViewRange = CityStreetViewRange.Install(targetCamera);
            homeVisibility = VisibilitySnapshot.Capture(targetCamera);
            homeLighting = LightingSnapshot.Capture();
            BuildExteriorFog(player, citySeed);
            BuildExteriorRain(interior, balcony, citySeed);
            BuildExteriorLighting(
                exteriorNight,
                exteriorContext,
                player);

            BuildCityPostProcessVolume();
            CityWetSurfaceRegistry.InitializeOrResume(
                CityEternalRainShaper.FloorIntensity(
                    GameWeatherRules.EvaluateCurrent().RainIntensity),
                ResolveAbsoluteGameMinutes());
            IsInitialized = true;
            RefreshVisibility(true);
        }

        public void RefreshImmediate()
        {
            if (IsInitialized)
            {
                RefreshVisibility(true);
            }
        }

        public void BindPedestrians(
            CityPedestrianDirector pedestrianDirector)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "Initialize the Home balcony exterior atmosphere first.");
            }

            if (Pedestrians != null)
            {
                throw new InvalidOperationException(
                    "The Home balcony pedestrians are already bound.");
            }

            Pedestrians = pedestrianDirector != null
                ? pedestrianDirector
                : throw new ArgumentNullException(
                    nameof(pedestrianDirector));
            SetPedestriansActive(IsBalconyVisibilityActive);
        }

        public void BindBalconySmokers(
            CityBalconySmokerRuntime balconySmokers)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "Initialize the Home balcony exterior atmosphere first.");
            }

            if (BalconySmokers != null)
            {
                throw new InvalidOperationException(
                    "The Home balcony smokers are already bound.");
            }

            BalconySmokers = balconySmokers ??
                throw new ArgumentNullException(nameof(balconySmokers));
            SetBalconySmokersVisible(IsBalconyVisibilityActive);
        }

        public void ApplyExteriorLighting(
            DayNightVisualSample sample,
            bool updateEnvironment = false)
        {
            exteriorLightingSample = sample;
            hasExteriorLightingSample = true;
            RuntimeSceneSetup.ApplyCityExteriorGrade(
                cityColorAdjustments, cityTones, sample.NightFactor);
            if (!IsInitialized || !IsBalconyVisibilityActive)
            {
                return;
            }

            CityDayNightController.ApplySkyFog(targetCamera, sample.NightFactor);
            RuntimeSceneSetup.ApplyCityExteriorLighting(
                sample,
                updateEnvironment);
        }

        public void BindLightingPresentation(CityLightingPresentation presentation)
        {
            if (!IsInitialized) throw new InvalidOperationException("Initialize the balcony atmosphere first.");
            if (localLighting != null) throw new InvalidOperationException("The balcony lighting is already bound.");
            localLighting = presentation != null ? presentation : throw new ArgumentNullException(nameof(presentation));
            localLighting.enabled = IsBalconyVisibilityActive;
        }

        private void OnEnable()
        {
            if (IsInitialized)
            {
                RefreshVisibility(true);
            }
        }

        private void Update()
        {
            if (!IsInitialized)
            {
                return;
            }

            RefreshVisibility(false);

            // The balcony looks at the CITY, and in the city it never stops
            // raining: the same floor the city scene itself applies, or the
            // two views of one sky would disagree.
            float rain = CityEternalRainShaper.FloorIntensity(GameWeatherRules.EvaluateCurrent().RainIntensity);
            RainField.SetIntensity(rain);
            CityWetSurfaceRegistry.Advance(
                rain,
                GameSessionState.IsGameTimeRunning
                    ? Time.deltaTime
                    : 0f,
                ResolveAbsoluteGameMinutes());
            // The schedule's wind blows along CITY axes; the street below
            // is that city turned so the facade faces +X, and the streaks
            // must lean the way the city's own do.
            WindSample gust = CityWindField.GustForHome(GameWeatherRules.EvaluateCurrentWind(), homeLot);
            CityClothWindRegistry.SetCityWind(gust);
            Vector3 windVelocity = gust.Velocity(GameWeatherRules.WindSpeedAtFullStrength);
            CurrentWindVelocity = windVelocity;
            RainField.SetWindDrift(
                new Vector2(windVelocity.x, windVelocity.z));
            FogField.SetWindDrift(new Vector2(windVelocity.x, windVelocity.z));
            RainSound.SetIntensity(
                IsBalconyVisibilityActive
                    ? rain
                    : 0f);
            ApplyLightning();
        }

        private void ApplyLightning()
        {
            bool timeFlowing =
                GameSessionState.IsGameTimeRunning &&
                Time.timeScale > 0f;
            LightningSample sample =
                timeFlowing
                    ? GameWeatherRules.EvaluateCurrentLightning()
                    : LightningSample.None;
            // Indoors the sash projector carries the same strike. A directional
            // flash would light the hallway and bathroom through solid walls.
            WindowStrike = sample;
            LightningFlash.Apply(IsBalconyVisibilityActive ? sample : LightningSample.None);
            if (!sample.IsFlashing ||
                sample.StrikeId == lastThunderStrikeId)
            {
                return;
            }

            lastThunderStrikeId = sample.StrikeId;
            ThunderSound.PlayStrike(
                sample.DistanceFactor,
                sample.AzimuthDegrees,
                targetCamera.transform.position, indoors: !IsBalconyVisibilityActive);
        }

        private static double ResolveAbsoluteGameMinutes()
        {
            return (GameSessionState.GameDayIndex *
                    GameTimeDayNightRules.MinutesPerDay) +
                   GameSessionState.GameTimeOfDayMinutes;
        }

        private void OnDisable()
        {
            WindowStrike = LightningSample.None;
            if (ThunderSound) ThunderSound.StopAll();
            SetPedestriansActive(false);
            SetBalconySmokersVisible(false);
            RestoreHomeVisibility();
        }

        private void OnDestroy()
        {
            SetPedestriansActive(false);
            SetBalconySmokersVisible(false);
            RestoreHomeVisibility();
            DestroyCityPostProcessProfile();
            IsInitialized = false;
        }

        private void BuildExteriorFog(Transform player, int citySeed)
        {
            GameObject fogObject = new GameObject(
                "Home Exterior Fog Field");
            fogObject.transform.SetParent(ExteriorRoot, false);
            FogField = fogObject.AddComponent<CityFogField>();
            FogField.InitializeStreet(player, citySeed);
            FogField.BindOutdoorVolume(targetCamera, Rendering.OutdoorFogProfile.City);

            GameObject rainSoundObject = new GameObject(
                "Home Exterior Rain Sound");
            rainSoundObject.transform.SetParent(ExteriorRoot, false);
            RainSound =
                rainSoundObject.AddComponent<CityRainSoundPlayer>();
            GameObject lightningObject = new GameObject(
                "Home Exterior Lightning Flash");
            lightningObject.transform.SetParent(ExteriorRoot, false);
            LightningFlash = lightningObject
                .AddComponent<CityLightningFlashLight>();
            GameObject thunderObject = new GameObject(
                "Home Exterior Thunder Sound");
            thunderObject.transform.SetParent(ExteriorRoot, false);
            ThunderSound = thunderObject
                .AddComponent<CityThunderSoundPlayer>();
        }

        private void BuildExteriorRain(
            HomeInteriorLayoutPlan interior,
            HomeBalconyLayoutPlan balcony,
            int citySeed)
        {
            GameObject anchorObject = new GameObject(
                "Home Exterior Rain Anchor");
            RainAnchor = anchorObject.transform;
            RainAnchor.SetParent(ExteriorRoot, false);
            RainAnchor.localPosition = new Vector3(
                HomeExteriorViewBuilder.ExteriorMinimumX +
                RainAnchorDepth,
                balcony.StreetGroundY,
                PlayerHomeBalconyGeometry.BalconyCenterZ);

            GameObject rainObject = new GameObject(
                "Home Exterior Rain Field");
            rainObject.transform.SetParent(ExteriorRoot, false);
            RainField = rainObject.AddComponent<CityRainField>();
            RainField.Initialize(
                RainAnchor,
                CityNightResources.AtmosphereMaterial,
                citySeed,
                CityEternalRainShaper.FloorIntensity(
                    GameWeatherRules.EvaluateCurrent().RainIntensity));
            RainShelter = BuildRainShelter(interior, balcony);
            RainField.SetLocalShelters(new[] { RainShelter });
        }

        /// <summary>
        /// The hero's own building, as a volume rain dies in. The field is
        /// born on the facade plane, but the wind carries live streaks
        /// through it, and the room behind is glazed: through the ajar
        /// door and the window, a streak crossing the bedroom is in frame.
        /// The volume is the building's whole column, street to roof lip -
        /// what stands behind the solid facade was never visible, so
        /// killing it costs nothing, and the sky above the roof stays rain.
        /// It hangs off the atmosphere rather than the exterior view, which
        /// is collider-free by contract, and sits as a trigger on the
        /// Ignore Raycast layer so neither the hero's controller nor a
        /// default query ever meets it.
        /// </summary>
        private BoxCollider BuildRainShelter(
            HomeInteriorLayoutPlan interior,
            HomeBalconyLayoutPlan balcony)
        {
            GameObject shelterObject = new GameObject(
                "Home Building Rain Shelter");
            shelterObject.transform.SetParent(transform, false);
            shelterObject.transform.SetPositionAndRotation(
                ExteriorRoot.position,
                ExteriorRoot.rotation);
            shelterObject.layer =
                LayerMask.NameToLayer("Ignore Raycast");
            BoxCollider shelter =
                shelterObject.AddComponent<BoxCollider>();
            shelter.isTrigger = true;
            float back = interior.RoomBounds.xMin - RainShelterMargin;
            float front = HomeExteriorViewBuilder.ExteriorMinimumX;
            float bottom = balcony.StreetGroundY - RainShelterMargin;
            float top =
                PlayerHomeBalconyGeometry.PreferredBuildingHeight -
                PlayerHomeBalconyGeometry.ApartmentFloorElevation;
            float width =
                interior.RoomSize.y + RainShelterMargin * 2f;
            shelter.center = new Vector3(
                (back + front) * 0.5f,
                (bottom + top) * 0.5f,
                0f);
            shelter.size = new Vector3(
                front - back,
                top - bottom,
                width);
            return shelter;
        }

        private void BuildExteriorLighting(
            CityNightWorldResult exteriorNight,
            HomeExteriorContextPlan context,
            Transform lightingFocus)
        {
            var barLightPositions = new List<Vector3>();
            for (int index = 0;
                 index < context.NearbyLots.Count;
                 index++)
            {
                BuildingLot lot =
                    context.NearbyLots[index];
                if (!lot.IsBar ||
                    !lot.HasRoadFrontage)
                {
                    continue;
                }

                Vector3 frontage = new Vector3(
                    lot.FrontageDirection.x,
                    0f,
                    lot.FrontageDirection.y);
                Vector3 cityPosition =
                    lot.DoorPosition + frontage * 0.72f;
                cityPosition.y = 2.45f;
                Vector3 localPosition =
                    PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome,
                        cityPosition);
                if (localPosition.x <=
                    HomeExteriorViewBuilder.ExteriorMinimumX)
                {
                    continue;
                }

                barLightPositions.Add(
                    ExteriorRoot.TransformPoint(localPosition));
            }

            exteriorNight.InitializeAtmosphere(
                lightingFocus,
                barLightPositions);
            ExteriorLighting = exteriorNight.Atmosphere;
            SetExteriorLightingEnabled(false);
        }

        private void RefreshVisibility(bool force)
        {
            bool useCityVisibility =
                fixedCamera != null &&
                fixedCamera.isActiveAndEnabled &&
                fixedCamera.IsInitialized &&
                fixedCamera.ActiveShotKind ==
                HomeCameraShotKind.Balcony;
            if (useCityVisibility || force)
                RuntimeSceneSetup.ApplyCityExteriorGrade(
                    cityColorAdjustments, cityTones,
                    GameTimeDayNightRules.Evaluate(
                        GameSessionState.GameTimeOfDayMinutes).NightFactor);
            if (!force &&
                useCityVisibility ==
                IsBalconyVisibilityActive)
            {
                return;
            }

            if (useCityVisibility)
            {
                RuntimeSceneSetup.ApplyCityExteriorVisibility(targetCamera);
                SetExteriorLightingEnabled(true);
                DayNightVisualSample sample = hasExteriorLightingSample
                    ? exteriorLightingSample
                    : GameTimeDayNightRules.Evaluate(GameSessionState.GameTimeOfDayMinutes);
                CityDayNightController.ApplySkyFog(targetCamera, sample.NightFactor);
                RuntimeSceneSetup.ApplyCityExteriorLighting(sample);
                SetBalconyFogActive(true);
                RainField.RainRenderer.enabled = true;

                CityPostProcessVolume.weight = 1f;
                IsBalconyVisibilityActive = true;
                SetPedestriansActive(true);
                SetBalconySmokersVisible(true);
                return;
            }

            SetPedestriansActive(false);
            SetBalconySmokersVisible(false);
            SetBalconyFogActive(false);
            RainField.RainRenderer.enabled = false;

            // The delayed thunder belongs to the strike across the threshold.
            SetExteriorLightingEnabled(false);
            CityPostProcessVolume.weight = 0f;
            homeVisibility.Restore(targetCamera);
            homeLighting.Restore();
            IsBalconyVisibilityActive = false;
        }

        private void SetBalconyFogActive(bool active)
        {
            if (streetViewRange != null) streetViewRange.enabled = active;
            if (FogField == null || FogField.FogRenderer == null) return;
            FogField.FogRenderer.enabled = active;
            FogField.SetSheltered(!active);
            FogField.enabled = active;
        }

        private void SetPedestriansActive(bool active)
        {
            if (Pedestrians != null &&
                Pedestrians.enabled != active)
            {
                Pedestrians.enabled = active;
            }
        }

        private void SetBalconySmokersVisible(bool visible)
        {
            BalconySmokers?.SetVisible(visible);
        }

        private void RestoreHomeVisibility()
        {
            if (!IsInitialized ||
                !IsBalconyVisibilityActive)
            {
                return;
            }

            if (gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene())
            {
                homeVisibility.Restore(targetCamera);
                homeLighting.Restore();
            }
            SetExteriorLightingEnabled(false);
            if (CityPostProcessVolume != null)
            {
                CityPostProcessVolume.weight = 0f;
            }
            SetBalconyFogActive(false);
            if (RainField != null &&
                RainField.RainRenderer != null)
            {
                RainField.RainRenderer.enabled = false;
            }
            if (RainSound != null)
            {
                RainSound.SetIntensity(0f);
            }
            if (LightningFlash != null)
            {
                LightningFlash.Apply(LightningSample.None);
            }
            IsBalconyVisibilityActive = false;
        }

        private void SetExteriorLightingEnabled(
            bool lightingEnabled)
        {
            // Camera exclusion alone clears globals, but the hidden exterior
            // must also release material/layer leases and pending capture work.
            if (localLighting != null) localLighting.enabled = lightingEnabled;
            if (ExteriorLighting == null)
            {
                return;
            }

            ExteriorLighting.enabled = lightingEnabled;
            SetLightObjectsEnabled(
                ExteriorLighting.BarLights,
                lightingEnabled);
            SetLightObjectsEnabled(
                ExteriorLighting.StreetLightPool,
                lightingEnabled);
            if (lightingEnabled)
            {
                ExteriorLighting.RefreshImmediate();
            }
        }

        private static void SetLightObjectsEnabled(
            IReadOnlyList<Light> lights,
            bool lightingEnabled)
        {
            for (int index = 0;
                 index < lights.Count;
                 index++)
            {
                Light light = lights[index];
                if (light != null)
                {
                    light.gameObject.SetActive(lightingEnabled);
                }
            }
        }

        private void BuildCityPostProcessVolume()
        {
            GameObject volumeObject = new GameObject(
                "Home Balcony City Grade");
            volumeObject.transform.SetParent(transform, false);
            CityPostProcessVolume =
                volumeObject.AddComponent<Volume>();
            CityPostProcessVolume.isGlobal = true;
            CityPostProcessVolume.priority = 5f;
            CityPostProcessVolume.weight = 0f;
            runtimeCityProfile =
                RuntimeSceneSetup
                    .CreateCityNoirRuntimeProfile();
            CityPostProcessVolume.profile = runtimeCityProfile;
            runtimeCityProfile.TryGet(out cityColorAdjustments);
            cityTones = Rendering.WorldTonalGrade.Configure(runtimeCityProfile, 1f, 1f, 1f);
            volumeObject
                .AddComponent<DepthOfFieldSettingsBinder>()
                .Initialize(runtimeCityProfile);
        }

        private void DestroyCityPostProcessProfile()
        {
            if (runtimeCityProfile == null)
            {
                return;
            }

            if (CityPostProcessVolume != null)
            {
                CityPostProcessVolume.profile = null;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(runtimeCityProfile);
            }
            else
            {
                Object.DestroyImmediate(runtimeCityProfile);
            }

            runtimeCityProfile = null;
            cityColorAdjustments = null;
            cityTones = null;
        }

        private readonly struct VisibilitySnapshot
        {
            private VisibilitySnapshot(
                bool fog,
                Color fogColor,
                FogMode fogMode,
                float fogDensity,
                Color backgroundColor,
                float farClipPlane)
            {
                Fog = fog;
                FogColor = fogColor;
                FogMode = fogMode;
                FogDensity = fogDensity;
                BackgroundColor = backgroundColor;
                FarClipPlane = farClipPlane;
            }

            private bool Fog { get; }
            private Color FogColor { get; }
            private FogMode FogMode { get; }
            private float FogDensity { get; }
            private Color BackgroundColor { get; }
            private float FarClipPlane { get; }

            public static VisibilitySnapshot Capture(Camera camera)
            {
                return new VisibilitySnapshot(
                    RenderSettings.fog,
                    RenderSettings.fogColor,
                    RenderSettings.fogMode,
                    RenderSettings.fogDensity,
                    camera.backgroundColor,
                    camera.farClipPlane);
            }

            public void Restore(Camera camera)
            {
                RenderSettings.fog = Fog;
                RenderSettings.fogColor = FogColor;
                RenderSettings.fogMode = FogMode;
                RenderSettings.fogDensity = FogDensity;
                if (camera == null)
                {
                    return;
                }

                camera.backgroundColor = BackgroundColor;
                camera.farClipPlane = FarClipPlane;
            }
        }

        private readonly struct LightingSnapshot
        {
            private LightingSnapshot(
                Light sun,
                Quaternion sunRotation,
                Color sunColor,
                float sunIntensity,
                LightShadows sunShadows,
                float sunShadowStrength,
                SceneAmbientLight ambient,
                float reflectionIntensity)
            {
                Sun = sun;
                SunRotation = sunRotation;
                SunColor = sunColor;
                SunIntensity = sunIntensity;
                SunShadows = sunShadows;
                SunShadowStrength = sunShadowStrength;
                Ambient = ambient;
                ReflectionIntensity = reflectionIntensity;
            }

            private Light Sun { get; }
            private Quaternion SunRotation { get; }
            private Color SunColor { get; }
            private float SunIntensity { get; }
            private LightShadows SunShadows { get; }
            private float SunShadowStrength { get; }
            private SceneAmbientLight Ambient { get; }
            private float ReflectionIntensity { get; }

            public static LightingSnapshot Capture()
            {
                Light sun = RenderSettings.sun;
                return new LightingSnapshot(
                    sun,
                    sun != null
                        ? sun.transform.rotation
                        : Quaternion.identity,
                    sun != null
                        ? sun.color
                        : Color.black,
                    sun != null
                        ? sun.intensity
                        : 0f,
                    sun != null
                        ? sun.shadows
                        : LightShadows.None,
                    sun != null
                        ? sun.shadowStrength
                        : 0f,
                    SceneAmbientLight.Capture(),
                    RenderSettings.reflectionIntensity);
            }

            public void Restore()
            {
                RenderSettings.sun = Sun;
                if (Sun != null)
                {
                    Sun.transform.rotation = SunRotation;
                    Sun.color = SunColor;
                    Sun.intensity = SunIntensity;
                    Sun.shadows = SunShadows;
                    Sun.shadowStrength = SunShadowStrength;
                }

                Ambient.Restore();
                RenderSettings.reflectionIntensity =
                    ReflectionIntensity;
                DynamicGI.UpdateEnvironment();
            }
        }
    }
}
