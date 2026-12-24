using UnityEngine;

namespace BarPromenade
{
    // One batch per room. The existing ambient haze is independent of these
    // tiny highlights, which go dark with the lamp or window that lights them.
    [DefaultExecutionOrder(400)]
    internal sealed class PracticalDust : MonoBehaviour
    {
        private const int PerLamp = 14;
        private Light[] sources;
        private ChurchLightShaft[] shafts;
        private ParticleSystem system;
        private ParticleSystem.Particle[] motes;
        private float[] reference;
        private float elapsed;

        internal static void Bind(Transform room, params Light[] sources) =>
            Create(room, sources, null);

        internal static void Create(Transform room, Light[] sources, ChurchLightShaft[] shafts)
        {
            if (!Application.isPlaying || sources.Length == 0) return;
            var host = new GameObject("Dust in practical light");
            host.transform.SetParent(room, false);
            var field = host.AddComponent<PracticalDust>();
            field.sources = sources;
            field.shafts = shafts;
            field.reference = new float[sources.Length];
            for (int i = 0; i < sources.Length; ++i)
                field.reference[i] = Mathf.Max(.1f, sources[i].intensity);
            field.motes = new ParticleSystem.Particle[sources.Length * PerLamp];
            field.system = CityNightResources.ManualBillboards(host, field.motes.Length, CityNightResources.Motes, .014f);
        }

        private void LateUpdate()
        {
            if (GameTimeScaleRuntime.IsPaused) return;
            elapsed += Time.deltaTime;
            var camera = Camera.main;
            if (!camera) return;
            Vector3 eye = camera.transform.position;
            int count = 0;
            for (int i = 0; i < sources.Length; ++i)
            {
                Light light = sources[i];
                if (!light || !light.isActiveAndEnabled || light.intensity <= .001f) continue;
                Vector3 origin = light.transform.position;
                float distance = (origin - eye).sqrMagnitude;
                if (distance >= 144f) continue;
                float gain = Mathf.Clamp01(light.intensity / reference[i]) * Mathf.InverseLerp(144f, 36f, distance);
                Vector3 axis = light.type == LightType.Spot ? light.transform.forward : Vector3.down;
                float length = 1.15f;
                if (shafts != null)
                {
                    if (!shafts[i].IsLit) continue;
                    origin = shafts[i].transform.position;
                    Vector3 ray = shafts[i].Reach;
                    length = ray.magnitude * .74f;
                    axis = ray.normalized;
                }
                Vector3 wake = LocalAir.Flow(origin + axis * (.63f * length));
                Vector3 right = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 across = Vector3.Cross(axis, right);
                Color tint = Color.Lerp(light.color, Color.white, .28f);
                for (int n = 0; n < PerLamp; ++n)
                {
                    int seed = i * PerLamp + n;
                    float phase = seed * 2.4f;
                    float age = Mathf.Repeat(seed * .618034f + elapsed * (.071f + .009f * (seed % 5)), 1f);
                    float t = phase + elapsed * .59f;
                    float travel = .18f + age * length;
                    float radius = Mathf.Min(.43f, travel * .46f);
                    Vector3 drift = right * (.68f * Mathf.Cos(phase) + .23f * Mathf.Sin(t)) +
                        across * (.68f * Mathf.Sin(phase) + .24f * Mathf.Cos(t * .7f));
                    float glint = .69f + .31f * Mathf.Sin(t * 1.9f);
                    tint.a = gain * glint * Mathf.Sin(age * Mathf.PI) * .49f;
                    motes[count++] = new ParticleSystem.Particle
                    {
                        position = origin + axis * travel + drift * radius + wake * (.14f * age),
                        startSize = .012f + .0035f * (seed % 5),
                        startColor = tint, startLifetime = 1, remainingLifetime = 1
                    };
                }
            }
            if (count != 0 || system.particleCount != 0) system.SetParticles(motes, count);
        }

        private void OnDisable()
        {
            if (system) system.Clear(false);
        }
    }
}
