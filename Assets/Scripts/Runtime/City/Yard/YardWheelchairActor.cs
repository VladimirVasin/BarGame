using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Drives the staged Pipeback Roller around the yard circuit. The actor
    /// owns the motion; the prefab stays the passive presentation it was
    /// authored as.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(330)]
    public sealed class YardWheelchairActor : MonoBehaviour
    {
        private YardWheelchairPresentation presentation;
        private YardWheelchairPlan plan;
        private float distance, roll;

        public YardWheelchairPlan Plan => plan;
        public float Distance => distance;
        public bool IsInitialized { get; private set; }

        public void Initialize(
            YardWheelchairPlan circuit,
            YardWheelchairPresentation wheelchairPresentation)
        {
            plan = circuit;
            presentation = wheelchairPresentation;
            distance = roll = 0f;
            IsInitialized = plan.IsPresent && presentation != null;
            if (IsInitialized)
            {
                ApplyPose(0f, true);
            }
        }

        public void Advance(float deltaTime)
        {
            if (!IsInitialized)
            {
                return;
            }

            distance = YardWheelchairMotion.Advance(
                plan,
                distance,
                deltaTime);
            ApplyPose(deltaTime, false);
        }

        private void LateUpdate()
        {
            // Bounded like every other staged NPC's step: a frame hitch
            // must not teleport the chair metres along the ring while
            // its arm animation advances a clamped step.
            Advance(Mathf.Min(Time.deltaTime, 0.1f));
        }

        private void ApplyPose(float deltaTime, bool immediate)
        {
            YardWheelchairPose pose = YardWheelchairMotion.Sample(
                plan,
                distance);
            if (!immediate && deltaTime > 0f)
            {
                roll += Vector3.Distance(transform.position, pose.Position);
                if (roll >= 1.45f)
                {
                    roll = 0f;
                    if (WorldSoundListener.Active && (WorldSoundListener.Active.Ear - pose.Position).sqrMagnitude < 81f)
                        RetroAudio.PlayAt(RetroSfxId.WheelTurn, pose.Position);
                }
            }
            transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            presentation.Advance(
                immediate ? 0f : deltaTime,
                pose,
                distance,
                true);
        }
    }
}
