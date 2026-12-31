using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class RussianVocalizerLabPlayModeTests
    {
        [UnityTest, Category("QwenRussianSpeech"), Category("CityBroadcast"), Category("GridTransfer"), Category("TheaterEnding")]
        public IEnumerator MenuLab_PlaysTwelvePresetsComparesGenderedSlotsAndCancelsWithoutLeavingMenu()
        {
            SceneManager.LoadScene(SceneIds.MainMenu, LoadSceneMode.Single);
            yield return null;
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null);
            Assert.That(menu.OpenDebugMenu(), Is.True);
            string captureDirectory = Path.Combine(Application.dataPath, "../Captures/vocalizer");
            bool capture = System.Environment.GetEnvironmentVariable("BAR_VOCALIZER_CAPTURE") == "1";
            var exportedWaves = capture ? new List<string>(12) : null;
            if (capture)
            {
                Assert.That(AudioListener.volume, Is.Zero, "Keep automated capture silent.");
                Directory.CreateDirectory(captureDirectory);
                yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "menu.png"));
            }
            Assert.That(menu.SelectOption(StartMenuOption.Vocalizer), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            RussianVocalizerLab lab = menu.VocalizerLab;
            string testKey = "Vocalizer.Test." + System.Guid.NewGuid().ToString("N");
            lab.AssignmentKey = testKey;
            try
            {
                Assert.That(menu.IsVocalizerActive && lab.IsOpen, Is.True);
                Assert.That(menu.MoveSelection(1), Is.False, "Text editing owns menu navigation.");
                Assert.That(menu.ConfirmSelection(), Is.False, "A typed Enter cannot launch another mode.");
                Assert.That(RussianVocalizerSynthesis.VoiceCount, Is.EqualTo(12));
                Assert.That(lab.VoiceFilter, Is.EqualTo(RussianVocalizerLabFilter.All));
                Assert.That(lab.VisibleVoiceCount, Is.EqualTo(12));
                Assert.That(lab.GameWindowMode, Is.False);
                lab.Phrase = "Бензин есть. Повода нет.";
                yield return null;
                if (capture) yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "lab.png"));

                var names = new HashSet<string>();
                int maleCount = 0, femaleCount = 0, maleIndex = -1, femaleIndex = -1;
                for (int voice = 0; voice < RussianVocalizerSynthesis.VoiceCount; voice++)
                {
                    string name = RussianVocalizerSynthesis.LabVoiceNameAt(voice);
                    Assert.That(name, Is.Not.Null.And.Not.Empty);
                    Assert.That(names.Add(name), Is.True);
                    Assert.That(RussianVocalizerSynthesis.LabVoiceDescriptionAt(voice), Is.Not.Null.And.Not.Empty);
                    RussianVocalizerGender gender = RussianVocalizerSynthesis.LabVoiceGenderAt(voice);
                    Assert.That(RussianVocalizerSynthesis.LabVoiceAt(voice).Gender, Is.EqualTo(gender));
                    if (gender == RussianVocalizerGender.Male) { maleCount++; if (maleIndex < 0) maleIndex = voice; }
                    else { femaleCount++; if (femaleIndex < 0) femaleIndex = voice; }
                    lab.SelectVoice(voice);
                    lab.Play();
                    yield return WaitForLab(lab);
                    Assert.That(lab.IsPlaying, Is.True, name);
                    Assert.That(lab.PlayingVoice, Is.EqualTo(voice));
                    Assert.That(lab.PlaybackPlan.TextLength, Is.EqualTo(lab.Phrase.Length));
                    Assert.That(lab.PlaybackPlan.Voice.Gender, Is.EqualTo(gender));
                    AudioSource source = lab.GetComponentInChildren<AudioSource>();
                    Assert.That(lab.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(1));
                    Assert.That(source.spatialBlend, Is.Zero);
                    Assert.That(source.volume, Is.EqualTo(RussianVocalizerLab.PreviewVolume));
                    Assert.That(source.outputAudioMixerGroup, Is.SameAs(GameAudioMixer.UiGroup));
                    Assert.That(source.clip.samples, Is.EqualTo(lab.PlaybackPlan.SampleCount));
                    if (capture)
                    {
                        var samples = new float[source.clip.samples];
                        Assert.That(source.clip.GetData(samples, 0), Is.True);
                        string filename = (voice + 1).ToString("00") + "-" +
                            (gender == RussianVocalizerGender.Male ? "М-" : "Ж-") + SafeFileName(name) + ".wav";
                        string wavePath = Path.Combine(captureDirectory, filename);
                        WriteWave(wavePath, samples);
                        exportedWaves.Add(wavePath);
                    }
                    lab.Stop();
                    Assert.That(lab.IsPlaying, Is.False);
                    Assert.That(source.clip, Is.Null);
                }
                Assert.That(maleCount, Is.GreaterThan(0));
                Assert.That(femaleCount, Is.GreaterThan(0));
                Assert.That(maleCount + femaleCount, Is.EqualTo(12));

                lab.SetVoiceFilter(RussianVocalizerLabFilter.Male);
                Assert.That(lab.VisibleVoiceCount, Is.EqualTo(maleCount));
                Assert.That(RussianVocalizerSynthesis.LabVoiceGenderAt(lab.SelectedVoice), Is.EqualTo(RussianVocalizerGender.Male));
                Assert.That(lab.IsVoiceVisible(femaleIndex), Is.False);
                lab.SetVoiceFilter(RussianVocalizerLabFilter.Female);
                Assert.That(lab.VisibleVoiceCount, Is.EqualTo(femaleCount));
                Assert.That(RussianVocalizerSynthesis.LabVoiceGenderAt(lab.SelectedVoice), Is.EqualTo(RussianVocalizerGender.Female));
                Assert.That(lab.IsVoiceVisible(maleIndex), Is.False);
                lab.SetVoiceFilter(RussianVocalizerLabFilter.All);

                // The same preset retains its pitch when a long phrase must fit.
                lab.SelectVoice(maleIndex);
                lab.Phrase = "Последний рейс уже был. Или ещё будет. Маршрут отменили. Я всё равно жду.";
                lab.Play();
                yield return WaitForLab(lab);
                double freeDuration = lab.PlaybackPlan.DurationSeconds;
                Assert.That(freeDuration, Is.GreaterThan(RussianVocalizerLab.GameWindowSeconds));
                lab.SetGameWindowMode(true);
                Assert.That(lab.IsPlaying, Is.False);
                Assert.That(lab.GetComponentInChildren<AudioSource>().clip, Is.Null);
                lab.Play();
                yield return WaitForLab(lab);
                Assert.That(lab.PlaybackPlan.DurationSeconds,
                    Is.LessThanOrEqualTo(RussianVocalizerLab.GameWindowSeconds + 1d / RussianVocalizerSynthesis.SampleRate));
                Assert.That(lab.PlaybackPlan.DurationSeconds, Is.LessThan(freeDuration));
                Assert.That(lab.PlaybackPlan.Voice.FundamentalHz,
                    Is.EqualTo(RussianVocalizerSynthesis.LabVoiceAt(maleIndex).FundamentalHz));
                Assert.That(lab.GetComponentInChildren<AudioSource>().pitch, Is.EqualTo(1f));

                // A and B retain explicit identities even when the other gender is filtered out.
                lab.SetGameWindowMode(false);
                lab.Phrase = "Бензин есть. Повода нет.";
                lab.SetComparisonVoice(0, maleIndex);
                lab.SetComparisonVoice(1, femaleIndex);
                lab.SetVoiceFilter(RussianVocalizerLabFilter.Male);
                for (int slot = 0; slot < 2; slot++)
                {
                    lab.PlayComparison(slot);
                    yield return WaitForLab(lab);
                    Assert.That(lab.PlayingVoice, Is.EqualTo(slot == 0 ? maleIndex : femaleIndex));
                    Assert.That(lab.PlaybackPlan.TextLength, Is.EqualTo(lab.Phrase.Length));
                    Assert.That(lab.GetComponentInChildren<AudioSource>().volume, Is.EqualTo(RussianVocalizerLab.PreviewVolume));
                    lab.Stop();
                }
                Assert.That(lab.ComparisonVoiceA, Is.EqualTo(maleIndex));
                Assert.That(lab.ComparisonVoiceB, Is.EqualTo(femaleIndex));

                // The fixed takes and untuned synth must compare the same text without replacing the draft.
                string draft = lab.Phrase;
                lab.Play();
                lab.ShowQwen();
                Assert.That(RussianVocalizerLab.AuditionText, Is.EqualTo("Маршрут отменили. Я всё равно жду."));
                var preview = lab.GetComponentInChildren<AudioSource>();
                string[] takes = { "Bass", "Dry", "Warm", "Bright" };
                for (int row = 0; row < takes.Length; row++)
                {
                    lab.PlayAudition(row, true);
                    yield return WaitForLab(lab);
                    Assert.That(preview.clip.name, Is.EqualTo(takes[row]));
                    Assert.That(preview.clip.channels, Is.EqualTo(1));
                    Assert.That(preview.clip.length, Is.InRange(1.5f, 7f));
                    Assert.That(preview.outputAudioMixerGroup, Is.SameAs(GameAudioMixer.UiGroup));
                    Assert.That(preview.volume, Is.EqualTo(RussianVocalizerLab.PreviewVolume));
                    Assert.That(lab.IsPlaying, Is.True);
                    Assert.That(lab.PlaybackPlan, Is.Null);
                    yield return null;
                    if (capture && row == 0) yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "qwen.png"));
                    lab.PlayAudition(row, false);
                    yield return WaitForLab(lab);
                    Assert.That(lab.PlaybackPlan.Classic, Is.False);
                    Assert.That(lab.PlaybackPlan.TextLength, Is.EqualTo(RussianVocalizerLab.AuditionText.Length));
                    Assert.That(preview.clip.samples, Is.EqualTo(lab.PlaybackPlan.SampleCount));
                }
                lab.PlayAudition(0, false);
                lab.PlayAudition(1, true);
                yield return WaitForLab(lab);
                Assert.That(preview.clip.name, Is.EqualTo("Dry"));
                lab.ShowCasting();
                Assert.That(lab.Casting && !lab.ComparingQwen, Is.True);
                Assert.That(preview.clip, Is.Null);
                Assert.That(RussianVocalizerLab.CastMen, Is.EqualTo(20));
                Assert.That(RussianVocalizerLab.CastWomen, Is.EqualTo(10));
                for (int candidate = 0; candidate < RussianVocalizerLab.CastCount; candidate++)
                {
                    string id = candidate < 20 ? $"M{candidate + 1:00}" : $"F{candidate - 19:00}";
                    for (int line = 0; line < 3; line++)
                    {
                        lab.PlayCast(candidate, line);
                        Assert.That(preview.clip, Is.Not.Null, id);
                        Assert.That(preview.clip.name, Is.EqualTo(id + "_" + (line + 1)));
                        Assert.That(preview.clip.channels, Is.EqualTo(1));
                        Assert.That(preview.clip.frequency, Is.EqualTo(24000));
                        Assert.That(preview.clip.length, Is.InRange(.75f, 6f));
                        Assert.That(preview.isPlaying, Is.True);
                    }
                    yield return null;
                }
                if (capture) yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "casting.png"));
                lab.PlayCast(0, 0, true);
                preview.timeSamples = preview.clip.samples - 128;
                double deadline = Time.realtimeSinceStartupAsDouble + 3;
                while (lab.CastLine == 0 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(preview.clip.name, Is.EqualTo("M01_2"));
                lab.Stop();
                yield return null;
                Assert.That(preview.clip, Is.Null);
                lab.PlayCast(20, 0, true);
                lab.ShowCharacters();
                Assert.That(lab.Characters && !lab.Casting && preview.clip == null, Is.True);
                var registry = lab.Registry;
                TestContext.WriteLine($"Role inventory {registry.RoleCount} roles, {registry.Lines.Count} keys, {registry.PairCount} pairs");
                if (capture)
                {
                    File.WriteAllText(Path.Combine(captureDirectory, "registry.json"), lab.ExportSheet());
                    yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "characters.png"));
                }
                var bulletins = new HashSet<int>();
                for (int day = 0; day < 10; day++)
                for (int minute = 0; minute < 1440; minute++)
                {
                    int id = CityBroadcastPlan.At(day, minute, out double seconds);
                    if (minute < 420) Assert.That(id, Is.EqualTo(-1), "Silent until seven");
                    if (minute == 420) Assert.That(id, Is.EqualTo(65));
                    if (minute == 1435) Assert.That(id, Is.EqualTo(64));
                    if (id < 0 || seconds != 0) continue;
                    Assert.That(id == CityBroadcastPlan.PowerNotice, Is.EqualTo(minute == CityBroadcastPlan.PowerMinute));
                    if (bulletins.Add(id)) Assert.That(CityBroadcastPlan.Recording(id).Samples, Is.Positive);
                }
                Assert.That(bulletins.Count, Is.EqualTo(CityBroadcastPlan.Count));
                Assert.That(registry.RoleCount, Is.EqualTo(302));
                Assert.That(registry.Lines.Count, Is.EqualTo(1229));
                Assert.That(registry.PairCount, Is.EqualTo(6761));
                Assert.That(registry.Lines.ContainsKey("church.reply.silence"), Is.False);
                Assert.That(registry.Lines.ContainsKey("kiosk.talk.prompt"), Is.False);
                Assert.That(registry.Lines[CemeteryWatchmanInteraction.PaidFeedbackKey], Does.Not.Contain("{0}"));
                var bank = QwenSpeechBank.Current;
                Assert.That(bank.VoiceFor(NewYearScript.Guest), Is.EqualTo("F02"));
                Assert.That(bank.VoiceFor(CemeteryEngraver.Role), Is.Not.EqualTo(bank.VoiceFor(NewYearScript.Guest)));
                Assert.That(bank.TryFind("port.foreman", registry.Lines["newspecial.cheer"], out _), Is.False);
                var sizes = new Dictionary<string, long>();
                var recordings = new HashSet<(string voice, int offset)>();
                foreach (var group in registry.Groups)
                {
                    var voices = new HashSet<int>();
                    foreach (var role in group)
                    {
                        int voice = lab.AssignedVoice(role);
                        Assert.That(voice >= RussianVocalizerLab.CastMen, Is.EqualTo(role.Female), role.Id);
                        if (group.Count <= RussianVocalizerLab.CastWomen)
                            Assert.That(voices.Add(voice), Is.True, role.Id);
                        foreach (string key in role.Keys)
                        {
                            Assert.That(bank.TryFind(role.Id, registry.Lines[key], out var take), Is.True, key);
                            Assert.That(take.Voice, Is.EqualTo(bank.VoiceFor(role.Id)), role.Id);
                            if (!sizes.TryGetValue(take.File, out long bytes))
                                sizes.Add(take.File, bytes = new FileInfo(take.File).Length);
                            Assert.That(take.Offset + take.Samples * 2L, Is.LessThanOrEqualTo(bytes), key);
                            recordings.Add((take.Voice, take.Offset));
                        }
                    }
                }
                Assert.That(sizes.Count, Is.EqualTo(RussianVocalizerLab.CastCount));
                Assert.That(recordings.Count, Is.EqualTo(bank.TakeCount));
                Assert.That(recordings.Count, Is.EqualTo(2252));
                Assert.That(lab.CurrentRole.Keys, Does.Contain("pawnshop.argument.empty"));
                Assert.That(lab.CurrentRole.Keys, Does.Not.Contain("pawnshop.argument.hurry"));
                lab.SelectLine(-1);
                Assert.That(lab.CurrentLine, Is.EqualTo(registry.Lines[lab.CurrentRole.Keys[^1]]));
                lab.ReadLine();
                yield return WaitForLab(lab);
                Assert.That(lab.PlaybackPlan.TextLength, Is.EqualTo(lab.CurrentLine.Length));
                Assert.That(preview.clip.name, Does.Contain("М15"));
                Assert.That(lab.Phrase, Is.EqualTo(draft));
                lab.PlayCast(29, 1);
                Assert.That(preview.clip.name, Is.EqualTo("F10_2"));
                Assert.That(lab.AssignedVoice(lab.CurrentRole), Is.EqualTo(14));
                lab.AssignVoice(false);
                Assert.That(PlayerPrefs.GetString(testKey), Does.Contain("F10"));
                lab.SelectRole(0, 1);
                Assert.That(lab.CurrentRole.Keys, Does.Contain(MothersHouseMotherQuips.GreetingLineKey));
                lab.ShowCasting();
                lab.ShowCharacters();
                lab.SelectRole(0, 0);
                Assert.That(lab.CastVoice, Is.EqualTo(29));
                lab.AssignVoice(true);
                Assert.That(lab.CastVoice, Is.EqualTo(14));
                lab.PlayCast(20, 0, true);
                lab.ShowQwen();
                Assert.That(lab.Characters, Is.False);
                Assert.That(lab.Casting, Is.False);
                Assert.That(preview.clip, Is.Null);
                lab.ShowCasting();
                lab.PlayCast(29, 1);
                lab.ShowTuning(true);
                Assert.That(lab.Casting, Is.False);
                Assert.That(preview.clip, Is.Null);
                Assert.That(lab.ComparingQwen, Is.False);
                Assert.That(lab.Phrase, Is.EqualTo(draft));
                lab.Phrase = "Ты открывалку куда дел?";
                Assert.That(lab.StressPreview, Does.Contain("куда\u0301"));
                lab.SetDelivery(RussianDelivery.Surprised);
                for (int i = 0; i < 5; i++) lab.Adjust(i, i % 2 == 0 ? 3 : -3);
                yield return null;
                if (capture) yield return CaptureOptionalScreen(menu.BackdropCamera, Path.Combine(captureDirectory, "tuning.png"));
                for (int slot = 0; slot < 2; slot++)
                {
                    double before = Time.realtimeSinceStartupAsDouble;
                    lab.CompareEngine(slot == 0);
                    yield return WaitForLab(lab);
                    if (capture) TestContext.WriteLine($"Lab slot {slot} ready in {Time.realtimeSinceStartupAsDouble - before:F3}s");
                    Assert.That(lab.PlaybackPlan.Classic, Is.EqualTo(slot == 0));
                    Assert.That(lab.PlaybackPlan.Delivery, Is.EqualTo(slot == 0 ? RussianDelivery.Neutral : RussianDelivery.Surprised));
                    Assert.That(lab.PlaybackPlan.Voice.FundamentalHz,
                        Is.LessThan(RussianVocalizerSynthesis.LabVoiceAt(lab.SelectedVoice).FundamentalHz));
                    Assert.That(lab.PlayingVoice, Is.EqualTo(lab.SelectedVoice));
                    lab.Stop();
                }
                lab.ListenToPronunciation();
                yield return WaitForLab(lab);
                Assert.That(lab.PlaybackPlan.Classic, Is.False);
                Assert.That(lab.Status, Does.Contain("Без мелодики"));
                lab.ShowTuning(false);
                lab.SetDelivery(RussianDelivery.Auto);
                for (int i = 0; i < 5; i++) lab.Adjust(i, 0);

                // A replacement, mode change and gender filter all cancel prior work.
                lab.Phrase = new string('я', RussianSpeechPhonetics.MaximumTextLength);
                lab.Play();
                lab.SetGameWindowMode(true);
                lab.SetVoiceFilter(RussianVocalizerLabFilter.Female);
                lab.Phrase = "Хорошо. Сейчас подам.";
                lab.SelectVoice(femaleIndex);
                lab.Play();
                yield return WaitForLab(lab);
                Assert.That(lab.PlayingVoice, Is.EqualTo(femaleIndex));
                Assert.That(lab.PlaybackPlan.TextLength, Is.EqualTo(lab.Phrase.Length));
                lab.Play();
                Assert.That(menu.ReturnToMainMenu(), Is.True);
                Assert.That(lab.IsOpen || lab.IsPlaying, Is.False);
                Assert.That(menu.SelectedOption, Is.EqualTo(StartMenuOption.Vocalizer));
                yield return WaitForLab(lab);
                Assert.That(lab.GetComponentInChildren<AudioSource>().clip, Is.Null);
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.MainMenu));
                Assert.That(menu.ConfirmSelection(), Is.True);
                Assert.That(lab.IsOpen, Is.True);
                Assert.That(lab.IsPlaying, Is.False);
                lab.Play();
                menu.gameObject.SetActive(false);
                Assert.That(lab.IsOpen || lab.IsPlaying, Is.False);
                menu.gameObject.SetActive(true);
                yield return WaitForLab(lab);
                Assert.That(lab.IsPlaying, Is.False);
                Assert.That(lab.GetComponentInChildren<AudioSource>().clip, Is.Null);
                if (capture)
                {
                    Assert.That(exportedWaves.Count, Is.EqualTo(12));
                    foreach (string path in exportedWaves) Assert.That(File.Exists(path), Is.True);
                }
            }
            finally
            {
                PlayerPrefs.DeleteKey(testKey);
                PlayerPrefs.Save();
                if (lab != null) lab.Close();
                if (menu != null) menu.gameObject.SetActive(true);
            }
        }

        private static IEnumerator WaitForLab(RussianVocalizerLab lab)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (lab.IsGenerating && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(lab.IsGenerating, Is.False, "The single bounded worker did not complete or drain.");
        }

        private static IEnumerator CaptureOptionalScreen(Camera camera, string path)
        {
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!File.Exists(path) && Time.realtimeSinceStartup < deadline) yield return null;
            if (File.Exists(path)) yield break;
            // Batch mode may have no GUI surface. A camera-only diagnostic is
            // explicitly named as a backdrop, never claimed to prove the IMGUI layout.
            string fallback = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "-backdrop.png");
            var target = new RenderTexture(1280, 720, 24);
            var frame = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                frame.Apply();
                File.WriteAllBytes(fallback, frame.EncodeToPNG());
                Debug.LogWarning("The batch GUI did not supply a screenshot; saved only its camera backdrop: " + fallback);
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                Object.DestroyImmediate(frame);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        private static string SafeFileName(string value)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '-');
            return value.Replace('/', '-').Replace('\\', '-');
        }

        private static void WriteWave(string path, float[] samples)
        {
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples.Length * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(RussianVocalizerSynthesis.SampleRate);
            writer.Write(RussianVocalizerSynthesis.SampleRate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(samples.Length * 2);
            foreach (float sample in samples)
                writer.Write((short)(Mathf.Clamp(sample * RussianVocalizerLab.PreviewVolume, -1f, 1f) * 32767f));
        }
    }
}
