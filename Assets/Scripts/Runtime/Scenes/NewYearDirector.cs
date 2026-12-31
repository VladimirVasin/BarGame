using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearShot;
using static BarPromenade.NewYearCut;

namespace BarPromenade
{
    internal sealed class NewYearDirector
    {
        internal static readonly Vector3 Tripod = new(-.04f,1.58f,-2.08f);
        private static readonly Vector3 QuestionEye = new(.11f,1.45f,-3.31f);
        private static readonly Vector3 QuestionTarget = new(.38f,1.17f,-.31f);
        private readonly Camera camera;

        internal NewYearDirector(Camera camera) => this.camera=camera;

        // Protect the outer seats on narrower displays.
        private float TableLens(float fov) => camera.aspect>=1.6f ? fov :
            Camera.HorizontalToVerticalFieldOfView(Camera.VerticalToHorizontalFieldOfView(fov,1.6f),camera.aspect);

        internal void Shoot(NewYearCut c, int line, float elapsed, float duration, float finale)
        {
            float t=c.Seconds, u=c.U, song=c.Song;
            float host=NewYearBlocking.TableSeat(0).x;
            float pan=Sin(t*.76f), roll=2.1f*Sin(1.32f*t);
            switch (c.Shot)
            {
                case Take:
                    // Nobody is behind the camcorder. Hold through the pop,
                    // the awkward silence and the star covering the picture.
                    Look(Tripod,Tripod+Vector3.forward,47,0);
                    break;
                case Titles:
                    float down=c.Ease(1.68f,c.Duration-.75f);
                    Look(-.5f+.58f*down,1.67f-.1f*down,Lerp(-7+t*.29f,-4.28f,down),
                        .46f-.41f*down,3.16f-1.85f*down,-.27f*down,Lerp(46,TableLens(35),down));
                    break;
                case Speech:
                    if (line==0 && elapsed>=1.04f)
                    {
                        // Cut on her raised hand. Follow her glance down to the
                        // cat and return to the group for «вчетвером».
                        float pet=Smooth(2.41f,3.63f,elapsed);
                        Look(1.055f+.08f*pet,1.76f+.26f*pet,-2.14f,.882f+.055f*pet,
                            1.18f-.088f*pet,-.35f,TableLens(34-2.5f*pet));
                    }
                    else if(line<NewYearScript.Question)
                    {
                        // Keep all four seats in frame before moving in on
                        // Polya's signal to Yulia.
                        float arc=.46f*Smooth(0,2.71f,t)+.54f*Smooth(4.34f,7.49f,t);
                        Look(.08f,1.57f+.08f*arc,-4.28f+.14f*arc,.05f,
                            1.31f-.18f*c.Ease(0,1.38f),-.27f,TableLens(35-2*arc));
                        if (line==NewYearScript.Wishes)
                            BlendLook(QuestionEye,QuestionTarget,TableLens(35),0,
                                Smooth(duration-3.57f,duration-1.26f,elapsed));
                    }
                    else if (line==NewYearScript.Question)
                    {
                        // Hold the three faces until «доделаешь», overshoot for a
                        // couple of frames, then stay locked on his reaction.
                        float hit=elapsed-NewYearScript.PunchIn;
                        float zoom=Smooth(0,.21f,hit);
                        float kick=zoom*(1-Smooth(.21f,.47f,hit));
                        Look(Vector3.Lerp(QuestionEye,new Vector3(host,1.295f,-1.77f),zoom),
                            Vector3.Lerp(QuestionTarget,new Vector3(host,1.26f,-.31f),zoom),
                            Lerp(TableLens(35),26,zoom)-1.2f*kick,-2*kick);
                    }
                    else
                    {
                        float cue=line==NewYearScript.Music ? 1 : Smooth(.24f,1.39f,elapsed);
                        float stand=line==NewYearScript.Music ? 1 : NewYearTiming.Stand(elapsed);
                        Look(host-.1f*cue,1.295f+.25f*stand,-1.77f-1.02f*cue,
                            host-.80f*cue,1.26f+.22f*stand,-.31f+.06f*cue,26+6*cue+4*stand,
                            1.5f*Sin(PI*cue)-2*stand);
                    }
                    break;
                case Television:
                    float welcome=1-c.Ease(0,2.54f);
                    float pair=c.Hold(5.65f,8.31f,9.72f,13.86f);
                    Look(.11f*pan*(1-u)+.54f*pair,1.28f+.23f*welcome+.18f*pair,-4.22f+.5f*u+.66f*welcome+.88f*pair,
                        .13f*welcome+.52f*pair,1.10f+.36f*welcome+.28f*pair,0,39-3*welcome-4*pair,-2*welcome);
                    break;
                case Early:
                    float early=c.Hold(0,2.65f,3.44f,8.25f);
                    Look(-1.35f*early,1.28f+.19f*early,-3.72f+1.02f*early,-.93f*early,
                        1.10f+.26f*early,0,39-4*early,-2*early);
                    break;
                case Director:
                    float close=c.Hold(.69f,3.26f,3.84f,5.92f);
                    Look(0,1.28f+.33f*close,-3.72f+3.14f*close,0,1.10f+.55f*close,0,
                        39+52*close,3*Sin(6*t)*c.Hold(3.38f,3.9f,4.31f,5.13f));
                    break;
                case Spotlight:
                    // One dolly move from the director's mark to the bow.
                    // Open out for the travelling steps without crossing the axis.
                    float slide=SmoothStep(0,1,u);
                    float wide=4*slide*(1-slide);
                    Look(.36f*slide,1.28f+.34f*slide-.23f*wide,-3.72f+.09f*slide-.20f*wide,
                        -.16f*slide-.12f*wide,1.10f-.06f*wide,0,39+2*wide);
                    break;
                case NewYearShot.Bow:
                    Look(.36f,1.62f,-3.63f-.54f*u,-.16f,1.1f,0,39);
                    break;
                case Snow:
                    Look(Lerp(-1.92f,1.43f,u),1.1f+.63f*u,-4.78f+.49f*u,0,1.03f,0,39,roll*.54f*(1-u));
                    break;
                case Line:
                    Look(.25f*pan,2.48f-.73f*u,-4.38f,0,.94f,.21f,41,3-5*u);
                    BlendLook(new Vector3(1.43f,1.73f,-4.29f),new Vector3(0,1.03f,0),
                        39,0,1-c.Ease(0,2.26f));
                    BlendLook(new Vector3(.21f*pan,.23f,-2.25f),new Vector3(0,.29f,-.35f),
                        36,2*pan,c.Hold(1.37f,3.66f,5.01f,7.68f));
                    BlendLook(new Vector3(0,1.03f,-4.53f),new Vector3(0,1.03f,0),
                        40,0,c.Ease(8.12f,c.Duration));
                    break;
                case Spin:
                    Look(1.58f*pan,1.03f,-4.53f,0,1.03f,0,40,roll);
                    break;
                case Bench:
                case Shuffle:
                    // Keep the engraving over Yulia's shoulder. Pull back
                    // as she puts the tool down and give her the whole floor.
                    float dance=Smooth(200,207,c.Beat);
                    float drift=Sin((c.Beat-207)*.21f)*Smooth(207,213,c.Beat);
                    Look(-.33f+.2f*dance+.14f*drift,1.46f-.23f*dance+.14f*drift,
                        -1.53f-1.25f*dance,-.14f,1.33f-.34f*dance,0,38+7*dance,1.6f*drift);
                    break;
                case Offer:
                    float no=c.Hold(1.47f,2.23f,2.76f,3.52f)*Sin(t*6);
                    Look(Lerp(.08f,-.93f,c.Ease(3.58f,5.06f)),1.49f,-1.91f-.16f*u,
                        .15f*no,1.4f,-.52f,43-5*u,1.5f*no);
                    break;
                case Stomp:
                    float glide=Smooth(268,274,c.Beat);
                    float track=Smooth(256,264,c.Beat);
                    Look(-.63f+.81f*track,1.21f,-3.81f-.46f*track,.8f*glide,.99f,-.24f,41,2-2*track);
                    BlendLook(new Vector3(-.17f,.26f,-1.74f),new Vector3(.41f,.22f,-.2f),
                        36,-2,Smooth(267.5f,270.4f,c.Beat)*(1-Smooth(271.4f,273.98f,c.Beat)));
                    break;
                case FaceOff:
                    float duet=Smooth(290,292,c.Beat);
                    float leader=(1-2*Smooth(282,284,c.Beat))*(1-duet);
                    Look(-.16f*leader,1.19f+.16f*pan,-2.28f-.52f*duet,.29f*leader,1.02f,0,
                        55-8*duet,-4*leader);
                    // Hold both rivals in the same space. Follow the challenge
                    // across the floor, widening as the host drops to one knee.
                    float challenge=c.Hold(.44f,1.95f,2.96f,4.28f);
                    BlendLook(new Vector3(-.07f,1.52f,-1.97f),new Vector3(.69f,1.39f,0),41,2,challenge);
                    BlendLook(new Vector3(.03f,1.11f,-2.21f),new Vector3(-.71f,.91f,0),48,-2,
                        c.Hold(4.56f,5.89f,6.73f,8.1f));
                    break;
                case Hide:
                    float near=c.Ease(2.33f,3.91f);
                    Look(0,1.24f+.3f*near,-2.28f+1.7f*near,0,1.1f+.44f*near,0,55+6*near,roll);
                    break;
                case Counter:
                    Look(.4f*pan,1.48f,-1.97f+.5f*u,0,1.35f,0,38,roll);
                    break;
                case Trip:
                    float bump=c.Ease(1.64f,2.61f);
                    Look(.04f,1.16f-.98f*bump,-.73f-.83f*bump,0,1.14f-.85f*bump,0,69,87*bump);
                    break;
                case NewYearShot.Floor:
                    Look(.04f,.18f,-1.56f,0,.29f,0,69,87+1.3f*Sin(t*12)*Exp(-t*3));
                    break;
                case Rescue:
                    float raise=c.Ease(.19f,2.14f);
                    float grab=c.Ease(0,.77f);
                    Look(.04f*(1-grab),.18f+.46f*grab+.78f*raise,-1.56f+.79f*grab-.94f*c.Ease(2.1f,3.42f),
                        0,.29f+.92f*grab+.18f*raise,0,69+5*grab-30*c.Ease(2,3.46f),87*(1-c.Ease(.73f,2.58f)));
                    break;
                case Gondola:
                case Sway:
                    Cableway(song);
                    break;
                case Dockers:
                    Look(.35f*pan,.99f,-2.35f,0,1.16f,1.35f,38,roll);
                    break;
                case Guests:
                    // Start on the WC sign, track backwards along the aisle
                    // with his hands in view, then catch him looking up.
                    float retreat=c.Ease(.34f,3.48f);
                    float follow=c.Ease(.21f,1.25f);
                    float caught=c.Ease(2.28f,3.19f);
                    float clearGlass=.28f*c.Hold(.5f,1.19f,1.85f,2.89f);
                    var exit=NewYearBarExit.Position(t);
                    var subject=Vector3.Lerp(NewYearBarExit.RoomOrigin+BarWashroomLayout.DoorCenter,
                        exit,follow)+Vector3.up*(1.46f-.24f*follow+.24f*caught);
                    Look(new Vector3(-2.82f+.33f*c.Ease(.1f,2.32f)+clearGlass,1.53f-.22f*follow+.14f*caught,
                        1.98f-1.96f*retreat),subject,51-9*follow-7*caught,1.6f*Sin(PI*u));
                    break;
                case Bartender:
                    // Leave the polished edge below both paws. The slight
                    // lateral move separates the two silhouettes on the beat.
                    Look(.02f+.23f*u,1.46f,.48f+.21f*u,.035f+.077f*u,1.392f,2.74f,
                        TableLens(37-3*u),roll*.42f);
                    break;
                case Selfie:
                case Photo:
                    if(c.Shot==Photo) pan=0;
                    Look(-.085f+.058f*pan,1.67f+.025f*pan,-.875f,0,1.55f,0,86,-5+3*pan);
                    break;
                case Company:
                case Circle:
                case Chorus:
                    float ring=c.Ring;
                    float swing=Sin((song-182)*.53f);
                    Look(1.03f*swing,2.18f+5.76f*ring,-6.34f+1.4f*ring,0,1.08f-.7f*ring,.21f,
                        42+5*ring,1.4f*swing);
                    float above=Smooth(440,446,c.Beat)*(1-Smooth(454,460,c.Beat));
                    BlendLook(new Vector3(0,9.96f,.01f),new Vector3(0,0,.02f),41,
                        -19+38*Smooth(444,456,c.Beat),above);
                    break;
                case Fruit:
                    Look(.09f*pan,1.16f+.21f*u,-1.62f-.66f*u,0,1.07f,-1.43f,37+8*u);
                    break;
                case Pour:
                    Look(.43f-.73f*u,1.38f,-1.96f,-.06f,1.34f,-.72f,38-8*Sin(PI*u));
                    break;
                case Invite:
                    float approach=c.Ease(3.4f,10);
                    Look(.71f*(1-approach),1.69f-.17f*approach,-5.56f+1.96f*approach,
                        0,1.24f+.1f*approach,0,40-4*approach,1.7f*c.Hold(4,4.9f,5.16f,6.13f));
                    break;
                case Toast:
                    if (line==0)
                    {
                        float lift=Smooth(Max(0,duration-1.8f),duration,elapsed);
                        Look(.28f*lift,1.52f+1.16f*lift,-3.6f,0,1.34f,0,36-5*lift);
                        break;
                    }
                    // Pull out of the clink with the left gable over the quartet.
                    // Hold the clock through midnight, then rise to the greeting.
                    float crane=Smooth(3.7f,10.6f,finale);
                    Look(Lerp(.45f,1,crane),Lerp(1.61f,4,crane),Lerp(-4.27f,-11,crane),
                        Lerp(-.61f,0,crane),Lerp(1.79f,4.45f,crane),crane,Lerp(34,49,crane));
                    break;
            }
        }

