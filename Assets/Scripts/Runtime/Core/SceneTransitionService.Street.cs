using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    public sealed partial class SceneTransitionService
    {
        internal static bool BeginStreetPassage(PlayerDoorActionTarget handle, PlayerInteractor interactor)
        {
            if (IsTransitioning || interactor.gameObject.scene != SceneManager.GetActiveScene()) return false;
            bool entering = handle.Shot.id == nameof(DoorView.StreetIn);
            var stairs = entering ? null : handle.GetComponentInParent<StairwellInteriorRoot>();
            var city = entering ? FindAnyObjectByType<CityGameRoot>() : null;
            if (entering ? !city || city.Player.Interactor != interactor :
                !stairs || stairs.Player.Interactor != interactor) return false;

            var action = interactor.GetComponent<PlayerDoorActionController>();
            bool grip = false;
            if (!handle.TryBegin(interactor, () => grip = true)) return false;
            string target = entering ? SceneIds.StairwellInterior : SceneIds.City;
            var direction = entering ? DoorTransitionDirection.EnterBuilding : DoorTransitionDirection.ExitBuilding;
            if (!TryReserveTransition(target, CreateOperationId(), "door", direction.ToString()))
            {
                action.Cancel(handle);
                return false;
            }

            passageActor = action.GetComponent<PlayerMotor>();
            instance.StartCoroutine(instance.ExecuteSafely(
                instance.CrossStreet(city, stairs, action, handle, () => grip)));
            return true;
        }

        // The closing route can start across the hall. Let the normal approach
        // own that walk and reserve travel only at the measured handle contact.
        internal static bool BeginBarPassage(PlayerDoorActionTarget handle, PlayerInteractor interactor,
            out string operationId)
        {
            operationId = CreateOperationId();
            if (IsTransitioning || interactor.gameObject.scene != SceneManager.GetActiveScene()) return false;
            var action = interactor.GetComponent<PlayerDoorActionController>();
            var entrance = handle.GetComponent<BarEntrance>();
            var bar = entrance ? null : handle.GetComponentInParent<BarInteriorRoot>();
            var city = entrance ? FindAnyObjectByType<CityGameRoot>() : null;
            if (!action || !action.AtHandle || (entrance ? !city || city.Player.Interactor != interactor :
                !bar || bar.Player.Interactor != interactor)) return false;
            string target = entrance ? SceneIds.BarInterior : SceneIds.City;
            var direction = entrance ? DoorTransitionDirection.EnterBar : DoorTransitionDirection.ExitBar;
            if (!TryReserveTransition(target, operationId, "door", direction.ToString())) return false;

            passageActor = action.GetComponent<PlayerMotor>();
            instance.StartCoroutine(instance.ExecuteSafely(
                instance.CrossStreet(city, null, action, handle, () => action.AtHandle, entrance, bar)));
            return true;
        }

        // The district, traffic and weather always run in city coordinates.
        // Attach the ground floor to the porch only while the door is in shot.
        private IEnumerator CrossStreet(CityGameRoot city, StairwellInteriorRoot stairs,
            PlayerDoorActionController action, PlayerDoorActionTarget handle, Func<bool> hasGrip,
            BarEntrance entrance = null, BarInteriorRoot bar = null)
        {
            bool entering = city;
            string target = activeTargetScene;
            Scene source = action.gameObject.scene;
            var arrival = GameSessionState.StairwellArrival;
            bool pub = entrance || bar;
            string previousBar = GameSessionState.ActiveBarId;
            if (entrance) GameSessionState.EnterBar(entrance.BarId);
            var resident = entering && !pub ? null : LocationResidency.Find(target);
            activeResident = resident != null;
            Scene destination = resident?.Scene ?? default;
            var suspended = new List<GameObject>();
            var shot = gameObject.AddComponent<ApartmentPassage>();
            ResidentLocation parked = null;
            bool installed = false, committed = false;
            AsyncOperation load = null;
            try
            {
                shot.ApproachStreet(city, stairs, handle, entrance, bar);
                if (resident == null)
                {
                    var stale = SceneManager.GetSceneByName(target);
                    if (stale.isLoaded) yield return LocationResidency.Unload(stale);
                    load = TryStartAdditiveLoad(target);
                    if (load == null) yield break;
                    if (!entering) load.allowSceneActivation = false;
                    else
                    {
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
                }

                while (action && action.IsPlaying && (!hasGrip() || !shot.Framed)) yield return null;
                yield return null;
                if (!action || !action.AtHandle) yield break;
                if (entering)
                {
                    if (!pub && HomeMailbox.HasMail)
                    {
                        HomeEntrance.ShowMailReminder(city.Player.Interactor);
                        yield break;
                    }
                }
                else
                {
                    // Keep drawing the live grip above the city as its first district
                    // streams in. Only the new camera may be adopted by the installer.
                    shot.YieldMainCamera();
                    var departingBar = pub ? LocationResidency.CaptureSource(source, target) : null;
                    RequestOutgoingMusicFade(departingBar);
                    if (pub) GameSessionState.PrepareCityReturn();
                    else GameSessionState.PrepareHomeReturn();
                    if (load != null)
                    {
                        shot.BeginStreetPause(handle);
                        load.completed += _ =>
                        {
                            if (shot) shot.SuspendSourceListener();
                        };
                        load.allowSceneActivation = true;
                        while (!load.isDone) yield return null;
                        destination = SceneManager.GetSceneByName(target);
                    }
                    if (!destination.isLoaded || !SceneManager.SetActiveScene(destination)) yield break;
                    installed = true;
                    shot.BeginCitySetup(destination);
                    if (!StartComposition(destination, resident, "door", RuntimeComposition.FrameBudgetMilliseconds))
                        yield break;
                    // Unlike a black insert this grip is still being acted.
                    // Keep the presentation live while the world clock is held.
                    composition.KeepPassageLive();
                    while (composition.AdvanceFrame(ReportStartupCompositionStep))
                    {
                        shot.HoldStreetView();
                        try { yield return null; }
                        finally { shot.ResumeCitySetup(); }
                    }
                    if (composition.Failure != null || !action || !action.AtHandle) yield break;
                    if (load != null) yield return shot.FinishStreetPause();
                    shot.EndCitySetup();
                    if (!action || !action.AtHandle) yield break;
                    // The driver holds the simulation and audio clocks. The
                    // passage still owns input until the camera has settled.
                    ReleaseComposition();
                    city = FindAnyObjectByType<CityGameRoot>();
                    if (!city || !city.IsInitialized) yield break;
                    if (pub)
                    {
                        if (!city.World.TryGetBar(previousBar, out entrance))
                            entrance = city.World.Bars[0]; // Direct editor start has no lot id.
                        shot.BindBar(entrance, bar);
                    }
                    if (departingBar != null)
                    {
                        LocationResidency.Park(departingBar);
                        parked = departingBar;
                    }
                    else foreach (var root in source.GetRootGameObjects())
                    {
                        if (!root.activeSelf) continue;
                        suspended.Add(root);
                        root.SetActive(false);
                    }
                }

                if (pub && entering)
                {
                    if (resident != null)
                        foreach (var root in destination.GetRootGameObjects())
                            if (root.TryGetComponent(out bar)) break;
                    shot.BindBar(entrance, bar);
                }
                passageActor = city.Player.Motor;
                shot.JoinStreet(city, handle, action.transform);
                yield return shot.Cross();
                shot.SealStreet();
                if (entering)
                {
                    if (!pub)
                    {
                        GameSessionState.EnterHome();
                        GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.StreetDoor);
                    }
                    var outgoing = LocationResidency.CaptureSource(source, target);
                    if (outgoing == null) yield break;
                    RequestOutgoingMusicFade(outgoing);
                    LocationResidency.Park(outgoing);
                    parked = outgoing;
                    if (!SceneManager.SetActiveScene(destination)) yield break;
                    installed = true;
                    PreparedPassage = shot;
                    if (!TryEnterDestination(destination, resident)) yield break;
                    PreparedPassage = null;
                    if (pub)
                    {
                        bar = FindAnyObjectByType<BarInteriorRoot>();
                        if (!bar || !bar.IsInitialized) yield break;
                        passageActor = bar.Player.Motor;
                        shot.ArriveInside(bar.Player, Camera.main.GetComponent<PlayerCameraFollow>());
                    }
                    else
                    {
                        stairs = FindAnyObjectByType<StairwellInteriorRoot>();
                        if (!stairs || !stairs.IsInitialized) yield break;
                        passageActor = stairs.Player.Motor;
                        shot.TrackLanding(stairs);
                        shot.ArriveInside(stairs.Player, stairs.CameraFollow);
                    }
                }
                committed = true;
                var unload = entering || parked != null ? null : SceneManager.UnloadSceneAsync(source);
                yield return shot.ReturnCamera();
                while (unload != null && !unload.isDone) yield return null;
                if (unload != null) AreaAssetWarmup.NoteEviction();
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
                    if (pub) GameSessionState.EnterBar(previousBar);
                    else GameSessionState.PrepareStairwellArrival(arrival);
                    if (!entering) GameSessionState.CompleteCityReturn();
                    if (source.isLoaded)
                    {
                        SceneManager.SetActiveScene(source);
                        if (installed && destination.isLoaded)
                            foreach (var root in destination.GetRootGameObjects()) root.SetActive(false);
                        if (parked != null) LocationResidency.Enter(parked);
                        foreach (var root in suspended) if (root) root.SetActive(true);
                        if (action) action.Cancel(handle);
                        if (suspended.Count != 0 && stairs) ((IResidentArrival)stairs).Resume();
                    }
                    if (resident == null || installed)
                    {
                        if (destination.isLoaded && SceneManager.GetActiveScene() != destination)
                            SceneManager.UnloadSceneAsync(destination);
                        else if (load != null && !load.isDone)
                        {
                            load.completed += _ => DiscardUnusedLanding(target);
                            load.allowSceneActivation = true;
                        }
                    }
                }
            }
            FinishTransition("street_crossed", true);
        }
    }
}
