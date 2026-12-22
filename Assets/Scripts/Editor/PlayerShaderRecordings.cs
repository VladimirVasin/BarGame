using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Editor
{
    // Invoke from Unity Pipeline on a directory of Development Player recordings.
    // Unity owns PSO identity, including attachment formats, vertex layout and passes.
    public static class PlayerShaderRecordings
    {
        public static string Publish(string directory) => Process(directory, true);
        public static string Audit(string directory) => Process(directory, false);

        private static string Process(string directory, bool publish)
        {
            string[] paths = Directory.GetFiles(directory, "*.graphicsstate", SearchOption.TopDirectoryOnly);
            if (paths.Length == 0) throw new ArgumentException("No Player graphics state recordings.");
            Array.Sort(paths, StringComparer.Ordinal);
            var captured = new GraphicsStateCollection();
            var union = new GraphicsStateCollection();
            try
            {
                Read(captured, paths[0]);
                string level = captured.qualityLevelName;
                if (Array.IndexOf(QualitySettings.names, level) < 0 ||
                    captured.runtimePlatform is not (RuntimePlatform.OSXPlayer or RuntimePlatform.WindowsPlayer))
                    throw new ArgumentException("Use a recording from a supported Player and quality level.");
                string resource = PlayerShaderWarmup.ResourcePath(captured.runtimePlatform,
                    captured.graphicsDeviceType, level);
                string asset = "Assets/Resources/" + resource + ".graphicsstate";
                for (int i = 1; i < paths.Length; i++)
                {
                    Read(union, paths[i]);
                    Merge(captured, union);
                }
                int added = 0;
                if (!publish)
                {
                    Read(union, asset);
                    int previous = union.totalGraphicsStateCount;
                    Merge(union, captured);
                    added = union.totalGraphicsStateCount - previous;
                }
                if (captured.totalGraphicsStateCount > PlayerShaderWarmup.MaximumStates)
                    throw new InvalidOperationException("Player shader state budget exceeded.");

                var variants = new List<GraphicsStateCollection.ShaderVariant>();
                captured.GetVariants(variants);
                var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var variant in variants)
                {
                    if (!variant.shader)
                        throw new InvalidOperationException("Missing recorded shader. Rebuild the recording Player.");
                    int states = captured.GetGraphicsStateCountForVariant(variant);
                    if (states == 0) continue;
                    string shader = variant.shader.name;
                    counts.TryGetValue(shader, out int count);
                    counts[shader] = count + states;
                }
                foreach (var item in counts)
                    Debug.Log($"PLAYER_PSO shader=\"{item.Key}\" states={item.Value}");

                if (publish)
                {
                    // Include the shared close-up lens and the lit crowd. A survey-only
                    // capture otherwise silently loses first-use interaction states.
                    if (!counts.ContainsKey("Hidden/Universal Render Pipeline/BokehDepthOfField") ||
                        !counts.ContainsKey("Bar Promenade/City NPC Crowd"))
                        throw new InvalidOperationException("Include close-up and populated street recordings.");
                    captured.name = Path.GetFileNameWithoutExtension(asset);
                    Import(captured, asset);
                }
                string report = $"PLAYER_PSO asset={asset} shaders={counts.Count} variants={captured.variantCount} " +
                    $"states={captured.totalGraphicsStateCount} newStates={(publish ? "published" : added.ToString())}";
                Debug.Log(report);
                return report;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(captured);
                UnityEngine.Object.DestroyImmediate(union);
            }
        }

        private static void Import(GraphicsStateCollection captured, string asset)
        {
            byte[] previous = File.Exists(asset) ? File.ReadAllBytes(asset) : null;
            try
            {
                if (!captured.SaveToFile(Path.GetFullPath(asset)))
                    throw new IOException("Unable to save the Player shader states.");
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
                var result = AssetDatabase.LoadAssetAtPath<GraphicsStateCollection>(asset);
                if (!result || result.qualityLevelName != captured.qualityLevelName ||
                    result.runtimePlatform != captured.runtimePlatform ||
                    result.graphicsDeviceType != captured.graphicsDeviceType ||
                    result.variantCount != captured.variantCount ||
                    result.totalGraphicsStateCount != captured.totalGraphicsStateCount)
                    throw new InvalidOperationException("Incomplete Player shader state import.");
            }
            catch
            {
                if (previous != null)
                {
                    File.WriteAllBytes(asset, previous);
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
                }
                else if (File.Exists(asset)) AssetDatabase.DeleteAsset(asset);
                throw;
            }
        }

        private static void Read(GraphicsStateCollection target, string path)
        {
            target.ClearVariants();
            if (!target.LoadFromFile(Path.GetFullPath(path)) || target.totalGraphicsStateCount == 0)
                throw new IOException($"Invalid shader recording: {path}");
        }

        private static void Merge(GraphicsStateCollection target, GraphicsStateCollection other)
        {
            if (target.qualityLevelName != other.qualityLevelName ||
                target.runtimePlatform != other.runtimePlatform ||
                target.graphicsDeviceType != other.graphicsDeviceType || !target.Append(other))
                throw new InvalidOperationException("Incompatible shader state recordings.");
        }
    }
}
