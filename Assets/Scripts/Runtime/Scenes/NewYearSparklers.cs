using UnityEngine;
using static UnityEngine.Mathf;
using Particle = UnityEngine.ParticleSystem.Particle;

namespace BarPromenade
{
    // The whole back row shares a single world-space particle pass.
    internal sealed class NewYearSparklers
    {
        private const int Rays = 13, Trail = 3;
        private const float Length = .34f;
        private static readonly Color Amber = new(1, .45f, .055f), Hot = new(1, .93f, .67f);
        private readonly Transform[] stems;
        private readonly ParticleSystem sparks;
        private readonly Particle[] points;
        private readonly Vector3[] lastTip, origin;
        private float previous;
        private int count;

        internal NewYearSparklers(Transform parent, int guests)
        {
            var group = new GameObject("Sparklers");
            group.transform.SetParent(parent, false);
            points = new Particle[guests*(2 + Rays*Trail)];
            lastTip = new Vector3[guests];
            origin = new Vector3[guests*Rays];
            sparks = CityNightResources.ManualBillboards(group, points.Length,
                CityNightResources.AtmosphereMaterial, .06f);
            var tint = new MaterialPropertyBlock();
            tint.SetVector("_BaseColor", new Vector4(5, 5, 5, 1));
            tint.SetFloat("_EdgePower", .76f);
            tint.SetFloat("_SoftParticleDistance", .015f);
            group.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(tint);

            // Reuse the film's one-metre tapered rod, before the pour rig
            // duplicates it into links. Scale the wrapper, not the FBX root.
            var rod = Resources.Load<GameObject>("NewYearSet/Stream");
            stems = new Transform[guests];
            tint.Clear();
            tint.SetColor("_BaseColor", new Color(.62f, .55f, .41f));
            for (int i = 0; i < guests; i++)
            {
                var stem = stems[i] = new GameObject("Sparkler " + i).transform;
                stem.SetParent(group.transform, false);
                stem.localScale = new Vector3(.82f, Length, .82f);
                var metal = Object.Instantiate(rod, stem, false).GetComponentInChildren<MeshRenderer>();
                metal.sharedMaterial = CityNightResources.EmissiveMaterial;
                metal.SetPropertyBlock(tint);
                metal.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            group.SetActive(false);
        }

        internal void Mount(int index, NpcHandPose hand, bool left)
        {
            var axis = hand.CylinderAxis(left);
            // Rest the thin wire against the inside of the curled palm.
            var grip = hand.CylinderCentre(left) - hand.PalmNormal(left)*(hand.CylinderRadius-.005f);
            stems[index].SetPositionAndRotation(grip - .065f*axis, Quaternion.FromToRotation(Vector3.up, axis));
        }

        internal void Show(bool lit, float time)
        {
            bool changed = sparks.gameObject.activeSelf != lit;
            if (changed) sparks.gameObject.SetActive(lit);
            if (!lit) return;
            if (!sparks.isPaused) { sparks.Play(false); sparks.Pause(false); }
            float dt = time-previous;
            bool reset = changed || dt < 0 || dt > .2f;
            count = 0;
            for (int i = 0; i < stems.Length; i++)
            {
                var tip = stems[i].position + stems[i].up*Length;
                float heat = .79f + .21f*ChurchCandleFlame.Wave(time*23 + i*2.73f);
                Glow(tip, .21f*heat, Amber, .27f*heat);
                Glow(tip, .055f*heat, Hot, 1);
                for (int j = 0; j < Rays; j++)
                {
                    int k = i*Rays+j;
                    float life = .116f + .012f*(k%6);
                    float cycle = time/life + k*.618f;
                    float age = Repeat(cycle, 1)*life;
                    // Detached sparks retain their launch point as the hand sweeps past.
                    if (reset) origin[k] = tip;
                    else if (age < dt) origin[k] = Vector3.Lerp(tip, lastTip[i], age/dt);
                    float angle = k*2.4f + Floor(cycle)*1.71f;
                    float speed = .89f + .28f*Sin(angle*1.83f);
                    var velocity = new Vector3(Cos(angle), Sin(angle)+.23f, .43f*Sin(2*angle))*speed;
                    for (int n = 0; n < Trail; n++)
                    {
                        float t = age - n*.011f;
                        if (t < 0) break;
                        var p = origin[k] + velocity*t + Vector3.down*(4.905f*t*t);
                        Glow(p, .024f-.004f*n, n == 0 ? Hot : Amber, (1-age/life)*(1-.3f*n));
                    }
                }
                lastTip[i] = tip;
            }
            previous = time;
            sparks.SetParticles(points, count);
        }

        private void Glow(Vector3 at, float size, Color colour, float alpha)
        {
            colour.a = alpha;
            points[count++] = new Particle { position = at, startSize = size, startColor = colour,
                startLifetime = 1, remainingLifetime = 1 };
        }
    }
}
