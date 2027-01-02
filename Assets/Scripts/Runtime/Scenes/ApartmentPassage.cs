using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // The destination keeps its native coordinates (walkable plans, GI, quests).
    // Bring just the source threshold into its frame at the closed grip.
    [DefaultExecutionOrder(950)]
    internal sealed partial class ApartmentPassage : MonoBehaviour
    {
        private static readonly Quaternion IntoLanding = Quaternion.Euler(0, 90, 0);
        private const float Lens = 54f;
        private float approachSeconds;
        private const float OpenSeconds = 3.04f, CloseSeconds = 2.12f, LeaveSeconds = 2.64f;
        private HomeInteriorRoot home;
        private StairwellInteriorRoot landing, stairSource;
        private HomeInteriorRoot flat;
        private bool inward;
        private Quaternion Basis => street ? streetBasis : inward ? (Joined ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, -90, 0))
            : (Joined ? IntoLanding : Quaternion.identity);
        private Quaternion Map => inward ? Quaternion.Inverse(IntoLanding) : IntoLanding;
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController interaction;
        private PlayerCameraFollow follow;
        private Transform preparedRoom;
        private Light landingLight;
        private StairwellInteriorAtmosphere landingMood;
        private DoorLighting outsideLight, insideLight;
        private float hallLamp, roomLamp;
        private bool blendingEntry;

        // Snapshot values rather than a reference to the sun in the unloading scene.
        private readonly struct DoorLighting
        {
            private readonly Color ambient, sunlight;
            private readonly Quaternion rotation;
            private readonly float intensity, shadows, reflections;

            internal DoorLighting(Quaternion map)
            {
                ambient = SceneAmbientLight.ReferenceColor;
                reflections = RenderSettings.reflectionIntensity;
                var sun = RenderSettings.sun;
                rotation = sun ? map * sun.transform.rotation : Quaternion.identity;
                sunlight = sun ? sun.color : Color.black;
                intensity = sun ? sun.intensity : 0f;
                shadows = sun ? sun.shadowStrength : 0f;
            }

            internal DoorLighting(Quaternion map, DayNightVisualSample sample)
            {
                ambient = sample.AmbientLightColor;
                reflections = sample.ReflectionIntensity;
                rotation = map * sample.DirectionalLightRotation;
                sunlight = sample.DirectionalLightColor;
                intensity = sample.DirectionalLightIntensity;
                shadows = sample.ShadowStrength;
            }

            internal void BlendTo(DoorLighting destination, float t, float exteriorWeight = 0f)
            {
                SceneAmbientLight.Apply(Color.Lerp(ambient, destination.ambient, t), exteriorWeight);
                RenderSettings.reflectionIntensity = Mathf.Lerp(reflections, destination.reflections, t);
                var sun = RenderSettings.sun;
                if (!sun) return;
                sun.transform.rotation = Quaternion.Slerp(rotation, destination.rotation, t);
                sun.color = Color.Lerp(sunlight, destination.sunlight, t);
                sun.intensity = Mathf.Lerp(intensity, destination.intensity, t);
                sun.shadowStrength = Mathf.Lerp(shadows, destination.shadows, t);
            }
        }
        private Transform gripPoint, reverseGrip, freeEdge;
        private DoorPassageRig rig;
        private float orbit, wrap;
        private Vector3 travel, lateral;
        private Quaternion forward;
        private float startYaw;
        internal Transform SupportFoot => rig?.SupportFoot;
        internal bool Closing { get; private set; }
        internal bool Braced => rig?.Braced ?? false;
        internal float GripError => rig?.GripError ?? 0f;
        internal float ContactWeight => hand;
        internal Transform MovingLeaf { get; private set; }
        internal HomeInteriorLayoutPlan FlatPlan { get; private set; }
        internal HomeBalconyLayoutPlan BalconyPlan { get; private set; }
        internal HomeExteriorContextPlan Context { get; private set; }
        internal CityNightWorldResult Night { get; private set; }
        private StairwellWorldResult world;
        private Camera view;
        private Pose initial;
        private float initialLens, approach, hand, pushIn, through, release;
        private Vector3 sill, dock;
        private Quaternion facing;
        private Transform room, door, hinge, lever, barrier;
        private BoxCollider landingWall;
        private Transform threshold;
        private Vector3 thresholdPosition, thresholdScale;
        private Transform[] moved;
        private IWalkableArea originalArea;
        private HomeInteriorAtmosphere warmth;
        private float entryLight, mainLight;
        private bool sealedDoor, returning, ended, previousOrbit;
        private readonly List<GameObject> hidden = new();
        private AudioSource[] loops;
        private float[] volumes;

        internal StairwellLayoutPlan Layout { get; private set; }
        internal bool Framed => approach >= approachSeconds;
        internal float Swing { get; private set; }
        internal bool Joined => landing || flat || streetJoined;
        internal float Through => through;
        internal bool FinishingStride => Closing && hand == 0f && orbit < .002f;

        internal void Approach(HomeInteriorRoot source, StairwellInteriorRoot stairs)
        {
            home = source;
            stairSource = stairs;
            inward = stairs;
            door = inward ? stairs.World.ApartmentDoor : home.Room.Find("Home Entrance Door");
            sill = door.position;
            var camera = inward ? stairs.CameraFollow : home.CameraFollow;
            FrameDoor(camera);
            if (home) TrackLoops(null, home);
        }

        private void TrackLoops(StairwellInteriorRoot stairs, HomeInteriorRoot apartment)
        {
            loops = stairs ? new[] { stairs.Soundscape.VentilationSource, stairs.Soundscape.ElectricalSource }
                : new[] { apartment.Soundscape.RefrigeratorSource, apartment.Soundscape.BalconySource };
            volumes = new float[loops.Length];
            for (int i = 0; i < loops.Length; ++i)
                if (loops[i]) volumes[i] = loops[i].volume;
        }

        private StairwellSoundscape carriedLanding;
        private SceneMusicPlayer heldTheme;
        private AudioSource[] carriedSources;
        private float[] carriedVolumes;
        private bool[] carriedPause;
        private bool themePause;

        private SceneAmbiencePlayer outgoingBed, incomingBed;
        private Transform bedOwner;
        private float outgoingLevel, incomingLevel;
        private bool ignoredPause;
        private CityGameRoot outdoor;

        // Keep the actual loop playing when the source roots are suspended.
        // The transition service survives both the unload and a cancelled join.
        private void CarryBed(SceneAmbiencePlayer bed)
        {
            outgoingBed = bed;
            bedOwner = bed.transform.parent;
            outgoingLevel = bed.Source.volume;
            ignoredPause = bed.Source.ignoreListenerPause;
            bed.transform.SetParent(transform, false);
            if (street && !AudioListener.pause) bed.Source.ignoreListenerPause = true;
            if (!stairSource) return;

            carriedLanding = stairSource.Soundscape;
            carriedLanding.InPassage = true;
            carriedLanding.transform.SetParent(transform, false);
            carriedSources = new[] { carriedLanding.VentilationSource, carriedLanding.ElectricalSource,
                carriedLanding.RareCueSource };
            carriedVolumes = new float[carriedSources.Length];
            carriedPause = new bool[carriedSources.Length];
            for (int i = 0; i < carriedSources.Length; i++)
            {
                var source = carriedSources[i];
                carriedVolumes[i] = source.volume;
                carriedPause[i] = source.ignoreListenerPause;
                if (street && !AudioListener.pause) source.ignoreListenerPause = true;
            }

            // Reserve the outgoing slot before the destination asks to play.
            // Start the actual four-second tail only as the actor steps through.
            var theme = stairSource.Music;
            if (theme && MusicMix.BeginFadeOut(theme.Source))
            {
                heldTheme = theme;
                theme.transform.SetParent(transform, false);
                themePause = theme.Source.ignoreListenerPause;
                if (street && !AudioListener.pause) theme.Source.ignoreListenerPause = true;
            }
        }

        private void RestoreLandingPause()
        {
            if (heldTheme) heldTheme.Source.ignoreListenerPause = themePause;
            if (carriedSources == null) return;
            for (int i = 0; i < carriedSources.Length; i++)
                if (carriedSources[i]) carriedSources[i].ignoreListenerPause = carriedPause[i];
        }

        private void FadeLandingTheme()
        {
            if (!heldTheme) return;
            heldTheme.BeginSceneExitFadeOut();
            // An already silent carrier has no detached tail to clean it up.
            if (heldTheme.transform.parent == transform) Destroy(heldTheme.gameObject);
            heldTheme = null;
        }

        private void ReceiveBed(SceneAmbiencePlayer bed)
        {
            incomingBed = bed;
            incomingLevel = bed.Source.volume;
            bed.Source.volume = 0f;
        }

        private void MixDoor()
        {
            // Hear the other side through the crack, cross the sill, then
            // let the last sound behind us die with the closing leaf.
            float angle = Mathf.PI * .5f * (Closing ? 1f - .22f * Ease(Swing)
                : .22f * Ease(Swing) + .56f * Ease(through));
            float arriving = Mathf.Sin(angle);
            float leaving = Mathf.Max(0f, Mathf.Cos(angle));
            if (outgoingBed) outgoingBed.Source.volume = outgoingLevel * leaving;
            if (carriedLanding)
            {
                for (int i = 0; i < carriedSources.Length; i++)
                    carriedSources[i].volume = carriedVolumes[i] * leaving;
                if (through >= .25f) FadeLandingTheme();
            }
            if (incomingBed) incomingBed.Source.volume = incomingLevel * arriving;
            if (outdoor) MixCity(enteringStreetDoor ? leaving : arriving);
            if (!street) SetLoops(arriving);
        }

        private void MixCity(float gain)
        {
            outdoor.Ambience.SetDoorGain(gain);
            outdoor.RainSound.SetDoorGain(gain);
            if (outdoor.Soundscape) outdoor.Soundscape.DoorGain = gain;
        }

        private void SetLoops(float gain)
        {
            for (int i = 0; i < loops.Length; ++i)
                if (loops[i]) loops[i].volume = volumes[i] * gain;
        }

        private void ReleaseAudio(bool committed)
        {
            RestoreLandingPause();
            if (committed || !bedOwner)
            {
                FadeLandingTheme();
                if (carriedLanding) Destroy(carriedLanding.gameObject);
            }
            else
            {
                if (heldTheme)
                {
                    MusicMix.ReleaseFadeOut(heldTheme.Source);
                    heldTheme.transform.SetParent(bedOwner, false);
                }
                if (carriedLanding)
                {
                    carriedLanding.transform.SetParent(bedOwner, false);
                    carriedLanding.InPassage = false;
                    for (int i = 0; i < carriedSources.Length; i++)
                        carriedSources[i].volume = carriedVolumes[i];
                }
            }
            if (outdoor) MixCity(1f);
            if (outgoingBed)
            {
                outgoingBed.Source.ignoreListenerPause = ignoredPause;
                if ((committed && !barDoor) || !bedOwner) Destroy(outgoingBed.gameObject);
                else
                {
                    outgoingBed.transform.SetParent(bedOwner, false);
                    outgoingBed.Source.volume = outgoingLevel;
                }
            }
            if (incomingBed)
            {
                if (incomingBed.transform.parent == transform) Destroy(incomingBed.gameObject);
                else incomingBed.Source.volume = incomingLevel;
            }
            if (loops != null && (!committed || !street || enteringStreetDoor)) SetLoops(1f);
        }

        private void FrameDoor(PlayerCameraFollow camera)
        {
            view = camera.Camera;
            previousOrbit = camera.OrbitInputEnabled;
            camera.SetOrbitInputEnabled(false);
            initial = new Pose(view.transform.position, view.transform.rotation);
            initialLens = view.fieldOfView;
            approachSeconds = Mathf.Max(.78f, Quaternion.Angle(initial.rotation, Basis * GripAngle) / 88f);
        }

        internal IEnumerator Prepare(Scene destination)
        {
            var stage = new GameObject("Pending " + destination.name);
            stage.SetActive(false);
            SceneManager.MoveGameObjectToScene(stage, destination);
            if (barDoor)
            {
                barLayout = BarInteriorLayoutPlanner.Generate(GameSessionState.CitySeed, GameSessionState.ActiveBarId);
                barRoom = BarInteriorRoot.CreateRoom(stage.transform, barLayout);
                yield return null;
                barAtmosphere = BarInteriorRoot.CreateAtmosphere(stage.transform, barLayout);
                yield break;
            }
            if (inward && !street)
            {
                FlatPlan = HomeInteriorLayoutPlanner.Generate();
                BalconyPlan = HomeBalconyLayoutPlanner.Generate(FlatPlan);
                var blueprint = CityBlueprintCatalog.Resolve(GameSessionState.CityBlueprintId);
                var settings = CityGenerationSettings.Default;
                int seed = GameSessionState.CitySeed;
                var pending = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
                if (pending != null) yield return pending;
                Context = CityLayoutCache.GetOrCreateHomeExteriorContext(
                    CityLayoutCache.GetOrGenerate(blueprint, settings, seed));
                yield return HomeInteriorWorldBuilder.BuildSteps(stage.transform, FlatPlan, BalconyPlan,
                    Context, (built, lights) => { preparedRoom = built; Night = lights; });
                yield break;
            }
            Layout = StairwellLayoutPlanner.Generate(GameSessionState.HomeSleepAppearanceActive);
            yield return StairwellWorldBuilder.BuildSteps(stage.transform, Layout, result => world = result);
        }

        internal Transform TakeFlat(Transform owner)
        {
            Transform stage = preparedRoom.parent;
            preparedRoom.SetParent(owner, false);
            Destroy(stage.gameObject);
            return preparedRoom;
        }

        internal StairwellWorldResult TakeWorld(Transform owner)
        {
            Transform stage = world.Root.parent;
            world.Root.SetParent(owner, false);
            Destroy(stage.gameObject);
            return world;
        }

        internal void RememberGrip(PlayerDoorActionController action)
        {
            CarryBed(inward ? stairSource.Ambience : home.Ambience);
            dock = Map * (action.transform.position - sill);
            facing = Map * action.transform.rotation;
            // Keep the authored surfaces (including their live wear blocks),
            // not a copy of the apartment or a second render camera.
            var keep = new List<Transform>();
            if (inward)
            {
                foreach (Transform part in stairSource.World.Root)
                {
                    // The buzzer, conduit, mat and wall patches share finish batches
                    // with the rest of the walkup. Keep the batches together.
                    if (part == door || part.name is "Apartment Landing" or "Stairwell Front Wall"
                        or "Stairwell Dressing" or "Third Floor" or "Flat number" ||
                        part.name.StartsWith("Walkup ", StringComparison.Ordinal))
                        keep.Add(part);
                }
                moved = keep.ToArray();
                outsideLight = new DoorLighting(Map);
                // The broken stairwell controller owns the labyrinth and its fog.
                // Only the ordinary landing can lend its grade and dust as a unit.
                if (!stairSource.Layout.IsCorrupted) landingMood = stairSource.Atmosphere;
                landingLight = stairSource.Atmosphere.PracticalLights[2];
                entryLight = landingLight.intensity;
                return;
            }
            foreach (Transform part in home.Room)
            {
                string id = part.name;
                // The turn back to the latch now looks through the opening.
                if (part == door || id is "Home Floor" or "Home Ceiling" or "Home Back Wall" or "Home Left Wall"
                    or "Home Wall Painting" ||
                    id.StartsWith("Home Entry ", StringComparison.Ordinal) ||
                    id.StartsWith("Home Locked Room ", StringComparison.Ordinal) ||
                    id.StartsWith("Day", StringComparison.Ordinal) && id.Contains(" Floor ") ||
                    id.StartsWith("Home South Skirting", StringComparison.Ordinal))
                    keep.Add(part);
            }
            moved = keep.ToArray();
            warmth = home.Atmosphere;
            entryLight = warmth.EntryDoorLight.intensity;
            mainLight = warmth.MainLight.intensity;
        }

        internal void Join(StairwellInteriorRoot destination, HomeInteriorRoot apartment)
        {
            landing = destination;
            flat = apartment;
            ReceiveBed(inward ? flat.Ambience : landing.Ambience);
            TrackLoops(landing, flat);
            player = inward ? flat.Player : landing.Player;
            interaction = inward ? flat.AnimatedInteraction : landing.AnimatedInteraction;
            follow = inward ? flat.CameraFollow : landing.CameraFollow;
            view = follow.Camera;
            follow.SetOrbitInputEnabled(false);
            Vector3 oldSill = sill;
            if (inward)
            {
                barrier = flat.Room.Find("Home Entrance Door");
                sill = barrier.position + Vector3.back * .14f;
                originalArea = player.Motor.ExchangeWalkableArea(new RoadWalkableArea(new[]
                {
                    Rect.MinMaxRect(-.81f, sill.z - 1.2f, .81f, flat.Layout.PlayerSpawn.z + .5f)
                }));
            }
            else
            {
                world = landing.World;
                Layout = landing.Layout;
                // Plaster spans x=4.18..4.42, painted dado starts at 4.169.
                // At x=4.31 the outer trim projects to 4.16 and the inner
                // wallpaper to 4.43. Neither face coincides with the walkup.
                sill = world.ApartmentDoor.position + Vector3.right * .14f;
                originalArea = player.Motor.ExchangeWalkableArea(new RoadWalkableArea(new[]
                {
                    Rect.MinMaxRect(Exit.x - .5f, sill.z - .86f, sill.x + 1.15f, sill.z + .86f)
                }));
            }
            player.Motor.Teleport(sill + dock);
            player.GameObject.transform.rotation = facing;
            player.Motor.SetInputEnabled(false);
            player.Interactor.SetInputEnabled(false);
            var grip = PlayerDoorActionPlan.CreateStationary(sill, sill + dock, facing * Vector3.forward);
            var action = player.GameObject.GetComponent<PlayerDoorActionController>();
            rig = new DoorPassageRig(player, Path, FootOffset);
            if (!interaction.BeginPositionedLoop(action.Definition, grip.ActionHipPosition, grip.ExitPose))
                throw new InvalidOperationException("Cannot resume apartment grip.");
            hand = 1f;
            room = new GameObject("Apartment threshold").transform;
            room.SetPositionAndRotation(sill - Map * oldSill, Map);
            if (carriedLanding) carriedLanding.transform.SetParent(room, false);
            foreach (var part in moved) part.SetParent(room, false);
            if (inward) OpenFromLanding();
            else OpenFromHome();
            SetPalmSpot(DoorShot.Get(inward ? DoorView.FlatIn : DoorView.FlatOut));
            Physics.SyncTransforms();
            Present();
        }

        private void OpenFromLanding()
        {
            insideLight = new DoorLighting(Quaternion.identity);
            hallLamp = flat.Atmosphere.EntryDoorLight.intensity;
            roomLamp = flat.Atmosphere.MainLight.intensity;
            blendingEntry = true;
            if (landingMood)
            {
                // Only the apartment tube reaches the grip. Avoid carrying a
                // second window shadow map into the flat.
                foreach (var light in landingMood.PracticalLights)
                    if (light != landingLight) Hide(light.transform);
                landingMood.PostProcessVolume.priority = 6f;
                landingMood.transform.SetParent(room, false);
            }
            else
            {
                landingLight.transform.SetParent(room, false);
                landingLight.enabled = true;
            }
            // Keep the inside reveals and threshold. The outer door owns the
            // moving leaf, its metalwork and collision for this direction.
            foreach (Transform part in barrier)
            {
                if (!part.gameObject.activeSelf || part.name is "Home Entry Door Frame"
                    or "Home Entry Door Architraves" or "Home Entry Door Threshold") continue;
                hidden.Add(part.gameObject);
                part.gameObject.SetActive(false);
            }
            hinge = Pivot(door, "Landing hinge", new Vector3(.066f, 0f, .62f));
            MovingLeaf = door.Find("Apartment Door Leaf");
            MovingLeaf.SetParent(hinge, true);
            lever = Pivot(hinge, "Outer spindle", Vector3.zero);
            lever.position = door.TransformPoint(new Vector3(-.10f, 1.154825f, -.53f));
            // The walkup model normally exposes just its landing face.
            // Mirror its existing fitting onto the inside for the return push.
            Transform hardware = door.Find("Apartment Door Hardware");
            Transform inside = Pivot(hinge, "Inside handle", hinge.InverseTransformPoint(door.position));
            inside.localScale = new Vector3(-1f, 1f, 1f);
            Instantiate(hardware, inside, false);
            reverseGrip = Pivot(inside, "Inside grip", new Vector3(-.138f, 1.154825f, -.4725f));
            freeEdge = Pivot(inside, "Latch edge", new Vector3(0f, 1.154825f, -.62f));
            hardware.SetParent(lever, true);
            gripPoint = Pivot(lever, "Grip", lever.InverseTransformPoint(
                door.TransformPoint(new Vector3(-.138f, 1.154825f, -.4725f))));
        }

        private void OpenFromHome()
        {
            warmth.transform.SetParent(room, false);
            warmth.PostProcessVolume.priority = 6f;
            foreach (var light in warmth.PracticalLights)
                if (light && light != warmth.EntryDoorLight && light != warmth.MainLight)
                    light.gameObject.SetActive(false);

            foreach (Transform part in world.Root)
            {
                if (Layout.IsCorrupted ? part.name == "Stairwell Right Wall" :
                    part.name == "Flats" && part.localPosition.x > 0f)
                {
                    landingWall = part.GetComponent<BoxCollider>();
                    break;
                }
            }
            if (!landingWall) throw new InvalidOperationException("Missing apartment wall.");
            // Both walls have a real opening. Keep the landing reveal and
            // frame fixed throughout the shot, including the final handoff.
            landingWall.enabled = false;
            Hide(world.ApartmentDoor.Find("Apartment Door Leaf"));
            Hide(world.ApartmentDoor.Find("Apartment Door Hardware"));

            // Bridge the slab seam even on the shallower post-sleep landing.
            // Extend just the outer edge, keeping the inside lip in place.
            threshold = door.Find("Home Entry Door Threshold");
            thresholdPosition = threshold.localPosition;
            thresholdScale = threshold.localScale;
            float depth = threshold.GetComponent<Renderer>().bounds.size.x;
            float extension = sill.x - Layout.ApartmentLandingBounds.xMax + .01f - depth * .5f;
            threshold.localPosition -= Vector3.forward * (extension * .5f);
            threshold.localScale = Vector3.Scale(thresholdScale, new Vector3(1f, 1f, 1f + extension / depth));
            hinge = Pivot(door, "Apartment hinge", new Vector3(-.569f, 0, -.039f));
            foreach (string name in ApartmentEntranceDoor.PartNames)
            {
                if (name is "Home Entry Door Frame" or "Home Entry Door Architraves"
                    or "Home Entry Door Threshold" or "Home Entry Door Hinges") continue;
                door.Find(name).SetParent(hinge, true);
            }
            MovingLeaf = hinge.Find("Home Exit Door");
            lever = Pivot(door, "Lever spindle", new Vector3(.475f, 1.065f, 0));
            hinge.Find("Home Entry Door Levers").SetParent(lever, true);
            lever.SetParent(hinge, true);
            gripPoint = Pivot(lever, "Grip", new Vector3(-.061f, 0, .113f));
            reverseGrip = Pivot(lever, "Landing grip", new Vector3(-.061f, 0, -.113f));
            freeEdge = Pivot(hinge, "Latch edge", hinge.InverseTransformPoint(
                door.TransformPoint(new Vector3(.566f, 1.065f, 0f))));
        }

        private static Transform Pivot(Transform parent, string name, Vector3 offset)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = offset;
            return pivot;
        }

        // Leave a capsule radius plus skin beyond the free edge's entire arc.
        private Vector3 Exit => street ? streetExit : inward ? flat.Layout.PlayerSpawn :
            Layout.PassageExit;

        private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, value);
        private static float Step => Mathf.Min(.05f, Time.deltaTime);

        internal IEnumerator Cross()
        {
            // First draw the warmed destination behind the closed leaf.
            yield return null;
            PlayerMotor motor = player.Motor;
            travel = Basis * Vector3.back;
            lateral = Basis * Vector3.right * Side;
            forward = Quaternion.LookRotation(travel);
            startYaw = Vector3.SignedAngle(travel, facing * Vector3.forward, Vector3.up);
            Vector3 spindle = !street && inward ? Vector3.right : Vector3.forward;

            RetroAudio.PlayAt(RetroSfxId.Door, lever.position);
            float elapsed = 0f;
            bool pressed = false;
            while (interaction.IsActive)
            {
                elapsed += Step;
                float pressure = Ease(elapsed / .31f);
                lever.localRotation = Quaternion.AngleAxis(25f * pressure, spindle);
                pushIn = Ease(elapsed / .78f);
                if (!pressed && pressure >= 1f)
                {
                    pressed = true;
                    if (!interaction.RequestExit(.46f))
                        throw new InvalidOperationException("Cannot release apartment grip.");
                }
                // Take up only the play in the latch while the feet are planted.
                SetDoor(.022f * Ease((elapsed - .29f) / .39f));
                yield return null;
            }

            // Guide the near lever all the way out. Turn into the hinge as
            // the elbow folds, rounding the jamb before the last half-step.
            rig.CaptureStance();
            bool wide = street && !enteringStreetDoor;
            float pushDuration = !street ? OpenSeconds : wide ? 3.44f : 3.04f;
            float pullDuration = !street ? CloseSeconds : wide ? 2.26f : 1.94f;
            int pushSteps = wide ? 7 : 6;
            int pullSteps = street && enteringStreetDoor ? 4 : 5;
            bool leftFirst = inward && !wide;
            for (float time = 0f; time < pushDuration;)
            {
                float dt = Step;
                time += dt;
                pushIn = Ease((elapsed + time) / .78f);
                float u = Mathf.Clamp01(time / pushDuration);
                float t = Ease(PushProgress(u));
                // Ease the swing to rest before the fingers round the edge.
                float swing = t / .70f;
                if (swing > .8f)
                {
                    float left = Mathf.Max(0f, 1.2f - swing);
                    swing = 1f - left * left / .8f;
                }
                SetDoor(Mathf.Lerp(.022f, 1f, swing));
                Guide(DoorStride.Push, u, pushSteps, dt, leftFirst);
                lever.localRotation = Quaternion.AngleAxis(25f * (1f - Ease(t / .34f)), spindle);
                through = t;
                wrap = Ease((t - .84f) / .16f);
                orbit = Ease((u - .29f) / .71f);
                yield return null;
            }

            // Hook the latch edge, then press the other handle home. The
            // shoulder follows the tip's arc to stay within a bent arm's reach.
            Closing = true;
            leftFirst ^= (pushSteps & 1) != 0;
            for (float time = 0f; time < pullDuration;)
            {
                float dt = Step;
                time += dt;
                float u = Mathf.Clamp01(time / pullDuration);
                float t = Ease(u);
                Guide(DoorStride.Close, u, pullSteps, dt, leftFirst);
                wrap = 1f + Ease((t - .17f) / .30f);
                SetDoor(1f - t);
                yield return null;
            }
            RetroAudio.PlayAt(RetroSfxId.Door, reverseGrip.position);

            // Release only against the stop. Turn the camera with the body
            // so the temporary threshold is behind the eye before sealing.
            leftFirst ^= (pullSteps & 1) != 0;
            float walk = (Exit - motor.transform.position).magnitude;
            int steps = !street ? 6 : wide ? Mathf.Max(6, Mathf.CeilToInt(walk / .42f) + 1) : 4;
            float leaveDuration = !street ? LeaveSeconds : Mathf.Max(2.04f, .46f * steps);
            for (float time = 0f; time < leaveDuration;)
            {
                float dt = Step;
                time += dt;
                hand = 1f - Ease(time / .32f);
                // Keep the flat lit through the last gap. Only after the latch
                // lands can we fade the unshadowed spill as the hand lets go.
                if (warmth)
                {
                    warmth.EntryDoorLight.intensity = entryLight * hand;
                    warmth.MainLight.intensity = mainLight * hand;
                }
                float u = Mathf.Clamp01(time / leaveDuration);
                orbit = 1f - Ease(u);
                Guide(DoorStride.Leave, u, steps, dt, leftFirst);
                yield return null;
            }
            rig.ClearSupport();
            motor.CancelInteractionPoseMove();
            if (street) yield break;
            Seal();
            yield return ReturnCamera();
        }

        internal IEnumerator ReturnCamera()
        {
            Quaternion lastAngle = view.transform.rotation;
            if (street)
            {
                initial = new Pose(view.transform.position, lastAngle);
                initialLens = view.fieldOfView;
            }
            if (landing && landing.FixedCamera) landing.FixedCamera.RefreshSelection(true);
            else follow.Snap();
            returning = true;
            float blendSeconds = Mathf.Max(.72f, Quaternion.Angle(lastAngle, view.transform.rotation) / 88f);
            if (street)
            {
                // Snap seeds the follow spring. Keep the final mapped shot
                // visible until LateUpdate can blend toward that spring.
                view.transform.SetPositionAndRotation(initial.position, initial.rotation);
                view.fieldOfView = initialLens;
            }
            for (float time = 0f; time < blendSeconds;)
            {
                time += Step;
                release = Ease(time / blendSeconds);
                yield return null;
            }
            if (!street && !inward && Layout.IsCorrupted)
            {
                while (!player.Motor.MoveTowardsInteractionPose(player.Motor.transform.position, Quaternion.identity, Step))
                    yield return null;
            }
        }

        private float Side => inward ? -1f : 1f;

        // Broaden the middle of the stride without moving the handle
        // relative to the body. Footprints and the hinge share this clock.
        private float PushProgress(float u) => street ? u + .035f * Mathf.Sin(2f * Mathf.PI * u) : u;

        // Sample the same path for the capsule and for a future heel strike.
        // Turning starts while the weight is still on the approaching step.
        private Pose Path(DoorStride stride, float u)
        {
            if (stride == DoorStride.Push) u = PushProgress(u);
            float t = Ease(u);
            bool wide = street && !enteringStreetDoor;
            float turnDepth = barDoor ? 1.98f : wide ? 2.10f : inward ? 1.69f : 1.59f;
            float latch = barDoor ? (inward ? .23f : .54f) : wide ? .45f : .22f;
            float corner = barDoor ? -.25f : wide ? -.32f : -.08f;
            Vector3 position;
            float yaw;
            if (stride == DoorStride.Push)
            {
                float x = Mathf.Lerp(Vector3.Dot(dock, lateral), .15f, Ease(t / .28f))
                    + (corner - .15f) * Ease((t - .53f) / .47f);
                position = sill + travel * Mathf.Lerp(Vector3.Dot(dock, travel), turnDepth, t) + lateral * x;
                yaw = startYaw * (1f - Ease(u / .4f)) + Side * 143f * Ease((u - .54f) / .46f);
            }
            else if (stride == DoorStride.Close)
            {
                float depth = Mathf.Lerp(.59f, turnDepth, Mathf.Cos(t * Mathf.PI * .5f));
                position = sill + travel * depth + lateral * Mathf.Lerp(corner, latch, t);
                yaw = Side * Mathf.Lerp(143f, 188f, t);
            }
            else
            {
                // Back off the handle, pivot over the stance foot, then
                // stride away once the knees face the line of travel.
                float away = wide ? .18f * Ease(u / .35f) + .82f * Ease((u - .24f) / .76f)
                    : .16f * Ease(u / .28f) + .84f * Ease((u - .5f) / .5f);
                position = Vector3.Lerp(sill + travel * .59f + lateral * latch, Exit, away);
                yaw = Side * 188f * (1f - Ease(u / (wide ? .63f : .84f)));
            }
            position.y = street ? StreetHeight(position) : sill.y + PlayerFactory.GroundedRootOffset;
            return new Pose(position, Quaternion.AngleAxis(yaw, Vector3.up) * forward);
        }

        private Vector3 FootOffset(Pose root, Vector3 rest)
        {
            // Widen the stance through the side step so the passing boot
            // clears the other ankle. Both sides of the turn share the mark.
            float across = Vector3.Dot(root.rotation * Vector3.right, travel);
            float width = .09f * across * across * Ease((Vector3.Dot(root.position - sill, travel) - .1f) / .57f);
            return rest + Vector3.right * (Mathf.Sign(rest.x) * width);
        }

        private void Guide(DoorStride stride, float u, int count, float dt, bool leftFirst)
        {
            if (street)
            {
                var actor = player.Motor.transform;
                var position = actor.position;
                position.y = StreetHeight(position);
                actor.position = position;
            }
            if (!rig.Guide(stride, u, count, dt, leftFirst))
                throw new InvalidOperationException("Obstructed apartment sill at " + player.Motor.transform.position);
        }

        private void SetDoor(float open)
        {
            Vector3 pin = hinge.position + Vector3.up * 1.33f;
            DoorHingeAudio.Motion(Swing, open, pin);
            if (Swing < .61f && open >= .61f)
                RetroAudio.PlayAt(RetroSfxId.DoorCreak, pin, .31f);
            Swing = open;
            hinge.localRotation = Quaternion.Euler(0f, (inward ? -90f : 88f) * open, 0f);
        }

        private void LateUpdate()
        {
            if (ended || !view) return;
            if (!Joined)
            {
                approach = Mathf.Min(approachSeconds, approach + Step);
                float remaining = 1f - Ease(approach / approachSeconds);
                if (!stairSource) SetLoops(remaining);
                if (street && !enteringStreetDoor) SetLandingBounce(remaining);
                if (Framed && hidden.Count == 0 && home)
                {
                    Hide(home.ExteriorView);
                    Hide(home.Balcony);
                }
            }
            if (waitingHandle) AdvanceStreetPause();
            else if (streetJoined && listenTime > 0f && settle < 1f)
                settle = Mathf.Min(1f, settle + Step / GlanceReturn);
            RefreshHandContact();
            Present();
        }

        // Batch captures run between the graph sample and LateUpdate.
        // Reuse the contact pass without advancing the stride or camera.
        internal void RefreshHandContact()
        {
            rig?.Restore();
            if (waitingHandle) ListenAtDoor();
            else if (hand > 0f && lever) PresentGrip();
            else if (!sealedDoor) rig?.FollowStride();
        }

        private void PresentGrip()
        {
            // Approach each face via its corner, never through the slab.
            Vector3 target = gripPoint.position;
            if (wrap > 0f)
            {
                Vector3 edge = freeEdge.position;
                bool far = wrap > 1f;
                Vector3 handle = far ? reverseGrip.position : gripPoint.position;
                Vector3 normal = (reverseGrip.position - gripPoint.position).normalized;
                Vector3 corner = edge + normal * Vector3.Dot(handle - edge, normal);
                float u = Mathf.Abs(wrap - 1f);
                target = u < .5f ? Vector3.Lerp(edge, corner, u * 2f)
                    : Vector3.Lerp(corner, handle, u * 2f - 1f);
            }

            rig.ApplyGrip(interaction, target, hand, BraceLeaf(), 1f - Ease(through / .26f));
        }

        private Vector3 palmLocal, normalLocal;
        private float panelDepth;

        private void SetPalmSpot(DoorShot spec)
        {
            var spot = PlayerDoorActionTarget.PalmOffset(spec);
            panelDepth = spot.z;
            palmLocal = hinge.InverseTransformPoint(sill + Basis * spot);
            normalLocal = hinge.InverseTransformDirection(Basis * Vector3.forward);
        }

        private PlayerWallReachPose BraceLeaf()
        {
            // Carry the exact patch pressed during DoorUse into the swing.
            // Release before rounding the edge, then catch the opposite face.
            float weight = Closing
                ? Ease((1f - Swing) / .30f) * Ease((Swing - .16f) / .26f)
                : 1f - Ease((through - .42f) / .19f);
            if (weight <= 0f) return default;
            Vector3 normal = hinge.TransformDirection(normalLocal);
            Vector3 point = hinge.TransformPoint(palmLocal);
            if (Closing)
            {
                normal = -normal;
                Vector3 inwardEdge = Vector3.Cross(normal, Vector3.up) * (inward ? .075f : -.096f);
                point = freeEdge.position + inwardEdge + Vector3.up * .27f + normal * panelDepth;
            }
            return new PlayerWallReachPose(false, point, normal, weight, SurfaceGesture.Brace, 0f, 0f);
        }

        private void Hide(Transform part)
        {
            if (!part || !part.gameObject.activeSelf) return;
            hidden.Add(part.gameObject);
            part.gameObject.SetActive(false);
        }

        private Quaternion GripAngle => Quaternion.Euler(14f, 180f - (inward ? 14f : 18f), Side * .6f);

        private void Present()
        {
            if (street && returning)
            {
                if (enteringStreetDoor)
                {
                    SetLoops(release);
                    SetLandingBounce(release);
                    if (RenderSettings.sun)
                        RenderSettings.sun.shadowStrength = InteriorLighting.ShadowStrength * release;
                }
                view.transform.SetPositionAndRotation(Vector3.Lerp(initial.position, view.transform.position, release),
                    Quaternion.Slerp(initial.rotation, view.transform.rotation, release));
                view.fieldOfView = Mathf.Lerp(initialLens, view.fieldOfView, release);
                return;
            }
            float side = Side;
            Vector3 eye = new Vector3(inward ? -.61f : -.32f, 1.64f, 1.83f);
            Vector3 offset;
            Quaternion angle = GripAngle;
            Quaternion rotation;
            float lens = Lens;
            if (pushCloser > 0f)
            {
                // Carry the dolly through the actor handoff into the shoulder arc.
                eye += new Vector3(.045f, .035f, -.14f) * pushCloser;
                angle *= Quaternion.Euler(-1.6f * pushCloser, 0f, -.85f * pushCloser);
                lens -= 2f * pushCloser;
            }
            if (!Joined)
            {
                float t = Ease(approach / approachSeconds);
                offset = Vector3.Lerp(initial.position - sill, Basis * eye, t);
                rotation = Quaternion.Slerp(initial.rotation, Basis * angle, t);
                lens = Mathf.Lerp(initialLens, lens, t);
            }
            else
            {
                // Aim and boom share one eased arc. Looking at the handle
                // directly used to whip the lens around as the wrist passed it.
                Vector3 root = Quaternion.Inverse(Basis) * (player.Motor.transform.position - sill);
                float close = Closing ? 1f - Swing : 0f;
                float firstYaw = Closing ? 11f : inward ? 12f : -18f;
                float yaw = Mathf.Lerp(firstYaw, 103f + 33f * close, orbit);
                float firstArm = Closing ? 28f : inward ? 18f : -36f;
                float arc = Mathf.Lerp(firstArm, 106f + 23f * close, orbit) * Mathf.Deg2Rad;
                float limit = barDoor ? .65f : !street && !inward && Layout.IsCorrupted ? .56f : .77f;
                // Once through, the boom is on the far side of the jamb.
                // Keep the full lateral distance when stepping back to latch.
                float clearance = Closing ? limit :
                    Mathf.Lerp(.40f, limit, Ease((-root.z - (inward ? .52f : .68f)) / .46f));
                float x = Mathf.Min(root.x * side + .81f * Mathf.Sin(arc), clearance);
                Vector3 shoulder = new Vector3(side * x, 1.63f + .18f * orbit,
                    root.z + .81f * Mathf.Cos(arc));
                offset = Basis * Vector3.Lerp(eye, shoulder, pushIn);
                rotation = Basis * Quaternion.Slerp(angle,
                    Quaternion.Euler(13f + 14f * orbit, 180f + side * yaw, 0f), pushIn);
                lens = Mathf.Lerp(lens, 53f + 11f * orbit, pushIn);
                if (!sealedDoor) MixDoor();
                if (street && !sealedDoor) BlendStreet(offset);
                if (blendingEntry)
                {
                    // The real view through the gap needs warm light as the leaf
                    // swings. Keep the camera's grade outside until it crosses.
                    float reveal = Closing ? 1f : Ease(Swing / .65f);
                    flat.Atmosphere.EntryDoorLight.intensity = hallLamp * reveal;
                    flat.Atmosphere.MainLight.intensity = roomLamp * reveal;
                    float depth = Vector3.Dot(offset, Basis * Vector3.back);
                    BlendEntry(Ease(depth / .85f));
                }
                if (!street && landingLight && !sealedDoor)
                    landingLight.intensity = entryLight * (Closing ? Ease(Swing) : 1f);
                if (warmth) warmth.PostProcessVolume.weight = 1f - through;
            }
            if (listenTime > 0f && settle < 1f) FrameGlance(ref offset, ref rotation, ref lens);
            Vector3 position = sill + offset;
            if (returning)
            {
                position = Vector3.Lerp(position, view.transform.position, release);
                rotation = Quaternion.Slerp(rotation, view.transform.rotation, release);
                lens = Mathf.Lerp(lens, view.fieldOfView, release);
            }
            view.transform.SetPositionAndRotation(position, rotation);
            view.fieldOfView = lens;
        }

        private void BlendEntry(float inside)
        {
            outsideLight.BlendTo(insideLight, inside);
            if (landingMood) landingMood.PostProcessVolume.weight = 1f - inside;
            flat.Atmosphere.PostProcessVolume.weight = inside;
            if (inside < 1f) return;
            blendingEntry = false;
            // Return the lamps to the current clock and power grid, even if a
            // sample changed while the actor was passing through.
            flat.DayNight.RefreshImmediate();
        }

        private void Seal()
        {
            if (sealedDoor) return;
            sealedDoor = true;
            if (blendingEntry && flat) BlendEntry(1f);
            if (room) room.gameObject.SetActive(false);
            if (landingWall) landingWall.enabled = true;
            if (barrier) barrier.gameObject.SetActive(true);
            foreach (var part in hidden) if (part) part.SetActive(true);
            if (Joined && originalArea != null)
                player.Motor.ExchangeWalkableArea(originalArea);
            Physics.SyncTransforms();
        }

        internal void Release(bool committed)
        {
            if (ended) return;
            ended = true;
            ReleaseAudio(committed);
            if (street)
            {
                ReleaseStreet(committed);
                return;
            }
            if (Joined)
            {
                rig?.Restore();
                player.Motor.CancelInteractionPoseMove();
                Seal();
                interaction.CancelActiveInteraction();
                player.Motor.SetInputEnabled(true);
                player.Interactor.SetInputEnabled(true);
                follow.SetOrbitInputEnabled(true);
            }
            if (!committed && stairSource)
            {
                if (room)
                {
                    if (hinge)
                    {
                        hinge.localRotation = Quaternion.identity;
                        if (lever) lever.localRotation = Quaternion.identity;
                        var leaf = hinge.Find("Apartment Door Leaf");
                        if (leaf) leaf.SetParent(door, true);
                        var hardware = lever?.Find("Apartment Door Hardware");
                        if (hardware) hardware.SetParent(door, true);
                        Destroy(hinge.gameObject);
                    }
                    foreach (var part in moved) if (part) part.SetParent(stairSource.World.Root, false);
                    landingLight.intensity = entryLight;
                    if (landingMood)
                    {
                        landingMood.transform.SetParent(stairSource.transform, false);
                        landingMood.PostProcessVolume.priority = 4f;
                        landingMood.PostProcessVolume.weight = 1f;
                    }
                    else landingLight.transform.SetParent(stairSource.Atmosphere.transform, false);
                }
                stairSource.CameraFollow.SetOrbitInputEnabled(previousOrbit);
            }
            if (!committed && home)
            {
                if (room)
                {
                    if (hinge)
                    {
                        hinge.localRotation = Quaternion.identity;
                        if (lever) lever.localRotation = Quaternion.identity;
                        foreach (string name in ApartmentEntranceDoor.PartNames)
                        {
                            var part = hinge.Find(name) ?? lever?.Find(name);
                            if (part) part.SetParent(door, true);
                        }
                        Destroy(hinge.gameObject);
                    }
                    foreach (var part in moved) if (part) part.SetParent(home.Room, false);
                    if (threshold)
                    {
                        threshold.localPosition = thresholdPosition;
                        threshold.localScale = thresholdScale;
                    }
                    warmth.transform.SetParent(home.transform, false);
                    foreach (var light in warmth.PracticalLights) light.gameObject.SetActive(true);
                    warmth.PostProcessVolume.priority = 4f;
                }
                foreach (var part in hidden) if (part) part.SetActive(true);
                home.CameraFollow.SetOrbitInputEnabled(previousOrbit);
            }
            if (room) Destroy(room.gameObject);
        }
    }
}
