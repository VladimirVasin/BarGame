using System;
using System.Collections.Generic;

namespace BarPromenade
{
    public enum RussianSpeechSound
    {
        Pause, A, O, U, I, Y, E, P, B, T, D, K, G, F, V, S, Z, Sh, Zh,
        Sch, Ch, Ts, H, M, N, L, R, J
    }

    internal enum RussianCadence : byte { None, Continuation, Trailing, Statement, Exclamation, Question }

    public readonly struct RussianSpeechPhone
    {
        public readonly RussianSpeechSound Sound;
        public readonly bool Soft;
        public readonly bool Stressed;
        internal readonly RussianCadence Ending;
        public readonly RussianIntonation Intonation;
        public readonly RussianDelivery Delivery;
        public readonly bool Focus;
        internal readonly bool Pretonic;

        internal RussianSpeechPhone(in RussianSpeechPhone phone, RussianIntonation tone,
            RussianDelivery delivery, bool focus, bool pretonic, float duration)
        {
            this = phone;
            Intonation = tone;
            Delivery = delivery;
            Focus = focus;
            Pretonic = pretonic;
            DurationSeconds = duration;
        }
        public readonly float DurationSeconds;
        public readonly RussianSpeechSound CanonicalSound;
        public readonly int TextStart;
        public readonly int TextEnd;
        public readonly int WordIndex;

        public RussianSpeechPhone(RussianSpeechSound sound, bool soft, bool stressed,
            float durationSeconds)
            : this(sound, soft, stressed, durationSeconds, sound, -1, -1, 0) { }

        public RussianSpeechPhone(RussianSpeechSound sound, bool soft, bool stressed,
            float durationSeconds, RussianSpeechSound canonicalSound, int textStart, int textEnd, int wordIndex)
        {
            this = default;
            Sound = sound;
            Soft = soft;
            Stressed = stressed;
            DurationSeconds = durationSeconds;
            CanonicalSound = canonicalSound;
            TextStart = textStart;
            TextEnd = textEnd;
            WordIndex = wordIndex;
            Ending = RussianCadence.None;
        }

        internal RussianSpeechPhone(in RussianSpeechPhone phone, RussianCadence ending)
        {
            this = phone;
            Ending = ending;
        }
    }

    /// <summary>
    /// Bounded, approximate Russian pronunciation shared by speech and the menu lab.
    /// Explicit acute and ё precede contextual and lexical stress. Unknown words
    /// fall back to the penultimate vowel. No scene state enters the cache.
    /// </summary>
    public static class RussianSpeechPhonetics
    {
        public const int MaximumTextLength = 240;

