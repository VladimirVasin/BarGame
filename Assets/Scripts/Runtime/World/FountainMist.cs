using UnityEngine;

namespace BarPromenade
{
    // The four jets of ParkFountain land on the cardinal axes of the basin.
    internal sealed class FountainMist : MonoBehaviour
    {
        internal Renderer Jets;
        private float next;

        private void LateUpdate()
        {
            if (Time.time < next || !Jets || !Jets.enabled || Jets.forceRenderingOff ||
                !Jets.gameObject.activeInHierarchy || GameTimeScaleRuntime.IsPaused) return;
            next = Time.time + .12f;
            if (!CityContactAir.Near(transform.position, 18f) || CityPowerGrid.At(transform.position) <= 0f) return;
            var wind = GameWeatherRules.EvaluateCurrentWind().Velocity(.55f);
            for (int i = 0; i < 4; ++i)
            {
                Vector3 axis = (i < 2 ? transform.right : transform.forward) * (i % 2 == 0 ? 1 : -1);
                float gust = Mathf.Sin(Time.time * 3.54f + i * 2.4f);
                Vector3 foot = transform.position + axis * 1.94f + Vector3.up * .04f;
                CityContactAir.Mist(foot, wind + axis * (.14f + gust * .13f) + Vector3.up * (.23f + .09f * gust),
                    .16f, .105f + .025f * gust);
            }
        }
    }
}
