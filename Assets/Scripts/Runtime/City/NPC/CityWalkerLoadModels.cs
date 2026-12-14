using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Each mesh keeps its source pivot, units and rotation. Only the assigned
    // pieces are instanced, once per leased body, with the shared port finishes.
    internal sealed class CityWalkerLoadModels
    {
        private const string Path = "City/WalkerLoads";
        private static readonly Dictionary<string, List<Piece>> Pieces = new(StringComparer.Ordinal);
        private static readonly int Tint = Shader.PropertyToID("_BaseColor");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int Metallic = Shader.PropertyToID("_Metallic");
        private static MaterialPropertyBlock block;
        private static GameObject asset;
        private static Response values;

        [Serializable] private sealed class Manifest { public Response response; }
        [Serializable] private sealed class Response
        {
            public float[] Timber, Rubber, SteelDark, Handgrip, SteelLight, Steel;
        }

        private readonly struct Piece
        {
            internal readonly MeshFilter Source;
            internal readonly string Finish;
            internal Piece(MeshFilter filter, string finish) { Source = filter; Finish = finish; }
        }

        internal readonly Transform Root, Canopy;
        private readonly Transform firstWheel, secondWheel;
        private readonly float wheelRadius;
        private float wheelAngle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            asset = null;
            block = null;
            values = null;
            Pieces.Clear();
        }

        private static void Load()
        {
            if (asset) return;
            asset = Resources.Load<GameObject>(Path);
            if (!asset) throw new InvalidOperationException("Missing WalkerLoads model.");
            values = JsonUtility.FromJson<Manifest>(Resources.Load<TextAsset>(Path).text).response;
            block = new MaterialPropertyBlock();
            Pieces.Clear();
            foreach (MeshFilter filter in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                string[] name = filter.name.Split('_');
                if (!Pieces.TryGetValue(name[0], out var items))
                    Pieces.Add(name[0], items = new List<Piece>());
                items.Add(new Piece(filter, name[1]));
            }
        }

        internal CityWalkerLoadModels(Transform parent, CityWalkerLoad kind, uint hash)
        {
            Load();
            Color dye = ((hash >> 9) % 5u) switch
            {
                0 => new Color(.53f,.27f,.24f),
                1 => new Color(.23f,.38f,.39f),
                2 => new Color(.65f,.52f,.31f),
                3 => new Color(.30f,.36f,.46f),
                _ => new Color(.37f,.41f,.29f)
            };
            Root = Assemble(parent, kind.ToString(), Vector3.zero, dye);
            if (kind == CityWalkerLoad.Umbrella)
                Canopy = Assemble(Root, "Canopy", Vector3.up * .77f, dye);
            if (kind is CityWalkerLoad.Cart or CityWalkerLoad.Cycle)
            {
                bool cart = kind == CityWalkerLoad.Cart;
                string wheel = cart ? "CartWheel" : "CycleWheel";
                wheelRadius = cart ? .141f : .288f;
                Vector3 offset = cart ? Vector3.right * .224f : Vector3.forward * .45f;
                firstWheel = Assemble(Root, wheel, Vector3.up * wheelRadius - offset, dye);
                secondWheel = Assemble(Root, wheel, Vector3.up * wheelRadius + offset, dye);
            }
        }

        internal void Roll(float signedDistance)
        {
            wheelAngle = Mathf.Repeat(wheelAngle + Mathf.Rad2Deg * signedDistance / wheelRadius, 360f);
            firstWheel.localRotation = secondWheel.localRotation = Quaternion.AngleAxis(wheelAngle, Vector3.right);
        }

        private static Transform Assemble(Transform parent, string item, Vector3 offset, Color dye)
        {
            Transform group = new GameObject(item).transform;
            group.SetParent(parent, false);
            group.localPosition = offset;
            foreach (Piece piece in Pieces[item])
            {
                var source = piece.Source;
                var go = new GameObject(source.name) { layer = parent.gameObject.layer };
                go.transform.SetParent(group, false);
                go.transform.localScale = source.transform.lossyScale;
                go.transform.localRotation = source.transform.rotation;
                go.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                var r = go.AddComponent<MeshRenderer>();
                string finish = piece.Finish;
                r.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(finish switch
                {
                    "Handgrip" => "Rubber", "Glass" => "SteelLight", "Paper" => "Tare",
                    "Trim" => "Fabric", _ => finish
                });
                block.Clear();
                float[] profile = finish switch
                {
                    "Handgrip" => values.Handgrip, "Rubber" => values.Rubber,
                    "Timber" => values.Timber, "Steel" => values.Steel,
                    "SteelDark" => values.SteelDark, "SteelLight" => values.SteelLight,
                    _ => null
                };
                if (profile != null)
                {
                    block.SetFloat(Smoothness, profile[0]);
                    block.SetFloat(Metallic, profile[1]);
                }
                if (finish is "Fabric" or "Trim" or "Paper" or "Glass")
                {
                    Color color = finish switch
                    {
                        "Trim" => new Color(.71f, .64f, .49f), "Glass" => new Color(.20f,.31f,.23f),
                        "Paper" => new Color(.78f,.62f,.46f), _ => dye
                    };
                    block.SetColor(Tint, color);
                    block.SetFloat(Smoothness, finish == "Glass" ? .68f : item == "Canopy" ? .34f : .14f);
                    block.SetFloat(Metallic, 0f);
                }
                r.SetPropertyBlock(block);
            }
            return group;
        }
    }
}
