using System;
using UnityEngine;
using UnityEngine.Rendering;
using Finish = BarPromenade.HomeSurfaceKind;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // A passive copy of the last-day finishes. No apartment clock, inventory or
    // occlusion controller runs while the viewer is watching the cassette.
    internal sealed class NewYearApartment
    {
        private readonly GameObject model;

        internal NewYearApartment(Transform parent)
        {
            model = Object.Instantiate(Resources.Load<GameObject>("NewYearSet/Apartment"), parent, false);
            model.name = "Apartment";
            var block = new MaterialPropertyBlock();
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = part.name;
                string key = name.Substring(0, name.IndexOf("__", StringComparison.Ordinal));
                if (key == "Night")
                {
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    part.sharedMaterial = CityNightResources.EmissiveMaterial;
                    block.Clear();
                    block.SetColor("_BaseColor", new Color(.035f, .074f, .089f));
                    part.SetPropertyBlock(block);
                    continue;
                }

                var (surface, color, chart) = Surface(key);
                HomeSurfaceAppearance.Apply(part, surface, SurfaceProjection.BoxXY, color);
                part.GetPropertyBlock(block);
                float scale = 1f / HomeSurfaceAppearance.GetRecipe(surface).MetersPerTile;
                block.SetVector("_BaseMap_ST", new Vector4(scale, scale, 0f, 0f));
                if (key is "Green" or "Amber") block.SetFloat("_Smoothness", .61f);

                // Each wall in this set is a single, complete mesh. Fit the whole
                // damage chart to it without changing the gameplay room projections.
                var damage = SurfaceDamageLibrary.Resolve("home", chart, null, surface.ToString());
                if (damage.space == "room")
                    damage = new SurfaceDamageLibrary.Entry
                    {
                        domain = damage.domain, family = damage.family, page = damage.page,
                        rect = damage.rect, projection = damage.projection, space = "local"
                    };
                float wear = key is "Green" or "Amber" or "Brass" ? .23f : 1f;
                SurfaceDamageLibrary.Apply(part, block, damage, model.transform, wear, part.sharedMaterial);
                part.SetPropertyBlock(block);
            }
        }

        private static (Finish, Color, string) Surface(string key) => key switch
        {
            "Floor" => (Finish.RoomPlanks, new Color(.37f, .282f, .196f), "Home Floor"),
            "Ceiling" => (Finish.CeilingPlaster, new Color(.48f, .432f, .34f), "Home Ceiling"),
            "Damp" => (Finish.RoomWallpaper, new Color(.439f, .418f, .333f), "Home Back Wall"),
            "ScreenWall" => (Finish.RoomWallpaper, new Color(.49f, .457f, .369f), null),
            "Side" => (Finish.RoomWallpaper, new Color(.446f, .432f, .324f), "Home Left Wall"),
            "WindowWall" => (Finish.Wallpaper, new Color(.46f, .45f, .337f), "Home Right Wall"),
            _ => HomeViewingCorner.Finish(key)
        };

        internal void Dispose()
        {
            if (model) Object.Destroy(model);
        }
    }
}
