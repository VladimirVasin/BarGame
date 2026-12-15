using System;
using System.Collections.Generic;
using UnityEngine;
using static BarPromenade.CityIndustrialPlan;

namespace BarPromenade
{
    // Mesh origins, including the hinges, stay in Blender metres. Only the
    // requested assembly is placed. Shared shaders keep the city's wet response.
    internal static class CityIndustrialModels
    {
        [Serializable] private sealed class Finish
        {
            public string name;
            public float smoothness, metallic;
        }

        [Serializable] private sealed class Manifest
        {
            public Finish[] contact_response;
        }

        private readonly struct Part
        {
            public readonly MeshFilter Source;
            public readonly string Role;
            public readonly Finish Response;

            public Part(MeshFilter source, string role, Finish response)
            {
                Source = source;
                Role = role;
                Response = response;
            }
        }

        private static readonly Dictionary<string, List<Part>> Groups = new(StringComparer.Ordinal);
        private static readonly int Tint = Shader.PropertyToID("_BaseColor");
        private static readonly int Gloss = Shader.PropertyToID("_Smoothness");
        private static readonly int Metal = Shader.PropertyToID("_Metallic");
        private static MaterialPropertyBlock paint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear()
        {
            Groups.Clear();
            paint = null;
        }

        internal static Transform Node(Transform parent, string name, Vector3 position = default)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        private static void Load()
        {
            const string path = "City/IndustrialBank";
            var kit = Resources.Load<GameObject>(path);
            var manifest = JsonUtility.FromJson<Manifest>(Resources.Load<TextAsset>(path).text);
            paint = new MaterialPropertyBlock();
            foreach (var filter in kit.GetComponentsInChildren<MeshFilter>(true))
            {
                string[] key = filter.name.Split('_');
                if (!Groups.TryGetValue(key[0], out var list)) Groups.Add(key[0], list = new List<Part>());
                list.Add(new Part(filter, key[1], Array.Find(manifest.contact_response, f => f.name == key[1])));
            }
        }

        internal static Transform Place(Transform parent, string name, Quarter area, Vector3 point = default,
            CityIndustrialPurpose lamp = CityIndustrialPurpose.None)
        {
            if (Groups.Count == 0) Load();
            var root = Node(parent, name, point);
            foreach (Part part in Groups[name])
            {
                var source = part.Source;
                var model = Node(root, source.name);
                model.localRotation = source.transform.rotation;
                model.localScale = source.transform.lossyScale;
                model.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                var renderer = model.gameObject.AddComponent<MeshRenderer>();
                if (part.Role == "Lens")
                {
                    renderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    Color glow = CityNightAtmosphere.GetIndustrialTaskLightColor(lamp) * 2.4f;
                    glow.a = 1f;
                    CityNightGlowRegistry.Register(renderer, glow);
                    continue;
                }
                string role = part.Role switch
                {
                    "Fresh" => "Timber", "Grip" => "SteelLight", "Zinc" => "SteelService",
                    "Rust" => "SteelRust", "Steel" => area switch
                    {
                        Quarter.OldWorks => "SteelRust",
                        Quarter.Docks => "SteelService",
                        Quarter.Dispatch => "SteelDark",
                        _ => "Steel"
                    },
                    _ => part.Role
                };
                var material = CityPortAssetProvider.GetSurfaceMaterial(role);
                renderer.sharedMaterial = material;
                paint.Clear();
                if (part.Response != null)
                {
                    paint.SetFloat(Gloss, part.Response.smoothness);
                    paint.SetFloat(Metal, part.Response.metallic);
                }
                if (part.Role == "Fresh")
                    paint.SetColor(Tint, new Color(.92f,.81f,.61f).linear);
                if (part.Role == "Roof" || part.Role == "Fabric")
                {
                    var dye = area switch
                    {
                        Quarter.Docks => new Color(.66f,.76f,.77f),
                        Quarter.OldWorks => new Color(.64f,.48f,.40f),
                        Quarter.Services => new Color(.51f,.58f,.45f),
                        Quarter.Dispatch => new Color(.47f,.52f,.55f),
                        _ => new Color(.44f,.59f,.56f)
                    };
                    paint.SetColor(Tint, dye.linear);
                }
                renderer.SetPropertyBlock(paint);
                CitySurfaceLibrary.ApplyRenderer(renderer);
            }
            return root;
        }
    }
}
