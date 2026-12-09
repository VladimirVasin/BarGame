# Project overview

## Baseline

- Windows x64/macOS Universal; runtime-composed city/road/village/interiors.
  [World](current-world.md).
- Unity `6000.7.0f1` LTS, URP `17.7.0`, Input System `6.7.0`, Navigation `2.0.17`:
  `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json`.
  Editor Play reloads domain+scene (`m_EnterPlayModeOptions=0`).
- 16:9/native/SMAA/GTAO/savedFX/no4:3;City/balcony Soft,bar/church Neutral.
  GPU Occlusion Culling on in URP.
  4096px local shadow atlas cap; City/Home/bar UV0+1;house air/bar WC mirror.
  City/Ridge soil grows trees. Home shares wind, shoes disturb leaves. RoadRGB/pistol/fountain pilots.
- Scenes in `ProjectSettings/EditorBuildSettings.asset`:

| Index | Scene | Role |
| --- | --- | --- |
| 0 | `MainMenu` | Animated title art / New Game / Debug / Quit |
| 1 | `City` | Gameplay |
| 2 | `DoorTransition` | Door presentation |
| 3 | `BarInterior` | Gameplay |
| 4 | `SupermarketInterior` | Gameplay |
| 5 | `StairwellInterior` | Gameplay |
| 6 | `HomeInterior` | Gameplay |
| 7 | `MountainRoad` | Gameplay |
| 8 | `AreaLoading` | Area-transfer presentation |
| 9 | `ChurchInterior` | Gameplay |
| 10 | `AlpineVillage` | Gameplay |
| 11 | `MothersHouseInterior` | Gameplay |
| 12 | `CombatTest` | Warehouse / weapon test |
| 13 | `PawnshopInterior` | Pawnshop prototype |
| 14 | `CityRidge` | Additive district |
| 15 | `CityHallInterior` | Vestibule |

12 gameplay roots use `PlayerFactory`/`Resources/Player/Player3DV2.prefab`:
one rig, sculpted face and civilian workwear; seven drink-dose appearances
share shape/hair/wear and mirror/FP/portrait state. Hair retained; jacket rig-only, CombatTest scarf/sling too.
Near-empty scenes compose validated plans. Blender/canon: [../AI.md](../AI.md).

## Technical ownership

| Owner | Responsibility |
| --- | --- |
| `BarPromenade.Rules` | Engine-independent calendar, fish supply, melee timing, vehicle ownership and input priorities |
| `BarPromenade.Runtime` | World composition, gameplay, rendering, audio and shared input bindings |
| `BarPromenade.Editor` | Authoring; ordered hero imports; scenes; read-only player-build asset gate; diagnostics |
| `BarPromenade.TestSupport` | Shared test lifecycle support, including listener muting |
| `BarPromenade.EditModeTests`, `BarPromenade.PlayModeTests` | Pure/asset contracts and focused runtime scenarios |
| `tools/` | Deterministic generators, pinned toolchain, staging/publishing and native-audio build |

`GameSessionState`: time/progress; `VehicleActivityState`: ride leases.
`SessionCheckpointService`: one RAM snapshot per scene entry; pause restores
progress/world/arrival. New Game/exit clears it; disk saves deferred.

`GameInput`/`GameInputPolicy`: bindings; pause/transition/modal priority.
Input System only; shared UI pointer/text.
Balance recovery live; unfocused movement=0; return:neutral WASD/stick.
Mouse orbit: no button; RMB aims; Alt frees cursor/pauses mouse look/combat.
`GameCursor`: leases; UI frees cursor; focus return drops delta.
Impulses kept; local look/debug; no rebind UI.

Menu warms Home/City and interiors warm exits. Default City/Ridge stream baked
plans and terrain near approaches. Other layouts fit live. Travel stages yield
at 8 ms with time/input/audio held. Village shares heights by plan/brook.

Litter palette, forest chunks, hair detail, greetings and port BC7:
accepted `2026-10-13` decision in [architecture-notes.md](architecture-notes.md).

The accepted `2026-09-06` loading UI uses a static painterly image per directed
City ↔ MountainRoad ↔ AlpineVillage edge and a bottom bar; cross-area map travel
uses its last leg. It adds no text, story fact or travel time; art-bible §15a
and the accepted architecture decision define this bounded exception.

Performance captures retain targets/texture mode and frame/GPU/GC plus combat/
NPC/fountain/probe work; mismatches reject samples. Missing counters stay unavailable.

`PlayerBuildAssetValidation` checks assets/importer CPU access read-only.
Repair/publication: [../tools/README.md](../tools/README.md).

## Implemented capabilities

