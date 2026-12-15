using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPedestrianActor
    {
        private CityAmbientWalking footways;
        private CityFootwayTrip footTrip;
        private int FootwayGoal => MotionState == CityPedestrianMotionState.ApproachingStop
            ? StopWaitNodeIndex : MotionState == CityPedestrianMotionState.ApproachingBench
                ? benchNodeIndex : ResidentDestinationNode;

        internal void ConfigureFootways(CityAmbientWalking movement) => footways = movement;

        // A hero walking off a zebra can be stopped by the yielding capsule.
        // Once both have stalled, current player velocity no longer describes the encounter.
        internal bool StalledWhilePassing => footways != null && IsYielding && blockedTime >= .4f;

        private bool TryRecoverFootway()
        {
            if (previousNodeIndex < 0 || targetNodeIndex < 0 || previousNodeIndex == targetNodeIndex ||
                incomingLinkKind == CityPedestrianLinkKind.Crosswalk) return false;
            // Keep the existing jam escape if a passing lane or bay failed.
            // A person occupying the lane is no reason to blacklist a public link.
            if (IsYielding || IsPassingRetreat || HasPassingRequest) return false;
            int blocked = -1;
            foreach (int i in plan.GetLinkIndices(previousNodeIndex))
                if (plan.Links[i].Other(previousNodeIndex) == targetNodeIndex) { blocked = i; break; }
            if (blocked < 0) return false;
            footTrip ??= new CityFootwayTrip(footways.NodeCount);
            if (!presentation.HasStreetWheels &&
                incomingLinkKind is CityPedestrianLinkKind.Sidewalk or CityPedestrianLinkKind.Turn)
            {
                if (!footways.Detours.Available) return true;
                Vector3 target = plan.Nodes[targetNodeIndex].Position;
                var link = plan.Links[blocked];
                if (link.Path != null)
                {
                    bool forward = targetNodeIndex == link.SecondNodeIndex;
                    float along = link.Path.Project(new Vector2(Position.x, Position.z)).DistanceAlong;
                    float next = Mathf.Clamp(along + (forward ? 3f : -3f), 0, link.Path.Length);
                    var point = link.Path.SampleDistance(next).Position;
                    target = new Vector3(point.x, link.PathHeightSampler?.Invoke(point) ??
                        Mathf.Lerp(plan.Nodes[link.FirstNodeIndex].Position.y,
                            plan.Nodes[link.SecondNodeIndex].Position.y, next / link.Path.Length), point.y);
                }
                else target = Vector3.MoveTowards(Position, target, 3f);
                if (footways.Detours.Find(footTrip.Bypass, Position, target, agentRadius, true))
                {
                    blockedTime = lateralOffset = 0;
                    DetourCount++;
                    return true;
                }
            }
            if (FootwayGoal >= 0 && FootwayGoal != previousNodeIndex)
            {
                footTrip.Avoid(blocked);
                if (!footways.Router.Find(footTrip, previousNodeIndex, blocked, false, presentation.StreetCargo,
                    randomState, FootwayGoal, resident: true))
                {
                    // A single access may be temporarily occupied. Keep the
                    // appointment and retry from here instead of pacing its length.
                    blockedTime = 0;
                    return true;
                }
            }
            return false;
        }

        private bool FollowBypass(float delta)
        {
            var path = footTrip.Bypass;
            Vector3 from = Position;
            Vector3 desired = Vector3.MoveTowards(from, path.Target, speed * requestedSpeedScale * delta);
            if (footways.Detours.Step(from, desired, agentRadius, true, out Vector3 feet))
            {
                if (CollisionEnabled) characterController.Move(feet - from);
                else transform.position = feet;
                LastDisplacement = Position - from;
                var facing = Vector3.ProjectOnPlane(LastDisplacement, Vector3.up);
                if ((Position - path.Target).sqrMagnitude < .025f * .025f ||
                    Vector3.ProjectOnPlane(Position - path.Target, Vector3.up).sqrMagnitude < .0004f)
                    path.Count--;
                if (facing.sqrMagnitude > .000001f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(facing),
                        TurnSpeedDegrees * delta);
                    path.Stalled = 0f;
                    return true;
                }
            }
            if ((path.Stalled += delta) > 1f) path.Clear();
            return false;
        }
    }
}
