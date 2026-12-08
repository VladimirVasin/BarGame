using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    internal enum OpeningDreamPhase { Cabin, Street, Threshold, Fall, Contact }

    /// <summary>The dream is staged directly above the occupied mattress. The sleeper stays on the real mattress.</summary>
    internal sealed partial class OpeningNightmareStage : IDisposable
    {
        private const int DreamLayer = 27;
        private const int DreamMask = 1 << DreamLayer;
        private const float StreetStart = -88f, WorkshopZ = -46.14f;
        private static readonly Color OutsideAir = new(.28f, .31f, .30f);
        private static readonly Color ShaftDark = new(.025f, .029f, .028f);
        internal const float ContactFov = 52f;
        private static OpeningNightmareStage active;
        private readonly HomeInteriorRoot home;
        private readonly ContextualCameraDirector director;
        private readonly Camera camera;
        private readonly Player3DBoneAnchors anchors;
        private readonly float originalFar;
        private readonly int originalMask;
        private readonly CameraClearFlags originalClear;
        private readonly Color originalBackground;
        private Transform set, car, returnCar, rail, leaf, lever;
        private AudioSource bell;
        private AudioSource cable;
        private AudioClip cableClip;
        private Light thresholdLight;
        private AudioLowPassFilter muffler;
        private float elapsed, streetZ = StreetStart, yaw, pitch, stride;
        private float yawRemaining, targetPitch;
        private const float AlightStart = 12f, AlightDuration = 4.5f;
        private Vector4 fold;
        private Quaternion doorStartRotation;
        private Vector3 doorStartPosition, doorStartGrip;
        private bool prompting, paused, disposed, bellStarted;
        private readonly Func<bool> openDoor;
        internal OpeningDreamPhase Phase { get; private set; }
        internal float StreetDistance => streetZ - StreetStart;
        internal Pose ContactPose { get; private set; }
        internal Vector3 ContactFocus { get; private set; }
        internal Vector3 DoorHandle => lever.TransformPoint(new Vector3(.08f, 0, -.052f));
        internal float AlarmProximity { get; private set; }
        internal AudioSource DreamAlarm => bell;

        internal OpeningNightmareStage(HomeInteriorRoot home, ContextualCameraDirector director,
            Player3DBoneAnchors anchors)
        {
            this.home = home;
            this.director = director;
            this.anchors = anchors;
            camera = home.CameraFollow.Camera;
            originalMask = camera.cullingMask;
            originalFar = camera.farClipPlane;
            originalClear = camera.clearFlags;
            originalBackground = camera.backgroundColor;
            openDoor = TryOpenDoor;
        }

        internal static bool TryGetFold(Camera view, out Vector4 parameters)
        {
            parameters = active != null && active.camera == view ? active.fold : Vector4.zero;
            return parameters.w > 0f;
        }

        internal static void GetSkyFrame(Camera view, out Matrix4x4 worldToVillage, out Vector4 eye)
        {
            var stage = active;
            worldToVillage = stage.set.worldToLocalMatrix;
            Vector3 position = worldToVillage.MultiplyPoint3x4(view.transform.position);
            eye = new Vector4(position.x, position.y, position.z, 1f - Ramp(stage.FallDistance, 1, 6));
        }

        internal bool Begin()
        {
            var manifest = JsonUtility.FromJson<DreamManifest>(Resources.Load<TextAsset>("Home/OpeningNightmare3D").text);
            layout = manifest.shaft;
            line = manifest.cableway;
            set = new GameObject("Opening nightmare village").transform;
            set.SetParent(home.transform, false);
            Vector3 hip = home.Room.TransformPoint(home.BedInteractionPlan.ActionHipPosition);
            set.rotation = home.Room.rotation;
            set.position = hip + Vector3.up * layout.depth - set.forward * 1.6f;
            car = Pivot(set, "Arriving cabin", Vector3.zero);
            rail = Pivot(car, "Safety rail hinge", new Vector3(-.94f, 1.04f, .48f));
            leaf = Pivot(set, "Mother's door hinge", new Vector3(-.56f, 0, -.37f));
            lever = Pivot(leaf, "Latch spindle", new Vector3(.86f, 1f, -.055f));

            printTemplate = Pivot(set, "Boot tread", Vector3.zero);
            CreateShaftPivots();
            CreateLinePivots();
            GameObject model = Object.Instantiate(Resources.Load<GameObject>("Home/OpeningNightmare3D"), set, false);
            foreach (MeshRenderer part in model.GetComponentsInChildren<MeshRenderer>())
            {
                string[] role = part.name.Split('_');
                Transform owner = role[0] switch { "Print" => printTemplate, "Cabin" => car, "Rail" => rail, "Leaf" => leaf, "Lever" => lever, _ => LinePartOwner(role[0]) };
                // The mesh contains original metre coordinates. Retain the import unit factor
                // when attaching it to its moving pivot, then offset by that pivot's authored origin.
                Vector3 pivotOffset = owner.position - set.position;
                part.transform.SetParent(owner, true);
                part.transform.position += pivotOffset;
                Surface(part, role[1]);
                if (role[0] is "Fence" or "Yard" or "Shaft" or "Cabin" or "WindowSkirt" or "Rail" or "Line" ||
                    (role[0] == "Street" && role[1] != "Needles"))
                    part.gameObject.AddComponent<MeshCollider>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
            }
            DressShaft();
            returnCar = Object.Instantiate(car, set, false);
            AssembleCableway();
            var houses = VillageExpansionAssetProvider.LoadOrThrow();
            for (int i = 0; i < 12; i++)
            {
                float side = (i % 2 == 0) ? -1f : 1f;
                // The recessed porch gives the western workshop its walk-through yard.
                float setback = i == 4 ? 2.35f : 0;
                Vector3 position = set.TransformPoint(new Vector3(side * (7.2f + .18f*i + setback), -.1f,
                    -81f + (i / 2) * 14.4f + (side > 0 ? 3.1f : 0f)));
                string kind = i % 3 == 0 ? "AbandonedHouseA" : i % 3 == 1 ? "WornHouseB" : "WornHouseA";
                houses.Create(kind, kind, set, position, set.rotation * Quaternion.Euler(0, -side * 88 + i * 2, 0),
                    includeCollision: true);
            }
            UpperCablewayCanopyAssetProvider.Create(set, new Vector2(9, 6.2f)).transform.localPosition =
                new Vector3(0, 0, -92.3f);
            foreach (Transform node in set.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = DreamLayer;
            LightAt("Station work light", new Vector3(-1.5f, 3.1f, -92), new Color(.79f,.84f,.80f), 14f, 3f);
            LightAt("Snow light under the station eave",new Vector3(1.82f,2.4f,-87.9f),
                new Color(.68f,.77f,.82f),8f,2.2f);
            LightAt("Cold light in the service passage",new Vector3(5.1f,3.3f,-62),
                new Color(.62f,.73f,.78f),13f,4.2f);
            LightAt("Light under the yard eave",new Vector3(-4.4f,2.7f,-39.3f),
                new Color(.77f,.69f,.56f),10f,3.4f);
            LightAt("Workshop light", new Vector3(-3.3f, 2.6f, WorkshopZ-1), new Color(.89f,.76f,.54f), 10f, 4f);
            LightAt("Mother's window", new Vector3(.5f, 2.4f, -1.7f), new Color(1f,.70f,.38f), 11f, 3.5f);
            LightAt("Corridor reflected light", new Vector3(0, -4, 1.9f), new Color(.43f,.51f,.50f), 8f, 1.5f);
            thresholdLight = LightAt("Light through the open door", new Vector3(-.22f, 1.82f, .30f),
                new Color(1f, .72f, .40f), 12f, 0f);
            thresholdLight.type = LightType.Spot;
            thresholdLight.spotAngle = 24;
            thresholdLight.innerSpotAngle = 12;
            thresholdLight.enabled = false;

            BuildStreet();
            CreateBody();

            Transform emitter = Pivot(set, "Alarm beyond threshold", new Vector3(0, 1, -.5f));
            bell = emitter.gameObject.AddComponent<AudioSource>();
            bell.clip = home.AlarmClock.ActiveClip;
            bell.loop = true;
            bell.playOnAwake = false;
            bell.dopplerLevel = 0f;
            bell.spatialBlend = 1f;
            bell.rolloffMode = AudioRolloffMode.Linear;
            bell.minDistance = 2;
            bell.maxDistance = 24;
            GameAudioMixer.Route(bell, GameAudioGroup.SfxGameplay);
            muffler = emitter.gameObject.AddComponent<AudioLowPassFilter>();
            ApplyAlarm(0);
            cable = Pivot(car, "Cable roller", new Vector3(0, 2.7f, 0)).gameObject.AddComponent<AudioSource>();
            cableClip = AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.StationCableMetal, 0);
            cable.clip = cableClip;
            cable.loop = true;
            cable.playOnAwake = false;
            cable.spatialBlend = 1;
            cable.dopplerLevel = 0;
            GameAudioMixer.Route(cable, GameAudioGroup.SfxGameplay);
            cable.Play();
            camera.cullingMask = DreamMask | BodyMask;
            camera.farClipPlane = Mathf.Max(originalFar,layout.depth+30);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = OutsideAir;
            GameCursor.Capture(this, CursorLockMode.Locked, false);
            active = this;
            Pose entry = CabinPose(0);
            BuildDreamSnow(entry.position);
            Physics.SyncTransforms();
            Vector3 focus = entry.position + entry.rotation * Vector3.forward * .42f;
            if (!director.BeginAuthored(home.CameraFollow, anchors.Head, home.Player.GameObject.transform,
                    entry, 65, focus, .01f, HomeSleepController.CameraReturnSeconds, true, .025f)) return false;
            try { Advance(0); }
            catch { director.RestoreImmediate(); throw; }
            return true;
        }

        private static Transform Pivot(Transform parent, string name, Vector3 position)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = position;
            return pivot;
        }

        private Light LightAt(string name, Vector3 p, Color color, float range, float intensity)
        {
            Light light = Pivot(set, name, p).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.cullingMask = DreamMask | BodyMask;
            light.shadows = LightShadows.None;
            return light;
        }

        private static void Surface(Renderer part, string finish)
        {
            if (finish == "Glass")
            {
                part.sharedMaterial = CityNightResources.EmissiveMaterial;
                var properties = new MaterialPropertyBlock();
                Color glow = new(.95f,.71f,.44f);
                properties.SetColor("_BaseColor",glow);
                properties.SetColor("_Color",glow);
                part.SetPropertyBlock(properties);
                return;
            }
            if (finish == "Coat" || finish == "Seam" || finish == "Shadow")
            {
                Color cloth = finish switch
                {
                    "Coat" => new Color(.58f,.55f,.44f),
                    "Seam" => new Color(.67f,.63f,.51f),
                    _ => new Color(.12f,.13f,.12f)
                };
                VillageSurfaceAppearance.ApplyFamily(part,"Cloth",cloth,new Vector4(1,1,0,0));
                return;
            }
            if (finish == "Liquor" || finish == "Wet")
            {
                part.sharedMaterial = BarDrinkServiceResources.LiquidMaterial;
                var props = new MaterialPropertyBlock();
                Color color = finish == "Wet" ? new Color(.21f,.105f,.045f,.82f) : new Color(.91f,.65f,.35f,.78f);
                props.SetColor("_BaseColor",color);
                props.SetColor("_Color",color);
                part.SetPropertyBlock(props);
                return;
            }
            var (kind, tint) = finish switch
            {
                "Track" => (MountainRoadSurfaceKind.WindSnow, new Color(.38f,.43f,.42f)),
                "Snow" => (MountainRoadSurfaceKind.WindSnow, new Color(.65f,.70f,.68f)),
                "Wood" => (MountainRoadSurfaceKind.Timber, new Color(.34f,.26f,.20f)),
                "Worn" => (MountainRoadSurfaceKind.Timber, new Color(.50f,.38f,.26f)),
                "ClockIron" => (MountainRoadSurfaceKind.PaintedMetal, new Color(.095f,.087f,.077f)),
                "Oxide" => (MountainRoadSurfaceKind.PaintedMetal, new Color(.43f,.105f,.073f)),
                "Bare" => (MountainRoadSurfaceKind.RustedIron, new Color(.66f,.63f,.54f)),
                "Lime" => (MountainRoadSurfaceKind.Masonry, new Color(.65f,.62f,.52f)),
                "Stone" => (MountainRoadSurfaceKind.LayeredStone, new Color(.33f,.35f,.33f)),
                "Needles" => (MountainRoadSurfaceKind.ConiferNeedles, new Color(.15f,.23f,.21f)),
                "Plaster" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.24f,.27f,.24f)),
                "Enamel" => (MountainRoadSurfaceKind.PaleEnamel, new Color(.68f,.69f,.58f)),
                "Skin" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.76f,.67f,.54f)),
                _ => (MountainRoadSurfaceKind.PaintedMetal, new Color(.25f,.30f,.29f))
            };
            VillageSurfaceAppearance.ApplyCombined(part, kind, tint);
        }

        private Pose CabinPose(float t)
        {
            float dock = Mathf.SmoothStep(0, 1, t / .78f);
            float kick = PositionCars(dock);
            rail.localRotation = Quaternion.Euler(0, 0, 85 * Mathf.SmoothStep(0,1,(t-.7f)/.18f));
            float exit = Mathf.SmoothStep(0,1,(t-.80f)/.20f);
            Vector3 eye = Vector3.Lerp(car.TransformPoint(new Vector3(0,1.29f,-.14f)),
                set.TransformPoint(new Vector3(0,1.60f,StreetStart)), exit);
            float gap = returnCar.localPosition.z - car.localPosition.z;
            float glance = (1-Ramp(gap,9,21)) * Ramp(gap,-10,-1);
            Vector3 subject = set.InverseTransformDirection(party.FaceCentre - eye);
            float glanceYaw = Mathf.Clamp(Mathf.Atan2(subject.x, subject.z) * Mathf.Rad2Deg,-82,0);
            float glancePitch = -Mathf.Atan2(subject.y,new Vector2(subject.x,subject.z).magnitude)*Mathf.Rad2Deg;
            return new Pose(eye, set.rotation * Quaternion.Euler(pitch + Mathf.Lerp((1-dock)*5f,glancePitch,glance),
                yaw + glance*glanceYaw, Mathf.Sin(dock*Mathf.PI*3f)*(1-dock)*2.5f + kick*2.4f));
        }

        private void ApplyAlarm(float proximity)
        {
            AlarmProximity = Mathf.Clamp01(proximity);
            float p = AlarmProximity;
            muffler.cutoffFrequency = Mathf.Lerp(420f, 6800f, p*p);
            bell.volume = .76f * p;
            if (p > 0 && !bellStarted)
            {
                bellStarted = true;
                bell.Play();
            }
            bell.pitch = Mathf.Lerp(.54f, 1f, p);
        }

        internal void Advance(float dt)
        {
            if (Phase == OpeningDreamPhase.Contact) return;
            bool navigable = Phase == OpeningDreamPhase.Cabin || Phase == OpeningDreamPhase.Street;
            if ((navigable || Phase == OpeningDreamPhase.Fall) && GameCursor.ApplicationFocused && GameInput.CanRead(GameInputContext.Contextual))
            {
                Vector2 delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
                yawRemaining += .10f * delta.x;
                targetPitch = Mathf.Clamp(targetPitch - .10f * delta.y, navigable ? -85f : -88f, navigable ? 85f : 86f);
                float follow = Phase == OpeningDreamPhase.Street ? 1f : 1-Mathf.Exp(-dt/.12f);
                float turn = yawRemaining*follow;
                yaw = Mathf.Repeat(yaw + turn + 180f,360f)-180f;
                yawRemaining -= turn;
                pitch = Mathf.Lerp(pitch,targetPitch,follow);
            }
            else { yawRemaining = 0; targetPitch = pitch; }
            armReach = 0;
            elapsed += dt;
            Pose pose;
            Vector3 grip;
            float lens = 65, strength = .30f, drop = 0, envelope = 1;
            if (Phase == OpeningDreamPhase.Cabin)
            {
                float t = .8f*Mathf.Clamp01(elapsed/AlightStart) +
                          .2f*Mathf.Clamp01((elapsed-AlightStart)/AlightDuration);
                pose = CabinPose(t);
                // The cable posts pass normally, but the destination holds its apparent size.
                float dockRatio = Mathf.Min(1f, 91f / -car.localPosition.z);
                lens = 2f * Mathf.Atan(Mathf.Tan(65f * .5f * Mathf.Deg2Rad) * dockRatio) * Mathf.Rad2Deg;
                Vector3 railContact = rail.TransformPoint(new Vector3(1.14f, .025f, 0));
                armReach = 1-Ramp(t,.65f,.77f);
                grip = Vector3.Lerp(railContact, RestGrip(pose), Mathf.SmoothStep(0,1,(t-.65f)/.12f));
                cable.volume = .85f * (1 - Mathf.SmoothStep(0, 1, (t-.50f)/.30f));
                if (t == 1) { party.EndPass(); cable.Stop(); Phase = OpeningDreamPhase.Street; bodyYaw = yaw; elapsed = 0; }
            }
            else if (Phase == OpeningDreamPhase.Street)
            {
                pose = WalkStreet(dt);
                grip = RestGrip(pose);
                float distance = DoorDistance(pose, out bool clear);
                ApplyAlarm((1-Ramp(distance,1.4f,18.5f))*(clear ? 1f : .15f));
                strength = .34f + .65f*Mathf.InverseLerp(StreetStart,0,streetZ);
                bool reached = clear && distance < 1.65f &&
                    Vector3.Angle(pose.rotation*Vector3.forward,DoorHandle-pose.position)<59f;
                if (reached && !prompting)
                    prompting = home.InteractionPrompt.TryHoldPage(set.gameObject, "interaction.lodge_door.open",
                        null, null, openDoor, compact: true, requiresRunningGameTime: false);
                else if (!reached && prompting) ReleaseDoorPrompt();
                if (reached && GameInput.WasPressed(GameInputAction.Interact, GameInputContext.Contextual))
                    TryOpenDoor();
            }
            else if (Phase == OpeningDreamPhase.Threshold)
            {
                const float thresholdSeconds = 5.8f;
                float t = Mathf.Clamp01(elapsed / thresholdSeconds);
                float grasp = Mathf.SmoothStep(0,1,t/.23f);
                float latch = Mathf.SmoothStep(0,1,(t-.23f)/.10f);
                float slip = Mathf.SmoothStep(0,1,(t-.76f)/.15f);
                lever.localRotation = Quaternion.Euler(0,0,-22f*latch*(1-slip));
                if (t >= .33f && (elapsed-dt) / thresholdSeconds < .33f)
                    home.Audio.TryPlay(RetroSfxId.BoothUnlatch, DoorHandle, .45f);
                float turn = Mathf.SmoothStep(0,1,(t-.33f)/.40f);
                if (turn > 0 && !shaft.gameObject.activeSelf) shaft.gameObject.SetActive(true);
                leaf.localRotation = Quaternion.Euler(0, -87f * turn, 0);
                if (turn > 0)
                {
                    thresholdLight.enabled = true;
                    thresholdLight.intensity = turn * 7f;
                    thresholdLight.transform.localRotation = Quaternion.Euler(8f + 59f*turn, 14f*(1-turn), 0);
                }
                Vector3 end = set.TransformPoint(new Vector3(0,1.53f,1.52f));
                Quaternion reachFacing = set.rotation*Quaternion.Euler(0,-42f*turn,0);
                Vector3 close = DoorHandle + set.up*.42f - reachFacing*new Vector3(.15f,0,.30f);
                Vector3 eye = Vector3.Lerp(doorStartPosition,close,grasp);
                eye = Vector3.Lerp(eye, end, Mathf.SmoothStep(0,1,(t-.76f)/.24f));
                Quaternion look = Quaternion.Slerp(reachFacing*Quaternion.Euler(25f+12f*turn,0,-4f*turn),
                    set.rotation*Quaternion.Euler(48,0,-5),slip);
                pose = new Pose(eye, Quaternion.Slerp(doorStartRotation, look, grasp));
                Vector3 handle = DoorHandle;
                grip = Vector3.Lerp(Vector3.Lerp(doorStartGrip, handle, grasp), RestGrip(pose), slip);
                armReach = grasp*(1-slip);
                drop = .46f * turn;
                lens = 65f - 8f*grasp*(1-turn);
                strength = 1;
                if (t == 1)
                {
                    shaft.gameObject.SetActive(true);
                    body.gameObject.SetActive(false);
                    snowField.gameObject.SetActive(false);
                    Phase = OpeningDreamPhase.Fall;
                    yaw = pitch = targetPitch = yawRemaining = elapsed = 0;
                }
            }
            else
            {
                pose = FlyShaft(dt, out grip, out lens, out drop, out envelope);
                strength = envelope;
            }
            if (Phase < OpeningDreamPhase.Fall)
            {
                SetBodyPose(pose,grip);
                PositionDreamSnow(pose.position);
            }
            fold = new Vector4(strength, streetZ - WorkshopZ, drop, envelope);
            float focusDistance = 2.4f;
            if (FallDistance > layout.inspection)
                focusDistance = Mathf.Lerp(focusDistance,Vector3.Distance(pose.position,ContactFocus),BedsideBlend(DistanceToBed));
            director.SetAuthoredShot(pose,lens,pose.position + pose.rotation*Vector3.forward*focusDistance,
                cut:true,nearClipPlane:.025f,opticalScale:.3f);
        }

        private static Vector3 RestGrip(Pose eye) => eye.position + eye.rotation * new Vector3(.255f,-.29f,.45f);

        internal bool TryOpenDoor()
        {
            if (!prompting || Phase != OpeningDreamPhase.Street || !GameInput.CanRead(GameInputContext.Contextual))
                return false;
            doorStartPosition = director.CurrentShotPose.position;
            doorStartRotation = director.CurrentShotPose.rotation;
            doorStartGrip = DreamGrip;
            walker.enabled = false;
            ReleaseDoorPrompt();
            Phase = OpeningDreamPhase.Threshold;
            elapsed = 0;
            return true;
        }

        private void ReleaseDoorPrompt()
        {
            if (set != null && home != null) home.InteractionPrompt?.ReleaseHeldPage(set.gameObject);
            prompting = false;
        }

        internal void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            if (snowField != null && snowField.isActiveAndEnabled)
            {
                if (value) snowField.Particles.Pause();
                else snowField.Particles.Play();
            }
            party?.SetPaused(value);
            PauseCue(rollerKnock,value);
            PauseCue(benchSound,value);
            PauseCue(gateSound,value);
            PauseCue(weightSound,value);
            PauseCue(doorSound,value);
            PauseCue(impactSpring,value);
            if (value)
            {
                bell.Pause();
                if (Phase == OpeningDreamPhase.Cabin) cable.Pause();
                GameCursor.Release(this);
            }
            else
            {
                bell.UnPause();
                if (Phase == OpeningDreamPhase.Cabin) cable.UnPause();
                GameCursor.Capture(this, CursorLockMode.Locked, false);
            }
        }

        internal void HandOffRing()
        {
            int sample = bell.timeSamples;
            home.AlarmClock.StartRinging();
            home.AlarmClock.Source.timeSamples = sample;
            bell.Stop();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (active == this) active = null;
            GameCursor.Release(this);
            if (prompting) ReleaseDoorPrompt();
            if (camera != null)
            {
                camera.cullingMask = originalMask;
                camera.farClipPlane = originalFar;
                camera.clearFlags = originalClear;
                camera.backgroundColor = originalBackground;
            }
            RestoreCeiling();
            hiddenHead?.Restore();
            if (set != null) { set.gameObject.SetActive(false); Object.Destroy(set.gameObject); }
            if (cableClip != null) Object.Destroy(cableClip);
        }
    }
}
