using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    /// <summary>
    /// The fountain's Morrowind mirror: a small environment cubemap
    /// rendered from a point over the basin and bound to the shared
    /// basin water material, where the shader reflects it about the
    /// rippled normal.
    ///
    /// After district publication the fountain renders one face per frame.
    /// A change in light requests a new snapshot when a basin comes
    /// within reach of the camera.
    /// The previous complete cube stays bound until all six
    /// faces and their mipmaps have been rendered.
    ///
    /// The probe stands off the statue's axis on purpose: a camera
    /// inside the statue column would cull its own back faces and
    /// hand the water a mirror with no statue in it.
    /// </summary>
    public sealed class CityFountainReflectionController :
        MonoBehaviour
    {
        private const int Resolution = 128;
        private const int FaceCount = 6;
        private const float NightRerenderDelta = 0.12f;
        // Start outside the street draw radius, allowing time for a
        // six-face snapshot even when approaching by bus. Turning in place
        // must never expose a surface skipped by a frustum test.
        internal const float ApproachMargin = 12f;
        // The ordinary scene probes temporarily borrow layer 31. This synchronous
        // capture borrows a separate layer for just the casting, never the water.
        internal const int CastingLayer = 25;
        private static int lastFaceFrame = -1;
        private static readonly ProfilerMarker MirrorMarker =
            new ProfilerMarker("BarPromenade.WaterReflectionCube");

        private static readonly int ReflectionCubeId =
            Shader.PropertyToID("_ReflectionCube");

        private RenderTexture cubemap;
        private RenderTexture pending;
        private CityGameRoot awaitingCity;
        private Camera observer;
        private List<BoundingSphere> basins;
        private readonly Plane[] viewPlanes = new Plane[6];
        private Vector3 lastDistantEye;
        private float lastDistantRange;
        private Camera reflectionCamera;
        private MeshRenderer casting;
        private Material target;
        private float lastRenderedNight = float.MinValue;
        private float captureNight;
        private float lastFaceTime;
        private float retryAfter;
        private int nextFace;
        public int CaptureCount { get; private set; }
        internal int PendingFaceCount => nextFace;
        internal static event Action<int, int> FacesSubmitted;
        internal Material TargetMaterial => target;
        internal RenderTexture ReflectionTexture => cubemap;

        internal void Initialize(Material material, List<BoundingSphere> basins, MeshRenderer casting)
        {
            awaitingCity = GetComponentInParent<CityGameRoot>(true);
            this.basins = basins;
            this.casting = casting ? casting : throw new ArgumentNullException(nameof(casting));
            target = material != null
                ? material
                : throw new ArgumentNullException(nameof(material));

            cubemap = new RenderTexture(
                Resolution,
                Resolution,
                16)
            {
                name = "Fountain Reflection Cubemap",
                dimension = TextureDimension.Cube,
                hideFlags = HideFlags.HideAndDontSave,
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear
            };

            var cameraObject = new GameObject(
                "Fountain Reflection Camera");
            cameraObject.transform.SetParent(transform, false);
            reflectionCamera = cameraObject.AddComponent<Camera>();
            // Six cube faces are six different projections, so a
            // screen-space snap would round each face onto its own grid
            // and seam the mirror along every cube edge.
            cameraObject.AddComponent<Rendering.ScenePresentationExclusion>();
            reflectionCamera.enabled = false;
            reflectionCamera.nearClipPlane =
                RuntimeSceneSetup.GameplayNearClipPlane;
            reflectionCamera.farClipPlane = 6f;
            reflectionCamera.cullingMask = 1 << CastingLayer;
            reflectionCamera.clearFlags = CameraClearFlags.SolidColor;
            reflectionCamera.backgroundColor =
                RuntimeSceneSetup.CityFogColor;
            UniversalAdditionalCameraData cameraData =
                reflectionCamera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = false;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;

            target.SetTexture(ReflectionCubeId, cubemap);
        }

        private void Update()
        {
            if (CompositionDriver.IsComposing || GameTimeScaleRuntime.IsPaused) return;
            // Adjacent districts compose outside the transition driver. Let
            // publication and its rain bindings finish their frame first.
            if (awaitingCity != null)
            {
                if (awaitingCity.LowerDistrictReady)
                {
                    observer = awaitingCity.Camera;
                    awaitingCity = null;
                }
                return;
            }
            if (lastFaceFrame == Time.frameCount) return;

            float night = CityWaterResources.NightFactor;
            // The casting and probe are stationary. A brief excursion past the
            // draw boundary need not throw away the faces already rendered.
            if (nextFace != 0 && (Mathf.Abs(night - captureNight) >= NightRerenderDelta ||
                Time.unscaledTime - lastFaceTime > 1f)) nextFace = 0;
            if (nextFace == 0 && Mathf.Abs(night - lastRenderedNight) < NightRerenderDelta) return;
            if (Time.unscaledTime < retryAfter || !CanCapture()) return;
            if (!HasNearbyBasin()) return;
            lastFaceFrame = Time.frameCount;
            lastFaceTime = Time.unscaledTime;
            Capture(night, allFaces: false);
        }

        private bool HasNearbyBasin()
        {
            if (observer == null || basins == null) return true;
            Vector3 eye = observer.transform.position;
            float range = observer.farClipPlane + ApproachMargin;
            // Static water footprints. Reuse a negative result for small
            // camera movements within the approach margin, never across a cut.
            if (range <= lastDistantRange && (eye - lastDistantEye).sqrMagnitude < 1f) return false;
            bool nearby = false;
            foreach (var surface in basins)
            {
                float limit = range + surface.radius;
                if ((eye - surface.position).sqrMagnitude > limit * limit) continue;
                if (!nearby) GeometryUtility.CalculateFrustumPlanes(observer, viewPlanes);
                nearby = true;
                // The far plane already has the approach margin. A turn in place
                // must immediately recheck the side and near planes.
                bool visible = true;
                for (int i = 0; i < 5; i++)
                    if (viewPlanes[i].GetDistanceToPoint(surface.position) < -surface.radius)
                    {
                        visible = false;
                        break;
                    }
                if (visible) return true;
            }
            if (nearby) return false;
            lastDistantEye = eye;
            lastDistantRange = range;
            return false;
        }

        // URP cannot allocate a cubemap on the Null graphics device used by headless tests.
        private bool CanCapture() => casting != null && reflectionCamera != null && cubemap != null && target != null &&
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>
        /// Immediate full snapshot for explicit authoring calls.
        /// </summary>
        public void RenderMirror()
        {
            if (!CanCapture()) return;
            nextFace = 0;
            Capture(CityWaterResources.NightFactor, allFaces: true);
        }

        private void Capture(float night, bool allFaces)
        {
            if (pending == null || !pending.IsCreated()) nextFace = 0;
            if (nextFace == 0)
            {
                captureNight = night;
                reflectionCamera.backgroundColor = RenderSettings.fogColor;
                if (pending == null) pending = new RenderTexture(cubemap)
                {
                    name = cubemap.name, hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Trilinear
                };
                if (!pending.IsCreated() && !pending.Create())
                {
                    retryAfter = Time.unscaledTime + 1f;
                    return;
                }
            }
            using (MirrorMarker.Auto())
            using (RuntimePerformanceCapture.MeasureReflection())
            {
                int faceMask = allFaces ? (1 << FaceCount) - 1 : 1 << nextFace;
                GameObject solid = casting.gameObject;
                int previousLayer = solid.layer;
                bool rendered;
                try
                {
                    solid.layer = CastingLayer;
                    FacesSubmitted?.Invoke(Time.frameCount, faceMask);
                    rendered = reflectionCamera.RenderToCubemap(pending, faceMask);
                }
                finally
                {
                    if (solid != null) solid.layer = previousLayer;
                }
                if (!rendered)
                {
                    nextFace = 0;
                    retryAfter = Time.unscaledTime + 1f;
                    return;
                }
                if (!allFaces && ++nextFace < FaceCount) return;
                pending.GenerateMips();
                (cubemap, pending) = (pending, cubemap);
                target.SetTexture(ReflectionCubeId, cubemap);
                lastRenderedNight = captureNight;
                nextFace = 0;
                CaptureCount++;
            }
        }

        private void OnDisable()
        {
            nextFace = 0;
            if (pending != null) pending.Release();
        }

        private void OnDestroy()
        {
            if (target != null && target.GetTexture(ReflectionCubeId) == cubemap)
            {
                target.SetTexture(ReflectionCubeId, null);
            }

            if (pending != null) UnityEngine.Object.DestroyImmediate(pending);
            if (cubemap != null)
            {
                cubemap.Release();
                UnityEngine.Object.DestroyImmediate(cubemap);
                cubemap = null;
            }
        }
    }
}