        // Zero-based vowel ordinal, rather than a letter offset: ё is retained.
        private static readonly Dictionary<string, int> Stress =
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { "хорошо", 2 }, { "сейчас", 1 }, { "подам", 1 },
                { "маршрут", 1 }, { "отменили", 2 }, { "равно", 1 },
                { "бензин", 1 }, { "повода", 0 }, { "последний", 1 },
                { "уже", 1 }, { "или", 0 }, { "будет", 0 },
                { "привет", 1 }, { "спасибо", 1 }, { "пожалуйста", 1 },
                { "здравствуй", 0 }, { "здравствуйте", 0 }, { "сегодня", 1 },
                { "завтра", 0 }, { "вчера", 1 }, { "потом", 1 },
                { "теперь", 1 }, { "немного", 1 }, { "домой", 1 },
                { "говорит", 2 }, { "говорить", 2 }, { "человек", 2 },
                { "человека", 2 }, { "можно", 0 }, { "нельзя", 1 },
                { "нужно", 0 }, { "семья", 1 }, { "семя", 0 },
                { "меня", 1 }, { "тебя", 1 }, { "себя", 1 },
                { "меню", 1 }, { "голос", 0 }, { "голоса", 2 },
                { "первый", 0 }, { "второй", 1 }, { "фраза", 0 },
                { "фразы", 0 }, { "молоко", 2 }, { "дорога", 1 },
                { "работа", 1 }, { "работы", 1 }, { "ничего", 2 },
                { "чего", 1 }, { "кого", 1 }, { "того", 1 },
                { "этого", 0 }, { "его", 1 }, { "почему", 2 },
                { "тебе", 1 }, { "него", 1 }, { "опять", 1 }, { "пока", 1 },
                { "сюда", 1 }, { "туда", 1 }, { "куда", 1 }, { "когда", 1 },
                { "она", 1 }, { "они", 1 }, { "один", 1 }, { "одна", 1 }, { "одной", 1 },
                { "утра", 1 }, { "окна", 1 }, { "другой", 1 }, { "такой", 1 },
                { "была", 1 }, { "тогда", 1 }, { "собой", 1 }, { "никто", 1 },
                { "обед", 1 }, { "возьми", 1 }, { "давно", 1 }, { "лежит", 1 },
                { "пешком", 1 }, { "ключи", 1 }, { "зайду", 1 }, { "почти", 1 },
                { "давай", 1 }, { "пакет", 1 }, { "рукав", 1 }, { "сосед", 1 },
                { "пальто", 1 }, { "всегда", 1 }, { "моя", 1 }, { "мои", 1 },
                { "скрипит", 1 }, { "зато", 1 }, { "вино", 1 }, { "иди", 1 },
                { "скажи", 1 }, { "приду", 1 }, { "садись", 1 }, { "совсем", 1 },
                { "бокал", 1 }, { "пустой", 1 }, { "очередь", 0 }, { "ящики", 0 },
                { "новые", 0 }, { "капитан", 2 }, { "выходной", 2 }, { "рукава", 2 },
                { "говорят", 2 }, { "говорил", 2 }, { "отнесу", 2 }, { "намочил", 2 },
                { "поверни", 2 }, { "зерно", 1 }, { "закрыть", 1 }, { "остановка", 2 },
                { "дела", 1 }, { "вода", 1 }, { "воды", 1 }, { "билет", 1 },
                { "ремень", 1 }, { "лежат", 1 }, { "принять", 1 }, { "смотри", 1 },
                { "кому", 1 }, { "возьму", 1 }, { "спина", 1 }, { "свои", 1 },
                { "одни", 1 }, { "утру", 1 }, { "держу", 1 }, { "налью", 1 },
                { "пришлось", 1 }, { "стоят", 1 }, { "большой", 1 }, { "окно", 1 },
                { "смотреть", 1 }, { "оставь", 1 }, { "тобой", 1 }, { "тяни", 1 },
                { "себе", 1 }, { "пора", 1 }, { "игра", 1 }, { "твоя", 1 },
                { "одну", 1 }, { "одно", 1 }, { "беру", 1 }, { "стучит", 1 },
                { "жена", 1 }, { "купил", 1 }, { "бывай", 1 }, { "носки", 1 },
                { "сырой", 1 }, { "карман", 1 }, { "идти", 1 }, { "бери", 1 },
                { "поел", 1 }, { "купить", 1 }, { "скажу", 1 }, { "другого", 1 },
                { "заново", 0 }, { "держится", 0 }, { "некому", 0 }, { "новую", 0 },
                { "партию", 0 }, { "городе", 0 }, { "сторону", 0 }, { "партия", 0 },
                { "старую", 0 }, { "мокрые", 0 }, { "ящиков", 0 }, { "мягкого", 0 },
                { "одному", 2 }, { "воротник", 2 }, { "увезли", 2 }, { "инструмент", 2 },
                { "начинать", 2 }, { "привезли", 2 }, { "наверху", 2 }, { "подожду", 2 },
                { "далеко", 2 }, { "наконец", 2 }, { "никого", 2 }, { "принесу", 2 },
                { "подойду", 2 }, { "повторю", 2 }, { "недалеко", 3 }, { "шатается", 1 },
                { "потому", 2 }, { "ещё", 1 }, { "жду", 0 },
                { "есть", 0 }, { "нет", 0 }, { "рейс", 0 },
                { "был", 0 }, { "я", 0 }, { "всё", 0 }
            };

        /// <summary>
        /// Allocation-free admission check; silent signs alone are not speech.
        /// Ignored text beyond the input bound cannot admit audio.
        /// </summary>
        public static bool HasRussianSpeech(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int length = Math.Min(text.Length, MaximumTextLength);
            for (int i = 0; i < length; i++)
            {
                char value = text[i];
                if (((value >= 'а' && value <= 'я') || (value >= 'А' && value <= 'Я') ||
                    value == 'ё' || value == 'Ё') && value != 'ь' && value != 'ъ' &&
                    value != 'Ь' && value != 'Ъ') return true;
            }
            return false;
        }

        public static IReadOnlyList<RussianSpeechPhone> Plan(string text) => Plan(text, false);

