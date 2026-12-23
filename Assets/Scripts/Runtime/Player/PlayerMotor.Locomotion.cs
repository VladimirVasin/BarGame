using UnityEngine;

namespace BarPromenade
{
    // Reused by steering, contact anticipation and pose selection. Ground samples
    // are bounded by the corridor being entered, independent of the camera.
    internal struct PlayerTrajectoryPredictor
    {
        // Cover the full stopping envelope used by the speed clamp below.
        internal const float BrakeFactor = 8.8f;
        internal const float ProbeDistance = PlayerLocomotionModel.Run * PlayerLocomotionModel.Run / BrakeFactor + .1f;
        internal Vector3 Near, Step, Next, Far;
        internal float Obstacle, Lift, Yaw, TargetSpeed;
        internal BoxCollider ApproachingTread;
        private float untilProbe;
        private Vector3 lastHeading, origin;
        internal void Predict(Transform root, Vector3 velocity, Vector3 desired, float yaw, float dt,
            bool passing = false, bool approachStairs = false)
        {
            Yaw = yaw;
            TargetSpeed = desired.magnitude;
            var heading = TargetSpeed > .001f ? desired / TargetSpeed : root.forward;
            if ((untilProbe -= dt) <= 0f || Vector3.Dot(lastHeading,heading)<.94f ||
                (origin-root.position).sqrMagnitude>.04f)
            {
                untilProbe=.066f;
                origin=root.position;
                lastHeading=heading;
                Obstacle=float.PositiveInfinity;
                Lift=0f;
                ApproachingTread = null;
                if (approachStairs && TargetSpeed > .01f)
                {
                    // Sample within braking distance on the existing trajectory
                    // tick, before a running capsule crosses the first nosing.
                    float lead = Mathf.Clamp(velocity.sqrMagnitude / 14f + .16f, .32f, 2.6f);
                    StairWalkableSurface.TryTread(origin + heading * lead, out ApproachingTread, .6f * lead);
                }
                if (TargetSpeed>.01f || velocity.sqrMagnitude>.04f)
                {
                    if (Physics.SphereCast(origin+Vector3.up*.84f,.255f,heading,out var hit,ProbeDistance,
                        Physics.DefaultRaycastLayers & (passing ? CityPedestrianCollision.NonPedestrianMask : ~0),
                        QueryTriggerInteraction.Ignore) &&
                        !hit.transform.IsChildOf(root) && hit.normal.y<.55f)
                        Obstacle=Mathf.Max(0f,hit.distance-.065f);
                    Vector3 ahead=origin+heading*Mathf.Clamp(velocity.magnitude*.23f,.24f,.52f);
                    if (Physics.Raycast(ahead+Vector3.up*.46f,Vector3.down,out var ground,.98f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !ground.transform.IsChildOf(root))
                        Lift=Mathf.Clamp(ground.point.y-origin.y+PlayerFactory.GroundedRootOffset,-.26f,.26f);
                }
            }
            Near=Forecast(velocity,desired,.15f,Obstacle);
            Step=Forecast(velocity,desired,.30f,Obstacle);
            Next=Forecast(velocity,desired,.60f,Obstacle);
            Far=Forecast(velocity,desired,.90f,Obstacle);
        }

        private static Vector3 Forecast(Vector3 v,Vector3 desired,float t,float limit)
        {
            // Integral of a damped velocity approach. The prediction has no
            // authority over the physics controller or its actual collision.
            Vector3 path=desired*t+(v-desired)*(.28f*(1f-Mathf.Exp(-t/.28f)));
            return Vector3.ClampMagnitude(path,limit);
        }
    }

    public sealed partial class PlayerMotor
    {
        private PlayerCameraFollow movementCamera;
        private PlayerLocomotionModel speedModel;
        private BoxCollider stairTread;
        internal BoxCollider StairTread => stairTread;
        internal float StairSpeedScale => speedMultiplier * ownedMoveScale;
        private PlayerTurnModel turnModel;
        private PlayerTrajectoryPredictor trajectory;
        private Vector3 heldBasis;
        private bool heldFixed, steering, newGait;
        private float guideSpeed, guideYaw;
        internal PlayerTrajectoryPredictor Prediction => trajectory;
        internal float GaitYawRate => interactionPoseMoveActive ? guideYaw : turnModel.Velocity;
        internal bool UsesStreetGait => newGait || (movementCamera && interactionPoseMoveActive);
        internal bool FreeSteering => steering;
        public bool CameraRelativeWalking { get; set; }
        private float heldTurn;

        internal void BindWalkingCamera(PlayerCameraFollow view)
        {
            movementCamera = view;
            if (presentation is Player3DCharacterPresentation body) body.BindStreetMotion(this);
            heldFixed = false;
        }

        private void ResetSteering()
        {
            speedModel=default;
            stairTread=null;
            turnModel=default;
            trajectory=default;
            heldFixed=steering=newGait=false;
            heldTurn=guideSpeed=guideYaw=0f;
        }

