using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(455)]
    internal sealed class CityContactAir : MonoBehaviour
    {
        private static CityContactAir current;
        private CityGameRoot city;
        private ContactMotes cloud, spray;
        private float nextLampSearch;
        private Light lamp;
        private ParticleSystem gnats;
        private readonly ParticleSystem.Particle[] insects = new ParticleSystem.Particle[5];
        private int sequence;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInstance() => current = null;

        internal static void Create(CityGameRoot owner)
        {
            var host = new GameObject("Local street particles");
            host.transform.SetParent(owner.transform, false);
            var field = host.AddComponent<CityContactAir>();
            field.city = owner;
            field.cloud = new ContactMotes(host.transform, "Local plumes", CityNightResources.Steam, 88, .28f);
            field.spray = new ContactMotes(host.transform, "Contact droplets", CityNightResources.Motes, 112, .026f);
            var swarm = new GameObject("Lamp insects");
            swarm.transform.SetParent(host.transform, false);
            field.gnats = CityNightResources.ManualBillboards(swarm, field.insects.Length, CityNightResources.Motes, .007f);
        }

        private void OnEnable() => current = this;

        private void OnDisable()
        {
            if (current == this) current = null;
            cloud?.Clear();
            spray?.Clear();
            if (gnats) gnats.Clear(false);
            lamp = null;
        }

        internal static bool Live => current && current.city && current.city.IsInitialized && !current.city.IsDormant;
        internal static bool Near(Vector3 point, float radius) => Live && !GameTimeScaleRuntime.IsPaused &&
            (point - current.city.Camera.transform.position).sqrMagnitude < radius * radius;

        private static bool Dry => CityWetSurfaceRegistry.CurrentWetness < .24f &&
            !GameWeatherRules.EvaluateCurrent().HasRain;

        internal static void Foot(Vector3 point, float speed)
        {
            if (!Near(point, 12f)) return;
            current.city.Rain.Contacts?.FootRing(point);
            Water(point, Vector3.up, Mathf.Lerp(.58f, 1.12f, Mathf.InverseLerp(.8f, 5f, speed)), 11);
        }

        internal static void Water(Vector3 point, Vector3 normal, float strength, int drops)
        {
            if (!Near(point, 15f)) return;
            var right = Vector3.Cross(normal, Mathf.Abs(normal.y) > .85f ? Vector3.forward : Vector3.up).normalized;
            var across = Vector3.Cross(normal, right);
            float phase = current.sequence++ * 2.4f;
            for (int i = 0; i < drops; ++i)
            {
                float a = phase + i * 2.4f;
                float lift = (.97f + Mathf.Sin(a * 3.7f) * .44f) * strength;
                var radial = right * Mathf.Cos(a) + across * Mathf.Sin(a);
                var velocity = normal * lift + radial * ((.7f + .23f * Mathf.Cos(2f * a)) * strength);
                current.spray.Launch(point + normal * .012f + radial * (.04f * strength), velocity,
                    new Color(.68f, .81f, .86f, .71f), (.025f + .008f * Mathf.Sin(a)) * strength, lift * .20f, 9.81f);
            }
        }

        internal static void Dust(Vector3 point, Vector3 direction, float radius, int count, bool stone = false)
        {
            if (!Near(point, 14f) || (!stone && !Dry)) return;
            float phase = current.sequence++ * 2.4f;
            var tint = stone ? new Color(.67f, .69f, .66f, .28f) : new Color(.61f, .51f, .38f, .26f);
            for (int i = 0; i < count; ++i)
            {
                float a = phase + 2.4f * i;
                var velocity = direction + new Vector3(Mathf.Cos(a), .68f + .36f * Mathf.Cos(a * 2f), Mathf.Sin(a));
                current.cloud.Launch(point, velocity * radius, tint, radius * .56f,
                    .62f + .16f * Mathf.Sin(2f * a), .31f * radius, 2.7f);
            }
        }

        internal static void Mist(Vector3 point, Vector3 drift, float size, float alpha)
        {
            if (!Near(point, 22f)) return;
            current.cloud.Launch(point, drift, new Color(.66f, .75f, .77f, alpha), size, .91f, .18f, 2.25f);
        }

        internal static void Smoulder(Renderer ember, ref float next, bool sheltered)
        {
            if (Time.time < next || !ember || !ember.enabled || !ember.gameObject.activeInHierarchy) return;
            next = Time.time + .084f;
            var point = ember.bounds.center;
            if (!Near(point, 5f) || (!sheltered && GameWeatherRules.EvaluateCurrent().HasRain)) return;
            float turn = Time.time * 4.1f;
            Vector3 speed = new Vector3(.042f * Mathf.Sin(turn), .23f, .031f * Mathf.Cos(turn));
            if (!sheltered) speed += GameWeatherRules.EvaluateCurrentWind().Velocity(.31f);
            current.cloud.Launch(point, speed, new Color(.65f, .65f, .62f, .19f), .022f, .91f, 0, 3.6f);
        }

        private void LateUpdate()
        {
            if (!Live || GameTimeScaleRuntime.IsPaused) return;
            cloud.Draw();
            spray.Draw();
            if (Time.time >= nextLampSearch)
            {
                nextLampSearch = Time.time + .42f;
                lamp = null;
                var night = city.Night.Atmosphere;
                if (night && night.NightFactor > .55f && Dry && GameWeatherRules.EvaluateCurrentWind().Strength01 < .55f)
                {
                    Vector3 eye = city.Camera.transform.position;
                    float best = 100f;
                    for (int i = 0; i < night.StreetMastCount; ++i)
                    {
                        var source = night.GetLightForAnchor(i);
                        if (!source || !source.isActiveAndEnabled || source.intensity <= .01f) continue;
                        float distance = (source.transform.position - eye).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance;
                        lamp = source;
                    }
                }
            }
            if (!lamp || !lamp.isActiveAndEnabled || lamp.intensity <= .01f)
            {
                if (gnats.particleCount != 0) gnats.Clear(false);
                return;
            }
            Vector3 center = lamp.transform.position;
            for (int i = 0; i < insects.Length; ++i)
            {
                float a = Time.time * (2.1f + .31f * i) + i * 4.8f;
                float radius = .24f + .14f * Mathf.Cos(a * 1.68f);
                insects[i] = new ParticleSystem.Particle
                {
                    position = center + new Vector3(radius * Mathf.Cos(a), -.32f + .2f * Mathf.Sin(2.67f * a), radius * Mathf.Sin(a)),
                    startSize = .029f, startColor = new Color(.92f, .76f, .39f, .45f + .23f * Mathf.Sin(a * 3.9f)),
                    startLifetime = 1f, remainingLifetime = 1f
                };
            }
            gnats.SetParticles(insects, insects.Length);
        }
    }
}
