using System;

namespace BarPromenade
{
    public enum StreetTemperament { Cautious, Confident, Distracted, Hurried, Reserved, Irritable }

    /// <summary>Metres and metres/second in the walker's route frame, right positive.
    /// Only the current pass is remembered. No narrative state or perception effects.</summary>
    public struct StreetEncounter
    {
        private float elapsed, clearTime, hesitate, previousSide, glanceEnd, blink;
        private bool noticed, crossed, turning;
        private int side;
        public bool Looking { get; private set; }
        public float Margin { get; private set; }
        public float Brake { get; private set; }
        public float Turn { get; private set; }
        public float Lean { get; private set; }
        public int PassingSide => side;
        public bool Hesitating => hesitate > 0f;
        public bool Flinching => blink > 0f;

        public void Advance(float dt, StreetTemperament manner, float phase, float forward, float lateral,
            float approach, float across, float clearance, float noticeBias, float roomBias, bool fallen)
        {
            if (dt <= 0f) return;
            float time = manner switch
            {
                StreetTemperament.Cautious => 1.15f,
                StreetTemperament.Confident => .63f,
                StreetTemperament.Distracted => .45f,
                StreetTemperament.Hurried => .95f,
                StreetTemperament.Reserved => 1f,
                _ => .72f
            };
            float space = manner switch
            {
                StreetTemperament.Cautious => .24f,
                StreetTemperament.Reserved => .18f,
                StreetTemperament.Hurried => .11f,
                StreetTemperament.Confident => .04f,
                _ => .08f
            };
            float horizon = time + noticeBias + .12f * phase;
            float speed2 = approach * approach + across * across;
            float closing = forward * approach - lateral * across;
            float t = speed2 > .01f ? Math.Clamp(closing / speed2, 0f, horizon) : 0f;
            float x = lateral + across * t;
            float z = forward - approach * t;
            float gap = clearance + space + roomBias;
            float distance2 = forward * forward + lateral * lateral;
            bool abreast = Math.Abs(forward) < clearance && Math.Abs(lateral) < gap + .22f;
            bool conflict = abreast || (closing > 0f && Math.Abs(x) < gap + .12f &&
                Math.Abs(z) < clearance + .18f);
            bool ahead = forward > .26f * (float)Math.Sqrt(distance2);
            bool overtaking = forward < 0f && approach < -.35f && conflict;
            if (!noticed && ((ahead && distance2 < 10f) || conflict))
            {
                noticed = true;
                glanceEnd = (manner == StreetTemperament.Reserved ? .25f : .56f) + .26f * phase;
            }
            if (noticed) elapsed += dt;
            Looking = noticed && (ahead || abreast || overtaking) &&
                elapsed >= (conflict ? .02f : .08f + phase * .18f) && elapsed < glanceEnd;

            blink = Math.Max(0f, blink - dt);
            hesitate = Math.Max(0f, hesitate - dt);
            if (conflict)
            {
                clearTime = 0f;
                if (side == 0)
                {
                    side = Math.Abs(x) < .06f ? (phase < .22f ? -1 : 1) : x > 0f ? -1 : 1;
                    previousSide = lateral;
                    if (!fallen && (approach > 3f || Math.Abs(across) > 2f)) blink = .11f;
                    if (elapsed > glanceEnd) glanceEnd = elapsed + .24f;
                }
                // One false start when both choose the same shoulder. Never
                // alternate sides each frame or step across a passing body.
                if (!crossed && forward > clearance && forward < 1.85f &&
                    side * (lateral - previousSide) > .22f && side * across > .26f)
                {
                    hesitate = .16f + .1f * phase;
                    crossed = true;
                    side = -side;
                }
                turning = true;
            }
            else
            {
                clearTime += dt;
                if (clearTime > .24f) { side = 0; turning = false; }
            }

            float tight = Math.Clamp((gap + .68f - (float)Math.Sqrt(distance2)) / .73f, 0f, 1f);
            bool sudden = Math.Abs(across) > .85f || approach > 3f || fallen;
            float strength = manner == StreetTemperament.Irritable ? 1.26f :
                manner == StreetTemperament.Distracted ? 1.14f : 1f;
            float slow = manner == StreetTemperament.Hurried ? .52f : 1f;
            float urgency = conflict && !overtaking && forward > .05f
                ? Math.Max(tight, sudden ? .74f : .24f) : 0f;
            float brake = Hesitating ? .95f : urgency * (sudden ? .81f : .46f) * slow;
            Brake = Move(Brake, brake, dt * (brake > Brake ? 6f : 3f));
            Margin = turning ? space + roomBias : 0f;
            Turn = turning ? side * strength * (5f + 15f * tight) : 0f;
            Lean = turning ? side * (.28f + .72f * tight) : 0f;
        }

        private static float Move(float a, float b, float step) =>
            a < b ? Math.Min(a + step, b) : Math.Max(a - step, b);
    }
}
