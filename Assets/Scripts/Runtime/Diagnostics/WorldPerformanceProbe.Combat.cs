#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    internal sealed partial class WorldPerformanceProbe
    {
        private IEnumerator CombatRoute()
        {
            if (route == "story") yield return Labyrinth();
            else
            {
                var selection = route switch
                {
                    "crane" => CombatTestMode.Crane,
                    "endless" => CombatTestMode.Endless,
                    "lab" => CombatTestMode.Laboratory,
                    _ => CombatTestMode.Standard
                };
                CombatTestRoot.WarehouseSeedForTests = route == "crane" ? 3 : route == "endless" ? 1 : 0;
                var settings = route == "endless" ? new CombatEncounterSettings(5) : CombatEncounterSettings.Default;
                Mark("combat_start");
                Require(CombatTestStartService.TryStart(new CombatTestSelection(
                    CombatLoadoutSelection.Default, selection, settings)), "Combat launch");
            }

            yield return Arrive("combat_load", SceneIds.CombatTest);
            var root = FindAnyObjectByType<CombatTestRoot>();
            Require(root && root.IsInitialized, "Combat initialization");
            yield return Frames("combat_arrival", 48);
            Debug.Log($"WORLD COMBAT mode={root.Mode} story={root.IsStoryContinuation} seed={root.WarehousePlan?.Seed} template={root.WarehousePlan?.Template} live={root.LiveOpponentCount}");
            if (route == "story")
            {
                Require(root.IsStoryContinuation, "Story not retained");
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatCrowbar, true);
            }
            yield return Pan("combat_pan", root.CameraFollow.Camera);
            yield return Pan("combat_repeat", root.CameraFollow.Camera);
            if (route == "lab")
            {
                foreach (CombatEnemyKind kind in Enum.GetValues(typeof(CombatEnemyKind)))
                {
                    Mark("lab_switch_" + kind);
                    // The Room encounter can own input at the end of a timed
                    // sample. Finish that round using the supported reset path.
                    if (root.RoomAttackCinematicActive || root.Taunt && root.Taunt.IsActive)
                        root.ResetRound();
                    yield return WaitFor(phase, () => GameInput.CanRead(GameInputContext.Gameplay) &&
                        (!root.Taunt || !root.Taunt.IsActive), 15);
                    Require(root.SpawnLaboratoryEnemy(kind) && root.LaboratoryEnemy == kind, "Spawn " + kind);
                    yield return Frames("lab_ready_" + kind, 18);
                    yield return Fight(root, "lab_fight_" + kind, 2.3);
                }
                yield break;
            }

            if (route == "standard")
            {
                foreach (var fridge in root.WarehousePlan.Refrigerators)
                {
                    if (fridge.Floor == 0) continue;
                    GameSessionState.TryCollectWorldItem(fridge.SourceId, fridge.Floor == 1 ?
                        InventoryItemId.RottenFishBellyCan : InventoryItemId.RottenFishHeadCan);
                }
                foreach (var fridge in root.WarehousePlan.Refrigerators)
                    if (fridge.Floor == 0)
                        root.Player.Motor.Teleport(fridge.Approach + Vector3.up * PlayerFactory.GroundedRootOffset);
                root.CameraFollow.Snap();
                yield return Frames("warehouse_reveal", 90);
            }
            if (route is "endless" or "story")
            {
                foreach (var actor in root.Opponents)
                {
                    if (!actor.gameObject.activeInHierarchy || actor.IsCrane || actor.State.IsDefeated) continue;
                    Vector3 dest = actor.transform.position;
                    bool found = false;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 point = dest + Quaternion.Euler(0, i * 45f, 0) * Vector3.back * 1.45f;
                        if (!root.WarehouseArea.TryGetHeight(point, out float floor, .4f)) continue;
                        point.y = floor + PlayerFactory.GroundedRootOffset;
                        root.Player.Motor.Teleport(point);
                        root.Hero.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(dest - point, Vector3.up));
                        root.CameraFollow.Snap();
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                yield return Frames("warehouse_close", 24);
            }
            yield return Fight(root, "warehouse_fight", route == "endless" ? 18 : 7);
            root.ResetRound();
            yield return Frames("warehouse_reset_frames", 60);
            if (route == "endless")
            {
                Require(root.NewWarehouseLayout(3), "New layout");
                yield return Frames("warehouse_rebuild", 90);
            }
            if (route == "standard")
            {
                Require(root.Cutscenes.TryPlay(WarehouseDoorAmbushScene.CutsceneId), "Door preview");
                yield return WaitFor("warehouse_ambush", () => root.Cutscenes.ElapsedSeconds > 1.5, 15);
                Require(root.Cutscenes.Restart(), "Door preview restart");
                yield return WaitFor("warehouse_ambush_replay", () => root.Cutscenes.IsInteractivePlayback, 30);
                Require(root.Hero.IsRestrained, "Door preview lost actor");
                Debug.Log("WORLD AMBUSH restarted interactive");
                yield return Frames("warehouse_after_ambush", 110);
            }
        }

        private IEnumerator Fight(CombatTestRoot root, string name, double seconds)
        {
            Mark(name);
            long steps = root.SimulationSubsteps, ticks = root.TotalSimulationTicks;
            long movement = root.SimulationMovementTicks, actors = root.SimulationActorTicks;
            long presentation = root.SimulationPresentationTicks;
            double dropped = root.SimulationDroppedSeconds;
            int strikes = 0, live = root.LiveOpponentCount;
            double next = Now, end = next + seconds;
            while (Now < end && !root.Hero.State.IsDefeated)
            {
                if (Now >= next)
                {
                    if (!root.IsOpponentFocused) root.SetOpponentFocus(true);
                    if (root.Hero.RequestAttack()) strikes++;
                    next = Now + .55;
                }
                live = Mathf.Max(live, root.LiveOpponentCount);
                yield return null;
            }
            double ms = 1000d / System.Diagnostics.Stopwatch.Frequency;
            Debug.Log(FormattableString.Invariant($"WORLD FIGHT {name} attacks={strikes} live={live} steps={root.SimulationSubsteps-steps} lost={root.SimulationDroppedSeconds-dropped:F5} totalMs={(root.TotalSimulationTicks-ticks)*ms:F2} movementMs={(root.SimulationMovementTicks-movement)*ms:F2} actorsMs={(root.SimulationActorTicks-actors)*ms:F2} presentationMs={(root.SimulationPresentationTicks-presentation)*ms:F2}"));
        }

        private IEnumerator Labyrinth()
        {
            Mark("maze_load");
            GameSessionState.BeginNewGame();
            GameSessionState.TryStartGameTimeFromWake();
            GameSessionState.CommitHomeSleepAppearance();
            GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.ApartmentDoor);
            yield return SceneManager.LoadSceneAsync(SceneIds.StairwellInterior);
            var stair = FindAnyObjectByType<StairwellInteriorRoot>();
            Require(stair && stair.IsInitialized, "Labyrinth");
            yield return Frames("maze_entry", 90);
            var puzzles = stair.LabyrinthPuzzles;
            var mode = puzzles.PuzzleMode;
            int[][] actions = { new[] {0,0,1,2,2,3}, new[] {5,7}, new[] {8,8,9,10,10,11} };
            for (int stage = 1; stage <= 3; stage++)
            {
                int[] sequence = actions[stage - 1];
                StairwellLabyrinthPuzzleInteraction first = null;
                foreach (var control in puzzles.Controls)
                    if ((int)control.Action == sequence[0]) { first = control; break; }
                Require(first != null, "Missing puzzle");
                stair.Player.Motor.Teleport(first.Plan.EntryRootPosition);
                stair.CameraFollow.Snap();
                yield return Frames("maze_room_" + stage, 65);
                Mark("maze_puzzle_" + stage);
                Require(first.Begin(), "Puzzle entry");
                yield return WaitFor(phase, () => mode.IsSettled, 3);
                foreach (int action in sequence)
                {
                    for (int j = 0; j < 4 && (int)mode.SelectedControl.Action != action; j++) mode.Select(1);
                    Require((int)mode.SelectedControl.Action == action && mode.OperateSelected(), "Operate puzzle");
                    int revision = puzzles.State.Revision;
                    yield return null;
                    yield return WaitFor(phase, () => !mode.IsOperating && !mode.HasQueuedOperation, 6);
                    Require(revision != puzzles.State.Revision, "Puzzle revision");
                }
                mode.RequestExit();
                yield return WaitFor(phase, () => !mode.IsActive, 4);
                Require(puzzles.State.CanPassGate(stage), "Gate");
                if (stage == 1)
                    GameSessionState.TryCollectWorldItem(StairwellLabyrinthPuzzles.FlashlightSourceId, InventoryItemId.ChestFlashlight);
                else if (stage == 2)
                {
                    GameSessionState.TryCollectWorldItem(StairwellLabyrinthPuzzles.CrowbarSourceId, InventoryItemId.CombatCrowbar);
                    GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatCrowbar, true);
                    yield return Frames("maze_awaken", 50);
                    stair.Player.Motor.Teleport(stair.World.Root.TransformPoint(new Vector3(-3.9f, 12.04f, 14f)));
                    stair.CameraFollow.Snap();
                    Mark("maze_crowd");
                    double until = Now + 7;
                    int mobile = 0;
                    while (Now < until)
                    {
                        mobile = Mathf.Max(mobile, stair.Encounter.MobileCount);
                        yield return null;
                    }
                    Debug.Log($"WORLD MAZE awake={stair.Encounter.State.Awakened} mobile={mobile}");
                    GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatCrowbar, false);
                }
                else GameSessionState.TryCollectWorldItem(StairwellLabyrinthPuzzles.PistolSourceId, InventoryItemId.CombatPistol);
                yield return Frames("maze_after_" + stage, 50);
            }
            var door = stair.WarehouseEntrance;
            stair.Player.Motor.Teleport(door.GetComponent<PlayerDoorActionTarget>().Plan.EntryRootPosition);
            stair.CameraFollow.Snap();
            yield return Frames("maze_door", 65);
            Require(door.CanInteract(stair.Player.Interactor), "Warehouse entrance");
            door.Interact(stair.Player.Interactor);
            yield return WaitFor("maze_exit", () => SceneTransitionService.IsTransitioning ||
                SceneManager.GetActiveScene().name == SceneIds.CombatTest, 8);
        }
    }
}
#endif
