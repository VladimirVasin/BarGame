using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearShot;
using static BarPromenade.NewYearCut;
using static BarPromenade.NewYearStep;

namespace BarPromenade
{
    // Marks and gestures in metres. A camera operator can be a scene partner.
    internal struct NewYearBlocking
    {
        internal Vector3 At;
        internal float Yaw, Gaze, Turn, Nod, Bow, Sit, Energy, Beat, Roll;
        internal float Reach, Wave, Sip, OfferGlass, Fill, Join, Bite, Point, Clap, Clutch, Balance, Tuck, Zip;
        internal float Kiss, Press, Blow, Follow, Cue, Sweep;
        internal bool Hidden, Glass, Bottle, Cover, SelfieGrip, Pouring, Tool, Carrot;
        internal NewYearStep Step, FromStep;
        internal float FromBeat, FromWeight;

        private static readonly float[] Row = { -.56f, .56f, 1.66f, -1.66f };
        private static readonly Vector3[] Wings = {
            new(-1.07f,0,1.32f), Vector3.zero, new(1.4f,0,1.05f), new(-2.04f,0,.7f) };
        private static readonly Vector3[] Cluster = {
            new(-.28f,0,.49f), new(.28f,0,.49f), new(.709f,0,-.206f), new(-.709f,0,-.206f) };
        private static readonly float[] Angles = { 161,199,253,107 };

        // Leave both clocks on the score. A lead lets a looping step wind up
        // before the accent without shifting its landing or depending on playback history.
        private void Change(float beat,float start,NewYearStep next,float phase=0,float blend=.5f,float lead=0)
        {
            if (beat<start-lead) return;
            FromStep=Step;
            FromBeat=Beat;
            FromWeight=1-Smooth(-lead,blend,beat-start);
            Step=next;
            Beat=beat-start+phase;
        }

        private void Battle(float b,int i)
        {
            Hidden=i==3;
            if (Hidden) return;
            bool san=i==1;
            At=new Vector3(i==0 ? -.79f : san ? .79f : 0,0,i==2 ? 1.12f : 0);
            if (i==2)
            {
                Yaw=180;
                Clap=1;
                Gaze=-28+56*Smooth(282,284,b)-28*Smooth(290,292,b);
                Nod=11*Sin(PI*b)*Smooth(290,292,b);
                return;
            }
            float answer=Smooth(282,284,b);
            float together=Smooth(290,292,b);
            Yaw=180+(san ? 35 : -35)*(1-together);
            Energy=Lerp(.32f,1,Max(san ? 1-answer : answer,together));
            if (san)
            {
                Step=Disco;
                Change(b,278,ShoulderRoll);
                Change(b,284,Groove);
                Point=Smooth(281,282,b)*(1-Smooth(284,285,b));
            }
            else
            {
                Step=Groove;
                Change(b,278,Slouch);
                Energy=Max(Energy,.62f*Smooth(278,280,b));
                Nod=16*Smooth(281,282,b)*(1-Smooth(284,285,b));
                Change(b,284,Kick);
                Change(b,286,LowRock);
            }
            // The challengers finish the phrase shoulder to shoulder.
            Change(b,292,HighSteps);
        }

        // Six counts to clear the centre. Each foot travels for one count,
        // then holds its place while the other one catches up or passes it.
        private static Vector3 Entrance(int i) => i==3 ? new Vector3(-1.63f,0,.14f) :
            new Vector3(Row[i]*.77f,0,.14f*Abs(Row[i]));
        private static float Crossing(float song) => Clamp((song-NewYearCut.SoloStart)/NewYearCut.Step+6,0,6);
        internal static Vector3 FootOffset(int i, int side, float song)
        {
            float count=Crossing(song);
            int order=side==(i==0 || i==3 ? 1 : 0) ? 0 : 1;
            float start=2*Floor((count-order)*.5f)+order;
            if (count<=0 || count>=6) return Vector3.zero;
            float u=Clamp01(count-start);
            float plant=Lerp(start<=1 ? 0 : start-.5f, start<0 ? 0 : start>=4 ? 6 : start+1.5f,
                SmoothStep(0,1,u));
            return (Wings[i]-Entrance(i))*(Smooth(0,6,plant)-Smooth(0,6,count)) +
                Vector3.up*(.073f*Sin(PI*u));
        }

