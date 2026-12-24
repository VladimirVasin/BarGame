using BarPromenade.Runtime.World;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class PlayerAnimatedInteractionController
    {
        private readonly SeatedBalance seatMotion = new();
        private readonly Collider[] seatObstacles = new Collider[12];
        private bool seatActive, seatPlanted, sideStool, seatContact, palmContact, bootContact;
        private int seatSequence;
        private bool riseTested;
        private float transferLevel;
        private bool slipping;
        private BarDrinkShopController seatShop;
        private MountainRoadCafeMenuController seatCafe;
        internal IntoxicationStatusController SeatStatus { get; set; }
        internal SeatedBalance SeatMotion => seatActive ? seatMotion : null;

        internal void BindSeat(SeatSupport support, BarDrinkShopController shop = null,
            MountainRoadCafeMenuController cafe = null)
        {
            seatActive = true;
            seatShop = shop;
            seatCafe = cafe;
            sideStool = timeline.Definition.LoopClipName == CounterSeatInteraction.BarLoopClipName;
            seatPlanted = actionHip.y - entryPose.RootPosition.y < .56f;
            slipping = seatContact = palmContact = bootContact = riseTested = false;
            transferLevel = GameSessionState.IntoxicationLevel / 100f;
            seatMotion.Reset(support, PlayerBalanceRules.EpisodeSeed(GameSessionState.CitySeed,
                GameSessionState.BalanceCheckSequence + ++seatSequence), GameSessionState.IntoxicationLevel);
        }

        internal bool DetachSeatPose()
        {
            if (!seatActive || !ownsClipPresentation || !clipPresentation.IsClipActive ||
                player.Visual is not Player3DCharacterPresentation hero) return false;
            // Update may already have resampled the base before this frame's
            // fall decision. Reclaim the last visible lean and wrist contacts.
            if (!hero.RestorePresentedBalancePose() && !IsNestedLoopActionActive) ApplyCurrentPresentation();
            hero.EndClipForHandoff(fromSeat: true);
            ownsClipPresentation = false;
            return true;
        }

        private void ClearSeat()
        {
            if (seatActive && player.Visual is Player3DCharacterPresentation hero && hero)
                hero.SeatedIdle = false;
            seatActive = false;
            seatShop = null;
            seatCafe = null;
        }

        // Keep sample and dock on exactly the same clock. The first reach can
        // stall, or fail and return to the cushion before the real push.
        private float SeatProgress
        {
            get
            {
                float t = timeline.ClipProgress;
                if (seatMotion.Support == SeatSupport.Passenger) return t;
                if (Phase == PlayerAnimatedInteractionPhase.Looping) return 0;
                float drunk = Mathf.InverseLerp(.2f, 1f, transferLevel);
                if (Phase == PlayerAnimatedInteractionPhase.Exiting)
                {
                    float retry = Mathf.InverseLerp(.78f, 1, transferLevel);
                    float attempt = t < .28f ? .12f * Mathf.Pow(Mathf.Sin(Mathf.PI * t / .28f), 2)
                        : Mathf.InverseLerp(.28f, 1, t);
                    return Mathf.Lerp(t, attempt, retry);
                }
                float hesitate = Mathf.Sin(t * Mathf.PI) * Mathf.Sin(t * 4 * Mathf.PI);
                return Mathf.Clamp01(t + .054f * drunk * hesitate);
            }
        }

        private Vector3 SeatDisplacement
        {
            get
            {
                if (!seatActive || IsNestedLoopActionActive || stationaryCleanup != null ||
                    seatMotion.Restrained || Phase != PlayerAnimatedInteractionPhase.Looping) return Vector3.zero;
                Vector2 shift = Vector2.ClampMagnitude(seatMotion.Lean * .0012f, .021f)
                    + seatMotion.FallAxis * (.105f * seatMotion.Slip);
                if (seatMotion.Support == SeatSupport.Stool) shift.y = Mathf.Min(0, shift.y);
                return player.GameObject.transform.rotation * new Vector3(shift.x, 0, shift.y);
            }
        }

        private bool FreeSeat => !GameSessionState.BlackoutPending && !SceneTransitionService.IsTransitioning &&
            !GameTimeScaleRuntime.IsPaused && !InventoryController.IsAnyOpen && !BarMinigameModalLock.IsAnyLocked &&
            !IsNestedLoopActionActive && stationaryCleanup == null && !seatMotion.Restrained &&
            (seatShop == null || !seatShop.IsOpen || !seatShop.IsPresentationSuspended &&
                !seatShop.IsClosingDepartureRequested && (seatShop.CanStandAfterMenuRested ||
                seatShop.CanRepeatServedDrink)) &&
            (seatCafe == null || seatCafe.State == MountainRoadCafeMenuState.Resting);

        private bool AdvanceSeat(float seconds)
        {
            if (seconds <= 0 || GameTimeScaleRuntime.IsPaused) return false;
            if (Phase == PlayerAnimatedInteractionPhase.Looping)
            {
                transferLevel = GameSessionState.IntoxicationLevel / 100f;
                if (seatMotion.Support == SeatSupport.Passenger && !IsNestedLoopActionActive)
                {
                    seatMotion.Ride(GetResolvedActionHipPosition(), player.GameObject.transform.rotation, seconds);
                    if (player.Visual is Player3DCharacterPresentation rider)
                        rider.RideMotion(seatMotion.PassengerLean.magnitude * .21f, seconds);
                }
                bool free = FreeSeat && player.Interactor != null && player.Interactor.InputEnabled;
                if (free && seatMotion.Falling && TryLeaveSeat(seatMotion.FallAxis)) return true;
                bool arm = player.Visual is Player3DCharacterPresentation hero && hero.SeatHandFree(seatMotion.Lean.x > 0);
                seatMotion.Advance(seconds, GameSessionState.IntoxicationLevel, free, arm, seatPlanted);
                if (!slipping && seatMotion.Slip > 0 && !ClearFallPath(seatMotion.FallAxis)) seatMotion.Recover();
                slipping = seatMotion.Slip > 0;
            }
            else if (Phase == PlayerAnimatedInteractionPhase.Exiting && FreeSeat && !riseTested &&
                SeatProgress >= .84f && SeatProgress < .98f && transferLevel > .8f)
            {
                riseTested = true;
                if (seatMotion.Lean.magnitude > 13 && TryLeaveSeat(seatMotion.Lean.normalized)) return true;
            }
            return false;
        }

        private Vector3 WorldDirection(Vector2 axis) =>
            player.GameObject.transform.rotation * new Vector3(axis.x, 0, axis.y);

        private bool ClearFallPath(Vector2 axis)
        {
            // Test the shoulder sweep above the seat, then the landing.
            // A full buffer means no safe clearance proof, so keep the brace.
            Vector3 direction = WorldDirection(axis);
            Vector3 hip = GetCurrentPelvisPosition();
            Vector3 floor = hip + direction * .85f;
            floor.y = entryPose.RootPosition.y;
            if (!player.Motor.IsInteractionApproachSupported(floor)) return false;
            Vector3 start = hip + Vector3.up * .31f;
            return EmptyCapsule(start, start + direction * .78f, .165f) &&
                EmptyCapsule(floor + Vector3.up * .25f, floor + Vector3.up * .74f, .145f);
        }

        private bool EmptyCapsule(Vector3 a, Vector3 b, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, seatObstacles,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool clear = count < seatObstacles.Length;
            for (int i = 0; i < count; i++)
            {
                if (!seatObstacles[i].transform.IsChildOf(player.GameObject.transform)) clear = false;
                seatObstacles[i] = null;
            }
            return clear;
        }

        private bool TryLeaveSeat(Vector2 axis)
        {
            if (SeatStatus != null && ClearFallPath(axis) && SeatStatus.TrySeatFall(this, WorldDirection(axis),
                GetCurrentPelvisPosition(), Mathf.Clamp(1.25f + seatMotion.Speed * Mathf.Deg2Rad, 1.25f, 2.6f)))
                return true;
            seatMotion.Recover();
            return false;
        }

        private void PresentSeat(Player3DCharacterPresentation hero)
        {
            float t = SeatProgress;
            hero.ApplySeatPose(seatMotion, Phase, t, sideStool, transferLevel, seatPlanted);
            if (seatMotion.Support == SeatSupport.Passenger)
            {
                if (!seatContact && Phase == PlayerAnimatedInteractionPhase.Entering && t >= .72f)
                {
                    seatContact = true;
                    RetroAudio.PlayAt(RetroSfxId.SeatSpring, hero.Registry.Anchors.Pelvis.position);
                }
                if (!bootContact && Phase == PlayerAnimatedInteractionPhase.Exiting && t >= .28f)
                {
                    bootContact = true;
                    RetroAudio.PlayAt(RetroSfxId.SeatSpring, hero.Registry.Anchors.Pelvis.position, .6f);
                }
                return;
            }
            if (Phase == PlayerAnimatedInteractionPhase.Entering)
            {
                if (sideStool && !palmContact && t >= .45f)
                {
                    palmContact = true;
                    RetroAudio.PlayAt(RetroSfxId.PalmCatch, hero.Registry.Anchors.Pelvis.position +
                        player.GameObject.transform.forward * .4f, .22f);
                }
                if (!seatContact && t >= (sideStool ? .58f : seatMotion.Support is SeatSupport.Board or SeatSupport.Chair ? .52f : .96f))
                {
                    seatContact = true;
                    RetroAudio.PlayAt(RetroSfxId.SeatSpring, hero.Registry.Anchors.Pelvis.position, .45f + transferLevel * .3f);
                }
            }
            if (Phase == PlayerAnimatedInteractionPhase.Exiting && !bootContact && t >= (sideStool ? .34f : .44f))
            {
                bootContact = true;
                if (!HeroFootstepGround.TryPlay(exitPose.RootPosition, player.GameObject.transform, hero.BareFeet, .36f))
                    RetroAudio.PlayAt(hero.BareFeet ? RetroSfxId.BareHard : RetroSfxId.Footstep, exitPose.RootPosition, .36f);
            }
        }

        internal void ApplySeatCamera(ref Vector3 position, ref Quaternion rotation)
        {
            if (!seatActive || Phase != PlayerAnimatedInteractionPhase.Looping || !FreeSeat) return;
            Vector2 tilt = seatMotion.Lean + seatMotion.HeadLag * .6f;
            float weight = Mathf.InverseLerp(.2f, .9f, seatMotion.Intensity);
            position += WorldDirection(Vector2.ClampMagnitude(tilt * .003f, .065f)) * weight;
            rotation *= Quaternion.Euler((tilt.y + seatMotion.Nod) * .23f * weight, 0, -tilt.x * .18f * weight);
        }
    }
}
