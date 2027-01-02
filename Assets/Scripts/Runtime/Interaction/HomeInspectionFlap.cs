using System;
using BarPromenade.Rendering;
using UnityEngine;
using static BarPromenade.HomeLockedRoomPlan;

namespace BarPromenade
{
    // The main camera stays in the door tunnel. No second camera, scene or portal.
    [DefaultExecutionOrder(310)]
    internal sealed class HomeInspectionFlap : MonoBehaviour, IInteractable
    {
        private const float EntrySeconds = 6.5f;
        private const float ExitSeconds = 3.7f;
        private const float HingeStart = .37f;
        private const float HingeEnd = .54f;
        private readonly BarMinigameModalLock modal = new();
        private HomeInteriorRoot home;
        private PlayerAnimatedInteractionController actor;
        private Transform room, hinge, bolt, mount;
        private GameObject bedroom;
        private Transform suspension, pelvis, legs, neck, eyelids, hair;
        private HomeInspectionMusicPlayer score;
        private bool ownsMusic;
        private float elapsed;
        private Light sideLight, windowLight, bedside;
        private Renderer shade;
        private Color shadeTint;
        private readonly InspectionOptics optics = new();
        private float clock, gaze, arrestAt, pull, tear, echo, hold, dim, rack;
        internal bool HasExposures => optics.HasHistory;
        internal float FaceHold => Mathf.Max(hold, 0f);
        internal float Echo => echo;
        private Vector3 boltRest;
        private HomePeephole.ContactPose contact;
        private VillageWorkroomHandContacts hands;
        private Camera view;
        private IDisposable cameraLoan;
        private Pose previous;
        private float fov, near, opening, slide;
        private bool leaving;
        private Vector2 pan, target;
        internal int Visits { get; private set; }
        internal float Aftershock { get; private set; }
        internal bool Viewing { get; private set; }
        internal Vector3 Grip => hinge.TransformPoint(BoltGrip - Hinge - Vector3.right * (.054f * slide));
        internal Transform Hand => hands.RightGrip;
        internal bool Revealed => bedroom.activeSelf;
        public string PromptKey => home.LockedRoomDoor.PromptKey;
        public Vector3 InteractionPosition => transform.position;

        internal void Initialize(HomeInteriorRoot root)
        {
            home = root;
            actor = root.AnimatedInteraction;
            room = root.Room;
            mount = new GameObject("Home Locked Room Eye").transform;
            mount.SetParent(room, false);
            mount.localPosition = Eye;
            mount.localRotation = Quaternion.Euler(0f, 180f, 0f);
            hinge = new GameObject("Home Locked Room Hinge").transform;
            hinge.SetParent(room, false);
            hinge.localPosition = Hinge;
            bolt = room.Find("Home Locked Room Door Bolt");
            bolt.SetParent(hinge, true);
            boltRest = bolt.localPosition;
            room.Find("Home Locked Room Door Flap").SetParent(hinge, true);

            bedroom = new GameObject("Bedroom behind shutter");
            bedroom.SetActive(false);
            bedroom.transform.SetParent(room, false);
            suspension = Pivot("Suspension", Suspension, bedroom.transform);
            pelvis = Pivot("Pelvis", Waist, suspension);
            legs = Pivot("Legs", Hips, pelvis);
            var bones = new[] { bedroom.transform, suspension, pelvis, legs };
            neck = Pivot("Neck", Neck, suspension);
            hair = Pivot("Loose hair", new Vector3(-.462f, 2.065f, 2.397f), neck);
            eyelids = Pivot("Eye", EyeSocket, neck);
            eyelids.localRotation = Quaternion.Euler(0f, -42.3f, -14.3f);
            foreach (var part in HomeInteriorModelLibrary.Load().Parts)
            {
                if (part.role != "inspection") continue;
                if (part.group == "Web" || part.group == "Body")
                {
                    InstallGauze(part, bones);
                    continue;
                }
                bool fixture = part.group == "Shade" || part.group == "Pane";
                var item = HomeAuthoredVisualFactory.Place(part, part.name, bedroom.transform,
                    part.Position, Vector3.one, fixture ? CityNightResources.EmissiveMaterial : null);
                if (fixture)
                {
                    var renderer = item.GetComponent<MeshRenderer>();
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (part.group == "Shade")
                    {
                        shade = renderer;
                        shadeTint = part.Tint;
                        bedside = item.AddComponent<Light>();
                        var lamp = bedside;
                        lamp.type = LightType.Point;
                        lamp.range = 1.58f;
                        lamp.useColorTemperature = true;
                        lamp.colorTemperature = 2450f;
                        lamp.color = new Color(.99f, .88f, .74f);
                        lamp.intensity = .72f;
                        lamp.shadows = LightShadows.None;
                    }
                    else
                    {
                        // Just inside the split in the drapes. Graze the hair and
                        // throw the moving ribbons' shadows onto the opposite wall.
                        windowLight = Spot("Curtain light", part.Position + new Vector3(0f, .51f, -.23f),
                            new Vector3(-1.7f, 1.56f, 1.81f), new Color(.47f, .71f, .94f), 68f, 25f, 3.85f);
                    }
                    continue;
                }
                var parent = part.group switch
                {
                    "Head" => neck, "Eye" => eyelids,
                    "Hair" => hair, _ => bedroom.transform
                };
                if (parent != bedroom.transform) item.transform.SetParent(parent, true);
            }
            sideLight = Spot("Bedroom side light", new Vector3(.19f, 2.31f, 1.235f),
                Abdomen, new Color(.69f, .81f, .94f), 112f, 37f, 4.3f);

            // The carrier outlives the visible room to finish its outgoing fade.
            var music = new GameObject("Home Inspection Music");
            music.transform.SetParent(root.transform, false);
            score = music.AddComponent<HomeInspectionMusicPlayer>();
            score.enabled = score.ActiveClip != null;
        }

