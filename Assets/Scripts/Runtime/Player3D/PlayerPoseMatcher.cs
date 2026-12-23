using UnityEngine;
using Family = BarPromenade.PlayerLocomotionDatabase.Family;
using Track = BarPromenade.PlayerLocomotionDatabase.Track;

namespace BarPromenade
{
    // One decision on a change in intent or a phase boundary, not a search
    // over the entire bank every frame. The entered foot survives interruptions.
    internal sealed class PlayerPoseMatcher
    {
        private readonly PlayerLocomotionDatabase bank;
        private PlayerGaitPhase clock;
        private float time, lockTime, lastSpeed, lastRate, still, lastTarget, entryAngle;
        private bool wasPushed;
        private float phaseCorrection;
        internal Track Current { get; private set; }
        internal float Time01 => time;
        internal float Phase => clock.Cycle;
        internal int Changes { get; private set; }
        internal bool Turning => Current != null && IsTurn(Current.family);
        internal PlayerPoseMatcher(PlayerLocomotionDatabase source) => bank=source;
        private static bool IsTurn(Family family) => family==Family.Pivot || family==Family.Reverse;

        internal void Clear(bool displaced=false)
        {
            Current=null;
            descentTread=null;
            clock=default;
            phaseCorrection=0f;
            lastSpeed=lastRate=lastTarget=lockTime=still=time=entryAngle=0f;
            wasPushed=displaced;
        }

        internal bool OnStairs => Current != null &&
            (Current.family == Family.StairUp || Current.family == Family.StairDown);

        // The mixer interpolates the three paces continuously. Only a
        // change of flight direction needs a new inertial transition.
        internal bool AdvanceStairs(Track track, float distance, float stride, float speed, bool backwards,
            BoxCollider downhill, float treadProgress)
        {
            bool changed = Current?.family != track.family || backwards != stairBackwards;
            if (changed) ++Changes;
            stairBackwards = backwards;
            Current = track;
            lockTime = still = phaseCorrection = lastRate = 0f;
            lastTarget = lastSpeed = speed;
            wasPushed = false;
            if (downhill)
            {
                // A full cycle covers two treads. Enter on the current
                // supporting side and exchange legs only at a new tread.
                bool right = Phase >= .5f;
                if (!changed && descentTread && descentTread != downhill) right = !right;
                clock.Align((right ? .5f : 0f) + .5f * Mathf.Clamp(treadProgress, 0f, .99999f));
            }
            else clock.Advance(distance, 0f, stride, 0f, false);
            descentTread = downhill;
            time = backwards ? Mathf.Repeat(.5f - Phase, 1f) : Phase;
            return changed;
        }

        private bool stairBackwards;
        private BoxCollider descentTread;
        internal bool Descending => descentTread != null;

