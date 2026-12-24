using UnityEngine;

namespace BarPromenade
{
    // The substation and a local contactor are separate emitters. No one-shots
    // on resume, teleporting into a dark block, loading or skipping the night.
    internal sealed class CityPowerSound : MonoBehaviour
    {
        private CityPowerGrid owner;
        private AudioSource breaker, local, bed;
        private int room, lastLine, day;
        private bool interior, ready, paused;
        private double previous;
        private Vector3 station;
        private float previousPower;
        private static AudioSource Voice(Transform parent, string label, string clip, float range, bool inside)
        {
            var point = CityWatchKit.Mount(parent, label, Vector3.zero, Quaternion.identity);
            var source = point.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = Resources.Load<AudioClip>("Audio/" + clip);
            CityWorkAudio.Configure(source, inside, inside ? 1800 : 4500, range, label == "Substation trip");
            return source;
        }

        internal void Initialize(Vector3 location, bool indoors, int line)
        {
            owner = GetComponent<CityPowerGrid>();
            station = location;
            room = line;
            interior = indoors;
            breaker = Voice(transform, "Substation trip", "GridBreaker", 780, indoors);
            local = Voice(transform, "Line relay", "GridBreaker", 40, indoors);
            bed = Voice(transform, "Transformer", "GridHum", 38, indoors);
            bed.loop = true;
            bed.volume = 0;
            breaker.transform.position = bed.transform.position = location + Vector3.up * 1.8f;
            if (interior)
            {
                breaker.spatialBlend = .25f;
                breaker.transform.localPosition = new Vector3(0, 2, 0);
                bed.transform.localPosition = new Vector3(0, 2, 0);
            }
        }

        private void LateUpdate()
        {
            if (!breaker || CityPowerGrid.Active != owner) return;
            bool freeze = GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning || AudioListener.pause;
            if (freeze != paused)
            {
                paused = freeze;
                if (freeze) { breaker.Pause(); local.Pause(); bed.Pause(); }
                else { breaker.UnPause(); local.UnPause(); bed.UnPause(); }
            }
            if (freeze) return;
            var listener = WorldSoundListener.Active;
            Vector3 ear = listener ? listener.Ear : transform.position;
            double now = GameSessionState.GameTimeOfDayMinutes;
            int today = GameSessionState.GameDayIndex;
            double delta = now - previous + (today - day) * 1440d;
            bool adjacent = ready && delta >= 0 && delta < 1.25;
            int line = interior ? room : CityPowerGrid.Line(ear);
            float voltage = CityPowerGrid.Supply(line);
            if (!adjacent) { breaker.Stop(); local.Stop(); }
            else
            {
                bool trip = today != day;
                if (trip || (previous < 240 && now >= 240))
                {
                    breaker.volume = interior ? .17f : .86f;
                    breaker.pitch = trip ? .59f : .76f;
                    breaker.PlayDelayed(interior ? .42f : Vector3.Distance(ear,station) / 343f);
                }
                if (lastLine == line && ((previousPower >= .2f) != (voltage >= .2f) ||
                    (previous < 1439.34 && now >= 1439.34)))
                {
                    local.transform.position = interior ? ear + Vector3.up :
                        new Vector3(Mathf.Round(ear.x / 16) * 16, ear.y + 2, Mathf.Round(ear.z / 16) * 16);
                    local.volume = interior ? .42f : .52f;
                    local.pitch = 1.15f + line % 5 * .08f;
                    local.Play();
                }
            }
            float supply = interior ? voltage : CityPowerGrid.At(station);
            bed.volume = supply * (interior ? .023f : .085f);
            bed.pitch = .72f + .28f * supply;
            if (supply > 0 && !bed.isPlaying) bed.Play();
            else if (supply == 0 && bed.isPlaying) bed.Stop();
            ready = true;
            day = today;
            previous = now;
            lastLine = line;
            previousPower = voltage;
        }

        private void OnDisable()
        {
            ready = paused = false;
            if (breaker) { breaker.Stop(); local.Stop(); bed.Stop(); }
        }
    }
}
