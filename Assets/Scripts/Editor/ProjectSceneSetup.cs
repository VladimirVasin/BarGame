using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BarPromenade.Editor
{
    public static class ProjectSceneSetup
    {
        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        private const string MainMenuScenePath =
            "Assets/Scenes/MainMenu.unity";
        private const string CityScenePath = "Assets/Scenes/City.unity";
        private const string CityRidgeScenePath = "Assets/Scenes/CityRidge.unity";
        private const string DoorTransitionScenePath =
            "Assets/Scenes/DoorTransition.unity";
        private const string BarInteriorScenePath = "Assets/Scenes/BarInterior.unity";
        private const string SupermarketInteriorScenePath =
            "Assets/Scenes/SupermarketInterior.unity";
        private const string StairwellInteriorScenePath =
            "Assets/Scenes/StairwellInterior.unity";
        private const string HomeInteriorScenePath =
            "Assets/Scenes/HomeInterior.unity";
        private const string MountainRoadScenePath =
            "Assets/Scenes/MountainRoad.unity";
        private const string AreaLoadingScenePath =
            "Assets/Scenes/AreaLoading.unity";
        private const string ChurchInteriorScenePath =
            "Assets/Scenes/ChurchInterior.unity";
        private const string AlpineVillageScenePath =
            "Assets/Scenes/AlpineVillage.unity";
        private const string MothersHouseInteriorScenePath =
            "Assets/Scenes/MothersHouseInterior.unity";
        private const string CombatTestScenePath = "Assets/Scenes/CombatTest.unity";
        private const string TheaterScenePath = "Assets/Scenes/TheaterInterior.unity";
        private const string NewYearScenePath = "Assets/Scenes/" + SceneIds.NewYearSpecial + ".unity";
        private const string CityHallScenePath = "Assets/Scenes/CityHallInterior.unity";
        private const string PawnshopInteriorScenePath = "Assets/Scenes/PawnshopInterior.unity";
        private const string TestBootstrapScenePrefix =
            "Assets/InitTestScene";

        private static readonly string[] BuildScenePaths =
        {
            MainMenuScenePath,
            CityScenePath,
            DoorTransitionScenePath,
            BarInteriorScenePath,
            SupermarketInteriorScenePath,
            StairwellInteriorScenePath,
            HomeInteriorScenePath,
            MountainRoadScenePath,
            AreaLoadingScenePath,
            ChurchInteriorScenePath,
            AlpineVillageScenePath,
            MothersHouseInteriorScenePath,
            CombatTestScenePath,
            PawnshopInteriorScenePath,
            CityRidgeScenePath,
            CityHallScenePath,
            TheaterScenePath,
            NewYearScenePath
        };

        private static SceneAsset mainMenuStartScene;

        // Pipeline 1.0.1 sets ClientRequested before entering Play, even if the
        // project already runs in the background. Merely attaching is passive.
        private const string PipelinePlay = "Unity.Pipeline.RunInBackground.ClientRequested";
        private const string SavedVolume = "BarPromenade.Automation.PrePlayVolume";

        private static void RestoreAutomationVolume()
        {
            float previous = SessionState.GetFloat(SavedVolume, -1f);
            if (previous < 0f) return;
            SessionState.EraseFloat(SavedVolume);
            AudioListener.volume = previous;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void MuteAutomatedPlayBeforeSceneLoad()
        {
            if (SessionState.GetFloat(SavedVolume, -1f) >= 0f)
                AudioListener.volume = 0f;
        }

        [InitializeOnLoadMethod]
        private static void SchedulePlayModeStartScene()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                RestoreAutomationVolume();
            EditorApplication.update -=
                SuppressStartSceneForTestBootstrap;
            EditorApplication.update +=
                SuppressStartSceneForTestBootstrap;
            EditorApplication.playModeStateChanged -=
                HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged +=
                HandlePlayModeStateChanged;
            EditorApplication.delayCall -=
                ConfigurePlayModeStartScene;
            EditorApplication.delayCall +=
                ConfigurePlayModeStartScene;
        }

        public static void Run()
        {
            EnsureMainMenuScene();
            ConfigurePlayModeStartScene();
            EnsureCityScene();
            EnsureDoorTransitionScene();
            EnsureInteriorScene();
            EnsureSupermarketInteriorScene();
            EnsurePawnshopInteriorScene();
            EnsureStairwellInteriorScene();
            EnsureHomeInteriorScene();
            EnsureMountainRoadScene();
            EnsureAreaLoadingScene();
            EnsureChurchInteriorScene();
            EnsureAlpineVillageScene();
            EnsureMothersHouseInteriorScene();
            EnsureCombatTestScene();
            EnsureEmptyAdditiveScene(CityRidgeScenePath);
            EnsureEmptyAdditiveScene(CityHallScenePath);
            EnsureEmptyAdditiveScene(TheaterScenePath);
            EnsureEmptyAdditiveScene(NewYearScenePath);
            ConfigureBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(
                MainMenuScenePath,
                OpenSceneMode.Single);
            Debug.Log("Bar Promenade scenes and Build Settings are configured.");
        }

        public static void BuildWindows()
        {
            BuildPlayer(BuildTarget.StandaloneWindows64,
                "Build/Windows/BarPromenade.exe", "Windows");
        }

        [MenuItem("Bar Promenade/Build/New Year/Windows x64")]
        public static void BuildNewYearWindows() => BuildPlayer(BuildTarget.StandaloneWindows64,
            "Build/NewYear/Windows/NewYearSpecial.exe", "Windows", newYearOnly: true);

        [MenuItem("Bar Promenade/Build/New Year/macOS Universal")]
        public static void BuildNewYearMacOS() => BuildMacOSPlayer(false, newYearOnly: true);

        // Capture timings only in the requested measurement player. Leave
        // ordinary builds and the checkout on their original settings.
        public static void BuildMacOSPerformance() => BuildMeasurementPlayer(false);
        public static void BuildMacOSProfiler() => BuildMeasurementPlayer(true);

        private static void BuildMeasurementPlayer(bool profiling)
        {
            bool previous = PlayerSettings.enableFrameTimingStats;
            try
            {
                PlayerSettings.enableFrameTimingStats = true;
                BuildMacOSPlayer(true, profiling);
            }
            finally
            {
                PlayerSettings.enableFrameTimingStats = previous;
            }
        }

        public static void BuildMacOS() => BuildMacOSPlayer(false);

        private static void BuildMacOSPlayer(bool performance, bool profiling = false, bool newYearOnly = false)
        {
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) !=
                ScriptingImplementation.Mono2x)
                throw new InvalidOperationException("The macOS build requires the existing Mono backend.");
            GraphicsDeviceType[] graphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneOSX);
            if (graphics.Length == 0 || graphics[0] != GraphicsDeviceType.Metal)
                throw new InvalidOperationException("The macOS build requires Metal as its first graphics API.");

            // OSXStandalone.UserBuildSettings.architecture uses this target-local
            // setting. Preserve its raw value, including an implicit default,
            // without requiring the Mac support assembly on Windows editors.
            const string platform = "OSXUniversal";
            const string setting = "Architecture";
            string previous = EditorUserBuildSettings.GetPlatformSettings(platform, setting);
            try
            {
                EditorUserBuildSettings.SetPlatformSettings(platform, setting, "x64arm64");
                BuildPlayer(BuildTarget.StandaloneOSX,
                    newYearOnly ? "Build/NewYear/macOS/NewYearSpecial.app" :
                    profiling ? "Build/Profiler/BarPromenade.app" :
                        performance ? "Build/Performance/BarPromenade.app" : "Build/macOS/BarPromenade.app",
                    "macOS", performance, profiling, newYearOnly);
            }
            finally
            {
                EditorUserBuildSettings.SetPlatformSettings(platform, setting, previous);
            }
        }

        // Pass the special as the only scene to the pipeline. Never swap the
        // Editor's launch scene or global Build Settings for a gift build.
        public static string[] ScenesForBuild(bool newYearOnly) =>
            newYearOnly ? new[] { NewYearScenePath } : (string[])BuildScenePaths.Clone();

        private static void BuildPlayer(BuildTarget target, string location, string platform, bool performance = false,
            bool profiling = false, bool newYearOnly = false)
        {
            PrepareAnimationDependencies();
            EnsureEmptyAdditiveScene(NewYearScenePath);
            if (!newYearOnly)
            {
                EnsureMountainRoadScene();
                EnsureAreaLoadingScene();
                EnsureChurchInteriorScene();
                EnsureAlpineVillageScene();
                EnsureMothersHouseInteriorScene();
                EnsureCombatTestScene();
                EnsureEmptyAdditiveScene(CityRidgeScenePath);
                EnsureEmptyAdditiveScene(CityHallScenePath);
                EnsureEmptyAdditiveScene(TheaterScenePath);
                ConfigureBuildScenes();
            }
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(location));
            // Packaging normalizes the internal macOS executable name. Unity
            // otherwise leaves that signed executable beside the next build's
            // product-named one, so recreate only this generated .app bundle.
            if (target == BuildTarget.StandaloneOSX && System.IO.Directory.Exists(location))
                FileUtil.DeleteFileOrDirectory(location);
            var options = new BuildPlayerOptions
            {
                scenes = ScenesForBuild(newYearOnly),
                locationPathName = location,
                target = target,
                options = profiling ? BuildOptions.Development : BuildOptions.None
            };
            if (performance) options.extraScriptingDefines = new[] { "BP_GRAPHICS_BENCH" };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"{platform} build failed: {report.summary.result}, " +
                    $"{report.summary.totalErrors} errors.");
            }

            Debug.Log(
                $"{platform} build succeeded: {report.summary.totalSize} bytes, " +
                $"{report.summary.totalWarnings} warnings.");
        }

        // A command-line build can precede the delayed registration of the
        // animation importer. Resolve the same dependencies as the bake before
        // entering the read-only build checks.
        private static void PrepareAnimationDependencies()
        {
            CombatTestAssetSetup.EnsureLocalImports();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        public static void ConfigurePlayModeStartScene()
        {
            EditorApplication.delayCall -=
                ConfigurePlayModeStartScene;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            SetMainMenuAsPlayModeStartScene();
        }

        public static bool IsTestBootstrapScenePath(
            string scenePath)
        {
            const string suffix = ".unity";
            if (string.IsNullOrEmpty(scenePath) ||
                !scenePath.StartsWith(
                    TestBootstrapScenePrefix,
                    StringComparison.Ordinal) ||
                !scenePath.EndsWith(
                    suffix,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int guidLength =
                scenePath.Length -
                TestBootstrapScenePrefix.Length -
                suffix.Length;
            return guidLength > 0 &&
                   Guid.TryParse(
                       scenePath.Substring(
                           TestBootstrapScenePrefix.Length,
                           guidLength),
                       out _);
        }

        private static void SuppressStartSceneForTestBootstrap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            TrySuppressStartSceneForTestBootstrap();
        }

        private static void HandlePlayModeStateChanged(
            PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                if (Application.isBatchMode || SessionState.GetBool(PipelinePlay, false) ||
                    Environment.GetEnvironmentVariable("BP_SILENT_PLAY") == "1")
                {
                    // SessionState survives script reloads. Keep DSP clocks, pause,
                    // and the user's Game view mute preference intact.
                    SessionState.SetFloat(SavedVolume, AudioListener.volume);
                    AudioListener.volume = 0f;
                }
                if (!TrySuppressStartSceneForTestBootstrap() &&
                    !TrySuppressStartSceneForTerracePilot())
                {
                    SetMainMenuAsPlayModeStartScene();
                }
            }
            else if (state == PlayModeStateChange.EnteredPlayMode)
            {
                MuteAutomatedPlayBeforeSceneLoad();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                RestoreAutomationVolume();
                SetMainMenuAsPlayModeStartScene();
            }
        }

        private static bool TrySuppressStartSceneForTerracePilot()
        {
            Scene activeScene = EditorSceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !string.IsNullOrEmpty(activeScene.path))
                return false;

            // Only the explicit, unsaved authoring prototype may bypass the
            // normal MainMenu startup. Inspect once on entry to Play, not on
            // every editor update, and preserve the existing exit restoration.
            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                if (root.GetComponent<CityTerracePilotRoot>() == null) continue;
                EditorSceneManager.playModeStartScene = null;
                return true;
            }
            return false;
        }

        private static bool
            TrySuppressStartSceneForTestBootstrap()
        {
            Scene activeScene =
                EditorSceneManager.GetActiveScene();
            if (!activeScene.IsValid() ||
                !IsTestBootstrapScenePath(activeScene.path))
            {
                return false;
            }

            if (EditorSceneManager.playModeStartScene != null)
            {
                EditorSceneManager.playModeStartScene = null;
            }

            return true;
        }

        private static void SetMainMenuAsPlayModeStartScene()
        {
            if (mainMenuStartScene == null)
            {
                mainMenuStartScene =
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(
                        MainMenuScenePath);
            }

            SceneAsset mainMenu = mainMenuStartScene;
            if (mainMenu != null &&
                EditorSceneManager.playModeStartScene != mainMenu)
            {
                EditorSceneManager.playModeStartScene = mainMenu;
            }
        }

        private static void EnsureMainMenuScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(
                    MainMenuScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(
                    scene,
                    MainMenuScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{MainMenuScenePath}'.");
            }
        }

        private static void EnsureCityScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CityScenePath) != null)
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SampleScenePath) == null)
            {
                throw new InvalidOperationException(
                    $"Neither '{SampleScenePath}' nor '{CityScenePath}' exists.");
            }

            string error = AssetDatabase.MoveAsset(SampleScenePath, CityScenePath);
            if (!string.IsNullOrEmpty(error))
            {
                throw new InvalidOperationException(error);
            }
        }

        private static void EnsureInteriorScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BarInteriorScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, BarInteriorScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{BarInteriorScenePath}'.");
            }
        }

        private static void EnsureDoorTransitionScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DoorTransitionScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, DoorTransitionScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{DoorTransitionScenePath}'.");
            }
        }

        private static void EnsureSupermarketInteriorScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(
                    SupermarketInteriorScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(
                    scene,
                    SupermarketInteriorScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{SupermarketInteriorScenePath}'.");
            }
        }

        private static void EnsureHomeInteriorScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(
                    HomeInteriorScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(
                    scene,
                    HomeInteriorScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{HomeInteriorScenePath}'.");
            }
        }

        private static void EnsureStairwellInteriorScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(
                    StairwellInteriorScenePath) != null)
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(
                    scene,
                    StairwellInteriorScenePath))
            {
                throw new InvalidOperationException(
                    $"Failed to create '{StairwellInteriorScenePath}'.");
            }
        }

        private static void EnsureMountainRoadScene()
        {
            EnsureEmptyAdditiveScene(MountainRoadScenePath);
        }

        private static void EnsureAreaLoadingScene()
        {
            EnsureEmptyAdditiveScene(AreaLoadingScenePath);
        }

        private static void EnsureChurchInteriorScene()
        {
            EnsureEmptyAdditiveScene(ChurchInteriorScenePath);
        }

        private static void EnsureAlpineVillageScene()
        {
            EnsureEmptyAdditiveScene(AlpineVillageScenePath);
        }

        private static void EnsureMothersHouseInteriorScene()
        {
            EnsureEmptyAdditiveScene(MothersHouseInteriorScenePath);
        }

        private static void EnsureCombatTestScene()
        {
            EnsureEmptyAdditiveScene(CombatTestScenePath);
        }

        [MenuItem("Bar Promenade/Configure Combat Test Scene")]
        public static void ConfigureCombatTestScene()
        {
            EnsureCombatTestScene();
            ConfigureBuildScenes();
            AssetDatabase.SaveAssets();
        }

        public static void EnsurePawnshopInteriorScene() => EnsureEmptyAdditiveScene(PawnshopInteriorScenePath);

        [MenuItem("Bar Promenade/Configure Pawnshop Scene")]
        public static void ConfigurePawnshopScene()
        {
            EnsurePawnshopInteriorScene();
            ConfigureBuildScenes();
        }

        [MenuItem("Bar Promenade/Configure Theater Scene")]
        public static void ConfigureTheaterScene()
        {
            EnsureEmptyAdditiveScene(TheaterScenePath);
            ConfigureBuildScenes();
        }

        private static void EnsureEmptyAdditiveScene(string scenePath)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null)
            {
                return;
            }

            Scene previousScene = EditorSceneManager.GetActiveScene();
            bool canCreateAdditively =
                previousScene.IsValid() &&
                previousScene.isLoaded &&
                !string.IsNullOrEmpty(previousScene.path);
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                canCreateAdditively
                    ? NewSceneMode.Additive
                    : NewSceneMode.Single);
            try
            {
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                {
                    throw new InvalidOperationException(
                        $"Failed to create '{scenePath}'.");
                }
            }
            finally
            {
                if (canCreateAdditively &&
                    previousScene.IsValid() &&
                    previousScene.isLoaded)
                {
                    SceneManager.SetActiveScene(previousScene);
                }

                if (canCreateAdditively &&
                    scene.IsValid() &&
                    scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void ConfigureBuildScenes()
        {
            var scenes = new EditorBuildSettingsScene[
                BuildScenePaths.Length];
            for (int index = 0;
                 index < BuildScenePaths.Length;
                 index++)
            {
                scenes[index] = new EditorBuildSettingsScene(
                    BuildScenePaths[index],
                    true);
            }

            EditorBuildSettings.scenes = scenes;
        }
    }
}
