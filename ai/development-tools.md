# Project tools

Use the matching tool during the task. FAST still selects the smallest proof.
Work from this checkout's root. An installation or a version check alone
does not verify gameplay. Name the actual check and any gap when reporting.

## Silent Unity automation

- Use the Unity Codex plugin (`using-unity`) for Editor tasks. Check
  `unity status --project-path "$PWD" --format json` before opening anything.
  Use the existing Editor through Unity MCP or the CLI over Unity Pipeline.
  Check `codex mcp get unity` against the checkout. For a different worktree
  or a session without MCP, use the CLI with the explicit project path.
  Never relax general network permissions to connect.
- Record open scenes, dirty state, play state and relevant console errors first.
  Inspect an existing user session passively. Never take over active manual
  play, change system volume, toggle Game view mute or play media aloud.
  If an Editor is needed, launch with `BP_SILENT_PLAY=1 unity open "$PWD"`.
  For an owned background Editor use `--batchmode --wait` in a separate
  command session. Wait for readiness before sending commands.
- Start automated Play through `editor.playmode start` with its default
  run-in-background option. Pipeline 1.0.1 marks this with
  `Unity.Pipeline.RunInBackground.ClientRequested` before entering Play.
  `ProjectSceneSetup` mutes batch, marked and `BP_SILENT_PLAY=1` sessions,
  preserves audio clocks and restores the listener on exit across reloads.
  Other launchers must inherit that environment variable or provide their
  own silent mode. Skip audible launches. Tests use `AutomaticTestAudioMute`.
- Check `AudioListener.volume` is zero before recording. When upgrading
  Pipeline, recheck the client flag and a non-default volume through entry,
  domain reload and stop. On every exit restore the setup and verify it.
  Only close an Editor you started, with `unity close --if-saved "$PWD"`.

```sh
unity command scene list_open --project-path "$PWD"
unity command console status --project-path "$PWD"
unity command script eval --code 'return UnityEngine.AudioListener.volume;' --project-path "$PWD"
```

## Code and generators

- For C# edits use ast-grep to check the affected call or structural pattern.
  Follow with the focused Unity check prescribed by AGENTS.
- Run Ruff without cache on touched Python tools. Keep the generator's own
  validation and the interpreter pins in `tools/toolchain.json`. Use uv for
  isolated Python environments. Avoid bulk fixes or formatting unrelated files.

```sh
ast-grep run -l csharp -p 'AudioListener.volume = $VALUE' Assets/Scripts/Editor
ruff check --no-cache tools/review-frames.py
```

## Motion, sound and performance

- For timing, contacts or camera motion, inspect key frames from the actual
  action. In silent automated Play with a rendered Game view, run
  `python3.12 tools/review-frames.py --frames 48 --fps 24` in a PTY.
  Recorder captures PNGs. FFmpeg creates a silent H.264 clip and ffprobe
  verifies frame count and rate. Inspect the reported files before sending
  Enter. Noninteractive runs remove them immediately. Keep one recording at
  a time. Headless sessions without rendering need the focused capture fixture
  or a graphical Editor. For stills use the relevant AreaCaptureFixture.
- For audio assets inspect streams and duration with `ffprobe`. Measure levels
  with FFmpeg's `astats` and a null output. Check game audio timing from source
  state or the Audio profiler. The silent clip cannot prove audible output.
- For CPU regressions use `unity command diagnostics profiler_record` with
  bounded `--frames` and an explicit `--output-path`, then poll
  `profiler_record_status`. Compare equivalent captures in Profile Analyzer.
  For retention use `diagnostics memory_snapshot` and `memory_snapshot_status`
  with Memory Profiler. Save snapshots to the task directory. Check the
  selected target first and keep Editor and Player results distinct.
- For macOS GPU issues use Xcode Instruments Metal System Trace
  (`xcrun xctrace list templates`). Use `xcrun --sdk macosx metal` and
  `metallib` for Metal sources. Keep Unity shader validation in Unity.
- Time `BuildMacOSPerformance` with `-bp-city-journey` and `street` (rainy
  bar, stop, zoom), `crowd` (evening pan), `ride` (Ridge, staged arrival,
  live line 03) or `survey` (city turns, rain, zoom). Compare cuts, first
  turns and repeats separately. Muted Player writes CSV to
  `Application.temporaryCachePath/CityJourney` and exits. Match seed, output,
  scene size and cache. Separate cap and pause. Keep spikes. Flags 1/2/4/8
  mark focus, lower ready, Ridge ready and bus on Ridge. Missing counters
  give -1. LOD saves vertices/bones. Window depth totals per cache.
- In `BuildMacOSProfiler`, `-bp-city-trace` records street passes, early
  crowd or ride boundary allocations. `-bp-city-boarding-trace` covers doors
  to seat. Use `-bp-city-pso-record` alone with each journey for PSOs.
  Group recordings by platform/API/quality in a clean folder. Call
  `BarPromenade.Editor.PlayerShaderRecordings.Audit(folder)` for new states
  or `Publish(folder)` to replace that profile. Time without tracing.

## Finish clean

Before writing, identify pre-existing outputs. Use a unique directory under
`Captures/Tooling/` or an OS temporary directory and a cleanup handler.
After review, including failure or interruption, stop owned writers and remove
all task-only images, audio, clips, profiler data, trace bundles, reports,
temporary logs, scripts, installers and staging. Check for side files including
`ProfileAnalyzer/tmp*.pdata`, `MemoryCaptures/` and `Recordings/`. Verify the
specific paths are gone and check git status including untracked files.
Keep requested deliverables, existing work, installed tools and managed caches.
Never sweep shared output directories indiscriminately. Record named checks
in the work log without links to temporary files.