- Sleep→weave/lamp→delivery/crowbar→birds/tray-pistol→warehouse;←→/E/Q.
  Ammo kept/shotgun0/Debug3.
  CombatTest:fish-key-gate;3fish→power-music-spawn0.
  Endless1–5/def3:Crane/Room;Docker lastfridge;≤2.
  Refillrng;≤5active/≤6prepared;Lab:6kinds/1target.
  HP2/head2/wounds;Room:head0→ret+2s/laugh5→idle5;simlive/otherAI0;finiteammo.
  Crane:up2m/5s/E6/overrails/others idle/bodycam/fall→home10;fatal3→regen10/kill0.
  Hero:wounds/no detach;bar:hit/parry;skin/aim.
  Gap:pierce/balance. [World](current-world.md)
- City:west work/east homes3–5storeys+park;144lots/courts/wings.
  Ridge: motel galleries/beer court, ravine flats/shoring, garage roof/bay, bench paths, cellar sorter 09–18. Surveyed bin/phone docks.
  2 buses/ring, transfer stairs, stop zebras. 10 seats+3 stands.
  City NPC192/≤36+12 ambient, Home5/2, dogs3/owners2.
  Eight industrial types with staff doors/shifts. Visible mains feed City/Ridge. Sewers reach the east beach.
  Daily trawler ready 07:00, unmoors 14:00. Port→factory→shop advances across scenes. Three units,
  one player-operable crane, crew and a
  `6.481 x 2.4 x 3.2 m` closed truck/full cab share the cycle.
  Truck keeps/parks right after the factory turn and yields to buses; six-second
  body access/graph turns keep furniture clear. Roads:8m/asphalt6m/pavements2m.
  Truck spawns on unseen road, parks with first crate; later trips leave factory.
  Two soft arrival horns, reverse beeper/ajar door/look-back. The crane
  continues while the driver yields at the store entrance. Local carts go to
  cargo/return; doors→guided lift unfolds/lowers, closing reverses above ground.
  Store clearance releases driver; jamb bumpers stay outside.
  Paired city/weather complaints shuffle without repeats; shore breaks use the
  existing canopy. Driver talks only to docker; idle is pause-aware.
  Moving grips, vessel horn/echo and warm shadowed searchlight share the scene.
  First crate starts FIFO at twice authored speed; same cans fill three cartons.
  The athletic `1.96 m` receiver wears 3D glasses; he weighs/nods/stores before
  loading. He and the chestnut-haired seamer have painted faces/own actions.
  Four wait/talk outside, queue through doors; side doors reach the public aisle,
  west staff opening the work aisle. Grips win; pause freezes life. Fittings/light
  and fan/contact/pressure sounds follow activity. Distant meshes sleep while
  production/collision/traffic continue; approach restores without replay.
  Hero observes; shop stock stays. Anchored port/factory voices use local reverb via
  `CityWorkAudio`; the shared Music bus is reduced by `6 dB`.
- Diner cast/seat/menu/shelter/light;mountain brink/car/cableway;church metric kit/light.
  Shop7/stack9;3 kiosks with distinct courts/Ridge 3 table talks;shared receipt/subtitles.
- Pawnshop:turn-island pavilion/separate scene,silent clerk behind grille;buy/sell stubs, no transactions.
- Six named village neighbours; household help persists across visits.
  27 silent RU/EN inspections: props side/bokeh, paper/photos close-up.
  Lodge minibar/chairs; group photo inspect/pickup, shared receipt/session state.
  31 homes have fixed families, four occupied. Hero/mother remain unnamed.
- One shared hero with phase-aligned walk/run and contextual actions.
  Intoxication/balance, air inertia/steering, clock, needs, inventory, quests and grave work.
- A collectible scarf in the mother's upstairs bedroom has reversible inventory
  equipment and reduces alpine shivering and the rate of new frost exposure.
  After five seconds of free third-person play it lowers outside Alpine Village
  and rises there; its resting posture survives travel and yields to mouth actions.
  Outside CombatTest, yellow wrap/45 cm tail follow wind/motion/hero contacts;
  running lifts it. External contacts ignored; detailed contacts diagnostic-only.
  See [current-world.md](current-world.md).
- Home toilet choices share actual hand-operated lid actions; the seated
  branch coordinates the original rig, lowered clothing, inspection/flush
  and an underwater camera that returns while the hero dresses.
- City charcoal map/Village brochure;localized menus;warehouse ambush/debug/forced pistol∞reserve+reload.
- Shared style/causal audio/bounded diagnostics.

## Deferred

Disk saves/economy/story/release gaps: [World](current-world.md#deferred).
`Partial` rows name their gaps; coverage is not a fresh run.

## Verification policy

FAST defaults to one relevant check, plus a focused check only for a shared
framework. Full suites require an explicit release/full-regression request;
a build request authorizes that build, not extra suites or a smoke.
[../AGENTS.md](../AGENTS.md) owns the policy; [prompt-templates.md](prompt-templates.md)
implements it. Record actual execution evidence in the work log, separately
from these current implementation facts.
