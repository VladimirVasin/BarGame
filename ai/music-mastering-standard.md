# Music mastering

User decision, 2027-01-01. Individually remaster each new, regenerated or
replacement piece **once**. Reuse an existing master unchanged. Include menu and scene loops, radio,
music in cinematics and music made in code, even when routed as a world effect.
Keep the best available original and its identity for rollback. Render generated
sources outside Assets first. Always start from the source, never stack masters.

## Check first

Run `python tools/check-music-masters.py <file>` before processing. Known master
or export → reuse the best existing master. Known original → reuse its master.
This includes renamed files and repeat renders. A different hash can be a tag
edit, transcode or alternate export. Check source history, supplied metadata
and previous decisions. Unknown status requires review, never automatic DSP.
If already mastered, verify and integrate as-is. Adjust playback gain or
derive required formats without a second mastering pass. Only an explicit
request for a new master overrides this rule.

Record SHA-256 of original, game file and available exports with game readings
in `tools/music-masters.json`. Verify all registered files with
`python tools/check-music-masters.py`. Do not bless an unexplained change.

## Listen and measure

- Review each full original and mark changes in instrumentation, dynamics and
  space. Distinguish defects from the intended room, tape, hiss and distortion.
- Inspect the spectrum and balance by passage, noise, DC, clicks, clipping,
  resonances, transients, stereo image, phase correlation and mono fold-down.
  Measure integrated LUFS, LRA and true peak on the entire decoded recording.
  FFmpeg's `ebur128=peak=true` provides these three readings.

## Master offline

- Decide per track and per passage. Use corrective EQ, repair, automation,
  dynamics, M/S or limiting only where justified. No batch preset. Preserve
  arrangement, tempo, tone, dynamics and space. Add no parts.
- Deliver a 24-bit PCM WAV at source rate, MP3 320 kbps for listening and
  gapless Vorbis where needed. Keep alternate exports outside Assets. Import
  one lossless source per slot where possible. Retain resource name and GUID.
- Preserve timecode, leading cues, sample counts for synced material and natural
  tails. Repair unintended padding and discontinuities on loops. Document edits.
  Keep device colour, spatial filters, VHS, speech ducking and fades in game.
- Recalculate source gains from the new measurements. Use the existing
  `MusicMix` target after bus gains for calibrated backgrounds. Preserve special
  cue levels and check local speakers after filtering and mono conversion.

## Accept

Listen through again. Compare with the original at matched perceived loudness
in stereo and mono. Repeat checks on decoded exports, including loop joins,
timing, dynamics, artifacts and headroom (target ≤ −1 dBTP). Rework failures.
Keep automation silent. Report limitations of any listening or measurement.
Verify streaming, channels and cue sync with the relevant focused Unity check.
Record decisions and before/after readings per track. Update calibration tests
and keep the original recoverable. No new per-frame mastering work.