        internal static IReadOnlyList<RussianSpeechPhone> Plan(string text, bool classic)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<RussianSpeechPhone>();
            string bounded = text.Substring(0, Math.Min(text.Length, MaximumTextLength))
                .ToLowerInvariant();
            var phones = new List<RussianSpeechPhone>(bounded.Length + 8);
            var words = classic ? null : new List<string>();
            float pendingPause = 0f;
            int pendingStart = 0;
            int wordIndex = 0;
            int groupStart = 0;
            bool linked = false;
            int index = 0;
            while (index < bounded.Length)
            {
                char value = bounded[index];
                if (!IsRussianLetter(value))
                {
                    // Punctuation belongs to the preceding speech even if no pause
                    // follows it. Keep the question in combinations such as «?!».
                    RussianCadence ending = Cadence(value);
                    if (!classic && (value == '…' ||
                        (value == '.' && index + 2 < bounded.Length && bounded[index + 1] == '.' && bounded[index + 2] == '.')))
                    {
                        if (value == '.') index += 2;
                        ending = RussianCadence.Trailing;
                    }
                    int last = phones.Count - 1;
                    if (last >= 0 && ending > phones[last].Ending)
                        phones[last] = new RussianSpeechPhone(phones[last], ending);
                    if (pendingPause <= 0f) pendingStart = index;
                    float gap = ending == RussianCadence.Trailing ? .38f : value == '…' || ending >= RussianCadence.Statement ? .30f :
                        ending == RussianCadence.Continuation ? .17f : .040f;
                    pendingPause = Math.Max(pendingPause, gap);
                    index++;
                    continue;
                }

                int wordStart = index++;
                while (index < bounded.Length &&
                    (IsRussianLetter(bounded[index]) || bounded[index] == '\u0301')) index++;
                string markedWord = bounded.Substring(wordStart, index - wordStart);
                int start = phones.Count;
                bool adjacent = !classic && start > 0 && pendingPause == .040f &&
                    OnlySpaces(bounded, pendingStart, wordStart);
                bool enclitic = adjacent && (markedWord is "же" or "ли" or "бы" or "ж" or "б");
                bool hasPause = !linked && !enclitic && start > 0 && pendingPause > 0f;
                if (hasPause) phones.Add(new RussianSpeechPhone(
                    RussianSpeechSound.Pause, false, false, pendingPause,
                    RussianSpeechSound.Pause, pendingStart, wordStart, wordIndex));
                int wordPhoneStart = phones.Count;
                if (!linked) groupStart = wordPhoneStart;
                linked = JoinsNext(markedWord, bounded, index, classic);
                string previous = adjacent ? words[wordIndex - 1] : null;
                string next = !classic && (markedWord is "стоит" or "стоят" or "замок") ? NextWord(bounded, index) : null;
                AppendWord(markedWord, phones, wordStart, wordIndex, linked || enclitic, classic, previous, next);
                if (phones.Count == wordPhoneStart)
                {
                    if (hasPause) phones.RemoveAt(start);
                }
                else
                {
                    if (!linked) AssimilateWord(phones, groupStart);
                    pendingPause = 0f;
                    words?.Add(markedWord.Replace("\u0301", string.Empty));
                    wordIndex++;
                }
            }
            if (!classic) RussianSpeechProsody.Analyze(phones, words);
            return phones;
        }

        private static bool OnlySpaces(string text, int start, int end)
        {
            for (int i = start; i < end; i++)
                if (text[i] != ' ' && text[i] != '\u00a0') return false;
            return true;
        }

        private static string NextWord(string text, int index)
        {
            while (index < text.Length && (text[index] == ' ' || text[index] == '\u00a0')) index++;
            int start = index;
            while (index < text.Length && IsRussianLetter(text[index])) index++;
            return text.Substring(start, index - start);
        }

        private static bool JoinsNext(string word, string text, int index, bool classic)
        {
            if (!classic && (word is "а" or "но" or "о" or "обо" or "над" or "перед" or
                "передо" or "подо" or "изо" or "ото" or "ни" or "через" or "про"))
                word = "в";
            switch (word)
            {
                case "в": case "к": case "с": case "у": case "на": case "по": case "за":
                case "из": case "от": case "до": case "без": case "под": case "при":
                case "для": case "со": case "во": case "об": case "ко": case "не": case "и":
                    while (index < text.Length && (text[index] == ' ' || text[index] == '\u00a0')) index++;
                    return index < text.Length && IsRussianLetter(text[index]) &&
                        text[index] != 'ь' && text[index] != 'ъ';
                default: return false;
            }
        }

        private static void AppendWord(string markedWord, List<RussianSpeechPhone> phones,
            int textOffset, int wordIndex, bool linked, bool classic, string previousWord, string nextWord)
        {
            string word = markedWord.Replace("\u0301", string.Empty);
            var offsets = new int[word.Length];
            int compact = 0;
            for (int raw = 0; raw < markedWord.Length; raw++)
                if (markedWord[raw] != '\u0301') offsets[compact++] = textOffset + raw;
            int stress = linked ? -1 : FindStress(markedWord, word, classic, previousWord, nextWord);
            int vowelOrdinal = 0;
            for (int i = 0; i < word.Length; i++)
            {
                char value = word[i];
                int start = offsets[i];
                int nextLetter = i + 1;
                if (SilentLetter(word, i, classic)) continue;
                while (nextLetter < word.Length && SilentLetter(word, nextLetter, classic)) nextLetter++;
                int end = nextLetter < word.Length ? offsets[nextLetter] : textOffset + markedWord.Length;
                if (IsVowel(value))
                {
                    char previous = i > 0 ? word[i - 1] : '\0';
                    bool iotated = value == 'е' || value == 'ё' || value == 'ю' || value == 'я';
                    bool addJ = iotated && (i == 0 || IsVowel(previous) ||
                        previous == 'ь' || previous == 'ъ');
                    // After a separating ь, и also begins with a short й (соловьи).
                    if (value == 'и' && previous == 'ь') addJ = true;
                    if (addJ) Add(phones, RussianSpeechSound.J, true, 0f, start, end, wordIndex);
                    bool soft = addJ || (i > 0 && !IsVowel(previous) &&
                        phones.Count > 0 && phones[phones.Count - 1].Soft);
                    bool stressed = vowelOrdinal++ == stress;
                    RussianSpeechSound vowel = Vowel(value, stressed, soft, previous);
                    phones.Add(new RussianSpeechPhone(vowel, soft, stressed,
                        stressed ? .145f : .087f, Vowel(value, true, soft, previous), start, end, wordIndex));
                    continue;
                }

                // The frequent infinitive/reflexive ending is one affricate, not т-с.
                if (value == 'т' && (Matches(word, i, "тся") || Matches(word, i, "ться")))
                {
                    int consumed = word[i + 1] == 'ь' ? 3 : 2;
                    Add(phones, RussianSpeechSound.Ts, false, .125f, start, offsets[i + consumed], wordIndex);
                    i += word[i + 1] == 'ь' ? 2 : 1;
                    continue;
                }
                if ((value == 'с' || value == 'з') && i + 1 < word.Length && word[i + 1] == 'ч')
                {
                    Add(phones, RussianSpeechSound.Sch, true, 0f, start,
                        i + 2 < word.Length ? offsets[i + 2] : textOffset + markedWord.Length, wordIndex);
                    i++;
                    continue;
                }

                RussianSpeechSound sound = Consonant(value);
                // A few ordinary lexical spellings are misleading in otherwise useful samples.
                if (value == 'ч' && (word == "что" || word == "чтобы" ||
                    (!classic && (word is "чтоб" or "конечно" or "скучно" or "нарочно" or "яичница")))) sound = RussianSpeechSound.Sh;
                if (value == 'г' && (word == "сегодня" || (i == word.Length - 2 && HasVoEnding(word, classic))))
                    sound = RussianSpeechSound.V;
                if (value == 'г' && i + 1 < word.Length && (word[i + 1] == 'к' || (!classic && word[i + 1] == 'ч'))) sound = RussianSpeechSound.H;
                char next = i + 1 < word.Length ? word[i + 1] : '\0';
                bool softened = sound == RussianSpeechSound.Ch || sound == RussianSpeechSound.Sch ||
                    sound == RussianSpeechSound.J || (CanSoften(sound) &&
                    (next == 'ь' || next == 'е' || next == 'ё' || next == 'и' ||
                     next == 'ю' || next == 'я'));
                Add(phones, sound, softened, 0f, start, end, wordIndex);
            }
        }

        // Silent letters share the preceding sound's reveal time, including
        // in a word with explicit stress and non-contiguous source offsets.
        private static bool SilentLetter(string word, int index, bool classic) =>
            (!classic && index > 0 && index + 1 < word.Length &&
                ((word[index] == 'т' && word[index - 1] == 'с' && word[index + 1] == 'н') ||
                 (word[index] == 'д' && word[index - 1] == 'з' && word[index + 1] == 'н') ||
                 (index == 2 && word.StartsWith("солнц", StringComparison.Ordinal)))) ||
            word[index] == 'ь' || word[index] == 'ъ' ||
            (index == 4 && (word == "здравствуй" || word == "здравствуйте")) ||
            (index == 6 && word == "пожалуйста") || (index == 2 && word == "сейчас");

        private static bool HasVoEnding(string word, bool classic) =>
            (!classic && (word.EndsWith("его", StringComparison.Ordinal) ||
                word.EndsWith("ого", StringComparison.Ordinal)) &&
                word is not ("много" or "немного" or "дорого" or "строго" or "убого" or "итого" or "ого")) ||
            word == "его" || word == "него" || word == "этого" || word == "ничего" ||
            word == "чего" || word == "кого" || word == "того" || word == "никого" ||
            word == "другого" || word == "мягкого";

        private static int FindStress(string markedWord, string word, bool classic, string previous, string next)
        {
            int ordinal = -1;
            for (int i = 0; i < markedWord.Length; i++)
            {
                if (IsVowel(markedWord[i])) ordinal++;
                else if (markedWord[i] == '\u0301' && i > 0 && IsVowel(markedWord[i - 1]))
                    return ordinal;
            }
            ordinal = 0;
            for (int i = 0; i < word.Length; i++)
            {
                if (word[i] == 'ё') return ordinal;
                if (IsVowel(word[i])) ordinal++;
            }
            int fallback = Stress.TryGetValue(word, out int known) ? known : Math.Max(0, ordinal - 2);
            return classic ? fallback : RussianSpeechStress.Lookup(word, previous, next, fallback);
        }

        private static RussianSpeechSound Vowel(char value, bool stressed, bool soft, char previous)
        {
            bool hardHiss = previous == 'ж' || previous == 'ш' || previous == 'ц';
            switch (value)
            {
                case 'о': return stressed ? RussianSpeechSound.O : RussianSpeechSound.A;
                case 'ё': return RussianSpeechSound.O;
                case 'у': case 'ю': return RussianSpeechSound.U;
                case 'и': return hardHiss ? RussianSpeechSound.Y : RussianSpeechSound.I;
                case 'ы': return RussianSpeechSound.Y;
                case 'э': return RussianSpeechSound.E;
                case 'е': return stressed ? RussianSpeechSound.E :
                    hardHiss ? RussianSpeechSound.Y : RussianSpeechSound.I;
                default: return !stressed && soft ? RussianSpeechSound.I : RussianSpeechSound.A;
            }
        }

        private static RussianSpeechSound Consonant(char value)
        {
            switch (value)
            {
                case 'б': return RussianSpeechSound.B; case 'п': return RussianSpeechSound.P;
                case 'в': return RussianSpeechSound.V; case 'ф': return RussianSpeechSound.F;
                case 'г': return RussianSpeechSound.G; case 'к': return RussianSpeechSound.K;
                case 'д': return RussianSpeechSound.D; case 'т': return RussianSpeechSound.T;
                case 'ж': return RussianSpeechSound.Zh; case 'ш': return RussianSpeechSound.Sh;
                case 'з': return RussianSpeechSound.Z; case 'с': return RussianSpeechSound.S;
                case 'щ': return RussianSpeechSound.Sch; case 'ч': return RussianSpeechSound.Ch;
                case 'ц': return RussianSpeechSound.Ts; case 'х': return RussianSpeechSound.H;
                case 'м': return RussianSpeechSound.M; case 'н': return RussianSpeechSound.N;
                case 'л': return RussianSpeechSound.L; case 'р': return RussianSpeechSound.R;
                default: return RussianSpeechSound.J;
            }
        }

        private static void AssimilateWord(List<RussianSpeechPhone> phones, int start)
        {
            for (int i = phones.Count - 1; i >= start; i--)
            {
                RussianSpeechPhone phone = phones[i];
                if (!IsPairedObstruent(phone.Sound)) continue;
                RussianSpeechSound sound = phone.Sound;
                if (i == phones.Count - 1) sound = Devoice(sound);
                else
                {
                    RussianSpeechSound next = phones[i + 1].Sound;
                    if (IsUnvoicedObstruent(next)) sound = Devoice(sound);
                    else if (IsPairedObstruent(next) && next != RussianSpeechSound.V)
                        sound = Voice(sound);
                }
                phones[i] = new RussianSpeechPhone(sound, phone.Soft, phone.Stressed, phone.DurationSeconds,
                    sound, phone.TextStart, phone.TextEnd, phone.WordIndex);
            }
        }

        private static bool IsPairedObstruent(RussianSpeechSound sound) =>
            sound == RussianSpeechSound.P || sound == RussianSpeechSound.B ||
            sound == RussianSpeechSound.T || sound == RussianSpeechSound.D ||
            sound == RussianSpeechSound.K || sound == RussianSpeechSound.G ||
            sound == RussianSpeechSound.F || sound == RussianSpeechSound.V ||
            sound == RussianSpeechSound.S || sound == RussianSpeechSound.Z ||
            sound == RussianSpeechSound.Sh || sound == RussianSpeechSound.Zh;

        private static bool IsUnvoicedObstruent(RussianSpeechSound sound) =>
            (IsPairedObstruent(sound) && Devoice(sound) == sound) ||
            sound == RussianSpeechSound.Sch || sound == RussianSpeechSound.Ch ||
            sound == RussianSpeechSound.Ts || sound == RussianSpeechSound.H;

        private static RussianSpeechSound Devoice(RussianSpeechSound sound)
        {
            switch (sound)
            {
                case RussianSpeechSound.B: return RussianSpeechSound.P;
                case RussianSpeechSound.D: return RussianSpeechSound.T;
                case RussianSpeechSound.G: return RussianSpeechSound.K;
                case RussianSpeechSound.V: return RussianSpeechSound.F;
                case RussianSpeechSound.Z: return RussianSpeechSound.S;
                case RussianSpeechSound.Zh: return RussianSpeechSound.Sh;
                default: return sound;
            }
        }

        private static RussianSpeechSound Voice(RussianSpeechSound sound)
        {
            switch (sound)
            {
                case RussianSpeechSound.P: return RussianSpeechSound.B;
                case RussianSpeechSound.T: return RussianSpeechSound.D;
                case RussianSpeechSound.K: return RussianSpeechSound.G;
                case RussianSpeechSound.F: return RussianSpeechSound.V;
                case RussianSpeechSound.S: return RussianSpeechSound.Z;
                case RussianSpeechSound.Sh: return RussianSpeechSound.Zh;
                default: return sound;
            }
        }

        private static void Add(List<RussianSpeechPhone> phones, RussianSpeechSound sound,
            bool soft, float duration = 0f, int textStart = -1, int textEnd = -1, int wordIndex = 0)
        {
            if (duration <= 0f)
            {
                switch (sound)
                {
                    case RussianSpeechSound.P: case RussianSpeechSound.B:
                    case RussianSpeechSound.T: case RussianSpeechSound.D:
                    case RussianSpeechSound.K: case RussianSpeechSound.G: duration = .066f; break;
                    case RussianSpeechSound.J: duration = .045f; break;
                    case RussianSpeechSound.Ch: case RussianSpeechSound.Ts: duration = .105f; break;
                    case RussianSpeechSound.Sch: duration = .135f; break;
                    case RussianSpeechSound.Sh: case RussianSpeechSound.Zh: duration = .105f; break;
                    default: duration = .078f; break;
                }
            }
            phones.Add(new RussianSpeechPhone(sound, soft, false, duration, sound, textStart, textEnd, wordIndex));
        }

        private static bool CanSoften(RussianSpeechSound sound) =>
            sound != RussianSpeechSound.Sh && sound != RussianSpeechSound.Zh &&
            sound != RussianSpeechSound.Ts;

        private static bool Matches(string word, int start, string suffix) =>
            word.Length - start == suffix.Length &&
            string.CompareOrdinal(word, start, suffix, 0, suffix.Length) == 0;

        private static bool IsRussianLetter(char value) =>
            (value >= 'а' && value <= 'я') || value == 'ё';

        private static bool IsVowel(char value) => value == 'а' || value == 'о' || value == 'у' ||
            value == 'и' || value == 'ы' || value == 'э' || value == 'е' || value == 'ё' ||
            value == 'ю' || value == 'я';

        private static RussianCadence Cadence(char value)
        {
            switch (value)
            {
                case '?': return RussianCadence.Question;
                case '!': return RussianCadence.Exclamation;
                case '.': case '\n': return RussianCadence.Statement;
                case '…': case ',': case ';': case ':': case '—': return RussianCadence.Continuation;
                default: return RussianCadence.None;
            }
        }
    }
}
