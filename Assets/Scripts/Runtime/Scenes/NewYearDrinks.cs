using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearShot;
using static BarPromenade.NewYearCut;
using static BarPromenade.NewYearTiming;

namespace BarPromenade
{
    // A single set of loose props for the shoot. Positions are read back from
    // the solved palms, so both ends of the pour follow their respective grips.
    internal sealed class NewYearDrinks
    {
        // Aim into the gap between the hats, clear of the fixed tape counter.
        internal static readonly Quaternion OpeningTilt = Quaternion.Euler(-5,0,12.5f);
        private readonly Transform bottle, cork, stream, mandarin, graver, carrot;
        private readonly NewYearFoam foam;
        private readonly Transform[] seats = new Transform[NewYearScript.Roles.Length];
        private static readonly Vector3 OnTable = new(.91f,.975f,-1.542f);
        private float previousTake = -1;
        private Vector3 launch;
        internal bool Flowing => stream.gameObject.activeSelf;

        internal NewYearDrinks(Transform root, NewYearArt art)
        {
            bottle = art.Place("Bottle",root,OnTable);
            cork = art.Place("Cork",root,Vector3.zero);
            Show(cork,false);
            foam = new NewYearFoam(root);
            mandarin = art.Place("Mandarin",root,new Vector3(0,1.116f,-1.43f));
            stream = art.Place("Stream",root,Vector3.zero);
            graver = art.Place("Graver",root,Vector3.zero);
            carrot = art.Place("Carrot",root,Vector3.zero);
            for (int i=0;i<seats.Length;++i)
                seats[i] = art.Place("Stool",root,NewYearBlocking.TableSeat(i));
        }

        internal static Vector3 ServingHand(NewYearCut c)
        {
            float pour=c.Hold(.32f,1.85f,5.76f,7.41f);
            return Vector3.Lerp(new Vector3(-.29f,1.21f,-.76f),new Vector3(-.18f,1.46f,-.79f),pour);
        }

        internal static Vector3 Brush(NewYearCut c) => Vector3.Lerp(
            new Vector3(.21f,1.22f,-.33f),NewYearWorkshop.Table(c.Song).position + .95f*Vector3.up,c.Ease(1.3f,3));

        private void OpenBottle(float time, Vector3 grip)
        {
            bottle.SetPositionAndRotation(grip, OpeningTilt);
            var neck = bottle.up;
            var tip = grip + neck*.217f;
            // Sample the solved grip across the release frame. The subsequent
            // recoil can move the nozzle, but never the cork already in flight.
            if (time <= PopTime || previousTake < 0) launch = tip;
            else if (previousTake < PopTime)
                launch = Vector3.Lerp(launch, tip, InverseLerp(previousTake, time, PopTime));
            previousTake = time;

            float t = Max(0, time-PopTime);
            var position = launch + neck*(4.55f*t) + Vector3.down*(4.905f*t*t);
            Show(cork, position.y > .022f);
            if (cork.gameObject.activeSelf)
            {
                // Compressed cork expands as it clears the narrow throat.
                float expand = Smooth(.008f,.067f,t);
                cork.localScale = new Vector3(1+.52f*expand, 1+.14f*expand, 1+.52f*expand);
                cork.SetPositionAndRotation(position, OpeningTilt*Quaternion.Euler(210*t,125*t,675*t));
            }
            foam.Tick(time-PopTime, launch, tip, neck);
        }

        internal void Frame(NewYearCut c, NewYearPerformer[] cast)
        {
            foreach (var seat in seats) Show(seat,c.Shot is Titles or Speech);
            Show(mandarin,c.Table);
            bool serves=c.Shot==Pour;
            Show(bottle,c.Table || c.Shot==Take);
            if (c.Shot==Take) OpenBottle(c.Seconds,cast[3].Grip);
            else if (previousTake >= 0)
            {
                previousTake = -1;
                Show(cork,false);
                foam.Hide();
            }
            if (serves)
            {
                float tilt=c.Hold(.32f,1.85f,5.76f,7.41f);
                bottle.SetPositionAndRotation(cast[0].FreeGrip,Quaternion.Euler(0,0,-104*tilt));
                var tip=bottle.position+bottle.up*.217f;
                var surface=cast[0].Rim-Vector3.up*(.092f-.067f*c.Ease(1.86f,5.65f));
                NewYearArt.Pour(stream,tip,surface,c.Hold(1.79f,2.06f,5.56f,5.85f));
            }
            else if (c.Table) bottle.SetPositionAndRotation(OnTable,Quaternion.identity);
            if(!serves) Show(stream,false);
            Show(graver,c.Shot==Bench || c.Shot==Shuffle);
            if (graver.gameObject.activeSelf)
            {
                float lower=c.Shot==Shuffle ? 1 : c.Ease(1.3f,3);
                var table=NewYearWorkshop.Table(c.Song);
                graver.SetPositionAndRotation(c.Shot==Bench && c.Seconds<3 ? cast[2].FreeGrip :
                    table.position+table.rotation*(.95f*Vector3.up), table.rotation*Quaternion.Euler(145-55*lower,0,0));
            }
            Show(carrot,c.Shot==Offer);
            if (carrot.gameObject.activeSelf)
            {
                float bite=c.Hold(7.19f,7.92f,8.45f,9.32f);
                carrot.SetPositionAndRotation(cast[3].FreeGrip,Quaternion.FromToRotation(Vector3.up,
                    Vector3.Lerp(Vector3.up,Vector3.forward,bite)));
                carrot.localScale=Vector3.one*(1-.3f*c.Ease(8.32f,8.47f));
            }
        }

        private static void Show(Transform part,bool visible)
        {
            if(part.gameObject.activeSelf!=visible) part.gameObject.SetActive(visible);
        }
    }
}
