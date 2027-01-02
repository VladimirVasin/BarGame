using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    public sealed partial class SceneTransitionService
    {
        private static PlayerMotor passageActor;
        internal static ApartmentPassage PreparedPassage { get; private set; }

        // Only the actor driven by this transfer can keep its interaction clock
        // running. Every other interaction still sees the usual transition guard.
        internal static bool Guides(PlayerMotor motor) => motor && motor == passageActor;

        internal static void BeginApartmentPassage(PlayerDoorActionTarget handle, PlayerInteractor interactor)
        {
            if (IsTransitioning || interactor.gameObject.scene != SceneManager.GetActiveScene()) return;
            var home = handle.GetComponentInParent<HomeInteriorRoot>();
            var stairs = handle.GetComponentInParent<StairwellInteriorRoot>();
            if (home ? home.Player.Interactor != interactor : !stairs || stairs.Player.Interactor != interactor) return;
            // The peephole shares HomeExit.CanInteract. Gate only the outward crossing, before the grip.
            if (home && !GameSessionState.Outfit.IsDressed)
            {
                home.Exit.RemindToDress();
                return;
            }
            var action = interactor.GetComponent<PlayerDoorActionController>();
            bool grip = false;
            if (!handle.TryBegin(interactor, () => grip = true))
            {
                GameLog.Info("interaction", "apartment_grip_rejected",
                    GameLog.Field("door", handle.name),
                    GameLog.Field("root_y", interactor.transform.position.y),
                    GameLog.Field("dock_y", handle.Gesture.EntryRootPosition.y));
                return;
            }
            string target = home ? SceneIds.StairwellInterior : SceneIds.HomeInterior;
            var direction = home ? DoorTransitionDirection.ExitApartment : DoorTransitionDirection.EnterApartment;
            var previous = GameSessionState.StairwellArrival;
            if (home) GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.ApartmentDoor);
            if (!TryReserveTransition(target, CreateOperationId(), "door", direction.ToString()))
            {
                GameSessionState.PrepareStairwellArrival(previous);
                action.Cancel(handle);
                return;
            }

            passageActor = action.GetComponent<PlayerMotor>();
            instance.StartCoroutine(instance.ExecuteSafely(
                instance.CrossApartment(home, stairs, action, previous, handle, () => grip)));
        }

        private IEnumerator CrossApartment(HomeInteriorRoot home, StairwellInteriorRoot stairs,
            PlayerDoorActionController action,
            StairwellArrivalKind previous, PlayerDoorActionTarget handle, Func<bool> hasGrip)
        {
            string target = activeTargetScene;
            Scene source = action.gameObject.scene;
            var resident = LocationResidency.Find(target);
            activeResident = resident != null;
            Scene destination = resident?.Scene ?? default;
            var shot = gameObject.AddComponent<ApartmentPassage>();
            var suspended = new List<GameObject>();
            bool committed = false;
            bool entering = false;
            try
            {
                shot.Approach(home, stairs);
                if (resident == null)
                {
                    // A sleeping ordinary landing cannot be used after the dream.
                    var stale = SceneManager.GetSceneByName(target);
                    if (stale.isLoaded) yield return LocationResidency.Unload(stale);
                    var load = TryStartAdditiveLoad(target);
                    if (load == null) yield break;
                    while (!load.isDone) yield return null;
                    destination = SceneManager.GetSceneByName(target);
                    if (!destination.isLoaded) yield break;
                    using var construction = new RuntimeComposition(shot.Prepare(destination));
                    while (construction.AdvanceFrame(null))
                    {
                        if (!action || !action.IsPlaying) yield break;
                        yield return null;
                    }
                }

                while (action && action.IsPlaying && (!hasGrip() || !shot.Framed))
                    yield return null;
                if (!action || !action.AtHandle) yield break;
                // The closed grip must have made it through LateUpdate at least once.
                yield return null;
                if (!action || !action.AtHandle) yield break;
                shot.RememberGrip(action);
                RequestOutgoingMusicFade();
                foreach (GameObject root in source.GetRootGameObjects())
                {
                    if (!root.activeSelf) continue;
                    suspended.Add(root);
                    root.SetActive(false);
                }

                if (!SceneManager.SetActiveScene(destination)) yield break;
                entering = true;
                PreparedPassage = resident == null ? shot : null;
                if (!TryEnterDestination(destination, resident)) yield break;
                PreparedPassage = null;
                var landing = home ? FindAnyObjectByType<StairwellInteriorRoot>() : null;
                var apartment = stairs ? FindAnyObjectByType<HomeInteriorRoot>() : null;
                if (home ? !landing || !landing.IsInitialized : !apartment || !apartment.IsInitialized) yield break;
                passageActor = home ? landing.Player.Motor : apartment.Player.Motor;
                shot.Join(landing, apartment);
                committed = true;
                // The sill, light and room return are now in the destination.
                // Neither direction holds the whole source in memory.
                var release = SceneManager.UnloadSceneAsync(source);
                yield return shot.Cross();
                while (release != null && !release.isDone) yield return null;
                AreaAssetWarmup.NoteEviction();
                yield return LocationResidency.Trim(target);
            }
            finally
            {
                PreparedPassage = null;
                if (shot)
                {
                    shot.Release(committed);
                    Destroy(shot);
                }
                if (!committed)
                {
                    GameSessionState.PrepareStairwellArrival(previous);
                    if (source.isLoaded)
                    {
                        SceneManager.SetActiveScene(source);
                        if (entering && destination.isLoaded)
                            foreach (var root in destination.GetRootGameObjects()) root.SetActive(false);
                        foreach (var root in suspended) if (root) root.SetActive(true);
                        if (action) action.Cancel(handle);
                        if (suspended.Count != 0 && (home || stairs))
                            ((IResidentArrival)home ?? stairs).Resume();
                    }
                    if (resident == null || entering)
                    {
                        if (destination.isLoaded && SceneManager.GetActiveScene() != destination)
                            SceneManager.UnloadSceneAsync(destination);
                        else if (activeLoadOperation != null && !activeLoadOperation.isDone)
                            activeLoadOperation.completed += _ => DiscardUnusedLanding(target);
                    }
                }
            }
            FinishTransition("apartment_crossed", true);
        }

        private static void DiscardUnusedLanding(string target)
        {
            var scene = SceneManager.GetSceneByName(target);
            if (scene.isLoaded && scene != SceneManager.GetActiveScene() && !IsTransitioning)
                SceneManager.UnloadSceneAsync(scene);
        }
    }
}
