using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// One shared channel for ambient exchanges and the host's single warning on entry.
    /// </summary>
    [DefaultExecutionOrder(210)]
    [DisallowMultipleComponent]
    public sealed class CityArchShelterConversationController : MonoBehaviour
    {
        public const float EarshotMeters = NpcEarshotProfile.ConversationFaintRadiusMeters;
        private static readonly string[] voices =
        {
            NpcVoiceCatalog.WatchmanDesignId,
            NpcVoiceCatalog.CheckersPlayerDesignId,
            NpcVoiceCatalog.CafeHusbandDesignId
        };
        private readonly Object[] owners = new Object[CityArchShelterConversationCatalog.RoleCount];
        private readonly Transform[] heads = new Transform[CityArchShelterConversationCatalog.RoleCount];
        private Transform listener;
        private Camera worldCamera;
        private NpcSpeechBubbleView bubbles;
        private CityArchShelterConversationSchedule schedule;
        private int shownSerial = -1;
        private bool hasVisibleLine, watching, warned;
        private CityArchShelterDayController cast;

        public bool IsInitialized { get; private set; }
        public double LifeSeconds { get; private set; }
        public bool AutoAdvance { get; set; } = true;
        internal bool PatrolPassing { get; set; }
        public NpcSpeechBubbleView Bubbles => bubbles;
        public CityArchShelterConversationSchedule Schedule => schedule;
        public string LastLineKey { get; private set; } = string.Empty;
        public int LastSpeakerRole { get; private set; } = -1;
        public int StartedLineCount => schedule?.StartedLineCount ?? 0;
        public Object Speaker(int role) => owners[role];
        public Transform Head(int role) => heads[role];

        /// <summary>Raised on the built shelter root once the camera exists; absent shelters get no channel.</summary>
        public static CityArchShelterConversationController Create(
            CityArchShelterWorldResult world, Transform hero, Camera camera, int seed)
        {
            if (world == null || world.Root == null) return null;
            var controller = world.Root.AddComponent<CityArchShelterConversationController>();
            controller.Initialize(world.ResidentRoots, hero, camera, seed);
            return controller;
        }

        public void Initialize(IReadOnlyList<Transform> residentRoots, Transform hero, Camera camera, int seed)
        {
            if (residentRoots == null) throw new ArgumentNullException(nameof(residentRoots));
            if (IsInitialized) throw new InvalidOperationException("The shelter conversation channel is already initialized.");
            for (int index = 0; index < residentRoots.Count; index++)
            {
                Transform root = residentRoots[index];
                if (root == null) continue;
                int role = root.name switch
                {
                    DefaultNpcPopulation.ArchHost => CityArchShelterConversationCatalog.StandingRole,
                    DefaultNpcPopulation.ArchProfessor => CityArchShelterConversationCatalog.SeatedRole,
                    DefaultNpcPopulation.ArchSleeper => CityArchShelterConversationCatalog.SleeperRole,
                    _ => -1
                };
                if (role < 0) continue;
                if (owners[role] != null)
                    throw new InvalidOperationException($"The shelter has two {root.name} residents.");
                var actor = root.GetComponentInChildren<VillageResidentPresentation>(true);
                owners[role] = actor;
                heads[role] = actor.Head;
            }
            if (owners[CityArchShelterConversationCatalog.StandingRole] == null ||
                owners[CityArchShelterConversationCatalog.SeatedRole] == null)
                throw new InvalidOperationException("The shelter conversation needs both warmers.");
            cast = GetComponent<CityArchShelterDayController>();
            listener = hero;
            if (cast) cast.BindVisitor(hero);
            worldCamera = camera;
            schedule = new CityArchShelterConversationSchedule(seed ^ 0x5348454C);
            bubbles = GetComponent<NpcSpeechBubbleView>();
            if (bubbles == null) bubbles = gameObject.AddComponent<NpcSpeechBubbleView>();
            bubbles.UseManualClock = true;
            bubbles.Initialize(camera, hero);
            IsInitialized = true;
            DeclareSpeakers();
        }

        private void LateUpdate()
        {
            if (!IsInitialized) return;
            bool paused = GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning;
            bubbles.RenderEnabled = !paused;
            if (AutoAdvance && !paused) Advance(Time.deltaTime);
        }

        /// <summary>Same bounded step in gameplay and the focused proofs; pause freezes all owned time.</summary>
        public void Advance(float deltaTime)
        {
            if (!IsInitialized || !isActiveAndEnabled || GameTimeScaleRuntime.IsPaused ||
                !GameSessionState.IsGameTimeRunning || deltaTime <= 0f) return;
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            // A hitch cannot replay a missed line or burst through a pause.
            LifeSeconds += Mathf.Min(deltaTime, .1f);
            if (worldCamera == null) worldCamera = Camera.main;
            if (!bubbles.IsDeclared(owners[0])) DeclareSpeakers();
            bubbles.AdvanceTo((float)LifeSeconds);

            bool inside = cast && cast.Observe(listener, Mathf.Min(deltaTime, .1f));
            if (inside != watching)
            {
                watching = inside;
                warned = false;
                bubbles.DismissAll();
                hasVisibleLine = false;
                // The interrupted reply is discarded. The next pair draws from the same remaining pool.
                if (inside)
                {
                    schedule.Advance(LifeSeconds, 0, false, presentRoles: PresentRoles(),
                        dayNumber: GameSessionState.CalendarAppearanceDayNumber);
                }
                else if (cast) cast.EndLine();
            }
            if (watching)
            {
                if (warned || cast.ReactionSeconds < CityArchShelterDayController.HushAt) return;
                warned = true;
                const string key = CityArchShelterConversationCatalog.HushKey;
                const int host = CityArchShelterConversationCatalog.StandingRole;
                if (bubbles.ShowAt(owners[host], LocalizationService.Get(key), (float)LifeSeconds,
                    (float)ResolveLineSeconds(key)))
                {
                    LastLineKey = key;
                    LastSpeakerRole = host;
                }
                return;
            }

            int available = 0, present = PresentRoles();
            for (int role = 0; role < owners.Length; role++)
            {
                Transform head = heads[role];
                if ((present & (1 << role)) == 0) continue;
                if (listener != null && Vector3.SqrMagnitude(head.position - listener.position) <= EarshotMeters * EarshotMeters)
                    available |= 1 << role;
            }
            bool alone = present == (1 << CityArchShelterConversationCatalog.StandingRole);
            const float mutterRange = NpcEarshotProfile.ConversationSolidRadiusMeters;
            bool inRange = alone
                ? available != 0 && (heads[CityArchShelterConversationCatalog.StandingRole].position -
                    listener.position).sqrMagnitude <= mutterRange * mutterRange
                : (available & (available - 1)) != 0;
            bool audible = inRange && !PatrolPassing &&
                !BarMinigameModalLock.IsAnyLocked && !SceneTransitionService.IsTransitioning;

            // The schedule owns order and timing; the shared delivery owns how
            // long each localized line stays up, measured here per line.
            double first = 0d, second = 0d;
            CityArchShelterConversationTurn current = schedule.Current;
            if (current.HasExchange)
            {
                first = ResolveLineSeconds(current.Exchange.FirstKey);
                second = ResolveLineSeconds(current.Exchange.SecondKey);
            }
            CityArchShelterConversationTurn turn = schedule.Advance(LifeSeconds, available, audible, first, second,
                present, GameSessionState.CalendarAppearanceDayNumber);
            if (!turn.IsSpeaking)
            {
                if (cast) cast.EndLine();
                if (hasVisibleLine) bubbles.DismissAll();
                hasVisibleLine = false;
            }
            else if (shownSerial != turn.LineSerial)
            {
                bubbles.DismissAll();
                Object speaker = owners[turn.SpeakerRole];
                string text = LocalizationService.Get(turn.LineKey);
                float duration = (float)ResolveLineSeconds(turn.LineKey);
                if (bubbles.ShowAt(speaker, text, (float)LifeSeconds, duration))
                {
                    hasVisibleLine = true;
                    if (cast) cast.StartLine(turn.SpeakerRole, turn.PartnerRole, duration);
                    LastLineKey = turn.LineKey;
                    LastSpeakerRole = turn.SpeakerRole;
                }
                shownSerial = turn.LineSerial;
            }
        }

        private int PresentRoles()
        {
            int roles = 0;
            for (int i = 0; i < heads.Length; i++)
                if (owners[i] && heads[i] && heads[i].gameObject.activeInHierarchy) roles |= 1 << i;
            return roles;
        }

        public static double ResolveLineSeconds(string key)
        {
            string text = LocalizationService.Get(key);
            return Mathf.Max(NpcSpeechBubbleView.VisibleSeconds,
                SpeechDelivery.ResolveSpokenDuration(text, SpeechDelivery.ReadingTailSeconds));
        }

        private void DeclareSpeakers()
        {
            if (!IsInitialized || bubbles == null) return;
            for (int role = 0; role < owners.Length; role++)
            {
                if (owners[role] == null || heads[role] == null) continue;
                bubbles.DeclareSpeaker(owners[role], heads[role], voices[role], NpcEarshotProfile.Conversation);
            }
        }

        private void OnEnable() { DeclareSpeakers(); }

        private void OnDisable()
        {
            if (cast) { cast.Observe(null); cast.EndLine(); }
            watching = false;
            schedule?.Reset();
            shownSerial = -1;
            hasVisibleLine = false;
            if (bubbles == null) return;
            bubbles.DismissAll();
            bubbles.RenderEnabled = false;
            for (int role = 0; role < owners.Length; role++)
                if (owners[role] != null) bubbles.WithdrawSpeaker(owners[role]);
        }
    }
}
