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
    internal sealed class ApartmentPassage : MonoBehaviour
    {
        private static readonly Quaternion IntoLanding = Quaternion.Euler(0, 90, 0);
        private const float Lens = 54f;
        private float approachSeconds;
        private const float OpenSeconds = 2.12f, CloseSeconds = 1.38f, LeaveSeconds = 1.72f;
        private enum Stride { Push, Close, Leave }
        private HomeInteriorRoot home;
        private StairwellInteriorRoot landing, stairSource;
        private HomeInteriorRoot flat;
        private bool inward;
        private Quaternion Basis => inward ? (Joined ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, -90, 0))
            : (Joined ? IntoLanding : Quaternion.identity);
        private Quaternion Map => inward ? Quaternion.Inverse(IntoLanding) : IntoLanding;
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController interaction;
        private PlayerCameraFollow follow;
        private Transform preparedRoom;
        private Light landingLight;
        private Transform gripPoint, reverseGrip, freeEdge;
        private Transform spine, chest, upperArm, wrist;
        private NpcHeroUpperBodyPose.Binding contactPose;
        private float orbit, wrap;
        private Transform leftBoot, rightBoot;
        private Pose leftRest, rightRest;
        private Vector3 travel, lateral;
        private Quaternion forward;
        private float startYaw;
        private Player3DCharacterPresentation hero;
        internal Transform SupportFoot { get; private set; }
        internal bool Closing { get; private set; }
        internal float GripError { get; private set; }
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
        private Transform[] moved;
        private IWalkableArea originalArea;
        private VillageWorkroomHandContacts hands;
        private HomeInteriorAtmosphere warmth;
        private float entryLight, mainLight;
        private bool sealedDoor, returning, ended, previousOrbit;
        private readonly List<GameObject> hidden = new();
        private AudioSource[] loops;
        private float[] volumes;

        internal StairwellLayoutPlan Layout { get; private set; }
        internal bool Framed => approach >= approachSeconds;
        internal float Swing { get; private set; }
        internal bool Joined => landing || flat;
        internal float Through => through;

        internal void Approach(HomeInteriorRoot source, StairwellInteriorRoot stairs)
        {
            home = source;
            stairSource = stairs;
            inward = stairs;
            door = inward ? stairs.World.ApartmentDoor : home.Room.Find("Home Entrance Door");
            sill = door.position;
            var camera = inward ? stairs.CameraFollow : home.CameraFollow;
            view = camera.Camera;
            previousOrbit = camera.OrbitInputEnabled;
            camera.SetOrbitInputEnabled(false);
            initial = new Pose(view.transform.position, view.transform.rotation);
            initialLens = view.fieldOfView;
            approachSeconds = Mathf.Max(.78f, Quaternion.Angle(initial.rotation, Basis * GripAngle) / 88f);
            loops = inward ? stairs.Soundscape.GetComponentsInChildren<AudioSource>() :
                new[] { home.Soundscape.RefrigeratorSource, home.Soundscape.BalconySource };
            volumes = new float[loops.Length];
            for (int i = 0; i < loops.Length; ++i)
                if (loops[i]) volumes[i] = loops[i].volume;
        }

        internal IEnumerator Prepare(Scene destination)
        {
            var stage = new GameObject("Pending " + destination.name);
            stage.SetActive(false);
            SceneManager.MoveGameObjectToScene(stage, destination);
            if (inward)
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
            dock = Map * (action.transform.position - sill);
            facing = Map * action.transform.rotation;
            // Keep the authored surfaces (including their live wear blocks),
            // not a copy of the apartment or a second render camera.
            var keep = new List<Transform>();
            if (inward)
            {
                foreach (Transform part in stairSource.World.Root)
                {
                    // The plaster and dado runs are merged meshes with real reveals.
                    if (part == door || part.name is "Apartment Landing" or "Stairwell Front Wall"
                        or "Walkup Limewash" or "Walkup Dado" or "Walkup Iron" or "Walkup Repair")
                        keep.Add(part);
                }
                moved = keep.ToArray();
                landingLight = stairSource.Atmosphere.PracticalLights[2];
                entryLight = landingLight.intensity;
                return;
            }
            foreach (Transform part in home.Room)
            {
                string id = part.name;
                // The turn back to the latch now looks through the opening.
                if (part == door || id is "Home Floor" or "Home Ceiling" or "Home Back Wall" or "Home Left Wall" ||
                    id.StartsWith("Home Entry ", StringComparison.Ordinal) ||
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
                // Clear both the walkup plaster and the opening's outer trim.
                sill = world.ApartmentDoor.position + Vector3.right * .16f;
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
            var rig = player.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            hero = (Player3DCharacterPresentation)player.Visual;
            leftBoot = rig.Anchors.LeftFoot;
            rightBoot = rig.Anchors.RightFoot;
            hands = new VillageWorkroomHandContacts(player.GameObject.transform, rig);
            contactPose = new NpcHeroUpperBodyPose.Binding(rig.ModelRoot);
            spine = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "spine");
            chest = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "chest");
            upperArm = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "upper_arm.R");
            wrist = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "hand.R");
            if (!interaction.BeginPositionedLoop(action.Definition, grip.ActionHipPosition, grip.ExitPose))
                throw new InvalidOperationException("Cannot resume apartment grip.");
            hand = 1f;
            room = new GameObject("Apartment threshold").transform;
            room.SetPositionAndRotation(sill - Map * oldSill, Map);
            foreach (var part in moved) part.SetParent(room, false);
            if (inward) OpenFromLanding();
            else OpenFromHome();
            Physics.SyncTransforms();
            Present();
        }

        private void OpenFromLanding()
        {
            landingLight.transform.SetParent(room, false);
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
                    barrier = part;
                    break;
                }
            }
            if (!barrier) throw new InvalidOperationException("Missing apartment wall.");
            barrier.gameObject.SetActive(false);
            world.ApartmentDoor.gameObject.SetActive(false);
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
        private Vector3 Exit => inward ? flat.Layout.PlayerSpawn :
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
            Vector3 spindle = inward ? Vector3.right : Vector3.forward;

            RetroAudio.PlayAt(RetroSfxId.Door, lever.position);
            float elapsed = 0f;
            bool pressed = false;
            while (interaction.IsActive)
            {
                elapsed += Step;
                float pressure = Ease(elapsed / .19f);
                lever.localRotation = Quaternion.AngleAxis(25f * pressure, spindle);
                pushIn = Ease(elapsed / .78f);
                if (!pressed && pressure >= 1f)
                {
                    pressed = true;
                    RetroAudio.PlayAt(RetroSfxId.DoorCreak, lever.position);
                    if (!interaction.RequestExit(.46f))
                        throw new InvalidOperationException("Cannot release apartment grip.");
                }
                // Take up only the play in the latch while the feet are planted.
                SetDoor(.022f * Ease((elapsed - .18f) / .26f));
                yield return null;
            }

            // Guide the near lever all the way out. Turn into the hinge as
            // the elbow folds, rounding the jamb before the last half-step.
            leftRest = RestPose(leftBoot);
            rightRest = RestPose(rightBoot);
            for (float time = 0f; time < OpenSeconds;)
            {
                float dt = Step;
                time += dt;
                pushIn = Ease((elapsed + time) / .78f);
                float u = Mathf.Clamp01(time / OpenSeconds);
                float t = Ease(u);
                // Ease the swing to rest before the fingers round the edge.
                float swing = t / .70f;
                if (swing > .8f)
                {
                    float left = Mathf.Max(0f, 1.2f - swing);
                    swing = 1f - left * left / .8f;
                }
                SetDoor(Mathf.Lerp(.022f, 1f, swing));
                Guide(Stride.Push, u, 8, dt);
                lever.localRotation = Quaternion.AngleAxis(25f * (1f - Ease(t / .34f)), spindle);
                through = t;
                wrap = Ease((t - .84f) / .16f);
                orbit = Ease((u - .29f) / .71f);
                yield return null;
            }

            // Hook the latch edge, then press the other handle home. The
            // shoulder follows the tip's arc to stay within a bent arm's reach.
            Closing = true;
            RetroAudio.PlayAt(RetroSfxId.DoorCreak, freeEdge.position);
            for (float time = 0f; time < CloseSeconds;)
            {
                float dt = Step;
                time += dt;
                float u = Mathf.Clamp01(time / CloseSeconds);
                float t = Ease(u);
                Guide(Stride.Close, u, 5, dt);
                wrap = 1f + Ease((t - .17f) / .30f);
                SetDoor(1f - t);
                yield return null;
            }
            RetroAudio.PlayAt(RetroSfxId.Door, reverseGrip.position);

            // Release only against the stop. Turn the camera with the body
            // so the temporary threshold is behind the eye before sealing.
            for (float time = 0f; time < LeaveSeconds;)
            {
                float dt = Step;
                time += dt;
                hand = 1f - Ease(time / .32f);
                float u = Mathf.Clamp01(time / LeaveSeconds);
                orbit = 1f - Ease(u);
                Guide(Stride.Leave, u, 7, dt);
                yield return null;
            }
            SupportFoot = null;
            motor.CancelInteractionPoseMove();
            Quaternion lastAngle = view.transform.rotation;
            Seal();
            if (landing && landing.FixedCamera) landing.FixedCamera.RefreshSelection(true);
            else follow.Snap();
            returning = true;
            float blendSeconds = Mathf.Max(.72f, Quaternion.Angle(lastAngle, view.transform.rotation) / 88f);
            for (float time = 0f; time < blendSeconds;)
            {
                time += Step;
                release = Ease(time / blendSeconds);
                yield return null;
            }
            if (!inward && Layout.IsCorrupted)
            {
                while (!motor.MoveTowardsInteractionPose(motor.transform.position, Quaternion.identity, Step))
                    yield return null;
            }
        }

        private float Side => inward ? -1f : 1f;

        private Pose RestPose(Transform foot)
        {
            Transform root = player.Motor.transform;
            Quaternion inverse = Quaternion.Inverse(root.rotation);
            return new Pose(inverse * (foot.position - root.position), inverse * foot.rotation);
        }

        // Sample the same path for the capsule and for a future heel strike.
        // Turning starts while the weight is still on the approaching step.
        private Pose Path(Stride stride, float u)
        {
            float t = Ease(u);
            float turnDepth = inward ? 1.69f : 1.59f;
            Vector3 position;
            float yaw;
            if (stride == Stride.Push)
            {
                float x = Mathf.Lerp(Vector3.Dot(dock, lateral), .15f, Ease(t / .28f))
                    - .23f * Ease((t - .53f) / .47f);
                position = sill + travel * Mathf.Lerp(Vector3.Dot(dock, travel), turnDepth, t) + lateral * x;
                yaw = startYaw * (1f - Ease(u / .4f)) + Side * 143f * Ease((u - .54f) / .46f);
            }
            else if (stride == Stride.Close)
            {
                float depth = Mathf.Lerp(.59f, turnDepth, Mathf.Cos(t * Mathf.PI * .5f));
                position = sill + travel * depth + lateral * Mathf.Lerp(-.08f, .22f, t);
                yaw = Side * Mathf.Lerp(143f, 188f, t);
            }
            else
            {
                // Back off the handle, pivot over the stance foot, then
                // stride away once the knees face the line of travel.
                float away = .16f * Ease(u / .28f) + .84f * Ease((u - .5f) / .5f);
                position = Vector3.Lerp(sill + travel * .59f + lateral * .22f, Exit, away);
                yaw = Side * 188f * (1f - Ease(u / .84f));
            }
            position.y = sill.y + PlayerFactory.GroundedRootOffset;
            return new Pose(position, Quaternion.AngleAxis(yaw, Vector3.up) * forward);
        }

        private Pose Footprint(Stride stride, int contact, int count, Pose rest)
        {
            // Plant under the middle of the support interval. Gather both
            // feet at the end so the next turn starts on the same marks.
            float u = contact <= 0 ? 0f : contact >= count - 1 ? 1f : (contact + .5f) / count;
            Pose root = Path(stride, u);
            // Widen the stance through the side step so the passing boot
            // clears the other ankle. Both sides of the turn share the mark.
            float across = Vector3.Dot(root.rotation * Vector3.right, travel);
            float width = .09f * across * across * Ease((Vector3.Dot(root.position - sill, travel) - .1f) / .57f);
            Vector3 offset = rest.position + Vector3.right * (Mathf.Sign(rest.position.x) * width);
            return new Pose(root.position + root.rotation * offset, root.rotation * rest.rotation);
        }

        private void Guide(Stride stride, float u, int count, float dt)
        {
            Pose root = Path(stride, u);
            var motor = player.Motor;
            motor.StepWithDoor(root.position, root.rotation, dt);
            Vector3 error = root.position - motor.transform.position;
            error.y = 0f;
            if (motor.InteractionPoseMoveStalled || error.sqrMagnitude > .05f * .05f)
                throw new InvalidOperationException("Obstructed apartment sill at " + motor.transform.position);

            float phase = u * count;
            int step = Mathf.Min(count - 1, (int)phase);
            bool leftDown = (step % 2 == 0) == (inward ^ (stride == Stride.Leave));
            Pose support = Footprint(stride, step, count, leftDown ? leftRest : rightRest);
            Pose rest = leftDown ? rightRest : leftRest;
            Pose from = Footprint(stride, step - 1, count, rest);
            Pose to = Footprint(stride, step + 1, count, rest);
            float swing = Ease((phase - step - .06f) / .88f);
            float lift = Mathf.Sin(Mathf.PI * swing);
            Vector3 clearance = Vector3.up * .082f + motor.transform.right * (leftDown ? .060f : -.060f);
            var foot = new Pose(Vector3.Lerp(from.position, to.position, swing) + clearance * lift,
                Quaternion.Slerp(from.rotation, to.rotation, swing));
            SupportFoot = leftDown ? leftBoot : rightBoot;
            hero.Layer.GuideFeet(leftDown ? support : foot, leftDown ? foot : support);
        }

        private void SetDoor(float open)
        {
            Swing = open;
            hinge.localRotation = Quaternion.Euler(0f, (inward ? -90f : 88f) * open, 0f);
        }

        private void LateUpdate()
        {
            if (ended || !view) return;
            if (!Joined)
            {
                approach = Mathf.Min(approachSeconds, approach + Step);
                for (int i = 0; i < loops.Length; ++i)
                    if (loops[i]) loops[i].volume = volumes[i] * (1f - Ease(approach / approachSeconds));
                if (Framed && hidden.Count == 0 && home)
                {
                    Hide(home.ExteriorView);
                    Hide(home.Balcony);
                }
            }
            RefreshHandContact();
            Present();
        }

        // Batch captures run between the graph sample and LateUpdate.
        // Reuse the contact pass without advancing the stride or camera.
        internal void RefreshHandContact()
        {
            contactPose?.Restore();
            if (hand > 0f && lever) PresentGrip();
        }

        private void PresentGrip()
        {
            VillageWorkroomHandContacts.RefreshPresentation(player, interaction);
            contactPose.Capture();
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

            // Let the chest lead the wrist. The imported grip is offset from
            // the wrist, so turn the hand into the push before solving the arm.
            Transform actor = player.Motor.transform;
            Vector3 reach = Vector3.ProjectOnPlane(target - actor.position, Vector3.up);
            float twist = Mathf.DeltaAngle(28f, Vector3.SignedAngle(actor.forward, reach, Vector3.up));
            twist = Mathf.Clamp(twist, -55f, 55f) * hand;
            spine.rotation = Quaternion.AngleAxis(twist * .55f, Vector3.up) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(twist * .45f, Vector3.up) * chest.rotation;
            Vector3 delta = target - upperArm.position;
            float lean = Mathf.Clamp((delta.magnitude - .59f) * 153f, 0f, 32f);
            Vector3 bend = Vector3.Cross(upperArm.position - spine.position, delta);
            spine.rotation = Quaternion.AngleAxis(lean * hand, bend) * spine.rotation;
            Quaternion align = Quaternion.FromToRotation(hands.RightGrip.position - wrist.position,
                target - upperArm.position);
            wrist.rotation = Quaternion.Slerp(Quaternion.identity, align, hand) * wrist.rotation;
            hands.Apply(target, null, hand);
            GripError = Vector3.Distance(hands.RightGrip.position, target);
            contactPose.IncludeContactCorrections();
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
            float side = Side;
            Vector3 eye = new Vector3(inward ? -.61f : -.32f, 1.64f, 1.83f);
            Vector3 offset;
            Quaternion angle = GripAngle;
            Quaternion rotation;
            float lens = Lens;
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
                float limit = !inward && Layout.IsCorrupted ? .56f : .77f;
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
                lens = Mathf.Lerp(Lens, 53f + 11f * orbit, pushIn);
                if (landingLight) landingLight.intensity = entryLight * (1f - through);
                if (warmth)
                {
                    float mix = 1f - through;
                    warmth.EntryDoorLight.intensity = entryLight * mix;
                    warmth.MainLight.intensity = mainLight * mix;
                    warmth.PostProcessVolume.weight = mix;
                }
            }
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

        private void Seal()
        {
            if (sealedDoor) return;
            sealedDoor = true;
            if (room) room.gameObject.SetActive(false);
            if (world?.ApartmentDoor) world.ApartmentDoor.gameObject.SetActive(true);
            if (barrier) barrier.gameObject.SetActive(true);
            if (inward)
                foreach (var part in hidden) if (part) part.SetActive(true);
            if (Joined && originalArea != null)
                player.Motor.ExchangeWalkableArea(originalArea);
            Physics.SyncTransforms();
        }

        internal void Release(bool committed)
        {
            if (ended) return;
            ended = true;
            if (Joined)
            {
                contactPose?.Restore();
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
                    landingLight.transform.SetParent(stairSource.Atmosphere.transform, false);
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
                    warmth.transform.SetParent(home.transform, false);
                    foreach (var light in warmth.PracticalLights) light.gameObject.SetActive(true);
                    warmth.PostProcessVolume.priority = 4f;
                }
                foreach (var part in hidden) if (part) part.SetActive(true);
                home.CameraFollow.SetOrbitInputEnabled(previousOrbit);
            }
            if (!committed && loops != null)
                for (int i = 0; i < loops.Length; ++i) if (loops[i]) loops[i].volume = volumes[i];
            if (room) Destroy(room.gameObject);
        }
    }
}
