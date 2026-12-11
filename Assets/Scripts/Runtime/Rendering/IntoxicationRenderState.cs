using UnityEngine;

namespace BarPromenade.Rendering
{
    public readonly struct IntoxicationRenderParameters
    {
        internal IntoxicationRenderParameters(
            float vignetteStrength,
            float ghostPixels,
            float warpStrength,
            float warmth,
            float exposurePulse,
            float animationTime,
            float vertigoTwistRadians,
            Vector2 vertigoCorePixels,
            Vector3 vertigoEyeWorldPosition)
        {
            VignetteStrength = vignetteStrength;
            GhostPixels = ghostPixels;
            WarpStrength = warpStrength;
            Warmth = warmth;
            ExposurePulse = exposurePulse;
            AnimationTime = animationTime;
            VertigoTwistRadians = vertigoTwistRadians;
            VertigoCorePixels = vertigoCorePixels;
            VertigoEyeWorldPosition = vertigoEyeWorldPosition;
        }

        public float VignetteStrength { get; }
        public float GhostPixels { get; }
        public float WarpStrength { get; }
        public float Warmth { get; }
        public float ExposurePulse { get; }
        public float AnimationTime { get; }

        /// <summary>
        /// Signed reach of the vertigo whirlpool at the frame's farthest
        /// corner. Exactly zero whenever the water is still, which is the
        /// composite's early-out and keeps the sober frame bit-exact.
        /// </summary>
        public float VertigoTwistRadians { get; }

        /// <summary>
        /// How far the disc over the hero's body floats, in internal pixels.
        /// </summary>
        public Vector2 VertigoCorePixels { get; }

        /// <summary>
        /// The whirlpool's eye in WORLD space. It is projected by the
        /// composite rather than by gameplay: the renderer feature runs after
        /// every LateUpdate, so the camera pose is final there and the eye
        /// cannot lag a frame behind an orbiting camera.
        /// </summary>
        public Vector3 VertigoEyeWorldPosition { get; }
    }

    public static class IntoxicationRenderState
    {
        public static IntoxicationRenderParameters Current
        {
            get;
            private set;
        }

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Clear();
        }

        public static void Set(
            IntoxicationProfile profile,
            float animationTime,
            float vertigoTwistRadians,
            Vector2 vertigoCorePixels,
            Vector3 vertigoEyeWorldPosition)
        {
            Current = new IntoxicationRenderParameters(
                profile.VignetteStrength,
                profile.GhostPixels,
                profile.WarpStrength,
                profile.Warmth,
                profile.ExposurePulse,
                Mathf.Max(0f, animationTime),
                vertigoTwistRadians,
                vertigoCorePixels,
                vertigoEyeWorldPosition);
        }

        internal static float HangoverNight { get; private set; }
        internal static float LightSensitivity { get; private set; }
        private static Camera hangoverCamera;
        private static Vector4 hangover;
        internal static Vector4 SurfaceWaveOrigin { get; private set; }
        internal static Vector4 SurfaceWaveDirection { get; private set; }
        internal static void SetHangover(Camera camera, HangoverState state, float glare, float nightFactor = 0f,
            Vector3 origin = default, Vector3 direction = default, float accent = 0f)
        {
            hangoverCamera = camera;
            float age = state.SecondsSinceHeartbeat;
            SurfaceWaveOrigin = new Vector4(origin.x, origin.y, origin.z, age);
            float strength = .12f * state.Weight + .88f * state.HandWeight;
            SurfaceWaveDirection = state.Present && direction.sqrMagnitude > .5f && age < 1.72f
                ? new Vector4(direction.x, direction.z, strength, accent) : Vector4.zero;
            HangoverNight = Mathf.Clamp01(nightFactor);
            LightSensitivity = .18f * state.Weight + .82f * state.HandWeight;
            hangover = new Vector4(state.Weight, state.MigraineAmount, glare, state.VisualPressure);
        }
        internal static Vector4 HangoverFor(Camera camera) =>
            camera != null && camera == hangoverCamera && GraphicsEffectsSettings.IntoxicationLensFxEnabled
                ? hangover : Vector4.zero;

        public static void Clear()
        {
            Current = default;
            hangoverCamera = null;
            SurfaceWaveDirection = SurfaceWaveOrigin = Vector4.zero;
            LightSensitivity = 0f;
            HangoverNight = 0f;
            hangover = Vector4.zero;
        }
    }
}
