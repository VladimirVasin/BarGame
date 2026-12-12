using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>
    /// Owns loading, composition and arrival for trips between areas.
    /// Direct neighbors can stay composed with their entire scene asleep.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaTravelService : MonoBehaviour
    {
        internal const float SceneLoadProgressShare = 0.20f;

        private static AreaTravelService instance;
        private static AreaTravelRequest pendingRequest;
        private static bool hasPendingRequest;
        private static bool hasArrival;
        private static GameAreaId arrivalArea;
        private static AreaArrivalToken arrivalToken;
        private static Vector3 arrivalPosition;
        private static bool hasArrivalPosition;
        private static long operationSequence;
        private static string activeOperationId = string.Empty;
        private static string sourceScene = string.Empty;
        private static int compositionFrameCount;

        private AsyncOperation activeLoadOperation;
        private CompositionDriver composition;
        private AreaLoadingRoot activeLoadingRoot;

        public static bool IsTraveling { get; private set; }
        public static float Progress { get; private set; }
        public static string CurrentOperationId => activeOperationId;
        public static bool HasPendingTravel => hasPendingRequest;
        public static GameAreaId? PendingDestinationArea =>
            hasPendingRequest
                ? pendingRequest.DestinationArea
                : (GameAreaId?)null;
        public static AreaTravelRequest? PendingRequest =>
            hasPendingRequest
                ? pendingRequest
                : (AreaTravelRequest?)null;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            pendingRequest = default;
            hasPendingRequest = false;
            hasArrival = false;
            arrivalArea = default;
            arrivalToken = default;
            arrivalPosition = default;
            hasArrivalPosition = false;
            operationSequence = 0L;
            activeOperationId = string.Empty;
            sourceScene = string.Empty;
            compositionFrameCount = 0;
            IsTraveling = false;
            Progress = 0f;
        }

        public static bool Request(
            GameAreaId destinationArea,
            AreaArrivalToken arrivalToken = AreaArrivalToken.Default)
        {
            return Request(
                new AreaTravelRequest(destinationArea, arrivalToken));
        }

        public static bool Request(AreaTravelRequest request)
        {
            if (!request.IsValid)
            {
                ReportRejected(request, "invalid_request");
                return false;
            }

            if (IsTraveling || SceneTransitionService.IsTransitioning)
            {
                ReportRejected(request, "busy");
                return false;
            }

            string destinationScene =
                AreaSceneCatalog.GetSceneName(request.DestinationArea);
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() &&
                activeScene.isLoaded &&
                string.Equals(
                    activeScene.name,
                    destinationScene,
                    StringComparison.Ordinal))
            {
                ReportRejected(request, "destination_already_active");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(
                    SceneIds.AreaLoading))
            {
                Debug.LogError(
                    $"Scene '{SceneIds.AreaLoading}' is not available " +
                    "in Build Settings.");
                ReportRejected(request, "loading_scene_missing");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(destinationScene))
            {
                Debug.LogError(
                    $"Scene '{destinationScene}' is not available " +
                    "in Build Settings.");
                ReportRejected(request, "destination_scene_missing");
                return false;
            }

            EnsureInstance();
            Reserve(request);
            instance.StartCoroutine(
                instance.LoadThroughAreaScreen(request));
            return true;
        }

        /// <summary>
        /// Consumes a successful arrival exactly once. The token is armed
        /// before destination activation, so an area root may call this from
        /// Awake without racing the loading-service coroutine.
        /// </summary>
        public static bool TryConsumeArrival(
            GameAreaId area,
            out AreaArrivalToken token)
        {
            return TryConsumeArrival(area, out token, out _, out _);
        }

        /// <summary>
        /// The same single consumption, plus the coordinate the map asked
        /// for when the trip was a point rather than an area. The
        /// destination root owns what to do with it - the position is a
        /// place the chart draws, not a promise that a capsule fits there.
        /// </summary>
        public static bool TryConsumeArrival(
            GameAreaId area,
            out AreaArrivalToken token,
            out Vector3 position,
            out bool hasPosition)
        {
            if (!AreaSceneCatalog.IsSupported(area) ||
                !hasArrival ||
                arrivalArea != area)
            {
                token = AreaArrivalToken.Default;
                position = default;
                hasPosition = false;
                return false;
            }

            token = arrivalToken;
            position = arrivalPosition;
            hasPosition = hasArrivalPosition;
            hasArrival = false;
            arrivalArea = default;
            arrivalToken = default;
            arrivalPosition = default;
            hasArrivalPosition = false;
            return true;
        }

        /// <summary>
        /// The first fifth of the bar follows the scene load alone. Unity
        /// parks a held load at 0.9, so that value is the full share; there
        /// is no time term - the loading illustration holds for as long as
        /// the destination's construction takes, never for a timer.
        /// </summary>
        internal static float EvaluateDisplayedProgress(float sceneProgress)
        {
            return SceneLoadProgressShare *
                Mathf.Clamp01(sceneProgress / 0.9f);
        }

        internal static bool TryScheduleComposition(
            MonoBehaviour owner, IEnumerator steps)
        {
            if (owner == null || instance == null || !IsTraveling ||
                !hasPendingRequest || instance.composition == null ||
                owner.gameObject.scene.name !=
                AreaSceneCatalog.GetSceneName(pendingRequest.DestinationArea))
            {
                return false;
            }

            instance.composition.Register(owner, steps);
            return true;
        }

        private static void EnsureInstance()
        {
            if (instance != null && instance.isActiveAndEnabled)
            {
                return;
            }

            instance = FindAnyObjectByType<AreaTravelService>();
            if (instance != null && instance.isActiveAndEnabled)
            {
                DontDestroyOnLoad(instance.gameObject);
                return;
            }

            GameObject serviceObject = new GameObject(
                "[Bar Promenade] Area Travel");
            instance = serviceObject.AddComponent<AreaTravelService>();
            DontDestroyOnLoad(serviceObject);
        }

        internal static void PrepareCheckpointArrival(AreaTravelRequest request)
        {
            hasArrival = true;
            arrivalArea = request.DestinationArea;
            arrivalToken = request.ArrivalToken;
            arrivalPosition = request.ArrivalPosition;
            hasArrivalPosition = request.HasArrivalPosition;
        }

        private static void Reserve(AreaTravelRequest request)
        {
            SessionCheckpointService.PrepareDestination(AreaSceneCatalog.GetSceneName(request.DestinationArea), request);
            operationSequence++;
            activeOperationId = $"area-travel-{operationSequence}";
            Scene activeScene = SceneManager.GetActiveScene();
            sourceScene = activeScene.IsValid()
                ? activeScene.name
                : string.Empty;
            pendingRequest = request;
            hasPendingRequest = true;
            hasArrival = false;
            arrivalArea = default;
            arrivalToken = default;
            arrivalPosition = default;
            hasArrivalPosition = false;
            compositionFrameCount = 0;
            Progress = 0f;
            IsTraveling = true;
            AreaAssetWarmup.Prioritize(AreaSceneCatalog.GetSceneName(request.DestinationArea));

            GameLog.Info(
                "scene",
                "area_travel_requested",
                GameLog.Field("operation_id", activeOperationId),
                GameLog.Field("from_scene", sourceScene),
                GameLog.Field(
                    "destination_area",
                    request.DestinationArea.ToString()),
                GameLog.Field(
                    "arrival_token",
                    request.ArrivalToken.ToString()));
        }

        private IEnumerator LoadThroughAreaScreen(
            AreaTravelRequest request)
        {
            yield return null;
            string destinationScene = AreaSceneCatalog.GetSceneName(request.DestinationArea);
            Scene outgoingScene = SceneManager.GetActiveScene();
            ResidentLocation source = LocationResidency.CaptureSource(outgoingScene, destinationScene);
            AsyncOperation loadingOperation = TryStartLoad(SceneIds.AreaLoading, mode: LoadSceneMode.Additive);
            if (loadingOperation == null)
            {
                Fail("loading_operation_unavailable", null);
                yield break;
            }

            activeLoadOperation = loadingOperation;
            SceneTransitionService.RequestOutgoingMusicFade(source);
            while (!loadingOperation.isDone) yield return null;
            activeLoadOperation = null;

            Scene loadingScene = SceneManager.GetSceneByName(SceneIds.AreaLoading);
            if (!loadingScene.isLoaded || !SceneManager.SetActiveScene(loadingScene))
            {
                yield return RecoverSourceThenFail("loading_scene_not_active", null);
                yield break;
            }

            if (source != null) LocationResidency.Park(source);
            else yield return LocationResidency.Unload(outgoingScene);

            AreaLoadingRoot loadingRoot = null;
            try
            {
                loadingRoot =
                    BarPromenadeRuntimeBootstrap
                        .EnsureAreaLoadingInstalled();
                // Reserve captured the source before AreaLoading became the
                // active scene. Keep that origin for the entire presentation.
                GameAreaId? sourceArea = AreaSceneCatalog.TryGetArea(
                    sourceScene, out GameAreaId area) ? area : (GameAreaId?)null;
                loadingRoot.Bind(request, sourceArea);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            if (loadingRoot == null)
            {
                yield return RecoverSourceThenFail(
                    "loading_root_unavailable",
                    null);
                yield break;
            }

            ResidentLocation destination = LocationResidency.Find(destinationScene);
            AsyncOperation destinationOperation = null;
            if (destination == null)
            {
                destinationOperation = TryStartLoad(destinationScene, false, LoadSceneMode.Additive);
                if (destinationOperation == null)
                {
                    yield return RecoverSourceThenFail("destination_operation_unavailable", loadingRoot);
                    yield break;
                }

                activeLoadOperation = destinationOperation;
                while (destinationOperation.progress < 0.9f)
                {
                    Progress = EvaluateDisplayedProgress(destinationOperation.progress);
                    loadingRoot.SetProgress(Progress);
                    yield return null;
                }
            }

            Progress = SceneLoadProgressShare;
            if (loadingRoot != null)
            {
                loadingRoot.SetProgress(Progress);
            }

            // Keep the same bar over the destination's staged construction.
            // The driver holds the tempo and listener pauses from here, so
            // they already cover the destination's Awake.
            activeLoadingRoot = loadingRoot;
            loadingRoot?.KeepDuringComposition();
            composition = new CompositionDriver("area", destinationScene);
            yield return null;

            // Arm the arrival for both a newly installed and a waking area.
            hasArrival = true;
            arrivalArea = request.DestinationArea;
            arrivalToken = request.ArrivalToken;
            arrivalPosition = request.ArrivalPosition;
            hasArrivalPosition = request.HasArrivalPosition;
            if (destinationOperation != null)
            {
                if (destinationScene == SceneIds.City) loadingRoot.Camera.gameObject.SetActive(false);
                destinationOperation.allowSceneActivation = true;
                while (!destinationOperation.isDone) yield return null;
                activeLoadOperation = null;
            }

            Scene targetScene = destination?.Scene ?? SceneManager.GetSceneByName(destinationScene);
            if (!targetScene.isLoaded || !SceneManager.SetActiveScene(targetScene))
            {
                yield return RecoverSourceThenFail("destination_scene_not_active", loadingRoot);
                ReleaseComposition();
                yield break;
            }

            yield return LocationResidency.Unload(loadingScene);
            yield return LocationResidency.Trim(destinationScene);
            if (!SceneTransitionService.TryEnterDestination(targetScene, destination) ||
                (destination == null && !composition.HasComposition))
            {
                hasArrival = false;
                yield return RecoverSourceThenFail("destination_composition_missing", loadingRoot);
                ReleaseComposition();
                yield break;
            }

            while (composition.AdvanceFrame(ReportCompositionStep))
            {
                yield return null;
            }

            if (composition.Failure != null)
            {
                hasArrival = false;
                yield return RecoverSourceThenFail(
                    "destination_composition_failed", loadingRoot);
                ReleaseComposition();
                yield break;
            }

            compositionFrameCount = composition.Frames;
            // The driver put full-rate drawing back as the build ended, so
            // this frame draws the finished world - first-use shader
            // compilation included - under the bar rather than after it.
            Progress = 1f;
            loadingRoot?.SetProgress(Progress);
            yield return null;
            LocationResidency.DestinationReady(destinationScene);
            if (sourceScene == SceneIds.MainMenu && destinationScene == SceneIds.City)
                yield return AreaAssetWarmup.FinishMenuCleanup();
            ReleaseComposition();
            Complete(request);
        }

        private void ReportCompositionStep(CompositionStep step)
        {
            Progress = Mathf.Max(Progress, Mathf.Min(0.99f,
                SceneLoadProgressShare +
                (1f - SceneLoadProgressShare) * step.Progress));
            activeLoadingRoot?.SetProgress(Progress);
        }

        private void ReleaseComposition()
        {
            composition?.Dispose();
            composition = null;
            if (activeLoadingRoot != null)
            {
                activeLoadingRoot.Dismiss();
                activeLoadingRoot = null;
            }
        }

        private static AsyncOperation TryStartLoad(
            string sceneName,
            bool allowActivation = true, LoadSceneMode mode = LoadSceneMode.Single)
        {
            try
            {
                AsyncOperation operation = SceneManager.LoadSceneAsync(
                    sceneName,
                    mode);
                if (operation != null)
                {
                    operation.allowSceneActivation = allowActivation;
                }

                return operation;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
        }

        private IEnumerator RecoverSourceThenFail(
            string reason,
            AreaLoadingRoot loadingRoot)
        {
            if (loadingRoot != null)
            {
                loadingRoot.SetFailed();
            }

            // A Single reload restores the ordinary source spawn and clears
            // partial scene state before handing control back.
            yield return null;
            if (string.IsNullOrEmpty(sourceScene) ||
                string.Equals(
                    sourceScene,
                    SceneIds.AreaLoading,
                    StringComparison.Ordinal) ||
                !Application.CanStreamedLevelBeLoaded(sourceScene))
            {
                Fail(reason, loadingRoot);
                yield break;
            }

            GameLog.Warning(
                "scene",
                "area_travel_fallback",
                GameLog.Field("operation_id", activeOperationId),
                GameLog.Field("source_scene", sourceScene),
                GameLog.Field("reason", reason));
            AsyncOperation recoveryOperation =
                TryStartLoad(sourceScene);
            if (recoveryOperation == null)
            {
                Fail($"{reason}_source_restore_unavailable", loadingRoot);
                yield break;
            }

            activeLoadOperation = recoveryOperation;
            while (!recoveryOperation.isDone)
            {
                yield return null;
            }

            activeLoadOperation = null;
            string restoredScene = sourceScene;
            Fail($"{reason}_source_restored", null);
            LocationResidency.DestinationReady(restoredScene);
        }

        private static void Complete(AreaTravelRequest request)
        {
            GameLog.Info(
                "scene",
                "area_travel_completed",
                GameLog.Field("operation_id", activeOperationId),
                GameLog.Field("from_scene", sourceScene),
                GameLog.Field(
                    "destination_area",
                    request.DestinationArea.ToString()),
                GameLog.Field(
                    "arrival_token",
                    request.ArrivalToken.ToString()),
                GameLog.Field(
                    "composition_frames",
                    compositionFrameCount));
            string sceneName = AreaSceneCatalog.GetSceneName(request.DestinationArea);
            SessionCheckpointService.DestinationReady(sceneName);
            ClearPending();
        }

        private static void Fail(
            string reason,
            AreaLoadingRoot loadingRoot)
        {
            if (loadingRoot != null)
            {
                loadingRoot.SetFailed();
            }

            GameLog.Error(
                "scene",
                "area_travel_failed",
                GameLog.Field("operation_id", activeOperationId),
                GameLog.Field("from_scene", sourceScene),
                GameLog.Field("reason", reason));
            hasArrival = false;
            arrivalArea = default;
            arrivalToken = default;
            arrivalPosition = default;
            hasArrivalPosition = false;
            SessionCheckpointService.TransitionFailed();
            ClearPending();
        }

        private static void ClearPending()
        {
            pendingRequest = default;
            hasPendingRequest = false;
            Progress = 0f;
            IsTraveling = false;
            activeOperationId = string.Empty;
            sourceScene = string.Empty;
        }

        private static void ReportRejected(
            AreaTravelRequest request,
            string reason)
        {
            GameLog.Warning(
                "scene",
                "area_travel_rejected",
                GameLog.Field(
                    "destination_area",
                    request.DestinationArea.ToString()),
                GameLog.Field(
                    "arrival_token",
                    request.ArrivalToken.ToString()),
                GameLog.Field("reason", reason));
        }

        private void OnDisable()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private void Shutdown()
        {
            if (instance != this)
            {
                return;
            }

            instance = null;
            StopAllCoroutines();
            if (activeLoadOperation != null &&
                !activeLoadOperation.isDone)
            {
                // Unity scene operations cannot be cancelled. Releasing a
                // held activation is the only safe teardown: otherwise every
                // later scene operation remains queued behind it forever.
                activeLoadOperation.allowSceneActivation = true;
            }

            activeLoadOperation = null;
            ReleaseComposition();
            if (IsTraveling)
            {
                hasArrival = false;
                arrivalArea = default;
                arrivalToken = default;
                arrivalPosition = default;
                hasArrivalPosition = false;
                ClearPending();
            }
        }
    }
}
