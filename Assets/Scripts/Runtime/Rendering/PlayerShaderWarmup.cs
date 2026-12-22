using System;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // A collection is recorded by the Player, including actual vertex layouts,
    // render targets, optical passes and both states of dynamic light keywords.
    // Never rebuild its keyword sets from currently visible materials.
    internal static class PlayerShaderWarmup
    {
        private const int BatchSize = 32;
        internal const int MaximumStates = 4096;
        private static ResourceRequest request;
        private static GraphicsStateCollection collection;
        private static JobHandle batch;
        private static bool started, pending, active;
        private static int completed;
        private static double startTime;
        private static string quality;

        internal static string ResourcePath(RuntimePlatform platform, GraphicsDeviceType api, string level) =>
            $"Shaders/Player-{platform}-{api}-{level}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            if (pending) batch.Complete();
            started = pending = active = false;
            completed = 0;
            request = null;
            collection = null;
        }

        internal static void Begin()
        {
            if (started || Application.isEditor || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            started = true;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bp-city-pso-record") >= 0) return;
#endif
            quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            startTime = Time.realtimeSinceStartupAsDouble;
            request = Resources.LoadAsync<GraphicsStateCollection>(
                ResourcePath(Application.platform, SystemInfo.graphicsDeviceType, quality));
            active = request != null;
        }

        // Pumped by the existing asset warmer. Only one job can be in flight.
        // Never wait on the render thread, gameplay, a door opening or an input.
        internal static void Advance()
        {
            if (!active) return;
            try
            {
                if (request != null)
                {
                    if (!request.isDone) return;
                    collection = request.asset as GraphicsStateCollection;
                    request = null;
                    if (!collection || collection.runtimePlatform != Application.platform ||
                        collection.graphicsDeviceType != SystemInfo.graphicsDeviceType ||
                        collection.qualityLevelName != quality ||
                        collection.totalGraphicsStateCount is <= 0 or > MaximumStates)
                    {
                        Finish("unavailable");
                        return;
                    }
                }
                if (pending)
                {
                    if (!batch.IsCompleted) return;
                    pending = false;
                    batch.Complete();
                    if (!collection.isWarmedUp && completed >= collection.completedWarmupCount)
                    {
                        Finish("stalled");
                        return;
                    }
                    completed = collection.completedWarmupCount;
                }
                if (collection.isWarmedUp)
                {
                    Finish("ready");
                    return;
                }
                batch = collection.WarmUpProgressively(BatchSize, default);
                pending = true;
                JobHandle.ScheduleBatchedJobs();
            }
            catch (Exception error)
            {
                // A stale device-specific cache must not prevent normal loading.
                Finish("failed");
                Debug.LogWarning($"Shader warmup skipped: {error.Message}");
            }
        }

        private static void Finish(string result)
        {
            active = false;
            request = null;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            double seconds = Time.realtimeSinceStartupAsDouble - startTime;
            Debug.Log($"PLAYER_PSO {result} completed={completed} states={collection?.totalGraphicsStateCount} " +
                $"variants={collection?.variantCount} wall={seconds:F3}s");
#endif
            // FinishMenuCleanup unloads unused assets just before play. Keep one
            // validated collection through that sweep and subsequent area changes.
            if (result != "ready") collection = null;
        }
    }
}
