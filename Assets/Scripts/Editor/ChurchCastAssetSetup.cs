using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Editor
{
    /// <summary>Wardrobe-only prefab variants keep liturgical layers off street actors.</summary>
    public static class ChurchCastAssetSetup
    {
        private const string Models = "Assets/Church/Models/";
        private const string Model = Models + "ChurchVestments.fbx";

        [MenuItem("Bar Promenade/Church/Rebuild Parish Wardrobe")]
        public static void BuildOrThrow()
        {
            AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importLights = importer.importCameras = false;
            importer.addCollider = false;
            importer.SaveAndReimport();
            var meshes = AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<MeshFilter>(true)
                .ToDictionary(part => part.name, part => part.sharedMesh);
            Texture2D fabric = ImportTexture("Vestments", false);
            const string finishPath = "Assets/Church/Materials/ParishWool.mat";
            Material finish = CharacterSurfaceMaterialSetup.EnsureSharedMaterial(finishPath,
                Resources.Load<Material>(CityFairChildAssetProvider.DetailMaterialPath),
                CharacterSurfaceRecipe.Clothing, ImportSurface(true), ImportSurface(false), fabric);
            Build(DefaultNpcCatalog.OrdinaryWorker, DefaultNpcCatalog.ClergyResourcePath, null, 0);
            Build(DefaultNpcCatalog.StreetChild, DefaultNpcCatalog.ChoirBoyResourcePath, CityFairChildAssetSetup.EnsureBoyPigments(), 0);
            Build(DefaultNpcCatalog.StreetGirl, DefaultNpcCatalog.ChoirGirlResourcePath, ImportTexture("ChoirGirls", true), 1);
            const string lensPath = "Assets/Resources/Church/ConfessionalLenses.mat";
            if (!AssetDatabase.LoadAssetAtPath<Material>(lensPath))
                AssetDatabase.CreateAsset(new Material(Resources.Load<Shader>("Shaders/ConfessionalLenses")), lensPath);
            AssetDatabase.SaveAssets();

            void Build(string modelId, string destination, Texture2D faces, int first)
            {
                var actor = (GameObject)PrefabUtility.InstantiatePrefab(DefaultNpcCatalog.GetPrefab(modelId));
                try
                {
                    actor.name = Path.GetFileName(destination);
                    var wardrobe = actor.GetComponent<NpcWardrobe>();
                    var catalog = new List<NpcWardrobe.ItemBinding>(wardrobe.Items);
                    if (faces)
                    {
                        Add("vestment.choir", new[] { "ChoirCape", "ChoirScore" }, wardrobe.Garments
                            .Select(part => part.Renderer)
                            .Where(r => !r.name.Contains("Hair") && !r.name.Contains("Sleeve") &&
                                !r.name.Contains("Cuff") && !r.name.Contains("Boots") && !r.name.Contains("Trousers"))
                            .ToArray());
                    }
                    else
                    {
                        Add("vestment.chasuble", new[] { "Chasuble" }, Array.Empty<Renderer>());
                        Add("vestment.stole", new[] { "ConfessorStole" }, Array.Empty<Renderer>());
                    }
                    var original = (Material)new SerializedObject(wardrobe).FindProperty("material").objectReferenceValue;
                    wardrobe.ConfigureModular(modelId, wardrobe.Atlas, original, wardrobe.BodyRenderers.ToArray(),
                        catalog.ToArray(), wardrobe.Presets.ToArray(), wardrobe.CurrentOutfitId);
                    wardrobe.ValidateBindings();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(wardrobe);
                    if (faces)
                    {
                        var appearance = actor.GetComponent<DefaultNpcAppearance>();
                        var bindings = Enumerable.Range(0, 3).Select(row => new DefaultNpcAppearance.FaceBinding(
                            DefaultNpcPopulation.ChurchChoirId(first + row * 2), faces, row, true)).ToArray();
                        var surface = actor.GetComponentsInChildren<Renderer>(true)
                            .Single(renderer => renderer.name == CityFairChildAssetProvider.FaceRendererName);
                        appearance.Configure(bindings, bindings[0].Id, appearance.HairColors.ToArray(),
                            Array.Empty<Renderer>(), surface, surface);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(appearance);
                    }
                    string path = "Assets/Resources/" + destination + ".prefab";
                    if (!PrefabUtility.SaveAsPrefabAsset(actor, path))
                        throw new InvalidOperationException("Cannot save parish wardrobe at " + path);

                    void Add(string id, string[] names, Renderer[] covers)
                    {
                        var parts = new List<NpcWardrobe.GarmentBinding>();
                        foreach (string name in names)
                        {
                            var node = new GameObject(name);
                            node.transform.SetParent(actor.transform, false);
                            node.AddComponent<MeshFilter>().sharedMesh = meshes[name];
                            var surface = node.AddComponent<MeshRenderer>();
                            surface.sharedMaterial = finish;
                            parts.Add(new NpcWardrobe.GarmentBinding("vestment", surface, Color.white, fabric, finish));
                        }
                        catalog.Add(new NpcWardrobe.ItemBinding(id, "vestment", parts.ToArray(), covers));
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(actor); }
            }
        }

        private static Texture2D ImportSurface(bool normal)
        {
            string path = Models + (normal ? "VestmentsNormal.png" : "VestmentsResponse.png");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            CharacterSurfaceMaterialSetup.ConfigureImport(importer, normal, 512);
            importer.SaveAndReimport();
            return CharacterSurfaceMaterialSetup.LoadMap(path, normal, 512, 256);
        }

        private static Texture2D ImportTexture(string name, bool portrait)
        {
            string path = Models + name + ".png";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = portrait ? FilterMode.Point : FilterMode.Bilinear;
            importer.mipmapEnabled = !portrait;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
