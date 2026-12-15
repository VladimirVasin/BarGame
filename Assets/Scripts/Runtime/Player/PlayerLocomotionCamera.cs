using UnityEngine;

namespace BarPromenade
{
    // Only offsets the rendered view. Orbit input and the collision probe
    // stay in PlayerCameraFollow, which owns all modal and fixed views.
    internal struct PlayerLocomotionCamera
    {
        internal float Lens, Yaw;
        private float manualOrbit;
        internal void Orbit(Vector2 input, float dt)
        {
            manualOrbit = input.sqrMagnitude > .0001f ? .9f : Mathf.Max(0f, manualOrbit - dt);
        }
        internal void Advance(PlayerMotor motor, float dt)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            float sprint = motor ? Mathf.InverseLerp(2.1f, PlayerLocomotionModel.Run, motor.PlanarVelocity.magnitude) : 0f;
            float lead = motor && manualOrbit <= 0f
                ? Mathf.Clamp(motor.GaitYawRate * .033f, -4f, 4f) : 0f;
            Yaw = Mathf.Lerp(Yaw, lead, 1f - Mathf.Exp(-dt * 7f));
            Lens = Mathf.Lerp(Lens, 2.6f * sprint, 1f - Mathf.Exp(-dt * 5f));
        }
        internal Vector3 Carry(Vector3 displacement) =>
            new Vector3(displacement.x * .76f, displacement.y * .22f, displacement.z * .76f);
    }
}
