using UnityEngine;

namespace BarPromenade
{
    // Independent of the lodge's saved switch and the electric practicals.
    internal sealed class CityServiceLantern : MonoBehaviour
    {
        internal Light Flame { get; private set; }
        private Renderer mantle;
        private CityLightHalo halo;
        private MaterialPropertyBlock properties;
        private bool onStreet;
        private float previous = -1f;

        internal static void Place(Transform parent, Vector3 contact, bool street = false)
        {
            var model = VillageExpansionAssetProvider.LoadOrThrow().CreateLodgeLantern(parent);
            model.transform.position = contact;
            var lamp = model.AddComponent<CityServiceLantern>();
            lamp.onStreet = street;
            lamp.properties = new MaterialPropertyBlock();
            lamp.mantle = model.transform.Find("LanternMantle").GetComponent<Renderer>();
            var dock = new GameObject("LanternLightDock").transform;
            dock.SetParent(model.transform, false);
            dock.localPosition = Vector3.up * .32f;
            lamp.Flame = dock.gameObject.AddComponent<Light>();
            LodgeShelterController.ConfigureLantern(lamp.Flame);
            // A light inside the cage must not shadow itself.
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lamp.halo = CityLightHalo.CreateAlwaysBurning(dock, Vector3.zero, .105f, .36f,
                new Color(2.1f, 1.45f, .58f, .22f), new Color(1.3f, .66f, .2f, .055f));
            lamp.Refresh();
        }

        private void OnEnable()
        {
            if (Flame) Refresh();
        }

        private void LateUpdate() => Refresh();

        private void Refresh()
        {
            float power = onStreet ? CityPowerGrid.At(transform.position) : CityPowerGrid.Room;
            if (previous == power) return;
            previous = power;
            // The mantle takes over after the last failed start of the circuit.
            float burn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, 0, power));
            Flame.enabled = burn > 0;
            Flame.intensity = (onStreet ? 4f : 2.4f) * burn;
            halo.SetIntensityFactor(burn);
            LodgeShelterController.SetMantle(mantle, properties, Flame.enabled);
        }
    }
}