        private void StartDancing(NewYearCut cut,int i)
        {
            At=Entrance(i);
            float b=cut.Beat;
            Beat-=i*.27f;
            if (i==3)
            {
                Step=March;
                Energy=.53f+.45f*Smooth(0,8,b);
                Change(b,8,Swing);
                Change(b,24,Groove);
                Change(b,40,Kick);
                Change(b,48,March);
            }
            else
            {
                // First watch Polya on the left. The host catches
                // Sania's eye, then Sania turns to Yulia for her nod.
                float watch=Smooth(2+i,5+i,b);
                float friends=Smooth(9+i,11+i,b);
                float answer=Smooth(15,18,b);
                float glance=i switch
                {
                    0 => Lerp(55,-54,friends),
                    1 => Lerp(51,-56,answer),
                    _ => 48
                };
                float join=16+4*i;
                float attention=watch*(1-Smooth(join,join+4,b));
                Gaze=Lerp(Gaze,glance*.76f,attention);
                Turn=glance*.24f*attention;
                Nod=10*Smooth(join-2,join-1,b)*(1-Smooth(join-1,join,b));
                Step=Groove;
                Energy=.26f*Smooth(join,join+6,b)+.66f*Smooth(join+5,48+i*2,b);
                Change(b,34+i*2,i==0 ? Slouch : i==1 ? Twist : CrossStep);
                Change(b,42+i*2,Groove,-i*.27f);
            }
            float count=Crossing(cut.Song);
            if(count<=0) return;
            float back=Smooth(0,6,count);
            At=Vector3.Lerp(At,Wings[i],back);
            Yaw=Lerp(Yaw,180+Wings[i].x*16,back);
            Gaze=Lerp(Gaze,Wings[i].x*10,back);
            Energy*=1-Smooth(0,1.2f,count);
        }

        private static void Support(ref NewYearBlocking p,NewYearCut c,int i)
        {
            p.At=Wings[i];
            p.Yaw=180+p.At.x*16;
            p.Gaze=p.At.x*10;
            p.Beat-=i*.19f;
            p.Nod=4*Cos(PI*p.Beat);
            p.Energy=i==3 ? .36f : .27f;
            if (c.Shot==Director)
            {
                p.Step=i==2 ? Swing : Groove;
                p.Energy*=c.Ease(0,.55f);
                p.Point=i==0 ? c.Hold(.5f,1.05f,1.88f,2.54f) : 0;
                p.Wave=i==2 ? c.Hold(2.38f,3.17f,4.27f,5.1f) : 0;
            }
            else if (c.Shot==Spotlight)
            {
                p.Step=i switch { 0 => March, 2 => Groove, _ => Swing };
                p.Change(c.Beat,96,i switch { 0 => Groove, 2 => Swing, _ => March },96-i*.19f);
                p.Clap=i==2 ? c.Hold(.2f,.85f,5.85f,6.8f) :
                    i==0 ? c.Hold(7,7.58f,11,11.5f) : 0;
                p.Wave=i==3 ? .84f*c.Hold(11.7f,12.33f,13.6f,14.5f) : 0;
            }
            else
            {
                p.Step=March;
                p.Energy=.18f;
                p.Clap=c.Ease(.09f*i,.09f*i+.45f);
                p.Nod+=10*c.Hold(.5f,1.3f,1.8f,2.58f);
            }
        }

