using System;
using TMPro;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;
using Particle = UnityEngine.ParticleSystem.Particle;

namespace BarPromenade
{
    // The camera cuts away from this set several times. Evaluate the shells
    // from the performance clock, independent of particle simulation and cuts.
    internal sealed class NewYearSky : IDisposable
    {
        private readonly struct Shell
        {
            internal readonly float At, Radius;
            internal readonly Vector3 Centre;
            internal readonly Color Colour;

            internal Shell(float at, float x, float y, float radius, Color colour)
            {
                At = at;
                Centre = new Vector3(x, y, 16f);
                Radius = radius;
                Colour = colour;
            }
        }

        private static readonly Color Gold = new(1f, .64f, .14f);
        private static readonly Color Ruby = new(1f, .09f, .14f);
        private static readonly Color Mint = new(.11f, 1f, .54f);
        internal const float Midnight = 2f, GreetingStart = 7.95f;
        private static readonly Shell[] Show =
        {
            // Open in the gap between the roofs, then fan out as the crane rises.
            new(Midnight, -1.2f, 5.8f, 1.55f, Gold), new(3.05f, 1.25f, 5.5f, 1.8f, Ruby),
            new(3.82f, -3.4f, 6.35f, 2.2f, Mint), new(4.4f, 4.2f, 8.25f, 2.8f, Gold),
            new(5.17f, -7f, 8.7f, 3f, Ruby), new(6.5f, 0f, 10.2f, 4.1f, Gold),
            new(GreetingStart, -12.7f, 11.1f, 3.9f, Mint), new(8.22f, 10.8f, 11.4f, 3.9f, Ruby),
            new(9.45f, -1f, 10.2f, 4.3f, Gold), new(10.5f, -13.7f, 11.3f, 3.5f, Ruby),
            new(11.14f, 11.4f, 11.5f, 3.7f, Mint), new(11.72f, -5.8f, 10.5f, 4.1f, Gold),
            new(12.23f, 3.8f, 10.9f, 4f, Gold)
        };

        private const int Stars = 200, Rays = 52, Trail = 6;
        private const float Life = 1.72f;
        private readonly GameObject sky;
        private readonly ParticleSystem snow, display;
        private readonly Particle[] flakes = new Particle[850];
        // At most three bursts and two ascending shells in the cue sheet.
        private const int Glitter = 96;
        private readonly Particle[] lights = new Particle[Stars + 3 * (Rays * Trail + 2) + 60 + Glitter];
        private readonly Vector3[] rays = new Vector3[Rays];
        private readonly Light flash;
        private readonly AudioSource[] voices = new AudioSource[3];
        private readonly AudioClip crackle;
        private float elapsed, previous = -1f;
        private int count;

