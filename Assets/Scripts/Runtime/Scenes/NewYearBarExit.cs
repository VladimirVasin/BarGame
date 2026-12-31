using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearCut;

namespace BarPromenade
{
    // The bar set is offset from the music stage. The door, the hand and
    // both walking supports use the same shot clock, including after a seek.
    internal static class NewYearBarExit
    {
        internal static readonly Vector3 RoomOrigin = new(0,0,.55f);

        // Cut in on the last push against the already swinging leaf. Let
        // it return only after the trailing heel has crossed the threshold.
        internal static Quaternion Door(float t) => Quaternion.Euler(0,
            Lerp(-71,BarWashroomLayout.DoorOpenAngle,Smooth(0,.5f,t))*(1-Smooth(1.36f,2.54f,t)),0);

        internal static Vector3 Handle(float t) => RoomOrigin+BarWashroomLayout.DoorPivot+
            Door(t)*new Vector3(.91f,1.01f,-.075f);

        internal static float Grip(float t) => 1-Smooth(.31f,.61f,t);
        internal static float Fastening(float t) => Smooth(1.23f,1.65f,t)*(1-Smooth(2.32f,2.81f,t));

        // Walk straight through the jambs before rounding the glass divider.
        internal static Vector3 Position(float t) => RoomOrigin+BarWashroomLayout.DoorCenter+
            new Vector3(.06f*(1-Smooth(0,.67f,t))+1.29f*Smooth(1.05f,2.78f,t),
                0,.91f-.98f*t+.17f*Smooth(1.22f,2.50f,t));

        private static float Heading(float t) =>
            180+14*Grip(t)-43*Smooth(.89f,1.72f,t)*(1-Smooth(2.15f,2.93f,t));

        internal static void Walk(ref NewYearBlocking p,NewYearCut c)
        {
            float t=c.Seconds;
            p.At=Position(t);
            p.Yaw=Heading(t);
            p.Beat=t/Step;
            p.Zip=Smooth(1.69f,2.24f,t);
            // Look down at the fastening, notice the lens, then give a
            // very small nod just before joining the group for the selfie.
            float down=c.Hold(1.08f,1.62f,2.22f,2.58f);
            p.Bow=5*Grip(t)+10*down;
            p.Turn=5*Cos(PI*p.Beat)*(1-down);
            p.Gaze=18*Grip(t)-17*c.Hold(.42f,.92f,1.11f,1.59f)-11*c.Ease(2.34f,2.92f);
            p.Nod=29*down+7*c.Ease(2.36f,2.69f)+10*c.Hold(2.87f,3.09f,3.12f,3.36f);
        }

        internal static Vector3 FootOffset(float t,int side,Vector3 home)
        {
            // Each foot swings for one beat and holds for the next. Include
            // the changing yaw so the planted ankle stays fixed in the turn.
            float count=t/Step;
            float start=2*Floor((count-side)*.5f)+side;
            float u=Clamp01(count-start);
            Vector3 Mark(float at) => Position(at)+Quaternion.Euler(0,Heading(at),0)*home;
            var plant=Vector3.Lerp(Mark((start-.5f)*Step),Mark((start+1.5f)*Step),SmoothStep(0,1,u));
            return plant-Mark(t)+Vector3.up*(.066f*Sin(PI*u));
        }
    }
}
