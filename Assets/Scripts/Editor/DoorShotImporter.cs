using UnityEditor;

namespace BarPromenade.Editor
{
    public sealed class DoorShotImporter : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Resources/DoorShots/", System.StringComparison.Ordinal)) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            model.useFileScale = true;
            model.importCameras = model.importLights = model.importAnimation = false;
            model.animationType = ModelImporterAnimationType.None;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.preserveHierarchy = true;
            model.importNormals = ModelImporterNormals.Import;
            model.isReadable = false;
        }
    }
}
