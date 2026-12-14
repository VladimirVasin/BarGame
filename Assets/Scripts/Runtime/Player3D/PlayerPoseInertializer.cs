using UnityEngine;

namespace BarPromenade
{
    // Inertial offsets in parent space. Carry the derivative of the displayed
    // rotation across an interrupted transition. Solve before world foot IK,
    // so it never smooths a planted boot off a tread or a palm off a prop.
    internal sealed class PlayerPoseInertializer
    {
        internal struct Joint
        {
            internal Transform Bone;
            internal float Duration;
            internal Quaternion rotation, input;
            internal Vector3 velocity, offset, speed;
            internal Joint(Transform bone, float seconds)
            {
                this=default;
                Bone=bone;
                Duration=seconds;
            }
        }

        private readonly Joint[] joints;
        private Vector3 position, velocity, raw, offset, speed;
        private float age;
        private bool ready, estimating;
        internal PlayerPoseInertializer(params Joint[] targets) => joints=targets;
        internal void Clear() => ready=estimating=false;

        private static Vector3 Log(Quaternion q)
        {
            float sign=q.w<0f ? -1f : 1f;
            var axis=new Vector3(q.x,q.y,q.z)*sign;
            float m=axis.magnitude;
            return axis*(m<.0001f ? 2f : 2f*Mathf.Atan2(m,Mathf.Abs(q.w))/m);
        }

        private static Quaternion Exp(Vector3 v)
        {
            float m=v.magnitude;
            return m<.000001f ? Quaternion.identity : Quaternion.AngleAxis(m*Mathf.Rad2Deg,v/m);
        }

        private static Vector3 Residual(float age, float duration, Vector3 offset, Vector3 velocity)
        {
            float t=Mathf.Clamp01(age/duration);
            return ((1f+2f*t)*offset+t*duration*velocity)*((1f-t)*(1f-t));
        }

        internal void Apply(bool change,float dt)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            if (dt<=0f)
            {
                if (ready)
                {
                    foreach (var joint in joints)
                        if (joint.Bone) joint.Bone.localRotation=joint.rotation;
                    joints[0].Bone.localPosition=position;
                }
                return;
            }
            if (!ready || dt>.20f)
            {
                for(int i=0;i<joints.Length;i++)
                {
                    ref var joint=ref joints[i];
                    if (!joint.Bone) continue;
                    joint.rotation=joint.Bone.localRotation;
                    joint.velocity=Vector3.zero;
                }
                velocity=Vector3.zero;
                position=joints[0].Bone.localPosition;
                ready=true;
                age=1f;
                estimating=false;
                return;
            }
            age=change ? 0f : age+dt;
            for(int i=0;i<joints.Length;i++)
            {
                ref var j=ref joints[i];
                if(!j.Bone) continue;
                var next=j.Bone.localRotation;
                if(change)
                {
                    j.input=next;
                    j.offset=Log(j.rotation*Quaternion.Inverse(next));
                    j.speed=j.velocity;
                    // Extrapolate through the first sample. On the next one
                    // subtract the actual incoming clip derivative once.
                    next=Exp(j.velocity*dt)*j.rotation;
                    j.offset=Log(next*Quaternion.Inverse(j.input));
                }
                else if(age<j.Duration)
                {
                    if(estimating)
                        j.speed=Vector3.ClampMagnitude(j.speed-Log(next*Quaternion.Inverse(j.input))/dt,10f);
                    next=Exp(Residual(age,j.Duration,j.offset,j.speed))*next;
                }
                j.velocity=Vector3.ClampMagnitude(Log(next*Quaternion.Inverse(j.rotation))/dt,10f);
                j.rotation=next;
                if(age<j.Duration) j.Bone.localRotation=next;
            }
            var pelvis=joints[0].Bone;
            Vector3 target=pelvis.localPosition;
            float units=1f/Mathf.Max(.001f,Mathf.Abs(pelvis.parent.lossyScale.x));
            if(change)
            {
                raw=target;
                speed=velocity;
                target=position+velocity*dt;
                offset=target-raw;
            }
            else if(age<.19f)
            {
                if(estimating) speed=Vector3.ClampMagnitude(speed-(target-raw)/dt,1.4f*units);
                target+=Residual(age,.19f,offset,speed);
            }
            // A single short low pass on the pelvis smooths the 24 Hz source
            // between authored keys. Limit lag in metres so the planted leg
            // can still reach. Do not filter the already continued first key.
            if (!change)
                target+=Vector3.ClampMagnitude((position-target)*Mathf.Exp(-dt*42f), .019f*units);
            velocity=Vector3.ClampMagnitude((target-position)/dt,units*1.15f);
            position=target;
            pelvis.localPosition=target;
            estimating=change;
        }
    }
}
