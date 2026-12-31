using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    internal enum NewYearStep
    {
        Still,
        // The bank is in bake-new-year-dances.py order. From SidePush through
        // LowRock each phrase has a short tail instead of a looping seam.
        Kick, Groove, Swing, Travel, Solo, Twist, StarJump, SideSlide,
        SidePush, HighSteps, BreakOut, Windmill, CrossStep, Slouch, ShoulderRoll, LowRock,
        Disco, Cheer, March, Round, RunningMan, PopLock, Automaton, Moonwalk
    }

    // Only the IK targets are baked. A hand holding a glass or gripping the lens
    // always overrides the corresponding wrist, even during a turn.
    internal sealed class NewYearDance
    {
        internal const int Markers = 11;
        private readonly Vector3[][] clips = new Vector3[(int)NewYearStep.LowRock][];
        private readonly Vector3[] outgoing = new Vector3[Markers];

        internal NewYearDance()
        {
            var file = Resources.Load<TextAsset>("NewYearSteps");
            using var input = new BinaryReader(new MemoryStream(file.bytes, false));
            if (input.ReadUInt32()!=0x3230594e) throw new InvalidDataException(file.name);
            for (int i=0; i<clips.Length; ++i)
            {
                int count=input.ReadInt32();
                if (count is <= 0 or > 768) throw new InvalidDataException(file.name);
                var keys = clips[i] = new Vector3[Markers * count];
                for (int j=0;j<keys.Length;++j)
                    keys[j] = new Vector3(input.ReadInt16(),input.ReadInt16(),input.ReadInt16())*.0001f;
            }
            if (input.BaseStream.Position!=input.BaseStream.Length) throw new InvalidDataException(file.name);
        }

        internal void Sample(in NewYearBlocking p, Vector3[] pose)
        {
            SampleStep(p.Step,p.Beat,pose);
            if (p.FromWeight<=0) return;
            SampleStep(p.FromStep,p.FromBeat,outgoing);
            for (int j=0; j<Markers; ++j)
                pose[j]=Vector3.Lerp(pose[j],outgoing[j],p.FromWeight);
            Ground(pose);
        }

        // A heel lift in the source rig raises the ankle. Keep a boot on
        // the floor even when two incoming and outgoing supports disagree.
        private static void Ground(Vector3[] pose)
        {
            float floor=Min(pose[5].y,pose[9].y);
            pose[5].y-=floor;
            pose[9].y-=floor;
        }

        private void SampleStep(NewYearStep step, float beat, Vector3[] pose)
        {
            int clip = (int)step-1;
            if (clip >= 0 && clip < clips.Length)
            {
                var keys = clips[clip];
                int count=keys.Length/Markers;
                bool phrase=(int)step>=(int)NewYearStep.SidePush;
                float offset = phrase ? Clamp(beat*12,0,count-1) : Repeat(beat*12,count);
                int start = FloorToInt(offset)%count*Markers;
                int end = (start+Markers)%keys.Length;
                for (int j=0; j<Markers; ++j)
                    pose[j] = Vector3.Lerp(keys[start+j],keys[end+j],offset-Floor(offset));
                if ((int)step>=(int)NewYearStep.Twist) Ground(pose);
                return;
            }
            if (step is NewYearStep.Automaton or NewYearStep.PopLock)
            {
                Lock(step,beat,pose);
                return;
            }
            if (step is NewYearStep.RunningMan or NewYearStep.Moonwalk)
            {
                Slide(step,beat,pose);
                return;
            }
            float phase = PI*beat;
            float side = Sin(phase*.5f);
            float push = Cos(phase);
            bool round = step == NewYearStep.Round;
            pose[0] = new Vector3(.092f*side,-.04f*(1+Cos(phase*2)),.03f*push);
            pose[1] = new Vector3(-.2f*side,1,.12f);
            pose[2] = new Vector3(1,.11f*side,.26f*push);
            for (int s=0; s<2; ++s)
            {
                float sign = 2*s-1;
                float up = Max(0,sign*Sin(phase));
                int j = 3+4*s;
                pose[j] = step switch
                {
                    NewYearStep.Disco => new Vector3(sign*(.48f+.27f*push),sign*.67f*side+.16f,.32f),
                    NewYearStep.Cheer => new Vector3(sign*.44f+.22f*side,.71f+.18f*push,.2f),
                    NewYearStep.Round => new Vector3(sign*.85f,.12f*push,.32f),
                    _ => new Vector3(sign*.26f,sign*.5f*push-.17f,.67f)
                };
                pose[j+1] = new Vector3(sign*.4f,-.35f,-.16f);
                pose[j+2] = new Vector3(sign*.15f+.068f*side*up,
                    (round ? .11f : .16f)*up,.17f*up);
                pose[j+3] = new Vector3(sign*.09f,-.37f,.21f);
            }
        }

        // Only the foreman freezes between hits. Yulia rolls through
        // the shoulder accents, letting the wrists follow half a beat later.
        private static void Lock(NewYearStep step,float beat,Vector3[] pose)
        {
            bool robot=step==NewYearStep.Automaton;
            float tick=robot ? Floor(beat)+SmoothStep(0,1,Repeat(beat,1)*3.2f) : beat;
            float turn=Sin(.5f*PI*tick), hit=Cos(.5f*PI*tick);
            float roll=robot ? 0 : .19f*turn;
            pose[0]=new Vector3(.074f*turn,-.065f-.047f*hit,0);
            pose[1]=new Vector3(-roll,1,robot ? .06f : .14f*hit);
            pose[2]=new Vector3(1,roll,.42f*turn);
            for (int s=0;s<2;++s)
            {
                int j=3+4*s;
                float sign=2*s-1;
                float lift=sign*(robot ? hit : Sin(.5f*PI*(beat-.5f)));
                pose[j]=robot
                    ? new Vector3(sign*(.41f+.08f*turn),.47f*lift,.49f)
                    : new Vector3(sign*(.48f+.31f*lift),.19f+.55f*lift,.4f+.17f*hit);
                pose[j+1]=new Vector3(sign*.53f,robot ? 0 : -.38f+.24f*lift,-.08f);
                pose[j+2]=new Vector3(sign*.176f,0,.055f*sign);
                pose[j+3]=new Vector3(sign*.12f,-.36f,.27f);
            }
        }

        internal const float GlideStride=.22f;
        internal static float Toe(float beat,int side)
        {
            float t=Repeat(beat+side,2);
            return 27*NewYearCut.Smooth(0,.15f,t)*(1-NewYearCut.Smooth(.85f,1,t));
        }

        private static void Slide(NewYearStep step,float beat,Vector3[] pose)
        {
            bool glide=step==NewYearStep.Moonwalk;
            float pump=Sin(PI*beat);
            pose[0]=new Vector3(-.061f*pump,-.072f+(glide ? 0 : .042f*Cos(2*PI*beat)),0);
            pose[1]=new Vector3(.08f*pump,1,glide ? .08f : .23f);
            pose[2]=new Vector3(1,0,.36f*pump);
            for(int s=0;s<2;++s)
            {
                int j=3+4*s;
                float sign=2*s-1, drive=sign*pump;
                pose[j]=new Vector3(.27f*sign,-.41f+.25f*drive,.26f+.5f*drive);
                pose[j+1]=new Vector3(sign*.32f,-.42f,-.19f);
                pose[j+3]=new Vector3(sign*.08f,-.37f,.36f);
                float t=Repeat(beat+s,2);
                if (glide)
                {
                    // The raised heel pivots about a stationary toe. The flat
                    // shoe slides back at twice the speed of the hips.
                    float z=GlideStride*(.5f-Abs(t-1));
                    pose[j+2]=new Vector3(sign*.124f,0,z);
                }
                else
                {
                    float knee=Max(0,Sin(PI*t));
                    pose[j+2]=new Vector3(sign*.125f,.26f*knee,-.21f*Cos(PI*t)+.11f*knee);
                }
            }
        }
    }
}
