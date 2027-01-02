using UnityEditor;
using UnityEngine;

namespace BarPromenade.Editor
{
    internal sealed class CityHallClerkImporter : AssetPostprocessor
    {
        private const string Path = "Assets/Resources/City/Hall/CityHallClerk.fbx";

        private void OnPreprocessModel()
        {
            bool clerk = assetPath == Path;
            if (!clerk && !assetPath.StartsWith("Assets/Resources/City/Hall/Office", System.StringComparison.Ordinal)) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = model.preserveHierarchy = true;
            model.importBlendShapes = clerk;
            model.animationType = clerk ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            model.importAnimation = model.importCameras = model.importLights = model.isReadable = false;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.meshCompression = ModelImporterMeshCompression.Off;
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (assetPath != Path) return;
            foreach (var part in model.GetComponentsInChildren<Renderer>())
            {
                string material = part.name switch
                {
                    "Face" => CharacterSurfaceMaterialSetup.FacePath,
                    "Copper" => "Assets/Resources/VillageLife/DefaultNpcDetailHair.mat",
                    _ => "Assets/Resources/VillageLife/DefaultNpcDetail.mat"
                };
                context.DependsOnArtifact(material);
                part.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(material);
            }
        }
    }
}