        private void Cableway(float song)
        {
            float t=song-NewYearCableway.Meet;
            float wide=Smooth(-6.24f,-2.61f,t)*(1-Smooth(1.35f,3.72f,t));
            float pass=Smooth(-2.25f,2.25f,t);
            var axis=NewYearCableway.Track(Min(song,NewYearCableway.Release-.25f));
            var eye=axis+new Vector3(Lerp(.24f,-.73f,pass)+.87f*wide,
                1.51f+.23f*wide,-1.42f-.65f*pass-3.92f*wide);
            var subject=axis+new Vector3(0,1.42f+.08f*wide,0);
            float lens=Lerp(56,41,wide);
            float angle=-.35f*NewYearCableway.Swing(song,t<0)*(1-wide);

            // Swing clear of the outer post before Polya tips over it.
            float side=Smooth(3.64f,5.87f,t);
            var car=NewYearCableway.Ride(song,false,Vector3.up);
            eye=Vector3.Lerp(eye,car+new Vector3(-3.55f,.37f,-4.3f),side);
            subject=Vector3.Lerp(subject,car+new Vector3(-1.13f,-.12f,0),side);
            lens=Lerp(lens,45,side);
            // Anticipate the arc, then let the spray settle before pushing in.
            float land=song-NewYearCableway.Landing;
            float dive=Smooth(-1.09f,.38f,land);
            float close=Smooth(.21f,1.52f,land);
            var drift=NewYearCableway.Drift;
            eye=Vector3.Lerp(eye,drift+new Vector3(-.76f,1.52f-.76f*close,-3.35f+1.38f*close),dive);
            subject=Vector3.Lerp(subject,NewYearCableway.Flight(song),Smooth(-1.43f,-.55f,land));
            subject=Vector3.Lerp(subject,drift+Vector3.up*(.41f+.14f*close),Smooth(-.15f,.32f,land));
            Look(eye,subject,lens-8*close,angle*(1-side));
        }

