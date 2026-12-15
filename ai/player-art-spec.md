# Player art specification

## Current production lock

- Silhouette: a weary lean adult man, hollow cheeks under a firm brow,
  stubble, low shoulders and heavy boots. The short dark side part grows
  out through the seven forms. Hand reach, wrist joints and grip sockets
  retain their measured geometry.
- Clothing: faded olive M-65 with four bellows pockets and studded flaps,
  standing collar, shoulder and cuff tabs, open storm placket and a sewn right
  sleeve repair. Brown knit and peat trousers tuck into oxblood 1460-style
  boots. Raised eyestays, heel loops, yellow welt stitches and a recessed sole
  profile. Separate webbing belt with a dull buckle.
  Distinct skin, canvas, knit, leather and metal finishes. Left wrist: LCD watch.
- Accepted `2026-09-09`: optional separate yellow scarf:
  neck/nape wrap, lower face covered when raised, back knot and a hanging cloth
  tail. Decision `2026-09-19`: the shared left-hand pull lowers it outside Alpine
  Village and raises it there after five seconds of free third-person play,
  following completed disembark. Mouth actions retain priority.
  The folded pickup has no inscription or implied previous owner; it is
  ordinary clothing from the parents' bedroom, never the father's relic.
  `tools/build-player-scarf-3d-model.py` authors both forms against this rig;
  `PlayerScarfResources` shares the mother's-house `BookCloth` atlas tile.
  The pinned back tail is approximately `45 cm`, reaching mid-back. Its lightweight simulation and
  wrap/knot corrections use the hero's current body/clothing envelopes;
  external objects are ignored. Source mesh is immutable; drawn parts own deformation buffers.
  An authored `MouthLowered`
  shape and the original rig's left hand provide temporary mouth access;
  head/body hiding, bathing and the bathroom mirror include the accessory.
  Core counts exclude this pack.
- Asymmetry: muted **right** shoulder repair; sleeves match, no bandage.
  Accepted `2026-10-14`, CombatTest only: worn, unbranded flashlight clipped
  on left upper chest/below collar; Chest carries model/forward Spot.
  No decorative strap/insignia/biography; belt/core rig stay.
- Mood: restrained low-poly survival horror, with readable dark outlines
  and value separation against gray-green City fog and the warm Bar interior.
- Do not mirror the character. Blender anatomical left is `+X`, the character
  faces `-Y` in source space, and imported `.L/.R` names remain physical sides.

## Production Hero V2

All eleven gameplay roots, prefab-derived first-person subsets and inventory
portrait use the sole `Player3DV2` through `Player3DResources`/`PlayerFactory`.

- Accepted `2026-10-29`: seven irreversible drink-dose appearances on this rig.
  `HeroCorruption` narrows the head/neck/trunk and changes garment drape;
  source-derived face/skin/dialogue atlases retain expressions and soil.
  Clothing stains/abrasion/fraying/closed stitched tears differ per thigh/shin/
  boot; right patch/paired forearms/alpha/normal-response maps stay.
  Maximum is an emaciated human; work jacket/repair/boots remain recognizable.
  Contact-aware hunch/tremor yield to owned actions. Mirror/first-person copies
  share the applied state; inventory portrait follows the stage.
  Calendar/sobriety never drive it; technical sleep raises to7 (§6).
- Same lean `1.75 m` man/face/six sockets, shaped hands and work boots.
  `2026-10-10`: continuous broad shoulders;
  waist/ribcage widths `26.6/38 cm`. Matching tapered neck follows the jaw:
  base/top `14.8/10.8 cm`, `32 mm` visible above collar. Male hips/two modest
  rounded buttocks with a cleft join thighs. Independent trousers retain
  clearance, pinned waist and `TrouserKneeFold.*` through `135°`.
  The canvas jacket has a real front opening with lining and thickness.
  Pocket welts sit against the shell and the collar turns out below the neck.
  Shoulders, sleeves, cuffs and the rear drape share the posed skin fields.
  Forearm atlas cells are paired. Shirt, trousers and boots remain independent.
