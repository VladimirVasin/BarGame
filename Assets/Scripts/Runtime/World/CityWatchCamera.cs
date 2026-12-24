using UnityEngine;

namespace BarPromenade
{
    // Mechanical end stops, with one seized head among the moving cameras.
    internal sealed class CityWatchCamera : MonoBehaviour
    {
        private float phase,rate,next;
        private Renderer housing;

        internal void Initialize(int seed)
        {
            phase = seed * .89f;
            rate = .22f + seed % 4 * .036f;
            housing = GetComponentInChildren<MeshRenderer>();
            enabled = seed % 5 != 0;
            Pose();
        }

        private void LateUpdate()
        {
            if (CityPowerGrid.At(transform.position) < .6f || !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused) return;
            phase += Time.deltaTime * rate;
            if (!housing.isVisible || phase < next) return;
            next = phase + rate * .05f;
            Pose();
        }

        private void Pose()
        {
            float yaw = 50f * Mathf.Clamp(Mathf.Sin(phase) * 1.27f,-1f,1f);
            transform.localRotation = Quaternion.Euler(12,yaw,0);
        }
    }
}
