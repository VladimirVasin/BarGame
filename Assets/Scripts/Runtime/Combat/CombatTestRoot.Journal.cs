using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed partial class CombatTestRoot
    {
        internal static CombatTestRoot JournalRoot { get; private set; }
        internal DuelJournal JournalForDiagnostics => duelJournal;
        internal double JournalCollectorMilliseconds { get; private set; }
        internal long TotalLatePoseTicks { get; private set; }
        internal string JournalDirectory { get; private set; }
        private DuelJournal duelJournal;
        private CombatJournalFrameObserver journalObserver;
        private JournalActorState journalHero;
        private readonly List<JournalActorState> journalOpponents = new List<JournalActorState>(8);
        private long journalTick, journalFrameStart, journalSimulationTicks, journalPoseTicks, journalContactTicks;
        private long journalLastCollector, journalSnapshotTicks;
        private long journalLatePoseTicks, journalImpactApplyTicks;
        private int journalLatePoseFrame = -1, journalTimingRepeats = -1;
        private ulong journalTimingStamp;
        private double journalUpdateToLateMilliseconds;
        private bool journalLateFrameCaptured;
        private long journalRenderBegin, journalRenderEnd;
        private int journalRenderContexts;
        private long journalQueriesAtFrameStart, journalSaturationsAtFrameStart;
        private JournalStageCounters journalStagesAtFrameStart;
        private PlayerJacketCloth journalJacket;
        private PlayerHair journalHair;
        private PlayerScarfPresentation journalScarf;
        private CombatShotgunSling journalSling;
        private int journalMeasuredFrame;
        private int journalRound, journalFrameSubsteps, journalFrozenSteps, journalPoseSamples;
        private double journalSeconds, journalLastSnapshot = -1d, journalFrameMilliseconds;
        private bool journalRoundOpen, journalResultWritten, journalInputAllowed, journalAttackHeld, journalFrozen;
        private bool journalForceSnapshot, journalFocus = true;
        private string journalForcedSnapshotReason;
        private bool journalFailureReported;
        private string journalInputOwner;
        private WorldItemFoundScreen journalFoundScreen;
        private PlayerAnimatedInteractionController journalInteraction;
        private SecondaryMotionBakeRuntime.DiagnosticsSnapshot journalBakeDiagnostics;
        private bool journalMovementCaptured, journalMovementFocused, journalMovementAwaitingNeutral, journalTargetFocused;
        private int journalMovementKeys;
        private Vector2 journalMovementStick, journalMovementInput;
        private ProfilerRecorder journalMain, journalRender, journalGc, journalTargetWait;
        private readonly FrameTiming[] journalGpu = new FrameTiming[1];
        private bool journalGpuEnabled;
        private static readonly string[] JournalPhases = Enum.GetNames(typeof(MeleePhase));
        private static readonly string[] JournalGrips = Enum.GetNames(typeof(CombatArmSupportState));
        private static readonly string[] JournalIntents = Enum.GetNames(typeof(CombatOpponentIntent));
        private static readonly string[] JournalOpponentStyles = Enum.GetNames(typeof(CombatOpponentStyle));
        private static readonly string[] JournalBakeResults = Enum.GetNames(typeof(SecondaryMotionBakeResult));
        private static readonly double JournalMillisecondsPerTick = 1000d / Stopwatch.Frequency;
        private int JournalSnapshotHz => Mode == CombatTestMode.Endless ? 10 : 20;

        private JournalActorState SavedJournalOpponent(CombatActor actor)
        {
            foreach (JournalActorState saved in journalOpponents) if (saved.Actor == actor) return saved;
            return null;
        }

        private static void ResetJournalActorState(JournalActorState saved)
        {
            saved.Phase = saved.Actor.State.Phase; saved.Action = saved.Actor.State.AttackSequence;
            saved.Grip = saved.Actor.SupportArmState;
            saved.PhaseStarted = saved.GripStarted = 0;
            saved.Recovering = saved.Warned = false; saved.Decision = -1;
            saved.RequestedMove = saved.AchievedMove = Vector3.zero;
        }

        private void JournalOpponentMovement(CombatActor actor, Vector3 requested, Vector3 achieved)
        {
            JournalActorState saved = SavedJournalOpponent(actor);
            if (saved != null) { saved.RequestedMove = requested; saved.AchievedMove = achieved; }
        }

        private long SumCombatCounter(Func<CombatActor, long> counter)
        {
            long sum = 0;
            foreach (CombatActor actor in preparedParticipants) sum += counter(actor);
            return sum;
        }

        private struct JournalStageCounters
        {
            internal long Movement, Actors, Presentation, Sync, Contact;
            internal long Capture, Flight, Effects, FreeAim, BodyProxy, RecoveryPreparation;
            internal int FinishedRoundSubsteps;
            internal long BloodImpact, BodyImpact, ImpactPresentation;
            internal long BodySynchronization, HeadSynchronization, SurfaceRefresh, SurfaceVisibility, PhysicsSynchronization, ContactCapture;
            internal int BodySynchronizationCount;
            internal long WoundProjection, BurstEmission, WoundPose, WoundSkin, WoundTriangle, WoundClassification, WoundCommit, WoundVisibility;
            internal long HeadActivation, HeadRelease, HeadActivationVisibility, HeadActivationCollision;
            internal long ProjectileDefeat, ProjectileDefeatPreparation, ProjectileDefeatRagdoll, ProjectileDefeatDrop;
            internal long Sling, Jacket, Hair, Scarf, SlingCalls, JacketCalls, JacketSteps, HairSteps;
            internal long SlingSteps;
            internal long SlingBaked, JacketBaked, HairBaked;
            internal double JacketDiscarded, HairDiscarded;
        }

        private sealed class JournalActorState
        {
            internal CombatActor Actor;
            internal Transform[] Bones;
            internal MeleePhase Phase;
            internal CombatArmSupportState Grip;
            internal bool Recovering, Warned;
            internal double PhaseStarted, RecoveryStarted, GripStarted;
            internal double RecoveryProgressAt;
            internal MeleePhase RecoveryPhase;
            internal float RiseProgress;
            internal int Action;
            internal int Decision = -1;
            internal CombatOpponentIntent Intent;
            internal Vector3 RequestedMove, AchievedMove;
            internal static readonly string[] Names = { "pelvis", "chest", "hand.L", "hand.R", "foot.L", "foot.R" };

            internal JournalActorState(CombatActor actor)
            {
                Actor = actor; Bones = new Transform[Names.Length];
                foreach (Transform bone in actor.DamageRigRoot.GetComponentsInChildren<Transform>(true))
                    for (int i = 0; i < Names.Length; i++) if (bone.name == Names[i]) Bones[i] = bone;
                Phase = actor.State.Phase; Grip = actor.SupportArmState; Action = actor.State.AttackSequence;
            }
        }

        private void InitializeDuelJournal()
        {
            bool enabled = !Application.isBatchMode;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-bp-duel-log" && i + 1 < args.Length) enabled = args[++i] == "on";
                else if (args[i].StartsWith("-bp-duel-log=", StringComparison.Ordinal)) enabled = args[i].EndsWith("=on", StringComparison.Ordinal);
            }
            if (enabled) SetDuelLogging(true);
        }

        internal void SetDuelLogging(bool enabled, string outputDirectory = null)
        {
            CloseDuelJournal("logging_changed");
            if (!enabled) return;
            JournalDirectory = outputDirectory ?? Path.Combine(Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "..")) : Application.persistentDataPath, "CombatLogs");
            journalIdentity = CaptureJournalIdentity();
            duelJournal = new DuelJournal(JournalDirectory);
            journalFailureReported = false;
            JournalRoot = this;
            journalHero = new JournalActorState(Hero);
            journalOpponents.Clear();
            foreach (CombatActor actor in preparedOpponents) journalOpponents.Add(new JournalActorState(actor));
            Player3DAssetRegistry rig = (Player.Visual as Player3DCharacterPresentation)?.Registry;
            journalJacket = rig != null ? rig.GetComponent<PlayerJacketCloth>() : null;
            journalHair = rig != null ? rig.GetComponent<PlayerHair>() : null;
            journalScarf = rig != null ? rig.GetComponent<PlayerScarfPresentation>() : null;
            GameObject shotgun = Hero.CarriedWeapon(CombatWeaponId.Shotgun);
            journalSling = shotgun != null ? shotgun.GetComponent<CombatShotgunSling>() : null;
            if (journalObserver == null) journalObserver = gameObject.AddComponent<CombatJournalFrameObserver>();
            journalObserver.Root = this;
            journalMain = StartJournalRecorder(ProfilerCategory.Internal, "Main Thread");
            journalRender = StartJournalRecorder(ProfilerCategory.Internal, "Render Thread");
            journalGc = StartJournalRecorder(ProfilerCategory.Memory, "GC Allocated In Frame");
            journalTargetWait = StartJournalRecorder(ProfilerCategory.Internal, "WaitForTargetFPS");
            RenderPipelineManager.beginContextRendering += JournalRenderBegin;
            RenderPipelineManager.endContextRendering += JournalRenderEnd;
            journalGpuEnabled = FrameTimingManager.IsFeatureEnabled();
            if (journalGpuEnabled) FrameTimingManager.CaptureFrameTimings();
            // Initial Awake starts the round after placement; explicit runtime/test
            // enable captures the current state without resetting or moving anyone.
            if (OpponentRound >= 0 && roundsPlaced > 0) BeginJournalRound();
        }

        private void BeginJournalRound()
        {
            if (duelJournal == null || journalRoundOpen) return;
            journalRoundOpen = true; journalResultWritten = false;
            journalTick = 0; journalSeconds = 0d; journalLastSnapshot = -1d; journalFrameStart = 0;
            journalLatePoseFrame = -1; journalTimingStamp = 0; journalTimingRepeats = -1;
            journalLateFrameCaptured = false;
            journalRenderBegin = journalRenderEnd = 0; journalRenderContexts = 0;
            journalStagesAtFrameStart = CaptureJournalStageCounters();
            foreach (CombatActor actor in preparedParticipants) actor.BeginJournalWorkFrame();
            journalAttackHeld = journalFrozen = false;
            journalInputAllowed = GameInput.CanRead(GameInputContext.Gameplay);
            journalFoundScreen = WorldItemFoundScreen.For(Player.Interactor);
            journalInteraction = Player.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            journalInputOwner = null;
            journalBakeDiagnostics = default;
            journalMovementCaptured = false;
            ResetJournalActorState(journalHero);
            foreach (JournalActorState saved in journalOpponents) ResetJournalActorState(saved);
            duelJournal.SetClock(Time.frameCount, 0, 0);
            duelJournal.BeginRound(++journalRound,
                GameLog.Field("scene", SceneIds.CombatTest), GameLog.Field("unity", Application.unityVersion),
                GameLog.Field("version", Application.version), GameLog.Field("build_guid", Application.buildGUID),
                GameLog.Field("editor", Application.isEditor), GameLog.Field("seed", GameSessionState.CitySeed),
                GameLog.Field("ai_seed", (long)decisionSeed), GameLog.Field("opponent_round", OpponentRound),
                GameLog.Field("sparring", Sparring), GameLog.Field("source", AutomaticSimulation ? "manual" : "test"),
                GameLog.Field("width", Screen.width), GameLog.Field("height", Screen.height),
                GameLog.Field("render_scale", GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset p ? p.renderScale : 1f),
                GameLog.Field("quality", QualitySettings.GetQualityLevel()), GameLog.Field("vsync", QualitySettings.vSyncCount),
                GameLog.Field("target_fps", Application.targetFrameRate), GameLog.Field("cpu", SystemInfo.processorType),
                GameLog.Field("gpu", SystemInfo.graphicsDeviceName), GameLog.Field("simulation_step", SimulationStep),
                GameLog.Field("max_substeps", MaximumFrameSubsteps), GameLog.Field("snapshot_hz", JournalSnapshotHz),
                GameLog.Field("gpu_timing_available", journalGpuEnabled),
                GameLog.Field("render_interval", OnDemandRendering.renderFrameInterval),
                GameLog.Field("capture_delta_time", Time.captureDeltaTime),
                GameLog.Field("target_wait_marker_available", journalTargetWait.Valid),
                GameLog.Field("code_revision", journalIdentity.Code),
                GameLog.Field("opponent_style", Opponent != null && Opponent.IsZombie ? "Zombie" : JournalOpponentStyles[(int)OpponentStyle]));
            duelJournal.Record("revision_identity",
                f0: GameLog.Field("code_identity_source", journalIdentity.CodeSource),
                f1: GameLog.Field("workspace_commit", journalIdentity.WorkspaceCommit),
                f2: GameLog.Field("workspace_state", journalIdentity.WorkspaceState),
                f3: GameLog.Field("animation_identity_source", Application.isEditor ? "editor_asset_dependency_hash" : "packaged_build_guid"),
                f4: GameLog.Field("hero_animation_revision", journalIdentity.HeroAnimation),
                f5: GameLog.Field("npc_animation_revision", journalIdentity.NpcAnimation),
                f6: GameLog.Field("timing_scopes", "actor_present/weapon_constraint/support_grip"));
            Hero.JournalActorId = 1;
            foreach (CombatActor actor in preparedParticipants)
            {
                actor.Journal = duelJournal;
                actor.ImpactReceived += RequestJournalSnapshot;
                WriteJournalActorConfiguration(actor);
            }
            duelJournal.Record("combat_mode", f0: GameLog.Field("mode", Mode.ToString()),
                f1: GameLog.Field("kills", EndlessKills));
            duelJournal.Record("population_settings", f0: GameLog.Field("maximum_live", EncounterSettings.MaximumLiveOpponents),
                f1: GameLog.Field("first_min", EncounterSettings.FirstSpawnMinSeconds),
                f2: GameLog.Field("first_max", EncounterSettings.FirstSpawnMaxSeconds),
                f3: GameLog.Field("interval_min", EncounterSettings.SpawnIntervalMinSeconds),
                f4: GameLog.Field("interval_max", EncounterSettings.SpawnIntervalMaxSeconds),
                f5: GameLog.Field("run", encounterRun),
                f6: GameLog.Field("actor_work_samples", "active_or_called"));
            duelJournal.Record("corpse_settings", f0: GameLog.Field("maximum_corpses", EncounterSettings.MaximumCorpses),
                f1: GameLog.Field("total_pool", preparedOpponents.Count),
                f2: GameLog.Field("retirement_order", "oldest_defeat_first"));
            if (WarehousePlan != null)
                duelJournal.Record("warehouse_layout", f0: GameLog.Field("seed", WarehousePlan.Seed),
                    f1: GameLog.Field("generator_version", WarehouseArenaPlan.GeneratorVersion),
                    f2: GameLog.Field("template", WarehousePlan.Template.ToString()));
            ForceJournalSnapshot("round_started");
            GameLog.Info("combat", "duel_journal_started", GameLog.Field("duel_session", duelJournal.SessionId),
                GameLog.Field("round", journalRound));
        }

        private void WriteJournalActorConfiguration(CombatActor actor)
        {
            var settings = actor.State.Settings;
            // Settings are immutable; reflect once at the boundary, never in combat.
            foreach (var property in typeof(MeleeCombatSettings).GetProperties())
                if (property.PropertyType == typeof(float) && property.GetIndexParameters().Length == 0)
                    duelJournal.Record("setting", actor: actor.JournalActorId,
                        f0: GameLog.Field("name", property.Name), f1: GameLog.Field("value", (float)property.GetValue(settings)));
            duelJournal.Record("actor_configuration", actor: actor.JournalActorId,
                f0: GameLog.Field("model", actor.DamageRigRoot.name), f1: GameLog.Field("weapon", actor.Weapon != null ? actor.Weapon.name : "Unarmed"),
                f2: GameLog.Field("experimental_recovery", actor.ImpactMotion.ExperimentalRecovery),
                f3: GameLog.Field("max_recovery_steps", actor.ImpactMotion.MaximumRecoverySteps),
                f4: GameLog.Field("shove_range", CombatActor.ShoveRange), f5: GameLog.Field("shove_impulse", CombatActor.ShoveImpulse),
                f6: GameLog.Field("animation_asset_revision", actor.IsHero ? journalIdentity.HeroAnimation : journalIdentity.NpcAnimation),
                f7: GameLog.Field("intoxication", actor.IsHero ? GameSessionState.IntoxicationLevel : 0));
            duelJournal.Record("character", actor: actor.JournalActorId,
                f0: GameLog.Field("id", actor.IsHero ? "hero" : actor.IsCrane ? DefaultNpcPopulation.CombatTestCraneEnemy :
                    actor.IsAuthoredEnemy ? actor.GetComponentInChildren<DefaultNpcAppearance>(true).AppearanceKey :
                    DefaultNpcPopulation.CombatTestOpponentId(actor.IsDocker && UsesFinalRoomMimic ? 1 :
                        IsLaboratory ? (actor.IsDocker ? 1 : 0) : combatOpponents.IndexOf(actor))));
        }

        private void EndJournalRound(string reason)
        {
            if (duelJournal == null || !journalRoundOpen) return;
            using (duelJournal.ForceSnapshot("round_ended"))
            {
                WriteJournalSnapshot(journalHero);
                foreach (JournalActorState saved in journalOpponents)
                    if (saved.Actor.gameObject.activeInHierarchy) WriteJournalSnapshot(saved);
            }
            duelJournal.Record("round_status", f0: GameLog.Field("finished", RoundFinished),
                f1: GameLog.Field("hero_health", Hero.State.Health), f2: GameLog.Field("opponent_health", Opponent.State.Health));
            WriteJournalOpenIntervals(journalHero);
            foreach (JournalActorState saved in journalOpponents) WriteJournalOpenIntervals(saved);
            foreach (CombatActor actor in preparedParticipants)
            {
                actor.ImpactReceived -= RequestJournalSnapshot;
                actor.Journal = null;
            }
            duelJournal.EndRound(reason); journalRoundOpen = false;
            GameLog.Info("combat", "duel_journal_ended", GameLog.Field("duel_session", duelJournal.SessionId),
                GameLog.Field("round", journalRound), GameLog.Field("reason", reason));
        }

        private void CloseDuelJournal(string reason)
        {
            if (duelJournal == null) return;
            EndJournalRound(reason);
            duelJournal.Dispose(); duelJournal = null;
            journalMain.Dispose();
            journalRender.Dispose();
            journalGc.Dispose();
            journalTargetWait.Dispose();
            RenderPipelineManager.beginContextRendering -= JournalRenderBegin;
            RenderPipelineManager.endContextRendering -= JournalRenderEnd;
            if (JournalRoot == this) JournalRoot = null;
        }

        private void WriteJournalOpenIntervals(JournalActorState saved)
        {
            duelJournal.Record("open_phase_interval", actor: saved.Actor.JournalActorId,
                f0: GameLog.Field("label", JournalPhases[(int)saved.Phase]),
                f1: GameLog.Field("duration_seconds", journalSeconds - saved.PhaseStarted));
            if (saved.Actor.SupportGrip != null) duelJournal.Record("open_grip_interval", actor: saved.Actor.JournalActorId,
                f0: GameLog.Field("label", JournalGrips[(int)saved.Grip]),
                f1: GameLog.Field("duration_seconds", journalSeconds - saved.GripStarted));
        }

        internal bool MarkDuelProblem(string reason)
        {
            if (duelJournal == null || !journalRoundOpen) return false;
            duelJournal.Mark(reason); ForceJournalSnapshot("marked");
            return true;
        }

        private void ForceJournalSnapshot(string reason)
        { journalForceSnapshot = true; journalForcedSnapshotReason = reason; }
        private void RequestJournalSnapshot(CombatImpact _) => ForceJournalSnapshot("impact");
        private long JournalStamp() => duelJournal != null ? Stopwatch.GetTimestamp() : 0;
        private static void JournalElapsed(long start, ref long accumulator)
        { if (start != 0) accumulator += Stopwatch.GetTimestamp() - start; }

        internal static JournalLatePoseScope MeasureJournalLatePose(Player3DCharacterPresentation presentation) =>
            new JournalLatePoseScope(JournalRoot, presentation);

        internal readonly struct JournalLatePoseScope : IDisposable
        {
            private readonly CombatTestRoot owner;
            private readonly long started;
            internal JournalLatePoseScope(CombatTestRoot candidate, Player3DCharacterPresentation presentation)
            {
                owner = candidate != null && candidate.duelJournal != null && candidate.duelJournal.Enabled &&
                    candidate.journalRoundOpen && ReferenceEquals(candidate.Player.Visual, presentation) ? candidate : null;
                started = owner != null ? Stopwatch.GetTimestamp() : 0;
            }
            public void Dispose()
            {
                if (owner == null) return;
                long elapsed = Stopwatch.GetTimestamp() - started;
                owner.journalLatePoseTicks += elapsed;
                owner.TotalLatePoseTicks += elapsed;
                owner.journalLatePoseFrame = Time.frameCount;
            }
        }

        private void BeginJournalFrame()
        {
            if (duelJournal == null || !journalRoundOpen) return;
            if (!duelJournal.Enabled)
            {
                if (!journalFailureReported)
                {
                    journalFailureReported = true;
                    GameLog.Warning("combat", "duel_journal_failed", GameLog.Field("reason", duelJournal.LastError));
                }
                return;
            }
            long now = Stopwatch.GetTimestamp();
            journalFrameMilliseconds = journalFrameStart == 0 ? 0 : (now - journalFrameStart) * JournalMillisecondsPerTick;
            if (journalFrameStart != 0)
            {
                // The interval ending now belongs to the PREVIOUS frame's work.
                // Never attribute its hitch to the actions about to run this frame.
                duelJournal.SetClock(journalMeasuredFrame, journalTick, journalSeconds);
                double gpu = double.NaN;
                bool timingAvailable = journalGpuEnabled && FrameTimingManager.GetLatestTimings(1, journalGpu) > 0 &&
                    journalGpu[0].cpuFrameTime > 0;
                if (timingAvailable)
                {
                    if (journalGpu[0].gpuFrameTime > 0) gpu = journalGpu[0].gpuFrameTime;
                    journalTimingRepeats = journalGpu[0].frameStartTimestamp == journalTimingStamp ? journalTimingRepeats + 1 : 0;
                    journalTimingStamp = journalGpu[0].frameStartTimestamp;
                }
                duelJournal.Record("frame", f0: GameLog.Field("frame_ms", journalFrameMilliseconds),
                    f1: GameLog.Field("simulation_ms", journalSimulationTicks * JournalMillisecondsPerTick),
                    f2: GameLog.Field("pose_ms", journalPoseTicks * JournalMillisecondsPerTick),
                    f3: GameLog.Field("contact_ms", journalContactTicks * JournalMillisecondsPerTick),
                    f4: GameLog.Field("main_thread_ms", JournalRecorderValue(journalMain, .000001d)),
                    f5: GameLog.Field("render_thread_ms", JournalRecorderValue(journalRender, .000001d)),
                    f6: GameLog.Field("gc_bytes", JournalRecorderValue(journalGc, 1d)), f7: GameLog.Field("latest_gpu_ms", gpu));
                // Latest Unity timings can refer to older frames. These fields
                // overlap; they are evidence of waiting, not additive CPU costs.
                duelJournal.Record("frame_detail",
                    f0: GameLog.Field("late_pose_ms", journalLatePoseFrame == journalMeasuredFrame ? journalLatePoseTicks * JournalMillisecondsPerTick : double.NaN),
                    f1: GameLog.Field("impact_apply_ms", journalImpactApplyTicks * JournalMillisecondsPerTick),
                    f2: GameLog.Field("update_to_late_ms", journalUpdateToLateMilliseconds),
                    f3: GameLog.Field("latest_target_wait_ms", JournalRecorderValue(journalTargetWait, .000001d)),
                    f4: GameLog.Field("latest_present_wait_ms", timingAvailable ? journalGpu[0].cpuMainThreadPresentWaitTime : double.NaN),
                    f5: GameLog.Field("latest_cpu_main_ms", timingAvailable ? journalGpu[0].cpuMainThreadFrameTime : double.NaN),
                    f6: GameLog.Field("latest_cpu_render_ms", timingAvailable ? journalGpu[0].cpuRenderThreadFrameTime : double.NaN),
                    f7: GameLog.Field("latest_timing_repeat_frames", timingAvailable ? journalTimingRepeats : -1));
                // The unscoped remainder includes render/editor/scheduling work and
                // waits; this interval alone cannot identify its cause as CPU or GPU.
                duelJournal.Record("frame_delivery",
                    f0: GameLog.Field("late_to_next_update_ms", journalLateFrameCaptured
                        ? Math.Max(0d, journalFrameMilliseconds - journalUpdateToLateMilliseconds) : double.NaN),
                    f1: GameLog.Field("late_observer_captured", journalLateFrameCaptured),
                    f2: GameLog.Field("render_context_captured", journalRenderContexts > 0),
                    f3: GameLog.Field("late_to_render_begin_ms", journalRenderContexts > 0
                        ? (journalRenderBegin - journalFrameStart) * JournalMillisecondsPerTick - journalUpdateToLateMilliseconds : double.NaN),
                    f4: GameLog.Field("render_context_span_ms", journalRenderContexts > 0
                        ? (journalRenderEnd - journalRenderBegin) * JournalMillisecondsPerTick : double.NaN),
                    f5: GameLog.Field("render_end_to_next_update_ms", journalRenderContexts > 0
                        ? (now - journalRenderEnd) * JournalMillisecondsPerTick : double.NaN),
                    f6: GameLog.Field("render_contexts", journalRenderContexts));
                WriteJournalFrameStages();
                foreach (CombatActor actor in preparedParticipants)
                    if (actor.gameObject.activeInHierarchy || actor.HasJournalWork) actor.WriteJournalWorkFrame();
            }
            if (journalGpuEnabled) FrameTimingManager.CaptureFrameTimings();
            journalFrameStart = now;
            journalMeasuredFrame = Time.frameCount;
            journalSimulationTicks = journalPoseTicks = journalContactTicks = journalSnapshotTicks = 0;
            journalLatePoseTicks = journalImpactApplyTicks = 0;
            journalLatePoseFrame = -1; journalUpdateToLateMilliseconds = 0;
            journalLateFrameCaptured = false;
            journalRenderBegin = journalRenderEnd = 0; journalRenderContexts = 0;
            foreach (CombatActor actor in preparedParticipants) actor.BeginJournalWorkFrame();
            journalFrameSubsteps = journalFrozenSteps = journalPoseSamples = 0;
            foreach (JournalActorState saved in journalOpponents) saved.RequestedMove = saved.AchievedMove = Vector3.zero;
            journalQueriesAtFrameStart = SumCombatCounter(actor => actor.JournalPhysicsQueries);
            journalSaturationsAtFrameStart = SumCombatCounter(actor => actor.JournalPhysicsBufferSaturations);
            journalStagesAtFrameStart = CaptureJournalStageCounters();
            duelJournal.SetClock(Time.frameCount, journalTick, journalSeconds);
            bool allowed = GameInput.CanRead(GameInputContext.Gameplay);
            string owner = !pistolApplicationFocused && (Hero.IsFirearm || Hero.IsSwitchingWeapon) ? "application_focus" :
                SceneTransitionService.IsTransitioning ? "scene_transition" :
                PauseMenuController.IsAnyPaused ? "pause_menu" : GameTimeScaleRuntime.IsPaused ? "time_pause" :
                journalFoundScreen != null && journalFoundScreen.IsPresenting ? "found_item" :
                Taunt != null && Taunt.IsActive ? "taunt" : journalInteraction != null && journalInteraction.IsActive ? "contextual_animation" :
                BarMinigameModalLock.IsAnyLocked ? "modal_lock" : "gameplay";
            if (allowed != journalInputAllowed || owner != journalInputOwner)
            {
                journalInputAllowed = allowed; journalInputOwner = owner; ForceJournalSnapshot("input_gate");
                duelJournal.Record("input_gate", f0: GameLog.Field("allowed", allowed),
                    f1: GameLog.Field("paused", PauseMenuController.IsAnyPaused), f2: GameLog.Field("transitioning", SceneTransitionService.IsTransitioning),
                    f3: GameLog.Field("owner", owner), f4: GameLog.Field("application_focused", pistolApplicationFocused),
                    f5: GameLog.Field("motor_input_enabled", Player.Motor.InputEnabled),
                    f6: GameLog.Field("interactor_input_enabled", Player.Interactor.InputEnabled));
            }
        }

        private JournalStageCounters CaptureJournalStageCounters() => new JournalStageCounters
        {
            Movement = SimulationMovementTicks, Actors = SimulationActorTicks, Presentation = SimulationPresentationTicks,
            Sync = SimulationPhysicsSyncTicks, Contact = SimulationContactTicks,
            Capture = SimulationCaptureTicks, Flight = SimulationFlightTicks, Effects = SimulationEffectsTicks,
            FreeAim = FreeAimQueryTicks, BodyProxy = BodyEffects?.ProxyGeometryTicks ?? 0,
            RecoveryPreparation = SumCombatCounter(actor => actor.RecoveryPreparationTicks),
            FinishedRoundSubsteps = FinishedRoundSubsteps,
            BloodImpact = BloodImpactTicks, BodyImpact = BodyImpactTicks, ImpactPresentation = ImpactPresentationTicks,
            BodySynchronization = BodyEffects?.ActorSynchronizationTicks ?? 0,
            BodySynchronizationCount = BodyEffects?.ActorSynchronizationCount ?? 0,
            HeadSynchronization = BodyEffects?.HeadSynchronizationTicks ?? 0,
            SurfaceRefresh = BodyEffects?.SurfaceRefreshTicks ?? 0,
            SurfaceVisibility = BodyEffects?.SurfaceVisibilityTicks ?? 0,
            PhysicsSynchronization = BodyEffects?.PhysicsSynchronizationTicks ?? 0,
            ContactCapture = BodyEffects?.ContactCaptureTicks ?? 0,
            WoundProjection = BloodEffects?.WoundProjectionTicks ?? 0,
            BurstEmission = BloodEffects?.BurstEmissionTicks ?? 0,
            WoundPose = BloodEffects?.WoundPoseTicks ?? 0,
            WoundSkin = BloodEffects?.WoundSkinTicks ?? 0,
            WoundTriangle = BloodEffects?.WoundTriangleTicks ?? 0,
            WoundClassification = BloodEffects?.WoundClassificationTicks ?? 0,
            WoundCommit = BloodEffects?.WoundCommitTicks ?? 0,
            WoundVisibility = BloodEffects?.WoundVisibilityTicks ?? 0,
            HeadActivation = HeadEffects?.FragmentActivationTicks ?? 0,
            HeadRelease = HeadEffects?.FragmentReleaseTicks ?? 0,
            HeadActivationVisibility = HeadEffects?.ActivationVisibilityTicks ?? 0,
            HeadActivationCollision = HeadEffects?.ActivationCollisionTicks ?? 0,
            ProjectileDefeat = SumCombatCounter(actor => actor.ProjectileDefeatTicks),
            ProjectileDefeatPreparation = SumCombatCounter(actor => actor.ProjectileDefeatPreparationTicks),
            ProjectileDefeatRagdoll = SumCombatCounter(actor => actor.ProjectileDefeatRagdollTicks),
            ProjectileDefeatDrop = SumCombatCounter(actor => actor.ProjectileDefeatDropTicks),
            Sling = journalSling != null ? journalSling.TotalPresentTicks : 0,
            Jacket = journalJacket != null ? journalJacket.TotalApplyTicks : 0,
            Hair = journalHair != null ? journalHair.TotalApplyTicks : 0,
            Scarf = journalScarf != null ? journalScarf.TotalGeometryTicks : 0,
            SlingCalls = journalSling != null ? journalSling.TotalPresentCalls : 0,
            JacketCalls = journalJacket != null ? journalJacket.TotalApplyCalls : 0,
            JacketSteps = journalJacket != null ? journalJacket.TotalSimulationSteps : 0,
            HairSteps = journalHair != null ? journalHair.TotalSimulationSteps : 0,
            SlingSteps = journalSling != null ? journalSling.TotalSimulationSteps : 0,
            SlingBaked = journalSling != null ? journalSling.BakedPlaybackFrames : 0,
            JacketBaked = journalJacket != null ? journalJacket.TotalBakedPoseCalls : 0,
            HairBaked = journalHair != null ? journalHair.TotalBakedPoseCalls : 0,
            JacketDiscarded = journalJacket != null ? journalJacket.TotalDiscardedSeconds : 0d,
            HairDiscarded = journalHair != null ? journalHair.TotalDiscardedSeconds : 0d
        };

        private static double JournalStageMilliseconds(long current, long previous) =>
            Math.Max(0L, current - previous) * JournalMillisecondsPerTick;

        private void WriteJournalFrameStages()
        {
            JournalStageCounters current = CaptureJournalStageCounters();
            JournalStageCounters previous = journalStagesAtFrameStart;
            // Cumulative counters include calls outside Tick and finished-round work.
            // These are the previous measured frame's deltas; nested stages overlap.
            // The _sample suffix preserves the journal's existing telemetry policy.
            duelJournal.Record("cloth_stage_sample",
                f0: GameLog.Field("sling_ms", JournalStageMilliseconds(current.Sling, previous.Sling)),
                f1: GameLog.Field("jacket_ms", JournalStageMilliseconds(current.Jacket, previous.Jacket)),
                f2: GameLog.Field("hair_ms", JournalStageMilliseconds(current.Hair, previous.Hair)),
                f3: GameLog.Field("scarf_ms", JournalStageMilliseconds(current.Scarf, previous.Scarf)),
                f4: GameLog.Field("sling_calls", Math.Max(0L, current.SlingCalls - previous.SlingCalls)),
                f5: GameLog.Field("jacket_calls", Math.Max(0L, current.JacketCalls - previous.JacketCalls)),
                f6: GameLog.Field("jacket_steps", Math.Max(0L, current.JacketSteps - previous.JacketSteps)),
                f7: GameLog.Field("hair_steps", Math.Max(0L, current.HairSteps - previous.HairSteps)));
            duelJournal.Record("cloth_budget_sample",
                f0: GameLog.Field("sling_steps", Math.Max(0L, current.SlingSteps - previous.SlingSteps)),
                f1: GameLog.Field("sling_contact_iterations", journalSling != null ? journalSling.SteadyProjectionIterations : 0),
                f2: GameLog.Field("sling_length_iterations", journalSling != null ? journalSling.SteadyLengthRepairIterations : 0),
                f3: GameLog.Field("jacket_discarded_ms", Math.Max(0d, current.JacketDiscarded - previous.JacketDiscarded) * 1000d),
                f4: GameLog.Field("hair_discarded_ms", Math.Max(0d, current.HairDiscarded - previous.HairDiscarded) * 1000d),
                f5: GameLog.Field("sling_baked_calls", Math.Max(0L, current.SlingBaked - previous.SlingBaked)),
                f6: GameLog.Field("jacket_baked_calls", Math.Max(0L, current.JacketBaked - previous.JacketBaked)),
                f7: GameLog.Field("hair_baked_calls", Math.Max(0L, current.HairBaked - previous.HairBaked)));
            duelJournal.Record("simulation_stage_sample",
                f0: GameLog.Field("movement_ms", JournalStageMilliseconds(current.Movement, previous.Movement)),
                f1: GameLog.Field("actors_ms", JournalStageMilliseconds(current.Actors, previous.Actors)),
                f2: GameLog.Field("sync_ms", JournalStageMilliseconds(current.Sync, previous.Sync)),
                f3: GameLog.Field("contacts_ms", JournalStageMilliseconds(current.Contact, previous.Contact)),
                f4: GameLog.Field("present_effects_ms", JournalStageMilliseconds(current.Presentation, previous.Presentation)));
            duelJournal.Record("frame_stage_sample",
                f0: GameLog.Field("capture_ms", JournalStageMilliseconds(current.Capture, previous.Capture)),
                f1: GameLog.Field("flight_ms", JournalStageMilliseconds(current.Flight, previous.Flight)),
                f2: GameLog.Field("effects_ms", JournalStageMilliseconds(current.Effects, previous.Effects)),
                f3: GameLog.Field("free_aim_ms", JournalStageMilliseconds(current.FreeAim, previous.FreeAim)),
                f4: GameLog.Field("body_proxy_ms", JournalStageMilliseconds(current.BodyProxy, previous.BodyProxy)),
                f5: GameLog.Field("recovery_prepare_ms", JournalStageMilliseconds(current.RecoveryPreparation, previous.RecoveryPreparation)),
                f6: GameLog.Field("post_round_steps", Math.Max(0, current.FinishedRoundSubsteps - previous.FinishedRoundSubsteps)),
                f7: GameLog.Field("round_finished", journalResultWritten));
            duelJournal.Record("damage_stage_sample",
                f0: GameLog.Field("blood_impact_ms", JournalStageMilliseconds(current.BloodImpact, previous.BloodImpact)),
                f1: GameLog.Field("body_impact_ms", JournalStageMilliseconds(current.BodyImpact, previous.BodyImpact)),
                f2: GameLog.Field("impact_present_ms", JournalStageMilliseconds(current.ImpactPresentation, previous.ImpactPresentation)),
                f3: GameLog.Field("body_sync_ms", JournalStageMilliseconds(current.BodySynchronization, previous.BodySynchronization)));
            duelJournal.Record("body_sync_sample",
                f0: GameLog.Field("head_ms", JournalStageMilliseconds(current.HeadSynchronization, previous.HeadSynchronization)),
                f1: GameLog.Field("surface_refresh_ms", JournalStageMilliseconds(current.SurfaceRefresh, previous.SurfaceRefresh)),
                f2: GameLog.Field("surface_visibility_ms", JournalStageMilliseconds(current.SurfaceVisibility, previous.SurfaceVisibility)),
                f3: GameLog.Field("physics_ms", JournalStageMilliseconds(current.PhysicsSynchronization, previous.PhysicsSynchronization)),
                f4: GameLog.Field("contact_capture_ms", JournalStageMilliseconds(current.ContactCapture, previous.ContactCapture)),
                f5: GameLog.Field("calls", Math.Max(0, current.BodySynchronizationCount - previous.BodySynchronizationCount)));
            duelJournal.Record("blood_stage_sample",
                f0: GameLog.Field("projection_ms", JournalStageMilliseconds(current.WoundProjection, previous.WoundProjection)),
                f1: GameLog.Field("burst_ms", JournalStageMilliseconds(current.BurstEmission, previous.BurstEmission)),
                f2: GameLog.Field("pose_ms", JournalStageMilliseconds(current.WoundPose, previous.WoundPose)),
                f3: GameLog.Field("skin_ms", JournalStageMilliseconds(current.WoundSkin, previous.WoundSkin)),
                f4: GameLog.Field("triangles_ms", JournalStageMilliseconds(current.WoundTriangle, previous.WoundTriangle)),
                f5: GameLog.Field("classification_ms", JournalStageMilliseconds(current.WoundClassification, previous.WoundClassification)),
                f6: GameLog.Field("commit_ms", JournalStageMilliseconds(current.WoundCommit, previous.WoundCommit)),
                f7: GameLog.Field("visibility_ms", JournalStageMilliseconds(current.WoundVisibility, previous.WoundVisibility)));
            duelJournal.Record("head_stage_sample",
                f0: GameLog.Field("activation_ms", JournalStageMilliseconds(current.HeadActivation, previous.HeadActivation)),
                f1: GameLog.Field("release_ms", JournalStageMilliseconds(current.HeadRelease, previous.HeadRelease)),
                f2: GameLog.Field("activation_visibility_ms", JournalStageMilliseconds(current.HeadActivationVisibility, previous.HeadActivationVisibility)),
                f3: GameLog.Field("activation_collision_ms", JournalStageMilliseconds(current.HeadActivationCollision, previous.HeadActivationCollision)));
            duelJournal.Record("projectile_defeat_stage_sample",
                f0: GameLog.Field("total_ms", JournalStageMilliseconds(current.ProjectileDefeat, previous.ProjectileDefeat)),
                f1: GameLog.Field("preparation_ms", JournalStageMilliseconds(current.ProjectileDefeatPreparation, previous.ProjectileDefeatPreparation)),
                f2: GameLog.Field("ragdoll_ms", JournalStageMilliseconds(current.ProjectileDefeatRagdoll, previous.ProjectileDefeatRagdoll)),
                f3: GameLog.Field("drop_ms", JournalStageMilliseconds(current.ProjectileDefeatDrop, previous.ProjectileDefeatDrop)));
        }

        private bool IsJournalRenderContext(List<Camera> cameras)
        {
            if (duelJournal == null || !journalRoundOpen || !journalLateFrameCaptured ||
                journalMeasuredFrame != Time.frameCount || CameraFollow == null) return false;
            Camera camera = CameraFollow.Camera;
            if (camera == null) return false;
            for (int i = 0; i < cameras.Count; i++) if (cameras[i] == camera) return true;
            return false;
        }

        private void JournalRenderBegin(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (IsJournalRenderContext(cameras) && journalRenderBegin == 0)
                journalRenderBegin = Stopwatch.GetTimestamp();
        }

        private void JournalRenderEnd(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!IsJournalRenderContext(cameras) || journalRenderBegin == 0) return;
            // These callbacks delimit CPU submission, not GPU completion or
            // presentation. Scene-view contexts never stand in for the game camera.
            journalRenderEnd = Stopwatch.GetTimestamp(); journalRenderContexts++;
        }

        private void AdvanceJournalClock(bool frozen)
        {
            if (duelJournal == null) return;
            journalTick++; journalFrameSubsteps++;
            if (frozen) journalFrozenSteps++; else journalSeconds += SimulationStep;
            duelJournal.SetClock(Time.frameCount, journalTick, journalSeconds);
            if (journalFrozen != frozen)
            {
                journalFrozen = frozen;
                duelJournal.Record("hit_stop", f0: GameLog.Field("active", frozen), f1: GameLog.Field("remaining_steps", hitStopSubsteps));
            }
        }

        private void JournalAttackInput(bool held)
        {
            if (duelJournal == null || held == journalAttackHeld) return;
            journalAttackHeld = held;
            duelJournal.Record("input", actor: 1, f0: GameLog.Field("command", "attack"), f1: GameLog.Field("held", held),
                f2: GameLog.Field("owned", false), f3: GameLog.Field("require_release", requireAttackRelease));
        }

        private void JournalMovementInput()
        {
            Keyboard keyboard = Keyboard.current;
            int keys = keyboard == null ? 0 :
                (keyboard.wKey.isPressed ? 1 : 0) | (keyboard.sKey.isPressed ? 2 : 0) |
                (keyboard.aKey.isPressed ? 4 : 0) | (keyboard.dKey.isPressed ? 8 : 0);
            Vector2 stick = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;
            Vector2 input = GameInput.ReadMovement();
            bool focused = GameInput.MovementFocused, awaitingNeutral = GameInput.MovementAwaitingNeutral;
            bool targetFocused = Hero.CombatFocused;
            if (journalMovementCaptured && keys == journalMovementKeys && stick == journalMovementStick &&
                input == journalMovementInput && focused == journalMovementFocused &&
                awaitingNeutral == journalMovementAwaitingNeutral && targetFocused == journalTargetFocused) return;
            journalMovementCaptured = true;
            journalMovementKeys = keys; journalMovementStick = stick; journalMovementInput = input;
            journalMovementFocused = focused; journalMovementAwaitingNeutral = awaitingNeutral;
            journalTargetFocused = targetFocused;
            duelJournal.Record("movement_input", actor: 1,
                f0: GameLog.Field("keys", keys), f1: GameLog.Field("stick_x", stick.x), f2: GameLog.Field("stick_y", stick.y),
                f3: GameLog.Field("x", input.x), f4: GameLog.Field("y", input.y),
                f5: GameLog.Field("focused", focused), f6: GameLog.Field("awaiting_neutral", awaitingNeutral),
                f7: GameLog.Field("target_focused", targetFocused));
        }

        private void JournalOpponentDecision()
        {
            if (duelJournal == null) return;
            JournalActorState saved = SavedJournalOpponent(AiOpponent);
            if (saved == null || saved.Decision == OpponentDecisionSequence && saved.Intent == OpponentIntent) return;
            saved.Decision = OpponentDecisionSequence; saved.Intent = OpponentIntent;
            duelJournal.Record("ai_decision", actor: AiOpponent.JournalActorId, target: 1,
                f0: GameLog.Field("decision", saved.Decision), f1: GameLog.Field("intent", JournalIntents[(int)OpponentIntent]),
                f2: GameLog.Field("distance", Vector3.Distance(Hero.transform.position, AiOpponent.transform.position)),
                f3: GameLog.Field("observed_phase", JournalPhases[(int)Hero.State.Phase]), f4: GameLog.Field("reaction_seconds", observationSeconds),
                f5: GameLog.Field("making_space", opponentMakingSpace), f6: GameLog.Field("delay", opponentDelay),
                f7: GameLog.Field("draw_count", draws));
        }

        private void JournalTransitions(string stage)
        {
            if (duelJournal == null) return;
            JournalTransition(journalHero, stage);
            foreach (JournalActorState saved in journalOpponents)
                if (saved.Actor.gameObject.activeInHierarchy) JournalTransition(saved, stage);
        }

        private void JournalTransition(JournalActorState saved, string stage)
        {
            CombatActor actor = saved.Actor;
            if (actor.State.Phase != saved.Phase || actor.State.AttackSequence != saved.Action)
            {
                duelJournal.Record("phase", actor: actor.JournalActorId, action: actor.State.AttackSequence,
                    f0: GameLog.Field("from", JournalPhases[(int)saved.Phase]), f1: GameLog.Field("to", JournalPhases[(int)actor.State.Phase]),
                    f2: GameLog.Field("duration_seconds", journalSeconds - saved.PhaseStarted), f3: GameLog.Field("stage", stage),
                    f4: GameLog.Field("outcome", (int)(saved.Phase == MeleePhase.Kicking || actor.State.IsKicking
                        ? actor.State.KickOutcome : actor.State.AttackOutcome)),
                    f5: GameLog.Field("action_kind", saved.Phase == MeleePhase.Kicking || actor.State.IsKicking ? "kick" : "weapon"),
                    f6: GameLog.Field("from_action", saved.Action));
                saved.Phase = actor.State.Phase; saved.Action = actor.State.AttackSequence; saved.PhaseStarted = journalSeconds;
            }
            if (actor.SupportGrip != null && actor.SupportArmState != saved.Grip)
            {
                duelJournal.Record("grip", actor: actor.JournalActorId, action: actor.State.AttackSequence,
                    f0: GameLog.Field("from", JournalGrips[(int)saved.Grip]), f1: GameLog.Field("to", JournalGrips[(int)actor.SupportArmState]),
                    f2: GameLog.Field("stage", stage), f3: GameLog.Field("support_weight", actor.SupportGripWeight),
                    f4: GameLog.Field("duration_seconds", journalSeconds - saved.GripStarted));
                saved.Grip = actor.SupportArmState; saved.GripStarted = journalSeconds;
            }
            bool recovery = actor.ImpactMotion.RecoveryInProgress || (actor.Footwork?.RecoveryEpisodeActive ?? false);
            if (recovery != saved.Recovering)
            {
                duelJournal.Record("recovery", actor: actor.JournalActorId, f0: GameLog.Field("active", recovery),
                    f1: GameLog.Field("duration_seconds", recovery ? 0 : journalSeconds - saved.RecoveryStarted),
                    f2: GameLog.Field("impact_event", actor.LastJournalImpactSequence));
                saved.Recovering = recovery; saved.RecoveryStarted = saved.RecoveryProgressAt = journalSeconds; saved.Warned = false;
                saved.RecoveryPhase = actor.State.Phase; saved.RiseProgress = actor.JournalRiseProgress;
            }
            if (saved.RecoveryPhase != actor.State.Phase || actor.JournalRiseProgress > saved.RiseProgress + .001f)
            {
                saved.RecoveryPhase = actor.State.Phase; saved.RiseProgress = actor.JournalRiseProgress;
                saved.RecoveryProgressAt = journalSeconds; saved.Warned = false;
            }
            if (recovery && !actor.State.IsDefeated && !saved.Warned && journalSeconds - saved.RecoveryProgressAt > 2d)
            {
                saved.Warned = true;
                duelJournal.Record("suspected_stall", actor: actor.JournalActorId,
                    f0: GameLog.Field("reason", "RecoveryWithoutProgress"), f1: GameLog.Field("duration_seconds", journalSeconds - saved.RecoveryProgressAt),
                    f2: GameLog.Field("phase", JournalPhases[(int)actor.State.Phase]), f3: GameLog.Field("stage", actor.JournalRiseStage),
                    f4: GameLog.Field("rise_progress", actor.JournalRiseProgress));
                duelJournal.Mark("RecoveryWithoutProgress");
                ForceJournalSnapshot("recovery_stall");
            }
        }

        private void JournalRoundResult()
        {
            if (duelJournal == null || journalResultWritten || !RoundFinished) return;
            journalResultWritten = true; ForceJournalSnapshot("round_result");
            duelJournal.Record("round_result", f0: GameLog.Field("hero_defeated", Hero.State.IsDefeated),
                f1: GameLog.Field("opponent_defeated", Opponent.State.IsDefeated));
        }

        internal void CaptureJournalFrame()
        {
            if (duelJournal == null || !duelJournal.Enabled || !journalRoundOpen || !IsInitialized) return;
            duelJournal.SetClock(Time.frameCount, journalTick, journalSeconds);
            long start = Stopwatch.GetTimestamp(), collector = duelJournal.CollectorTicks;
            journalUpdateToLateMilliseconds = journalFrameStart == 0 ? 0 : (start - journalFrameStart) * JournalMillisecondsPerTick;
            journalLateFrameCaptured = journalFrameStart != 0;
            JournalMovementInput();
            JournalTransitions("final_presentation");
            // Finished-round ragdolls still move while the combat clock is stopped.
            double snapshotSeconds = journalSeconds + roundEndElapsed;
            if (journalForceSnapshot || snapshotSeconds - journalLastSnapshot >= 1d / JournalSnapshotHz)
            {
                using (journalForceSnapshot ? duelJournal.ForceSnapshot(journalForcedSnapshotReason) : default)
                {
                    journalForceSnapshot = false; journalForcedSnapshotReason = null; journalLastSnapshot = snapshotSeconds;
                    WriteJournalSnapshot(journalHero);
                    foreach (JournalActorState saved in journalOpponents)
                        if (saved.Actor.gameObject.activeInHierarchy) WriteJournalSnapshot(saved);
                }
            }
            journalSnapshotTicks += Stopwatch.GetTimestamp() - start - (duelJournal.CollectorTicks - collector);
            long collected = duelJournal.CollectorTicks;
            JournalCollectorMilliseconds = (Math.Max(0, collected - journalLastCollector) + journalSnapshotTicks) * JournalMillisecondsPerTick;
            duelJournal.Record("frame_work", f0: GameLog.Field("substeps", journalFrameSubsteps),
                f1: GameLog.Field("frozen_substeps", journalFrozenSteps), f2: GameLog.Field("extra_pose_samples", journalPoseSamples),
                f3: GameLog.Field("collector_ms", JournalCollectorMilliseconds),
                f4: GameLog.Field("dropped_records", duelJournal.DroppedRecords), f5: GameLog.Field("maximum_queued", duelJournal.MaximumQueued),
                f6: GameLog.Field("physics_queries", Math.Max(0L, SumCombatCounter(actor => actor.JournalPhysicsQueries) - journalQueriesAtFrameStart)),
                f7: GameLog.Field("query_buffer_saturations", Math.Max(0L, SumCombatCounter(actor => actor.JournalPhysicsBufferSaturations) - journalSaturationsAtFrameStart)));
            journalLastCollector = collected;
        }

        private void WriteJournalSnapshot(JournalActorState saved)
        {
            CombatActor actor = saved.Actor;
            var grip = actor.SupportGrip;
            int id = actor.JournalActorId;
            if (actor.IsHero)
            {
                WriteJournalAmmunition(actor, CombatWeaponId.Pistol);
                WriteJournalAmmunition(actor, CombatWeaponId.Shotgun);
                WriteJournalSecondaryMotionDiagnostics();
                var registry = (Player.Visual as Player3DCharacterPresentation)?.Registry;
                duelJournal.Record("secondary_motion_snapshot", actor: id,
                    f0: GameLog.Field("hair", JournalBakeResults[(int)SecondaryMotionBakeRuntime.LastResult(registry, SecondaryMotionBakePart.Hair)]),
                    f1: GameLog.Field("jacket", JournalBakeResults[(int)SecondaryMotionBakeRuntime.LastResult(registry, SecondaryMotionBakePart.Jacket)]),
                    f2: GameLog.Field("sling", JournalBakeResults[(int)SecondaryMotionBakeRuntime.LastResult(registry, SecondaryMotionBakePart.Sling)]));
            }
            var state = actor.State;
            duelJournal.Record("state", actor: id, action: state.AttackSequence, request: actor.JournalRequestId,
                f0: GameLog.Field("phase", JournalPhases[(int)state.Phase]), f1: GameLog.Field("health", state.Health),
                f2: GameLog.Field("stamina", state.Stamina), f3: GameLog.Field("charge", state.Charge01),
                f4: GameLog.Field("action_remaining", state.ActionRemaining), f5: GameLog.Field("buffered_action", (int)state.BufferedAction),
                f6: GameLog.Field("two_hand_support", grip != null && actor.HasTwoHandSupport), f7: GameLog.Field("movement_scale", actor.MovementScale));
            duelJournal.Record("presentation", actor: id, action: state.AttackSequence,
                f0: GameLog.Field("clip", actor.JournalClip), f1: GameLog.Field("pose_clock", actor.JournalPoseClock),
                f2: GameLog.Field("attack_progress", state.AttackProgress), f3: GameLog.Field("grip", grip != null ? JournalGrips[(int)actor.SupportArmState] : "None"),
                f4: GameLog.Field("weapon_blocked", actor.WeaponClearanceBlocked), f5: GameLog.Field("blocking_shape", actor.WeaponBlockingShape),
                f6: GameLog.Field("penetration", actor.WeaponPenetrationDepth), f7: GameLog.Field("ragdoll", actor.IsRagdollActive));
            if (actor.Firearm != null)
            {
                var pistol = actor.Firearm;
                duelJournal.Record(actor.IsShotgun ? "shotgun_state" : "pistol_state", actor: id, action: pistol.ShotSequence,
                    f0: GameLog.Field("rounds", pistol.Rounds), f1: GameLog.Field("aim_requested", pistol.AimRequested),
                    f2: GameLog.Field("aim_progress", pistol.AimProgress), f3: GameLog.Field("reloading", pistol.IsReloading),
                    f4: GameLog.Field("reload_progress", pistol.ReloadProgress), f5: GameLog.Field("cooldown_seconds", pistol.CooldownRemaining),
                    f6: GameLog.Field("aim_error_degrees", actor.PistolAimErrorDegrees), f7: GameLog.Field("body_available", actor.PistolBodyAvailable));
                WriteJournalVectors(id, "pistol_muzzle_and_target", actor.PistolMuzzle.position, actor.PistolAimPoint);
                WriteJournalVectors(id, "pistol_forward_and_support_error", actor.PistolMuzzle.forward,
                    new Vector3(actor.PistolSupportError, 0f, 0f));
            }
            var impact = actor.ImpactMotion;
            duelJournal.Record("balance", actor: id,
                f0: GameLog.Field("load", impact.BalanceLoad), f1: GameLog.Field("speed", impact.Velocity.magnitude),
                f2: GameLog.Field("angular_speed", impact.AngularVelocity.magnitude), f3: GameLog.Field("catch_active", actor.Footwork.CatchStepActive),
                f4: GameLog.Field("catch_progress", actor.Footwork.CatchStepProgress), f5: GameLog.Field("landed", impact.LandedRecoverySteps),
                f6: GameLog.Field("knockdown_requested", impact.WantsKnockdown), f7: GameLog.Field("impact_event", actor.LastJournalImpactSequence));
            // The crowbar support solver is absent for a pistol. Its measurements
            // are unavailable, rather than zero-valued or a successful grip.
            if (grip != null)
            {
                Vector3 armAngles = grip.LiveArmAngles;
                duelJournal.Record("arm_snapshot", actor: id,
                    f0: GameLog.Field("wrist_deviation", armAngles.x), f1: GameLog.Field("wrist_flexion", armAngles.y),
                    f2: GameLog.Field("elbow_bend", armAngles.z), f3: GameLog.Field("contact_metrics_current", grip.JournalContactCurrent),
                    f4: GameLog.Field("shoulder_roll", grip.LiveShoulderRoll), f5: GameLog.Field("elbow_signed", grip.LiveSignedElbow));
                duelJournal.Record("grip_snapshot", actor: id,
                    f0: GameLog.Field("contact_error", grip.JournalContactError), f1: GameLog.Field("contact_angle", grip.JournalContactAngle),
                    f2: GameLog.Field("wrist_safe", grip.JournalWristSafe), f3: GameLog.Field("regrip_allowed", grip.JournalRegripAllowed),
                    f4: GameLog.Field("release_hold", grip.JournalReleaseHold), f5: GameLog.Field("shoving", grip.IsShoving),
                    f6: GameLog.Field("balance_reaching", grip.IsBalanceReaching), f7: GameLog.Field("catch_step", actor.Footwork.CatchStepActive));
            }
            duelJournal.Record("support_snapshot", actor: id,
                f0: GameLog.Field("left_confirmed", actor.Footwork.JournalLeftSupport),
                f1: GameLog.Field("right_confirmed", actor.Footwork.JournalRightSupport),
                f2: GameLog.Field("catch_side", actor.Footwork.LastCatchSide),
                f3: GameLog.Field("hand_supported", impact.HasHandSupport), f4: GameLog.Field("skill", impact.RecoverySkill),
                f5: GameLog.Field("recovery_sequence", impact.RecoverySequence));
            if (actor.IsKnockedDown && actor.Ragdoll != null)
            {
                var ragdoll = actor.Ragdoll;
                duelJournal.Record("ragdoll_snapshot", actor: id,
                    f0: GameLog.Field("pelvis_speed", ragdoll.PelvisLinearSpeed), f1: GameLog.Field("pelvis_angular_speed", ragdoll.PelvisAngularSpeed),
                    f2: GameLog.Field("torso_speed", ragdoll.TorsoLinearSpeed), f3: GameLog.Field("torso_angular_speed", ragdoll.TorsoAngularSpeed),
                    f4: GameLog.Field("ground_contact", ragdoll.HasGroundContact), f5: GameLog.Field("support_contact", ragdoll.HasSupportContact),
                    f6: GameLog.Field("quiet_seconds", ragdoll.QuietSeconds), f7: GameLog.Field("simulation_seconds", ragdoll.SimulationSeconds));
            }
            WriteJournalPose(id, "root", actor.transform);
            for (int i = 0; i < saved.Bones.Length; i++) WriteJournalPose(id, JournalActorState.Names[i], saved.Bones[i]);
            WriteJournalPose(id, "weapon", actor.Weapon != null ? actor.Weapon.transform : null);
            WriteJournalVectors(id, "mass_and_capture", impact.CentreOfMass, impact.CaptureOffset);
            WriteJournalVectors(id, "support_and_target", impact.SupportCentre, actor.Footwork.LastCatchTarget);
            if (grip != null) WriteJournalVectors(id, "hand_and_grip_target", actor.ShovePalmPosition, actor.SupportGripWorldPosition);
            if (!actor.IsHero) WriteJournalVectors(id, "requested_and_achieved_move", saved.RequestedMove, saved.AchievedMove);
            else
            {
                WriteJournalVectors(id, "movement", Player.Motor.PlanarVelocity, actor.Body != null ? actor.Body.velocity : Vector3.zero);
                WriteJournalVectors(id, "movement_drive", Player.Motor.RequestedPlanarVelocity, Player.Motor.BalanceDriftVelocity);
            }
        }

        private void WriteJournalAmmunition(CombatActor actor, CombatWeaponId weapon)
        {
            IFirearmState firearm = actor.CarriedFirearm(weapon);
            if (firearm == null) return;
            duelJournal.Record("ammunition_snapshot", actor: actor.JournalActorId,
                f0: GameLog.Field("weapon", weapon == CombatWeaponId.Pistol ? "Pistol" : "Shotgun"),
                f1: GameLog.Field("rounds", firearm.Rounds), f2: GameLog.Field("reserve", firearm.ReserveRounds),
                f3: GameLog.Field("capacity", firearm.ReserveCapacity), f4: GameLog.Field("location", (int)actor.CarriedWeaponLocation(weapon)),
                f5: GameLog.Field("reload_pending", firearm.ReloadPending), f6: GameLog.Field("reload_progress", firearm.ReloadProgress),
                f7: GameLog.Field("load_mask", (firearm as ShotgunState)?.ReloadLoadMask ?? 0));
        }

        private void WriteJournalSecondaryMotionDiagnostics()
        {
            var current = SecondaryMotionBakeRuntime.Diagnostics;
            if (current.CacheMisses == journalBakeDiagnostics.CacheMisses && current.Evictions == journalBakeDiagnostics.Evictions &&
                current.GuardBuildCount == journalBakeDiagnostics.GuardBuildCount) return;
            duelJournal.Record("secondary_motion_cache",
                f0: GameLog.Field("last_clip", current.LastDecodedKey), f1: GameLog.Field("decodes", current.DecodeCount),
                f2: GameLog.Field("load_ms", current.LoadTicks * JournalMillisecondsPerTick),
                f3: GameLog.Field("decode_ms", current.DecodeTicks * JournalMillisecondsPerTick),
                f4: GameLog.Field("largest_decode_ms", current.LargestDecodeTicks * JournalMillisecondsPerTick),
                f5: GameLog.Field("resident_floats", current.ResidentFloatValues), f6: GameLog.Field("resident_clips", current.ResidentClips),
                f7: GameLog.Field("evictions", current.Evictions));
            duelJournal.Record("secondary_motion_cache_sample",
                f0: GameLog.Field("hits", current.CacheHits), f1: GameLog.Field("misses", current.CacheMisses),
                f2: GameLog.Field("guard_builds", current.GuardBuildCount), f3: GameLog.Field("decoded_floats", current.DecodedValues));
            journalBakeDiagnostics = current;
        }

        private void WriteJournalPose(int actor, string bone, Transform value)
        {
            if (value == null) return;
            Vector3 p = value.position; Quaternion q = value.rotation;
            duelJournal.Record("pose", actor: actor, f0: GameLog.Field("bone", bone),
                f1: GameLog.Field("x", p.x), f2: GameLog.Field("y", p.y), f3: GameLog.Field("z", p.z),
                f4: GameLog.Field("qx", q.x), f5: GameLog.Field("qy", q.y), f6: GameLog.Field("qz", q.z), f7: GameLog.Field("qw", q.w));
        }

        private void WriteJournalVectors(int actor, string name, Vector3 a, Vector3 b) =>
            duelJournal.Record("vectors", actor: actor, f0: GameLog.Field("name", name),
                f1: GameLog.Field("ax", a.x), f2: GameLog.Field("ay", a.y), f3: GameLog.Field("az", a.z),
                f4: GameLog.Field("bx", b.x), f5: GameLog.Field("by", b.y), f6: GameLog.Field("bz", b.z));

        private static ProfilerRecorder StartJournalRecorder(ProfilerCategory category, string name)
        { try { return ProfilerRecorder.StartNew(category, name, 1); } catch { return default; } }
        private static double JournalRecorderValue(ProfilerRecorder recorder, double scale) =>
            recorder.Valid && recorder.Count > 0 ? recorder.LastValue * scale : double.NaN;

        private void JournalApplicationFocus(bool focus)
        {
            if (journalFocus == focus) return;
            journalFocus = focus;
            duelJournal?.Record("focus", f0: GameLog.Field("focused", focus));
        }

        private void OnApplicationPause(bool paused) => duelJournal?.Record("application_pause", f0: GameLog.Field("paused", paused));
    }
}
