using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityIndustrialLife
    {
        // One moving contact at a bay and one at the shuttle. Refrigeration
        // uses the same local voice slot as a bay, never a city-wide loop.
        private static readonly AudioClip[] Clips = new AudioClip[5];
        private AudioSource voice, rail;
        private CityWorkSoundPath path, railPath;

        private static void ReleaseClips()
        {
            for (int i = 0; i < Clips.Length; i++)
            {
                if (Clips[i]) Destroy(Clips[i]);
                Clips[i] = null;
            }
        }

        private static void StopSound(AudioSource source)
        {
            if (source && source.isPlaying) source.Stop();
        }

        private void Silence()
        {
            StopSound(voice);
            StopSound(rail);
        }

        private static AudioSource Speaker(Transform parent, int kind, out CityWorkSoundPath soundPath)
        {
            var source = CityIndustrialModels.Node(parent,"Machine contact").gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = kind == 4;
            soundPath = new CityWorkSoundPath(source,
                CityWorkAudio.Configure(source,false,kind == 4 ? 1550 : kind == 3 ? 3100 : 5200,14,false));
            return source;
        }

        private void FanSound(float range, bool paused, float seconds)
        {
            if (range > 196 || paused)
            {
                StopSound(voice);
                return;
            }
            if (!voice)
            {
                voice = Speaker(fittings,4,out path);
                voice.transform.localPosition = focus;
            }
            if (!Clips[4])
            {
                float[] samples = RecordedFoley.Ventilation();
                Clips[4] = AudioClip.Create("Cold room fans",samples.Length,1,StairwellSoundscapeSynthesis.SampleRate,false);
                Clips[4].SetData(samples,0);
            }
            path.Apply(.075f, transform);
            if (!voice.isPlaying)
            {
                voice.clip = Clips[4];
                voice.time = Mathf.Repeat(seconds, voice.clip.length);
                voice.Play();
            }
        }

        private void Contact(Transform source, int kind, bool strike, float range, float seconds, bool paused, bool conveyor)
        {
            if (paused || wasPaused || range > 196 || lastTime < 0 || seconds < lastTime || seconds-lastTime > .5f)
            {
                StopSound(conveyor ? rail : voice);
                return;
            }
            if (!strike) return;
            if (!Clips[kind]) Clips[kind] = CityCanneryController.CreateProcessContactClip(kind, 1741);
            if (conveyor)
            {
                if (!rail) rail = Speaker(source,kind,out railPath);
                railPath.ApplyContact(.17f, transform);
                rail.clip = Clips[kind];
                rail.Play();
            }
            else
            {
                if (!voice) voice = Speaker(source,kind,out path);
                path.ApplyContact(kind == 3 ? .10f : .15f, transform);
                voice.clip = Clips[kind];
                voice.Play();
            }
        }
    }
}
