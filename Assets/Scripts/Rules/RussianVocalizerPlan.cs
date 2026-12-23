using System;

namespace BarPromenade
{
    /// <summary>One immutable phone/sample/text timeline shared by sound, reveal and face.</summary>
    public sealed class RussianVocalizerPlan
    {
        private readonly RussianSpeechPhone[] phones;
        private readonly int[] ends;
        private readonly int[] characterSamples;
        public RussianVocalizerVoice Voice { get; }
        public bool Classic { get; }
        public RussianDelivery Delivery { get; }
        public int SampleCount { get; }
        public float DurationSeconds => SampleCount / (float)RussianVocalizerSynthesis.SampleRate;
        public int TextLength => characterSamples.Length;
        internal int PhoneCount => phones.Length;

        internal RussianVocalizerPlan(in RussianVocalizerVoice voice, RussianSpeechPhone[] phones,
            int[] ends, int[] characterSamples, bool classic, RussianDelivery delivery)
        {
            Classic = classic;
            Delivery = delivery;
            Voice = voice; this.phones = phones; this.ends = ends; this.characterSamples = characterSamples;
            SampleCount = ends.Length > 0 ? ends[ends.Length - 1] : 0;
        }

        // Recorded speech shares this clock. Project the authored phone boundaries onto
        // the measured activity, advancing slowly through quiet gaps and closing the mouth.
        private const int Frame = RussianVocalizerSynthesis.SampleRate / 100;
        private readonly bool[] activity;

        public RussianVocalizerPlan AlignRecording(float[] pcm) => new RussianVocalizerPlan(this, pcm);

        private RussianVocalizerPlan(RussianVocalizerPlan source, float[] pcm)
        {
            if (pcm.Length == 0 || source.SampleCount == 0) throw new ArgumentException("Empty speech");
            Voice = source.Voice;
            Delivery = source.Delivery;
            Classic = source.Classic;
            phones = source.phones;
            SampleCount = pcm.Length;
            activity = new bool[(pcm.Length + Frame - 1) / Frame];
            var weights = new int[activity.Length + 1];
            for (int i = 0; i < activity.Length; i++)
            {
                int end = Math.Min((i + 1) * Frame, pcm.Length);
                float energy = 0;
                for (int j = i * Frame; j < end; j++) energy += pcm[j] * pcm[j];
                if (energy > Frame * .00012f)
                {
                    activity[i] = true;
                    if (i > 0) activity[i - 1] = true;
                    if (i + 1 < activity.Length) activity[i + 1] = true;
                }
            }
            for (int i = 0; i < activity.Length; i++) weights[i + 1] = weights[i] + (activity[i] ? 8 : 1);
            ends = Map(source.ends);
            characterSamples = Map(source.characterSamples);

            int[] Map(int[] positions)
            {
                var result = new int[positions.Length];
                int frame = 0;
                for (int i = 0; i < result.Length; i++)
                {
                    double target = positions[i] * (double)weights[^1] / source.SampleCount;
                    while (frame < activity.Length - 1 && weights[frame + 1] < target) frame++;
                    double part = (target - weights[frame]) / (weights[frame + 1] - weights[frame]);
                    result[i] = Math.Min(pcm.Length, (int)Math.Round((frame + part) * Frame));
                }
                return result;
            }
        }

        public int RevealedCharactersAt(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0) return 0;
            if (seconds >= DurationSeconds) return TextLength;
            int sample = (int)Math.Floor(seconds * RussianVocalizerSynthesis.SampleRate + .1);
            int low = 0, high = characterSamples.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (characterSamples[middle] <= sample) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        public bool IsSpeakingAt(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0 || seconds >= DurationSeconds || ends.Length == 0) return false;
            int sample = (int)Math.Floor(seconds * RussianVocalizerSynthesis.SampleRate + .1);
            if (activity != null) return activity[Math.Min(activity.Length - 1, sample / Frame)];
            int low = 0, high = ends.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (ends[middle] <= sample) low = middle + 1;
                else high = middle;
            }
            return low < phones.Length && phones[low].Sound != RussianSpeechSound.Pause;
        }

        public float CharacterTimeSeconds(int charIndex)
        {
            if (charIndex < 0 || charIndex >= characterSamples.Length) throw new ArgumentOutOfRangeException(nameof(charIndex));
            return characterSamples[charIndex] / (float)RussianVocalizerSynthesis.SampleRate;
        }

        internal SpeechExpression ExpressionAt(int index) =>
            SpeechExpression.For(Delivery == RussianDelivery.Auto ? phones[index].Delivery : Delivery);
        internal RussianSpeechPhone PhoneAt(int index) => phones[index];
        internal int StartAt(int index) => index > 0 ? ends[index - 1] : 0;
        internal int LengthAt(int index) => ends[index] - StartAt(index);
    }
}
