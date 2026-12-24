using System;
using UnityEngine;

namespace BarPromenade
{
    public static class CityNightResources
    {
        public const string EmissiveMaterialResourcePath =
            "Materials/CityNoirEmission";
        public const string AtmosphereShaderResourcePath =
            "Shaders/CityAtmosphereParticle";
        internal static readonly int ReceiveSkyFillId = Shader.PropertyToID("_ReceiveCitySkyFill");

        private static Material emissiveMaterial;
        private static Material atmosphereMaterial;
        private static Material motes, steam, smoke, beerBubbles;
        private static Material streetFogMaterial;
        private static Material balconySmokeMaterial;
        private static Texture3D streetDensityNoise;

        public static Material EmissiveMaterial
        {
            get
            {
                if (emissiveMaterial == null)
                {
                    emissiveMaterial = Resources.Load<Material>(
                        EmissiveMaterialResourcePath);
                }

                if (emissiveMaterial == null)
                {
                    throw new InvalidOperationException(
                        $"Missing Resources material " +
                        $"'{EmissiveMaterialResourcePath}'.");
                }

                return emissiveMaterial;
            }
        }

        public static Material AtmosphereMaterial => SharedMaterial(ref atmosphereMaterial,
            AtmosphereShaderResourcePath, "City Atmosphere Shared", true);

        // Kenney Particle Pack 1.1, CC0. https://kenney.nl/assets/particle-pack
        // Calinou/kenney-particle-pack @ ab7086639ee73be31abd87feb21bf1402d4e8144.
        internal static Material Motes => Masked(ref motes, "circle_05", 1f, .06f);
        // BarDrinkLiquid writes depth at 2990. Draw the submerged bubbles
        // first, so the liquid tints them and the glass still covers them.
        internal static Material BeerBubbles
        {
            get
            {
                if (beerBubbles) return beerBubbles;
                Masked(ref beerBubbles, "circle_05", 1f, .01f);
                beerBubbles.renderQueue = 2989;
                return beerBubbles;
            }
        }

        private static Material ripple, flakes, down;
        internal static Material Ripple => Shaped(ref ripple, "Water contact rings", 2f);
        internal static Material Flakes => Shaped(ref flakes, "Loose snow and soil", 3f);
        internal static Material Down => Shaped(ref down, "Loft down", 4f);

        private static Material Shaped(ref Material material, string label, float shape)
        {
            if (material) return material;
            SharedMaterial(ref material, AtmosphereShaderResourcePath, label, true);
            material.SetFloat("_MaskBlend", shape);
            material.SetFloat("_SoftParticleDistance", .01f);
            return material;
        }
        internal static Material Steam => Masked(ref steam, "smoke_07", .74f, .12f);
        internal static Material Smoke => Masked(ref smoke, "smoke_01", .68f, .16f);

        private static Material Masked(ref Material cache, string sprite, float blend, float softness)
        {
            if (cache != null) return cache;
            var texture = Resources.Load<Texture2D>("Textures/KenneyParticles/" + sprite);
            if (!texture) throw new InvalidOperationException($"Missing particle mask {sprite}.");
            SharedMaterial(ref cache, AtmosphereShaderResourcePath, "City Particles " + sprite, true);
            cache.SetTexture("_ParticleMask", texture);
            cache.SetFloat("_MaskBlend", blend);
            cache.SetFloat("_SoftParticleDistance", softness);
            return cache;
        }

        internal static ParticleSystem ManualBillboards(GameObject host, int capacity, Material material, float screenLimit)
        {
            var particles = host.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var surface = host.GetComponent<ParticleSystemRenderer>();
            surface.sharedMaterial = material;
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surface.receiveShadows = false;
            surface.maxParticleSize = screenLimit;
            particles.Play(false);
            particles.Pause(false);
            return particles;
        }

        internal static Material BalconySmokeMaterial
        {
            get
            {
                if (balconySmokeMaterial != null) return balconySmokeMaterial;
                SharedMaterial(ref balconySmokeMaterial, "Shaders/BalconyBreathVolume", "Balcony Breath Volume", false);
                balconySmokeMaterial.SetTexture("_OutdoorFogDensityNoise", FogDensityNoise);
                return balconySmokeMaterial;
            }
        }

        internal static Material StreetFogMaterial
        {
            get
            {
                if (streetFogMaterial != null) return streetFogMaterial;
                SharedMaterial(ref streetFogMaterial, "Shaders/CityStreetFog", "City Street Fog Shared", false);
                streetFogMaterial.SetTexture("_DensityNoise", FogDensityNoise);
                return streetFogMaterial;
            }
        }

        internal static Texture3D FogDensityNoise
        {
            get
            {
                if (streetDensityNoise != null) return streetDensityNoise;
                // A repeating 4 KiB lattice. Hardware interpolates all three axes and the
                // shader samples it at two scales. Nothing is regenerated as the wind changes.
                const int side = 16;
                var values = new byte[side * side * side];
                uint state = 0xD10F356Bu;
                for (int i = 0; i < values.Length; i++)
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                    values[i] = (byte)(state >> 24);
                }
                streetDensityNoise = new Texture3D(side, side, side, TextureFormat.R8, false)
                {
                    name = "Street fog density", wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
                };
                streetDensityNoise.SetPixelData(values, 0);
                streetDensityNoise.Apply(false, true);
                return streetDensityNoise;
            }
        }

        private static Material SharedMaterial(ref Material material, string path, string name, bool instanced)
        {
            if (material != null) return material;
            Shader shader = Resources.Load<Shader>(path);
            if (shader == null) throw new InvalidOperationException($"Missing Resources shader '{path}'.");
            material = new Material(shader)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave, enableInstancing = instanced
            };
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            // The emissive material is a Resources asset - only the
            // cache is dropped. The atmosphere material is created here,
            // so with domain reload disabled it must be destroyed or
            // each play session leaks one.
            emissiveMaterial = null;
            if (ripple) UnityEngine.Object.Destroy(ripple);
            if (flakes) UnityEngine.Object.Destroy(flakes);
            if (down) UnityEngine.Object.Destroy(down);
            ripple = flakes = down = null;
            if (motes) UnityEngine.Object.Destroy(motes);
            if (smoke) UnityEngine.Object.Destroy(smoke);
            if (steam) UnityEngine.Object.Destroy(steam);
            if (beerBubbles) UnityEngine.Object.Destroy(beerBubbles);
            motes = steam = smoke = beerBubbles = null;
            if (atmosphereMaterial != null)
            {
                UnityEngine.Object.Destroy(atmosphereMaterial);
                atmosphereMaterial = null;
            }
            if (streetFogMaterial != null)
            {
                UnityEngine.Object.Destroy(streetFogMaterial);
                streetFogMaterial = null;
            }
            if (balconySmokeMaterial != null)
            {
                UnityEngine.Object.Destroy(balconySmokeMaterial);
                balconySmokeMaterial = null;
            }
            if (streetDensityNoise != null)
            {
                UnityEngine.Object.Destroy(streetDensityNoise);
                streetDensityNoise = null;
            }
        }
    }
}
