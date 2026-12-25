using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // One binding pass before the reveal. Only renderers in the dream retain
    // these textures. The village shader, its variants and its assets stay shared.
    internal sealed class NightmareWear
    {
        private readonly MaterialPropertyBlock block = new();
        private readonly Dictionary<string, (Texture2D pigment, Texture2D response)> sheets = new();
        private readonly List<MeshRenderer> building = new();

        private static Texture2D Load(string name)
        {
            var map = Resources.Load<Texture2D>("Home/Nightmare/" + name);
            return map ? map : throw new InvalidOperationException("Missing nightmare finish " + name);
        }

        private void Bind(Renderer part, string name, float pitch, Color tint, float metallic = 0f,
            float offsetU = 0f, float offsetV = 0f)
        {
            if (!sheets.TryGetValue(name, out var pair))
            {
                pair = (Load(name + "Albedo"), Load(name + "Response"));
                sheets.Add(name, pair);
            }
            part.sharedMaterial = VillageSurfaceAppearance.SharedMaterial;
            block.Clear();
            block.SetTexture("_BaseMap", pair.pigment);
            block.SetTexture("_SceneMaterialResponse", pair.response);
            block.SetVector("_BaseMap_ST", new Vector4(1f / pitch, 1f / pitch, offsetU, offsetV));
            block.SetColor("_BaseColor", tint);
            block.SetColor("_Color", tint);
            block.SetFloat("_Metallic", metallic);
            block.SetFloat("_SceneResponseStrength", 1f);
            block.SetFloat("_SceneNormalStrength", .92f);
            part.SetPropertyBlock(block);
        }

        // Each labyrinth chunk uses metric UV0. Neighbouring pieces in a
        // stage share a phase, including the room shells and puzzle mounts.
        internal bool DressLabyrinth(Renderer part, string role, int stage)
        {
            float phase = (stage - 1) * .31f;
            switch (role)
            {
                case "Plaster":
                    Bind(part,"Render",3.2f,new Color(.87f,.92f,.85f),0f,phase);
                    break;
                case "Concrete":
                case "ConcreteDark":
                    Bind(part,"Rock",2.4f,role == "Concrete" ? Color.white : new Color(.61f,.65f,.59f),0f,phase);
                    break;
                case "Wood":
                case "Timber":
                case "DoorPaint":
                    Bind(part,role == "DoorPaint" ? "Upright" : "Wood",1.8f,Color.white,0f,phase);
                    break;
                case "Steel":
                case "Rust":
                case "Decor":
                case "WornSteel":
                    Color tint = role == "Rust" ? new Color(.97f,.62f,.46f) :
                        role == "WornSteel" ? new Color(1.17f,1.16f,1.08f) : Color.white;
                    Bind(part,"Iron",role == "WornSteel" ? .85f : 1.6f,tint,.18f,phase);
                    break;
                case "Wear":
                    Bind(part,"Render",2f,new Color(.47f,.50f,.44f),0f,phase);
                    break;
                default:
                    // Puzzle image, thread, lights and props with warehouse UVs
                    // retain their dedicated paths.
                    return false;
            }
            return true;
        }

        // The cloned village meshes already have metric UVs. Keep windows, lamps
        // and other special renderers as authored. Vary patches between houses.
        internal void DressBuilding(GameObject root, int plot)
        {
            root.GetComponentsInChildren(true, building);
            foreach (var part in building)
            {
                if (part.sharedMaterial != VillageSurfaceAppearance.SharedMaterial) continue;
                part.GetPropertyBlock(block);
                var original = block.GetTexture("_BaseMap");
                if (!original) continue;
                float u = Mathf.Repeat(.38197f * plot, 1f);
                float v = Mathf.Repeat(.23607f * plot, 1f);
                switch (original.name)
                {
                    case "AbandonedWoodAlbedo":
                    case "TimberAlbedo":
                        bool upright = part.name is "TimberWalls" or "ClosedDoorLeaves" or "EntrancePosts" or "ShuttersAndBoards";
                        Bind(part, upright ? "Upright" : "Wood", 1.8f, new Color(.86f,.88f,.87f), 0f,u,v);
                        break;
                    case "AbandonedRoofAlbedo":
                        Bind(part,"Wood",1.8f,new Color(.63f,.72f,.77f),0f,u,v);
                        break;
                    case "StoneAlbedo":
                        Bind(part,"Rock",2.4f,new Color(.84f,.88f,.87f),0f,u,v);
                        break;
                    case "AbandonedPlasterAlbedo":
                    case "PlasterAlbedo":
                        Bind(part,"Render",3.2f,Color.white,0f,u,v);
                        break;
                    case "RustedIronAlbedo":
                    case "PaintedMetalAlbedo":
                        Bind(part,"Iron",1.6f,Color.white,.22f,u,v);
                        break;
                    case "SnowAlbedo":
                        Bind(part,"Crust",5f,Color.white,0f,u,v);
                        break;
                }
            }
            building.Clear();
        }

        internal void Surface(Renderer part, string finish)
        {
            switch (finish)
            {
                // Metric U is local X on the long faces. Keep the polished band
                // under the animated hand when the latch and rail turn.
                case "Bare" when part.name is "Rail_Bare" or "Lever_Bare":
                    float center = part.name == "Rail_Bare" ? 1.14f : .08f;
                    Bind(part, "Grip", .30f, Color.white, .47f, .5f - center / .30f);
                    return;
                case "Bare":
                    Bind(part, "Iron", .71f, new Color(1.32f,1.22f,1.13f), .39f);
                    return;
                case "Steel":
                    Bind(part, "Iron", 1.6f, Color.white, .17f);
                    return;
                case "Oxide" when part.name != "GableClock_Oxide":
                    Bind(part, "Iron", 1.6f, new Color(1.14f,.64f,.47f), .09f);
                    return;
                case "Wood":
                    Bind(part, part.name == "Leaf_Wood" ? "Upright" : "Wood", 1.8f, Color.white);
                    return;
                case "Worn":
                    Bind(part, "Wood", 1.8f, new Color(1.18f,1.12f,1.04f), 0f,.35f,.23f);
                    return;
                case "Lime":
                case "Plaster":
                    Bind(part, "Render", 3.2f, finish == "Lime" ? Color.white : new Color(.59f,.65f,.62f));
                    return;
                case "Stone":
                    Bind(part, "Rock", 2.4f, new Color(.84f,.87f,.86f));
                    return;
                case "Snow":
                case "Track":
                    Bind(part, "Crust", 5f, finish == "Snow" ? Color.white : new Color(.53f,.58f,.56f));
                    return;
                case "Enamel":
                    // Keep oxide away from the silhouettes of the 04:59 hands.
                    if (part.name == "GableClock_Enamel")
                        Bind(part, "Enamel", .72f, Color.white, 0f, .395f, .779f);
                    else Bind(part, "Enamel", .72f, Color.white);
                    return;
                case "Wax":
                    float phase = part.name switch { "Drinker_Wax" => .37f, "Lover_Wax" => .65f, _ => 0f };
                    Bind(part, "Wax", .28f, Color.white, 0f, phase);
                    return;
                case "Coat":
                case "Seam":
                    Bind(part, "Felt", .8f, finish == "Coat" ? Color.white : new Color(1.18f,1.16f,1.14f));
                    return;
            }
            if (finish == "Glass")
            {
                part.sharedMaterial = CityNightResources.EmissiveMaterial;
                var properties = new MaterialPropertyBlock();
                Color glow = part.name.StartsWith("Freight",StringComparison.Ordinal) ? new Color(.59f,.79f,.80f) :
                    part.name.StartsWith("Flight",StringComparison.Ordinal) ? new Color(.84f,.82f,.67f) :
                    new Color(.95f,.71f,.44f);
                properties.SetColor("_BaseColor",glow);
                properties.SetColor("_Color",glow);
                part.SetPropertyBlock(properties);
                return;
            }
            if (finish == "Shadow")
            {
                VillageSurfaceAppearance.ApplyFamily(part,"Cloth",new Color(.12f,.13f,.12f),new Vector4(1,1,0,0));
                return;
            }
            if (finish == "Liquor" || finish == "Wet")
            {
                part.sharedMaterial = BarDrinkServiceResources.LiquidMaterial;
                var props = new MaterialPropertyBlock();
                Color color = finish == "Wet" ? new Color(.21f,.105f,.045f,.82f) : new Color(.91f,.65f,.35f,.78f);
                props.SetColor("_BaseColor",color);
                props.SetColor("_Color",color);
                part.SetPropertyBlock(props);
                return;
            }
            var (kind, tint) = finish switch
            {
                "ClockIron" => (MountainRoadSurfaceKind.PaintedMetal, new Color(.095f,.087f,.077f)),
                "Oxide" => (MountainRoadSurfaceKind.PaintedMetal, new Color(.43f,.105f,.073f)),
                "Needles" => (MountainRoadSurfaceKind.ConiferNeedles, new Color(.15f,.23f,.21f)),
                "Skin" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.76f,.67f,.54f)),
                "Hollow" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.225f,.148f,.133f)),
                "Ivory" => (MountainRoadSurfaceKind.PaleEnamel, new Color(.72f,.69f,.54f)),
                "Pitch" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.080f,.063f,.050f)),
                _ => throw new InvalidOperationException("Unknown dream surface " + part.name)
            };
            VillageSurfaceAppearance.ApplyCombined(part, kind, tint);
        }
    }
}
