using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Editor
{
    /// <summary>Observe the variants left by URP. Only the linear fog branch of
    /// dedicated exterior ForwardLit shaders is eligible for removal.</summary>
    [BuildCallbackVersion(1)]
    public sealed class CityShaderVariantBudget : IPreprocessShaders
    {
        public int callbackOrder => int.MaxValue;

        // Review thresholds per compiler and stage, never a quota used to strip variants.
        internal static int ForwardBudget(string shader) => shader switch
        {
            "Bar Promenade/City Surface" => 256,
            "Bar Promenade/City Surface Foliage" => 128,
            "Bar Promenade/City Facade Array" => 128,
            "Bar Promenade/City NPC Crowd" => 128,
            "Bar Promenade/Layered Ground" => 512,
            "Bar Promenade/Lit" => 8064,
            _ => 0
        };

        // RuntimeSceneSetup uses Exp2 or fog off. Linear belongs exclusively to
        // StairwellInteriorAtmosphere, whose shared Lit and effect shaders are untouched.
        internal static bool CanStripLinear(string shader, string pass, BuildTarget target,
            ShaderCompilerPlatform compiler) =>
            pass == "ForwardLit" &&
            shader is ("Bar Promenade/City Surface" or "Bar Promenade/City Surface Foliage" or
                "Bar Promenade/City Facade Array" or "Bar Promenade/City NPC Crowd" or "Bar Promenade/Layered Ground") &&
            (target == BuildTarget.StandaloneOSX && compiler == ShaderCompilerPlatform.Metal ||
             target == BuildTarget.StandaloneWindows64 &&
             compiler is ShaderCompilerPlatform.D3D11 or ShaderCompilerPlatform.D3D12);

        private sealed class Counts
        {
            public int Input, Removed;
            public readonly HashSet<(string, GraphicsTier, PlatformKeywordSet, ShaderRequirements)> Retained = new();
            public uint Signature;

            public static (string, GraphicsTier, PlatformKeywordSet, ShaderRequirements) Key(
                string keywords, ShaderCompilerData variant) =>
                (keywords, variant.graphicsTier, variant.platformKeywordSet, variant.shaderRequirements);
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (data.Count == 0 || !BuildPipeline.isBuildingPlayer) return;
            string name = shader.name;
            int budget = ForwardBudget(name);
            if (budget == 0) return;
            if (snippet.passName != "ForwardLit") budget = 128;
            LocalKeyword linear = shader.keywordSpace.FindKeyword("FOG_LINEAR");
            var keys = shader.keywordSpace.keywords;
            Array.Sort(keys, (a, b) => string.CompareOrdinal(a.name, b.name));
            var groups = new Dictionary<(BuildTarget Target, ShaderCompilerPlatform Api), Counts>();
            var tuple = new StringBuilder();

            // Keep an exact non-linear counterpart for every removed combination.
            // Unknown passes, compilers, dynamic fog and orphan variants pass through.
            var candidates = new List<(int Index, Counts Group, string Tuple)>();
            for (int i = 0; i < data.Count; i++)
            {
                var variant = data[i];
                var id = (variant.buildTarget, variant.shaderCompilerPlatform);
                if (!groups.TryGetValue(id, out Counts group)) groups.Add(id, group = new Counts());
                group.Input++;
                var set = variant.shaderKeywordSet;
                bool candidate = linear.isValid && !linear.isDynamic && set.IsEnabled(linear) &&
                    CanStripLinear(name, snippet.passName, id.buildTarget, id.shaderCompilerPlatform);
                tuple.Clear();
                foreach (var key in keys)
                    if (set.IsEnabled(key) && !(candidate && key.Equals(linear)))
                        tuple.Append(key.name).Append(' ');
                string keywords = tuple.ToString();
                if (candidate)
                    candidates.Add((i, group, keywords));
                else
                {
                    group.Retained.Add(Counts.Key(keywords, variant));
                    group.Signature = unchecked(group.Signature + Signature(keywords));
                }
            }

            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                var (index, group, keywords) = candidates[i];
                if (group.Retained.Contains(Counts.Key(keywords, data[index])))
                {
                    data.RemoveAt(index);
                    group.Removed++;
                }
                else
                    group.Signature = unchecked(group.Signature + Signature("FOG_LINEAR " + keywords));
            }

            foreach (var entry in groups)
            {
                Counts counts = entry.Value;
                int kept = counts.Input - counts.Removed;
                Debug.Log($"CITY_SHADER shader=\"{name}\" pass={snippet.passName} stage={snippet.shaderType} " +
                    $"target={entry.Key.Target} api={entry.Key.Api} input={counts.Input} stripped={counts.Removed} " +
                    $"kept={kept} budget={budget} over={kept > budget} signature={counts.Signature:x8}");
            }
        }

        // A stable, order-independent build comparison also catches equal-count changes.
        // The signature never participates in a removal decision.
        private static uint Signature(string keywords)
        {
            uint value = 2166136261;
            foreach (char c in keywords) value = unchecked((value ^ c) * 16777619);
            return value;
        }
    }
}
