using UnityEngine;

namespace BarPromenade
{
    // Shared inputs from the solved root. Dynamic clothing uses the same
    // clock as the gait, including hit-stop, teleports and guided approaches.
    internal struct PlayerBodyDynamics
    {
        internal float Lift, Lead, Bank, Hem, Cuff, Collar, HeadPitch;
        internal Vector3 Acceleration;
        private Vector3 previousVelocity;
        private float previousHeadSpeed, previousHeight;
        private bool valid;

        internal void Advance(PlayerMotor motor, float headHeight, float run, float dt)
        {
            if (dt <= 0f) return;
            var path = motor.Prediction;
            var velocity = motor.PlanarVelocity;
            float headSpeed = valid ? Mathf.Clamp((headHeight - previousHeight) / dt, -1.5f, 1.5f) : 0f;
            Vector3 acceleration = valid ? Vector3.ClampMagnitude((velocity - previousVelocity) / dt, 9f) : Vector3.zero;
            Vector3 facing = motor.transform.forward;
            float response = 1f - Mathf.Exp(-11f * dt);
            Acceleration = Vector3.Lerp(Acceleration, acceleration, response);
            float push = Vector3.Dot(Acceleration, facing);
            float yaw = motor.GaitYawRate;
            float lateral = yaw * Mathf.Deg2Rad * velocity.magnitude;
            float anticipatory = motor.InteractionPoseMoveActive ? yaw * .4f : path.Yaw;
            float desiredLead = Mathf.Clamp(anticipatory / 68f, -1f, 1f);
            Lift = Mathf.Lerp(Lift, Mathf.Clamp(path.Lift, 0f, .17f), response);
            Lead = Mathf.Lerp(Lead, desiredLead * 8f, 1f - Mathf.Exp(-16f * dt));
            Bank = Mathf.Lerp(Bank, Mathf.Clamp(-lateral * 1.35f, -7f, 7f), response);
            Hem = Mathf.Lerp(Hem, Mathf.Clamp(-yaw * .019f - lateral * .18f, -3f, 3f), 1f - Mathf.Exp(-8f * dt));
            Cuff = Mathf.Lerp(Cuff, Mathf.Clamp(-push * .31f, -1.8f, 1.8f), response);
            float vertical = Mathf.Clamp((headSpeed - previousHeadSpeed) / dt, -9f, 9f);
            Collar = Mathf.Lerp(Collar, Mathf.Clamp(vertical * .09f - push * .1f, -1f, 1f), response);
            HeadPitch = Mathf.Lerp(HeadPitch, Mathf.Clamp(-headSpeed * (1.6f + run) +
                path.Lift * 9f, -3f, 3f), 1f - Mathf.Exp(-13f * dt));
            previousVelocity = velocity;
            previousHeadSpeed = headSpeed;
            previousHeight = headHeight;
            valid = true;
        }
    }
}