- `PlayerJacketCloth` uses rig springs on hem, collar and cuffs. Clear
  the seat on all fours. Keep folds, access and mirror arms.
  Editor authoring retains eight hem/four cuff nodes, pinned shoulders/chest,
  material strain/paired lining, body/gear contacts, recorded vertices/normals
  and bounded live fallback. Sources/materials remain immutable.
- Geometry: construction; the `256 x 256` Point clothing atlas retains
  seams, weave and wear. Accepted `2026-09-29`: UV0 normal/response companions
  add subtle cloth/leather, skin and directional hair relief/smoothness;
  M-65 back pleats, elbow and knee folds, leather welts. Up to 10,000 triangles
  dressed, 12,500 including hidden anatomy and accessories.
- `PlayerWardrobe`: `shirt/jacket/trousers/boots/belt` in `hero_field_workwear`;
  item renderers/body coverage, shared rig/materials, validated replacements.
  Belt covers no anatomy and lowers with the waistband. Appearance/body leases
  lock edits; restoration retains independent head/hand ownership. Catalogs
  admit alternatives; only the original outfit ships. New outfits/UI/acquisition/
  persistence are Deferred.
- The source Basis has a swept part and a tucked nape. Accepted `2026-10-29`:
  `HeroHairShort/Long` progress from cropped to long/unkempt, without a ponytail;
  link rest lengths share the authored `.55–1.8` scale and compensated shapes.
  Four ridges overlap 18 tapered locks on nine guides in three meshes.
  `PlayerHair` retargets recorded rotations to stage lengths and contacts.
  Wind, falls and pose/gear mismatches use live inertia and bends.
  Hair:≤`17` posed skin/clothing envelopes;scarf ellipsoids.
  Torso:jacket→shirt→skin;limbs:worn sleeves/trousers/boots. Camera hiding keeps
  worn envelopes;undressing uses bare anatomy;no body bake. Thin collar boxes
  prevent voids/trapped cuffs. Gear contacts:hair/scarf;0pistol-holster/world.
  Hair:scarf/tail/strand contacts;persistent Burst/fallback;managed bends;120Hz/≤2/0debt.
  Pause/transition freeze;discontinuity/teleport resets. Live hero only;mirror copies
  solved pose/first-person subsets passive.
- Expressive dialogue faces, accepted `2026-09-11`, use the same curved head
  and a separate `512 x 512` atlas under `Resources/Dialogue/Faces`.
  Six mouths (`Closed/Narrow/Open/Round/Wide/Teeth`) combine with five upper-face
  states (`Rest/HalfBlink/Blink/Emphasis/Skeptical`): thirty `64 px` cells and
  their thirty soiled twins at index `+32`. Broad opening, pursed rounding,
  visible teeth, asymmetric brows and squint must read through the native scene
  dialogue shot. The hero remains weary; expression conveys delivery, never
  guilt, revelation or a smile. Bubble reveal owns approximate articulation;
  punctuation/tail close the mouth, independent blink continues, pause freezes.
  UV/property-block switching preserves shared materials and existing expressions.