        internal bool Advance(PlayerMotor motor,float dt,float forward,float speed,float run,float cadence,bool sprint)
        {
            descentTread = null;
            var future=motor.Prediction;
            float rate=motor.GaitYawRate;
            float yaw=motor.InteractionPoseMoveActive ? rate*.55f : future.Yaw;
            float wanted=motor.InteractionPoseMoveActive ? speed : future.TargetSpeed;
            if (!motor.InteractionPoseMoveActive && future.Obstacle < .07f && speed < .08f) wanted=0f;
            float rotation=Mathf.Abs(yaw);
            bool moving=wanted>.03f;
            bool braking=!moving || (future.Obstacle<.46f && speed<lastSpeed);
            bool stopping=braking && (speed>.05f || lastSpeed>.08f);
            bool changeOfMind=moving!=(lastTarget>.03f) || rate*lastRate<-.5f;
            lockTime-=dt;
            bool playing=Current!=null && time<.9999f;
            bool pivot=rotation>18f || Mathf.Abs(rate)>35f;
            // Sample achieved pace across the release edge. Keep that take
            // until interrupted, even as the capsule rolls to a complete stop.
            float entrySpeed=Mathf.Max(lastSpeed,speed);
            bool accelerating=sprint && wanted>2.5f && !motor.InteractionPoseMoveActive;
            // Adjacent keyboard frames still count as pressing W + Shift
            // together, but adding Shift mid-stride must never replay Drive.
            bool gathering=Current?.family==Family.Start && Current.speed>1f && time<.11f;
            bool launch=accelerating && (lastTarget<.03f || gathering) && lastSpeed<.06f && future.Obstacle>.7f;
            bool starting=Current?.family==Family.Start || Current?.family==Family.Launch;
            Family family;
            float pace=speed;
            if (wasPushed && speed<.4f) family=Family.Recover;
            else if (forward<-.06f && !motor.FreeSteering) { family=Family.Travel; pace=-1.4f; }
            else if (playing && Turning && !changeOfMind && pivot && (rotation>10f || speed<.38f))
                family=Current.family;
            else if (rotation>128f && speed>.55f && (!moving || motor.FreeSteering)) family=Family.Reverse;
            else if (pivot && speed<.35f) family=Family.Pivot;
            else if (playing && (Current.family==Family.Stop || Current.family==Family.HardStop ||
                Current.family==Family.Recover) && braking && !changeOfMind) family=Current.family;
            else if (stopping && Current?.family==Family.Rest && !moving) family=Family.Rest;
            else if (stopping && entrySpeed<.4f && starting) { family=Family.Start; pace=.62f; }
            else if (stopping)
            {
                family=entrySpeed>3.6f && future.Obstacle<1.4f ? Family.HardStop : Family.Stop;
                pace=entrySpeed;
            }
            else if (launch) family=Family.Launch;
            else if (playing && Current.family==Family.Launch && accelerating) family=Family.Launch;
            else if (playing && Current.family==Family.Start && !accelerating && (moving || Current.speed<1f)) family=Family.Start;
            else if (speed<.035f && !moving) family=Family.Rest;
            else if (moving && (Current==null || Current.family==Family.Rest ||
                (changeOfMind && lastSpeed<.45f))) { family=Family.Start; pace=wanted; }
            else if (speed<.045f && !moving && !pivot) family=Family.Rest;
            else if (playing && Current.family==Family.Surge && accelerating && speed<PlayerLocomotionModel.Run*.94f) family=Family.Surge;
            else if (playing && Current.family==Family.Ease && wanted<2.5f && speed>1.8f) family=Family.Ease;
            else if (accelerating && speed<PlayerLocomotionModel.Run*.91f && Current?.family!=Family.Run &&
                (lastTarget<2.5f || starting)) family=Family.Surge;
            else if (wanted<2.5f && speed>2.48f && lastSpeed>speed) family=Family.Ease;
            else if (speed>3.05f || run>.69f) family=Family.Run;
            else if (pivot && speed>.62f) family=Family.Arc;
            else family=Family.Travel;

            // Never hold the last frame of a one-shot while still travelling.
            // A matched entry can shorten the usable tail of Surge or Ease.
            if (Current!=null && !playing && !Current.loop && Current.family==family && !Turning)
            {
                family = speed > 3f && moving ? Family.Run :
                    speed > .08f && moving ? Family.Travel : Family.Rest;
                pace = speed;
            }
            wasPushed=false;
            still=family==Family.Rest ? still+dt : 0f;
            bool newFamily=Current==null || family!=Current.family;
            bool adjust=!newFamily && (family==Family.Travel && (pace*Current.speed<0f ||
                Mathf.Abs(pace-Current.speed)>.54f) || family==Family.Arc && (Current.yaw*yaw<0f ||
                Mathf.Abs(yaw-Current.yaw)>36f) || family==Family.Rest && still>3.6f ||
                family==Family.Start && braking && Current.speed>1f && entrySpeed<.4f ||
                Turning && (yaw*entryAngle<0f && rotation>18f || !playing && pivot ||
                    rotation>Mathf.Abs(Current.yaw)+38f && time>.45f));
            bool changed=false;
            if (Current==null || ((newFamily || adjust) && (changeOfMind || lockTime<=0f ||
                family==Family.Launch || family==Family.Reverse || family==Family.Stop || family==Family.HardStop)))
            {
                float angle=family==Family.Recover ? (lastRate<0f ? -12f : 12f) : yaw;
                var track=Select(family,pace,angle,future);
                if (track!=Current || !playing && !track.loop)
                {
                    changed=true;
                    ++Changes;
                    float previousPhase=Phase;
                    bool resting=Current==null || Current.family==Family.Rest;
                    Current=track;
                    entryAngle=angle;
                    lockTime=track.loop ? .145f : .09f;
                    if (family==Family.Rest) still=0f;
                    time=track.loop && family!=Family.Rest ? (pace<0f ? Mathf.Repeat(Phase+.5f,1f) : Phase) : 0f;
                    if (!track.loop && !resting && family!=Family.Launch && family!=Family.Stop)
                    {
                        // Match into the compatible half step of the take.
                        float best=float.PositiveInfinity;
                        for(int i=0;i<track.frames.Length/2;i++)
                        {
                            float cost=Mathf.Abs(Mathf.DeltaAngle(previousPhase*360f,track.frames[i].phase*360f))/360f+
                                i*.013f;
                            if(cost>=best) continue;
                            best=cost;
                            time=i/(float)(track.frames.Length-1);
                        }
                    }
                    // Keep the actual support clock across a resting weight shift.
                    // Close a residual contact mismatch during the incoming step.
                    phaseCorrection = track.loop ? 0f :
                        Mathf.DeltaAngle(Phase*360f,track.At(time).phase*360f)/360f;
                }
            }
            lastRate=rate; lastSpeed=speed; lastTarget=wanted;
            if (Current.loop && Current.family!=Family.Rest)
            {
                float distance=Mathf.Abs(Current.frames[Current.frames.Length-1].distance);
                float direction=Current.speed<0f ? -1f : 1f;
                float advance=speed*dt*(cadence>0f ? Mathf.Clamp(cadence,.65f,1.4f) : 1f);
                float phase=clock.Advance(advance,0f,distance,0f,false);
                time=direction<0f ? Mathf.Repeat(phase+.5f,1f) : phase;
            }
            else
            {
                float before=time;
                float progress=dt/Current.seconds;
                if (Turning)
                    progress=Mathf.Max(.32f*progress,Mathf.Abs(rate)*dt/Mathf.Max(35f,Mathf.Abs(Current.yaw)));
                time=Current.loop ? Mathf.Repeat(time+progress,1f) : Mathf.Min(1f,time+progress);
                if (Current.family!=Family.Rest)
                {
                    float cycles=Turning ? (Mathf.Abs(Current.yaw)>=135 ? 2f :
                        Mathf.Abs(Current.yaw)>=75 ? 1f : .5f) :
                        Current.family==Family.Surge || Current.family==Family.Ease ? 1f : .5f;
                    float travel=(time-before)*cycles;
                    // The second braking step is shorter and slower. Plant the
                    // feet and cue their sounds at the authored contacts.
                    if (Current.family==Family.Stop && Current.speed>3f)
                        travel=Mathf.Repeat(Current.PhaseAt(time)-Current.PhaseAt(before),1f);
                    float offset=Mathf.Clamp(phaseCorrection,-travel*.42f,travel*.42f);
                    phaseCorrection-=offset;
                    clock.Align(Phase+travel+offset);
                }
            }
            return changed;
        }

