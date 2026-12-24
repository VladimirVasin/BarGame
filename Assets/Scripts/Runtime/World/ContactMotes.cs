using UnityEngine;

namespace BarPromenade
{
    // A fixed batch owns the short trajectories, not the object which
    // triggered them. A moving hand, brush or shoe never drags old particles.
    internal sealed class ContactMotes
    {
        private struct Flight
        {
            internal Vector3 Origin, Velocity, Drift;
            internal float Gravity, Size, Growth, Lifetime, Start, Spin;
            internal Color Tint;
        }

        private readonly ParticleSystem system;
        private readonly ParticleSystem.Particle[] particles;
        private readonly Flight[] flights;
        private int count;

        internal ContactMotes(Transform parent, string name, Material material, int budget, float screenLimit)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            system = CityNightResources.ManualBillboards(host, budget, material, screenLimit);
            flights = new Flight[budget];
            particles = new ParticleSystem.Particle[budget];
        }

        internal void Launch(Vector3 point, Vector3 speed, Color color, float size, float life,
            float gravity = 0f, float growth = 0f)
        {
            if (count >= flights.Length) return;
            flights[count] = new Flight
            {
                Origin = point, Velocity = speed, Tint = color, Size = size,
                Lifetime = life, Start = Time.time, Gravity = gravity, Growth = growth, Spin = count * 137f
            };
            ++count;
        }

        internal void Clear()
        {
            count = 0;
            if (system) system.Clear(false);
        }

        internal void Draw()
        {
            if (count == 0) return;
            float now = Time.time;
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                var f = flights[i];
                float t = now - f.Start;
                if (t >= f.Lifetime) continue;
                float age = t / f.Lifetime;
                if (f.Growth > 0f && t > 0f)
                {
                    float dt = Mathf.Min(.06f, Mathf.Min(Time.deltaTime, t));
                    f.Drift += LocalAir.Flow(f.Origin + f.Velocity * t + f.Drift) * dt;
                }
                Color color = f.Tint;
                color.a *= f.Growth > 0f ? Mathf.Min(1f, age * 9f) * (1f - age) : Mathf.Min(1f, (1f - age) * 4f);
                particles[kept] = new ParticleSystem.Particle
                {
                    position = f.Origin + f.Drift + t * (f.Velocity + Vector3.down * (.5f * f.Gravity * t)),
                    startSize = f.Size * (1f + f.Growth * age), startColor = color,
                    startLifetime = 1f, remainingLifetime = 1f, rotation = f.Spin + age * 56f
                };
                flights[kept++] = f;
            }
            count = kept;
            system.SetParticles(particles, count);
        }
    }
}
