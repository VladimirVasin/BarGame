using UnityEditor;

namespace BarPromenade.Editor
{
    internal sealed class TheaterModelImporter : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Resources/City/Theater/", System.StringComparison.Ordinal)) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            if (assetPath.EndsWith("/TheaterKeeper.fbx", System.StringComparison.Ordinal))
            {
                model.animationType = ModelImporterAnimationType.Generic;
                model.importBlendShapes = true;
            }
            model.preserveHierarchy = true;
            model.importAnimation = model.importCameras = model.importLights = model.isReadable = false;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.meshCompression = ModelImporterMeshCompression.Off;
        }
    }
}