- Outside dialogue the curved head uses an `8 x 4` face atlas (`512 x 256`) with
  twenty-eight cells: fourteen expressions in columns `c0..c3` and their
  fourteen soiled twins at column `+4`. The five sober faces `Neutral`, `HalfBlink`,
  `ClosedBlink`, `Watchful` and `Tense`
  (Unity cells `c0r3`, `c1r3`, `c2r3`, `c0r2`, `c1r2`) remain readable without
  separate 3D features, and the drink's four sit beside them: `Drowsy` (`c2r2`,
  lids a pixel high, brows down, the mouth let go), `Glazed` (`c3r2`, one lid
  lower, the pupils drifted apart), `Slack` (`c0r1`, one brow up and one down,
  a dark slit of open mouth) and `Grimace` (`c1r1`, brows knitted, the corners
  of the mouth pulled down). Mirror brushing adds `TeethDisplay` (`c2r1`,
  slightly parted straight lips and visible muted teeth, without a smile)
  and `Spit` (`c3r1`, a small opening at the same mouth centre). The finishing
  inspection adds `TeethInspectHalf` (`c0r0`, opening lips) and `TeethInspect`
  (`c1r0`, an open dark mouth with distinct upper and lower muted cream
  `(210, 204, 181)` tooth rows and sparse tooth divisions). The brighter
  inspection colour leaves `TeethDisplay` unchanged.
  `Horror` (`c2r0`, twin `c6r0`) opens eyes/mouth only for technical sleep startle.
  Straight mouth corners and the weary eyes
  and brows keep their identity; the inspection is not a smile. Both new
  expressions use the existing curved face surface. Over `3 s`, the actual
  rig lowers the brush, leans closer, turns its head left and right, then
  returns to its standing pose before the short spine/chest/neck/head spit
  bend. Its feet and gameplay root remain at the dock; no replacement face or
  body is introduced. Python draws rows from the top, so a manifest
  row is `3 - r`. Each soiled twin (`c4..c7`, the same row, `soiled: true`
  in the manifest) repeats its clean face with vomit: a band of slurry
  under the lower lip running down the chin with
  two darker drips, smears out from both corners of the mouth and sparse
  dark and pale specks over the chin and cheeks; the lips, the Slack mouth
  slit and the eyes are left untouched. Existing cells paint the soil after
  the mouth; the inspection twins paint their larger mouth over the soil to
  protect both tooth rows and the dark gap. The soil reads at about `85`
  grey against skin at `150` in the monochrome print. The runtime asks for
  the twin by an `(expression, soiled)` pair and falls back to the clean
  cell when a twin is missing, so an atlas without them still draws every
  face. Four cells remain free. Neutral stays weary/depressive, never guilty/
  tearful/theatrical; smaller cranium retains nose/mouth/jaw/chin space.
  The authoring preview's `UVNeutral` selects exactly one neutral cell:
  width `1/8`, height `1/4`, top row. Preview and runtime must not combine
  two expressions into a duplicated face.
- `player_face_geometry.py` sculpts brow, eye sockets, cheeks, nose and
  lips inside the established face UV layout. Five exported shape channels
  move jaw, lids, brows and lips using the same expression/speech pose as
  the atlas. Mirrors copy the channels. The mouth socket stays fixed.

During mirror brushing only, the reflected head and neck use a scoped
base-colour multiplier up to `2.5`, following the eye-camera blend. The source
hero and shared materials retain their colours; alpha and ordinary shading
remain active. The inspection eases eye-camera FOV `48° → 34° → 48°` with
the lean. Completion, cancellation and disable restore the ordinary dark
reflection. This bounded readability refinement is accepted in
`architecture-notes.md` on `2026-09-08`.

Before each procedural brushing pose, the interaction explicitly samples
`Idle0` through `Player3DCharacterPresentation.SampleInteractionNeutralPose`:
the ordinary idle no longer shifts the pelvis and knees under the held feet.
This opt-in applies only during the interaction handoff without an active clip.

## Production model and prefab

- Editable source: `ArtSource/PlayerV2/Blender/PlayerCharacter3DV2.blend`.
- Deterministic generator: `tools/build-player-3d-model-v2.py`.
- Unity source data:
  `Assets/Player3D/V2/Models/PlayerCharacter3DV2.fbx`, its JSON manifest, the
  separate `Assets/Player3D/V2/Animations/PlayerCharacter3DV2Animations.fbx`
  and the face/clothing atlases under `Assets/Player3D/V2/Textures`.
- Runtime source of truth: one
  `Assets/Resources/Player/Player3DV2.prefab`, loaded through the default
  `Player3DResources`/`PlayerFactory` route in all eleven gameplay roots.
- Canonical height is `1.75 m`. The production bind pose is an A-pose; Unity
  imports a Generic rig, preserves the hierarchy, disables root motion and
  keeps the Animator free of gameplay-owned transitions and events.
