using System;

namespace BarPromenade
{
    // Scaled game seconds. The controller feeds achieved speed back into each
    // step, so acceleration against a wall never becomes stored displacement.
    public struct PlayerLocomotionModel
    {
        public const float Walk = 1.66f, Brisk = 2.33f, Run = 4.2f;
        public float Acceleration { get; private set; }

        public float Step(float speed, float target, float seconds)
        {
            if (seconds <= 0f) return speed;
            int count = Math.Clamp((int)Math.Ceiling(seconds * 120), 1, 24);
            float h = Math.Min(.2f, seconds) / count;
            for (int i = 0; i < count; i++)
            {
                float gap = target - speed;
                if (Math.Abs(gap) < .0001f) { Acceleration = 0f; return target; }
                bool braking = gap < 0f;
                float limit = braking ? 4.6f + .48f * Math.Max(0f, speed - Walk) :
                    target > Walk ? 6.3f : 3.2f;
                float desired = Math.Sign(gap) * Math.Min(limit, (float)Math.Sqrt(32f * Math.Abs(gap)));
                float jerk = braking ? 40f : target > Walk ? 36f : 24f;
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
            float cap = speed < .3f ? 120f : 138f - 43f*Math.Clamp((speed-1.66f)/2.54f,0f,1f);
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
