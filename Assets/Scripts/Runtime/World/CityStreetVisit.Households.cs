using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityStreetVisit
    {
        // All contacts are reconstructed from absolute visit time. A seek, pause
        // or a change of district cannot repeat the sound of a completed action.
        private void HouseholdContact(float t, float beat, RetroSfxId sound, Transform source, float gain)
        {
            if (previousToolTime >= 0 && previousToolTime < beat && t >= beat &&
                t - previousToolTime < .45f && !GameTimeScaleRuntime.IsPaused)
                RetroAudio.PlayAt(sound, source.position, gain);
        }

        private void RepairStool(float t, float time)
        {
            float travel = Ease(t, 1, 5) - Ease(t, 48, 52);
            float turn = Ease(t, 43, 47);
            float down = Hold(t, 6, 41, 3);
            float set = Ease(t, 6, 10) - Ease(t, 37, 41);
            float work = Hold(t, 11, 28, 2.5f);
            float check = Hold(t, 29, 36, 1.6f);
            float twist = Mathf.Sin(3.1f*t) * Hold(t,13.5f,25.5f,.75f);
            Vector3 feet = new(0,0,Mathf.Lerp(-.78f,-.02f,travel));
            Quaternion facing = Quaternion.Euler(0,180*turn,0);
            var carried = feet + facing * new Vector3(-.065f,.512f,.392f);
            var floor = new Vector3(0,0,.56f);
            // Test the joint about the far two feet, with neither foot below the paving.
            var tilt = Quaternion.AngleAxis(check * (3.3f+3f*Mathf.Cos(t*4)), Vector3.right);
            var pivot = new Vector3(0,0,.124f);
            item.localRotation = facing * tilt;
            item.localPosition = Vector3.Lerp(carried,floor + pivot - tilt*pivot,set);
            var left = item.localPosition + item.localRotation * new Vector3(-.15f,.44f,-.074f);
            var right = item.localPosition + item.localRotation * new Vector3(.146f,.44f,-.074f);
            var socket = item.localPosition + item.localRotation * new Vector3(.152f,.47f,-.124f);
            // Lift about the grip before bringing the bit down onto the
            // visible screw over the right leg. Twist the wrist and handle
            // about the bit, keeping the left hand flat on the seat.
            Quaternion rest = Quaternion.Euler(0,-90,0);
            Quaternion drive = Quaternion.Euler(0,twist*32,0) * Quaternion.Euler(90,0,0);
            var tool = Quaternion.Slerp(rest,drive,work);
            var gripCentre = Vector3.Lerp(new Vector3(.094f,.493f,.051f),
                new Vector3(.152f,.69f,-.124f),work) + Vector3.up*(.71f*work*(1-work));
            extra.localRotation = item.localRotation*tool;
            extra.localPosition = item.localPosition + item.localRotation*gripCentre +
                extra.localRotation*Vector3.forward*.06f;
            float grip = Hold(t,10,29,1);
            var palm = item.localPosition + item.localRotation * new Vector3(-.14f,.482f,-.065f);
            first.Pose(feet,turn*180,time,.37f*(Hold(t,1,5)+Hold(t,48,52)),down*(1-.17f*work),
                Vector3.Lerp(left,socket,work),
                Vector3.Lerp(right,item.localPosition+item.localRotation*gripCentre,grip),
                Vector3.Lerp(left,palm,grip));
            first.Contact(false,extra.position-extra.forward*.06f,
                Vector3.Slerp(-extra.up,-extra.right,work),-extra.forward,grip,true);
            first.Contact(true,Root.TransformPoint(palm),-item.up,item.forward,grip,false);
            HouseholdContact(t,9.84f,RetroSfxId.BottleOnWood,item,.31f);
            HouseholdContact(t,31.24f,RetroSfxId.DoorCreak,item,.18f);
            previousToolTime = t;
        }

        private readonly Transform[] folds;

        private void Gather(float t, float time)
        {
            float approach = Ease(t, 1, 6) - Ease(t, 48, 53);
            float turn = Ease(t,43,47);
            var facing = Quaternion.Euler(0,turn*180,0);
            var feet = new Vector3(0,0,Mathf.Lerp(-.94f,.441f,approach)+.165f*Hold(t,13,27,3));
            float down = .89f*(Hold(t,6,13,2.5f) + Hold(t,27,43,3));
            float put = Ease(t,6,10) - Ease(t,38,42);
            var basket = feet + facing * new Vector3(0,.573f,.387f);
            Place(item,Vector3.Lerp(basket,new Vector3(0,0,1.055f),put),0,turn*180);
            Place(spare,new Vector3(0,0,1.315f),0,180);
            // Top edge leaves the rail in both hands. Gather the pleats against
            // the chest, then lower them to the actual top of the other towels.
            var wind = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(),Time.time);
            float take = Ease(t,17,20), fold = Ease(t,20,24), lower = Ease(t,27,33);
            Vector3 peg = new(0,1.685f,1.28f);
            Vector3 hold = Vector3.Lerp(peg,new Vector3(0,1.312f,1.035f),take);
            float tuck = Ease(t,24,27);
            Vector3 top = Vector3.Lerp(hold,item.localPosition + facing*new Vector3(0,.254f,.18f),lower);
            float sway = (1-take) * wind.Strength01 * (4+Mathf.Sin(time*3.1f)*3.4f);
            Place(extra,top,sway+90*lower,turn*180);
            // Fold the two sides about their common seams. Turn the lower
            // hem up and lay the doubled cloth flat over the other washing.
            for (int row=0; row<2; row++)
            {
                var pitch = Quaternion.Euler(row*180*tuck,0,0);
                var hinge = row == 0 ? Vector3.zero : new Vector3(0,-.36f,-.072f*tuck);
                for (int col=-1; col<=1; ++col)
                {
                    var flap = Quaternion.Euler(0,Mathf.Abs(col)*180*fold,0);
                    var seam = Vector3.right*(col*.172f);
                    Transform piece = folds[row*3+col+1];
                    piece.localRotation = pitch * flap;
                    piece.localPosition = hinge + pitch * (seam + flap*seam + Vector3.back*(col*.024f*fold));
                }
            }
            Vector3 handle = item.localPosition + Vector3.up*.32f;
            float hands = Hold(t,11,37,2.5f);
            Vector3 across = facing * Vector3.right;
            Vector3 edge = top + extra.localRotation * new Vector3(0,-.18f*lower,-.152f*lower);
            float spread = .376f-.244f*fold;
            Vector3 Reach(float side)
            {
                float transfer = 4*hands*(1-hands);
                return Vector3.Lerp(handle,edge,hands) + across*(Mathf.Lerp(.266f,spread,hands)*side)
                    + Vector3.up*(.16f*transfer);
            }
            first.Pose(feet,turn*180,time,.46f*(Hold(t,1,6)+Hold(t,48,53)),down,top,Reach(1),Reach(-1));
            for (int i=-1;i<=1;i+=2)
            {
                bool left = i < 0;
                Vector3 point = Root.TransformPoint(Reach(i));
                first.Contact(left,point,-item.right*i,item.forward,1-hands,true);
                // Palms land on the top face. Lift before reaching for the
                // handles, keeping the forearms outside the folded stack.
                first.Contact(left,point,-item.up,item.forward-item.up*.39f,hands*lower,false);
            }
            HouseholdContact(t,17.8f,RetroSfxId.RopeCreak,spare,.33f);
            HouseholdContact(t,32.1f,RetroSfxId.HomeBedCloth,item,.38f);
            previousToolTime = t;
        }
    }
}
