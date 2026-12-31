using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearCut;
using Particle = UnityEngine.ParticleSystem.Particle;

namespace BarPromenade
{
    // One short burst. Each bead remembers where the bottle was when it left,
    // so the spray follows the opening even as the foreman pulls his hand back.
    internal sealed class NewYearFoam
    {
        private const int Beads = 120;
        private const float Duration = .8f, Life = .73f;
        private static readonly Color Cream = new(1f, .98f, .87f);
        private static readonly Color Gold = new(1f, .71f, .23f);
        private readonly ParticleSystem spray;
        private readonly Vector3[] origins = new Vector3[Beads];
        private readonly Particle[] particles = new Particle[Beads + Beads/2 + 1];
        private float previous = -1;
        private Vector3 previousTip;
        private int count;

        internal NewYearFoam(Transform root)
        {
            var host = new GameObject("Champagne foam");
            spray = CityNightResources.ManualBillboards(host, particles.Length,
                CityNightResources.AtmosphereMaterial, .07f);
            host.transform.SetParent(root, false);
            var tint = new MaterialPropertyBlock();
            tint.SetVector("_BaseColor", new Vector4(1.75f, 1.7f, 1.6f, 1));
            tint.SetFloat("_EdgePower", .54f);
            tint.SetFloat("_SoftParticleDistance", .012f);
            host.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(tint);
            Hide();
        }

        internal void Hide()
        {
            if (spray.gameObject.activeSelf) spray.gameObject.SetActive(false);
            previous = -1;
        }

        internal void Tick(float time, Vector3 launch, Vector3 tip, Vector3 neck)
        {
            if (time < 0 || time >= Duration + Life)
            {
                if (previous >= 0) Hide();
                return;
            }
            if (previous < 0 || time < previous)
            {
                previousTip = launch;
                previous = 0;
                spray.gameObject.SetActive(true);
            }
            if (!spray.isPaused) { spray.Play(false); spray.Pause(false); }
            count = 0;
            if (time < Duration)
                Drop(tip, .041f + .007f*Sin(50*time), Cream, 1-Smooth(.61f, Duration, time));

            for (int i = 0; i < Beads; i++)
            {
                float birth = i*(Duration/Beads);
                float age = time-birth;
                if (age < 0) break;
                if (age >= Life) continue;
                if (birth >= previous)
                    origins[i] = Vector3.Lerp(previousTip, tip, InverseLerp(previous, time, birth));
                float pressure = 1-Smooth(.1f, Duration, birth);
                var fall = Vector3.down*(4.905f*age*age);
                float speed = .76f + 2.64f*pressure;
                var centre = origins[i] + fall + neck*(speed*age);
                // A tight ivory column breaks into separate golden droplets.
                float phase = i*2.39996f;
                var radial = new Vector3(Cos(phase), 0, Sin(phase));
                if (age < .46f)
                {
                    float froth = .5f + .5f*Sin(i*3.57f);
                    float spread = (.016f + .13f*age)*age;
                    float size = (.034f + .016f*froth + .054f*age)*(.55f + .45f*pressure);
                    Drop(centre + radial*spread, size, Color.Lerp(Cream, Gold, .6f*froth),
                        (1-Smooth(.22f,.46f,age))*Smooth(0,.08f,pressure));
                }
                if ((i & 1) != 0) continue;
                float scatter = .5f + .5f*Cos(i*5.12f);
                var velocity = radial*(.39f + .92f*scatter) + neck*(Sin(i*7.61f)*.83f);
                var drop = centre + velocity*(age*Sqrt(pressure));
                Drop(drop, .016f + .021f*scatter, i%4 == 0 ? Gold : Cream,
                    (1-Smooth(.43f, Life, age))*Smooth(0, .13f, drop.y)*pressure);
            }
            previousTip = tip;
            previous = time;
            spray.SetParticles(particles, count);
        }

        private void Drop(Vector3 point, float size, Color colour, float alpha)
        {
            if (alpha < .005f) return;
            colour.a = alpha;
            particles[count++] = new Particle
            {
                position = point, startSize = size, startColor = colour,
                startLifetime = 1, remainingLifetime = 1
            };
        }
    }
}