- The generated asset keeps a 31-bone core, including six non-deforming sockets,
  and adds 36 hair bones (three links and a tip per guide). At minimum, these 16
  anatomical parts remain
  independently addressable through `Player3DAssetRegistry`:
  `Head`, `Neck`, `Torso`, `Pelvis`, left/right upper arm, forearm, hand,
  thigh, shin and foot.
- Geometry owns anatomy, hair, jacket construction, sleeve, trouser and boot
  silhouettes. Face states, patch, weave and small wear are atlas pixels.
  Unique mesh datablocks carry deterministic weights. `GEO_Torso`,
  `CLO_ShirtBody` and `CLO_JacketBody` span pelvis/spine/chest. Named limb
  parts share boundary rings/weights/normals and adjacent-bone fields;
  overlapping attachments/import support four normalized influences.
  `character_joint_surfaces_v1` declares surfaces/seams/correctives.
  Serialized `CharacterJointDeformation` bindings drive hip/elbow/knee/wrist
  volume from final rig swing through `135°`, ignoring axial twist. Registered
  bones remain gameplay anchors. Shirt follows body fields; trousers and loose
  sleeves own wider fields/folds; hair chains own long-lock weights.
  Hero and ordinary adults share a sculpted face finish. Hair highlights follow UV-V.
  `CharacterSurfaceMaterialSetup` binds linear mipmapped UV0 maps by manifest hash
  (cloth/skin/hair normals .65/.35/.5). MPBs own colour and expressions.
  Cloth, mirror and arm tangents follow deformation.
- The registry serializes mesh-to-bone bindings, the 16 anatomical bindings,
  animation bindings, source metrics and head/chest/pelvis/feet/grip/mouth
  anchors, including the explicit lower `Spine` anchor. Runtime code does not
  reconstruct the production hierarchy with
  name searches.

## Animation contract

- Accepted `2026-10-22`, bar repeat: left attention wave, then flat right palm/fist; only the straight
  index MCP taps. `hand_grip.gestures`:PointingFist/IndexTap05–60 on the same
  hand meshes/rig, fixed wrist and no counter penetration; manual look stays.
- Accepted `2026-10-14`, CombatTest: clean orbit/neutral14°/stable gun intent;
  Spine/Chest40/60/down35-up20/yaw20/roll6°/combined cap;orbit35→90 fade.
  Legs/root kept;owned actions/fall/rise win;Lchest lamp follows.
- Accepted `2026-09-21`, CombatTest action support:.42m wide/.28m stagger;
  soft knees/low pelvis/Windup plant;shoulders up/chin tucked/stiff grip/awkward;
  NPC calmer. Breath/tremor/flinch keep grips;face/blink/HP/input/costs stay;story0/§6.
- Accepted `2026-10-10`, CombatTest:pistol under left jacket/holster.
  Coat hides stored pistol/holster;0cloth;held/dropped visible,holster sans coat.
  Shotgun softsling/back,0hardmount.6bone-only in-place `Draw/Stow`:
  same rig/model/transfers;torso over gait/Lcoat-open;root-motion/events0.
- Accepted `2026-10-31`:crowbar inv draw/stow;hidden bar/holder.
  High-R/grip↑/L<R/fists;gait→fast arms R→L/braked return;elbows low/chest≤24°.
- Accepted `2026-10-11`: sling LEFT shoulder→whole front chest/abdomen→lower
  right side;hand/gun/cloth draw/stow.
