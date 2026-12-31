using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The calendar is sampled on entry. Midnight never changes an occupied
    /// apartment. Only the covered sleep cut and explicit debug selection
    /// can change the current visit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeApartmentDayController : MonoBehaviour
    {
        private readonly List<DayGroup> groups = new List<DayGroup>();
        private HomeInteriorRoot home;
        private MinigameDebugWindow debugWindow;
        private Action<int> applyDay;
        private HomeBalconyCorruptionBarrier balconyBarrier;

        public bool IsInitialized { get; private set; }
        public int AppliedDayNumber { get; private set; }
        public int PendingDayNumber => GameSessionState.HomeAppearanceDayNumber;
        public HomeBalconyCorruptionBarrier BalconyBarrier => balconyBarrier;

        public void Initialize(HomeInteriorRoot homeRoot, Action<int> apply)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The apartment day controller is already initialized.");
            }

            home = homeRoot != null
                ? homeRoot
                : throw new ArgumentNullException(nameof(homeRoot));
            applyDay = apply;
            balconyBarrier = home.Balcony != null
                ? home.Balcony.GetComponent<HomeBalconyCorruptionBarrier>() : null;
            if (balconyBarrier == null)
                throw new InvalidOperationException("The apartment needs its authored balcony door barrier.");
            balconyBarrier.BindPlayer(home.Player);
            IsInitialized = true;
            ApplyOnArrival();
        }

        // Both cold construction and a resident return happen under cover.
        // A generic OnEnable (e.g. resuming a hidden UI) is not a new visit.
        internal void ApplyOnArrival()
        {
            if (AppliedDayNumber != PendingDayNumber) Apply(PendingDayNumber);
        }

        public void BindDebugWindow(MinigameDebugWindow window)
        {
            debugWindow = window;
        }

        public void RegisterDayGroup(
            GameObject visualGroup,
            int firstDayNumber,
            int lastDayNumber)
        {
            if (visualGroup == null)
            {
                throw new ArgumentNullException(nameof(visualGroup));
            }

            if (firstDayNumber < HomeApartmentDayRules.FirstDayNumber ||
                lastDayNumber > HomeApartmentDayRules.LastDayNumber ||
                firstDayNumber > lastDayNumber)
            {
                throw new ArgumentOutOfRangeException(nameof(firstDayNumber),
                    "A visual group requires an inclusive day range within 1-7.");
            }

            for (int index = 0; index < groups.Count; index++)
            {
                if (groups[index].Root == visualGroup)
                {
                    throw new InvalidOperationException(
                        "An apartment visual group can be registered only once.");
                }
            }

            var group = new DayGroup(
                visualGroup, firstDayNumber, lastDayNumber);
            groups.Add(group);
            if (IsInitialized)
            {
                group.Apply(AppliedDayNumber);
            }
        }

        /// <summary>Explicit preview only, including a return to the current calendar day.</summary>
        public bool RefreshImmediate()
        {
            if (!IsInitialized || AppliedDayNumber == PendingDayNumber ||
                IsHomeBusy(home) ||
                (BarMinigameModalLock.IsAnyLocked &&
                 (debugWindow == null || !debugWindow.IsOpen)))
            {
                return false;
            }

            Apply(PendingDayNumber);
            return true;
        }

        /// <summary>
        /// The sleep presentation calls this while its cut fully covers the
        /// room. Only that bed's held sleep pose permits the mid-action room
        /// and hero swap; ordinary refreshes still wait for a safe boundary.
        /// </summary>
        public bool CommitSleepAppearance(HomeBedInteraction owner)
        {
            if (!IsInitialized || !isActiveAndEnabled || home == null ||
                !home.isActiveAndEnabled ||
                owner == null || owner != home.Bed ||
                !owner.isActiveAndEnabled || !owner.OwnsActiveInteraction ||
                home.AnimatedInteraction == null ||
                owner.Controller != home.AnimatedInteraction ||
                home.AnimatedInteraction.Phase !=
                    PlayerAnimatedInteractionPhase.Looping ||
                SceneTransitionService.IsTransitioning ||
                (home.Opening != null &&
                 home.Opening.isActiveAndEnabled &&
                 home.Opening.Phase != HomeOpeningPhase.Complete))
            {
                return false;
            }

            if (!(home.Player.Visual is Player3DCharacterPresentation hero) ||
                hero.CorruptionAppearance == null)
                return false;

            GameSessionState.CommitHomeSleepAppearance();
            // Normal hero updates deliberately defer an appearance change
            // throughout contextual clips. This covered, validated sleep
            // handoff applies the same shared owner before the first wake
            // frame, without replacing the rig or altering its held pose.
            hero.CorruptionAppearance.ApplyLevel(GameSessionState.HeroCorruptionLevel);
            Apply(PendingDayNumber);
            return true;
        }

        public static bool IsHomeBusy(HomeInteriorRoot homeRoot)
        {
            if (homeRoot == null)
            {
                return false;
            }

            if (SceneTransitionService.IsTransitioning ||
                (homeRoot.Opening != null &&
                 homeRoot.Opening.isActiveAndEnabled &&
                 homeRoot.Opening.Phase != HomeOpeningPhase.Complete) ||
                (homeRoot.AnimatedInteraction != null &&
                 homeRoot.AnimatedInteraction.IsActive))
            {
                return true;
            }

            PlayerDoorActionController doorAction =
                homeRoot.Player.GameObject == null
                    ? null
                    : homeRoot.Player.GameObject.GetComponent<
                        PlayerDoorActionController>();
            return doorAction != null && doorAction.IsPlaying;
        }

        private void Apply(int dayNumber)
        {
            for (int index = 0; index < groups.Count; index++)
            {
                groups[index].Apply(dayNumber);
            }

            applyDay?.Invoke(dayNumber);
            home.DayNight.SetCurtainDay(dayNumber);
            balconyBarrier.RefreshAppearance(dayNumber);
            home.AlarmClock.ApplyApartmentDay(dayNumber);
            AppliedDayNumber = dayNumber;
        }

        private readonly struct DayGroup
        {
            public DayGroup(GameObject root, int firstDay, int lastDay)
            {
                Root = root;
                FirstDay = firstDay;
                LastDay = lastDay;
            }

            public GameObject Root { get; }
            private int FirstDay { get; }
            private int LastDay { get; }

            public void Apply(int dayNumber)
            {
                if (Root != null)
                {
                    Root.SetActive(dayNumber >= FirstDay && dayNumber <= LastDay);
                }
            }
        }
    }
}
