using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    internal enum OpeningDreamPhase { Cabin, Street, Threshold, Fall, Contact }

    /// <summary>The dream is staged directly above the occupied mattress. Only its eye and arm travel.</summary>
    internal sealed class OpeningNightmareStage : IDisposable
    {
        private const int DreamLayer = 27;
        private const int DreamMask = 1 << DreamLayer;
        private const float StreetStart = -30f, DoorStop = -1.53f;
        private static readonly Color OutsideAir = new(.28f, .31f, .30f);
        private static readonly Color ShaftDark = new(.025f, .029f, .028f);
        internal const float ContactFov = 52f;
        private static OpeningNightmareStage active;
        private readonly HomeInteriorRoot home;
        private readonly ContextualCameraDirector director;
        private readonly Camera camera;
        private readonly Player3DBoneAnchors anchors;
        private readonly List<(GameObject item, int layer)> borrowed = new();
        private readonly int originalMask;
        private readonly CameraClearFlags originalClear;
        private readonly Color originalBackground;
        private Transform set, car, returnCar, rail, leaf, wrist;
        private Player3DFirstPersonSubset arm;
        private AudioSource bell;
        private AudioLowPassFilter muffler;
        private float elapsed, streetZ = StreetStart, yaw, pitch, stride, trailingStride;
        private Vector4 fold;
        private Quaternion doorStartRotation;
        private Vector3 doorStartPosition, doorStartGrip;
        private bool prompting, paused, disposed;
        private readonly Func<bool> openDoor;
        internal OpeningDreamPhase Phase { get; private set; }
        internal float StreetDistance => streetZ - StreetStart;
        internal int ArmLevel => arm.Registry.GetComponent<PlayerCorruptionAppearance>().AppliedLevel;
        internal Pose ContactPose { get; private set; }
        internal Vector3 ContactFocus { get; private set; }
        internal Vector3 DreamGrip => arm.SourceGrip.position;
        internal Vector3 DoorHandle => leaf.TransformPoint(new Vector3(.94f, 1, -.11f));
        internal float AlarmProximity { get; private set; }

        internal OpeningNightmareStage(HomeInteriorRoot home, ContextualCameraDirector director,
            Player3DBoneAnchors anchors)
        {
            this.home = home;
            this.director = director;
            this.anchors = anchors;
            camera = home.CameraFollow.Camera;
            originalMask = camera.cullingMask;
            originalClear = camera.clearFlags;
            originalBackground = camera.backgroundColor;
            openDoor = TryOpenDoor;
        }

        internal static bool TryGetFold(Camera view, out Vector4 parameters)
        {
            parameters = active != null && active.camera == view ? active.fold : Vector4.zero;
            return parameters.w > 0f;
        }

        internal bool Begin()
        {
            set = new GameObject("Opening nightmare village").transform;
            set.SetParent(home.transform, false);
            Vector3 hip = home.Room.TransformPoint(home.BedInteractionPlan.ActionHipPosition);
            set.rotation = home.Room.rotation;
            set.position = hip + Vector3.up * 12.4f - set.forward * 1.6f;
            car = Pivot(set, "Arriving cabin", Vector3.zero);
            rail = Pivot(car, "Safety rail hinge", new Vector3(-.94f, 1.04f, .48f));
            leaf = Pivot(set, "Mother's door hinge", new Vector3(-.56f, 0, -.37f));

            GameObject model = Object.Instantiate(Resources.Load<GameObject>("Home/OpeningNightmare3D"), set, false);
            foreach (MeshRenderer part in model.GetComponentsInChildren<MeshRenderer>())
            {
                string[] role = part.name.Split('_');
                Transform owner = role[0] switch { "Cabin" => car, "Rail" => rail, "Leaf" => leaf, _ => set };
                // The mesh contains original metre coordinates. Retain the import unit factor
                // when attaching it to its moving pivot, then offset by that pivot's authored origin.
                Vector3 pivotOffset = owner.position - set.position;
                part.transform.SetParent(owner, true);
                part.transform.position += pivotOffset;
                Surface(part, role[1]);
            }
            returnCar = Object.Instantiate(car, set, false);
            returnCar.name = "Empty descending cabin";
            var houses = VillageExpansionAssetProvider.LoadOrThrow();
            for (int i = 0; i < 6; i++)
            {
                float side = (i % 2 == 0) ? -1f : 1f;
                Vector3 position = set.TransformPoint(new Vector3(side * (7.2f + .18f * i), -.1f,
                    -26.5f + (i / 2) * 10f + (side > 0 ? 1.4f : 0f)));
                string kind = i % 3 == 0 ? "AbandonedHouseA" : i % 3 == 1 ? "WornHouseB" : "WornHouseA";
                houses.Create(kind, kind, set, position, set.rotation * Quaternion.Euler(0, -side * 88 + i * 2, 0),
                    includeCollision: false);
            }
            UpperCablewayCanopyAssetProvider.Create(set, new Vector2(9, 6.2f)).transform.localPosition =
                new Vector3(0, 0, -34.3f);
            foreach (Transform node in set.GetComponentsInChildren<Transform>()) node.gameObject.layer = DreamLayer;
            LightAt("Station work light", new Vector3(-1.5f, 3.1f, -34), new Color(.79f,.84f,.80f), 14f, 3f);
            LightAt("Workshop light", new Vector3(-1.7f, 2.8f, -17.4f), new Color(.89f,.76f,.54f), 10f, 3f);
            LightAt("Mother's window", new Vector3(.5f, 2.4f, -1.7f), new Color(1f,.70f,.38f), 11f, 3.5f);
            LightAt("Corridor reflected light", new Vector3(0, -4, 1.9f), new Color(.43f,.51f,.50f), 8f, 1.5f);

            wrist = Pivot(set, "Dream right grip", Vector3.zero);
            arm = Player3DFirstPersonSubset.Create(wrist, Player3DFirstPersonSide.Right, DreamLayer,
                "Dream right sleeve and hand", ((Player3DCharacterPresentation)home.Player.Visual).Registry);
            PlayerCorruptionAppearance.Ensure(arm.Registry).ApplyLevel(HeroCorruptionRules.LastLevel);
            // Only the real sleeper and his support can be seen through the shaft's open lower end.
            foreach (Renderer renderer in ((Player3DCharacterPresentation)home.Player.Visual).Renderers)
                if (renderer != null) Borrow(renderer.gameObject);
            foreach (Transform part in home.Room)
                if (part.name.StartsWith("Home Bed ", StringComparison.Ordinal) ||
                    part.name.StartsWith("Home Sleeping Sofa ", StringComparison.Ordinal) ||
                    part.name == "Home Pillow" || part.name == "Home Floor")
                    foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true)) Borrow(renderer.gameObject);

            Transform emitter = Pivot(set, "Alarm beyond threshold", new Vector3(0, 1, -.5f));
            bell = emitter.gameObject.AddComponent<AudioSource>();
            bell.clip = home.AlarmClock.ActiveClip;
            bell.loop = true;
            bell.playOnAwake = false;
            bell.dopplerLevel = 0f;
            bell.spatialBlend = 1f;
            bell.rolloffMode = AudioRolloffMode.Linear;
            bell.minDistance = 2;
            bell.maxDistance = 78;
            GameAudioMixer.Route(bell, GameAudioGroup.SfxGameplay);
            muffler = emitter.gameObject.AddComponent<AudioLowPassFilter>();
            ApplyAlarm(.05f);
            bell.Play();
            camera.cullingMask = DreamMask;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = OutsideAir;
            GameCursor.Capture(this, CursorLockMode.Locked, false);
            active = this;
            Pose entry = CabinPose(0);
            Vector3 focus = entry.position + entry.rotation * Vector3.forward * 2f;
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

        private void Borrow(GameObject item)
        {
            if (item.layer == DreamLayer) return;
            borrowed.Add((item, item.layer));
            item.layer = DreamLayer;
        }

        private void LightAt(string name, Vector3 p, Color color, float range, float intensity)
        {
            Light light = Pivot(set, name, p).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.cullingMask = DreamMask;
            light.shadows = LightShadows.None;
        }

        private static void Surface(Renderer part, string finish)
        {
            var (kind, tint) = finish switch
            {
                "Snow" => (MountainRoadSurfaceKind.WindSnow, new Color(.65f,.70f,.68f)),
                "Wood" => (MountainRoadSurfaceKind.Timber, new Color(.34f,.26f,.20f)),
                "Stone" => (MountainRoadSurfaceKind.LayeredStone, new Color(.33f,.35f,.33f)),
                "Needles" => (MountainRoadSurfaceKind.ConiferNeedles, new Color(.15f,.23f,.21f)),
                "Plaster" => (MountainRoadSurfaceKind.InteriorPaint, new Color(.24f,.27f,.24f)),
                "Enamel" => (MountainRoadSurfaceKind.PaleEnamel, new Color(.68f,.69f,.58f)),
                "Glass" => (MountainRoadSurfaceKind.PaleEnamel, new Color(.96f,.64f,.31f)),
                _ => (MountainRoadSurfaceKind.PaintedMetal, new Color(.25f,.30f,.29f))
            };
            VillageSurfaceAppearance.ApplyCombined(part, kind, tint);
        }

        private Pose CabinPose(float t)
        {
            float dock = Mathf.SmoothStep(0, 1, t / .75f);
            car.localPosition = new Vector3(0, Mathf.Lerp(1.4f,.10f,dock), Mathf.Lerp(-51f,-33f,dock));
            returnCar.localPosition = new Vector3(-4.1f,Mathf.Lerp(.32f,1.5f,dock),Mathf.Lerp(-35.6f,-54f,dock));
            rail.localRotation = Quaternion.Euler(0, 0, 85 * Mathf.SmoothStep(0,1,(t-.7f)/.18f));
            float exit = Mathf.SmoothStep(0,1,(t-.80f)/.20f);
            Vector3 eye = Vector3.Lerp(car.TransformPoint(new Vector3(0,1.29f,-.14f)),
                set.TransformPoint(new Vector3(0,1.60f,StreetStart)), exit);
            return new Pose(eye, set.rotation * Quaternion.Euler(pitch, yaw,
                Mathf.Sin(dock * Mathf.PI * 3f) * (1-dock) * 2.5f));
        }

        private void ApplyAlarm(float proximity)
        {
            AlarmProximity = Mathf.Clamp01(proximity);
            float p = AlarmProximity;
            muffler.cutoffFrequency = Mathf.Lerp(420f, 6800f, p*p);
            bell.volume = Mathf.Lerp(.18f, .76f, p);
            bell.pitch = Mathf.Lerp(.54f, 1f, p);
        }

        internal void Advance(float dt)
        {
            if (Phase == OpeningDreamPhase.Contact) return;
            bool navigable = Phase == OpeningDreamPhase.Cabin || Phase == OpeningDreamPhase.Street;
            if (navigable && GameCursor.ApplicationFocused && GameInput.CanRead(GameInputContext.Contextual))
            {
                Vector2 delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
                yaw = Mathf.Clamp(yaw + .10f * delta.x, -165f, 165f);
                pitch = Mathf.Clamp(pitch - .10f * delta.y, -48f, 68f);
            }
            elapsed += dt;
            Pose pose;
            Vector3 grip;
            float lens = 65, strength = .30f, drop = 0, envelope = 1;
            if (Phase == OpeningDreamPhase.Cabin)
            {
                float t = Mathf.Clamp01(elapsed / 6.2f);
                pose = CabinPose(t);
                // The cable posts pass normally, but the destination holds its apparent size.
                float dockRatio = Mathf.Min(1f, 33f / -car.localPosition.z);
                lens = 2f * Mathf.Atan(Mathf.Tan(65f * .5f * Mathf.Deg2Rad) * dockRatio) * Mathf.Rad2Deg;
                Vector3 railContact = rail.TransformPoint(new Vector3(1.14f, .025f, 0));
                grip = Vector3.Lerp(railContact, RestGrip(pose), Mathf.SmoothStep(0,1,(t-.65f)/.12f));
                if (t == 1) { Phase = OpeningDreamPhase.Street; elapsed = 0; }
            }
            else if (Phase == OpeningDreamPhase.Street)
            {
                float movement = GameCursor.ApplicationFocused ? GameInput.ReadModalMovement().y : 0;
                float next = Mathf.Clamp(streetZ + movement * dt * 2.9f, StreetStart, DoorStop);
                float previousStride = stride;
                stride += Mathf.Abs(next - streetZ);
                if (Mathf.FloorToInt(stride/.78f) > Mathf.FloorToInt(previousStride/.78f))
                    home.Audio.TryPlay(RetroSfxId.FootstepSnow, set.TransformPoint(new Vector3(0,0,next)), .58f);
                streetZ = next;
                trailingStride = Mathf.Lerp(trailingStride, stride, 1 - Mathf.Exp(-dt * 4.2f));
                pose = new Pose(set.TransformPoint(new Vector3(0, 1.60f + .025f*Mathf.Sin(stride*6), streetZ)),
                    set.rotation * Quaternion.Euler(pitch, yaw, 0));
                grip = RestGrip(pose);
                float approach = Mathf.InverseLerp(StreetStart, DoorStop, streetZ);
                ApplyAlarm(.08f + .92f * approach);
                strength = .34f + approach * .65f;
                bool reached = streetZ >= DoorStop - .015f && Mathf.Abs(yaw) < 65 && Mathf.Abs(pitch) < 54;
                if (reached && !prompting)
                    prompting = home.InteractionPrompt.TryHoldPage(set.gameObject, "interaction.lodge_door.open",
                        null, null, openDoor, compact: true, requiresRunningGameTime: false);
                else if (!reached && prompting) ReleaseDoorPrompt();
                if (reached && GameInput.WasPressed(GameInputAction.Interact, GameInputContext.Contextual))
                    TryOpenDoor();
            }
            else if (Phase == OpeningDreamPhase.Threshold)
            {
                float t = Mathf.Clamp01(elapsed / 1.35f);
                float turn = Mathf.SmoothStep(0,1,(t-.32f)/.57f);
                leaf.localRotation = Quaternion.Euler(0, -87f * turn, 0);
                Vector3 end = set.TransformPoint(new Vector3(0,1.53f,1.52f));
                Vector3 close = set.TransformPoint(new Vector3(.04f,1.48f,-.94f));
                Vector3 eye = Vector3.Lerp(doorStartPosition, close, Mathf.SmoothStep(0,1,t/.32f));
                pose = new Pose(Vector3.Lerp(eye, end, Mathf.SmoothStep(0,1,(t-.48f)/.52f)),
                    Quaternion.Slerp(doorStartRotation, set.rotation * Quaternion.Euler(48,0,-5),
                        Mathf.SmoothStep(0,1,t)));
                Vector3 handle = DoorHandle;
                grip = Vector3.Lerp(doorStartGrip, handle, Mathf.SmoothStep(0,1,t/.32f));
                grip = Vector3.Lerp(grip, RestGrip(pose), Mathf.SmoothStep(0,1,(t-.60f)/.40f));
                strength = 1;
                if (t == 1) { Phase = OpeningDreamPhase.Fall; elapsed = 0; }
            }
            else
            {
                float t = Mathf.Clamp01(elapsed / 2.65f);
                drop = Mathf.SmoothStep(0, 1, t/.5f);
                float travel = t*t*(3f-2f*t);
                Vector3 start = set.TransformPoint(new Vector3(0,1.53f,1.52f));
                Vector3 face = anchors.Head.position + Vector3.up*.06f;
                Vector3 hand = anchors.RightGrip.position;
                ContactFocus = (face + hand) * .5f;
                // Frame both contact points with a margin at the production lens.
                float halfSpan = Vector3.Distance(face, hand) * .5f + .13f;
                float distance = Mathf.Max(.82f, halfSpan / Mathf.Tan(ContactFov * .5f * Mathf.Deg2Rad));
                Vector3 end = ContactFocus + (home.Room.right * .24f + Vector3.up).normalized * distance;
                Vector3 eye = Vector3.Lerp(start,end,travel);
                Quaternion landing = Quaternion.LookRotation(ContactFocus - end,
                    -home.Room.TransformDirection(home.BedInteractionPlan.HeadToFootAxis));
                Quaternion tumble = set.rotation * Quaternion.Euler(48f + 38f*drop,0,-5f-18f*Mathf.Sin(Mathf.PI*t));
                pose = new Pose(eye, Quaternion.Slerp(tumble,landing,Mathf.SmoothStep(0,1,(t-.43f)/.51f)));
                grip = Vector3.Lerp(RestGrip(pose), anchors.RightGrip.position,
                    Mathf.SmoothStep(0,1,(t-.76f)/.24f));
                envelope = 1-Mathf.SmoothStep(0,1,(t-.58f)/.40f);
                strength = envelope;
                lens = Mathf.Lerp(65f + 13f*Mathf.Sin(Mathf.PI*t), ContactFov, travel);
                camera.backgroundColor = Color.Lerp(OutsideAir, ShaftDark, Mathf.SmoothStep(0,1,t/.42f));
                if (eye.y < face.y + 1.55f) camera.cullingMask = originalMask | DreamMask;
                bell.transform.position = Vector3.Lerp(set.TransformPoint(new Vector3(0,1,-.5f)),
                    home.AlarmClock.transform.position, travel);
                if (t == 1) { ContactPose = pose; Phase = OpeningDreamPhase.Contact; }
            }
            wrist.SetPositionAndRotation(grip, pose.rotation * Quaternion.Euler(58f, 0, 17f));
            fold = new Vector4(strength, trailingStride + drop*4, drop, envelope);
            director.SetAuthoredShot(pose,lens,pose.position + pose.rotation * Vector3.forward *
                (Phase == OpeningDreamPhase.Contact ? Vector3.Distance(pose.position, ContactFocus) : 2.4f),cut:true,nearClipPlane:.025f,
                opticalScale:.3f);
        }

        private static Vector3 RestGrip(Pose eye) => eye.position + eye.rotation * new Vector3(.255f,-.29f,.45f);

        internal bool TryOpenDoor()
        {
            if (!prompting || Phase != OpeningDreamPhase.Street || !GameInput.CanRead(GameInputContext.Contextual))
                return false;
            home.Audio.TryPlay(RetroSfxId.Door, leaf.position, .65f);
            doorStartPosition = director.CurrentShotPose.position;
            doorStartRotation = director.CurrentShotPose.rotation;
            doorStartGrip = wrist.position;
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
            if (value)
            {
                bell.Pause();
                GameCursor.Release(this);
            }
            else
            {
                bell.UnPause();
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
                camera.clearFlags = originalClear;
                camera.backgroundColor = originalBackground;
            }
            foreach (var entry in borrowed)
                if (entry.item != null) entry.item.layer = entry.layer;
            borrowed.Clear();
            arm?.Dispose();
            if (set != null) { set.gameObject.SetActive(false); Object.Destroy(set.gameObject); }
        }
    }
}