- The accepted `2026-09-07` exterior-AlpineVillage exception, refined by the
  user's direct request on `2026-09-08`, adds `ColdHold`
  (`4 s`), `ColdShoulderRub` (`2.5 s`) and non-looping `ColdShiver`
  (`1 s`, `24` source frames at `24 fps`) on this same rig. The generator solves
  each palm onto the opposite upper sleeve; the held self-hug has a restrained
  hunch, raised shoulders and a breathing phrase. The separate shiver adds
  five–six quick shoulder/chest contractions with the neck drawn in, while
  palms keep their opposite-sleeve contacts; root, pelvis and legs stay neutral.
  Its endpoints match Hold-zero. The left forearm crosses above/ahead of the
  lower supporting right arm.
  Three `60 mm` sleeve passes return to the held contact; between series,
  two quiet passes per Hold loop move the left/right contacts `18/16 mm`.
  The left hand rubs down and the right hand up the opposite sleeve. The
  `player_cold_clearance.py` measures all opposing pairs of actual deformed
  arm, sleeve, cuff, palm, thumb and finger meshes every half source frame; no
  opposing palm/sleeve pair is exempt from the `2 mm` numerical tolerance.
  `Player3DCharacterPresentation.Cold` masks torso and arms separately above
  locomotion: legs/pelvis retain their gait; snow reduces cold torso to 25%,
  keeping arms/rub clock. Running retains cold; owned actions/falls override.
  Equipped scarf protection scales only the shiver blend to `0.5`; the authored
  hold, rub, breath and shared leg motion retain their ordinary weights and timing.
  Protective arm poses
  release conflicting cold weights before their IK in that same frame;
  returning to the cold pose retains its smooth blend. The shared pure cold
  clock starts its first `2.5 s` rub series at `1.8 s`, then cycles through
  start-to-start intervals `5.5/4.25/6/4.75/5/6.25/4.5 s`. The intervening
  `1.75–3.75 s` use the moving Hold; its `4 s` breath drives the mouth
  condensation too. Separate `1 s` shiver bouts occur roughly every `5–9 s`
  between rub series under the same masks and protective priorities, with
  `0.12 s` blends. The open station canopy stays cold; the enclosed cabin and
  mother's house do not use this
  body presentation. The separately approved screen frost and its quiet
  crackle/icy ring can linger and thaw there; their session clock never owns
  the hero, changes his gait or drives health. Canon boundaries live in the
  story-bible §6 registry and art-bible §10g; this is ordinary rig animation
  without an atlas replacement.
- All `55` actions carry the independent
  `pelvis -> spine -> chest` tracks on the preserved 31-bone core. Their
  timings, sockets, hand/foot contacts and contextual seams remain the same;
  the newly weighted shirt and jacket now visibly follow each spinal region.
  The ordinary additive torso bend is shared `40/60` between spine and chest
  and both local poses participate in the same capture/restore lifecycle.
- Pedestrians retain `37` actions, excluding hero Run/snow.
- `Relaxed`, `Idle` (4 s), `Walk` (1 s), `Run` (.75 s/18 frames at 24 fps):
  in-place, neutral-root closed loops. Idle returns to Relaxed; two asymmetric
  breath/weight phrases move pelvis/spine/chest/head/arms/soft knees. Walk and
  Run share heel phases. The boots roll over their measured soles and the
  arms swing along the jacket. Walk and Run rise over the support leg.
  WalkBack reverses Walk. Run extends through toe-off into a brief flight.
  `SnowWalk`/`SnowWalkBackward` (2 s/48 frames at 24 fps): high bent-knee boot
  extraction, long support/weight transfer, short steps, no flight; `1.10 m`
  cycle. Shared phase/ground support; slow movement keeps full pose. Post-IK
  contacts drive snow sound/kickup. Sprint excluded by actual deep snow.
  Walk, WalkBack and Run have cyclic Bezier tangents across the seam. Idle and
  three bed clips use auto-clamped Bezier. Other contextual/fall timing stays
  linear. Bed pelvis and legs lead the chest, head, arms and face by a few frames.
- `Face_Neutral`, `Face_HalfBlink`, `Face_ClosedBlink`, `Face_Watchful` and
  `Face_Tense` preserve deterministic facial timing. Hero V2 resolves authored
  clip keys through its atlas. The fall's clips (`Fall`, `Down`, `Rise`) no longer own
  the face at all: presentation derives the face from balance/floor/stir/crawl state and
  intoxication level, including during ragdoll.
- Rise, framewise: shin `armature_direction` KNEE→ANKLE/frontward knee
  (`cross(thigh, shin).x >= 0`); knee/elbow≤`8°` beyond straight/≤`130°` fold;
  lie/rise vertices≤`2 cm` below neutral floor; foot keys quarter-turn, never half.
