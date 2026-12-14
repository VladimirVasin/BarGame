using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace BarPromenade.Tests.EditMode
{
    internal sealed class AssetBuildImportObserver : AssetPostprocessor
    {
        private static HashSet<string> imported;

        internal static HashSet<string> Capture(Action build)
        {
            imported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                build();
                return imported;
            }
            finally
            {
                imported = null;
            }
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            imported?.UnionWith(importedAssets);
        }
    }

    public sealed class ModelManifestImportTests
    {
        [TestCase("MountainRoadMiscAssetSetup")]
        [TestCase("StairwellCatAssetSetup")]
        public void RebuildReadsManifestWithoutReimport(string setupName)
        {
            Type setup = Type.GetType($"BarPromenade.Editor.{setupName}, BarPromenade.Editor", true);
            string manifest = (string)setup.GetField("ManifestPath").GetRawConstantValue();
            string model = (string)setup.GetField("ModelPath").GetRawConstantValue();
            var build = setup.GetMethod("BuildOrThrow", Type.EmptyTypes);
            var queued = setup.GetMethod("RunQueuedBuild", BindingFlags.NonPublic | BindingFlags.Static);
            var validate = setup.GetMethod("ValidateOrThrow", Type.EmptyTypes);

            var manualImports = AssetBuildImportObserver.Capture(() => build.Invoke(null, null));
            Assert.That(manualImports, Does.Contain(model), "The observer must see the explicit FBX import.");
            Assert.That(manualImports, Does.Not.Contain(manifest));

            // Invoke the delayCall synchronously while the import observer is attached.
            var queuedImports = AssetBuildImportObserver.Capture(() => queued.Invoke(null, null));
            Assert.That(queuedImports, Does.Not.Contain(manifest));
            Assert.That(queuedImports, Does.Not.Contain(model));
            validate.Invoke(null, null);
        }
    }
}
