using UnityEngine;

namespace BarPromenade
{
    /// <summary>The same clock drives the occupants, spoken lines and the music in the loft.</summary>
    public sealed class ChurchService : MonoBehaviour
    {
        private ChurchInteriorRoot church;
        private AudioClip introit, response, recessional;
        private int lastLine = -1;
        private bool paused;
        private bool screened;
        private AudioEchoFilter echo;
        private AudioReverbFilter vault;
        private AudioLowPassFilter loftFilter;
        private float barrier;
        private float choirGain;
        internal float LoftCutoff => loftFilter.cutoffFrequency;
        private float nextSync;

        public ChurchCast Cast { get; private set; }
        public ChurchServiceTime Schedule { get; private set; }
        public NpcSpeechBubbleView Sermon { get; private set; }
        public NpcSpeechBubbleView Answer { get; private set; }
        public AudioSource Loft { get; private set; }

        internal void Initialize(ChurchInteriorRoot owner)
        {
            church = owner;
            InstallNaveAcoustics(owner.CameraFollow.Camera.GetComponent<AudioListener>());
            Cast = gameObject.AddComponent<ChurchCast>();
            Cast.Initialize(owner);
            Sermon = Speaker(Cast.PreacherHead, DefaultNpcPopulation.ChurchPreacher, false);
            Answer = Speaker(Cast.ConfessorHead, DefaultNpcPopulation.ChurchConfessor, true);

            var loft = new GameObject("Organ loft");
            loft.transform.SetParent(transform, false);
            loft.transform.localPosition = new Vector3(0, 4.2f, -10f);
            Loft = loft.AddComponent<AudioSource>();
            Loft.playOnAwake = false;
            MusicMix.Register(Loft);
            Loft.spatialBlend = .8f;
            Loft.rolloffMode = AudioRolloffMode.Linear;
            Loft.minDistance = 7f;
            Loft.maxDistance = 32f;
            loftFilter = loft.AddComponent<AudioLowPassFilter>();
            loftFilter.lowpassResonanceQ = 1f;
            loftFilter.enabled = false;
            Loft.dopplerLevel = 0f;
            Refresh();
        }

        private NpcSpeechBubbleView Speaker(Transform head, string id, bool subtitle)
        {
            var presenter = new GameObject(id);
            presenter.transform.SetParent(transform, false);
            var speech = presenter.AddComponent<NpcSpeechBubbleView>();
            speech.Initialize(church.CameraFollow.Camera, church.Player.GameObject.transform);
            speech.UseSubtitles = subtitle;
            speech.DeclareSpeaker(new NpcSpeaker(head, head, id,
                subtitle ? NpcEarshotProfile.Conversation : new NpcEarshotProfile(14f, 26f, 30f, .60f),
                RussianVocalizerGender.Male));
            return speech;
        }

        // The listener belongs to this room. Process the whole mix, including 2D
        // speech and footsteps, without changing the persistent mixer or other scenes.
        private void InstallNaveAcoustics(AudioListener listener)
        {
            echo = listener.gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 158f;
            echo.decayRatio = .32f;
            echo.wetMix = .21f;
            echo.dryMix = .91f;
            vault = listener.gameObject.AddComponent<AudioReverbFilter>();
            vault.reverbPreset = AudioReverbPreset.User;
            vault.dryLevel = -110f;
            vault.room = -560f;
            vault.roomHF = -1650f;
            vault.decayTime = 5.8f;
            vault.decayHFRatio = .56f;
            vault.reflectionsLevel = -900f;
            vault.reflectionsDelay = .048f;
            vault.reverbLevel = -270f;
            vault.reverbDelay = .065f;
            vault.diffusion = 95f;
            vault.density = 92f;
        }

        internal void Screen(bool inside)
        {
            screened = inside;
            Sermon.HideText = inside;
            if (!inside)
            {
                SetCurtain(0f);
                Answer.DismissAll();
            }
        }

