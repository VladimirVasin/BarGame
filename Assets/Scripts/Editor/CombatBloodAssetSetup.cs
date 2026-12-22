using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Editor
{
    /// <summary>Restores each authored wound surface to the exact production skin binding.</summary>
    public sealed class CombatBloodAssetSetup : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/CombatBlood/";
        private static string SourceFor(string path) => path.Contains("Hero") ? "Assets/Player3D/V2/Models/PlayerCharacter3DV2.fbx" :
            path.Contains("WoundsZombie") ? "Assets/Resources/Combat/" + System.IO.Path.GetFileName(path).Replace("WoundsZombie", "ZombieDecayBody") :
            path.Contains("Crane") ? "Assets/Resources/Combat/CraneBody.fbx" :
            path.Contains("Room") ? "Assets/Resources/Combat/RoomBody.fbx" :
            path.Contains("Imprint") ? "Assets/Resources/Combat/ImprintBody.fbx" :
            path.Contains("LongExposure") ? "Assets/Resources/Combat/LongExposureBody.fbx" : "Assets/Resources/VillageLife/StationWorker.fbx";
        // GetVersion affects every model and texture import in the project.
        // Only the three new derivatives can have been read as StationWorker by
        // the previous domain when scripts and assets arrived in one refresh.
        public override uint GetVersion() => 4;

        [InitializeOnLoadMethod]
        private static void ScheduleWoundImportCheck()
        {
            if (!AssetDatabase.IsAssetImportWorkerProcess())
                EditorApplication.delayCall += RetryStaleZombieImports;
        }

        private static void RetryStaleZombieImports()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RetryStaleZombieImports;
                return;
            }
            for (int variant = 0; variant < 3; variant++)
            {
                string path = Folder + "WoundsZombie" + variant + ".fbx";
                if (!System.IO.File.Exists(path)) continue;
                var log = AssetImporter.GetImportLog(path);
                if (log == null) continue;
                foreach (var entry in log.logEntries)
                {
                    if ((entry.flags & UnityEditor.AssetImporters.ImportLogFlags.Error) == 0 ||
                        !entry.message.Contains("Authored wound detached from source")) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate |
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.DontDownloadFromCacheServer);
                    break;
                }
            }
        }

        private bool IsBlood => assetPath.StartsWith(Folder, StringComparison.Ordinal);

        private void OnPreprocessTexture()
        {
            if (!IsBlood || !(assetImporter is TextureImporter importer)) return;
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }

        private void OnPreprocessModel()
        {
            if (!IsBlood || !(assetImporter is ModelImporter importer)) return;
            importer.globalScale = 1f; importer.useFileScale = true; importer.bakeAxisConversion = true;
            importer.preserveHierarchy = true; importer.optimizeGameObjects = false;
            importer.importCameras = false; importer.importLights = false; importer.addCollider = false;
            importer.importBlendShapes = false; importer.importAnimation = false;
            // None discards FBX skin bindings; these are passive meshes but
            // still require the production Generic skeleton for import.
            bool wounds = assetPath.Contains("Wounds");
            if (wounds) context.DependsOnArtifact(SourceFor(assetPath));
            importer.animationType = wounds ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            if (wounds) importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.isReadable = true; importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (!IsBlood || !assetPath.Contains("Wounds")) return;
            string sourcePath = SourceFor(assetPath);
            context.DependsOnSourceAsset(sourcePath);
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            // A fresh checkout can import a derivative before its production
            // source. The artifact dependency retries it after that source is ready.
            if (source == null) return;
            var originals = new Dictionary<string, SkinnedMeshRenderer>(StringComparer.Ordinal);
            foreach (SkinnedMeshRenderer renderer in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                originals[renderer.name] = renderer;
            var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform bone in model.GetComponentsInChildren<Transform>(true)) bones[bone.name] = bone;
            foreach (SkinnedMeshRenderer patch in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string[] parts = patch.name.Split(new[] { "__" }, StringSplitOptions.None);
                if (parts.Length != 3 || !originals.TryGetValue(parts[1], out SkinnedMeshRenderer original))
                    throw new InvalidOperationException("Wound has no original surface: " + patch.name);
                Mesh authored = patch.sharedMesh, skin = original.sharedMesh;
                Vector3[] vertices = authored.vertices, normals = authored.normals;
                Vector3[] sourceVertices = skin.vertices, sourceNormals = skin.normals;
                BoneWeight[] sourceWeights = skin.boneWeights, weights = new BoneWeight[vertices.Length];
                int[] sourceIndices = new int[vertices.Length];
                float lift = .0018f / Mathf.Max(.0001f, original.transform.lossyScale.x);
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 world = patch.transform.TransformPoint(vertices[i]);
                    float best = float.PositiveInfinity;
                    int closest = -1;
                    for (int j = 0; j < sourceVertices.Length; j++)
                    {
                        float distance = (original.transform.TransformPoint(sourceVertices[j]) - world).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance; closest = j;
                    }
                    if (closest < 0 || best > .000225f)
                        throw new InvalidOperationException("Authored wound detached from source (metres): " + patch.name + ": " + Mathf.Sqrt(best));
                    vertices[i] = sourceVertices[closest] + sourceNormals[closest] * lift;
                    normals[i] = sourceNormals[closest]; weights[i] = sourceWeights[closest];
                    sourceIndices[i] = closest;
                }
                authored.vertices = vertices; authored.normals = normals; authored.boneWeights = weights;
                // The original grip closes palms/fingers with blend shapes.
                // Preserve those exact local deltas as well as their bone skin;
                // an open-hand overlay is not the gripping surface it covers.
                authored.ClearBlendShapes();
                Vector3[] sourceDelta = new Vector3[skin.vertexCount], sourceNormalDelta = new Vector3[skin.vertexCount];
                Vector3[] delta = new Vector3[vertices.Length], normalDelta = new Vector3[vertices.Length];
                for (int shape = 0; shape < skin.blendShapeCount; shape++)
                    for (int frame = 0; frame < skin.GetBlendShapeFrameCount(shape); frame++)
                    {
                        skin.GetBlendShapeFrameVertices(shape, frame, sourceDelta, sourceNormalDelta, null);
                        for (int vertex = 0; vertex < vertices.Length; vertex++)
                        {
                            int originalIndex = sourceIndices[vertex];
                            delta[vertex] = sourceDelta[originalIndex] + sourceNormalDelta[originalIndex] * lift;
                            normalDelta[vertex] = sourceNormalDelta[originalIndex];
                        }
                        authored.AddBlendShapeFrame(skin.GetBlendShapeName(shape), skin.GetBlendShapeFrameWeight(shape, frame),
                            delta, normalDelta, null);
                    }
                authored.bindposes = skin.bindposes; authored.RecalculateBounds();
                Transform[] ordered = new Transform[original.bones.Length];
                for (int i = 0; i < ordered.Length; i++)
                    if (!bones.TryGetValue(original.bones[i].name, out ordered[i]))
                        throw new InvalidOperationException("Wound lost source bone " + original.bones[i].name);
                patch.bones = ordered;
                patch.localBounds = authored.bounds;
            }
        }

        private static readonly string[] Bodies =
            { "Hero", "Npc", "Crane", "Room", "Imprint", "LongExposure", "Zombie0", "Zombie1", "Zombie2" };

        public static void BuildOrThrow()
        {
            foreach (string file in new[] { "BloodShapes.fbx", "BloodSurface.png" })
                AssetDatabase.ImportAsset(Folder + file, ImportAssetOptions.ForceSynchronousImport);
            foreach (string kind in Bodies)
                AssetDatabase.ImportAsset(Folder + "Wounds" + kind + ".fbx", ImportAssetOptions.ForceSynchronousImport);
            ValidateOrThrow();
            Debug.Log("COMBAT BLOOD IMPORTED SURFACES AND SKIN BINDINGS OK");
        }

        // Validate the imported result even if Unity has reused an older Library.
        // The Player resolves every patch and blend shape against this exact skin.
        internal static void ValidateOrThrow()
        {
            foreach (string kind in Bodies)
            {
                string path = Folder + "Wounds" + kind + ".fbx";
                var original = AssetDatabase.LoadAssetAtPath<GameObject>(SourceFor(path));
                if (!original) throw new InvalidOperationException("Missing combat skin: " + kind);
                var sources = new Dictionary<string, SkinnedMeshRenderer>(StringComparer.Ordinal);
                foreach (var skin in original.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    sources[skin.name] = skin;
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                int skinnedCount = model != null ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length : 0;
                if (model == null || skinnedCount < 16)
                    throw new InvalidOperationException("Combat blood requires its authored wound surfaces: " + kind +
                        "; skinned=" + skinnedCount + "; static=" + (model != null ? model.GetComponentsInChildren<MeshRenderer>(true).Length : 0));
                foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Mesh mesh = renderer.sharedMesh;
                    if (mesh == null || mesh.boneWeights.Length != mesh.vertexCount || mesh.uv.Length != mesh.vertexCount ||
                        mesh.bindposes.Length != renderer.bones.Length)
                        throw new InvalidOperationException("Invalid wound skin/UV contract: " + renderer.name);
                    string[] parts = renderer.name.Split(new[] { "__" }, StringSplitOptions.None);
                    if (parts.Length != 3 || !sources.TryGetValue(parts[1], out var source))
                        throw new InvalidOperationException($"Missing wound source {kind}/{renderer.name}");
                    Mesh body = source.sharedMesh;
                    var poses = mesh.bindposes;
                    var expected = body.bindposes;
                    var bones = renderer.bones;
                    var rig = source.bones;
                    if (poses.Length != expected.Length || bones.Length != rig.Length ||
                        mesh.blendShapeCount != body.blendShapeCount)
                        throw new InvalidOperationException($"Wrong wound rig {kind}/{renderer.name}");
                    for (int i = 0; i < bones.Length; i++)
                        if (!bones[i] || !rig[i] || bones[i].name != rig[i].name || !poses[i].Equals(expected[i]))
                            throw new InvalidOperationException($"Wrong wound bone {kind}/{renderer.name}/{i}");
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                        if (mesh.GetBlendShapeName(i) != body.GetBlendShapeName(i) ||
                            mesh.GetBlendShapeFrameCount(i) != body.GetBlendShapeFrameCount(i))
                            throw new InvalidOperationException($"Wrong wound shape {kind}/{renderer.name}/{i}");
                    if (kind != "Crane" && !kind.StartsWith("Zombie", StringComparison.Ordinal) &&
                        (renderer.name.Contains("Hand") || renderer.name.Contains("Finger") || renderer.name.Contains("Thumb") ||
                        renderer.name.Contains("Glove")) && mesh.blendShapeCount == 0)
                        throw new InvalidOperationException("The hand wound lost its production grip shape: " + renderer.name);
                }
            }
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "BloodSurface.png") == null)
                throw new InvalidOperationException("Combat blood requires its 2D cutout texture.");
        }
    }
}