        internal NewYearSky(Transform villageRoot)
        {
            sky = new GameObject("Snow and fireworks");
            sky.transform.SetParent(villageRoot, false);
            snow = Layer("Snowfall", CityNightResources.Flakes, flakes.Length, .012f);
            display = Layer("Winter sky", CityNightResources.AtmosphereMaterial, lights.Length, .24f);
            var tint = new MaterialPropertyBlock();
            tint.SetVector("_BaseColor", new Vector4(4.2f, 4.2f, 4.2f, 1f));
            display.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(tint);
            for (int i = 0; i < Rays; i++)
            {
                float angle = i * 2.399963f;
                float depth = (2f * i + 1f) / Rays - 1f;
                float radius = Mathf.Sqrt(1f - depth * depth) * (.91f + .12f * Mathf.Sin(17f * i));
                rays[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, depth);
            }

            flash = new GameObject("Light from the shells").AddComponent<Light>();
            flash.transform.SetParent(sky.transform, false);
            flash.type = LightType.Point;
            flash.shadows = LightShadows.None;
            flash.range = 26f;
            flash.enabled = false;
            crackle = MakeCrackle();
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i] = sky.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.clip = crackle;
                GameAudioMixer.Route(voice, GameAudioGroup.SfxWorld);
            }
        }

        private ParticleSystem Layer(string name, Material material, int capacity, float size)
        {
            var host = new GameObject(name);
            var layer = CityNightResources.ManualBillboards(host, capacity, material, size);
            host.transform.SetParent(sky.transform, false);
            return layer;
        }

        internal void Tick(float deltaTime, float finaleSeconds, TextMeshPro title)
        {
            // Deactivating the set can stop a paused particle system.
            if (!snow.isPaused) { snow.Play(false); snow.Pause(false); }
            if (!display.isPaused) { display.Play(false); display.Pause(false); }
            elapsed += deltaTime;
            var world = sky.transform.localToWorldMatrix;
            Snowfall(world);
            count = 0;
            for (int i = 0; i < Stars; i++)
            {
                float phase = i * 3.7f;
                // Beyond both rings of mountains, so their silhouettes occult the stars.
                var star = new Vector3(Mathf.Repeat(i * 47.61f + 5f * Mathf.Sin(phase), 116f) - 58f,
                    5f + Mathf.Repeat(i * 23.827f + Mathf.Cos(i), 33f), 51f);
                Spark(world.MultiplyPoint3x4(star), .15f + .042f * (i % 4),
                    new Color(.66f, .81f, 1f), .47f + .18f * Mathf.Sin(phase + elapsed * 1.5f));
            }
            if (previous >= 0f && finaleSeconds < previous)
                foreach (var voice in voices) voice.Stop();
            bool lit = false;
            // No rising trails before the clock strikes. Open on the first flash.
            for (int i = 0; finaleSeconds >= Midnight && i < Show.Length; i++)
            {
                var shell = Show[i];
                float t = finaleSeconds - shell.At;
                if (t >= Life || t < -.85f) continue;
                Vector3 centre = world.MultiplyPoint3x4(shell.Centre);
                if (t < 0f) Launch(shell, centre, t, i);
                else
                {
                    Burst(shell, centre, t, i);
                    lit |= t < .52f;
                }
            }
            if (flash.enabled != lit) flash.enabled = lit;
            if (finaleSeconds >= GreetingStart) Greeting(title, world, finaleSeconds);
            display.SetParticles(lights, count);
            previous = finaleSeconds;
        }

        // Project the burst into the moving camera's lettering. The wave
        // starts at the nearest glyph and runs both ways along the line.
        private void Greeting(TextMeshPro title, Matrix4x4 world, float time)
        {
            var label = title.transform;
            var lens = label.parent;
            var toView = lens.worldToLocalMatrix * world;
            float scale = label.localScale.x;
            var info = title.textInfo;
            int limit = count + Glitter;
            for (int i = 0; i < info.characterCount; i++)
            {
                ref var letter = ref info.characterInfo[i];
                if (!letter.isVisible) continue;
                float x = (letter.origin + letter.xAdvance)*.5f;
                float pulse = 0, age = 0;
                Color tint = Gold;
                foreach (var shell in Show)
                {
                    float t = time - shell.At;
                    if (shell.At < GreetingStart || t < 0 || t > Life) continue;
                    Vector3 p = toView.MultiplyPoint3x4(shell.Centre);
                    float source = p.x * label.localPosition.z / (p.z * scale);
                    float distance = Abs(x - source);
                    t -= distance * .13f;
                    if (t <= 0 || t >= .61f) continue;
                    float strength = Sin(PI * Pow(t/.61f,.62f)) / (1 + .34f*distance);
                    if (strength <= pulse) continue;
                    pulse = strength;
                    tint = shell.Colour;
                    age = t;
                }
                // Always work from TMP's original corners, including on a seek.
                float alpha = NewYearCut.Smooth(0,.39f,time-GreetingStart-.14f*(3-Abs(x)));
                float arch = .058f - .009f*x*x;
                var offset = Vector3.up*(arch + .072f*pulse - .19f*(1-alpha));
                var mesh = info.meshInfo[letter.materialReferenceIndex];
                int v = letter.vertexIndex;
                mesh.vertices[v]   = letter.vertex_BL.position + offset;
                mesh.vertices[v+1] = letter.vertex_TL.position + offset;
                mesh.vertices[v+2] = letter.vertex_TR.position + offset;
                mesh.vertices[v+3] = letter.vertex_BR.position + offset;
                Color top = Color.Lerp(new Color(1,.94f,.67f), Color.white, pulse);
                Color bottom = Color.Lerp(new Color(1,.58f,.12f), Color.Lerp(tint, Color.white, .46f), pulse);
                top.a = bottom.a = alpha;
                mesh.colors32[v] = mesh.colors32[v+3] = bottom;
                mesh.colors32[v+1] = mesh.colors32[v+2] = top;

                // Glint on the upper edge, then throw two falling embers.
                // Reuse the sky's HDR billboards and the same bloom pass.
                if (pulse < .08f || count + 4 > limit) continue;
                var edge = new Vector3(x,letter.topRight.y+offset.y,0);
                float light = alpha * pulse;
                Spark(label.TransformPoint(edge), .43f*scale, tint, .33f*light);
                Spark(label.TransformPoint(edge), .087f*scale, Color.white, light);
                for (int side = -1; side <= 1; side += 2)
                {
                    float speed = 1.08f + .5f*Sin(i*3.8f+side);
                    var drift = new Vector3(side*.42f, speed-2.67f*age, 0)*age;
                    Spark(label.TransformPoint(edge+drift), scale*.047f, side<0 ? Gold : tint, light);
                }
            }
            title.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }

        private void Snowfall(Matrix4x4 world)
        {
            for (int i = 0; i < flakes.Length; i++)
            {
                float wobble = Mathf.Sin(i * 19.3f + elapsed * 1.4f);
                float y = Mathf.Repeat(i * 8.652f - elapsed * (.85f + .083f * (i % 9)), 16f);
                float x = Mathf.Repeat(i * 17.315f + elapsed * .31f + .22f * wobble, 30f) - 15f;
                float z = Mathf.Repeat(i * 5.716f, 14f) - .8f;
                flakes[i] = new Particle
                {
                    position = world.MultiplyPoint3x4(new Vector3(x, y, z)),
                    rotation = 60f * wobble, startSize = .038f + .007f * (i % 6),
                    startColor = new Color(.82f, .92f, 1f, .66f + .19f * wobble),
                    startLifetime = 1, remainingLifetime = 1
                };
            }
            snow.SetParticles(flakes, flakes.Length);
        }

        private void Launch(Shell shell, Vector3 centre, float t, int i)
        {
            float rise = Mathf.Min(.85f, shell.At);
            for (int n = 0; n < 30; n++)
            {
                float age = -t / rise + n * .008f;
                if (age > 1f) break;
                Vector3 p = centre + Vector3.down * (shell.Centre.y * age * (.6f + .4f * age));
                p.x += Mathf.Sin(i * 11f) * age + n * .0017f * Mathf.Sin(7f * n);
                Spark(p, n == 0 ? .32f : .13f, Gold, 1f - n / 30f);
            }
        }

        private void Burst(Shell shell, Vector3 centre, float t, int i)
        {
            // Sound follows the flash at village distances. A seek never
            // stacks missed explosions on top of the current one.
            if (previous < shell.At + .07f && t >= .07f && t < .22f)
            {
                var voice = voices[i % voices.Length];
                voice.pitch = 1.12f - .07f * shell.Radius;
                voice.panStereo = shell.Centre.x * .045f;
                voice.volume = i < 2 ? .19f : .52f;
                voice.Play();
            }
            if (t < .52f)
            {
                float power = Mathf.Exp(-8f * t);
                flash.transform.position = centre;
                flash.intensity = power * 115f;
                flash.color = shell.Colour;
                Spark(centre, shell.Radius * 1.8f, shell.Colour, .27f * power);
                Spark(centre, shell.Radius * .6f, Color.white, power);
            }
            var roll = Quaternion.AngleAxis(i * 81f, Vector3.forward);
            for (int j = 0; j < Rays; j++)
            {
                Vector3 ray = roll * rays[j] * shell.Radius;
                float fade = Mathf.Clamp01((Life - .056f * (j % 7) - t) * 2.3f);
                float glint = Mathf.Sin(28f * t + 11f * j);
                float brightness = fade * Mathf.Lerp(1f, .64f + .36f * glint, t);
                Color colour = j % 6 == 0 ? Gold : Color.Lerp(shell.Colour, Color.white, .12f);
                for (int n = 0; n < Trail; n++)
                {
                    float s = t - n * .027f;
                    if (s <= 0f) break;
                    Vector3 p = centre + ray * (1f - Mathf.Exp(-2.2f * s));
                    p.y -= .72f * s * s;
                    Spark(p, n == 0 ? .26f : .15f, colour, brightness * (1f - n / (float)Trail));
                }
            }
        }

        private void Spark(Vector3 position, float size, Color colour, float alpha)
        {
            colour.a = alpha;
            lights[count++] = new Particle
            {
                position = position, startSize = size, startColor = colour,
                startLifetime = 1, remainingLifetime = 1
            };
        }

        private static AudioClip MakeCrackle()
        {
            const int rate = 22050;
            var pcm = new float[rate * 5 / 4];
            var random = new System.Random(3012);
            float low = 0f, crack = 0f, thump = 1f, air = 1f;
            for (int i = 0; i < pcm.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2f - 1f;
                low += .034f * (noise - low);
                if (i > 2400 && random.NextDouble() < .0024) crack = air * .56f;
                pcm[i] = Mathf.Clamp(low * thump * 3.8f + noise * (.48f * thump + crack), -.93f, .93f);
                thump *= .9995f;
                crack *= .989f;
                air *= .9999f;
            }
            // Two short, quieter reflections from the far side of the valley.
            for (int i = pcm.Length - 1; i >= 4500; i--)
                pcm[i] += pcm[i - 4500] * .25f + (i >= 7900 ? pcm[i - 7900] * .1f : 0f);
            var clip = AudioClip.Create("Snow valley shell", pcm.Length, 1, rate, false);
            clip.SetData(pcm, 0);
            return clip;
        }

        public void Dispose()
        {
            if (sky) Object.Destroy(sky);
            if (crackle) Object.Destroy(crackle);
        }
    }
}
