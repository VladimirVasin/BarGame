using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityFacadeLife
    {
        // A single voice for the nearest street-facing room. The window and
        // gutter belong to the actual building, even across bank streaming.
        private bool lowerHome;
        private static CityFacadeLife audibleRoom;
        private static AudioSource roomVoice;
        private static CityWorkSoundPath roomPath;
        private static AudioLowPassFilter roomTone;
        private static AudioClip television, fanLoop, drops;

        private static void SilenceRoom()
        {
            if (roomVoice && roomVoice.isPlaying) roomVoice.Stop();
        }

        private static void ReleaseRoomAudio()
        {
            SilenceRoom();
            if (roomVoice) Destroy(roomVoice.gameObject);
            if (television) Destroy(television);
            if (fanLoop) Destroy(fanLoop);
            if (drops) Destroy(drops);
            television = fanLoop = drops = null;
            roomVoice = null;
            roomTone = null;
            audibleRoom = null;
            roomPath = default;
        }

        private void SoundRoom(float seconds, float rain)
        {
            bool drip = gutter && rain > .36f;
            bool fan = !drip && roomFan && seconds >= 1680 && seconds < 5040;
            bool tv = !drip && !fan && seconds >= 4080 && seconds < 5280 &&
                (building.GuaranteedWindowMask & (1UL << window.Uv2SlotId)) != 0;
            float phase = Mathf.Repeat(seconds + key%97, drip ? 5.7f : 29f);
            if (!fan && (!drip && !tv || phase >= (drip ? .95f : 3.76f)))
            {
                SilenceRoom();
                return;
            }

            if (drip && !drops)
                drops = CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WaterworksDrip);
            if (tv && !television)
                television = CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WindowTelevision);
            if (fan && !fanLoop)
            {
                var samples = RecordedFoley.Ventilation();
                fanLoop = AudioClip.Create("Room fan",samples.Length,1,StairwellSoundscapeSynthesis.SampleRate,false);
                fanLoop.SetData(samples,0);
            }
            AudioClip clip = drip ? drops : fan ? fanLoop : television;
            if (!fan && phase >= clip.length) { SilenceRoom(); return; }
            if (!roomVoice)
            {
                roomVoice = Group(details,"Sound at window",Vector3.zero).gameObject.AddComponent<AudioSource>();
                roomVoice.playOnAwake = false;
                roomTone = CityWorkAudio.Configure(roomVoice,false,1400,11,false);
            }
            if (audibleRoom != this || roomVoice.clip != clip)
            {
                SilenceRoom();
                audibleRoom = this;
                roomVoice.transform.SetParent(details,false);
                roomVoice.transform.localPosition = drip ?
                    new Vector3(outlet.x,building.LocalEntranceThreshold.y+.12f,building.LocalEntranceThreshold.z+.24f) :
                    window.LocalCenter;
                roomVoice.clip = clip;
                roomVoice.loop = fan;
                roomTone.cutoffFrequency = drip ? 4100 : 1400;
                roomPath = new CityWorkSoundPath(roomVoice,roomTone);
            }
            float aperture = Mathf.Clamp01(Quaternion.Angle(Quaternion.identity,transom.localRotation)/24f);
            roomVoice.mute = !drip && CityPowerGrid.At(transform.position) <= 0;
            roomPath.Apply(drip ? .094f : (fan ? .042f : .09f)*(.29f+.71f*aperture),transform);
            if (!roomVoice.isPlaying)
            {
                roomVoice.time = fan ? Mathf.Repeat(seconds,clip.length) : phase;
                roomVoice.Play();
            }
        }
    }
}