        private void Rehearse(NewYearCut take,int i)
        {
            // Keep the rehearsal marks relative to the end of the lens check.
            var c=new NewYearCut(take.Shot,take.Set,take.Seconds-NewYearTiming.Setup,
                take.Duration-NewYearTiming.Setup);
            float t=c.Seconds, pop=take.Seconds-NewYearTiming.PopTime;
            float answer=take.Seconds-NewYearTiming.RecordingAt;
            float delay=i switch { 3=>0, 2=>.06f, 0=>.14f, _=>.22f };
            // Eyes chase the cork first, then drop back to the bottle.
            float startled=pop-delay;
            Nod=-16*Smooth(.01f,.24f,startled)+24*Smooth(.43f,.92f,startled)
                -8*Smooth(1.16f,1.57f,startled);
            Bow=-4*Smooth(.01f,.18f,startled)*(1-Smooth(.31f,.82f,startled));
            switch(i)
            {
                case 1:
                    // Check the red light, let go, then step around the host.
                    float back=c.Ease(1.47f,3.40f);
                    var lens=NewYearDirector.Tripod;
                    At=Vector3.Lerp(new Vector3(lens.x,0,lens.z+.65f),new Vector3(-.99f,0,.40f),back);
                    At+=new Vector3(-.25f,0,-.16f)*(4*back*(1-back));
                    Reach=1-c.Ease(1.25f,1.96f);
                    Step=March;
                    Beat=(t-1.47f)*2.06f;
                    Energy=.55f*c.Hold(1.49f,1.86f,3.07f,3.4f);
                    Gaze=-23*c.Hold(2.95f,3.57f,6.93f,7.61f)
                        -28*Smooth(.46f,.95f,answer)*(1-Smooth(1.48f,1.97f,answer));
                    const float input=NewYearTiming.NoSignal;
                    float check=take.Hold(input+.20f,input+.48f,input+1.24f,NewYearTiming.Setup);
                    Gaze-=9*check;
                    Nod+=(6-5*NewYearTiming.FocusRing(take.Seconds))*check;
                    Turn=-4*check;
                    Nod+=6*c.Hold(.35f,.56f,.62f,.88f);
                    // Give the look a beat of its own, then hold the fingertips
                    // at the lips. The exhale starts on the star's first frame.
                    float wipe=take.Seconds-(take.Duration-NewYearTiming.Star);
                    float look=Smooth(-NewYearTiming.Kiss,-1.09f,wipe);
                    Kiss=Smooth(-NewYearTiming.Kiss+.22f,-.54f,wipe);
                    Press=Smooth(-.58f,-.29f,wipe)*(1-Smooth(-.17f,.11f,wipe));
                    Blow=Smooth(0,.42f,wipe);
                    Follow=Smooth(.19f,.96f,wipe);
                    Turn-=9*look;
                    Gaze=Lerp(Gaze,-15-3*Follow,look);
                    Bow+=3*Kiss+3*Press+5*Blow-6*Follow;
                    Nod+=2*Kiss+4*Press-13*Blow-2*Follow;
                    break;
                case 0:
                    At=new Vector3(-.39f,0,.18f);
                    Gaze=22*c.Hold(1.65f,2.44f,3.36f,3.91f)
                        -34*c.Hold(3.58f,4.74f,6.97f,7.82f)
                        +29*Smooth(1.34f,1.91f,answer)*(1-Smooth(2.72f,3.21f,answer));
                    Turn=.21f*Gaze;
                    Bow+=5*Smooth(-.52f,.04f,answer)*(1-Smooth(1.23f,1.90f,answer));
                    Nod+=6*Smooth(2.62f,2.94f,answer)*(1-Smooth(3,3.33f,answer));
                    break;
                case 2:
                    At=new Vector3(.21f,0,.25f);
                    Gaze=24*(1-c.Ease(3.12f,3.76f))-30*c.Hold(4.54f,5.14f,6.73f,7.31f)
                        +28*c.Hold(7.28f,7.85f,10.34f,11.1f);
                    Nod+=7*c.Hold(3.16f,3.43f,3.50f,3.77f);
                    Turn=.22f*Gaze;
                    break;
                default:
                    At=new Vector3(.91f,0,.53f);
                    Yaw=180;
                    Bottle=true;
                    Nod+=14*(1-Smooth(-.19f,.06f,pop))+8*c.Hold(6.41f,6.84f,7.24f,7.79f);
                    Gaze=32*c.Hold(7.31f,7.94f,10.25f,11.22f);
                    // A small, guilty shrug after inspecting the neck.
                    Point=.48f*c.Hold(7.45f,7.92f,8.3f,8.92f);
                    break;
            }
        }

