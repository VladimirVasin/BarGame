using System;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // These are recorded Player states, including vertex layouts, attachments and
    // dynamic lighting. Material keywords alone cannot reconstruct those states.
    internal static class PlayerShaderWarmup
    {
        internal enum Group { Common, City, Interiors, Alpine, Dreams, Combat, Count }
        internal const int MaximumStates = 4096;
        private const int CoveredBatch = 4;

        private sealed class Profile
        {
            internal ResourceRequest Request;
            internal GraphicsStateCollection Collection;
            internal bool Finished;
            internal int Completed;
            internal double Started;
        }

        // One device/quality per session, one request per profile, one job across
        // all destinations. A new destination can preempt the next batch.
        private static readonly Profile[] Profiles = new Profile[(int)Group.Count];
        private static Group destination, running;
        private static JobHandle batch;
        private static bool initialized, disabled, pending, inMenu;
        private static int retained;
        private static string quality;

        internal static string ResourcePath(RuntimePlatform platform, GraphicsDeviceType api, string level,
            Group group = Group.City) =>
            $"Shaders/Player-{platform}-{api}-{level}" + (group == Group.City ? "" : "-" + group);

        internal static Group ForScene(string sceneName, bool nightmare) => sceneName switch
        {
            SceneIds.City when nightmare => Group.Dreams,
            SceneIds.City or SceneIds.CityRidge => Group.City,
            SceneIds.MountainRoad or SceneIds.AlpineVillage or SceneIds.MothersHouseInterior => Group.Alpine,
            SceneIds.CombatTest => Group.Combat,
            SceneIds.StairwellInterior when nightmare => Group.Combat,
            SceneIds.HomeInterior when nightmare => Group.Dreams,
            SceneIds.HomeInterior or SceneIds.StairwellInterior or SceneIds.BarInterior or
                SceneIds.PawnshopInterior or SceneIds.ChurchInterior or SceneIds.SupermarketInterior or
                SceneIds.CityHallInterior => Group.Interiors,
                SceneIds.TheaterInterior => Group.Interiors,
            _ => Group.Common
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            if (pending) batch.Complete();
            SceneManager.sceneLoaded -= Loaded;
            Array.Clear(Profiles, 0, Profiles.Length);
            initialized = disabled = pending = inMenu = false;
            retained = 0;
            destination = running = Group.Common;
        }

        private static void Loaded(Scene scene, LoadSceneMode mode)
        {
            // Also cover direct single-scene entries outside the travel services.
            if (mode == LoadSceneMode.Single && scene.name != SceneIds.DoorTransition &&
                scene.name != SceneIds.AreaLoading) Prioritize(scene.name);
        }

        internal static void Prioritize(string scene)
        {
            if (disabled || Application.isEditor) return;
            if (!initialized)
            {
                disabled = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
                var args = Environment.GetCommandLineArgs();
                disabled |= Array.IndexOf(args, "-bp-city-pso-record") >= 0 ||
                    Array.IndexOf(args, WorldPerformanceProbe.TraceFlag) >= 0;
#endif
                if (disabled) return;
                initialized = true;
                quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
                SceneManager.sceneLoaded += Loaded;
                Request(Group.Common);
            }

            inMenu = scene == SceneIds.MainMenu;
            bool dream = scene switch
            {
                SceneIds.City => GameSessionState.BlackoutPending,
                SceneIds.HomeInterior => GameSessionState.HomeSleepAppearanceActive ||
                    GameSessionState.HomeArrival is HomeArrivalKind.OpeningSleep or HomeArrivalKind.NewGameSleep or HomeArrivalKind.DebugSleep,
                SceneIds.StairwellInterior => GameSessionState.HomeSleepAppearanceActive,
                _ => false
            };
            destination = ForScene(scene, dream);
        }

        // On Metal even a background job can serialize work on the render
        // thread. Never enqueue another location's pipelines during gameplay.
        internal static bool CanSchedule(bool menu, bool composing) => menu || composing;

        private static Profile Request(Group group)
        {
            ref Profile profile = ref Profiles[(int)group];
            if (profile != null) return profile;
            profile = new Profile { Started = Time.realtimeSinceStartupAsDouble };
            try
            {
                profile.Request = Resources.LoadAsync<GraphicsStateCollection>(
                    ResourcePath(Application.platform, SystemInfo.graphicsDeviceType, quality, group));
                if (profile.Request == null) Finish(group, "unavailable");
            }
            catch (Exception) { Finish(group, "failed"); }
            return profile;
        }

        // Never wait for a compiler job at a door, on a camera reveal or on input.
        internal static void Advance()
        {
            if (!initialized) return;
            try
            {
                if (pending)
                {
                    if (!batch.IsCompleted) return;
                    pending = false;
                    batch.Complete();
                    Profile previous = Profiles[(int)running];
                    var active = previous.Collection;
                    if (!active.isWarmedUp && previous.Completed >= active.completedWarmupCount)
                        Finish(running, "stalled");
                    else
                    {
                        previous.Completed = active.completedWarmupCount;
                        if (active.isWarmedUp) Finish(running, "ready");
                    }
                }

                if (!CanSchedule(inMenu, CompositionDriver.IsComposing)) return;
                running = inMenu ? Group.Common : destination;
                Profile current = Request(running);
                if (current.Finished) return;
                if (current.Request != null)
                {
                    if (!current.Request.isDone) return;
                    var loaded = current.Request.asset as GraphicsStateCollection;
                    current.Request = null;
                    if (!loaded || loaded.runtimePlatform != Application.platform ||
                        loaded.graphicsDeviceType != SystemInfo.graphicsDeviceType ||
                        loaded.qualityLevelName != quality || loaded.totalGraphicsStateCount <= 0 ||
                        loaded.totalGraphicsStateCount > MaximumStates - retained)
                    {
                        Finish(running, "unavailable");
                        return;
                    }
                    retained += loaded.totalGraphicsStateCount;
                    current.Collection = loaded;
                }
                if (current.Collection.isWarmedUp)
                {
                    Finish(running, "ready");
                    return;
                }
                batch = current.Collection.WarmUpProgressively(CoveredBatch, default);
                pending = true;
                JobHandle.ScheduleBatchedJobs();
            }
            catch (Exception error)
            {
                Finish(running, "failed");
                Debug.LogWarning($"Shader warmup skipped: {error.Message}");
            }
        }

        private static void Finish(Group group, string result)
        {
            Profile profile = Profiles[(int)group];
            profile.Finished = true;
            profile.Request = null;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            double seconds = Time.realtimeSinceStartupAsDouble - profile.Started;
            Debug.Log($"PLAYER_PSO {result} group={group} completed={profile.Completed} states={profile.Collection?.totalGraphicsStateCount} " +
                $"variants={profile.Collection?.variantCount} wall={seconds:F3}s");
#endif
            // Hold successful profiles across the menu cleanup and resident returns.
            if (result == "ready" || !profile.Collection) return;
            retained -= profile.Collection.totalGraphicsStateCount;
            profile.Collection = null;
        }
    }
}
