using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Keep mechanical switch state and owner-driven flicker. Power is applied after
    // their demand, so a lamp left off does not come on with the rest of the street.
    [DefaultExecutionOrder(9000)]
    internal sealed class CityIndoorPower : MonoBehaviour
    {
        private sealed class Lamp
        {
            internal Light Source;
            internal float Demand, Applied;
        }

        private sealed class Lens
        {
            internal Renderer Surface;
            internal Color Tint, Emission;
            internal bool Base, Glow;
            internal Color Last;
        }

        private readonly List<Lamp> lamps = new();
        private readonly List<Lens> lenses = new();
        private readonly List<CityLightHalo> halos = new();
        private static readonly int Base = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Glow = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private CityPowerGrid grid;
        private bool bound;
        private float previous = 1;

        private void Bind()
        {
            grid = GetComponent<CityPowerGrid>();
            block = new MaterialPropertyBlock();
            var home = GetComponent<HomeInteriorRoot>();
            Transform outside = home ? home.ExteriorView : null;
            bool Skip(Transform t) => outside && t.IsChildOf(outside);
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.GetComponent<Canvas>() || root.GetComponent<Camera>()) continue;
                foreach (var source in root.GetComponentsInChildren<Light>(true))
                {
                    if (source.type == LightType.Directional || Skip(source.transform) ||
                        source.GetComponentInParent<CityServiceLantern>() ||
                        (home && source.GetComponentInParent<HomeInteriorAtmosphere>()) ||
                        source.GetComponentInParent<CityDutyLamp>() ||
                        source.GetComponentInParent<PlayerChestFlashlightController>() ||
                        source.GetComponentInParent<Player3DCharacterPresentation>()) continue;
                    lamps.Add(new Lamp { Source = source, Demand = source.intensity, Applied = source.intensity });
                }
                foreach (var halo in root.GetComponentsInChildren<CityLightHalo>(true))
                    if (!Skip(halo.transform) && !halo.GetComponentInParent<CityServiceLantern>()) halos.Add(halo);
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (Skip(renderer.transform)) continue;
                    var mat = renderer.sharedMaterial;
                    if (!mat) continue;
                    bool glow = mat.IsKeywordEnabled("_EMISSION") && mat.HasProperty(Glow);
                    bool tint = mat == CityNightResources.EmissiveMaterial ||
                        renderer.name.StartsWith("Practical Bulb ", System.StringComparison.Ordinal);
                    if (!glow && !tint || renderer.GetComponentInParent<CityServiceLantern>()) continue;
                    if (renderer.GetComponentInParent<Player3DCharacterPresentation>()) continue;
                    renderer.GetPropertyBlock(block);
                    Color initial = block.HasColor(Base) ? block.GetColor(Base) :
                        mat.HasProperty(Base) ? mat.GetColor(Base) : Color.white;
                    lenses.Add(new Lens { Surface = renderer, Base = tint, Glow = glow, Tint = initial,
                        Last = initial, Emission = !glow ? Color.black :
                            block.HasColor(Glow) ? block.GetColor(Glow) : mat.GetColor(Glow) });
                }
            }
            bound = true;
        }

        private void LateUpdate()
        {
            if (CompositionDriver.IsComposing) return;
            if (!bound) Bind();
            if (CityPowerGrid.Active != grid) return;
            float supply = CityPowerGrid.Room;
            if (supply == 1 && previous == 1) return;
            foreach (var lamp in lamps)
            {
                Light source = lamp.Source;
                if (!source) continue;
                if (source.intensity != lamp.Applied) lamp.Demand = source.intensity;
                float output = lamp.Demand * supply;
                if (source.intensity != output) source.intensity = output;
                lamp.Applied = output;
            }
            foreach (var halo in halos)
                if (halo && halo.HaloRenderer) halo.HaloRenderer.forceRenderingOff = supply < .05f;
            foreach (var lens in lenses)
            {
                if (!lens.Surface) continue;
                lens.Surface.GetPropertyBlock(block);
                if (lens.Base)
                {
                    Color request = block.HasColor(Base) ? block.GetColor(Base) : lens.Tint;
                    if (request != lens.Last) lens.Tint = request;
                    lens.Last = Color.Lerp(new Color(.075f,.069f,.057f,lens.Tint.a), lens.Tint, supply);
                    block.SetColor(Base,lens.Last);
                    block.SetColor(ColorId,lens.Last);
                }
                if (lens.Glow) block.SetColor(Glow,lens.Emission * supply);
                lens.Surface.SetPropertyBlock(block);
            }
            previous = supply;
        }
    }
}
