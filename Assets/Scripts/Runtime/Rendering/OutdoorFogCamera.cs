using UnityEngine;

namespace BarPromenade.Rendering
{
    internal readonly struct OutdoorFogProfile
    {
        internal static readonly OutdoorFogProfile City = new OutdoorFogProfile(6.5f, 11f, 56f, .24f, 36f, 1f);
        internal static readonly OutdoorFogProfile MountainRoad = new OutdoorFogProfile(4f, 9f, 64f, .21f, 48f, .92f);
        internal static readonly OutdoorFogProfile AlpineVillage = new OutdoorFogProfile(4f, 9f, 54f, .20f, 32f, 1.06f);

        // Clear radius, full strength radius, far limit and maximum opacity.
        internal readonly Vector4 Range;
        internal readonly float NoiseScale;
        internal readonly float ScatterTint;

        private OutdoorFogProfile(float clear, float full, float far, float opacity, float noiseScale, float tint)
        {
            Range = new Vector4(clear, full, far, opacity);
            NoiseScale = 1f / noiseScale;
            ScatterTint = tint;
        }
    }

    [DisallowMultipleComponent]
    internal sealed class OutdoorFogCamera : MonoBehaviour
    {
        private CityFogField field;
        private OutdoorFogProfile profile;

        internal static void Bind(Camera camera, CityFogField field, OutdoorFogProfile profile)
        {
            if (!camera.TryGetComponent(out OutdoorFogCamera binding))
                binding = camera.gameObject.AddComponent<OutdoorFogCamera>();
            binding.field = field;
            binding.profile = profile;
        }

        internal bool TryGetParameters(out Vector4 range, out Vector4 flow, out Vector4 observer)
        {
            range = default;
            flow = default;
            observer = default;
            if (!isActiveAndEnabled || field == null || !field.isActiveAndEnabled || field.IsSheltered ||
                field.Player == null || field.FogRenderer == null || !field.FogRenderer.enabled ||
                field.FogRenderer.forceRenderingOff || !RenderSettings.fog)
                return false;

            range = profile.Range;
            Vector2 offset = field.FlowOffset;
            flow = new Vector4(offset.x, offset.y, profile.NoiseScale, profile.ScatterTint);
            Vector3 position = field.Player.position + Vector3.up * 1.35f;
            observer = new Vector4(position.x, position.y, position.z, field.LayerOpacityMultiplier);
            return true;
        }
    }
}
