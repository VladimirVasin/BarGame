using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // One session value for all views of the same actor, including the mirror.
    // X fabric, Y exposed hair and skin, Z leather, W transferable sole water.
    internal static class HeroRain
    {
        private static readonly int Film = Shader.PropertyToID("_HeroRainFilm");
        internal static Vector4 State { get; private set; }

        internal static void Set(Vector4 next)
        {
            State = next;
            Shader.SetGlobalVector(Film, next);
        }

        internal static void Advance(float rain, float dt)
        {
            if (dt <= 0 || rain <= 0 && State == Vector4.zero) return;
            float load = Mathf.Clamp01(rain * 1.45f);
            Vector4 v = State;
            v.x = Mathf.MoveTowards(v.x, load, dt * (load > v.x ? .105f : .018f));
            v.y = Mathf.MoveTowards(v.y, load, dt * (load > v.y ? .26f : .043f));
            v.z = Mathf.MoveTowards(v.z, Mathf.Sqrt(load), dt * (load > v.z * v.z ? .33f : .026f));
            v.w = Mathf.MoveTowards(v.w, Mathf.Sqrt(load), dt * (load > v.w * v.w ? .68f : .044f));
            if (!State.Equals(v)) Set(v);
        }

        internal static void Transfer()
        {
            Vector4 v = State;
            v.w = v.w > .09f ? v.w * .65f : 0f;
            Set(v);
        }
    }

    public sealed partial class PlayerMotor
    {
        private CityRainField streetRain;
        private CityShelterFootprints entryPrints;
        private bool receivesEntryPrints;
        private float roofTimer;
        private bool covered;

        internal void BindStreetRain(CityRainField rain) => streetRain = rain;

        internal void BindEntryFloor(string sceneName)
        {
            receivesEntryPrints = sceneName is SceneIds.BarInterior or SceneIds.SupermarketInterior
                or SceneIds.StairwellInterior;
        }

        // The coat stays wet under a roof. Posture follows the rain hitting
        // the actor now, using the same shelter and overhead checks.
        private float UpdateRain()
        {
            if ((!streetRain && HeroRain.State == Vector4.zero) || Time.deltaTime <= 0 ||
                GameTimeScaleRuntime.IsPaused || gameObject.scene != SceneManager.GetActiveScene()) return 0f;
            float rain = 0;
            if (streetRain && !streetRain.IsSheltered)
            {
                roofTimer -= Time.deltaTime;
                if (roofTimer <= 0)
                {
                    roofTimer = .18f;
                    covered = Physics.Raycast(transform.position + Vector3.up * 1.82f, Vector3.up, 9f,
                        CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore);
                }
                if (!covered) rain = streetRain.Intensity;
            }
            HeroRain.Advance(rain, Mathf.Min(Time.deltaTime, .1f));
            return rain;
        }

        private bool CarriesWater => HeroRain.State.w > .052f &&
            (receivesEntryPrints || streetRain && RidgeCoveredWalk.Contains(transform.position)) &&
            gameObject.scene == SceneManager.GetActiveScene();

        internal void LeavePrint(Vector3 sole, bool left)
        {
            if (!CarriesWater) return;
            if (!Physics.Raycast(sole + Vector3.up * .17f, Vector3.down, out var hit, .36f,
                FootProbeSurface.ProbeMask & CityPedestrianCollision.NonPedestrianMask,
                QueryTriggerInteraction.Ignore) || hit.normal.y < .85f) return;
            if (!entryPrints) entryPrints = CityShelterFootprints.CreateEntry();
            entryPrints.Stamp(hit.point, hit.normal, transform.forward, left, HeroRain.State.w);
            if (receivesEntryPrints && HeroRain.State.w > .23f)
                LocalAir.Scatter(hit.point + hit.normal * .022f, hit.normal * .43f - PlanarVelocity * .095f,
                    LocalAir.Water, 4, .022f, .32f, .12f);
            HeroRain.Transfer();
        }
    }
}
