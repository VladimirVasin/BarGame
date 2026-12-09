using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Maintains a small, scene-local field of drifting fog around the player.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CityFogField : MonoBehaviour
    {
        public const int MaximumParticles = 36;

        private const string ParticleObjectName = "City Fog Particles";
        private const float InitialFillSeconds = 12f;
        private const float FollowHeight = 0.35f;
        private static readonly int EdgePowerId =
            Shader.PropertyToID("_EdgePower");
        private static readonly int NoiseStrengthId =
            Shader.PropertyToID("_NoiseStrength");
        private static readonly int SoftParticleDistanceId =
            Shader.PropertyToID("_SoftParticleDistance");
        private static readonly int FogMotionId = Shader.PropertyToID("_FogMotion");
        private static readonly int StreetObserverId = Shader.PropertyToID("_StreetObserver");
        private static readonly int StreetFlowId = Shader.PropertyToID("_StreetFlow");
        private static readonly int OutdoorFogFallbackId = Shader.PropertyToID("_OutdoorFogFallback");

        [SerializeField] private ParticleSystem particles;
        [SerializeField] private ParticleSystemRenderer fogRenderer;

        private Transform player;
        private Transform particleTransform;
        private bool isSheltered;
        private MaterialPropertyBlock properties;
        private Vector2 windDrift;
        private bool streetVolumes;
        private bool hasOutdoorVolume;
        private Vector2 flowOffset;

        public bool IsInitialized { get; private set; }
        public bool CityLayers { get; private set; }
        public bool IsSheltered => isSheltered;
        public Transform Player => player;
        public ParticleSystem Particles => particles;
        public ParticleSystemRenderer FogRenderer => fogRenderer;
        public float LayerOpacityMultiplier { get; private set; } = 1f;
        internal Vector2 FlowOffset => flowOffset;

        public void Initialize(
            Transform playerTransform,
            Material fogMaterial,
            int seed,
            bool useCityLayers = false)
            => Initialize(playerTransform, fogMaterial, seed, useCityLayers, false);

        internal void InitializeStreet(Transform playerTransform, int seed)
            => Initialize(playerTransform, CityNightResources.StreetFogMaterial, seed, true, true);

        internal void BindOutdoorVolume(Camera camera, Rendering.OutdoorFogProfile profile)
        {
            Rendering.OutdoorFogCamera.Bind(camera, this, profile);
            hasOutdoorVolume = true;
            properties.SetFloat(OutdoorFogFallbackId, 1f);
            fogRenderer.SetPropertyBlock(properties);
        }

        private void Initialize(Transform playerTransform, Material fogMaterial, int seed,
            bool useCityLayers, bool streetVolumes)
        {
            player = playerTransform != null
                ? playerTransform
                : throw new ArgumentNullException(nameof(playerTransform));
            if (fogMaterial == null)
            {
                throw new ArgumentNullException(nameof(fogMaterial));
            }

            CityLayers = useCityLayers;
            this.streetVolumes = streetVolumes;
            LayerOpacityMultiplier = streetVolumes ? RuntimeSceneSetup.CityFogLayerOpacity : 1f;
            flowOffset = Vector2.zero;
            windDrift = Vector2.zero;
            EnsureParticleSystem();
            PositionEmitter();
            ConfigureParticleSystem(fogMaterial, seed, streetVolumes);
            IsInitialized = true;
            RefreshMotion();
        }

        /// <summary>City air follows the same wind as rain, at a slower bounded drift.</summary>
        public void SetWindDrift(Vector2 horizontalMetersPerSecond)
        {
            if (!IsInitialized) return;
            if (!CityLayers)
            {
                if (hasOutdoorVolume)
                    windDrift = Vector2.ClampMagnitude(horizontalMetersPerSecond * .32f, 1.15f);
                return;
            }
            Vector2 next = streetVolumes
                ? Vector2.ClampMagnitude(horizontalMetersPerSecond * .48f, 1.35f)
                : Vector2.ClampMagnitude(horizontalMetersPerSecond * .14f, .45f);
            if ((next - windDrift).sqrMagnitude < .0001f) return;
            windDrift = next;
            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.x = new ParticleSystem.MinMaxCurve(next.x - .035f, next.x + .035f);
            velocity.z = new ParticleSystem.MinMaxCurve(next.y - .035f, next.y + .035f);
        }

        /// <summary>
        /// The large drifting exterior sheets cannot follow the player under
        /// a roof without reading as fog spawned inside the structure. A
        /// sheltered volume clears them locally, then deterministically
        /// refills the field when the player returns outdoors.
        /// </summary>
        public void SetSheltered(bool sheltered)
        {
            if (!IsInitialized || sheltered == isSheltered)
            {
                return;
            }

            isSheltered = sheltered;
            if (sheltered)
            {
                particles.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }

            PositionEmitter();
            particles.Simulate(InitialFillSeconds, true, true, true);
            particles.Play(true);
        }

        /// <summary>
        /// The sheets do not play on awake, so a field whose object was
        /// deactivated - the City dormant behind a bar door - would come
        /// back clear. Refilled exactly as after leaving a shelter.
        /// </summary>
        private void OnEnable()
        {
            if (!IsInitialized ||
                isSheltered ||
                particles == null ||
                particles.isPlaying ||
                player == null ||
                particleTransform == null)
            {
                return;
            }

            PositionEmitter();
            particles.Simulate(InitialFillSeconds, true, true, true);
            particles.Play(true);
        }

        private void LateUpdate()
        {
            if (!IsInitialized || player == null || particleTransform == null)
            {
                return;
            }

            PositionEmitter();
            if ((streetVolumes || hasOutdoorVolume) && !isSheltered && fogRenderer.enabled)
            {
                // Integrate in texture cycles so a wind direction change cannot jump the field.
                flowOffset += windDrift * (Time.deltaTime / 36f);
                flowOffset.x = Mathf.Repeat(flowOffset.x, 1f);
                flowOffset.y = Mathf.Repeat(flowOffset.y, 1f);
            }
            RefreshMotion();
        }

        private void RefreshMotion()
        {
            if (!CityLayers || properties == null || isSheltered || !fogRenderer.enabled) return;
            // Independent of scene uptime: the reconstructed balcony and City
            // use the same slow phase, including pause and scene return.
            double minutes = GameSessionState.GameDayIndex *
                GameTimeDayNightRules.MinutesPerDay + GameSessionState.GameTimeOfDayMinutes;
            float phase = (float)(minutes * .16 % (Math.PI * 2.0));
            properties.SetVector(FogMotionId, new Vector4(Mathf.Sin(phase), Mathf.Cos(phase), 1f, 1f - LayerOpacityMultiplier));
            if (streetVolumes)
            {
                properties.SetVector(StreetObserverId, player.position + Vector3.up * 1.35f);
                float roll = Time.time * .84f;
                properties.SetVector(StreetFlowId, new Vector4(flowOffset.x, flowOffset.y, Mathf.Sin(roll), Mathf.Cos(roll)));
            }
            fogRenderer.SetPropertyBlock(properties);
        }

        private void EnsureParticleSystem()
        {
            if (particles == null)
            {
                GameObject particleObject = new GameObject(ParticleObjectName);
                particleTransform = particleObject.transform;
                particleTransform.SetParent(transform, false);
                particles = particleObject.AddComponent<ParticleSystem>();
            }
            else
            {
                particleTransform = particles.transform;
            }

            if (fogRenderer == null)
            {
                fogRenderer = particles.GetComponent<ParticleSystemRenderer>();
            }

            if (fogRenderer == null)
            {
                fogRenderer =
                    particles.gameObject.AddComponent<ParticleSystemRenderer>();
            }
        }

        private void PositionEmitter()
        {
            Vector3 position = player.position;
            position.y += FollowHeight;
            particleTransform.position = position;
            particleTransform.rotation = Quaternion.identity;
            particleTransform.localScale = Vector3.one;
        }

        private void ConfigureParticleSystem(Material fogMaterial, int seed, bool streetVolumes)
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = CreateRandomSeed(seed);

            ParticleSystem.MainModule main = particles.main;
            main.duration = 18f;
            main.loop = true;
            main.prewarm = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = !CityLayers;
            main.maxParticles = MaximumParticles;
            main.startLifetime = CityLayers
                ? new ParticleSystem.MinMaxCurve(12f, 18f)
                : new ParticleSystem.MinMaxCurve(10f, 14f);
            main.startSpeed = 0f;
            main.startSize = streetVolumes ? new ParticleSystem.MinMaxCurve(7f, 12f) : CityLayers
                ? new ParticleSystem.MinMaxCurve(6.5f, 14f)
                : new ParticleSystem.MinMaxCurve(7.0f, 12.5f);
            main.startRotation = streetVolumes ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(
                0f,
                Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = 0f;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = streetVolumes ? 1.5f : CityLayers ? 2.2f : 2.8f;
            emission.rateOverDistance = 0f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, 1.4f, 0f);
            shape.scale = streetVolumes ? new Vector3(23f, 3.6f, 23f) : new Vector3(30f, 4.5f, 30f);

            ParticleSystem.VelocityOverLifetimeModule velocity =
                particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0.035f, 0.085f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.008f, 0.014f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.025f, 0.025f);

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            noise.strengthY = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
            noise.strengthZ = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            noise.frequency = 0.08f;
            noise.damping = true;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.scrollSpeed = new ParticleSystem.MinMaxCurve(0.02f);

            ParticleSystem.ColorOverLifetimeModule color =
                particles.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(
                CreateVisibilityGradient());

            DisableUnusedModules();
            ConfigureRenderer(fogMaterial, streetVolumes);

            particles.Simulate(InitialFillSeconds, true, true, true);
            particles.Play(true);
        }

        private void DisableUnusedModules()
        {
            ParticleSystem.CollisionModule collision = particles.collision;
            collision.enabled = false;
            ParticleSystem.LightsModule lights = particles.lights;
            lights.enabled = false;
            ParticleSystem.TriggerModule trigger = particles.trigger;
            trigger.enabled = false;
            ParticleSystem.TrailModule trails = particles.trails;
            trails.enabled = false;
            ParticleSystem.ExternalForcesModule externalForces =
                particles.externalForces;
            externalForces.enabled = false;
            ParticleSystem.SubEmittersModule subEmitters =
                particles.subEmitters;
            subEmitters.enabled = false;
            ParticleSystem.TextureSheetAnimationModule textureSheet =
                particles.textureSheetAnimation;
            textureSheet.enabled = false;
        }

        private void ConfigureRenderer(Material fogMaterial, bool streetVolumes)
        {
            fogRenderer.sharedMaterial = fogMaterial;
            fogRenderer.renderMode = streetVolumes ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
            fogRenderer.alignment = streetVolumes ? ParticleSystemRenderSpace.World : ParticleSystemRenderSpace.View;
            if (streetVolumes)
            {
                // One batched set of conservative bounds. The shader draws only the air inside.
                fogRenderer.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                fogRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
                    ParticleSystemVertexStream.Center
                });
            }
            else
            {
                fogRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
                });
            }
            fogRenderer.sortMode = ParticleSystemSortMode.Distance;
            fogRenderer.minParticleSize = 0.015f;
            fogRenderer.maxParticleSize = 0.18f;
            fogRenderer.enableGPUInstancing = !streetVolumes;
            fogRenderer.shadowCastingMode = ShadowCastingMode.Off;
            fogRenderer.receiveShadows = false;
            fogRenderer.lightProbeUsage = LightProbeUsage.Off;
            fogRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            fogRenderer.motionVectorGenerationMode =
                MotionVectorGenerationMode.ForceNoMotion;
            fogRenderer.allowOcclusionWhenDynamic = true;

            properties = new MaterialPropertyBlock();
            properties.SetFloat(CityNightResources.ReceiveSkyFillId, 1f);
            properties.SetFloat(EdgePowerId, 1.45f);
            properties.SetFloat(NoiseStrengthId, 0.58f);
            properties.SetFloat(SoftParticleDistanceId, 1.10f);
            properties.SetVector(FogMotionId, Vector4.zero);
            fogRenderer.SetPropertyBlock(properties);
        }

        private static Gradient CreateVisibilityGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(
                        new Color(0.82f, 0.88f, 0.84f),
                        1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.080f, 0.18f),
                    new GradientAlphaKey(0.120f, 0.62f),
                    new GradientAlphaKey(0f, 1f)
                });
            return gradient;
        }

        private static uint CreateRandomSeed(int seed)
        {
            uint value = unchecked((uint)seed) ^ 0x464F4721u;
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return value == 0u ? 0xA341316Cu : value;
        }
    }
}
