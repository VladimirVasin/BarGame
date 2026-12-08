using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        private CityRainField snowField;
        private Transform snowEye;
        internal static bool HasOutdoorSnow => active?.snowField != null && active.snowField.isActiveAndEnabled;

        private void BuildDreamSnow(Vector3 eye)
        {
            Transform field = Pivot(set, "Snow lifting off the street", Vector3.zero);
            snowField = field.gameObject.AddComponent<CityRainField>();
            snowEye = Pivot(set,"Snow clearance at the lens",Vector3.zero);
            snowEye.gameObject.layer = DreamLayer;
            var clearance = snowEye.gameObject.AddComponent<SphereCollider>();
            clearance.isTrigger = true;
            clearance.radius = 1.6f;
            PositionDreamSnow(eye);
            snowField.SetLocalShelters(new Collider[] { CabinShelter(car), CabinShelter(returnCar), clearance });
            var weather = GameWeatherRules.EvaluateCurrent();
            snowField.Initialize(field, HomeUrineResources.Liquid, 459,
                AlpineVillageWeatherRules.EvaluateSnowIntensity(weather.RainIntensity, 0),
                AlpineVillageWeatherRules.PrecipitationKind, risesFromGround: true);
            var drops = snowField.RainRenderer;
            drops.enableGPUInstancing = false; // The shared liquid uses the ordinary Lit vertex path.
            drops.renderMode = ParticleSystemRenderMode.Mesh;
            drops.mesh = HomeUrineResources.Mesh("Droplet");
            drops.alignment = ParticleSystemRenderSpace.Velocity;
            var shape = snowField.Particles.sizeOverLifetime;
            shape.enabled = true;
            shape.separateAxes = true;
            shape.x = shape.y = 1f;
            shape.z = 1.5f; // Keep the blizzard's authored diameter and the liquid packet's 3:2 aspect.
            snowField.Particles.gameObject.layer = DreamLayer;
            var wind = AlpineVillageWeatherRules.EvaluateWind(GameWeatherRules.EvaluateCurrentWind(), 0);
            Vector3 drift = wind.Velocity(GameWeatherRules.WindSpeedAtFullStrength);
            snowField.SetWindDrift(new Vector2(drift.x, drift.z));
        }

        private void PositionDreamSnow(Vector3 eye)
        {
            snowEye.position = eye;
            eye.y = set.position.y;
            snowField.transform.position = eye;
        }

        private static BoxCollider CabinShelter(Transform cabin)
        {
            var shelter = cabin.gameObject.AddComponent<BoxCollider>();
            shelter.isTrigger = true;
            shelter.center = new Vector3(0, 1.1f, 0);
            shelter.size = new Vector3(2.12f, 2.38f, 2.4f);
            return shelter;
        }
    }
}
