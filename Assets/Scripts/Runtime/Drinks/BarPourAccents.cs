using UnityEngine;

namespace BarPromenade
{
    // Sample the final stream after bartender IK. Hide/Show can be called
    // several times per pose, and only a true falling edge leaves a drop.
    [DefaultExecutionOrder(450)]
    internal sealed class BarPourAccents : MonoBehaviour
    {
        private BarDrinkServiceView service;
        private BarDrinkVesselView previous;
        private ContactMotes drops;
        private ParticleSystem fizz;
        private readonly ParticleSystem.Particle[] bubbles = new ParticleSystem.Particle[22];
        private Vector3 mouth;
        private bool flowing;
        private float nextSplash;
        private int sequence;

        internal void Initialize(BarDrinkServiceView owner)
        {
            service = owner;
            drops = new ContactMotes(transform, "Pour droplets", CityNightResources.Motes, 14, .024f);
            var host = new GameObject("Pint bubbles");
            host.transform.SetParent(transform, false);
            fizz = CityNightResources.ManualBillboards(host, bubbles.Length, CityNightResources.BeerBubbles, .016f);
        }

        private void OnDisable() => Clear();

        private void Clear()
        {
            flowing = false;
            previous = null;
            drops?.Clear();
            if (fizz) fizz.Clear(false);
        }

        private void LateUpdate()
        {
            if (!service || !service.isActiveAndEnabled)
            {
                if (previous) Clear();
                return;
            }
            if (GameTimeScaleRuntime.IsPaused) return;
            var vessel = service.ActiveVessel;
            if (!vessel || !vessel.gameObject.activeInHierarchy || vessel.OpeningDirection.y < .94f ||
                vessel.DisplayedFill <= .005f || !vessel.LiquidRenderer.enabled ||
                !vessel.LiquidRenderer.gameObject.activeInHierarchy)
            {
                if (previous) Clear();
                return;
            }
            var camera = Camera.main;
            if (!camera || (vessel.transform.position - camera.transform.position).sqrMagnitude > 36f)
            {
                if (previous) Clear();
                return;
            }
            // isVisible describes a previous render (or even a different
            // camera). The first pour can start before that render.
            var bounds = vessel.LiquidRenderer.bounds;
            Vector3 view = camera.WorldToViewportPoint(bounds.center);
            if (view.z <= 0f || view.x < -.3f || view.x > 1.3f || view.y < -.3f || view.y > 1.3f)
            {
                if (previous) Clear();
                return;
            }
            bool beer = vessel.Kind == BarDrinkVesselKind.Pint;
            Vector3 surface = bounds.center + Vector3.up * bounds.extents.y;
            var tint = beer ? new Color(1f, .77f, .36f, .88f) :
                Color.Lerp(service.StreamTint, Color.white, .48f);
            tint.a = .88f;
            if (vessel != previous)
            {
                drops.Clear();
                flowing = false;
                previous = vessel;
            }
            if (service.IsStreamVisible)
            {
                mouth = service.StreamOrigin;
                if (Time.time >= nextSplash)
                {
                    nextSplash = Time.time + .048f;
                    for (int i = 0; i < 2; ++i)
                    {
                        float angle = (sequence++ % 1024) * 2.4f;
                        float lift = .52f + .21f * Mathf.Cos(angle);
                        float side = Mathf.Min(.18f, bounds.extents.x * 4f);
                        drops.Launch(surface, new Vector3(Mathf.Cos(angle) * side, lift, Mathf.Sin(angle) * side),
                            tint, .009f, lift * .2f, 9.81f);
                    }
                }
            }
            else if (flowing)
            {
                float height = mouth.y - surface.y;
                if (height > .01f && height < .55f)
                    drops.Launch(mouth, Vector3.down * .03f, tint, .018f, Mathf.Sqrt(2f * height / 9.81f), 9.81f);
            }
            flowing = service.IsStreamVisible;
            drops.Draw();

            if (!beer || bounds.size.y < .015f)
            {
                if (fizz.particleCount > 0) fizz.Clear(false);
                return;
            }
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z) * .68f;
            for (int i = 0; i < bubbles.Length; i++)
            {
                float age = Mathf.Repeat(i * .618f + Time.time * (.63f + (i % 4) * .15f), 1f);
                float a = i * 2.41f + .075f * Mathf.Sin(9f * age);
                Vector3 offset = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius * (.4f + .14f * (i % 5)));
                bubbles[i] = new ParticleSystem.Particle
                {
                    position = surface + offset - Vector3.up * (bounds.size.y * (.9f - age * .88f)),
                    startColor = new Color(1f, .95f, .71f, .98f * Mathf.Sin(age * Mathf.PI)),
                    startSize = .0042f + .0041f * age, startLifetime = 1f, remainingLifetime = 1f
                };
            }
            fizz.SetParticles(bubbles, bubbles.Length);
        }
    }
}
