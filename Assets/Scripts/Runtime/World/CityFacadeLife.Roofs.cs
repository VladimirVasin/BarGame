using UnityEngine;
using UnityEngine.Rendering;
using static BarPromenade.CityFacadeLifePlan;

namespace BarPromenade
{
    public sealed partial class CityFacadeLife
    {
        private Transform[] birds;
        private CityLoftPigeonRig[] wings;
        private const int FlockSize = 3;

        private void CreateSteam()
        {
            var host = Group(details, "Exhaust", spout).gameObject;
            steam = host.AddComponent<ParticleSystem>();
            puffs = new ParticleSystem.Particle[14];
            var main = steam.main;
            main.playOnAwake = false;
            main.maxParticles = puffs.Length;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0;
            main.startLifetime = 1;
            var emission = steam.emission;
            emission.enabled = false;
            var shape = steam.shape;
            shape.enabled = false;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = CityNightResources.AtmosphereMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            steam.Play();
            steam.Pause();
        }

        private void Plume(float seconds, Vector3 flow, float strength)
        {
            if (strength <= .002f)
            {
                if (steam.particleCount != 0) steam.Clear();
                return;
            }
            Vector3 source = transform.TransformPoint(spout);
            float height = boiler ? 3.65f : 2f;
            for (int i = 0; i < puffs.Length; ++i)
            {
                float age = Mathf.Repeat(seconds*.29f + i/(float)puffs.Length, 1);
                float size = .38f + age * 1.54f;
                Vector3 eddy = transform.right * (.23f*Mathf.Sin(i*2.65f + age*7f));
                puffs[i] = new ParticleSystem.Particle
                {
                    position = source + Vector3.up * (age * height)
                        + age * (eddy + flow * (1.45f + age * 3.5f)),
                    startColor = new Color(.65f,.71f,.68f,
                        .28f * strength * Ramp(0,.12f,age) * (1-age)*(1-age)),
                    startSize = size,
                    startLifetime = 1f, remainingLifetime = 1f-age*.5f,
                    rotation = i*71 + age*50
                };
            }
            steam.SetParticles(puffs, puffs.Length);
        }

        private void BuildFlock()
        {
            if (!pigeon) pigeon = Resources.Load<GameObject>("City/LoftPigeons/LoftPigeon");
            if (!plumage)
            {
                plumage = new Material(Resources.Load<Shader>("Shaders/Lit"))
                {
                    hideFlags = HideFlags.HideAndDontSave, name = "Roof pigeon plumages", enableInstancing = true
                };
                plumage.SetTexture("_BaseMap", Resources.Load<Texture2D>("City/LoftPigeons/PigeonPlumages"));
                plumage.SetFloat("_Smoothness", .18f);
            }
            birds = new Transform[FlockSize];
            wings = new CityLoftPigeonRig[FlockSize];
            for (int i = 0; i < birds.Length; ++i)
            {
                birds[i] = Group(details, "Cornice pigeon", flight.Value.Start);
                wings[i] = new CityLoftPigeonRig(birds[i], pigeon, plumage, (int)((key + i) % 6));
            }
        }

        private void SampleFlock(float seconds)
        {
            var route = flight.Value;
            bool day = seconds >= 1440 && seconds < 5280;
            for (int i = 0; i < birds.Length; ++i)
            {
                float t = seconds + key%71 - i*.29f;
                float phase = day ? Mathf.Repeat(t, 76f) : 0;
                bool returning = phase >= 38;
                float u = Mathf.Clamp01((phase - (returning ? 38f : 0f)) / 3.75f);
                Vector3 a = returning ? route.End : route.Start;
                Vector3 b = returning ? route.Start : route.End;
                float lift = Mathf.Sin(u*Mathf.PI);
                float height = 3f + i*.56f + Mathf.Abs(b.y-a.y)*.29f;
                birds[i].localPosition = Vector3.Lerp(a,b,u) + Vector3.up * height * lift +
                    Vector3.right * ((i-1)*.61f + lift *.23f * Mathf.Sin(u*5f+i));
                Vector3 velocity = b - a + Vector3.up * height * Mathf.PI * Mathf.Cos(u*Mathf.PI);
                Vector3 perch = (returning != (u >= 1f)) ? Vector3.back : Vector3.forward;
                Quaternion sitting = Quaternion.LookRotation(perch + Vector3.right*((i-1)*.27f));
                float spread = Ramp(0,.09f,lift);
                birds[i].localRotation = Quaternion.Slerp(sitting, Quaternion.LookRotation(velocity), spread);
                wings[i].Pose(t,spread,Mathf.Sin(t*30f)*47f,Ramp(.12f,.5f,lift),
                    Ramp(.76f,.94f,u)*Ramp(1,.97f,u), 0, 0,
                    (1-spread)*Ramp(.77f,1f,Mathf.Sin(t*.7f+i)), !day, spread>.05f);
            }
        }
    }
}
