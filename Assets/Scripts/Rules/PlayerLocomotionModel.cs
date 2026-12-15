using System;

namespace BarPromenade
{
    // Scaled game seconds. The controller feeds achieved speed back into each
    // step, so acceleration against a wall never becomes stored displacement.
    public struct PlayerLocomotionModel
    {
        public const float Walk = 1.66f, Brisk = 2.33f, Run = 6.2f;
        public const float SprintAcceleration = 4.1f;
        public float Acceleration { get; private set; }

        public float Step(float speed, float target, float seconds, bool backwards = false)
        {
            if (seconds <= 0f) return speed;
            // Keep the first response brisk, but leave room for a short
            // loading step before the first full stride. Braking is independent.
            bool running = target > Walk + .001f;
            float drive = backwards ? 3.2f : running ? SprintAcceleration : 1.96f;
            float driveJerk = backwards ? 24f : running ? 28f : 16f;
            int count = Math.Clamp((int)Math.Ceiling(seconds * 120), 1, 24);
            float h = Math.Min(.2f, seconds) / count;
            for (int i = 0; i < count; i++)
            {
                float gap = target - speed;
                if (Math.Abs(gap) < .0001f) { Acceleration = 0f; return target; }
                bool braking = gap < 0f;
                // The first sprint contact absorbs the extra momentum.
                // Below a run the final step retains the walking response.
                float limit = braking ? 4.6f + .48f * Math.Max(0f, speed - Walk)
                    + 1.3f * Math.Max(0f, speed - 3f) : drive;
                float desired = Math.Sign(gap) * Math.Min(limit, (float)Math.Sqrt(32f * Math.Abs(gap)));
                float jerk = braking ? (speed > 3f ? 56f : 40f) : driveJerk;
                float next = Acceleration + Math.Clamp(desired - Acceleration, -jerk*h, jerk*h);
                float change = (Acceleration+next)*.5f*h;
                Acceleration = next;
                if (gap * change > 0f && Math.Abs(change) >= Math.Abs(gap))
                {
                    Acceleration = 0f;
                    return target;
                }
                speed = Math.Max(0f, speed + change);
            }
            return speed;
        }
    }

    public struct PlayerTurnModel
    {
        public float Velocity { get; private set; }
        private float lastSide;
        public float Step(float error, float speed, float scale, float seconds, bool steerAxis = false)
        {
            if (seconds <= 0f) return 0f;
            float pace = (speed - PlayerLocomotionModel.Walk) / (PlayerLocomotionModel.Run - PlayerLocomotionModel.Walk);
            float cap = speed < .3f ? 120f : 138f - 43f*Math.Clamp(pace,0f,1f);
            cap *= scale;
            // Crossing the wrapped 180-degree seam should not flip an
            // already committed turnaround to the opposite foot.
            if (!steerAxis && Math.Abs(error)>171f && lastSide!=0f) error=lastSide*Math.Abs(error);
            if (Math.Abs(error)>.1f) lastSide=Math.Sign(error);
            int count=Math.Clamp((int)Math.Ceiling(seconds*120),1,24);
            float h=Math.Min(.2f,seconds)/count, angle=0f;
            for (int i=0;i<count;i++)
            {
                float delta=error-angle;
                float desired=steerAxis ? error*cap : Math.Clamp(delta*8f,-cap,cap);
                float next=Velocity+Math.Clamp(desired-Velocity,-675f*h,675f*h);
                angle+=(Velocity+next)*.5f*h;
                Velocity=next;
            }
            return angle;
        }
    }

    public struct PlayerGaitPhase
    {
        public float Cycle { get; private set; }
        public float Advance(float distance, float rotation, float stride, float turnStride, bool pivot)
        {
            float increment=pivot ? Math.Abs(rotation)/Math.Max(45f,turnStride) :
                Math.Abs(distance)/Math.Max(.3f,stride);
            Cycle+=Math.Min(.45f,increment);
            Cycle-=(float)Math.Floor(Cycle);
            return Cycle;
        }
        public void Align(float phase) => Cycle=phase-(float)Math.Floor(phase);
    }
}