        private Light Spot(string label, Vector3 at, Vector3 aim, Color tint, float outer, float inner, float range)
        {
            var source = new GameObject(label);
            source.transform.SetParent(bedroom.transform, false);
            source.transform.localPosition = at;
            source.transform.localRotation = Quaternion.LookRotation(aim - at);
            var light = source.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = tint;
            light.spotAngle = outer;
            light.innerSpotAngle = inner;
            light.range = range;
            light.shadows = LightShadows.Soft;
            light.shadowCustomResolution = 512;
            light.shadowBias = .025f;
            light.shadowNormalBias = .14f;
            return light;
        }

        private Transform Pivot(string label, Vector3 at, Transform parent)
        {
            var pivot = new GameObject(label).transform;
            pivot.SetParent(bedroom.transform, false);
            pivot.localPosition = at;
            pivot.SetParent(parent, true);
            return pivot;
        }

        private void InstallGauze(HomeAuthoredPart part, Transform[] bones)
        {
            var strip = new GameObject(part.name);
            strip.transform.SetParent(bedroom.transform, false);
            var skin = strip.AddComponent<SkinnedMeshRenderer>();
            skin.quality = SkinQuality.Bone4;
            skin.sharedMesh = part.mesh;
            skin.rootBone = bedroom.transform;
            skin.bones = bones;
            var bounds = part.mesh.bounds;
            bounds.center += part.Position;
            bounds.Expand(.6f);
            skin.localBounds = bounds;
            HomeAuthoredVisualFactory.ApplySurface(skin, part, HomeSurfaceKind.BedLinen,
                SurfaceProjection.BoxXZ, part.Tint);
        }

        // A sharp turn, a faster reversal and two smaller corrections, then stillness.
        private static float Jerk(float t)
        {
            if (t <= 0f || t >= .56f) return 0f;
            return Ease(0f, .062f, t) - 1.84f * Ease(.085f, .155f, t)
                + 1.4f * Ease(.16f, .235f, t) - .9f * Ease(.249f, .32f, t)
                + .34f * Ease(.35f, .56f, t);
        }

        private static float Spasm(float time)
        {
            float t = Mathf.Repeat(time, 11.67f);
            return Jerk(t - 4.52f) - .68f * Jerk((t - 5.82f) * 1.19f)
                + .8f * Jerk((t - 9.4f) * .88f);
        }