        private Vector3 ViewDirection(Vector2 keys)
        {
            if (keys.sqrMagnitude<.0001f)
            {
                heldFixed=false;
                return Vector3.zero;
            }
            var view=movementCamera.Camera.transform;
            if (!movementCamera.FixedPoseActive)
            {
                heldFixed=false;
                return Quaternion.AngleAxis(movementCamera.WalkingYaw, Vector3.up) *
                    Vector3.ClampMagnitude(new Vector3(keys.x, 0f, keys.y), 1f);
            }
            // An uninterrupted press crosses a fixed camera cut in world space.
            if (!heldFixed)
            {
                heldBasis=PlayerDirectionalInput.ToWorldPlanar(Vector2.up,view,transform);
                heldFixed=true;
            }
            return Vector3.ClampMagnitude(heldBasis*keys.y+Vector3.Cross(Vector3.up,heldBasis)*keys.x,1f);
        }

        private Vector3 FreeMovement(Vector2 keys, Vector3 inputHeading, bool sprint,
            float dt, out float yaw, out float turn)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            float speed=momentumVelocity.magnitude;
            float error=steering && inputHeading.sqrMagnitude>.001f ?
                Vector3.SignedAngle(transform.forward,inputHeading,Vector3.up) : 0f;
            yaw=turnModel.Step(steering ? error : keys.x,speed,
                speedMultiplier*balanceYawScale*ownedTurnScale,dt,!steering);
            transform.Rotate(0f,yaw,0f);
            turn=Mathf.Clamp(turnModel.Velocity/120f,-1f,1f);
            if (!steering)
            {
                if (heldTurn * keys.x < 0f || Mathf.Abs(keys.x) < .01f) heldTurn = 0f;
                heldTurn = Mathf.Clamp(heldTurn + keys.x * dt, -1.65f, 1.65f);
            }
            float amplitude=steering ? inputHeading.magnitude : keys.y;
            float top=sprint ? Mathf.Lerp(PlayerLocomotionModel.Walk,PlayerLocomotionModel.Run,GameSessionState.Hangover.SprintFraction) :
                PlayerLocomotionModel.Walk;
            float goal=amplitude*SnowSpeed(amplitude<0f ? BackwardMoveSpeed : top,amplitude<0f)*
                speedMultiplier*ownedMoveScale;
            // Redirect weight before accelerating out of a hairpin. A short
            // correction stays on the existing arc.
            float bend=Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(24f,107f,Mathf.Abs(error)));
            if (steering) goal*=bend;
            Vector3 heading=Quaternion.AngleAxis(balanceHeadingWeaveDegrees,Vector3.up)*transform.forward;
            Vector3 travel = amplitude < 0f ? -heading : heading;
            var pace = new StairPace(stairTread, travel);
            if (pace.Active)
                goal = StairGoal(pace, amplitude, sprint) * (steering ? bend : 1f);
            var target=heading*goal;
            float turnIntent = steering ? error : Mathf.Sign(keys.x) *
                Mathf.Min(180f, Mathf.Abs(heldTurn) * 120f + Mathf.Abs(keys.x) * 32f);
            bool anticipate = !stairTread && IsGrounded && SnowBlend <= 0f;
            trajectory.Predict(transform,momentumVelocity,target,turnIntent,dt,Passing.Street != null, anticipate);
            if (anticipate && trajectory.ApproachingTread)
            {
                var entry = new StairPace(trajectory.ApproachingTread, travel);
                if (entry.Active)
                    target = Vector3.ClampMagnitude(target, Mathf.Abs(StairGoal(entry, amplitude, sprint)));
            }
            if (trajectory.Obstacle<PlayerTrajectoryPredictor.ProbeDistance && target.sqrMagnitude>.01f)
            {
                // Leave the final approach to the capsule. It can still slide along walls.
                float safe=Mathf.Sqrt(PlayerTrajectoryPredictor.BrakeFactor*trajectory.Obstacle);
                target=Vector3.ClampMagnitude(target,Mathf.Max(.2f,safe));
            }
            return target;
        }

        private float StairGoal(StairPace pace, float amplitude, bool sprint)
        {
            float limit = amplitude < 0f ? .74f * pace.WalkSpeed :
                Mathf.Lerp(pace.WalkSpeed, pace.RunSpeed, sprint ? GameSessionState.Hangover.SprintFraction : 0f);
            return amplitude * limit * StairSpeedScale;
        }

        private Vector3 StepMomentum(Vector3 current, Vector3 desired, float dt)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            bool reversing=Vector3.Dot(current,desired)<0f;
            float before=current.magnitude;
            float next=speedModel.Step(before,reversing ? 0f : desired.magnitude,dt,
                !steering && Vector3.Dot(desired,transform.forward)<0f);
            if(next<.00005f) return Vector3.zero;
            Vector3 direction=before>.0001f ? current/before : desired.normalized;
            if(!reversing && desired.sqrMagnitude>.001f)
            {
                float maxYaw=Mathf.Lerp(215f,117f,Mathf.InverseLerp(1.6f,PlayerLocomotionModel.Run,before));
                direction=Vector3.RotateTowards(direction,desired.normalized,maxYaw*Mathf.Deg2Rad*dt,0f);
            }
            return direction*next;
        }
    }
}