        private Track Select(Family family,float speed,float angle,PlayerTrajectoryPredictor forecast)
        {
            Track best=null;
            float cost=float.PositiveInfinity;
            int support=Phase<.5f ? 0 : 1;
            bool fromRest=family==Family.Launch || (Current?.family==Family.Rest && family==Family.Start);
            if (fromRest || family==Family.Stop)
                support=Phase<.25f || Phase>=.75f ? 0 : 1;
            float desired=Mathf.Min(PlayerLocomotionModel.Run,(forecast.Near.magnitude+forecast.Step.magnitude+
                forecast.Next.magnitude+forecast.Far.magnitude)/1.95f);
            foreach(var track in bank.tracks)
            {
                if(track.family!=family) continue;
                if ((fromRest || family==Family.Stop) && track.foot!=support) continue;
                if (family==Family.Stop && (speed>=3.05f)!=(track.speed>3f)) continue;
                float price=Mathf.Abs(track.speed-speed)*2.6f+Mathf.Abs(track.yaw-angle)*.041f;
                if (track.foot>=0 && track.foot!=support && !IsTurn(family)) price+=.75f;
                if (family==Family.Rest)
                {
                    int foot=Current==null ? -1 : Current.family==Family.Rest ?
                        (Current.foot==0 ? 1 : 0) : support;
                    price=track.foot==foot ? 0 : 2;
                }
                else if(Current!=null)
                {
                    ref readonly var a=ref Current.At(time);
                    ref readonly var b=ref track.At(track.loop ? Phase : 0f);
                    price+=(a.left-b.left).sqrMagnitude+(a.right-b.right).sqrMagnitude+
                        3f*(a.hip-b.hip).sqrMagnitude+.016f*((a.leftVelocity-b.leftVelocity).sqrMagnitude+
                        (a.rightVelocity-b.rightVelocity).sqrMagnitude+(a.hipVelocity-b.hipVelocity).sqrMagnitude);
                    price+=.18f*Mathf.Abs(Mathf.Abs(track.speed)-desired);
                }
                if(price>=cost) continue;
                cost=price;
                best=track;
            }
            return best;
        }
    }
}
