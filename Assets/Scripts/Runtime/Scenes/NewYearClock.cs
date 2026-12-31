using UnityEngine;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    internal sealed class NewYearClock
    {
        private readonly Transform dial, hour, minute, second;
        private readonly AudioSource chime;
        private float previous = float.NegativeInfinity;

        internal NewYearClock(Transform chalet, NewYearArt art)
        {
            dial = art.Place("GableClock", chalet, new Vector3(0,5.18f,0));
            hour = Hand("HourHand");
            minute = Hand("MinuteHand");
            second = Hand("SecondHand");

            Transform Hand(string name)
            {
                // Leave the import rotation and unit scale on the renderer.
                var pivot = new GameObject(name + "Pivot").transform;
                pivot.SetParent(dial, false);
                dial.Find(name).SetParent(pivot, true);
                return pivot;
            }

            chime = dial.gameObject.AddComponent<AudioSource>();
            chime.playOnAwake = false;
            chime.clip = Resources.Load<AudioClip>("NewYearSet/MidnightBell");
            chime.panStereo = -.18f;
            GameAudioMixer.Route(chime, GameAudioGroup.SfxWorld);
        }

        // Both sets use the same ChaletB facade at different snow elevations.
        // Keep one mechanism and bell, with the flange flush against either gable.
        internal void Mount(Transform chalet)
        {
            if (dial.parent != chalet) dial.SetParent(chalet, false);
        }

        // Mechanical escapement. In the last fraction of second 59 the
        // minute wheel advances by one whole mark with the seconds wheel.
        internal void Tick(float fromMidnight)
        {
            float whole = Floor(fromMidnight);
            float step = NewYearCut.Smooth(.78f, 1f, fromMidnight-whole);
            float minutes = Floor(whole / 60f);
            if (whole - 60*minutes == 59) minutes += step;
            hour.localRotation = Quaternion.AngleAxis(-.5f*minutes,Vector3.forward);
            minute.localRotation = Quaternion.AngleAxis(-6*minutes,Vector3.forward);
            second.localRotation = Quaternion.AngleAxis(-6*(whole+step),Vector3.forward);

            // Let the tails overlap. Never stack missed strikes on a seek.
            if (fromMidnight < previous) chime.Stop();
            if (fromMidnight >= 11 || previous >= 11)
                chime.volume = 1-NewYearCut.Smooth(11.4f,12.45f,fromMidnight);
            if (whole >= 0 && whole < 12 && previous < whole && fromMidnight-whole < .25f)
            {
                float gain = whole == 0 ? .35f : whole < 3 ? .24f : .29f;
                chime.PlayOneShot(chime.clip, gain);
            }
            previous = fromMidnight;
        }
    }
}
