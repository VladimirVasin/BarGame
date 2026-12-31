using System;
using UnityEngine;

namespace BarPromenade
{
    // Four independent voice leases, one shared subtitle even when everybody shouts.
    internal sealed class NewYearSpeech : IDisposable
    {
        private readonly NpcSpeechBubbleView subtitles;
        private readonly Transform[] heads;
        private readonly QwenSpeechBank bank = QwenSpeechBank.Current;

        internal NewYearSpeech(Camera camera, Transform[] heads, TMPro.TextMeshPro caption)
        {
            this.heads = heads;
            NpcSpeechVoice.EnsureInstalled();
            subtitles = camera.gameObject.AddComponent<NpcSpeechBubbleView>();
            subtitles.Initialize(camera);
            subtitles.SubtitleBottom = RetroUiTheme.LogicalHeight - 28f;
            subtitles.BindCameraSubtitles(caption, new Color32(2, 3, 6, 247));
            for (int i = 0; i < heads.Length; i++)
            {
                string id = i == 0 ? NpcVoiceCatalog.HeroMutterDesignId : NewYearScript.Roles[i];
                var gender = i is 2 or 3 ? RussianVocalizerGender.Female : RussianVocalizerGender.Male;
                subtitles.DeclareSpeaker(new NpcSpeaker(heads[i], heads[i], id, NpcEarshotProfile.Shout, gender));
            }
        }

        internal float Duration(NewYearSpecialRoot.Act act, int line)
        {
            var (actor,key)=NewYearScript.Sections[(int)act][line];
            string text = LocalizationService.Get(key);
            int first = actor == NewYearScript.All ? 0 : actor;
            int end = actor == NewYearScript.All ? heads.Length : actor + 1;
            float duration = 0f;
            for (int i = first; i < end; i++)
            {
                if (!bank.TryFind(NewYearScript.Roles[i], text, out var take))
                    throw new InvalidOperationException($"Missing New Year recording {key} for {NewYearScript.Roles[i]}");
                duration = Mathf.Max(duration, (float)take.Samples / RussianVocalizerSynthesis.SampleRate);
            }
            return duration;
        }

        internal void Play(NewYearSpecialRoot.Act act, int line, float duration)
        {
            var (actor,key)=NewYearScript.Sections[(int)act][line];
            // Let the last syllable of the toast finish under Yulia's first
            // word, but give her the shared subtitle as soon as she cuts in.
            bool interrupt = act==NewYearSpecialRoot.Act.Friends && line==NewYearScript.Question;
            if (!interrupt) subtitles.DismissAll();
            string text = LocalizationService.Get(key);
            subtitles.HeldSubtitle = interrupt ? text : null;
            // Keep the native PCM length even when both workers are reading the chorus.
            float window = duration + NpcSpeechBubbleView.SynthesisStartupGraceSeconds + .06f;
            for (int i = 0; i < heads.Length; i++)
                if (actor == NewYearScript.All || actor == i)
                    subtitles.ShowAt(heads[i], text, Time.unscaledTime, window);
        }

        internal void ClearQuestion() => subtitles.HeldSubtitle = null;

        internal SpeechFaceSample Sample(int actor) =>
            subtitles.TryGetSpeechFaceSample(heads[actor], out var sample) ? sample : default;

        public void Dispose()
        {
            if (!subtitles) return;
            subtitles.DismissAll();
            foreach (Transform head in heads) subtitles.WithdrawSpeaker(head);
            UnityEngine.Object.Destroy(subtitles);
        }
    }
}