        private void AnimateSuspension()
        {
            // Swing across the sightline. The ribs trace a shallow arc and
            // the feet travel farther than the head. The wall pins stay fixed.
            float drift = Mathf.Sin(2.18f * elapsed) * (.85f + .43f * Mathf.Exp(-elapsed * .31f));
            float sway = .046f * drift;
            float breath = Mathf.Sin(1.41f * elapsed) + .19f * Mathf.Sin(2.82f * elapsed);
            float hit = Spasm(elapsed);
            float ribs = Spasm(elapsed - .024f);
            float follow = Spasm(elapsed - .074f);
            float kick = Spasm(elapsed - .143f);
            var across = new Vector3(.74f, 0f, .673f);
            var rollAxis = new Vector3(-.673f, 0f, .74f);
            float lift = .005f * breath + .5f * sway * sway + .033f * Mathf.Abs(ribs) - .012f * follow;
            suspension.localPosition = Suspension + across * (sway + .059f * ribs) + Vector3.up * lift;
            var swing = Quaternion.AngleAxis(1.42f * drift, rollAxis)
                * Quaternion.AngleAxis(1.65f * drift, Vector3.up);
            // The rib cage snaps up first. Each joint carries the parent's
            // displacement, but the twist travels down the spine with a delay.
            var chest = Quaternion.AngleAxis(-6f * ribs, rollAxis)
                * Quaternion.AngleAxis(7f * ribs, Vector3.up) * Quaternion.AngleAxis(4f * ribs, across);
            var hips = Quaternion.AngleAxis(6f * follow, rollAxis)
                * Quaternion.AngleAxis(-8f * follow, Vector3.up);
            var feet = Quaternion.AngleAxis(-8f * kick, rollAxis)
                * Quaternion.AngleAxis(9f * kick, Vector3.up) * Quaternion.AngleAxis(-5f * kick, across);
            suspension.localRotation = swing * chest;
            pelvis.localRotation = Quaternion.Inverse(chest) * hips;
            legs.localRotation = Quaternion.Inverse(hips) * feet;
            float turn = Ease(4.08f, 5.18f, elapsed);
            neck.localRotation = Quaternion.AngleAxis(12f * hit, rollAxis)
                * Quaternion.Euler(1.9f * breath - 3f * turn, 5f * turn + 23f * hit,
                    2.8f * turn + 1.42f * Mathf.Sin(2.58f * elapsed - .76f));
            float lag = follow - hit;
            hair.localRotation = Quaternion.AngleAxis(5f * lag + 1.9f * Mathf.Sin(2.18f * clock - 1f), rollAxis)
                * Quaternion.AngleAxis(6f * lag, Vector3.up);
            float beat = Mathf.Repeat(elapsed, 9.87f);
            float blink = Ease(4.82f, 4.965f, beat) * (1f - Ease(5.04f, 5.29f, beat));
            eyelids.localScale = new Vector3(1f, 1f - .955f * blink, 1f);
        }

        public bool CanInteract(PlayerInteractor interactor) =>
            isActiveAndEnabled && home && home.Player.Interactor == interactor &&
            interactor.InputEnabled && home.LockedRoomDoor.CanInteract(interactor) &&
            !BarMinigameModalLock.IsAnyLocked && !home.CameraFollow.PresentationSuspended &&
            !home.InteractionPrompt.HasHeldPage;

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            var registry = interactor.GetComponentInChildren<Player3DAssetRegistry>();
            if (!PlayerDialogueActions.TryAttach(registry)) return;
            hands ??= new VillageWorkroomHandContacts(interactor.transform, registry);
            contact ??= new HomePeephole.ContactPose(registry);
            var floor = room.TransformPoint(DockPosition - Vector3.up * PlayerFactory.GroundedRootOffset);
            var pose = NarrativeStagingPlan.Standing(floor, room.rotation, default, default);
            if (!modal.TryCaptureAndDisable(interactor, home.CameraFollow, home.IntoxicationHud)) return;
            try
            {
                if (!actor.BeginPositioned(PlayerDialogueActions.CreateListeningDefinition(EntrySeconds, ExitSeconds),
                        pose.Entry, pose.ActionHip, pose.Exit))
                {
                    modal.Restore();
                    return;
                }
                GameCursor.Capture(this, CursorLockMode.Locked, false);
                elapsed = clock = gaze = 0f;
                arrestAt = -1f;
                leaving = false;
                pan = target = Vector2.zero;
            }
            catch { Release(); throw; }
        }