        // Start on Sania's side and space the stools as a single row.
        // Keep each pair (actor, stool) on one shared mark throughout dinner.
        internal static Vector3 TableSeat(int actor)
        {
            int place = actor switch { 1 => 0, 0 => 1, _ => actor };
            return new Vector3(-1.28f + .84f * place, 0, -.27f);
        }

        private void AtTable(NewYearCut c,int i,int line,float t,float length)
        {
            bool me=i==0, san=i==1, jul=i==2, pol=i==3;
            At=TableSeat(i);
            Sit=1;
            Yaw=me ? 180 : san ? 162 : jul ? 185 : 193;
            Gaze=me ? 29 : san ? -18 : 18;
            if (c.Shot==Titles) return;
            switch(line)
            {
                case 0:
                    // Follow the names down the table. Polya catches the
                    // camera and greets it with her right hand by her ear.
                    if (me)
                    {
                        Gaze=29-54*Smooth(.22f,.70f,t)-15*Smooth(.81f,1.18f,t)
                            +11*Smooth(1.71f,2.45f,t);
                        Turn=-7*Smooth(.8f,1.27f,t)*(1-Smooth(1.76f,2.47f,t));
                    }
                    else if (pol)
                    {
                        float hello=Smooth(.84f,1.23f,t)*(1-Smooth(2.31f,2.87f,t));
                        Wave=Smooth(.96f,1.39f,t)*(1-Smooth(2.21f,2.84f,t));
                        float cat=Smooth(2.60f,3.21f,t)*(1-Smooth(3.51f,4,t));
                        Gaze-=26*hello+18*cat;
                        Nod=35*cat-11*hello;
                        Bow=7*cat;
                    }
                    else
                    {
                        float reply=t-(san ? .35f : .86f);
                        Nod=9*Smooth(0,.29f,reply)*(1-Smooth(.33f,.73f,reply));
                        Point=.38f*Smooth(0,.33f,reply)*(1-Smooth(.39f,.84f,reply));
                    }
                    break;
                case 1:
                    if (me)
                    {
                        Gaze=Lerp(-29,21,Smooth(.16f,2.86f,t));
                        Nod=8*Smooth(3.54f,4.02f,t)*(1-Smooth(4.35f,4.95f,t));
                    }
                    else if (pol)
                    {
                        // At «вчетвером» include Sania at the far end.
                        float across=Smooth(2.16f,2.76f,t)*(1-Smooth(3.75f,4.48f,t));
                        float cat=Smooth(4.18f,4.80f,t)*(1-Smooth(5.09f,5.72f,t));
                        Turn=7*across;
                        Gaze+=16*across-18*cat;
                        Nod=7*Smooth(3.68f,4.01f,t)*(1-Smooth(4.14f,4.68f,t))+31*cat;
                        Bow=6*cat;
                    }
                    else
                    {
                        // Sania looks across first. Yulia catches the glance a beat later.
                        float glance=t-(san ? 0 : .45f);
                        float weight=Smooth(2.12f,2.74f,glance)*(1-Smooth(3.77f,4.49f,glance));
                        Gaze+=(san ? -22 : 22)*weight;
                        Nod=(san ? 6 : -5)*weight;
                        Turn=(san ? -5 : 5)*weight;
                    }
                    break;
                case NewYearScript.Wishes:
                    // Polya tips her chin. Yulia glances back, then leans
                    // towards the host to cut across the end of his toast.
                    float until=length-t;
                    if (me) Gaze=Lerp(21,-9,Smooth(0,2.3f,t));
                    else if (pol)
                    {
                        float hint=Smooth(.25f,.84f,until)*(1-Smooth(2.58f,3.26f,until));
                        Turn=11*hint;
                        Gaze+=29*hint;
                        Bow=6*hint;
                        Nod=-12*Smooth(1.39f,1.91f,until)*(1-Smooth(1.94f,2.25f,until));
                    }
                    else if (jul)
                    {
                        float answer=Smooth(.46f,1.14f,until)*(1-Smooth(1.97f,2.58f,until));
                        Turn=-13*answer;
                        Gaze-=61*answer;
                        Nod=8*Smooth(.81f,1.24f,until)*(1-Smooth(1.36f,1.61f,until));
                        Bow=4*(1-Smooth(0,.64f,until));
                    }
                    break;
                case NewYearScript.Question:
                    if (me)
                    {
                        float shock=t-NewYearScript.PunchIn;
                        Gaze=-9-25*Smooth(0,.32f,t)+34*Smooth(1.09f,1.34f,t)+16*Smooth(3.04f,3.60f,t);
                        Clutch=Smooth(.19f,.72f,shock);
                        Bow=7*Clutch;
                        Nod=-9*Smooth(.05f,.28f,shock)+20*Smooth(.36f,.76f,shock)-11*Smooth(.91f,1.46f,shock);
                    }
                    else if (jul)
                    {
                        float lean=1-Smooth(2.12f,3.42f,t);
                        Gaze+=17*Smooth(.03f,.32f,t)*lean;
                        Bow=(4+5*Smooth(0,.38f,t))*lean;
                        Nod=-7*Smooth(.63f,1.03f,t)*lean;
                    }
                    else if (pol)
                    {
                        Gaze+=12*Smooth(.37f,.85f,t)*(1-Smooth(2.14f,2.94f,t));
                        Nod=6*Smooth(.69f,1.13f,t)*(1-Smooth(1.32f,1.91f,t));
                    }
                    break;
                case NewYearScript.Call:
                    if (me)
                    {
                        Gaze=Lerp(16,38,Smooth(0,.43f,t));
                        Clutch=1-Smooth(.79f,1.53f,t);
                        Bow=7*Clutch;
                        Nod=-7*Smooth(0,.38f,t)*(1-Smooth(1.14f,1.87f,t));
                    }
                    if (san)
                    {
                        float rise=NewYearTiming.Stand(t);
                        Sit=1-rise;
                        Gaze+=35*rise;
                        Bow=9*Smooth(.98f,1.41f,t)*(1-Smooth(1.54f,2.01f,t));
                        Nod=8*Smooth(.65f,.9f,t)*(1-Smooth(.95f,1.28f,t));
                        Wave=.31f*rise;
                    }
                    break;
                case NewYearScript.Music:
                    if (me) Gaze=38;
                    if (san)
                    {
                        // Gather the right hand low on the last syllable,
                        // then conduct the television wipe across the lens.
                        float launch=t-(length-NewYearMusicWipe.Lead);
                        Cue=Smooth(.02f,.48f,t);
                        Sweep=Smooth(-.13f,.34f,launch);
                        Turn=9*Cue-21*Sweep;
                        Gaze=17-12*Sweep;
                        Sit=0;
                        Wave=.31f*(1-Cue);
                        Nod=-8*Smooth(0,.33f,t)+13*Smooth(-.33f,.08f,launch)-7*Sweep;
                    }
                    break;
            }
        }

