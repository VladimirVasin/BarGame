using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // The Blender pack groups each finish separately under the same metric pivot.
    // Instantiate only the requested meshes and preserve the FBX import scale.
    internal static class CityStreetProps
    {
        private static readonly Dictionary<string, List<MeshRenderer>> Parts = new();
        private static GameObject pack;
        private static MaterialPropertyBlock block;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { Parts.Clear(); pack = null; block = null; }

        internal static Transform Create(Transform parent, string name, bool emptySack = false)
        {
            if (!pack)
            {
                pack = Resources.Load<GameObject>("City/StreetErrands/StreetErrands");
                block = new MaterialPropertyBlock();
                Parts.Clear();
                foreach (var part in pack.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string key = part.name.Split("__")[0];
                    if (!Parts.TryGetValue(key, out var list)) Parts.Add(key, list = new());
                    list.Add(part);
                }
            }
            Transform root = new GameObject(name).transform;
            root.SetParent(parent, false);
            foreach (MeshRenderer part in Parts[name])
            {
                if (emptySack && part.name == "Sack__Paint") continue;
                var renderer = UnityEngine.Object.Instantiate(part, root, false);
                renderer.transform.localRotation = part.transform.rotation;
                renderer.transform.localScale = part.transform.lossyScale;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                string finish = part.name.Substring(name.Length + 2);
                Color32 colour = finish switch
                {
                    "Wood" => new(117, 83, 58, 255), "Canvas" => new(158, 148, 124, 255),
                    "Cloth" => new(81, 101, 89, 255), "Piping" => new(112, 125, 100, 255),
                    "Steel" => new(153, 153, 145, 255), "Brass" => new(187, 153, 91, 255),
                    "Paint" => new(65, 104, 107, 255), "Rubber" => new(42, 41, 39, 255),
                    "Brick" => new(135, 65, 55, 255), "Paper" => new(167, 134, 94, 255),
                    "Mud" => new(59, 53, 45, 255), "Dry" => new(128, 100, 72, 255),
                    "Leather" => new(101, 60, 46, 255),
                    _ => throw new InvalidOperationException("Missing street prop finish " + finish)
                };
                bool steel = finish is "Steel" or "Brass" or "Paint";
                renderer.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(finish switch
                {
                    "Steel" or "Brass" or "Paint" => "Steel", "Wood" or "Dry" => "Timber",
                    "Rubber" => "Rubber", "Mud" => "Concrete", "Paper" => "Tare", _ => "Fabric"
                });
                block.Clear();
                // SetColor converts the sRGB swatch for the linear City camera.
                block.SetColor("_BaseColor", colour);
                block.SetFloat("_Metallic", finish is "Steel" or "Brass" ? .58f : 0f);
                block.SetFloat("_Smoothness", steel ? .33f : finish == "Mud" ? .28f : .12f);
                renderer.SetPropertyBlock(block);
                if (finish is "Dry" or "Mud") renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return root;
        }
    }
}