- Left and right balance failures use `RiseLeft/Right`; `FallLeft/Right` and
  `DownLeft/Right` remain authored and registered but the 3D hero no longer
  plays them — the balance model's own topple (the lunge, the arms out for the
  ground, the pelvis on the pendulum's arc) is the lead-in, and the runtime
  ragdoll takes the bones from that pose with the topple's motion. The SIDE of
  the rise is chosen where he lies (the lower shoulder), not where he fell;
  negative selects Left, positive Right. Each physical side owns a distinct
  full-body, `50`-source-frame (`1.67 s`) `Rise` action: the hero braces and
  rolls prone, holds on both hands and knees, steps one lead foot under the
  body, passes through a low crouch and settles into the exact `Relaxed` seam.
  Every landmark authors the complete body pose, so no limb can fall back to a
  Generic bind/A/T-like pose between keys; neither side is produced by runtime
  mirroring. At runtime the clip is not played at its authored rate:
  `PlayerRiseModel` scrubs it stage by stage (`0 → 0.10` while he stirs,
  `0.10 → 0.38` pushing up, with slumps that run it back, `0.38 → 0.64`
  kneeling, `0.64 → 1` standing), and the late layer draws the hands on the
  probed floor, one hand on the knee, the lead boot on its step and the head's
  lift on top of it. The physical player root is brought under the lying body
  and turned to match it before he stirs, and stays upright.
- Bed uses a `5.0 s` `BedEnter` and a `6.0 s` `BedExit` around the persistent
  `BedSleepLoop`. The hero sits on the long edge nearest the apartment door,
  swings both legs onto the mattress and lowers through a supported side pose
  with his head toward the pillow. Wake curls onto elbows into a half-crouch,
  boots under him; door-side right leg lowers while the left stays on bedding
  until that boot lands, then left leg, then stand. Calm startup/technical sleep hold Exit.87:
  owned breath/head/shoulder idle, palms IK/feet/pelvis fixed; fresh E stands.
  Because runtime pins these clips by the pelvis bone and grounds
  nothing while they play, the generator measures how far his back, the back of
  his lifted head and his seated weight hang below that bone, and
  `PlayerCharacterDimensions` mirrors those three numbers. The mattress is the
  surface he rests on and the pillow's top is built at his head, rather than
  the clip being asked to dodge bedding placed independently of it. Both are
  deformable grids at runtime: they dent under his weight by each part's
  actual penetration, the sleeping hip target descends by
  `HomeInteriorWorldBuilder.BedSleeperSinkDepth` so he lies in that dent, and
  the dent slowly refills after he rises. The bedside seat takes no dent —
  it is pinned by both boots on the floor. Balcony smoking uses `SmokeEnter`, `SmokeLoop`, `SmokeExit`: the
  right hand draws the cigarette, holds its filter at the lips, lowers/exhales
  and discards before Relaxed. SmokingGrip uses the original right-hand meshes:
  index/middle pinch, thumb faceward; the canonical socket rest stays. Cat feeding uses `CatFeedEnter`, `CatFeedLoop`,
  `CatFeedExit`. Ordinary location doors use the planted
  `DoorUseEnter`, `DoorUseLoop`, `DoorUseExit` trio: the chest inclines toward
  the door while the physical right hand makes one short press, both feet stay
  fixed, and the exit returns to the exact `Relaxed` seam. After an exterior
  scene handoff, the destination door's same authored axis is reversed before
  camera initialization: the relaxed hero starts with his back to the leaf and
  the chase camera behind his shoulder.
- Every production action is bone-only and in-place. Gameplay owns normalized
  clip sampling, pelvis alignment and terminal holds; root motion and Animation
  Events remain disabled. The ragdoll is a procedural runtime phase rather than
  an Action; its ownership flag prevents the manual PlayableGraph and additive
  late pose from writing the same bones until the body stirs, when the frozen
  lying pose is blended into the clip while the late pass draws the rise's
  limbs. The ragdoll has `14` physical bodies: an `8 kg` lower-spine segment
  and `10 kg` chest replace the former single `18 kg` torso body. Separate
  bounded joints and fitted adjacent boxes keep the lower back articulated
  through the physics handoff and recovery.