        internal static NewYearBlocking For(NewYearCut c,int i,int line,float elapsed,float length)
        {
            bool me=i==0, san=i==1, jul=i==2, pol=i==3;
            float t=c.Seconds, u=c.U, b=c.Beat;
            var p = new NewYearBlocking {
                At = new Vector3(Row[i],0,.14f*Abs(Row[i])), Yaw = 180+Row[i]*6,
                Gaze = -Row[i]*2, Beat=b, Fill=1, Energy=1
            };
            switch (c.Shot)
            {
                case Take:
                    p.Rehearse(c,i);
                    break;
                case Titles:
                case Speech:
                    p.AtTable(c,i,line,elapsed,length);
                    break;
                case Television:
                case Early:
                    p.StartDancing(c,i);
                    break;
                case Director:
                    if (!san) { Support(ref p,c,i); break; }
                    p.At=Vector3.zero;
                    p.Yaw=180;
                    p.Energy=0;
                    p.Point=c.Hold(0,.55f,1.6f,2.35f);
                    p.Reach=c.Hold(2.65f,3.38f,4.28f,5.38f);
                    p.Nod=9*Sin(8*t)*p.Point;
                    break;
                case Spotlight:
                case NewYearShot.Bow:
                    if (!san) { Support(ref p,c,i); break; }
                    p.At=Vector3.zero;
                    p.Yaw=180+360*Smooth(47.3f,48.5f,c.Song);
                    p.Beat=b-80;
                    if (c.Shot==NewYearShot.Bow)
                    {
                        p.Energy=0;
                        p.Bow=42*c.Hold(.1f,1.1f,2.2f,3.33f);
                        p.Clap=c.Ease(2.9f,3.48f);
                        break;
                    }
                    // Start from the director's resting pose and settle over
                    // both feet before the bow. Carry the wide steps through
                    // the weight transfer instead of snapping to the next kick.
                    p.Energy=c.Ease(0,1.25f*NewYearCut.Step)*(1-c.Ease(c.Duration-2*NewYearCut.Step,c.Duration));
                    p.Step=Disco;
                    p.Change(b,84,Windmill,blend:1.25f);
                    p.Change(b,88,RunningMan,blend:1.25f,lead:.5f);
                    p.Change(b,96,SideSlide,blend:1.5f);
                    p.Change(b,104,Travel,24,blend:.75f,lead:1);
                    break;
                case Snow:
                case Line:
                case Spin:
                    float shift=Smooth(65,70,c.Song)*(1-Smooth(75,79,c.Song));
                    p.At.z+=shift*(me || san ? -.48f : .84f);
                    p.At.x+=shift*(me || san ? .15f : -.29f)*Sin(2*PI*u);
                    p.Yaw+=360*Smooth(79+i*.22f,80.32f+i*.22f,c.Song);
                    p.Step=c.Shot==Snow ? Swing : c.Shot==Line ? March : Cheer;
                    if (c.Shot==Snow)
                    {
                        p.Change(b,138,SidePush);
                        p.Change(b,146,Swing);
                    }
                    if (c.Shot==Line)
                    {
                        p.Change(b,160,CrossStep);
                        p.Change(b,168,March);
                    }
                    break;
                case Bench:
                case Shuffle:
                    p.Hidden=!jul;
                    p.At=Vector3.zero;
                    p.Yaw=180;
                    p.Tool=c.Shot==Bench;
                    p.Nod=p.Tool ? 23*(1-c.Ease(.84f,2)) : 0;
                    p.At.x=-.15f*(p.Tool ? c.Ease(3.14f,c.Duration) : 1);
                    if (!p.Tool)
                    {
                        p.Step=Kick;
                        p.Beat=b-206;
                        p.Energy=c.Ease(0,.52f);
                        p.Change(b,210,StarJump);
                        p.Change(b,214,Solo,8);
                        p.Change(b,222,PopLock);
                        p.Change(b,228,Swing);
                        p.Yaw+=360*c.Ease(9.6f,10.8f);
                        p.Gaze=29*c.Hold(2.83f,3.46f,4.48f,4.93f);
                        p.Nod=12*c.Hold(6.26f,6.82f,7.87f,8.38f);
                        // Come out of the spin a little too far, then glance down without losing the beat.
                        float bumpTime=c.Song-NewYearWorkshop.Bump;
                        float lean=Smooth(-.29f,.08f,bumpTime)-Smooth(.08f,.39f,bumpTime);
                        float glance=Smooth(.10f,.47f,bumpTime)-Smooth(.92f,1.22f,bumpTime);
                        p.At.x+=.064f*lean;
                        p.Energy*=1-.55f*lean-.32f*glance;
                        p.Bow+=6*lean;
                        p.Turn-=13*(lean+glance);
                        p.Gaze-=38*glance;
                        p.Nod+=31*glance;
                    }
                    break;
                case Offer:
                case Stomp:
                    if (!pol) { p.Hidden=true; break; }
                    p.At=new Vector3(0,0,-.4f);
                    p.Yaw=180;
                    if(c.Shot==Offer)
                    {
                        p.Glass=true;
                        p.OfferGlass=c.Hold(.55f,1.68f,3.27f,4.21f);
                        p.Sip=c.Hold(4.46f,5.46f,6.63f,7.38f);
                        p.Fill=1-.72f*c.Ease(5.72f,6.48f);
                        p.Carrot=true;
                        p.Bite=c.Hold(7.19f,7.92f,8.45f,9.32f);
                        p.Nod=10*c.Hold(3.22f,3.8f,4,4.44f)+5*Sin(15*t)*c.Ease(8.33f,8.56f);
                    }
                    else
                    {
                        p.Step=March;
                        p.Beat-=.34f;
                        p.Change(b,258,Automaton);
                        p.Change(b,263,Kick,.66f);
                        p.Change(b,268,Moonwalk);
                        float turn=Smooth(268,269,b);
                        p.Yaw+=68*turn;
                        p.Gaze=-32*turn;
                        // Keep Polya on her mark until after the rewind.
                        p.At-=Quaternion.Euler(0,p.Yaw,0)*Vector3.forward*
                            (NewYearDance.GlideStride*Max(0,b-269));
                    }
                    break;
                case FaceOff:
                    p.Battle(b,i);
                    break;
                case Hide:
                    p.Hidden=!me;
                    p.At=Vector3.zero;
                    p.Step=Swing;
                    p.Change(b,298,BreakOut);
                    p.Change(b,302,Swing);
                    p.Yaw=180;
                    p.Energy=1-c.Ease(2.07f,2.82f);
                    p.Cover=true;
                    p.Reach=c.Ease(3.2f,4.03f);
                    break;
                case Counter:
                    p.Hidden=!jul;
                    p.At=Vector3.zero;
                    p.Yaw=180;
                    p.Nod=8*Sin(t*7);
                    p.Clap=.94f;
                    break;
                case Trip:
                    p.Hidden=!pol;
                    p.At=new Vector3(Lerp(-1.37f,.02f,c.Ease(.03f,2.24f)),0,-.11f);
                    p.Step=March;
                    break;
                case NewYearShot.Floor:
                    p.At.x*=.86f;
                    p.Step=March;
                    break;
                case Rescue:
                    p.Hidden=!jul;
                    p.At=Vector3.zero;
                    p.Yaw=180;
                    p.Reach=c.Hold(.14f,.63f,2.44f,3.19f);
                    p.Bow=47*(1-c.Ease(.47f,1.79f));
                    p.Nod=9*(1-c.Ease(.47f,1.89f));
                    break;
                case Gondola:
                case Sway:
                    bool uphill=san || jul;
                    float ride=c.Song-NewYearCableway.Meet;
                    p.Roll=NewYearCableway.Swing(c.Song,uphill);
                    float x=(pol || san) ? -.48f : .48f;
                    p.Yaw=180+x*9;
                    float hello=Smooth(-1.84f,-.67f,ride)*(1-Smooth(.63f,1.79f,ride));
                    p.Wave=hello;
                    p.Gaze=(uphill ? 37 : -37)*hello;
                    if(uphill)
                    {
                        p.Step=Groove;
                        p.Change(b,342,san ? Twist : Slouch);
                        p.Change(b,350,Groove);
                        p.Energy=.74f-.51f*hello;
                        float duet=Smooth(-8,-7.24f,ride)*(1-Smooth(-5.1f,-4.38f,ride));
                        p.Gaze+=(san ? -1 : 1)*35*duet;
                        p.Clap=jul ? duet : 0;
                        p.Point=san ? duet : 0;
                    }
                    else
                    {
                        p.Step=March;
                        p.Energy=.67f-.43f*hello;
                        p.Beat+=pol ? .4f : 0;
                        p.Change(b,362,pol ? Slouch : Twist);
                        p.Change(b,370,March);
                        if(me)
                        {
                            float rush=Smooth(5.74f,6.93f,ride);
                            x-=rush*.97f;
                            p.Balance=Smooth(2.75f,3.95f,ride)*(1-rush);
                            p.Energy*=1-Smooth(6.65f,7.12f,ride);
                            p.Yaw+=55*rush;
                            p.Gaze+=45*Smooth(3.7f,4.56f,ride)-25*rush;
                            p.Bow=36*rush;
                            p.Nod=23*rush;
                        }
                    }
                    p.At=NewYearCableway.Ride(c.Song,uphill,new Vector3(x,0,.08f));
                    if(pol) NewYearCableway.TipOver(ref p,c.Song);
                    break;
                case Guests:
                    p.Hidden=!me;
                    if (me) NewYearBarExit.Walk(ref p,c);
                    break;
                case Dockers:
                case Bartender:
                    p.Hidden=true;
                    break;
                case Selfie:
                case Photo:
                    p.At=i switch { 1 => new(-.235f,0,-.28f), 0=>new(.29f,0,-.19f),
                        2=>new(.87f,0,-.13f), _=>new(-.94f,0,-.07f) };
                    p.SelfieGrip=san;
                    p.Reach=san ? 1 : 0;
                    p.Wave=me || san ? 0 : 1;
                    p.Yaw=180+p.At.x*28;
                    p.Gaze=p.At.x*16;
                    p.Nod=-7;
                    break;
                case Company:
                case Circle:
                case Chorus:
                    float angle=Deg2Rad*(180+Row[i]*38+13*Sin((c.Song-190)*1.33f));
                    float ring=c.Ring;
                    p.At.z-=.59f;
                    p.At=Vector3.Lerp(p.At,new Vector3(-2.46f*Sin(angle),0,2.46f*Cos(angle)),ring);
                    p.Yaw=Lerp(p.Yaw,360+(180-angle*Rad2Deg),ring);
                    p.Step=Disco;
                    p.Change(b,422,Twist);
                    p.Change(b,430,SidePush);
                    p.Change(b,438,NewYearStep.Round,2);
                    p.Change(b,462,Cheer,2);
                    if (c.Shot==Chorus)
                    {
                        p.Change(b,470,HighSteps);
                        p.Change(b,478,Cheer);
                        p.Yaw+=360*c.Ease(4.6f,5.72f);
                    }
                    break;
                case Fruit:
                    p.Hidden=true;
                    break;
                case Pour:
                    p.Hidden=!me;
                    p.At = new Vector3(0,0,-.36f);
                    p.Yaw=180;
                    p.Glass=p.Bottle=p.Pouring=true;
                    p.Fill=c.Ease(1.86f,5.65f);
                    p.Nod=19*(1-c.Ease(5.75f,7));
                    break;
                case Invite:
                case Toast:
                    p.At=Cluster[i];
                    p.Yaw=Angles[i];
                    p.Gaze=(180-p.Yaw)*.59f;
                    p.Glass=true;
                    if(c.Shot==Invite)
                    {
                        p.Point=me ? c.Hold(3.1f,4.17f,7.28f,8.53f) : 0;
                        p.Gaze+=me ? 16*p.Point : 18*Sin(t+i)*(1-c.ToastBlend);
                        p.OfferGlass=.58f*c.Ease(8.15f,11.95f);
                    }
                    else
                    {
                        p.Join=line==0 ? Smooth(Max(0,length-.78f),length,elapsed) :
                            1-Smooth(.32f,1.23f,elapsed);
                        p.OfferGlass=line==0 ? .58f*(1-p.Join) : 0;
                        if(line==1)
                        {
                            float drink=elapsed-.18f*i;
                            p.Sip=Smooth(1.48f,2.38f,drink)*(1-Smooth(3.32f,4.23f,drink));
                            p.Fill=1-.55f*Smooth(2.48f,3.25f,drink);
                            p.Wave=Smooth(4.5f,5.27f,elapsed);
                        }
                    }
                    break;
            }
            return p;
        }
    }
}
