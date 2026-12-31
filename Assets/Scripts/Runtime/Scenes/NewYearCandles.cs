using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.ChurchCandleFlame;
using Particle = UnityEngine.ParticleSystem.Particle;

namespace BarPromenade
{
    internal sealed class NewYearCandles
    {
        // Per wick: halo, amber base, nine overlapping discs and at most one ember.
        private const int Layers = 9;
        private static readonly Color Gold = new(1, .46f, .065f);
        private static readonly Color Core = new(1, .93f, .64f);
        private readonly Particle[] particles = new Particle[6 * (Layers + 3)];
        private readonly ParticleSystem flames;
        private readonly Light[] pools = new Light[2];
        private int count;

        internal NewYearCandles(Transform table)
        {
            var host = new GameObject("Candlelight");
            flames = CityNightResources.ManualBillboards(host, particles.Length,
                CityNightResources.AtmosphereMaterial, .28f);
            host.transform.SetParent(table, false);
            var tint = new MaterialPropertyBlock();
            tint.SetVector("_BaseColor", new Vector4(4, 4, 4, 1));
            tint.SetFloat("_EdgePower", .88f);
            tint.SetFloat("_SoftParticleDistance", .02f);
            host.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(tint);

            for (int side = 0; side < pools.Length; side++)
            {
                var pool = pools[side] = new GameObject("Candle glow").AddComponent<Light>();
                pool.transform.SetParent(host.transform, false);
                pool.transform.localPosition = new Vector3(side == 0 ? -.65f : .65f, 1.21f, -.2f);
                pool.type = LightType.Point;
                pool.shadows = LightShadows.None;
                pool.color = new Color(1, .57f, .22f);
                pool.range = .68f;
                pool.intensity = .08f;
            }
        }

        internal void Tick(float time)
        {
            if (!flames.isPaused) { flames.Play(false); flames.Pause(false); }
            var world = flames.transform.localToWorldMatrix;
            float wind = Wave(2.18f * time);
            count = 0;
            for (int side = 0; side < pools.Length; side++)
            {
                float flicker = 0;
                for (int j = 0; j < 3; j++)
                {
                    // Metres at the wax tips in build-new-year-3d-model.py, table().
                    var wick = new Vector3(side == 0 ? -.52f : .52f,
                        (j == 0 ? .866f : .86f) + .31f - .073f*j, -.132f + (j-1)*.124f);
                    int i = side*3 + j;
                    float phase = time * (5.7f + .33f*i) + 2.4f*i;
                    float stretch = Wave(phase);
                    flicker += stretch;
                    float height = .055f * (1 + .22f*stretch);
                    var lean = new Vector3(.014f*wind + .009f*Wave(phase*.73f), 0, .008f*Wave(phase*.59f));
                    var centre = world.MultiplyPoint3x4(wick + Vector3.up*(.4f*height));
                    Glow(centre, .20f + .02f*stretch, EmberColor, .11f + .03f*stretch);
                    Glow(centre, .067f, Gold, .36f);
                    for (int layer = 0; layer < Layers; layer++)
                    {
                        // Bend only the upper flame. Pack the discs tighter towards the fine tip.
                        float u = layer / (Layers-1f);
                        float h = u * (1.35f - .35f*u);
                        var point = wick + Vector3.up*(.004f + height*h) + lean*(h*h);
                        float width = (.039f - .027f*u) * (1 - .12f*stretch);
                        var colour = Color.Lerp(Core, Gold, Abs(h - .29f)*1.5f);
                        Glow(world.MultiplyPoint3x4(point), width, colour, 1 - .28f*h);
                    }

                    // Each ember drifts on its own path after leaving the flame.
                    float age = Repeat(time + i*1.37f, 2.9f + .21f*i) / .64f;
                    if (age >= 1) continue;
                    var drift = new Vector3(.048f*Sin(3*age + i), .145f, .024f*Cos(i));
                    var spark = wick + Vector3.up*.057f + age*drift;
                    Glow(world.MultiplyPoint3x4(spark), .011f - .005f*age, Gold, Sin(PI*age));
                }
                pools[side].intensity = .08f * (1 + LightAmplitude*flicker/3);
            }
            flames.SetParticles(particles, count);
        }

        private void Glow(Vector3 point, float size, Color colour, float alpha)
        {
            colour.a = alpha;
            particles[count++] = new Particle
            {
                position = point, startSize = size, startColor = colour,
                startLifetime = 1, remainingLifetime = 1
            };
        }
    }
}