- Intoxication sway and arm spread are additive bone presentation over ordinary
  locomotion, on the game clock, and reset to neutral through the shared
  lifecycle cleanup. The old symmetric knee bend is gone: heavy knees come from
  a lowered pelvis while both boots are held to the ground by the late leg
  layer, so they bend anatomically and asymmetrically on uneven ground. The
  balance model's lean, arm reaction, crouch, recovery steps and wall hand land
  on the same layer additively. The arms swing in the ACTOR's frame, never the
  bone's: abduction is a turn about the actor's planar forward through the
  shoulder, the raise to the front a turn about the actor's right, and the
  raise goes on FIRST so the hands keep their forward reach at any spread
  (raised after the abduction it degenerates into a roll of the upper arm
  once the arm is out wide). Measured on
  the V2 rig, no local axis of `upper_arm.L/R` is the abduction axis, and a
  turn about local forward sent both hands backward into the ribs — the drunk
  hugged himself instead of balancing. Blind drunk he now holds them out
  tightrope fashion (`40°` times the SQUARE of the status level, so a light
  buzz barely shows; up to `45°` more from the model's reaction; `0.3` of that
  as a forward raise; the arm away from the lean higher by `0.8°` per degree
  of roll; a `±6°` forward/back hunt from the ambient stagger; clamped to
  `0..85°` so no arm rises above the shoulder line); the arm reaching for a
  wall gives its spread back as the reach takes hold, both arms fade in with
  the layer's `0.2 s` blend after a clip, and every term is exactly zero
  sober. Every ordinary clip keeps its
  authored feet and the layer only corrects them to the probed surface (heel
  and toe rays under each boot, each surface smoothed relative to the actor
  root so the body's own descent is never rate-limited, the pelvis led by the
  walkable ground under the capsule — the hidden ramp on a flight of stairs,
  the lower boot only where no such ground is found — and dipped further for a
  boot left out of its leg's reach, the clip's own lift preserved relative to
  the other boot, run flight released with the Run weight).
- Mandatory for every hero action: review continuous movement at normal
  and half speed. Preserve inertia, bone velocity and credible weight transfer
  through interruptions. Static poses alone cannot pass.
  `StreetMotion` matches the actual stride and predicted path. Steady walk
  1.66 m/s and run 6.2 m/s. Ease angular velocity. Release downward correction
  in flight. Keep the loaded sole within 15 mm and penetration within 5 mm on
  flat ground. Preserve support through turns. Contacts cue steps.
  After 3 s of continuous forward walking, tuck hands in turn, lifting flaps.
  Rain deepens the hunch. Sprint, props and gestures free hands. Launch leans
  forward over one knee. Brake in two steps with a slight backward lean.
  Shoulders settle after feet stop. After 5 s of running,
  breathing deepens. Ribs, shoulders and jaw settle over 7 s after release.
  Idle hands follow the final head pose with forearm pronation and limited wrist bend.

- `player_motion_authoring.py` fits ordinary boot paths and phases the lower
  spine, ribs and head through locomotion. The
  runtime filters braking and turning into body tilt. During positioned
  actions, the torso follows the reach while the sampled head and wrists
  retain their targets. The adjustment yields at clip endpoints and when
  an arm cannot reach its authored target.

## Derived player representations

- Refrigerator opening has no camera-local hand (`2026-10-15`).
  `Player3DFirstPersonSubset` derives from the shared prefab and enables the registered
  side's upper-arm, forearm, hand, clothing/detail meshes and grip socket,
  copying the current outfit and hiding its covered anatomy. It
  disables unused renderers/colliders/lights and never creates a second hero
  design. Bar drinking keeps the seated world body and uses three nested
  full-body actions on that rig: `BarDrinkPickupEnter` (`2 s`),
  `BarDrinkSipLoop` (`3 s`) and `BarDrinkReturnExit` (`2 s`). The vessel follows
  the world hands, and completion returns control to the owning seated loop.
