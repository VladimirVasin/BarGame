using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // Each FBX mesh is one finish of one fitting. Only instantiate the requested groups.
    internal sealed class CityArchShelterKit
    {
        private readonly Dictionary<string, List<(Transform part, Mesh mesh)>> groups = new();
        private readonly List<(SkinnedMeshRenderer cloth, float phase)> panels = new();
        private static readonly int Wind = Shader.PropertyToID("_CityWind");
        private readonly SphericalHarmonicsL2[] diffuse = new SphericalHarmonicsL2[1];
        private readonly MaterialPropertyBlock properties = new();
        private readonly Quaternion correction;

        public CityArchShelterKit()
        {
            var asset = Resources.Load<GameObject>("City/ArchTea");
            if (!asset) throw new InvalidOperationException("Missing City/ArchTea.");
            foreach (var filter in asset.GetComponentsInChildren<MeshFilter>(true))
                Register(filter.transform, filter.sharedMesh);
            foreach (var skin in asset.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Register(skin.transform, skin.sharedMesh);
            // The brass urn is on the +Z end of the bench in the authored metre frame.
            var brass = groups["Stand"].Find(item => item.part.name == "Stand_Mba7833");
            correction = brass.part.TransformPoint(brass.mesh.bounds.center).z < 0
                ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;

            void Register(Transform part, Mesh mesh)
            {
                string key = part.name.Split('_')[0];
                if (!groups.TryGetValue(key, out var group)) groups[key] = group = new();
                group.Add((part, mesh));
            }
        }

        // Local diffuse approximation inside the vault. The open western side sees the
        // cold street, while canvas and brick return a fraction of the steady fire.
        // One set of coefficients per dressing change, no extra lights or camera passes.
        internal void LightTerrace(Transform parent, int day)
        {
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(new Color(.115f, .091f, .072f));
            probe.AddDirectionalLight(new Vector3(-1, .55f, .25f).normalized,
                new Color(.47f, .72f, .85f), .46f);
            probe.AddDirectionalLight(new Vector3(1, .35f, -.05f).normalized,
                new Color(1f, .52f, .27f), day >= 6 ? .42f : .30f);
            if (day >= 2) probe.AddDirectionalLight(Vector3.back, new Color(.8f, .52f, .32f), .2f);
            if (day >= 4) probe.AddDirectionalLight(Vector3.forward, new Color(.95f, .61f, .31f), .2f);
            diffuse[0] = probe;
            foreach (var surface in parent.GetComponentsInChildren<Renderer>(true))
            {
                if (surface is ParticleSystemRenderer || surface.sharedMaterial == CityNightResources.EmissiveMaterial)
                    continue;
                surface.lightProbeUsage = LightProbeUsage.CustomProvided;
                surface.GetPropertyBlock(properties);
                properties.CopySHCoefficientArraysFrom(diffuse);
                surface.SetPropertyBlock(properties);
            }
        }

        internal void Flex(float seconds)
        {
            if (panels.Count == 0) return;
            var gust = Shader.GetGlobalVector(Wind);
            foreach (var (cloth, phase) in panels)
            {
                if (!cloth.gameObject.activeInHierarchy) continue;
                float wave = Mathf.Sin(3.6f * seconds + phase) + .3f * Mathf.Sin(8.7f * seconds + phase);
                float bend = (.09f + .42f * gust.z) * wave + .43f * gust.y * gust.z;
                cloth.SetBlendShapeWeight(0, 100 * Mathf.Clamp(bend, -1, 1));
            }
        }

        public Transform Place(Transform parent, string key, Vector3 position = default)
        {
            Transform root = new GameObject(key).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            foreach (var (source, mesh) in groups[key])
            {
                var model = new GameObject(source.name).transform;
                model.SetParent(root, false);
                model.localRotation = correction * source.rotation;
                model.localScale = source.lossyScale;
                Renderer renderer;
                if (mesh.blendShapeCount == 0)
                {
                    model.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    renderer = model.gameObject.AddComponent<MeshRenderer>();
                }
                else
                {
                    var skin = model.gameObject.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = mesh;
                    var bounds = mesh.bounds;
                    bounds.Expand(.26f / model.lossyScale.x);
                    skin.localBounds = bounds;
                    panels.Add((skin, key == "NorthCloth" ? .57f : 2.81f));
                    renderer = skin;
                }
                string finish = source.name.Substring(key.Length + 1);
                bool metal = finish[0] == 'M';
                renderer.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(
                    metal ? "SteelLight" : finish[0] == 'T' ? "Timber" : "Fabric");
                if (!ColorUtility.TryParseHtmlString("#" + finish.Substring(1), out var tint))
                    throw new InvalidOperationException("Missing arch finish on " + source.name);
                properties.Clear();
                properties.SetColor("_BaseColor", tint.linear);
                properties.SetFloat("_Metallic", metal ? .32f : 0f);
                properties.SetFloat("_Smoothness", metal ? .29f : .10f);
                renderer.SetPropertyBlock(properties);
            }
            return root;
        }

        // The quilt is skinned to the same human rig. Don't instantiate the old sleeper or a second skeleton.
        // The same loop can lie on any level support. Its authored rig origin
        // sits 22.5 mm above the contact plane. No shelter props are needed.
        internal static void ApplySleepingLoop(VillageResidentPresentation actor,
            CityArchShelterResidentAssetRegistry source)
        {
            actor.SetStationaryIdle(source.IdleClip);
            actor.transform.localPosition += Vector3.up * .0225f;
            actor.GetComponent<DefaultNpcAppearance>().SetEyesClosed(true);
            var model = actor.ModelRoot;
            var properties = new MaterialPropertyBlock();
            var bones = new Dictionary<string, Transform>();
            foreach (Transform bone in model.GetComponentsInChildren<Transform>(true)) bones[bone.name] = bone;
            foreach (var binding in source.RendererBindings)
            {
                if (binding.Renderer is not SkinnedMeshRenderer original) continue;
                string name = original.name;
                // The old flap, patches and shoulder padding cut through the worker's
                // arms in the curled pose. Keep the rounded chest and waist underneath.
                if (name is "CLO_BlanketFoldChest" or "CLO_BlanketShoulderVolume" ||
                    (!name.StartsWith("CLO_Blanket", StringComparison.Ordinal) && name != "CLO_CoatSeat"))
                    continue;
                var copy = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
                copy.transform.SetParent(model, false);
                copy.transform.SetLocalPositionAndRotation(original.transform.localPosition, original.transform.localRotation);
                copy.transform.localScale = original.transform.localScale;
                copy.sharedMesh = original.sharedMesh;
                copy.sharedMaterials = original.sharedMaterials;
                Transform[] rig = original.bones;
                for (int i = 0; i < rig.Length; i++) rig[i] = bones[rig[i].name];
                copy.bones = rig;
                copy.rootBone = original.rootBone ? bones[original.rootBone.name] : model;
                copy.localBounds = original.localBounds;
                copy.updateWhenOffscreen = true;
                properties.Clear();
                properties.SetColor("_BaseColor", binding.Color);
                properties.SetColor("_Color", binding.Color);
                if (binding.UsesDetailAtlas)
                {
                    properties.SetTexture("_BaseMap", source.DetailAtlas);
                    properties.SetTexture("_MainTex", source.DetailAtlas);
                }
                copy.SetPropertyBlock(properties);
            }
        }
    }
}
