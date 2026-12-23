using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace BarPromenade
{
    public enum RussianVocalizerLabFilter { All, Male, Female }

    /// <summary>Isolated menu audition: one cancellable worker, one owned clip, no PCM bank.</summary>
    [DisallowMultipleComponent]
    public sealed partial class RussianVocalizerLab : MonoBehaviour
    {
        public const double GameWindowSeconds = NpcSpeechBubbleView.VisibleSeconds -
            NpcSpeechVoice.SynthesisWindowReserveSeconds;
        public const float PreviewVolume = 0.8f;
        private static readonly string[] Presets =
        {
            "Хорошо. Сейчас подам.", "Маршрут отменили. Я всё равно жду.",
            "Последний рейс уже был. Или ещё будет.",
            "Ты открывалку куда дел?", "У окна ещё сухо?", "Этот стул опять шатается.",
            "Так хорошо всё начиналось…", "Пиво выдохлось. Горечь осталась."
        };
        private static readonly string[] PresetLabels = { "Бармен", "Маршрут", "Рейс", "Куда?", "Сухо?", "Стул", "Пауза", "Пиво" };
        private static readonly string[] CastTexts = { Presets[5], Presets[4], Presets[6] };
        // Each row pairs a local VoiceDesign take with the closest untuned lab preset.
        private static readonly (string Asset, string Label, int Preset)[] Auditions =
        {
            ("Bass", "М · Усталый бас", 0),
            ("Dry", "М · Деловой", 2),
            ("Warm", "Ж · Тёплый", 3),
            ("Bright", "Ж · Звонкий", 9)
        };
        public static string AuditionText => Presets[1];
        public bool ComparingQwen { get; private set; }
        private int qwenRow = -1;
        private static readonly string[] Deliveries =
        {
            "Авто", "Нейтрально", "Устало", "Раздражённо", "Недовольно",
            "Неуверенно", "Удивлённо", "Спокойно", "Напряжённо"
        };
        private static readonly string[] Controls = { "Скорость", "Высота", "Хрипота", "Мелодика", "Дикция" };
        private readonly int[] adjustments = new int[Controls.Length];
        private readonly string[] values = new string[Controls.Length];
        private string stressPreview;
        private bool requestedClassic, requestedLevelPitch;
        private RussianDelivery requestedDelivery;
        private RussianVocalizerVoice requestedProfile;
        public bool Tuning { get; private set; }
        public RussianDelivery Delivery { get; private set; }
        public string StressPreview => stressPreview ??= RussianSpeechProsody.MarkStress(phrase);
        private string phrase = Presets[0], status = "Введите фразу или выберите пример.";
        private string characterCount, requestedText, requestedLabel, comparisonALabel, comparisonBLabel;
        private string[] voiceLabels;
        private bool discardGeneration, playbackRequested;
        private RetroUiTextField phraseField;
        private int requestedVoice;
        private QwenSpeechBank.Take requestedTake;
        private double requestedWindowSeconds;
        private AudioSource source;
        private AudioClip clip;
        private bool importedTake;
        private Task<RenderedPhrase> generationTask;
        private CancellationTokenSource generationCancellation;
        private GUIStyle titleStyle, hintStyle, statusStyle, buttonStyle, selectedStyle, textStyle, descriptionStyle;

        private sealed class RenderedPhrase
        {
            public RussianVocalizerPlan Plan;
            public float[] Samples;
            public int VoiceIndex;
            public string Label;
            public bool Windowed, Recorded;
        }

        public bool IsOpen { get; private set; }
        public bool IsGenerating => generationTask != null;
        public bool IsPlaying => source != null && source.isPlaying;
        public int SelectedVoice { get; private set; }
        public bool GameWindowMode { get; private set; }
        public RussianVocalizerLabFilter VoiceFilter { get; private set; }
        public int ComparisonVoiceA { get; private set; }
        public int ComparisonVoiceB { get; private set; } = 1;
        public int PlayingVoice { get; private set; } = -1;
        public RussianVocalizerPlan PlaybackPlan { get; private set; }
        public string Status => status;
        public int VisibleVoiceCount
        {
            get
            {
                int count = 0;
                for (int index = 0; index < RussianVocalizerSynthesis.VoiceCount; index++)
                    if (IsVoiceVisible(index)) count++;
                return count;
            }
        }
        public string Phrase
        {
            get => phrase;
            set
            {
                string next = value ?? string.Empty;
                if (next.Length > RussianSpeechPhonetics.MaximumTextLength)
                    next = next.Substring(0, RussianSpeechPhonetics.MaximumTextLength);
                if (next == phrase) return;
                phrase = next;
                characterCount = stressPreview = null;
                if (clip != null || generationTask != null || playbackRequested) Stop();
            }
        }

        public void Open()
        {
            IsOpen = true;
            Tuning = false;
            phraseField ??= new RetroUiTextField(RussianSpeechPhonetics.MaximumTextLength);
            phraseField.Open(phrase);
            UpdateComparisonLabels();
            status = "Выберите пресет. Кнопки А / Б читают одну фразу с одинаковой громкостью.";
        }

        public void Close()
        {
            IsOpen = false;
            ComparingQwen = Casting = Characters = false;
            phraseField?.Close();
            Stop();
        }

        public void SelectVoice(int index)
        {
            ValidateVoice(index);
            if (SelectedVoice == index) return;
            Stop();
            SelectedVoice = index;
            status = "Выбран голос «" + VoiceLabel(index) + "».";
        }

        public void SetVoiceFilter(RussianVocalizerLabFilter filter)
        {
            if (filter < RussianVocalizerLabFilter.All || filter > RussianVocalizerLabFilter.Female)
                throw new ArgumentOutOfRangeException(nameof(filter));
            if (VoiceFilter == filter) return;
            Stop();
            VoiceFilter = filter;
            if (!IsVoiceVisible(SelectedVoice))
                for (int index = 0; index < RussianVocalizerSynthesis.VoiceCount; index++)
                    if (IsVoiceVisible(index)) { SelectedVoice = index; break; }
            status = filter == RussianVocalizerLabFilter.All ? "Показаны все пресеты." :
                filter == RussianVocalizerLabFilter.Male ? "Показаны мужские пресеты." : "Показаны женские пресеты.";
        }

        public bool IsVoiceVisible(int index)
        {
            ValidateVoice(index);
            RussianVocalizerGender gender = RussianVocalizerSynthesis.LabVoiceGenderAt(index);
            return VoiceFilter == RussianVocalizerLabFilter.All ||
                VoiceFilter == RussianVocalizerLabFilter.Male && gender == RussianVocalizerGender.Male ||
                VoiceFilter == RussianVocalizerLabFilter.Female && gender == RussianVocalizerGender.Female;
        }

        public void SetGameWindowMode(bool enabled)
        {
            if (GameWindowMode == enabled) return;
            Stop();
            GameWindowMode = enabled;
            status = enabled ? "Игровое окно: вся фраза до 3,9 с, без изменения высоты голоса."
                : "Свободно: естественный темп выбранного пресета.";
        }

        public void SetComparisonVoice(int slot, int voiceIndex)
        {
            ValidateSlot(slot);
            ValidateVoice(voiceIndex);
            Stop();
            if (slot == 0) ComparisonVoiceA = voiceIndex;
            else ComparisonVoiceB = voiceIndex;
            UpdateComparisonLabels();
            status = (slot == 0 ? "А: " : "Б: ") + VoiceLabel(voiceIndex) +
                ". Одна фраза и одинаковая громкость для А / Б.";
        }

        public void Play() => RequestPlayback(SelectedVoice, string.Empty);

        public void PlayComparison(int slot)
        {
            ValidateSlot(slot);
            RequestPlayback(slot == 0 ? ComparisonVoiceA : ComparisonVoiceB, slot == 0 ? "А · " : "Б · ");
        }

        private static void ValidateVoice(int index)
        {
            if (index < 0 || index >= RussianVocalizerSynthesis.VoiceCount)
                throw new ArgumentOutOfRangeException(nameof(index));
        }
        private static void ValidateSlot(int slot)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
        }

        public void ShowTuning(bool active)
        {
            if (ComparingQwen || Casting || Characters)
            {
                Stop();
                ComparingQwen = Casting = Characters = false;
                phraseField.Open(phrase);
            }
            Tuning = active;
        }

        public void ShowQwen()
        {
            if (!IsOpen || ComparingQwen) return;
            Stop();
            phraseField.Close();
            Casting = Characters = false;
            ComparingQwen = true;
            Tuning = false;
            status = "Нажмите на голос в любой колонке.";
        }

        public void PlayAudition(int row, bool qwen)
        {
            if (!ComparingQwen) return;
            var take = Auditions[row];
            if (!qwen)
            {
                RequestPlayback(take.Preset, "Вокализатор · ", audition: true);
                return;
            }
            Stop();
            qwenRow = row;
            PlayTake(take.Asset, take.Label);
        }

        private void PlayTake(string asset, string label)
        {
            clip = Resources.Load<AudioClip>("Audio/QwenLab/" + asset);
            importedTake = clip != null;
            if (clip == null)
            {
                Stop();
                status = "Не удалось загрузить пример Qwen3-TTS.";
                return;
            }
            PlayClip();
            status = "Qwen3-TTS · " + label + " · " + clip.length.ToString("0.00") + " с";
        }

        public void SetDelivery(RussianDelivery delivery)
        {
            if (delivery < RussianDelivery.Auto || delivery > RussianDelivery.Tense)
                throw new ArgumentOutOfRangeException(nameof(delivery));
            Stop();
            Delivery = delivery;
            status = "Подача · " + Deliveries[(int)delivery];
        }

        public void Adjust(int index, int steps)
        {
            if (index < 0 || index >= adjustments.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Stop();
            int value = adjustments[index] = Math.Clamp(steps, -5, 5);
            values[index] = value.ToString("+0;-0;0");
            status = "Изменения действуют только в лаборатории.";
        }

        private RussianVocalizerVoice Profile(int index)
        {
            RussianVocalizerVoice v = RussianVocalizerSynthesis.LabVoiceAt(index);
            RussianVocalizerStyle s = v.Style;
            // Move proportionally towards the limit to keep every preset in range.
            double Shift(double value, int control)
            {
                double amount = adjustments[control] * .18;
                return value + amount * (amount < 0 ? value : 1 - value);
            }
            var style = new RussianVocalizerStyle(s.Airiness, s.Pressed, s.Creak,
                Shift(s.Roughness, 2), s.Nasality, s.Brightness, Shift(s.Melody, 3), s.Stress,
                s.Flutter, s.VowelLength, s.ConsonantLength, s.PauseLength, s.Rhythm,
                Shift(s.Articulation, 4), s.VowelReduction, s.Softness, s.RVariant);
            return new RussianVocalizerVoice(v.FundamentalHz * Math.Pow(2, adjustments[1] / 12d),
                v.TractScale, Math.Min(1.5, v.Tempo / (1 + adjustments[0] * .05)), v.Breath, v.Seed, style, v.Gender);
        }

        public void ListenToPronunciation() =>
            RequestPlayback(SelectedVoice, "Без мелодики · ", levelPitch: true);

        public void CompareEngine(bool classic) =>
            RequestPlayback(SelectedVoice, classic ? "А · прежний · " : "Б · новый · ", classic);

        private void RequestPlayback(int voiceIndex, string label, bool classic = false, bool levelPitch = false,
            bool audition = false, string line = null, QwenSpeechBank.Take recording = default)
        {
            if (!IsOpen) return;
            Stop();
            if (!audition && string.IsNullOrWhiteSpace(phrase)) { status = "Введите русскую фразу."; return; }
            requestedText = audition ? line ?? AuditionText : phrase;
            requestedVoice = voiceIndex;
            requestedTake = recording;
            requestedClassic = classic;
            requestedLevelPitch = levelPitch;
            requestedProfile = audition ? RussianVocalizerSynthesis.LabVoiceAt(voiceIndex) : Profile(voiceIndex);
            requestedDelivery = audition ? RussianDelivery.Auto : Delivery;
            requestedWindowSeconds = !audition && GameWindowMode ? GameWindowSeconds : 0d;
            requestedLabel = label;
            playbackRequested = true;
            status = "Подготовка звука…";
            // Retain only the latest request; a cancelled worker must finish
            // before its replacement can start. Unity objects never enter it.
            if (generationTask == null) StartRequestedGeneration();
        }

        public void Stop()
        {
            playSeries = false;
            playbackRequested = false;
            requestedText = requestedLabel = null;
            discardGeneration = true;
            generationCancellation?.Cancel();
            ReleaseClip();
            status = "Остановлено.";
        }

        private void StartRequestedGeneration()
        {
            string text = requestedText, label = requestedLabel;
            int voice = requestedVoice;
            var take = requestedTake;
            RussianVocalizerVoice profile = requestedProfile;
            RussianDelivery delivery = requestedDelivery;
            bool classic = requestedClassic, levelPitch = requestedLevelPitch;
            double window = requestedWindowSeconds;
            playbackRequested = false;
            requestedText = requestedLabel = null;
            discardGeneration = false;
            generationCancellation = new CancellationTokenSource();
            CancellationToken token = generationCancellation.Token;
            generationTask = Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                RussianVocalizerPlan plan = RussianVocalizerSynthesis.Prepare(text, profile, window, delivery, classic);
                bool recorded = take.Samples > 0;
                float[] samples = recorded ? take.Read(take.Samples, token) : RussianVocalizerSynthesis.Render(plan, token, levelPitch);
                return new RenderedPhrase
                {
                    Plan = recorded ? plan.AlignRecording(samples) : plan,
                    Samples = samples, Recorded = recorded, VoiceIndex = voice,
                    Label = label, Windowed = window > 0d
                };
            }, token);
        }

        private void Update()
        {
            phraseField?.Tick();
            if (clip != null && !IsPlaying)
            {
                ReleaseClip();
                if ((Casting || Characters) && playSeries && CastLine < CastTexts.Length - 1)
                    PlayCast(CastVoice, CastLine + 1, true);
                else if (Casting || Characters)
                {
                    playSeries = false;
                    status = Characters
                        ? "Вверху — реплика из игры. Номера включают пробы Qwen."
                        : "Готово. Нажмите на другой голос, чтобы сравнить ту же фразу.";
                }
                else if (IsOpen && generationTask == null) status = ComparingQwen
                    ? "Готово. Сравните голоса в той же строке."
                    : "Готово. Сравните другой пресет или нажмите А / Б.";
            }
            if (generationTask == null || !generationTask.IsCompleted) return;
            Task<RenderedPhrase> completed = generationTask;
            bool useResult = IsOpen && !discardGeneration && !playbackRequested;
            generationTask = null;
            generationCancellation.Dispose();
            generationCancellation = null;
            try
            {
                RenderedPhrase rendered = completed.GetAwaiter().GetResult();
                if (useResult)
                {
                    if (rendered.Samples.Length == 0) status = "В этой фразе нет русских звуков.";
                    else BeginPlayback(rendered);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                if (useResult) status = "Не удалось подготовить звук.";
                Debug.LogException(exception, this);
            }
            if (IsOpen && playbackRequested) StartRequestedGeneration();
        }

        private void PlayClip()
        {
            if (source == null)
            {
                var audioObject = new GameObject("Russian Vocalizer Audio");
                audioObject.transform.SetParent(transform, false);
                source = audioObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                source.outputAudioMixerGroup = GameAudioMixer.UiGroup;
            }
            source.volume = PreviewVolume;
            source.pitch = 1f;
            source.clip = clip;
            source.Play();
        }

        private void BeginPlayback(RenderedPhrase rendered)
        {
            clip = AudioClip.Create(rendered.Recorded ? rendered.Label : "Russian Vocalizer · " + VoiceLabel(rendered.VoiceIndex),
                rendered.Samples.Length, 1, RussianVocalizerSynthesis.SampleRate, false);
            clip.hideFlags = HideFlags.DontSave;
            if (!clip.SetData(rendered.Samples, 0))
            {
                ReleaseClip();
                status = "Не удалось подготовить звук.";
                return;
            }
            PlaybackPlan = rendered.Plan;
            PlayingVoice = rendered.VoiceIndex;
            PlayClip();
            status = rendered.Recorded ? rendered.Label + " · " + rendered.Plan.DurationSeconds.ToString("0.00") + " с" :
                rendered.Label + VoiceLabel(rendered.VoiceIndex) + " · " +
                rendered.Plan.DurationSeconds.ToString("0.00") + " с" +
                (rendered.Windowed ? " · игровое окно до 3,9 с" : " · темп пресета");
        }

        private void ReleaseClip()
        {
            bool imported = importedTake;
            importedTake = false;
            PlaybackPlan = default;
            PlayingVoice = -1;
            if (source != null) { source.Stop(); source.clip = null; }
            qwenRow = -1;
            if (clip == null) return;
            if (imported) Resources.UnloadAsset(clip);
            else if (Application.isPlaying) Destroy(clip);
            else DestroyImmediate(clip);
            clip = null;
        }

        private void OnDisable() => Close();
        private void OnDestroy()
        {
            Close();
            if (generationTask == null) return;
            CancellationTokenSource cancellation = generationCancellation;
            generationTask.ContinueWith(completed =>
            {
                _ = completed.Exception;
                cancellation.Dispose();
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            generationTask = null;
            generationCancellation = null;
        }

        /// <returns>True when the player requests the main menu.</returns>
        public bool Draw()
        {
            if (!IsOpen) return false;
            EnsureStyles();
            RetroUiTheme.DrawPanel(new Rect(24f, 4f, 592f, 352f), RetroUiTheme.PanelInset,
                RetroUiTheme.FrameOuter, false, 0f, 1f);
            if (DrawButton(new Rect(36f, 12f, 86f, 20f), "Голоса", !Tuning && !ComparingQwen && !Casting && !Characters)) ShowTuning(false);
            if (DrawButton(new Rect(128f, 12f, 136f, 20f), "Подача и синтез", Tuning)) ShowTuning(true);
            if (DrawButton(new Rect(270f, 12f, 108f, 20f), "Qwen3-TTS", ComparingQwen)) ShowQwen();
            if (DrawButton(new Rect(384f, 12f, 96f, 20f), "Кастинг", Casting)) ShowCasting();
            if (DrawButton(new Rect(486f, 12f, 118f, 20f), "Персонажи", Characters)) ShowCharacters();
            if (Characters) return DrawCharacters();
            if (Casting) return DrawCasting();
            if (ComparingQwen) return DrawAuditions();
            Rect textRect = new Rect(36f, 38f, 568f, 50f);
            RetroUiTheme.DrawPanel(textRect, RetroUiTheme.Ink, RetroUiTheme.BorderMuted, false, 0f, 1f);
            Phrase = phraseField.Draw(new Rect(42f, 44f, 556f, 38f), phrase, textStyle,
                out bool submit, out bool cancel);
            if (cancel) return true;
            if (submit) Play();
            characterCount ??= phrase.Length + " / " + RussianSpeechPhonetics.MaximumTextLength +
                " · Ударения приблизительные · Ctrl+Enter — слушать · Esc — назад";
            GUI.Label(new Rect(36f, 90f, 568f, 12f), characterCount, hintStyle);
            for (int index = 0; index < Presets.Length; index++)
            {
                if (!DrawButton(new Rect(36f + index * 72f, 104f, 64f, 18f), PresetLabels[index])) continue;
                Stop(); Phrase = Presets[index]; status = "Пример выбран. Нажмите «Слушать выбранный».";
            }
            if (DrawButton(new Rect(36f, 126f, 276f, 20f), "Свободно · темп пресета", !GameWindowMode)) SetGameWindowMode(false);
            if (DrawButton(new Rect(328f, 126f, 276f, 20f), "Игровое окно · до 3,9 с", GameWindowMode)) SetGameWindowMode(true);
            if (Tuning) DrawTuning();
            else DrawVoices();
            return DrawTransport();
        }

        private bool DrawAuditions()
        {
            if (GameInput.WasPressed(GameInputAction.Cancel)) return true;
            RetroUiTheme.DrawPanel(new Rect(36f, 44f, 568f, 44f), RetroUiTheme.Ink,
                RetroUiTheme.BorderMuted, false, 0f, 1f);
            GUI.Label(new Rect(42f, 48f, 556f, 36f), AuditionText, titleStyle);
            GUI.Label(new Rect(36f, 92f, 568f, 18f), "Сравните два варианта одной фразы в каждой строке.", statusStyle);
            GUI.Label(new Rect(36f, 118f, 276f, 20f), "А · Вокализатор", titleStyle);
            GUI.Label(new Rect(328f, 118f, 276f, 20f), "Б · Qwen3-TTS", titleStyle);
            for (int row = 0; row < Auditions.Length; row++)
            {
                var take = Auditions[row];
                float y = 146f + row * 32f;
                if (DrawButton(new Rect(36f, y, 276f, 26f), VoiceLabel(take.Preset), PlayingVoice == take.Preset))
                    PlayAudition(row, false);
                if (DrawButton(new Rect(328f, y, 276f, 26f), take.Label, qwenRow == row))
                    PlayAudition(row, true);
            }
            GUI.Label(new Rect(36f, 276f, 568f, 20f),
                "Темп свободный. Для своего текста откройте «Голоса».", hintStyle);
            return DrawTransport();
        }

        private void DrawVoices()
        {
            if (DrawButton(new Rect(36f, 150f, 184f, 18f), "Все голоса", VoiceFilter == RussianVocalizerLabFilter.All))
                SetVoiceFilter(RussianVocalizerLabFilter.All);
            if (DrawButton(new Rect(228f, 150f, 184f, 18f), "Мужские", VoiceFilter == RussianVocalizerLabFilter.Male))
                SetVoiceFilter(RussianVocalizerLabFilter.Male);
            if (DrawButton(new Rect(420f, 150f, 184f, 18f), "Женские", VoiceFilter == RussianVocalizerLabFilter.Female))
                SetVoiceFilter(RussianVocalizerLabFilter.Female);
            int visible = 0;
            for (int index = 0; index < RussianVocalizerSynthesis.VoiceCount; index++)
            {
                if (!IsVoiceVisible(index)) continue;
                Rect rect = new Rect(36f + visible % 3 * 192f, 172f + visible / 3 * 22f, 184f, 20f);
                if (DrawButton(rect, VoiceLabel(index), SelectedVoice == index)) SelectVoice(index);
                visible++;
            }
            GUI.Label(new Rect(36f, 260f, 568f, 20f),
                RussianVocalizerSynthesis.LabVoiceDescriptionAt(SelectedVoice), descriptionStyle);
            if (DrawButton(new Rect(36f, 282f, 56f, 20f), "В А")) SetComparisonVoice(0, SelectedVoice);
            if (DrawButton(new Rect(100f, 282f, 212f, 20f), comparisonALabel)) PlayComparison(0);
            if (DrawButton(new Rect(328f, 282f, 56f, 20f), "В Б")) SetComparisonVoice(1, SelectedVoice);
            if (DrawButton(new Rect(392f, 282f, 212f, 20f), comparisonBLabel)) PlayComparison(1);
        }

        private void DrawTuning()
        {
            for (int i = 0; i < Deliveries.Length; i++)
            {
                var rect = new Rect(36f + i % 3 * 112f, 150f + i / 3 * 21f, 106f, 18f);
                if (DrawButton(rect, Deliveries[i], i == (int)Delivery)) SetDelivery((RussianDelivery)i);
            }
            for (int i = 0; i < Controls.Length; i++)
            {
                float y = 150f + i * 21f;
                GUI.Label(new Rect(376f, y, 112f, 18f), Controls[i], statusStyle);
                if (DrawButton(new Rect(490f, y, 30f, 18f), "−")) Adjust(i, adjustments[i] - 1);
                GUI.Label(new Rect(521f, y, 50f, 18f), values[i] ?? "0", statusStyle);
                if (DrawButton(new Rect(574f, y, 30f, 18f), "+")) Adjust(i, adjustments[i] + 1);
            }
            RetroUiTheme.DrawPanel(new Rect(36f, 214f, 330f, 62f), RetroUiTheme.Ink,
                RetroUiTheme.BorderMuted, false, 0f, 1f);
            GUI.Label(new Rect(42f, 218f, 318f, 54f), StressPreview, textStyle);
            if (DrawButton(new Rect(382f, 258f, 140f, 18f), "Без мелодики")) ListenToPronunciation();
            if (DrawButton(new Rect(530f, 258f, 74f, 18f), "Сброс"))
            {
                Array.Clear(adjustments, 0, adjustments.Length);
                Array.Clear(values, 0, values.Length);
                SetDelivery(RussianDelivery.Auto);
            }
            if (DrawButton(new Rect(36f, 282f, 154f, 20f), "А · Прежний")) CompareEngine(true);
            if (DrawButton(new Rect(198f, 282f, 168f, 20f), "Б · Новый")) CompareEngine(false);
            GUI.Label(new Rect(374f, 282f, 230f, 20f), VoiceLabel(SelectedVoice), statusStyle);
        }

        private bool DrawTransport()
        {
            GUI.Label(new Rect(36f, 304f, 568f, 14f), status, statusStyle);
            bool previousEnabled = GUI.enabled;
            if (Casting || Characters)
            {
                if (DrawButton(new Rect(36f, 322f, 176f, 22f), Characters ? "Слушать пробу Qwen" : "Повторить фразу")) PlayCast(CastVoice, CastLine);
            }
            else if (ComparingQwen)
            {
                if (DrawButton(new Rect(36f, 322f, 176f, 22f), "К голосам")) ShowTuning(false);
            }
            else
            {
                GUI.enabled = previousEnabled && !string.IsNullOrWhiteSpace(phrase);
                if (DrawButton(new Rect(36f, 322f, 176f, 22f), "Слушать выбранный")) Play();
            }
            GUI.enabled = previousEnabled && (generationTask != null || clip != null || playbackRequested);
            if (DrawButton(new Rect(232f, 322f, 176f, 22f), "Стоп")) Stop();
            GUI.enabled = previousEnabled;
            return DrawButton(new Rect(428f, 322f, 176f, 22f), "Назад");
        }

        private string VoiceLabel(int index)
        {
            if (voiceLabels == null)
            {
                voiceLabels = new string[RussianVocalizerSynthesis.VoiceCount];
                for (int voice = 0; voice < voiceLabels.Length; voice++)
                    voiceLabels[voice] = (RussianVocalizerSynthesis.LabVoiceGenderAt(voice) == RussianVocalizerGender.Male
                        ? "М · " : "Ж · ") + RussianVocalizerSynthesis.LabVoiceNameAt(voice);
            }
            return voiceLabels[index];
        }
        private void UpdateComparisonLabels()
        {
            comparisonALabel = "А: " + VoiceLabel(ComparisonVoiceA);
            comparisonBLabel = "Б: " + VoiceLabel(ComparisonVoiceB);
        }
        private bool DrawButton(Rect rect, string label, bool selected = false)
        {
            RetroUiTheme.DrawPanel(rect, RetroUiTheme.PanelRaised, RetroUiTheme.BorderMuted, false, 0f, 1f);
            if (selected) RetroUiTheme.DrawSelection(rect, true);
            return RetroUiInput.Button(rect, label, selected ? selectedStyle : buttonStyle);
        }
        private void EnsureStyles()
        {
            if (titleStyle != null) return;
            titleStyle = RetroUiTheme.CreateLabelStyle(14, TextAnchor.MiddleCenter, RetroUiTheme.Text, true);
            hintStyle = RetroUiTheme.CreateLabelStyle(9, TextAnchor.MiddleCenter, RetroUiTheme.Muted);
            statusStyle = RetroUiTheme.CreateLabelStyle(10, TextAnchor.MiddleCenter, RetroUiTheme.Text);
            buttonStyle = RetroUiTheme.CreateButtonStyle(11, TextAnchor.MiddleCenter, RetroUiTheme.Text, false);
            selectedStyle = RetroUiTheme.CreateButtonStyle(11, TextAnchor.MiddleCenter, RetroUiTheme.SelectionText, true);
            descriptionStyle = RetroUiTheme.CreateLabelStyle(10, TextAnchor.MiddleCenter, RetroUiTheme.Text, false, true);
            textStyle = RetroUiTheme.CreateLabelStyle(10, TextAnchor.UpperLeft, RetroUiTheme.Text, false, true);
            textStyle.clipping = TextClipping.Clip;
            textStyle.padding = new RectOffset(0, 0, 0, 0);
        }
    }
}