- `Player3DBathingAppearance` leases/hides the wardrobe and reveals the
  prefab's bare body without swaps or shoulder/nape overlays; authored toilet
  anatomy attaches to its measured pelvis. Restoration returns outfit/visibility.
  Seated fabric derives from trousers with their shared appearance; skin from
  bare anatomy. The hero's lowered trousers also reveal the shared toilet penis/
  two scrotum meshes following that pelvis bone with shared skin. Raised trousers
  and completion/cancel/disable hide them.
- The bare-skin atlas is the generator's second `256 x 256` point-filtered
  texture, `Assets/Resources/Player/PlayerBareSkinAtlas.png`
  (`build_bare_skin_atlas`, manifest section `bare_skin_atlas`). Its pelvis,
  thigh, shin and foot cells retain their established UV rectangles, while
  `GEO_Torso` uses the `128 x 128` torso cell. The generator records explicit
  `bp_bare_skin_atlas_region` bindings; `Player3DV2AssetSetup` validates them
  independently from clothing. `Player3DAssetRegistry` restores the skin texture
  through property blocks whenever the prefab is enabled. Painted from the shared skin tones with a hashed
  scatter: collarbones, sternum, nipples, sparse chest hair and a trail to
  the navel, a spine groove and shoulder blades, the pubic patch and the
  cleft, kneecaps, calves, shin and ankle bones, sparse leg hair, toes and
  a sole on the independent bare feet. Its texels are stored gamma-lifted
  (`lift_for_flat_palette`): the project is linear, the runtime feeds the
  flat materials their palette hex through `_BaseColor` unconverted, and an
  sRGB texel holding the raw hex would render darker than the hand beside
  it — the lift makes the decoded sample equal the flat number. A build
  without the file falls back to flat skin tones.
- Inventory shows the central square of `Player/Corruption/Portrait1`–`Portrait7`.
  The camera fits each stage's head and hair; only those meshes render.
- World meshes cast and receive ordinary URP lighting/shadows. The grounded
  analytic `PlayerContactShadow` remains as a stable foot-contact cue and
  remains expanded/offset during both authored and physics fall phases. No
  sprite shadow proxy is part of the active player runtime.

## Source and rebuild

- Rebuild in Blender: `tools/build-player-3d-model-v2.py` owns V2 silhouette,
  atlas, garment/compatibility validators; `tools/player_detailed_model.py`
  supplies anatomy, civilian workwear, hair geometry and manifest contracts.
  Shared rig/action/export/bed checks come from `tools/player_3d_model_common.py`.
  Checks cover exact height, outward winding, unique mesh data, weights,
  triangle budget, required parts/bones/sockets/actions, fixed root, asymmetry,
  and head-to-foot/face-up/closed-eye bed orientation. Posed meshes determine
  supine/head/seated offsets; all three bed clips reject eased-curve drift,
  mattress crossings during sleep/stretches, floating seated boots or loss of
  the head-side hand's bed contact while lowering. Fall checks cover full-body
  `Down`/`Rise` seams, two-key all-fours hold, grounded hands/knees/feet,
  exported Rise frames' floor boundary and final `Relaxed`. Door-use checks
  cover family seams, fixed root/feet, physical-right grip, bounded forward
  reach and subtle chest lean.
- Unity inputs: deterministic model FBX, animation FBX and JSON manifest;
  no direct `.blend`/GLB import. Transparent portrait is a separate Resources asset.
- The locked 2D design source remains
  `ArtSource/Player/PlayerDirectionalTurntable.png` for visual lineage and
  regression reference.

## Retired 2D player contract

Retired hero atlases: `PlayerDirectionalAtlas`, `PlayerDirectionalPartsAtlas`,
`PlayerDirectionalBodyExpressionsAtlas`, 16 falls and bed/smoking/cat-feeding.
Cell order, no-mirror rules, pivots and builders remain in history/source art.
Stairwell-cat sprites remain; bar-NPC/minigame sprites were removed with their systems.