        private void Update()
        {
            if (!modal.IsLocked) return;
            if (ownsMusic && (!score || !score.ActiveClip)) ReleaseMusic();
            if (!actor || !actor.IsActive || !home || !home.LockedRoomDoor.isActiveAndEnabled ||
                SceneTransitionService.IsTransitioning)
            {
                Release();
                return;
            }
            if (leaving || GameTimeScaleRuntime.IsPaused || !GameCursor.ApplicationFocused) return;
            if (actor.Phase != PlayerAnimatedInteractionPhase.Looping) return;
            if (!Viewing)
            {
                Viewing = home.InteractionPrompt.TryHoldPage(this, "interaction.peephole_exit", null, null,
                    Close, textOnly: true);
                if (!Viewing) Close();
                return;
            }
            if (GameInput.AlternateInteractPressed ||
                GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Contextual))
            {
                Close();
                return;
            }
            Vector2 mouse = GameInput.ReadContextualMouseDelta() * .065f;
            target.x = Mathf.Clamp(target.x + mouse.x, -13f, 13f);
            target.y = Mathf.Clamp(target.y - mouse.y, -21f, 10f);
            pan = Vector2.Lerp(pan, target, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        private bool Close()
        {
            if (leaving) return true;
            leaving = true;
            optics.Clear();
            if (Viewing)
            {
                Visits++;
                Aftershock = (1f - .88f * HomeQuietMoments.Wear) / Mathf.Sqrt(Visits);
                home.Quiet?.Remember(Aftershock);
                home.Soundscape.BeginInspectionReturn(Aftershock);
            }
            ReleaseMusic();
            Viewing = false;
            home.InteractionPrompt.ReleaseHeldPage(this);
            if (!actor.RequestExit()) Release();
            return true;
        }

        private static float Ease(float start, float end, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        // Finish the bolt early, stay on his knuckles through the click, then
        // let go. Remap the whole pose so the fingers never outrun the iron.
        private static float ReturnPose(float u)
        {
            const float latched = .28f;
            if (u < .61f) return Mathf.Lerp(1f, latched, u / .61f);
            return latched * (1f - Ease(.74f, 1f, u));
        }

        private void ReleaseMusic()
        {
            if (!ownsMusic) return;
            ownsMusic = false;
            if (score && !score.IsSceneExitFadeRequested)
                score.FadeOutAndPause(ExitSeconds - MusicMix.FadeInSeconds);
            if (home && home.Music) home.Music.SetPlaybackSuppressed(false);
        }

        private void LateUpdate()
        {
            if (!modal.IsLocked || !actor || !actor.IsActive ||
                actor.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
            if (cameraLoan == null)
            {
                view = home.CameraFollow.Camera;
                previous = new Pose(view.transform.position, view.transform.rotation);
                fov = view.fieldOfView;
                near = view.nearClipPlane;
                cameraLoan = home.CameraFollow.SuspendPresentation();
                if (score && score.isActiveAndEnabled && score.ActiveClip && !score.IsSceneExitFadeRequested &&
                    home.Music && !home.Music.IsPlaybackSuppressed && !home.Music.IsSceneExitFadeRequested)
                {
                    ownsMusic = true;
                    home.Music.FollowInteractionClock = score.FollowInteractionClock = true;
                    // Fade the flat during the reach and bolt pull. The hinge cues the new loop.
                    home.Music.SetPlaybackSuppressed(true, EntrySeconds * HingeStart);
                }
                CinematicDepthOfField.TryBeginOwned(this, 1f, 8f, 30f);
            }
            float t = actor.Phase switch
            {
                PlayerAnimatedInteractionPhase.Entering => actor.PhaseProgress,
                PlayerAnimatedInteractionPhase.Looping => 1f,
                PlayerAnimatedInteractionPhase.Exiting => ReturnPose(Mathf.Min(actor.PhaseProgress /
                    (1f - .24f * Aftershock), 1f)),
                _ => 0f
            };
            float next = Ease(.287f, .36f, t);
            if ((slide < .9f && next >= .9f) || (slide > .1f && next <= .1f))
                RetroAudio.PlayAt(RetroSfxId.PistolMagazineLatch, bolt.position, .35f);
            slide = next;
            bolt.localPosition = boltRest - Vector3.right * (.054f * slide);
            next = Ease(HingeStart, HingeEnd, t);
            if (ownsMusic && opening == 0f && next > 0f && !score.IsSceneExitFadeRequested)
                score.ResumeWithFadeIn(EntrySeconds * (HingeEnd - HingeStart));
            DoorHingeAudio.Motion(opening, next, hinge.position, .34f);
            if (opening < .98f && next >= .98f)
                RetroAudio.PlayAt(RetroSfxId.DeepBreath, mount.position, .32f);
            opening = next;
            hinge.localRotation = Quaternion.Euler(136f * opening, 0f, 0f);
            if (bedroom.activeSelf != (opening > 0f)) bedroom.SetActive(opening > 0f);
            if (opening > 0f)
            {
                AdvancePerception();
                AnimateSuspension();
            }
            sideLight.intensity = 2.42f * Ease(.74f, .956f, t) * (1f - .88f * dim);
            windowLight.intensity = 5.8f * Ease(.42f, .79f, t);
            float retreat = leaving ? actor.PhaseProgress : 0f;
            float recoil = Aftershock * Ease(.49f, .66f, retreat) * (1f - Ease(.80f, 1f, retreat));
            contact.ApplyFlap(room, mount, hands, Grip, Mathf.Max(Ease(.045f, .215f, t), recoil),
                Ease(.56f, .90f, t), Ease(.115f, .28f, t) * (1f - Ease(.55f, .66f, t)), recoil);
            Frame(t);
        }

        private static float Pulse(float age, float attack, float sustain, float end) =>
            Ease(0f, attack, age) * (1f - Ease(sustain, end, age));

        // The pose clock stops on eye contact. Hair and the optical clock run
        // on, then the pose continues from exactly where it was interrupted.
        private void AdvancePerception()
        {
            float dt = GameTimeScaleRuntime.IsPaused ? 0f : Time.deltaTime;
            clock += dt;
            bool enabledFx = !leaving && GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            float since = arrestAt < 0f ? -1f : clock - arrestAt;
            bool still = enabledFx && since >= 0f && since < .96f;
            if (!still) elapsed += dt;
            pull = tear = echo = hold = rack = 0f;
            float eclipse = 0f;
            if (enabledFx && since < 0f)
            {
                // Time starts as the hinge lifts, about 2.4 s into the push.
                // A missed instant, a split at the eye, then a clear portrait.
                hold = -Pulse(elapsed - 2.04f, .035f, .104f, .15f);
                tear = .54f * Pulse(elapsed - 3.37f, .024f, .082f, .138f);
                pull = .16f * Pulse(elapsed - .79f, 1.2f, 2.39f, 3.49f);
            }
            if (enabledFx && (since < 0f || since > 3.4f) && elapsed > 5.05f)
            {
                float phase = Mathf.Repeat(elapsed, 11.67f);
                // Follow the three existing spasm beats. Alternate which one
                // takes the light, leaving most movements entirely clean.
                bool alternate = Mathf.Repeat(elapsed, 23.34f) >= 11.67f;
                float age = phase - (alternate ? 4.52f : 5.82f);
                float minor = phase - 9.4f;
                float tension = Pulse(age + .75f, .67f, .76f, .94f);
                pull = .89f * tension + .15f * Pulse(minor + .65f, .56f, .69f, 1.14f);
                echo = Pulse(age + .03f, .082f, .22f, .51f) + .56f * Pulse(minor, .09f, .16f, .38f);
                tear = (alternate ? -1f : 1f) * Pulse(age - .045f, .024f, .091f, .142f)
                    - .41f * Pulse(minor - .12f, .022f, .056f, .113f);
                eclipse = Pulse(age - .13f, .11f, .31f, 1.14f);
                rack = tension - Pulse(age - .095f, .15f, .24f, .66f);
            }
            if (still)
            {
                hold = Pulse(since - .57f, .045f, .261f, .35f);
                tear = -Pulse(since - .85f, .025f, .066f, .11f);
            }
            if (!enabledFx) optics.Clear();
            SetBedside(eclipse);
        }

        private void SetBedside(float amount)
        {
            if (dim == amount) return;
            dim = amount;
            if (bedside) bedside.intensity = .72f * (1f - .97f * amount);
            if (shade) RuntimePrimitiveFactory.SetColor(shade, Color.Lerp(shadeTint,
                new Color(.13f, .072f, .04f, shadeTint.a), amount));
        }

        private void Frame(float t)
        {
            float arc = Ease(0f, .235f, t), push = Ease(.52f, .89f, t);
            float turn = Ease(.66f, .97f, t);
            var side = new Vector3(1.285f, 1.74f, .094f);
            Vector3 eye = Vector3.Lerp(side, Lens, push);
            eye.x += .14f * Mathf.Sin(push * Mathf.PI);
            Vector3 aim = Vector3.Lerp(BoltGrip, Eye, Ease(.275f, .55f, t));
            Quaternion reach = Quaternion.LookRotation(aim - side);
            // Let the rounded silhouette fill the aperture before the eye
            // enters the composition. The player then owns the held view.
            float settle = Ease(.813f, .998f, t);
            Vector3 emphasis = Vector3.Lerp(Abdomen, Subject, settle);
            Quaternion reveal = Quaternion.LookRotation(emphasis - Lens);
            Quaternion rotation = room.rotation * Quaternion.Slerp(reach, reveal, turn) *
                Quaternion.Euler(pan.y * turn, pan.x * turn, -2.3f * Mathf.Sin(push * Mathf.PI) - turn);
            view.transform.SetPositionAndRotation(Vector3.Lerp(previous.position, room.TransformPoint(eye), arc),
                Quaternion.Slerp(previous.rotation, rotation, arc));
            view.nearClipPlane = Mathf.Lerp(near, .009f, arc);
            float boltCloseUp = Ease(.04f, .255f, t) * (1f - Ease(.36f, .54f, t));
            view.fieldOfView = Mathf.Lerp(fov, 61f - 13f * boltCloseUp - 21f * Ease(.68f, .827f, t) + 15f * settle, arc);
            float distance = Vector3.Distance(view.transform.position, Vector3.Lerp(Grip, mount.position, push));
            Vector3 abdomen = room.TransformPoint(Abdomen);
            float focus = Mathf.Lerp(Mathf.Max(.32f, distance),
                Vector3.Distance(view.transform.position, abdomen), Ease(.699f, .827f, t));
            if (rack > 0f) focus = Mathf.Lerp(focus, Vector3.Distance(view.transform.position, eyelids.position), rack);
            else if (rack < 0f) focus = Mathf.Lerp(focus, 3.85f, -rack);
            CinematicDepthOfField.SetOwnedFocusDistance(this, focus);
            CinematicDepthOfField.SetOwnedFocalLength(this, 30f + 44f * Mathf.Abs(rack));
            if (leaving || opening <= 0f || !GraphicsEffectsSettings.IntoxicationLensFxEnabled) return;
            Vector3 eyePoint = view.WorldToViewportPoint(eyelids.position);
            if (Viewing && arrestAt < 0f && !GameTimeScaleRuntime.IsPaused && GameCursor.ApplicationFocused)
            {
                var offset = new Vector2((eyePoint.x - .5f) * view.aspect, eyePoint.y - .5f);
                gaze = offset.sqrMagnitude < .085f * .085f ? gaze + Time.deltaTime : 0f;
                if (gaze >= 1.6f && echo == 0f && pull == 0f && dim == 0f) arrestAt = clock;
            }
            optics.Present(view, clock, eyePoint, view.WorldToViewportPoint(abdomen),
                view.WorldToViewportPoint(room.TransformPoint(Subject)), pull, tear, echo, hold);
        }

        private void OnDisable() => Release();

        private void Release()
        {
            optics.Clear();
            SetBedside(0f);
            ReleaseMusic();
            if (!modal.IsLocked) return;
            if (score) score.FollowInteractionClock = false;
            if (home && home.Music) home.Music.FollowInteractionClock = false;
            Viewing = false;
            if (home && home.InteractionPrompt) home.InteractionPrompt.ReleaseHeldPage(this);
            if (bedroom) bedroom.SetActive(false);
            if (hinge) hinge.localRotation = Quaternion.identity;
            if (bolt) bolt.localPosition = boltRest;
            opening = slide = 0f;
            contact?.Restore();
            CinematicDepthOfField.EndOwned(this, true);
            if (cameraLoan != null && view)
            {
                view.transform.SetPositionAndRotation(previous.position, previous.rotation);
                view.fieldOfView = fov;
                view.nearClipPlane = near;
            }
            cameraLoan?.Dispose();
            cameraLoan = null;
            if (actor && actor.IsActive) actor.CancelActiveInteraction();
            GameCursor.Release(this);
            modal.Restore();
        }
    }
}
