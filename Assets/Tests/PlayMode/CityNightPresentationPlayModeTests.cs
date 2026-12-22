using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class CityNightPresentationPlayModeTests
    {
        private const float TimeoutSeconds = 15f;

        [Test]
        public void CityStreetRange_UsesUrpRadiusAcrossRefreshAndReactivation()
        {
            Assert.That(GraphicsSettings.currentRenderPipeline, Is.InstanceOf<UniversalRenderPipelineAsset>());
            float density = RenderSettings.fogDensity;
            Vector4 valley = Shader.GetGlobalVector("_CityValleyFog");
            var host = new GameObject("Street range test");
            try
            {
                var camera = host.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = 60f;
                camera.aspect = 16f / 9f;
                var visibility = host.AddComponent<CityAltitudeVisibility>();
                visibility.Initialize(camera, host.AddComponent<CityFogField>());
                visibility.Refresh(true);
                visibility.enabled = false;
                visibility.enabled = true;
                Assert.That(CityStreetViewRange.IsActive(camera), Is.True);
                Assert.That(camera.farClipPlane, Is.EqualTo(RuntimeSceneSetup.CityFarClipPlane));

                // Both bodies lie inside the frustum, only one inside the fog radius.
                var ray = Quaternion.Euler(0f, 35f, 0f) * Vector3.forward;
                var near = new Bounds(ray * (camera.farClipPlane - 3f), Vector3.one);
                var far = new Bounds(ray * (camera.farClipPlane + 3f), Vector3.one);
                Assert.That(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), far), Is.True);
                Assert.That(visibility.CanChangeAmbientBodyAt(near), Is.False);
                Assert.That(visibility.CanChangeAmbientBodyAt(far), Is.True);
                camera.GetComponent<CityStreetViewRange>().enabled = false;
                Assert.That(CityStreetViewRange.IsActive(camera), Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                host.SetActive(false);
                UnityEngine.Object.Destroy(host);
                RenderSettings.fogDensity = density;
                Shader.SetGlobalVector("_CityValleyFog", valley);
            }
        }

        [UnityTest]
        public IEnumerator CityNight_CreatesFogSharedGlowAndBudgetedFixtures()
        {
            GameSessionState.BeginNewGame();
            Assert.That(GameSessionState.TryStartGameTimeAt(0), Is.True);
            CityGameRoot city = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                root => city = root);
            var quay = city.Layout.River.Promenades[0];
            city.Player.Motor.Teleport(new Vector3(quay.Bounds.center.x,
                (quay.SouthY + quay.NorthY) * .5f + PlayerFactory.GroundedRootOffset, quay.Bounds.center.y));
            yield return null;

            Assert.That(city.IsInitialized, Is.True);
            Assert.That(city.PauseMenu, Is.Not.Null);
            Assert.That(city.PauseMenu.IsInitialized, Is.True);
            Assert.That(city.Inventory, Is.Not.Null);
            Assert.That(city.Inventory.IsInitialized, Is.True);
            Assert.That(
                GameAudioMixer.CurrentProfile,
                Is.EqualTo(GameAudioProfile.City));
            Assert.That(RenderSettings.fog, Is.True);
            Assert.That(
                RenderSettings.fogMode,
                Is.EqualTo(FogMode.ExponentialSquared));
            Assert.That(
                RenderSettings.fogDensity,
                Is.EqualTo(RuntimeSceneSetup.CityFogDensity).Within(0.0001f));
            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(
                Camera.main.clearFlags,
                Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(Camera.main.allowMSAA, Is.False);
            Assert.That(
                Camera.main.farClipPlane,
                Is.EqualTo(RuntimeSceneSetup.CityFarClipPlane).Within(0.01f));
            Assert.That(CityStreetViewRange.IsActive(Camera.main), Is.True);
            Assert.That(
                Camera.main.backgroundColor,
                Is.EqualTo(RenderSettings.fogColor),
                "Empty pixels beyond the finite city must resolve to " +
                "terminal fog instead of exposing a dark world edge.");
            Assert.That(
                Camera.main.backgroundColor.maxColorComponent,
                Is.GreaterThan(0f).And.LessThan(RuntimeSceneSetup.CityFogColor.maxColorComponent));
            Assert.That(RenderSettings.sun, Is.Not.Null);
            Assert.That(
                RenderSettings.sun.shadowStrength,
                Is.EqualTo(RuntimeSceneSetup.CityShadowStrength)
                    .Within(0.001f));
            Assert.That(
                RenderSettings.sun.shadows,
                Is.EqualTo(LightShadows.Soft));
            AssertPlayerShadow(city.Player);
            AssertCityDecorations(city.World, city.Layout);

            // The city scene now spawns extra runtime volumes (the
            // cinematic depth-of-field owner, the intoxication lens),
            // so the noir grade must be located by its authored
            // profile instead of by any-volume lookup.
            Volume volume = null;
            Volume[] volumes =
                UnityEngine.Object.FindObjectsByType<Volume>();
            for (int index = 0; index < volumes.Length; index++)
            {
                if (volumes[index].isGlobal &&
                    volumes[index].sharedProfile != null &&
                    volumes[index].sharedProfile.name ==
                    "CityNoirVolumeProfile")
                {
                    volume = volumes[index];
                    break;
                }
            }

            Assert.That(volume, Is.Not.Null);
            Assert.That(
                volume.sharedProfile.TryGet(out Bloom bloom),
                Is.True);
            Assert.That(bloom.threshold.value, Is.EqualTo(0.60f));
            Assert.That(bloom.intensity.value, Is.EqualTo(0.62f));
            Assert.That(bloom.scatter.value, Is.EqualTo(0.48f));
            Assert.That(bloom.clamp.value, Is.EqualTo(10f));
            Assert.That(bloom.highQualityFiltering.value, Is.False);
            Assert.That(
                volume.sharedProfile.TryGet(
                    out ColorAdjustments colorAdjustments),
                Is.True);
            Assert.That(
                colorAdjustments.postExposure.value,
                Is.EqualTo(0.62f));
            Assert.That(
                colorAdjustments.saturation.value,
                Is.EqualTo(-24f));
            Assert.That(
                volume.sharedProfile.TryGet(out Vignette vignette),
                Is.True);
            Assert.That(vignette.intensity.value, Is.EqualTo(0.10f));
            Assert.That(
                volume.sharedProfile.TryGet(out FilmGrain grain),
                Is.True);
            Assert.That(grain.intensity.value, Is.EqualTo(0.015f));
            Assert.That(
                volume.profile.TryGet(
                    out DepthOfField depthOfField),
                Is.True,
                "The city grade must carry the far-blur band on its " +
                "runtime profile clone.");
            Assert.That(
                depthOfField.mode.value,
                Is.EqualTo(DepthOfFieldMode.Gaussian));
            Assert.That(
                depthOfField.gaussianStart.value,
                Is.EqualTo(16f));
            Assert.That(
                depthOfField.gaussianEnd.value,
                Is.EqualTo(56f));
            Assert.That(
                volume.GetComponent<
                    BarPromenade.Rendering
                        .DepthOfFieldSettingsBinder>(),
                Is.Not.Null);

            CityNightWorldResult night = city.Night;
            Assert.That(night, Is.Not.Null);
            Assert.That(
                night.LampAnchors.Count,
                Is.EqualTo(night.Plan.StreetLamps.Count));
            Assert.That(night.LampAnchors.Count, Is.GreaterThan(0));
            Assert.That(night.TrafficSignals.Count, Is.GreaterThan(0));
            Collider[] nightColliders =
                night.Root.GetComponentsInChildren<Collider>(true);
            Assert.That(nightColliders, Is.Not.Empty);
            for (int index = 0; index < nightColliders.Length; index++)
            {
                Assert.That(nightColliders[index], Is.TypeOf<BoxCollider>());
                Assert.That(nightColliders[index].isTrigger, Is.False);
                Assert.That(
                    nightColliders[index].bounds.size.y,
                    Is.EqualTo(2.30f).Within(0.01f),
                    "Night fixtures must block only around their lower pole.");
            }

            CityNightAtmosphere atmosphere = night.Atmosphere;
            Assert.That(atmosphere, Is.Not.Null);
            Assert.That(night.FogField, Is.Not.Null);
            Assert.That(night.FogField.IsInitialized, Is.True);
            Assert.That(
                night.FogField.Particles.main.maxParticles,
                Is.EqualTo(CityFogField.MaximumParticles));
            Gradient fogVisibility = night.FogField.Particles
                .colorOverLifetime.color.gradient;
            Assert.That(
                fogVisibility.Evaluate(0.62f).a,
                Is.InRange(0.11f, 0.13f));
            Assert.That(
                night.FogField.FogRenderer.sharedMaterial,
                Is.SameAs(CityNightResources.StreetFogMaterial));
            Assert.That(
                atmosphere.RealtimeLightCount,
                Is.LessThanOrEqualTo(CityNightAtmosphere.MaximumRealtimeLights));
            Assert.That(atmosphere.BarLights.Count, Is.EqualTo(1));
            Assert.That(atmosphere.StreetLightPool.Count, Is.GreaterThanOrEqualTo(
                atmosphere.LampAnchors.Count + atmosphere.BusStopFixtures.Count * (2 + CityBusStopLighting.LightCount)));
            Light[] realtimeLights =
                night.Root.GetComponentsInChildren<Light>(true);
            Assert.That(
                realtimeLights,
                Has.Length.EqualTo(atmosphere.RealtimeLightCount));
            foreach (Light light in realtimeLights)
            {
                CityLightHalo halo = light.GetComponentInChildren<CityLightHalo>(true);
                if (halo != null)
                    Assert.That(halo.HaloRenderer.sharedMaterial, Is.SameAs(CityNightResources.AtmosphereMaterial));
            }

            // Only the bar lights still show their own halos: the
            // pooled spots bring light alone, because every fixed
            // lamp now carries its own always-on halo and a pooled
            // arrival must not double the blob.
            for (int index = 0;
                 index < atmosphere.BarLights.Count;
                 index++)
            {
                CityLightHalo barHalo = atmosphere.BarLights[index]
                    .GetComponentInChildren<CityLightHalo>(true);
                Assert.That(barHalo, Is.Not.Null);
                Assert.That(barHalo.IsVisible, Is.True);
            }

            for (int index = 0; index < atmosphere.LampAnchors.Count; index++)
            {
                Light streetLight = atmosphere.GetLightForAnchor(index);
                Transform anchor = atmosphere.LampAnchors[index];
                bool bareBulb = anchor.name == CityResidentialEntranceLighting.LightAnchorName ||
                    anchor.name == "IndustrialTaskLight_CourtyardEntrance";
                Assert.That(streetLight.type, Is.EqualTo(bareBulb ? LightType.Point : LightType.Spot), anchor.name);
                if (!bareBulb)
                    Assert.That(streetLight.innerSpotAngle, Is.LessThan(streetLight.spotAngle), anchor.name);
                Assert.That(streetLight.transform.position, Is.EqualTo(anchor.position));
            }

            for (int index = 0;
                 index < atmosphere.BarLights.Count;
                 index++)
            {
                Assert.That(
                    atmosphere.BarLights[index].type,
                    Is.EqualTo(LightType.Point));
            }

            Material sharedGlow = CityNightResources.EmissiveMaterial;
            Renderer[] renderers =
                night.Root.GetComponentsInChildren<Renderer>(true);
            int fixtureBatchCount = 0;
            int bulbBatchCount = 0;
            Material sharedFixtureMaterial = null;
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer.name == "Imported Street Lamp Fixtures")
                {
                    fixtureBatchCount++;
                    Assert.That(
                        renderer.transform.parent.name.StartsWith(
                            "Street Lamp Chunk ",
                            StringComparison.Ordinal),
                        Is.True);
                    Assert.That(
                        renderer.GetComponent<MeshFilter>().sharedMesh.name,
                        Is.EqualTo(
                            "Imported Street Lamp Fixtures Combined Mesh"));
                    if (sharedFixtureMaterial == null)
                    {
                        sharedFixtureMaterial = renderer.sharedMaterial;
                    }

                    Assert.That(
                        renderer.sharedMaterial,
                        Is.SameAs(sharedFixtureMaterial));
                    continue;
                }

                if (renderer.name == "Street Lamp Bulbs")
                {
                    bulbBatchCount++;
                    Assert.That(
                        renderer.transform.parent.name.StartsWith(
                            "Street Lamp Chunk ",
                            StringComparison.Ordinal),
                        Is.True);
                    Assert.That(
                        renderer.GetComponent<MeshFilter>().sharedMesh.name,
                        Is.EqualTo(
                            "Street Lamp Bulbs Combined Mesh"));
                    Assert.That(
                        renderer.sharedMaterial,
                        Is.SameAs(sharedGlow));
                    continue;
                }

                Assert.That(
                    renderer.name,
                    Is.Not.EqualTo("Pole")
                        .And.Not.EqualTo("Lamp Arm")
                        .And.Not.EqualTo("Lamp Hood")
                        .And.Not.EqualTo("Glowing Bulb"));
            }

            Assert.That(fixtureBatchCount, Is.GreaterThan(0));
            Assert.That(
                bulbBatchCount,
                Is.EqualTo(fixtureBatchCount));
            Assert.That(
                bulbBatchCount,
                Is.LessThan(night.Plan.StreetLamps.Count));
            for (int index = 0;
                 index < night.LampAnchors.Count;
                 index++)
            {
                Transform anchor = night.LampAnchors[index];
                Assert.That(
                    anchor.name,
                    Does.StartWith("Street Lamp Anchor ").Or.StartWith(RidgeParkingPlan.LampAnchorPrefix));
                Assert.That(anchor.childCount, Is.Zero);
                Assert.That(anchor.GetComponent<Renderer>(), Is.Null);
            }

            TrafficSignalController signal = night.TrafficSignals[0];
            Assert.That(
                signal.AmberHalos.Count,
                Is.EqualTo(signal.AmberLenses.Count));
            signal.ApplyTime(-signal.PhaseOffset);
            Assert.That(signal.IsLit, Is.True);
            for (int index = 0; index < signal.AmberHalos.Count; index++)
            {
                Assert.That(signal.AmberHalos[index].IsVisible, Is.True);
            }

            signal.ApplyTime(
                TrafficSignalController.BlinkPeriod * 0.8f -
                signal.PhaseOffset);
            Assert.That(signal.IsLit, Is.False);
            for (int index = 0; index < signal.AmberLenses.Count; index++)
            {
                Assert.That(
                    signal.AmberLenses[index].sharedMaterial,
                    Is.SameAs(sharedGlow));
                Assert.That(
                    signal.AmberHalos[index].IsVisible,
                    Is.False);
            }
        }

        [UnityTest]
        public IEnumerator CityDayNight_ChangesLightingAndHazeColourAtFixedDensity()
        {
            Time.timeScale = 0f;
            GameSessionState.BeginNewGame();
            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);

            CityGameRoot city = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                root => city = root);
            yield return null;

            Assert.That(city.DayNight, Is.Not.Null);
            Assert.That(city.DayNight.IsInitialized, Is.True);
            Assert.That(city.Night.FogField, Is.Not.Null);
            CityFogField fogField = city.Night.FogField;
            ParticleSystem fogParticles = fogField.Particles;
            Material fogMaterial = fogField.FogRenderer.sharedMaterial;
            bool fogEnabled = RenderSettings.fog;
            Color fogColor = RenderSettings.fogColor;
            FogMode fogMode = RenderSettings.fogMode;
            float fogDensity = RenderSettings.fogDensity;
            Camera cityCamera = Camera.main;
            float farClipPlane = cityCamera.farClipPlane;
            Light directional = RenderSettings.sun;
            Assert.That(directional.shadows, Is.EqualTo(LightShadows.Soft));
            float nightIntensity = directional.intensity;
            Color nightAmbient = RenderSettings.ambientLight;
            float nightReflection =
                RenderSettings.reflectionIntensity;
            Material bulbSharedMaterial =
                city.Night.StreetLampBulbRenderers[0].sharedMaterial;
            Assert.That(
                city.World.OpenAreaDecorationPlan.YardSpotlight.HasValue,
                Is.True);
            HomeYardSpotlightDescriptor yardDescriptor =
                city.World.OpenAreaDecorationPlan.YardSpotlight.Value;
            Light[] openAreaLights = city.World.OpenAreaDecorationRoot
                .GetComponentsInChildren<Light>(true);
            Assert.That(openAreaLights, Has.Length.EqualTo(1));
            Light yardSpotlight = openAreaLights[0];
            Assert.That(
                yardSpotlight.transform.IsChildOf(
                    city.Night.Root.transform),
                Is.False,
                "The permanent yard light must stay outside NightFactor.");
            if (city.YardWheelchair != null)
            {
                Assert.That(
                    yardSpotlight.transform.IsChildOf(
                        city.YardWheelchair.transform),
                    Is.False,
                    "The passive wheelchair prefab must not own the light.");
            }

            AssertYardSpotlightMatchesPlan(
                yardSpotlight,
                yardDescriptor);

            GameSessionState.AdvanceGameTime((float)(360f / GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime();

            Assert.That(GameSessionState.GameHour, Is.EqualTo(12));
            Assert.That(GameSessionState.GameMinute, Is.EqualTo(0));
            Assert.That(directional.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(
                directional.intensity,
                Is.GreaterThan(nightIntensity));
            Assert.That(
                RenderSettings.ambientLight,
                Is.Not.EqualTo(nightAmbient));
            Assert.That(
                RenderSettings.reflectionIntensity,
                Is.GreaterThan(nightReflection));
            Assert.That(city.Night.NightFactor, Is.EqualTo(0f));
            Assert.That(
                city.Night.Atmosphere.NightFactor,
                Is.EqualTo(0f));
            Light[] dayNightLights = city.Night.Root
                .GetComponentsInChildren<Light>(true);
            Assert.That(
                dayNightLights,
                Has.Length.EqualTo(
                    city.Night.Atmosphere.RealtimeLightCount));
            // The bar halo follows the day floor. Street fixtures can
            // own their halos separately and retain their local controls.
            foreach (Light light in city.Night.Atmosphere.BarLights)
            {
                CityLightHalo halo =
                    light.GetComponentInChildren<CityLightHalo>(true);
                Assert.That(halo, Is.Not.Null, light.name);
                Assert.That(
                    halo.IntensityFactor,
                    Is.EqualTo(GameTimeDayNightRules.DayFixtureFloor)
                        .Within(0.001f),
                    "The fog halo is never taken away.");
            }
            CollectionAssert.DoesNotContain(
                dayNightLights,
                yardSpotlight);
            AssertYardSpotlightMatchesPlan(
                yardSpotlight,
                yardDescriptor);

            Renderer bulb = city.Night.StreetLampBulbRenderers[0];
            Assert.That(
                bulb.sharedMaterial,
                Is.SameAs(bulbSharedMaterial));
            var bulbProperties = new MaterialPropertyBlock();
            bulb.GetPropertyBlock(bulbProperties);
            Color dayBulbColor = bulbProperties.GetColor(
                Shader.PropertyToID("_BaseColor"));

            // The bulb used to render pure black at noon, and this
            // assertion pinned that. §20 repealed it: the day takes a
            // third off the filament, no more.
            Assert.That(
                dayBulbColor.maxColorComponent,
                Is.GreaterThan(0.001f),
                "A street lamp burns at noon.");

            int stableDayApplicationCount =
                city.DayNight.VisualApplicationCount;
            int stableAssignedStreetLights =
                city.Night.Atmosphere.AssignedStreetLightCount;
            var stableLightPoses = new List<(Vector3, Quaternion)>();
            for (int index = 0;
                 index < city.Night.Atmosphere.StreetLightPool.Count;
                 index++)
            {
                Transform pooled =
                    city.Night.Atmosphere.StreetLightPool[index].transform;
                stableLightPoses.Add(
                    (pooled.position, pooled.rotation));
            }

            Quaternion stableSunRotation = directional.transform.rotation;
            directional.transform.hasChanged = false;
            GameSessionState.AdvanceGameTime((float)(1f / GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime();
            city.Night.Atmosphere.RefreshImmediate();
            Assert.That(
                city.DayNight.AppliedMinute,
                Is.EqualTo(12 * 60 + 1));
            Assert.That(directional.shadows, Is.EqualTo(LightShadows.Soft));

            // The sun MOVES now, so a minute of daylight is no longer a
            // no-op and this test used to assert that it was. It has to
            // apply, and the thing that must actually move is the sun's
            // pose - a quarter degree of hour angle, small but real.
            // What the test is about survives untouched below: the fog,
            // the lamp assignment and every pooled pose stay put.
            Assert.That(
                city.DayNight.VisualApplicationCount,
                Is.EqualTo(stableDayApplicationCount + 1),
                "A daytime minute must re-apply, because the sun moved.");
            Assert.That(directional.transform.hasChanged, Is.True);
            float sweep = Quaternion.Angle(
                stableSunRotation,
                directional.transform.rotation);
            Assert.That(
                sweep,
                Is.InRange(0.05f, 1f),
                "One game minute is a quarter degree of hour angle, not " +
                "a jump and not nothing.");

            Assert.That(
                city.Night.Atmosphere.AssignedStreetLightCount,
                Is.EqualTo(stableAssignedStreetLights),
                "A daytime minute must not change how many lamps are lit.");
            for (int index = 0;
                 index < city.Night.Atmosphere.StreetLightPool.Count;
                 index++)
            {
                Transform pooled =
                    city.Night.Atmosphere.StreetLightPool[index].transform;
                Assert.That(
                    Vector3.Distance(
                        pooled.position,
                        stableLightPoses[index].Item1),
                    Is.LessThan(0.001f),
                    $"Pooled street light {index} moved during a daytime " +
                    "minute.");
                Assert.That(
                    Quaternion.Angle(
                        pooled.rotation,
                        stableLightPoses[index].Item2),
                    Is.LessThan(0.01f),
                    $"Pooled street light {index} turned during a daytime " +
                    "minute.");
            }

            city.Night.SetNightFactor(0.000095f);
            Assert.That(
                city.Night.Atmosphere.BarLights[0].enabled,
                Is.True, "The bar entrance fixture stays on across the night pool refresh threshold.");
            city.Night.SetNightFactor(0.000104f);
            Assert.That(
                city.Night.Atmosphere.BarLights[0].enabled,
                Is.True);
            city.Night.SetNightFactor(0f, true);

            TrafficSignalController signal =
                city.Night.TrafficSignals[0];
            signal.ApplyTime(-signal.PhaseOffset);
            Assert.That(signal.IsLit, Is.True);
            Assert.That(signal.AmberHalos[0].IsVisible, Is.True);
            AssertCityFogAtFixedElevation(
                city,
                fogField,
                fogParticles,
                fogMaterial,
                fogEnabled,
                RuntimeSceneSetup.CityFogColor,
                fogMode,
                fogDensity,
                cityCamera,
                farClipPlane);

            GameSessionState.AdvanceGameTime((float)(479f / GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime();

            Assert.That(GameSessionState.GameHour, Is.EqualTo(20));
            Assert.That(GameSessionState.GameMinute, Is.EqualTo(0));
            Assert.That(directional.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(
                directional.intensity,
                Is.EqualTo(nightIntensity).Within(0.0001f));
            Vector4 ambientDifference = (Vector4)RenderSettings.ambientLight - (Vector4)nightAmbient;
            Assert.That(ambientDifference.sqrMagnitude, Is.LessThan(.00001f * .00001f));
            Assert.That(
                RenderSettings.reflectionIntensity,
                Is.EqualTo(nightReflection).Within(0.0001f));
            Assert.That(city.Night.NightFactor, Is.EqualTo(1f));
            Assert.That(
                city.Night.Atmosphere.NightFactor,
                Is.EqualTo(1f));
            Assert.That(
                city.Night.Atmosphere.BarLights[0].enabled,
                Is.True);
            AssertYardSpotlightMatchesPlan(
                yardSpotlight,
                yardDescriptor);
            CityLightHalo restoredBarHalo =
                city.Night.Atmosphere.BarLights[0]
                    .GetComponentInChildren<CityLightHalo>(true);
            Assert.That(restoredBarHalo.IntensityFactor, Is.EqualTo(1f));
            Assert.That(restoredBarHalo.IsVisible, Is.True);
            AssertCityFogAtFixedElevation(
                city,
                fogField,
                fogParticles,
                fogMaterial,
                fogEnabled,
                fogColor,
                fogMode,
                fogDensity,
                cityCamera,
                farClipPlane);
        }

        [UnityTearDown]
        public IEnumerator RestoreTimeScale()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        [UnityTest]
        public IEnumerator City_PlayerStepsFromParkLawnOntoRaisedPath()
        {
            CityGameRoot city = null;
            yield return LoadSceneAndWaitForRoot<CityGameRoot>(
                SceneIds.City,
                root => city = root);
            yield return null;

            Assert.That(city.IsInitialized, Is.True);
            Transform ground = city.World.Root.transform.Find("City Ground");
            Assert.That(ground, Is.Not.Null);
            MeshCollider[] groundColliders = ground.GetComponentsInChildren<MeshCollider>();
            Assert.That(groundColliders, Is.Not.Empty);
            foreach (MeshCollider collider in groundColliders)
            {
                Assert.That(collider.enabled, Is.True, collider.name);
                Assert.That(collider.GetComponent<MeshRenderer>().enabled, Is.True, collider.name);
                Assert.That(collider.sharedMesh, Is.SameAs(collider.GetComponent<MeshFilter>().sharedMesh), collider.name);
            }

            CharacterController controller =
                city.Player.GameObject.GetComponent<
                    CharacterController>();
            Assert.That(controller, Is.Not.Null);

            bool foundSample = false;
            RoadEdge sampleEdge = default;
            Vector3 sampleCenter = Vector3.zero;
            for (int index = 0;
                 index < city.Layout.RoadEdges.Count;
                 index++)
            {
                RoadEdge edge = city.Layout.RoadEdges[index];
                if (city.Layout.GetPathKind(edge) !=
                    CityPathKind.ParkPath)
                {
                    continue;
                }

                Vector3 center =
                    (city.Layout.GetNodeWorldPosition(edge.A) +
                     city.Layout.GetNodeWorldPosition(edge.B)) *
                    0.5f;
                bool liesOnCentralCross =
                    Mathf.Abs(
                        center.x -
                        city.Layout.Park.Center.x) < 0.01f ||
                    Mathf.Abs(
                        center.z -
                        city.Layout.Park.Center.z) < 0.01f;
                Vector3 centerOffset =
                    center - city.Layout.Park.Center;
                if (!liesOnCentralCross ||
                    centerOffset.sqrMagnitude < 11f * 11f ||
                    !city.Layout.Park.WalkableBounds.Contains(
                        new Vector2(center.x, center.z)))
                {
                    continue;
                }

                foundSample = true;
                sampleEdge = edge;
                sampleCenter = center;
                break;
            }

            Assert.That(
                foundSample,
                Is.True,
                "The park needs a raised path sample away from its plaza.");

            Vector3 perpendicular = sampleEdge.IsHorizontal
                ? Vector3.forward
                : Vector3.right;
            float startOffset =
                CityGenerationSettings.Default.RoadWidth * 0.5f +
                controller.radius +
                1.25f;
            Vector3 lawnStart =
                sampleCenter + perpendicular * startOffset;
            Rect walkableBounds =
                city.Layout.Park.WalkableBounds;
            if (!walkableBounds.Contains(
                    new Vector2(lawnStart.x, lawnStart.z)))
            {
                perpendicular = -perpendicular;
                lawnStart =
                    sampleCenter + perpendicular * startOffset;
            }

            Assert.That(
                walkableBounds.Contains(
                    new Vector2(lawnStart.x, lawnStart.z)),
                Is.True);
            Assert.That(
                city.World.WalkableArea.Contains(
                    lawnStart,
                    controller.radius),
                Is.True);
            Assert.That(
                CityTerrainSurfacePlan.TrySampleGroundTop(
                    city.Layout,
                    new Vector2(lawnStart.x, lawnStart.z),
                    out float plannedLawnTopY,
                    out CitySurfaceDescriptor lawnSurface),
                Is.True);
            Assert.That(
                lawnSurface.Kind,
                Is.EqualTo(CitySurfaceKind.ParkGround));
            float plannedPathTopY =
                city.Layout.ElevationPlan.SampleRoadDatum(
                    sampleEdge,
                    0.5f) +
                CityStreetSurfacePlanner.RoadTop;
            Assert.That(
                plannedPathTopY - plannedLawnTopY,
                Is.GreaterThanOrEqualTo(-0.001f));
            Assert.That(
                plannedPathTopY - plannedLawnTopY,
                Is.LessThan(controller.stepOffset));

            Physics.SyncTransforms();
            RaycastHit[] lawnHits = Physics.RaycastAll(
                lawnStart + Vector3.up * 3f,
                Vector3.down,
                6f);
            RaycastHit topSurfaceHit = default;
            bool foundTopSurface = false;
            for (int index = 0;
                 index < lawnHits.Length;
                 index++)
            {
                RaycastHit hit = lawnHits[index];
                Collider hitCollider = hit.collider;
                if (hitCollider == null ||
                    hitCollider.isTrigger ||
                    hitCollider == controller ||
                    (foundTopSurface &&
                     hit.point.y <= topSurfaceHit.point.y))
                {
                    continue;
                }

                topSurfaceHit = hit;
                foundTopSurface = true;
            }

            Assert.That(foundTopSurface, Is.True);
            Assert.That(groundColliders, Contains.Item(topSurfaceHit.collider));
            Assert.That(
                topSurfaceHit.point.y,
                Is.EqualTo(plannedLawnTopY).Within(0.01f));

            city.Player.Motor.enabled = false;
            city.Player.Motor.Teleport(
                new Vector3(
                    lawnStart.x,
                    topSurfaceHit.point.y + 1f,
                    lawnStart.z));
            Physics.SyncTransforms();
            controller.Move(Vector3.down * 2f);
            Physics.SyncTransforms();
            Assert.That(
                controller.transform.position.y,
                Is.EqualTo(
                    topSurfaceHit.point.y +
                    controller.skinWidth)
                    .Within(0.02f),
                "The controller must first settle on the park lawn.");

            for (int step = 0; step < 24; step++)
            {
                controller.Move(
                    -perpendicular * 0.08f +
                    Vector3.down * 0.02f);
            }

            Physics.SyncTransforms();
            Assert.That(
                controller.transform.position.y,
                Is.EqualTo(plannedPathTopY + controller.skinWidth)
                    .Within(0.02f),
                "The controller must climb onto the raised park path " +
                "instead of passing through it.");
        }

        [UnityTest]
        public IEnumerator BarInterior_DisablesExteriorFog()
        {
            GameSessionState.EnterBar("bar-night-smoke-test");
            BarInteriorRoot interior = null;
            yield return LoadSceneAndWaitForRoot<BarInteriorRoot>(
                SceneIds.BarInterior,
                root => interior = root);

            Assert.That(interior.IsInitialized, Is.True);
            Assert.That(interior.PauseMenu, Is.Not.Null);
            Assert.That(interior.PauseMenu.IsInitialized, Is.True);
            Assert.That(interior.Inventory, Is.Not.Null);
            Assert.That(interior.Inventory.IsInitialized, Is.True);
            if (interior.ArrivalPresentation.IsPlaying)
            {
                Assert.That(
                    interior.PauseMenu.Open(),
                    Is.False,
                    "The pause menu must not skip the arrival reveal.");
            }
            Assert.That(
                GameAudioMixer.CurrentProfile,
                Is.EqualTo(GameAudioProfile.Bar));
            Assert.That(RenderSettings.fog, Is.False);
            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(
                Camera.main.farClipPlane,
                Is.EqualTo(RuntimeSceneSetup.DefaultFarClipPlane)
                    .Within(0.01f));
            AssertPlayerShadow(interior.Player);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityNightAtmosphere>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityFogField>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityLightHalo>(
                    FindObjectsInactive.Include),
                Is.Empty);
        }

        private static IEnumerator LoadSceneAndWaitForRoot<T>(
            string sceneName,
            Action<T> capture)
            where T : Component
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(
                sceneName,
                LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!operation.isDone &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(operation.isDone, Is.True);
            deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                T root = UnityEngine.Object.FindAnyObjectByType<T>();
                if (root != null && (!(root is CityGameRoot city) || city.IsInitialized))
                {
                    capture(root);
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(
                $"Scene '{sceneName}' did not create {typeof(T).Name}.");
        }

        private static void AssertCityFogAtFixedElevation(
            CityGameRoot city,
            CityFogField fogField,
            ParticleSystem fogParticles,
            Material fogMaterial,
            bool fogEnabled,
            Color fogColor,
            FogMode fogMode,
            float fogDensity,
            Camera cityCamera,
            float farClipPlane)
        {
            Assert.That(city.Night.FogField, Is.SameAs(fogField));
            Assert.That(fogField.Particles, Is.SameAs(fogParticles));
            Assert.That(
                fogField.FogRenderer.sharedMaterial,
                Is.SameAs(fogMaterial));
            Assert.That(RenderSettings.fog, Is.EqualTo(fogEnabled));
            Color observedFog = RenderSettings.fogColor;
            Assert.That(observedFog.r, Is.EqualTo(fogColor.r).Within(.00001f));
            Assert.That(observedFog.g, Is.EqualTo(fogColor.g).Within(.00001f));
            Assert.That(observedFog.b, Is.EqualTo(fogColor.b).Within(.00001f));
            Assert.That(observedFog.a, Is.EqualTo(fogColor.a).Within(.00001f));
            Assert.That(RenderSettings.fogMode, Is.EqualTo(fogMode));
            Assert.That(
                RenderSettings.fogDensity,
                Is.EqualTo(fogDensity).Within(0.0001f));
            Assert.That(Camera.main, Is.SameAs(cityCamera));
            Assert.That(
                cityCamera.backgroundColor,
                Is.EqualTo(observedFog));
            Assert.That(
                cityCamera.farClipPlane,
                Is.EqualTo(farClipPlane).Within(0.0001f));
        }

        private static void AssertPlayerShadow(PlayerRuntime player)
        {
            Assert.That(
                player.Visual,
                Is.TypeOf<Player3DCharacterPresentation>());
            Assert.That(player.Visual.Renderers, Is.Not.Empty);
            var scarf = player.GameObject.GetComponentInChildren<PlayerScarfPresentation>(true);
            for (int index = 0;
                 index < player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer = player.Visual.Renderers[index];
                Assert.That(renderer, Is.Not.Null);
                Assert.That(
                    renderer.shadowCastingMode,
                    Is.EqualTo(scarf != null && scarf.Renderers.Contains(renderer)
                        ? ShadowCastingMode.TwoSided : ShadowCastingMode.On), renderer.name);
            }

            Assert.That(player.ContactShadow, Is.Not.Null);
            Assert.That(player.ContactShadow.IsInitialized, Is.True);
            Assert.That(
                player.ContactShadow.Renderer.sharedMaterial,
                Is.SameAs(PlayerShadowResources.ContactShadowMaterial));
        }

        private static void AssertCityDecorations(
            CityWorldResult world,
            CityLayout layout)
        {
            Assert.That(world, Is.Not.Null);
            Assert.That(world.DecorationPlan, Is.Not.Null);
            Assert.That(world.DecorationRoot, Is.Not.Null);
            Assert.That(
                world.DecorationPlan.Count,
                Is.GreaterThan(120).And.LessThanOrEqualTo(
                    CityDecorationPlan.MaximumDescriptorCount));
            Assert.That(
                world.DecorationPlan.GetCount(
                    CityDecorationAnchorKind.UrbanLandmark),
                Is.EqualTo(4));
            Assert.That(
                world.DecorationPlan.GetCount(
                    CityDecorationAnchorKind.ParkLandmark),
                Is.EqualTo(2));
            Assert.That(
                world.DecorationRoot.transform.parent,
                Is.SameAs(world.Root.transform));

            Renderer[] renderers =
                world.DecorationRoot.GetComponentsInChildren<Renderer>(
                    true).Where(renderer => renderer.GetComponentInParent<CityParkGazeboWorld>() == null).ToArray();
            Assert.That(renderers, Is.Not.Empty);
            Assert.That(renderers.Select(renderer => (renderer.transform.parent, renderer.name)).Distinct().Count(),
                Is.EqualTo(renderers.Length), "A chunk may draw each geometry and material batch once.");
            for (int index = 0; index < renderers.Length; index++)
            {
                Assert.That(renderers[index].transform.parent.name, Does.StartWith("City Detail Chunk "));
                Material material = renderers[index].sharedMaterial;
                Assert.That(material, Is.Not.Null);
                Assert.That(
                    material == RuntimePrimitiveFactory.DefaultMaterial ||
                    material == CityNightResources.EmissiveMaterial ||
                    material == GroundSurfaceAppearance.SharedMaterial ||
                    material.shader.name == CitySurfaceLibrary.ShaderName ||
                    material.shader.name == CitySurfaceLibrary.FoliageShaderName,
                    Is.True,
                    $"'{renderers[index].name}' must reuse a packaged " +
                    "shared decoration material.");
                Assert.That(
                    renderers[index].shadowCastingMode,
                    Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(renderers[index].receiveShadows, Is.False);
            }
            foreach (var family in renderers.Select(renderer => renderer.sharedMaterial)
                .GroupBy(material => (material.shader, material.name)))
            {
                Assert.That(family.Distinct().Count(), Is.EqualTo(1),
                    $"'{family.Key.name}' must share a single material across chunks.");
            }

            Collider[] decorationColliders =
                world.DecorationRoot.GetComponentsInChildren<Collider>(true)
                    .Where(collider => collider.GetComponentInParent<CityParkGazeboWorld>() == null).ToArray();
            Assert.That(decorationColliders, Is.Not.Empty);
            Assert.That(
                decorationColliders.Length,
                Is.LessThanOrEqualTo(
                    world.DecorationPlan.Count *
                    CityStaticCollisionBuilder.MaximumDecorationProxyCount));
            for (int index = 0;
                 index < decorationColliders.Length;
                 index++)
            {
                Assert.That(
                    decorationColliders[index],
                    Is.TypeOf<BoxCollider>());
                Assert.That(decorationColliders[index].isTrigger, Is.False);
                Transform proxy = decorationColliders[index].transform;
                Transform owner = proxy.name == "Attached Detail Collision" ? proxy.parent : proxy;
                Assert.That(
                    owner.name,
                    Does.StartWith("City Detail Chunk "),
                    "Logical collision proxies must stay on batched chunks.");
            }
            Assert.That(
                world.DecorationRoot.GetComponentsInChildren<Light>(true),
                Is.Empty);
            Assert.That(
                world.DecorationRoot.GetComponentsInChildren<AudioSource>(
                    true),
                Is.Empty);
            Assert.That(
                world.DecorationRoot.GetComponentsInChildren<ParticleSystem>(
                    true),
                Is.Empty);

            AssertDistrictPointsOfInterest(world, layout);
        }

        private static void AssertDistrictPointsOfInterest(
            CityWorldResult world,
            CityLayout layout)
        {
            GameObject root = world.DistrictPointOfInterestRoot;
            Assert.That(root, Is.Not.Null);
            Assert.That(
                root.transform.parent,
                Is.SameAs(world.Root.transform));
            Assert.That(
                layout.DistrictPointsOfInterest.Count,
                Is.EqualTo(4));
            Assert.That(
                root.transform.childCount,
                Is.EqualTo(
                    layout.DistrictPointsOfInterest.Count));

            string[] recipeNames =
            {
                "Old Town Waterworks Court",
                "Residential Drying Yard",
                "Industrial Cannery",
                "Nightlife Last Route Island"
            };
            int publicGroundCount = 0;
            int recipeCount = 0;
            Transform[] transforms =
                root.GetComponentsInChildren<Transform>(true);
            for (int index = 0; index < transforms.Length; index++)
            {
                Transform item = transforms[index];
                Assert.That(
                    item.name,
                    Is.Not.EqualTo("Building Mass"));
                Assert.That(
                    item.name.IndexOf(
                        "Fence",
                        StringComparison.OrdinalIgnoreCase),
                    Is.LessThan(0));
                Assert.That(
                    item.name.IndexOf(
                        "Gate",
                        StringComparison.OrdinalIgnoreCase),
                    Is.LessThan(0));
                if (item.name ==
                    CityDistrictPointOfInterestWorldBuilder
                        .PublicGroundName)
                {
                    publicGroundCount++;
                    Assert.That(
                        item.GetComponent<BoxCollider>(),
                        Is.Not.Null);
                }

                for (int recipe = 0;
                     recipe < recipeNames.Length;
                     recipe++)
                {
                    if (item.name == recipeNames[recipe])
                    {
                        recipeCount++;
                    }
                }
            }

            Assert.That(publicGroundCount, Is.EqualTo(3));
            Assert.That(recipeCount, Is.EqualTo(4));
            for (int descriptorIndex = 0;
                 descriptorIndex <
                 layout.DistrictPointsOfInterest.Count;
                 descriptorIndex++)
            {
                CityDistrictPointOfInterestDescriptor descriptor =
                    layout.DistrictPointsOfInterest[descriptorIndex];
                Transform site = root.transform.Find(
                    CityDistrictPointOfInterestWorldBuilder
                        .GetSiteName(descriptor.Id));
                Assert.That(site, Is.Not.Null);
                if (descriptor.Kind == CityDistrictPointOfInterestKind.IndustrialCannery)
                {
                    CityCanneryPlan cannery = CityCanneryPlan.Create(layout);
                    Transform recipe = site.Find("Industrial Cannery");
                    Assert.That(recipe, Is.Not.Null);
                    Assert.That(Vector3.Distance(recipe.position,cannery.Origin), Is.LessThan(.001f));
                    Assert.That(Quaternion.Angle(recipe.rotation,cannery.Rotation), Is.LessThan(.01f));
                    Assert.That(recipe.localScale, Is.EqualTo(Vector3.one));
                    Assert.That(recipe.Find("Hall"), Is.Not.Null);
                    Assert.That(recipe.Find("Yard"), Is.Not.Null);
                    Assert.That(CityWeighbridgeIndicatorRegistry.Find(CityWeighbridgeIndicatorRegistry.NeedleId), Is.Null);
                    continue;
                }
                Transform ground = site.Find(
                    CityDistrictPointOfInterestWorldBuilder
                        .PublicGroundName);
                Assert.That(ground, Is.Not.Null);
                Renderer groundRenderer =
                    ground.GetComponent<Renderer>();
                Assert.That(groundRenderer, Is.Not.Null);
                Assert.That(
                    groundRenderer.bounds.center.x,
                    Is.EqualTo(descriptor.PublicBounds.center.x)
                        .Within(0.01f));
                Assert.That(
                    groundRenderer.bounds.center.z,
                    Is.EqualTo(descriptor.PublicBounds.center.y)
                        .Within(0.01f));
                Assert.That(
                    groundRenderer.bounds.size.x,
                    Is.EqualTo(descriptor.PublicBounds.width)
                        .Within(0.01f));
                Assert.That(
                    groundRenderer.bounds.size.z,
                    Is.EqualTo(descriptor.PublicBounds.height)
                        .Within(0.01f));
                AssertApproachesHaveNoSolidObstacle(
                    site,
                    descriptor);
                AssertReadableDetailsFacePrimaryStreet(
                    site,
                    descriptor);
            }

            Assert.That(
                root.GetComponentsInChildren<Renderer>(true),
                Is.Not.Empty);
            Assert.That(
                root.GetComponentsInChildren<Collider>(true).Length,
                Is.GreaterThan(4));
            // The authored exceptions to the light-free public places:
            // the drying yard's night-scaled pole floodlight, the last
            // route island's mast floodlight, and - only where the island
            // found room to park the Ferryman's car - a second head on
            // that same mast turned on it. Each with its fog halo.
            Light[] siteLights =
                root.GetComponentsInChildren<Light>(true);
            var expectedLightNames = new List<string>
            {
                "Drying Yard Floodlight Light",
                "Island Mast Floodlight Light",
            };
            // Asked of the LAYOUT rather than of the lights that turned up,
            // or the count below would agree with whatever was built.
            for (int index = 0;
                 index < layout.DistrictPointsOfInterest.Count;
                 index++)
            {
                CityDistrictPointOfInterestDescriptor island =
                    layout.DistrictPointsOfInterest[index];
                if (island.Kind !=
                    CityDistrictPointOfInterestKind
                        .NightlifeLastRouteIsland)
                {
                    continue;
                }

                if (CityDistrictPointOfInterestWorldBuilder
                        .TryDescribeFerrymanCarStance(island, out _))
                {
                    expectedLightNames.Add("Ferryman Car Floodlight Light");
                }
            }

            foreach (string name in expectedLightNames)
                Assert.That(siteLights.Count(light => light.name == name), Is.EqualTo(1), name);
            var floodlightHalos = new List<CityLightHalo>();
            foreach (string expectedName in expectedLightNames)
            {
                Light floodlight = null;
                for (int index = 0; index < siteLights.Length; index++)
                {
                    if (siteLights[index].name == expectedName)
                    {
                        floodlight = siteLights[index];
                        break;
                    }
                }

                Assert.That(
                    floodlight,
                    Is.Not.Null,
                    $"Missing site floodlight '{expectedName}'.");
                Assert.That(
                    floodlight.type,
                    Is.EqualTo(LightType.Spot));
                Assert.That(
                    floodlight.shadows,
                    Is.EqualTo(LightShadows.None));
                CityLightHalo floodlightHalo =
                    floodlight.GetComponentInChildren<CityLightHalo>(
                        true);
                Assert.That(floodlightHalo, Is.Not.Null);
                floodlightHalos.Add(floodlightHalo);
            }

            // One fog halo per floodlight and nothing else emitting: the
            // count follows the fixtures found above rather than a typed
            // number, because the island's second head only exists where
            // there is a car parked for it to light.
            ParticleSystem[] siteParticles =
                root.GetComponentsInChildren<ParticleSystem>(true);
            Assert.That(
                siteParticles,
                Has.Length.EqualTo(floodlightHalos.Count));
            foreach (ParticleSystem particles in siteParticles)
            {
                Assert.That(
                    floodlightHalos,
                    Has.Member(particles.GetComponent<CityLightHalo>()),
                    "Only the floodlights' fog halo particles live " +
                    "under the public places.");
            }
            Assert.That(
                root.GetComponentsInChildren<AudioSource>(true),
                Is.Empty);
        }

        private static void AssertReadableDetailsFacePrimaryStreet(
            Transform site,
            CityDistrictPointOfInterestDescriptor descriptor)
        {
            Transform recipe = site.Find(
                CityDistrictPointOfInterestWorldBuilder.GetRecipeName(
                    descriptor.Kind));
            Assert.That(recipe, Is.Not.Null);
            Vector3 primaryStreetDirection =
                descriptor.Accesses[0].Center - descriptor.Center;
            primaryStreetDirection.y = 0f;
            Assert.That(
                Vector3.Dot(
                    recipe.forward,
                    primaryStreetDirection.normalized),
                Is.GreaterThan(0.99f),
                "Recipe +Z must face its primary street.");

            switch (descriptor.Kind)
            {
                case CityDistrictPointOfInterestKind
                    .OldTownWaterworksCourt:
                    AssertImportedRecipeParts(
                        recipe,
                        "Masonry",
                        "Street");
                    AssertRequiredChild(recipe, "Dark Water");
                    AssertRequiredChild(recipe, "Working Lamp");
                    break;
                case CityDistrictPointOfInterestKind
                    .ResidentialDryingYard:
                    AssertImportedRecipeParts(
                        recipe,
                        "Residential_PaintedMetal",
                        "Residential_Timber");
                    break;
                case CityDistrictPointOfInterestKind
                    .IndustrialCannery:
                    AssertRequiredChild(recipe, "Hall");
                    AssertRequiredChild(recipe, "Yard");
                    break;
                case CityDistrictPointOfInterestKind
                    .NightlifeLastRouteIsland:
                    AssertImportedRecipeParts(
                        recipe,
                        "Masonry",
                        "Street",
                        "Residential",
                        "Timber");
                    AssertLastRouteIslandDetails(recipe);
                    break;
            }
        }

        private static void AssertImportedRecipeParts(
            Transform recipe,
            params string[] components)
        {
            for (int index = 0; index < components.Length; index++)
            {
                Transform part = AssertRequiredChild(
                    recipe,
                    $"Imported {recipe.name} {components[index]}");
                Assert.That(
                    part.GetComponent<Renderer>(),
                    Is.Not.Null,
                    $"Imported POI role '{components[index]}' must render.");
            }
        }

        private static void AssertYardSpotlightMatchesPlan(
            Light light,
            HomeYardSpotlightDescriptor descriptor)
        {
            Assert.That(light, Is.Not.Null);
            Assert.That(light.enabled, Is.True);
            Assert.That(light.type, Is.EqualTo(LightType.Spot));
            Assert.That(light.color, Is.EqualTo(descriptor.Color));
            Assert.That(
                light.intensity,
                Is.EqualTo(descriptor.Intensity).Within(0.001f));
            Assert.That(
                light.range,
                Is.EqualTo(descriptor.Range).Within(0.001f));
            Assert.That(
                light.spotAngle,
                Is.EqualTo(descriptor.SpotAngle).Within(0.001f));
            Assert.That(
                light.innerSpotAngle,
                Is.EqualTo(descriptor.InnerSpotAngle).Within(0.001f));
            Assert.That(
                Vector3.Distance(
                    light.transform.position,
                    descriptor.MountPosition),
                Is.LessThan(0.001f));
            Assert.That(
                Vector3.Angle(
                    light.transform.forward,
                    (descriptor.TargetPosition -
                     descriptor.MountPosition).normalized),
                Is.LessThan(0.01f));
            CityLightHalo halo =
                light.GetComponentInChildren<CityLightHalo>(true);
            Assert.That(halo, Is.Not.Null);
            Assert.That(halo.IntensityFactor, Is.EqualTo(1f));
            Assert.That(halo.IsVisible, Is.True);
        }

        private static void AssertLastRouteIslandDetails(
            Transform recipe)
        {
            string[] removedEmissiveParts =
            {
                "Totem Cyan Half",
                "Totem Magenta Half",
                "Departure Board Line"
            };
            for (int index = 0;
                 index < removedEmissiveParts.Length;
                 index++)
            {
                Assert.That(
                    recipe.Find(removedEmissiveParts[index]),
                    Is.Null,
                    removedEmissiveParts[index]);
            }

            for (int segment = 1; segment <= 5; segment++)
            {
                Assert.That(
                    recipe.Find(
                        $"Broken Canopy Segment {segment} " +
                        "Dead Route Strip"),
                    Is.Null,
                    "The last-route canopy must not retain neon strips.");
            }

            // The island keeps no neon of its own. Its emissive surfaces
            // are lamp lenses and nothing else: the mast's service
            // floodlight, which dies by day with the rest of the electric
            // glow, and - only where a car is parked for it to light - the
            // second head on that same mast turned on the Ferryman. That
            // one deliberately does NOT die by day, so its lens is kept
            // out of the glow registry rather than reading dead at noon
            // while the head is still throwing light on him.
            bool hasCarHead =
                recipe.Find("Ferryman Floodlight Head") != null;
            string[] allowedLenses = hasCarHead
                ? new[]
                {
                    "Island Floodlight Lens",
                    "Ferryman Floodlight Lens"
                }
                : new[] { "Island Floodlight Lens" };
            Renderer[] renderers =
                recipe.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            int emissiveCount = 0;
            for (int index = 0; index < renderers.Length; index++)
            {
                if (renderers[index].sharedMaterial ==
                    CityNightResources.EmissiveMaterial)
                {
                    emissiveCount++;
                    Assert.That(
                        allowedLenses,
                        Has.Member(renderers[index].name),
                        $"'{renderers[index].name}' must be " +
                        "non-emissive.");
                }
            }

            Assert.That(
                emissiveCount,
                Is.EqualTo(allowedLenses.Length),
                "The mast's floodlight lenses are the island's only " +
                "emissive surfaces.");

            string[] runtimeDetails =
            {
                "Last Route Island Collision",
                "Departure Board Collider",
                "Empty Bench Collider",
                "Island Waste Bin Collider"
            };
            for (int index = 0; index < runtimeDetails.Length; index++)
            {
                AssertRequiredChild(recipe, runtimeDetails[index]);
            }
        }

        private static Transform AssertRequiredChild(
            Transform parent,
            string childName)
        {
            Transform child = parent.Find(childName);
            Assert.That(child, Is.Not.Null, childName);
            return child;
        }

        private static void AssertApproachesHaveNoSolidObstacle(
            Transform site,
            CityDistrictPointOfInterestDescriptor descriptor)
        {
            Collider[] colliders =
                site.GetComponentsInChildren<Collider>(true);
            for (int accessIndex = 0;
                 accessIndex < descriptor.Accesses.Count;
                 accessIndex++)
            {
                Rect approach =
                    descriptor.Accesses[accessIndex].ApproachBounds;
                for (int colliderIndex = 0;
                     colliderIndex < colliders.Length;
                     colliderIndex++)
                {
                    Collider collider = colliders[colliderIndex];
                    if (collider.name ==
                        CityDistrictPointOfInterestWorldBuilder
                            .PublicGroundName)
                    {
                        continue;
                    }

                    Bounds bounds = collider.bounds;
                    var footprint = Rect.MinMaxRect(
                        bounds.min.x,
                        bounds.min.z,
                        bounds.max.x,
                        bounds.max.z);
                    Assert.That(
                        footprint.Overlaps(approach),
                        Is.False,
                        $"'{collider.name}' blocks public access " +
                        $"'{descriptor.Accesses[accessIndex].Id}'.");
                }
            }
        }
    }
}
