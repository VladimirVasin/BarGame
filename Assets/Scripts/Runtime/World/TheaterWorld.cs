using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal static class TheaterWorld
    {
        internal const string InteriorResource = "City/Theater/TheaterInterior";

        internal static void Build(Transform parent, TheaterPlan site, List<Collider> shelters)
        {
            var host = new GameObject("Riverside Theater").transform;
            host.SetParent(parent, false);
            host.localPosition = site.Threshold;
            Place(host, false);
            Lettering(host, "Т Е А Т Р", new Vector3(0,7.97f,.425f), 6.6f, 5.34f, .86f);
            Bills(host, 2.72f, 1.68f, .099f);
            if (shelters == null) return;

            CityHallWorld.Box(host,"Theater paving",new Vector3(0,-.12f,.75f),new Vector3(site.Apron.width,.24f,site.Apron.height));
            CityHallWorld.Box(host,"Theater walls",new Vector3(0,3.4f,-7.5f),new Vector3(15,9.2f,15));
            CityHallWorld.Box(host,"Balcony",new Vector3(0,3.18f,.64f),new Vector3(5.48f,.25f,1.39f));
            shelters.Add(CityHallWorld.Box(host,"Balcony shelter",new Vector3(0,1.52f,.65f),
                new Vector3(5.46f,3.04f,1.3f),true));
            foreach (float sign in new[] { -1f, 1f })
            {
                var lamp = new GameObject(CityNightAtmosphere.IndustrialTaskLightPrefix + "TheaterEntrance").transform;
                lamp.SetParent(host, false);
                lamp.SetLocalPositionAndRotation(new Vector3(sign*1.36f,1.89f,.51f),
                    Quaternion.LookRotation(new Vector3(-sign*.81f,-1.4f,.27f)));
            }
            TheaterDoor.Build(host, site.DoorAction, true);
        }

        internal static void Place(Transform host, bool interior)
        {
            var model = UnityEngine.Object.Instantiate(Resources.Load<GameObject>(
                interior ? InteriorResource : "City/Theater/TheaterExterior"), host, false);
            var block = new MaterialPropertyBlock();
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                int split = part.name.IndexOf("__", StringComparison.Ordinal);
                string finish = part.name.Substring(0,split);
                block.Clear();
                if (finish.StartsWith("Lamp", StringComparison.Ordinal))
                {
                    part.sharedMaterial = CityNightResources.EmissiveMaterial;
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    var glow = new Color(1.35f,1.06f,.71f);
                    if (!interior) { CityNightGlowRegistry.Register(part, glow); continue; }
                    block.SetColor("_BaseColor", glow);
                }
                else
                {
                    // Blender numbers duplicate finish groups on the two hinged leaves.
                    string surface = part.name.Substring(split+2);
                    int suffix = surface.IndexOf('.');
                    part.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(
                        suffix < 0 ? surface : surface.Substring(0,suffix));
                    Color tint = finish switch
                    {
                        "Stucco" => new Color(.84f,.77f,.64f),
                        "Ivory" => new Color(.98f,.91f,.76f),
                        "Olive" => new Color(.59f,.62f,.46f),
                        "Walnut" => new Color(.54f,.36f,.26f),
                        "Boards" => new Color(.89f,.70f,.50f),
                        "Gilt" => new Color(.95f,.72f,.37f),
                        "Bakelite" => new Color(.92f,.19f,.09f),
                        "Velvet" => new Color(.80f,.19f,.20f),
                        "Sage" => new Color(.37f,.50f,.41f),
                        "Linen" => new Color(.74f,.69f,.52f),
                        "Runner" => new Color(.54f,.18f,.16f),
                        "Hem" => new Color(.96f,.75f,.44f),
                        "Cloth" => new Color(.21f,.22f,.24f),
                        "Tile" => new Color(.92f,.86f,.73f),
                        "Brick" => new Color(.70f,.38f,.27f),
                        "Pane" => new Color(.25f,.34f,.35f),
                        "Paper" => new Color(.97f,.85f,.61f),
                        "Print" => new Color(.80f,.32f,.25f),
                        _ => Color.clear
                    };
                    if (tint.a == 0) continue;
                    block.SetColor("_BaseColor",tint.linear);
                    block.SetFloat("_Smoothness", finish switch
                    {
                        "Pane" => .52f, "Walnut" or "Gilt" => .33f, "Boards" or "Tile" => .22f,
                        "Velvet" or "Runner" or "Sage" or "Linen" => .035f, _ => .10f
                    });
                }
                part.SetPropertyBlock(block);
            }
        }

        internal static void Bills(Transform host, float offset, float y, float z)
        {
            Lettering(host,"ГОСТЬ",new Vector3(-offset,y+.59f,z),1.55f,.91f,.24f,true);
            Lettering(host,"ДОМ",new Vector3(offset,y+.59f,z),1.55f,.91f,.24f,true);
        }

        internal static void Lettering(Transform parent, string text, Vector3 at, float size, float w, float h, bool dark=false, float yaw=180f)
        {
            var host = new GameObject(text);
            host.transform.SetParent(parent,false);
            host.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0,yaw,0));
            var label = host.AddComponent<TextMeshPro>();
            label.font = CemeteryPlaqueFont.Get();
            label.text = text;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = size;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(w,h);
            label.color = dark ? new Color(.19f,.17f,.14f) : new Color(.95f,.85f,.62f);
        }
    }
}
