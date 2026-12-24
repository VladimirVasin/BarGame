using UnityEngine;

namespace BarPromenade
{
    // This is the hero's physical lamp without the inventory, glare or personal exposure controller.
    [DefaultExecutionOrder(340)]
    internal sealed class CityDutyLamp : MonoBehaviour
    {
        internal Light Beam { get; private set; }
        private CombatFlashlightGlow glow;
        private static Camera viewer;
        private static int frame = -1;

        internal static void Fit(VillageResidentPresentation actor)
        {
            Transform chest = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "chest");
            GameObject model = CombatFlashlightAssetProvider.CreateUnbound(actor.transform);
            model.transform.SetLocalPositionAndRotation(new Vector3(-.105f, 1.34f, .167f),
                Quaternion.Euler(9f, -4f, 0));
            model.transform.SetParent(chest, true);
            var item = model.AddComponent<CityDutyLamp>();
            var spot = item.Beam = CombatFlashlightAssetProvider.FindLens(model).gameObject.AddComponent<Light>();
            spot.enabled = false;
            spot.type = LightType.Spot;
            spot.shadows = LightShadows.None;
            spot.color = new Color(1f, .92f, .78f);
            spot.range = CombatChestFlashlight.Range;
            spot.spotAngle = CombatChestFlashlight.OuterAngle;
            spot.innerSpotAngle = CombatChestFlashlight.InnerAngle;
            item.glow = CombatFlashlightGlow.Create(spot.transform, spot);
            item.glow.enabled = false;
        }

        private void LateUpdate()
        {
            if (!GameTimeDayNightRules.IsNight(GameSessionState.GameTimeOfDayMinutes))
            {
                if (Beam.enabled) Beam.enabled = glow.enabled = false;
                return;
            }
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                viewer = Camera.main;
            }
            float square = viewer ? (viewer.transform.position - transform.position).sqrMagnitude : float.MaxValue;
            bool near = square < 42f * 42f;
            if (Beam.enabled != near)
            {
                Beam.enabled = near;
                glow.enabled = near;
            }
            if (near) Beam.intensity = CombatChestFlashlight.Intensity * Mathf.InverseLerp(42f * 42f, 32f * 32f, square);
        }
    }
}
