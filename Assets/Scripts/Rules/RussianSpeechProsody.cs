using System;
using System.Collections.Generic;
using System.Text;

namespace BarPromenade
{
    public enum RussianIntonation { Statement, Answer, Question, WhQuestion, Command, Continuation, Exclamation, Trailing }
    public enum RussianDelivery { Auto, Neutral, Tired, Irritated, Displeased, Uncertain, Surprised, Calm, Tense }

    public static class RussianSpeechProsody
    {
        // Only text-derived cues are cached. A performance override belongs to a
        // prepared line, never to the shared phonetic plan or speaker identity.
        internal static void Analyze(List<RussianSpeechPhone> phones, List<string> words)
        {
            int first = 0;
            while (first < phones.Count)
            {
                if (phones[first].Sound == RussianSpeechSound.Pause) { first++; continue; }
                int last = first, focus = -1, question = -1, command = -1;
                int word = phones[first].WordIndex;
                bool interrogativeParticle = false;
                while (true)
                {
                    RussianSpeechPhone phone = phones[last];
                    string token = words[phone.WordIndex];
                    if (token == "ли") interrogativeParticle = true;
                    if (phone.Stressed)
                    {
                        if (!interrogativeParticle) focus = last;
                        if (question < 0 && IsQuestionWord(token)) question = last;
                        if (command < 0 && phone.WordIndex <= word + 1 && IsImperative(token)) command = last;
                    }
                    if (phone.Ending != RussianCadence.None || last + 1 == phones.Count) break;
                    last++;
                }

                RussianCadence end = phones[last].Ending;
                bool asking = end == RussianCadence.Question ||
                    (end == RussianCadence.None && (question >= 0 || interrogativeParticle));
                bool compact = phones[last].WordIndex == word && (words[word] is
                    "да" or "нет" or "ладно" or "понял" or "хорошо" or "конечно" or "ага" or "ясно");
                RussianIntonation tone;
                if (asking && question >= 0)
                {
                    tone = RussianIntonation.WhQuestion;
                    focus = question;
                }
                else if (asking) tone = RussianIntonation.Question;
                else if (end == RussianCadence.Trailing) tone = RussianIntonation.Trailing;
                else if (end == RussianCadence.Continuation) tone = RussianIntonation.Continuation;
                else if (end == RussianCadence.Exclamation) tone = RussianIntonation.Exclamation;
                else if (command >= 0)
                {
                    tone = RussianIntonation.Command;
                    focus = command;
                }
                else if (compact)
                    tone = RussianIntonation.Answer;
                else tone = RussianIntonation.Statement;

                RussianDelivery delivery = InferDelivery(words[word], tone);
                bool nextStressed = false;
                for (int i = last; i >= first; i--)
                {
                    RussianSpeechPhone p = phones[i];
                    bool vowel = p.CanonicalSound >= RussianSpeechSound.A && p.CanonicalSound <= RussianSpeechSound.E;
                    bool pretonic = vowel && !p.Stressed && nextStressed;
                    float length = p.DurationSeconds;
                    if (p.Sound == RussianSpeechSound.Pause)
                    {
                        // Keep real boundaries, but avoid an identical glottal restart on every space.
                        if (length <= .041f) length = .014f;
                        nextStressed = false;
                    }
                    else
                    {
                        if (vowel)
                        {
                            length *= p.Stressed ? (i == focus ? 1.04f : .88f) : pretonic ? .95f : .79f;
                            nextStressed = p.Stressed;
                        }
                        if (tone == RussianIntonation.Trailing && i >= focus) length *= 1.24f;
                        if (tone == RussianIntonation.Command || compact) length *= .91f;
                        if (i < focus && last - first > 22) length *= .94f;
                    }
                    phones[i] = new RussianSpeechPhone(p, tone, delivery, i == focus, pretonic, length);
                }
                first = last + 1;
            }
        }

        private static bool IsQuestionWord(string word) => word is
            "кто" or "что" or "где" or "куда" or "откуда" or "когда" or "зачем" or "почему" or "как" or
            "сколько" or "чей" or "чья" or "чьи" or "чьё" or "кого" or "кому" or "чего" or "чем" or
            "какой" or "какая" or "какие" or "какое" or "который" or "какого" or "какую" or "чему";

        private static bool IsImperative(string word) => word is
            "давай" or "давайте" or "садись" or "садитесь" or "бери" or "возьми" or "иди" or "идите" or
            "смотри" or "смотрите" or "подожди" or "постой" or "стой" or "оставь" or "дай" or "скажи" or
            "слушай" or "поставь" or "поверни" or "подвинь" or "открой" or "закрой" or "держи" or
            "убери" or "оглянись" or "пошли" or "хватит" or "принеси" or "проходи" or "дождись";

        private static RussianDelivery InferDelivery(string first, RussianIntonation tone) => first switch
        {
            "устал" or "устала" or "устали" or "выдохся" => RussianDelivery.Tired,
            "отстань" or "заткнись" or "хватит" => RussianDelivery.Irritated,
            "надоело" or "достало" or "мерзость" => RussianDelivery.Displeased,
            "кажется" or "пожалуй" or "наверное" or "вроде" => RussianDelivery.Uncertain,
            "неужели" or "ого" or "разве" => RussianDelivery.Surprised,
            "спокойно" or "потише" or "тихо" => RussianDelivery.Calm,
            "берегись" or "осторожно" or "стой" when tone == RussianIntonation.Exclamation => RussianDelivery.Tense,
            _ => RussianDelivery.Neutral
        };

        public static string MarkStress(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            int length = Math.Min(text.Length, RussianSpeechPhonetics.MaximumTextLength);
            var result = new StringBuilder(length + 16);
            int start = 0;
            foreach (RussianSpeechPhone phone in RussianSpeechPhonetics.Plan(text))
            {
                if (!phone.Stressed) continue;
                int end = phone.TextStart + 1;
                result.Append(text, start, end - start);
                if (end == length || text[end] != '\u0301') result.Append('\u0301');
                start = end;
            }
            return result.Append(text, start, length - start).ToString();
        }
    }

    internal readonly struct SpeechExpression
    {
        public readonly double Length, Pitch, Range, Pressure, Clarity;
        private SpeechExpression(double length, double pitch, double range, double pressure, double clarity)
        {
            Length = length; Pitch = pitch; Range = range; Pressure = pressure; Clarity = clarity;
        }

        public static SpeechExpression For(RussianDelivery delivery) => delivery switch
        {
            RussianDelivery.Tired => new SpeechExpression(1.12, .94, .72, -.18, -.13),
            RussianDelivery.Irritated => new SpeechExpression(.92, 1.05, 1.16, .22, .14),
            RussianDelivery.Displeased => new SpeechExpression(1.04, .95, .86, .13, .05),
            RussianDelivery.Uncertain => new SpeechExpression(1.09, 1.02, 1.12, -.09, -.07),
            RussianDelivery.Surprised => new SpeechExpression(.97, 1.09, 1.32, .07, .08),
            RussianDelivery.Calm => new SpeechExpression(1.06, .98, .82, -.08, .02),
            RussianDelivery.Tense => new SpeechExpression(.94, 1.04, .88, .19, .18),
            _ => new SpeechExpression(1, 1, 1, 0, 0)
        };
    }
}