        // Move in on the actual rims after arm IK. Contact shots in which
        // the actors touch the lens always use the unmodified camera.
        internal void Inserts(NewYearCut c, int line, float elapsed, float duration, float finale,
            NewYearPerformer[] cast)
        {
            if (c.Shot==Pour)
            {
                Vector3 wine=cast[0].Rim+Vector3.up*.024f;
                BlendLook(wine+new Vector3(.34f,.11f,-.65f),wine,28,-3,c.Hold(1.28f,2.98f,4.63f,6.27f));
            }
            if (c.Shot==Toast)
            {
                float clink=line==0 ? Smooth(duration-1.45f,duration-.2f,elapsed) :
                    1-Smooth(.31f,1.78f,finale);
                if (clink>0)
                {
                    Vector3 centre=(cast[0].Rim+cast[1].Rim+cast[2].Rim+cast[3].Rim)*.25f;
                    BlendLook(centre+new Vector3(.055f,.36f,-.91f),centre-Vector3.up*.052f,29,-3,clink);
                }
            }
        }

        // Both endpoints belong to this very frame. Never smooth against a
        // previous frame, which would fly through walls on cuts and seeks.
        private void BlendLook(Vector3 eye,Vector3 target,float fov,float roll,float weight)
        {
            if (weight<=0) return;
            var lens=camera.transform;
            var rotation=Quaternion.LookRotation(target-eye)*Quaternion.Euler(0,0,roll);
            camera.fieldOfView=Lerp(camera.fieldOfView,fov,weight);
            lens.SetPositionAndRotation(Vector3.Lerp(lens.position,eye,weight),
                Quaternion.Slerp(lens.rotation,rotation,weight));
        }

        private void Look(float x,float y,float z,float tx,float ty,float tz,float fov,float roll=0)
            => Look(new Vector3(x,y,z),new Vector3(tx,ty,tz),fov,roll);

        private void Look(Vector3 eye,Vector3 target,float fov,float roll)
        {
            camera.fieldOfView=fov;
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(target-eye)*Quaternion.Euler(0,0,roll));
        }
    }
}
