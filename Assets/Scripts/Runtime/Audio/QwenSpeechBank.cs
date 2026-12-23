using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace BarPromenade
{
    // Desktop players load the small index once. A leased worker reads only its own PCM range.
    internal sealed class QwenSpeechBank
    {
        internal readonly struct Take
        {
            internal readonly string Voice, File;
            internal readonly int Offset, Samples;

            internal Take(string voice, string file, int offset, int samples)
            {
                Voice = voice;
                File = file;
                Offset = offset;
                Samples = samples;
            }

            internal float[] Read(int budget, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                int length = checked(Samples * 2);
                byte[] bytes = ArrayPool<byte>.Shared.Rent(length);
                var pcm = new float[Samples];
                try
                {
                    using var stream = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read);
                    stream.Position = Offset;
                    int start = 0;
                    while (start < length)
                    {
                        token.ThrowIfCancellationRequested();
                        int read = stream.Read(bytes, start, length - start);
                        if (read == 0) throw new EndOfStreamException(File);
                        start += read;
                    }
                    for (int i = 0; i < Samples; i++)
                        pcm[i] = unchecked((short)(bytes[2 * i] | bytes[2 * i + 1] << 8)) / 32768f;
                }
                finally { ArrayPool<byte>.Shared.Return(bytes); }
                token.ThrowIfCancellationRequested();
                return Samples <= budget ? pcm : Fit(pcm, budget, token);
            }
        }

        private static QwenSpeechBank current;
        internal static QwenSpeechBank Current => current ??= new QwenSpeechBank();
        private readonly Dictionary<string, string> cast = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<Take>> lines = new(StringComparer.Ordinal);
        internal int TakeCount { get; }
        internal string VoiceFor(string id) => cast[id];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        private QwenSpeechBank()
        {
            using var roles = new StringReader(Resources.Load<TextAsset>("Audio/QwenCast").text);
            while (roles.ReadLine() is string row)
            {
                int comma = row.IndexOf(',');
                cast.Add(row.Substring(0, comma), row.Substring(comma + 1));
            }
            var asset = Resources.Load<TextAsset>("Audio/QwenSpeech");
            if (!asset) return;
            using var reader = new BinaryReader(new MemoryStream(asset.bytes, false));
            if (reader.ReadUInt32() != 0x31555251 || reader.ReadInt32() != RussianVocalizerSynthesis.SampleRate)
                throw new InvalidDataException("Unexpected Russian speech index");
            TakeCount = reader.ReadInt32();
            string voice = null, path = null;
            for (int i = 0; i < TakeCount; i++)
            {
                string id = Encoding.ASCII.GetString(reader.ReadBytes(3));
                if (voice != id)
                {
                    voice = id;
                    path = Path.Combine(Application.streamingAssetsPath, "QwenRu", voice + ".bytes");
                }
                int offset = reader.ReadInt32(), samples = reader.ReadInt32();
                if (offset < 0 || samples <= 0 || samples > 12 * RussianVocalizerSynthesis.SampleRate)
                    throw new InvalidDataException("Invalid Russian speech range");
                string text = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
                if (!lines.TryGetValue(text, out var choices)) lines.Add(text, choices = new List<Take>(1));
                choices.Add(new Take(voice, path, offset, samples));
            }
        }

        internal static string KioskRole(int seat) =>
            "ridge.kiosk.table." + (seat / RidgeKioskCourtPlan.PlacesPerTable) + (seat % 2 == 0 ? ".a" : ".b");

        internal bool TryFind(string role, string text, out Take take)
        {
            take = default;
            if (string.IsNullOrEmpty(text)) return false;
            if (!lines.TryGetValue(text, out var choices))
            {
                // The localized PlayStation label and the keyboard-independent gamepad line share a take.
                if (!text.Contains('×') || !lines.TryGetValue(text.Replace('×', 'X'), out choices)) return false;
            }
            if (role == NpcVoiceCatalog.HeroMutterDesignId) role = "hero";
            if (role == NpcVoiceCatalog.MotherDesignId) role = "mothers_house.mother";
            if (role != null && cast.TryGetValue(role, out string voice))
            {
                foreach (var candidate in choices)
                    if (candidate.Voice == voice) { take = candidate; return true; }
                return false;
            }
            // Legacy staged speakers sometimes supply a model alias. Only an unambiguous
            // recording may be resolved by text alone. Shared exchanges require a role.
            if (choices.Count != 1) return false;
            take = choices[0];
            return true;
        }

        // Waveform-similarity overlap/add. Skip time between voiced grains without changing
        // their sampling rate. Anchor both edges so a short window still gets the final word.
        private static float[] Fit(float[] input, int length, CancellationToken token)
        {
            int hop = Math.Min(480, length / 3);
            int last = length - 2 * hop;
            var output = new float[length];
            Array.Copy(input, output, 2 * hop);
            int previous = 0;
            for (int dest = Math.Min(hop, last); ; dest = Math.Min(last, dest + hop))
            {
                token.ThrowIfCancellationRequested();
                int source = input.Length - (length - dest);
                int overlap = 2 * hop + previous - dest;
                if (dest != last)
                {
                    int expected = (int)((long)dest * (input.Length - 2 * hop) / last);
                    int limit = Math.Min(input.Length - 2 * hop, expected + 240);
                    double best = double.NegativeInfinity;
                    for (int trial = Math.Max(0, expected - 240); trial <= limit; trial += 2)
                    {
                        double product = 0, power = 1e-6;
                        for (int j = 0; j < overlap; j += 4)
                        {
                            double sample = input[trial + j];
                            product += sample * output[dest + j];
                            power += sample * sample;
                        }
                        double similarity = product / Math.Sqrt(power);
                        if (similarity > best) { best = similarity; source = trial; }
                    }
                }
                for (int i = 0; i < overlap; i++)
                {
                    float weight = (i + 1f) / overlap;
                    output[dest + i] += (input[source + i] - output[dest + i]) * weight;
                }
                Array.Copy(input, source + overlap, output, dest + overlap, 2 * hop - overlap);
                if (dest == last) return output;
                previous = dest;
            }
        }
    }
}
