using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>
    /// Drives the one world tape bus from the persistent smoothed audio perception.
    /// Sources retain their own pitch, scheduling, spatialization and room sends.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class IntoxicationAudioDriver : MonoBehaviour
    {
        public const string HangoverAmbienceParameter = "HangoverAmbienceDb";
        private bool ambienceHeld;
        private float ambienceGain;
        private float earOctaves;
        private float streetIsolation;
        public const string EffectName = "Intoxication VHS";
        public const string IntensityParameter = "VhsIntensity";
        public const string PausedParameter = "VhsPaused";
        public const string ResetParameter = "VhsReset";

        private static IntoxicationAudioDriver instance;
        private AudioMixer mixer;
        private int resetEpoch;
        private bool hasStarted;
        private bool warningIssued;

        public float AppliedIntensity { get; private set; }
        public bool IsConfigured { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        public static IntoxicationAudioDriver EnsureInstalled()
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<IntoxicationAudioDriver>();
            }
            if (instance == null)
            {
                var root = new GameObject("[Bar Promenade] Intoxication Audio");
                instance = root.AddComponent<IntoxicationAudioDriver>();
            }
            return instance;
        }

        internal static void ForgetPreviousPlace()
        {
            if (instance != null) instance.ClearHistory();
        }

        public static void ResetSession()
        {
            if (instance == null)
            {
                return;
            }
            instance.ReleaseHangoverMix();
            instance.AppliedIntensity = 0f;
            instance.ClearHistory();
            if (instance.hasStarted && instance.mixer != null)
            {
                instance.mixer.SetFloat(IntensityParameter, 0f);
                instance.mixer.SetFloat(PausedParameter, 0f);
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            // AudioMixer.SetFloat is not safe in Awake/BeforeSceneLoad.
            hasStarted = true;
            mixer = GameAudioMixer.Mixer;
            ClearHistory();
            Apply();
        }

        private void LateUpdate()
        {
            if (hasStarted)
            {
                Apply();
            }
        }

        private void Apply()
        {
            if (mixer == null)
            {
                return;
            }
            var hangover = GameSessionState.PerceivedHangover;
            if (hangover.Present && !SceneTransitionService.IsTransitioning)
            {
                float beat = hangover.VisualPressure;
                float spasm = hangover.MigraineAmount;
                float target = -hangover.Weight * (2.3f + 6f * Mathf.Sin(hangover.StepPulse * Mathf.PI) + 3f * hangover.Strain)
                    - 2.5f * beat - 3f * spasm;
                ambienceGain = Mathf.MoveTowards(ambienceGain, target, Time.deltaTime * 30f);
                ambienceHeld = mixer.SetFloat(HangoverAmbienceParameter, ambienceGain);
                // The street closes on the accent, holds for one second, then
                // opens over another second, even when relief interrupts the hold.
                float isolation = hangover.StreetSoundIsolation;
                streetIsolation = Mathf.MoveTowards(streetIsolation, isolation,
                    Time.deltaTime * (isolation > streetIsolation ? 12f : 1f));
                if (streetIsolation > 0f && GameAudioMixer.EarGain.TryGetDry(out float dryGain))
                    GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Hangover, dryGain - 36f * streetIsolation);
                else GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Hangover, null);
                float targetOctaves = 2.45f * hangover.Weight + 1.05f * beat + 1.05f * spasm + 1.5f * streetIsolation;
                float response = targetOctaves > earOctaves ? .045f : .12f;
                earOctaves = Mathf.Lerp(earOctaves, targetOctaves, 1f - Mathf.Exp(-Time.deltaTime / response));
                GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Hangover, 22000f * Mathf.Pow(.5f, earOctaves));
            }
            else ReleaseHangoverMix();
            AppliedIntensity = GameTimeScaleRuntime.AudioPerception.Intensity;
            // The tape processes the whole mix after source-level pause rules.
            // Muting it during the live grip would silence even ignoreListenerPause sources.
            bool paused = AudioListener.pause &&
                (!CompositionDriver.HasLivePassageAudio || PauseMenuController.IsAnyPaused);
            bool intensitySet = mixer.SetFloat(IntensityParameter, AppliedIntensity);
            bool pauseSet = mixer.SetFloat(PausedParameter, paused ? 1f : 0f);
            IsConfigured = intensitySet && pauseSet;
            if (!IsConfigured && !warningIssued)
            {
                warningIssued = true;
                Debug.LogWarning("[Bar Promenade] VHS mixer controls are missing. " +
                    "Regenerate the canonical audio mixer with its native plug-in installed.");
            }
        }

        private void ReleaseHangoverMix()
        {
            GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Hangover, null);
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Hangover, null);
            streetIsolation = 0f;
            earOctaves = 0f;
            if (ambienceHeld && mixer != null) mixer.ClearFloat(HangoverAmbienceParameter);
            ambienceGain = 0f;
            ambienceHeld = false;
        }

        private void ClearHistory()
        {
            if (hasStarted && mixer != null &&
                mixer.GetFloat(ResetParameter, out float previousEpoch))
            {
                resetEpoch = Mathf.RoundToInt(previousEpoch);
            }
            resetEpoch = resetEpoch >= 1000000 ? 1 : resetEpoch + 1;
            if (hasStarted && mixer != null)
            {
                mixer.SetFloat(ResetParameter, resetEpoch);
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                ClearHistory();
            }
        }

        private void OnDisable()
        {
            if (instance != this || !hasStarted || mixer == null)
            {
                return;
            }
            ReleaseHangoverMix();
            ClearHistory();
            mixer.SetFloat(IntensityParameter, 0f);
            mixer.SetFloat(PausedParameter, 0f);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
