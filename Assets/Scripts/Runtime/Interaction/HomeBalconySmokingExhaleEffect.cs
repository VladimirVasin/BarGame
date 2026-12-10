using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Owns the bounded world-space plume emitted from the production
    /// character's mouth once per smoking loop.
    /// </summary>
    [DefaultExecutionOrder(280)]
    [DisallowMultipleComponent]
    public sealed class HomeBalconySmokingExhaleEffect : MonoBehaviour
    {
        public const int ExhaleStartLoopFrame = 16;
        public const int BurstParticleCount = 16;
        public const int MaximumParticles = 32;
        public const float MouthForwardOffset = 0.018f;

        private const string ParticleObjectName =
            "Home Smoking Exhale Particles";
        private const uint ParticleRandomSeed = 0x534D4F4Bu;
        private static readonly AnimationCurve WindByAge = new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(.15f, 0f), new Keyframe(.55f, .75f), new Keyframe(1f, 1f));
        private static readonly AnimationCurve RiseByAge = new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(.12f, .04f), new Keyframe(.48f, .66f), new Keyframe(1f, 1f));
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int EdgePowerId =
            Shader.PropertyToID("_EdgePower");
        private static readonly int NoiseStrengthId =
            Shader.PropertyToID("_NoiseStrength");
        private static readonly int SoftParticleDistanceId =
            Shader.PropertyToID("_SoftParticleDistance");

        [SerializeField] private ParticleSystem particles;
        [SerializeField]
        private ParticleSystemRenderer smokeRenderer;

        private Transform mouthAnchor;
        private Transform particleTransform;
        private Vector2 windDrift;
        private bool directedPlume;

        public bool IsInitialized { get; private set; }
        public bool IsEmissionCycleActive { get; private set; }
        public bool IsManualBurstMode { get; private set; }
        public int ManualBurstCount { get; private set; }
        public Transform MouthAnchor => mouthAnchor;
        public ParticleSystem Particles => particles;
        public ParticleSystemRenderer SmokeRenderer => smokeRenderer;
        public float BurstTimeSeconds { get; private set; }
        public float LoopDurationSeconds { get; private set; }

        public void Initialize(
            Transform mouth,
            PlayerAnimatedInteractionDefinition definition)
            => Initialize(mouth, definition, directedPlume: false);

        internal void Initialize(Transform mouth, PlayerAnimatedInteractionDefinition definition, bool directedPlume)
        {
            IsInitialized = false;
            this.directedPlume = directedPlume;
            IsManualBurstMode = false;
            ManualBurstCount = 0;
            windDrift = Vector2.zero;
            mouthAnchor = mouth != null
                ? mouth
                : throw new ArgumentNullException(nameof(mouth));
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (definition.LoopFrameCount <= ExhaleStartLoopFrame)
            {
                throw new ArgumentException(
                    "The smoking loop must contain its authored exhale " +
                    "frame.",
                    nameof(definition));
            }

            StopAndClear();
            EnsureParticleSystem();
            BurstTimeSeconds = CalculateLoopFrameStartSeconds(
                definition,
                ExhaleStartLoopFrame);
            LoopDurationSeconds =
                checked((float)definition.LoopDurationSeconds);
            ConfigureParticleSystem();
            FollowMouth();
            IsInitialized = true;
        }

        public bool BeginLooping()
        {
            if (!IsInitialized ||
                !isActiveAndEnabled ||
                particles == null)
            {
                return false;
            }

            if (IsManualBurstMode)
            {
                ConfigureParticleSystem();
                IsManualBurstMode = false;
            }

            StopAndClear();
            FollowMouth();
            particles.Play(true);
            IsEmissionCycleActive = true;
            return true;
        }

        internal void InitializeManual(Transform mouth)
        {
            mouthAnchor = mouth;
            directedPlume = true;
            LoopDurationSeconds = 3f;
            BurstTimeSeconds = .05f;
            EnsureParticleSystem();
            ConfigureParticleSystem();
            IsInitialized = true;
            EnableManualBurstMode();
        }

        /// <summary>
        /// Removes the self-timed looping burst so an external manual
        /// animation graph can trigger the same plume exactly when its
        /// authored exhale frame is crossed.
        /// </summary>
        public bool EnableManualBurstMode()
        {
            if (!IsInitialized || particles == null)
            {
                return false;
            }

            StopAndClear();
            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
            IsManualBurstMode = true;
            return true;
        }

        /// <summary>
        /// Emits one bounded plume without introducing an autonomous clock.
        /// Calls made while uninitialised, disabled or in looping mode are
        /// rejected rather than queued for a later duplicate emission.
        /// </summary>
        public bool EmitManualBurst() => EmitManualPuff(BurstParticleCount, true);

        internal void ApplyBalconyWind(Vector3 wind)
        {
            if (!IsInitialized || !directedPlume) return;
            Vector2 drift = Vector2.ClampMagnitude(new Vector2(wind.x, wind.z) * .04f, .073f);
            if ((drift - windDrift).sqrMagnitude < .000016f) return;
            windDrift = drift;
            ApplyDrift(particles.velocityOverLifetime);
        }

        internal bool EmitManualPuff(int particleCount, bool beginsPlume, float strength = 1f)
        {
            if (!IsInitialized ||
                !IsManualBurstMode ||
                !isActiveAndEnabled ||
                particles == null)
            {
                return false;
            }

            FollowMouth();
            if (!particles.isPlaying)
            {
                particles.Play(true);
            }

            if (directedPlume) EmitDirectedPuff(particleCount, strength);
            else particles.Emit(particleCount);
            if (beginsPlume) ManualBurstCount++;
            return true;
        }

        private void EmitDirectedPuff(int particleCount, float strength)
        {
            // Moving the head changes the next puff. Existing particles keep
            // the mouth's axis and momentum from the moment they were born.
            Vector3 forward = particleTransform.forward;
            Vector3 right = particleTransform.right;
            Vector3 up = particleTransform.up;
            Vector3 origin = particleTransform.position;
            for (int index = 0; index < particleCount; index++)
            {
                float radius = Mathf.Sqrt((index + .5f) / particleCount);
                float angle = index * 2.399963f + strength * 3f;
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                Vector3 axis = (forward + radial * (.052f * radius)).normalized;
                var emission = new ParticleSystem.EmitParams
                {
                    position = origin + radial * (.004f * radius),
                    velocity = axis * (Mathf.Lerp(.42f, .33f, radius) * strength)
                };
                particles.Emit(emission, 1);
            }
        }

        public void StopEmitting()
        {
            IsEmissionCycleActive = false;
            if (particles == null)
            {
                return;
            }

            particles.Stop(
                true,
                ParticleSystemStopBehavior.StopEmitting);
        }

        public void StopAndClear()
        {
            IsEmissionCycleActive = false;
            if (particles == null)
            {
                return;
            }

            particles.Stop(
                true,
                ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void Update()
        {
            if (IsInitialized)
            {
                FollowMouth();
            }
        }

        private void LateUpdate()
        {
            if (IsInitialized)
            {
                FollowMouth();
            }
        }

        private void OnDisable()
        {
            StopAndClear();
        }

        private void OnDestroy()
        {
            StopAndClear();
        }

        private void EnsureParticleSystem()
        {
            if (particles == null)
            {
                GameObject particleObject =
                    new GameObject(ParticleObjectName);
                particleTransform = particleObject.transform;
                particleTransform.SetParent(transform, false);
                particles = particleObject.AddComponent<ParticleSystem>();
            }
            else
            {
                particleTransform = particles.transform;
            }

            if (smokeRenderer == null)
            {
                smokeRenderer =
                    particles.GetComponent<ParticleSystemRenderer>();
            }

            if (smokeRenderer == null)
            {
                smokeRenderer = particles.gameObject.AddComponent<
                    ParticleSystemRenderer>();
            }
        }

        private void ConfigureParticleSystem()
        {
            particles.Stop(
                true,
                ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = ParticleRandomSeed;

            ParticleSystem.MainModule main = particles.main;
            main.duration = LoopDurationSeconds;
            main.loop = true;
            main.prewarm = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.useUnscaledTime = false;
            main.maxParticles = MaximumParticles;
            main.startLifetime = directedPlume ? new ParticleSystem.MinMaxCurve(1.85f, 2.30f)
                : new ParticleSystem.MinMaxCurve(2.05f, 2.75f);
            main.startSpeed = directedPlume ? new ParticleSystem.MinMaxCurve(.31f, .38f)
                : new ParticleSystem.MinMaxCurve(.17f, .25f);
            main.startSize = directedPlume ? new ParticleSystem.MinMaxCurve(.028f, .047f)
                : new ParticleSystem.MinMaxCurve(.055f, .090f);
            main.startRotation = new ParticleSystem.MinMaxCurve(
                0f,
                Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.74f, 0.79f, 0.73f, 0.58f),
                new Color(0.56f, 0.63f, 0.59f, 0.42f));
            main.gravityModifier = 0f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(
                new[]
                {
                    new ParticleSystem.Burst(
                        BurstTimeSeconds,
                        (short)BurstParticleCount)
                });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = directedPlume ? 5f : 9f;
            shape.radius = directedPlume ? .004f : .008f;
            shape.length = directedPlume ? .012f : .020f;

            ParticleSystem.VelocityOverLifetimeModule velocity =
                particles.velocityOverLifetime;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.enabled = true;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = particles.limitVelocityOverLifetime;
            drag.enabled = directedPlume;
            if (directedPlume)
            {
                ApplyDrift(velocity);
                velocity.y = new ParticleSystem.MinMaxCurve(.091f, RiseByAge);
                drag.limit = 1f;
                drag.drag = .83f;
                drag.multiplyDragByParticleSize = false;
                drag.multiplyDragByParticleVelocity = true;
                ParticleSystem.NoiseModule noise = particles.noise;
                noise.enabled = false;
            }
            else
            {
                ConfigureAmbientMotion(velocity);
            }

            ParticleSystem.ColorOverLifetimeModule color =
                particles.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(
                CreateVisibilityGradient(directedPlume));

            ParticleSystem.SizeOverLifetimeModule size =
                particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(
                1f,
                directedPlume ? new AnimationCurve(
                    new Keyframe(0f, .65f), new Keyframe(.20f, 1.05f),
                    new Keyframe(.66f, 1.62f), new Keyframe(1f, 1.95f)) : new AnimationCurve(
                    new Keyframe(0f, .65f), new Keyframe(.18f, 1.15f),
                    new Keyframe(.66f, 2.30f), new Keyframe(1f, 2.90f)));

            DisableUnusedModules();
            ConfigureRenderer();
        }

        private void ApplyDrift(ParticleSystem.VelocityOverLifetimeModule velocity)
        {
            velocity.x = new ParticleSystem.MinMaxCurve(windDrift.x, WindByAge);
            velocity.z = new ParticleSystem.MinMaxCurve(windDrift.y, WindByAge);
        }

        private void ConfigureAmbientMotion(ParticleSystem.VelocityOverLifetimeModule velocity)
        {
            velocity.x = new ParticleSystem.MinMaxCurve(-.012f, .018f);
            velocity.y = new ParticleSystem.MinMaxCurve(.038f, .090f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.018f, .018f);
            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = new ParticleSystem.MinMaxCurve(.035f, .075f);
            noise.strengthY = new ParticleSystem.MinMaxCurve(.018f, .045f);
            noise.strengthZ = new ParticleSystem.MinMaxCurve(.035f, .075f);
            noise.frequency = .34f;
            noise.damping = true;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.scrollSpeed = new ParticleSystem.MinMaxCurve(.18f);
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

        private void ConfigureRenderer()
        {
            Material volume = CityNightResources.BalconySmokeMaterial;
            bool volumetric = volume.shader.isSupported;
            smokeRenderer.sharedMaterial = volumetric ? volume : CityNightResources.AtmosphereMaterial;
            smokeRenderer.renderMode = volumetric ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
            smokeRenderer.alignment = volumetric ? ParticleSystemRenderSpace.World : ParticleSystemRenderSpace.View;
            if (volumetric)
            {
                smokeRenderer.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                smokeRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.Center
                });
            }
            smokeRenderer.sortMode = ParticleSystemSortMode.Distance;
            smokeRenderer.minParticleSize = 0.006f;
            smokeRenderer.maxParticleSize = 0.14f;
            smokeRenderer.enableGPUInstancing = !volumetric;
            smokeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            smokeRenderer.receiveShadows = false;
            smokeRenderer.lightProbeUsage = LightProbeUsage.Off;
            smokeRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            smokeRenderer.motionVectorGenerationMode =
                MotionVectorGenerationMode.ForceNoMotion;

            if (!volumetric)
            {
                var properties = new MaterialPropertyBlock();
                properties.SetColor(BaseColorId, new Color(0.86f, 0.91f, 0.85f, 1f));
                properties.SetFloat(EdgePowerId, 1.35f);
                properties.SetFloat(NoiseStrengthId, 0.52f);
                properties.SetFloat(SoftParticleDistanceId, 0.16f);
                smokeRenderer.SetPropertyBlock(properties);
            }
        }

        private void FollowMouth()
        {
            if (mouthAnchor == null || particleTransform == null)
            {
                return;
            }

            Vector3 outward = mouthAnchor.up;
            if (outward.sqrMagnitude <= 0.000001f)
            {
                return;
            }

            outward.Normalize();
            Vector3 worldUp = Vector3.up;
            if (Mathf.Abs(Vector3.Dot(outward, worldUp)) > 0.98f)
            {
                worldUp = mouthAnchor.forward;
            }

            particleTransform.SetPositionAndRotation(
                mouthAnchor.position + outward * MouthForwardOffset,
                Quaternion.LookRotation(outward, worldUp));
            particleTransform.localScale = Vector3.one;
        }

        private static float CalculateLoopFrameStartSeconds(
            PlayerAnimatedInteractionDefinition definition,
            int localFrame)
        {
            double seconds = 0d;
            for (int frame = 0; frame < localFrame; frame++)
            {
                seconds += definition.GetLoopFrameDurationSeconds(frame);
            }

            return checked((float)seconds);
        }

        private static Gradient CreateVisibilityGradient(bool directedPlume)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(
                        new Color(0.78f, 0.84f, 0.79f),
                        0.55f),
                    new GradientColorKey(
                        new Color(0.60f, 0.67f, 0.63f),
                        1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(directedPlume ? .91f : 1f, 0.06f),
                    new GradientAlphaKey(directedPlume ? .64f : .82f, 0.38f),
                    new GradientAlphaKey(directedPlume ? .29f : .48f, 0.78f),
                    new GradientAlphaKey(0f, 1f)
                });
            return gradient;
        }
    }
}