        // Only the service passes through the wood. Leave the shared dialogue
        // voices and the booth theme dry and full-band on this side of it.
        internal void SetCurtain(float amount)
        {
            if (amount == barrier) return;
            barrier = amount;
            float cutoff = 22000f * Mathf.Pow(490f / 22000f, amount);
            float gain = Mathf.Lerp(1f, .085f, amount);
            if (Sermon)
                Sermon.SoundBarrier = amount > 0f ? new CitySoundOcclusionSample(1, gain, cutoff) : null;
            if (loftFilter)
            {
                loftFilter.enabled = amount > 0f;
                loftFilter.cutoffFrequency = cutoff;
                Loft.volume = choirGain * gain;
            }
            if (!echo || !vault) return;
            echo.wetMix = .21f * (1f - amount);
            echo.dryMix = Mathf.Lerp(.91f, 1f, amount);
            vault.room = Mathf.Lerp(-560f, -10000f, amount * amount);
            vault.dryLevel = Mathf.Lerp(-110f, 0f, amount);
            echo.enabled = vault.enabled = amount < 1f;
        }

        private void Update()
        {
            if (GameTimeScaleRuntime.IsPaused)
            {
                if (!paused && Loft.clip != null) Loft.Pause();
                paused = true;
                return;
            }
            if (paused && Loft.clip != null) Loft.UnPause();
            paused = false;
            Refresh();
        }

        internal void Refresh()
        {
            ChurchServiceTime time = new ChurchServiceTime(GameSessionState.GameTimeOfDayMinutes);
            Schedule = time;
            UpdateLoft(time);

            // Stepping out of the booth never restarts a sentence already in progress.
            int line = time.Line;
            int cue = line < 0 ? -1 : line + (time.Evening ? ChurchServiceTime.LineCount : 0);
            if (cue != lastLine)
            {
                lastLine = cue;
                Sermon.DismissAll();
                if (cue >= 0)
                {
                    string key = (time.Evening ? "church.evening." : "church.noon.") + line;
                    Sermon.ShowAt(Cast.PreacherHead, LocalizationService.Get(key), Time.unscaledTime, ChurchServiceTime.LineSeconds);
                }
            }
            Cast.Sample(time, Sermon, Answer, screened ||
                ChurchServiceTime.ConfessionOpen(GameSessionState.GameTimeOfDayMinutes));
        }

        private void UpdateLoft(ChurchServiceTime time)
        {
            if (!time.Playing)
            {
                if (Loft.clip != null)
                {
                    Loft.Stop();
                    Loft.clip = null;
                }
                return;
            }

            AudioClip piece = time.DuringReadingOrHomily
                ? (response ??= Resources.Load<AudioClip>(ChurchMusicPlayer.ResourceFolder + "/Response"))
                : time.Phase == ChurchPhase.ClosingChoir
                ? (recessional ??= Resources.Load<AudioClip>(ChurchMusicPlayer.ResourceFolder + "/Recessional"))
                : (introit ??= Resources.Load<AudioClip>(ChurchMusicPlayer.ResourceFolder + "/Introit"));
            if (piece == null) return;
            bool changed = Loft.clip != piece;
            if (changed) Loft.clip = piece;
            float offset = Mathf.Min(piece.length - .01f, time.SongOffset);
            // Calendar jumps (including resident re-entry) must seek, never replay the opening.
            if (changed || Time.unscaledTime >= nextSync)
            {
                nextSync = Time.unscaledTime + .45f;
                if (changed || Mathf.Abs(Loft.time - offset) > .45f)
                {
                    Loft.time = offset;
                    if (changed || !Loft.isPlaying) Loft.Play();
                }
            }
            // Respect an incoming scene transition. The local theme fading
            // under the curtain must never cut a hole in an ongoing service.
            bool boothFade = church.Music.IsPlaybackSuppressed && church.Music.IsFadeActive;
            float target = MusicMix.IsFadeOutActive && !boothFade ? 0f : time.Speaking ? .32f : .52f;
            choirGain = changed ? target : Mathf.MoveTowards(choirGain, target, Time.unscaledDeltaTime * .48f);
            Loft.volume = choirGain * Mathf.Lerp(1f, .085f, barrier);
        }

        private void OnDestroy() => MusicMix.Unregister(Loft);

        private void OnDisable()
        {
            if (Loft != null)
            {
                Loft.Stop();
                Loft.clip = null;
            }
            SetCurtain(0f);
            if (Sermon != null)
            {
                Sermon.HideText = false;
                Sermon.DismissAll();
            }
            if (Answer != null) Answer.DismissAll();
            lastLine = -1;
            paused = screened = false;
        }
    }
}
