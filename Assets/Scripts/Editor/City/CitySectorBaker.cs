using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade.Editor
{
    [InitializeOnLoad]
    public static class CitySectorBaker
    {
        private const string Request = "BarPromenade.BakeCitySectors";
        static CitySectorBaker()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Request, false))
                    EditorApplication.delayCall += Generate;
            };
        }

        [MenuItem("Bar Promenade/City/Bake City and Ridge Sectors")]
        public static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Start the sector bake from Edit Mode.");
            SessionState.SetBool(Request, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Generate()
        {
            SessionState.EraseBool(Request);
            string stage = Path.Combine(Path.GetTempPath(), "bargame-sectors-" + Guid.NewGuid().ToString("N"));
            int status = 1;
            try
            {
                Directory.CreateDirectory(stage);
                CitySectorArchive.OutputDirectory = stage;
                CityLayoutCache.Reset();
                var blueprint = CityBlueprintCatalog.Default;
                var settings = CityGenerationSettings.Default;
                int seed = GameSessionState.DefaultCitySeed;
                CityLayoutCache.PrimeCityPlans(blueprint, settings, seed, "editor_sector_bake");
                var layout = CityLayoutCache.GetOrGenerate(blueprint, settings, seed);
                WritePlan(CityBuildingEntrancePlan.BakedFile, w => CityBuildingEntrancePlan.ForLayout(layout).WriteBaked(layout, w));
                WritePlan(CityResidentialCourtyardPlan.BakedFile, w => CityResidentialCourtyardPlan.ForLayout(layout).WriteBaked(w));
                WritePlan(CitySectorBusRoutes.FileName, w => CitySectorBusRoutes.Write(w, CityDistrictBusPlanner.CreateRoadRouting(layout)));
                var upper = new System.Collections.Generic.List<StreetLampDescriptor>();
                CityNightWorldBuilder.AppendHillsideLamps(layout, upper);
                WritePlan(CitySectorFixtures.HillsideLights, w => CitySectorFixtures.WriteNight(w,
                    new CityNightFixturePlan(upper, Array.Empty<TrafficSignalDescriptor>())));
                var fixtures = CityLayoutCache.GetOrCreateNightPlan(layout);
                WritePlan(CitySectorFixtures.Lights, w => CitySectorFixtures.WriteNight(w, fixtures));
                WritePlan(CitySectorFixtures.Furniture, w => CitySectorFixtures.WriteFurniture(w,
                    CityWorldPlans.GetOrCreate(layout).GetDecoration(fixtures)));
                var plans = CityWorldPlans.GetOrCreate(layout);
                WritePlan(RoadWalkableArea.ArchiveFile, RoadWalkableArea.FromLayout(layout, plans.MountainBoundary).WriteBaked);
                WritePlan(CitySharedDressing.YardsFile, w => CitySharedDressing.WriteYards(w, plans.FringeYard));
                WritePlan(CitySharedDressing.LitterFile, w => CitySharedDressing.WriteLitter(w, plans.GetLitter(fixtures)));
                WritePlan(CityLaundryPlan.ArchiveFile, CityLaundryPlan.ForLayout(layout).WritePlacement);
                WritePlan(CityDogParkPlan.ArchiveFile, CityDogParkPlan.ForLayout(layout).WritePlacement);
                WritePlan(CityCoastalInfrastructurePlan.ArchiveFile, CityCoastalInfrastructurePlan.ForLayout(layout).WriteBaked);
                WritePlan(CityHillsideGroundGrid.BaselineFile, w => CityHillsideGroundGrid.WriteBanks(w, CityHillsideGroundGrid.ForLayout(layout)));
                WritePlan(CityHillsideGroundGrid.FinishedFile, w => CityHillsideGroundGrid.WriteBanks(w, CityHillsideGroundGrid.ForSurface(layout)));
                WritePlan(CityHillsideQuarterGroundGrid.ArchiveFile, CityHillsideQuarterGroundGrid.ForLayout(layout).WriteBaked);
                var partition = new CityDistrictStreamingPlan(layout);
                foreach (bool ridge in new[] { false, true })
                {
                    var root = new GameObject(ridge ? "Bake Ridge" : "Bake City");
                    try
                    {
                        using var banks = new CityBankStreaming(layout, partition, ridge);
                        CityWorldResult world = null;
                        RuntimeComposition.RunSynchronously(CityWorldBuilder.BuildSteps(root.transform, layout, settings,
                            CityLayoutCache.GetOrCreateNightPlan(layout), result => world = result, partition: partition, ridgeOnly: ridge, banks: banks));
                        CityBackdropBake.Write(world, banks, Path.Combine(stage, ridge ? "ridge.backdrop" : "city.backdrop"));
                    }
                    finally { root.SetActive(false); Object.Destroy(root); }
                }
                string folder = Path.Combine(Application.streamingAssetsPath, CitySectorArchive.Folder);
                Directory.CreateDirectory(folder);
                string manifest = Path.Combine(folder, "catalog.json");
                if (File.Exists(manifest)) File.Delete(manifest);
                foreach (string file in Directory.GetFiles(stage))
                {
                    string target = Path.Combine(folder, Path.GetFileName(file));
                    File.Copy(file, target + ".new", true);
                    if (File.Exists(target)) File.Replace(target + ".new", target, null);
                    else File.Move(target + ".new", target);
                }
                var catalog = new CitySectorArchive.Catalog { version = CitySectorArchive.Version,
                    blueprint = blueprint.Id, seed = seed };
                File.WriteAllText(manifest + ".new", JsonUtility.ToJson(catalog, true));
                File.Move(manifest + ".new", manifest);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("City sector bake complete: " + folder);
                status = 0;

                void WritePlan(string file, Action<BinaryWriter> export)
                {
                    using var output = File.Create(Path.Combine(stage, file));
                    CitySectorArchive.WriteRecord(output, export);
                }
            }
            catch (Exception err) { Debug.LogException(err); }
            finally
            {
                CitySectorArchive.OutputDirectory = null;
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
                if (Application.isBatchMode) EditorApplication.Exit(status);
                else EditorApplication.ExitPlaymode();
            }
        }
    }
}
