using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    internal sealed partial class ApartmentPassage
    {
        private bool street, enteringStreetDoor, streetJoined;
        private Quaternion streetBasis;
        private Vector3 streetExit, nativeDoor, porch;
        private Transform worldOwner, fitting, lining;
        private Vector3 liningPosition;
        private CharacterController capsule;
        private Pose originalPlayer;
        private PlayerCameraFollow sourceFollow;
        private float sourceDepth;
        private CityHillsideBuilding hillside;
        private Light sourceSun;
        private AudioListener landingListener, cityListener;
        private float bounceIntensity;
        private bool haveBounce;
        private readonly List<int> nearbyLights = new();
        private Camera setupCamera;
        private Volume cityGrade;
        private CityDayNightController daylight;
        private StairwellLightFlicker tube;
        private float cityWeight, fogDensity, passed;
        private bool cityFog;

        internal void ApproachStreet(CityGameRoot city, StairwellInteriorRoot stairs, PlayerDoorActionTarget handle,
            BarEntrance entrance, BarInteriorRoot bar)
        {
            street = true;
            barDoor = entrance || bar;
            barSource = bar;
            if (bar) musicDock = bar.Music.transform.localPosition;
            inward = handle.Shot.hinge > 0f;
            enteringStreetDoor = city;
            streetBasis = Quaternion.LookRotation(-handle.Plan.EntryFacingDirection);
            sill = handle.HandlePosition - streetBasis * handle.Shot.grip;
            sourceFollow = city ? city.Camera.GetComponent<PlayerCameraFollow>() :
                bar ? Camera.main.GetComponent<PlayerCameraFollow>() : stairs.CameraFollow;
            FrameDoor(sourceFollow);
            sourceDepth = view.depth;
            loops = Array.Empty<AudioSource>();
            if (!city)
            {
                insideLight = new DoorLighting(Quaternion.identity);
                sourceSun = RenderSettings.sun;
            }
            if (stairs)
            {
                stairSource = stairs;
                Layout = stairs.Layout;
                world = stairs.World;
            }
        }

        private PlayerRuntime InteriorActor => barSource ? barSource.Player : stairSource.Player;
        private PlayerDoorActionTarget waitingHandle;
        private PlayerDoorActionController waitingAction;
        private float listenTime, settle, pushCloser;
        private AudioSource breathSource;
        internal bool Listening => waitingHandle;

        internal void BeginStreetPause(PlayerDoorActionTarget handle)
        {
            waitingHandle = handle;
            waitingAction = InteriorActor.GameObject.GetComponent<PlayerDoorActionController>();
            waitingAction.ShotOwnsGrip = true;
            rig = new DoorPassageRig(InteriorActor, Path, FootOffset);

            var mouth = ((Player3DCharacterPresentation)InteriorActor.Visual).Registry.Anchors.Mouth;
            breathSource = Pivot(mouth, "Street sigh", Vector3.zero).gameObject.AddComponent<AudioSource>();
            breathSource.playOnAwake = false;
            // Composition will pause the city. The on-camera actor stays live.
            breathSource.ignoreListenerPause = !AudioListener.pause;
            breathSource.dopplerLevel = 0f;
            breathSource.spatialBlend = .55f;
            breathSource.priority = 80;
            GameAudioMixer.Route(breathSource, GameAudioGroup.SfxGameplay);
        }

        // The approach has a fixed pace. The return clock starts only once
        // composition completes and overlaps the press on the handle.
        private const float GlanceIn = 5.7f, GlanceReturn = 4.95f, GripHandoff = .69f;
        private const float ProfileStart = GlanceIn + .25f, ProfileHold = 2.8f;
        internal float GlanceArc => Ease((listenTime - .25f) / GlanceIn) * (1f - Ease(settle));

        private const float InhaleAt = -.31f, InhaleRise = .89f, ExhaleAt = .72f, ExhaleFall = 1.08f;

        // Only a clock advance can cross a cue. Pose refreshes and a long
        // wait for the district never replay the breath.
        private void AdvanceStreetPause()
        {
            float previous = listenTime - ProfileStart;
            listenTime += Mathf.Min(.05f, Time.unscaledDeltaTime);
            float beat = listenTime - ProfileStart;
            if (previous < InhaleAt && beat >= InhaleAt)
                PlayBreath(RetroSfxId.HomeBedInhale, InhaleRise - .05f, .125f);
            if (previous < ExhaleAt && beat >= ExhaleAt)
                PlayBreath(RetroSfxId.HomeBedExhale, ExhaleFall - .06f, .19f);
        }

        private void PlayBreath(RetroSfxId cue, float duration, float gain)
        {
            // Variant zero in both banks comes from the same male take.
            var clip = (barSource ? barSource.Audio : stairSource.Audio).GetClip(cue);
            if (!clip || !breathSource) return;
            breathSource.clip = clip;
            breathSource.pitch = clip.length / duration;
            breathSource.volume = gain;
            breathSource.Play();
        }

        private void ListenAtDoor()
        {
            float t = listenTime;
            float attention = Ease(t / 1.15f) * (1f - Ease(settle / GripHandoff));
            // He looks back along the landing, draws a breath, shuts his
            // eyes and lets his shoulders go before looking down at the lock.
            float beat = t - ProfileStart;
            // Let the viewer see the chest rise, hang for a moment, then
            // empty over a longer beat. Only quiet breathing repeats.
            float inhale = Ease((beat - InhaleAt) / InhaleRise) - Ease((beat - .76f) / .78f);
            float sigh = Ease((beat - ExhaleAt) / ExhaleFall) - Ease((beat - 2.04f) / 1.25f);
            float glance = Ease((t - 1.65f) / 3.48f) * (1f - .26f * Ease((beat - .74f) / 1.72f));
            float lookDown = 1f - .79f * Ease((t - 1.32f) / 2.95f) + .72f * Ease((beat - .59f) / 1.57f);
            float breath = .64f * Mathf.Sin(t * 1.43f) + 1.52f * inhale - 1.12f * sigh;
            rig.Listen(waitingHandle, attention, glance, lookDown, breath, beat, inhale, sigh);
            pushCloser = Ease(t / GlanceIn);
        }

        private void EndListening()
        {
            if (breathSource)
            {
                breathSource.Stop();
                Destroy(breathSource.gameObject);
                breathSource = null;
            }
            if (waitingAction) waitingAction.ShotOwnsGrip = false;
            waitingAction = null;
            waitingHandle = null;
            rig?.EndListen();
            rig = null;
        }

        private void FrameGlance(ref Vector3 offset, ref Quaternion rotation, ref float lens)
        {
            float arc = GlanceArc;
            if (arc <= 0f) return;
            // Express the boom in door space so the end of the arc survives
            // the change from the landing to the city's coordinate system.
            Vector3 actor = Joined ? dock : InteriorActor.Motor.transform.position - sill;
            float drift = Ease((listenTime - ProfileStart + .35f) / ProfileHold);
            Vector3 face = actor + Vector3.up * 1.56f - Basis * Vector3.forward * .15f;
            var framing = Quaternion.Inverse(Quaternion.LookRotation(face - offset)) * rotation;
            Vector3 boom = Quaternion.Inverse(Basis) * (offset - actor);
            float yaw = Mathf.Lerp(Mathf.Atan2(boom.x, boom.z), 108f * Mathf.Deg2Rad, arc);
            float radius = Mathf.Lerp(new Vector2(boom.x, boom.z).magnitude, .77f - .066f * drift, arc);
            offset = actor + Basis * new Vector3(radius * Mathf.Sin(yaw), Mathf.Lerp(boom.y, 1.60f - .035f * drift, arc),
                radius * Mathf.Cos(yaw));
            rotation = Quaternion.LookRotation(face - offset) *
                Quaternion.Slerp(framing, Quaternion.Euler(0f, 0f, -2.3f + drift), arc);
            lens = Mathf.Lerp(lens, 43f - 2f * drift, arc);
        }

        internal IEnumerator FinishStreetPause()
        {
            HoldStreetView();
            try
            {
                while (listenTime < ProfileStart + ProfileHold) yield return null;
                while (settle < GripHandoff)
                {
                    settle = Mathf.Min(GripHandoff, settle + Mathf.Min(.05f, Time.unscaledDeltaTime) / GlanceReturn);
                    yield return null;
                }
            }
            finally
            {
                ResumeCitySetup();
                EndListening();
            }
        }

        internal void YieldMainCamera()
        {
            CarryBed(barSource ? barSource.Ambience : stairSource.Ambience);
            landingListener = view.GetComponent<AudioListener>();
            view.tag = "Untagged";
            view.depth = 100f;
        }

        internal void SuspendSourceListener()
        {
            if (landingListener) landingListener.enabled = false;
        }

        // The installer needs its own sun and MainCamera. Between its slices
        // only the landing camera draws, with the original light at the grip.
        internal void BeginCitySetup(Scene destination)
        {
            if (sourceSun) sourceSun.enabled = false;
            foreach (var root in destination.GetRootGameObjects())
            {
                if (root.TryGetComponent(out Light light) && light.type == LightType.Directional)
                    RenderSettings.sun = light;
                if (root.TryGetComponent(out Camera camera))
                {
                    setupCamera = camera;
                    cityListener = camera.GetComponent<AudioListener>();
                }
                if (root.TryGetComponent(out Volume volume) && volume.isGlobal)
                {
                    cityGrade = volume;
                    cityWeight = volume.weight;
                    volume.weight = 0f;
                }
            }
        }

        internal void HoldStreetView()
        {
            if (setupCamera && setupCamera.enabled) setupCamera.enabled = false;
            // The installer selects the city camera long before it is seen.
            // Keep 3D sound in the same coordinate space as the shot.
            if (cityListener && cityListener.enabled) cityListener.enabled = false;
            if (landingListener && !landingListener.enabled) landingListener.enabled = true;
            outsideLight = new DoorLighting(Quaternion.identity);
            cityFog = RenderSettings.fog;
            insideLight.BlendTo(insideLight, 0f);
            RenderSettings.fog = false;
            CityDayNightController.BlendSkyFill(0f, 0f);
        }

        internal void ResumeCitySetup()
        {
            outsideLight.BlendTo(outsideLight, 0f, 1f);
            RenderSettings.fog = cityFog;
        }

        internal void EndCitySetup()
        {
            if (haveBounce) SetLandingBounce(1f);
            if (cityListener)
            {
                if (landingListener) landingListener.enabled = false;
                cityListener.enabled = true;
                cityListener = null;
            }
            if (setupCamera && !setupCamera.enabled) setupCamera.enabled = true;
            if (cityGrade) cityGrade.weight = cityWeight;
            setupCamera = null;
        }

        internal void JoinStreet(CityGameRoot city, PlayerDoorActionTarget handle, Transform actor)
        {
            outdoor = city;
            if (outgoingBed) outgoingBed.Source.ignoreListenerPause = ignoredPause;
            RestoreLandingPause();
            if (enteringStreetDoor && !barDoor)
                ReceiveBed(Pivot(transform, "Stairwell Ambience", Vector3.zero)
                    .gameObject.AddComponent<StairwellAmbiencePlayer>());
            var exterior = barDoor ? barEntrance.GetComponent<PlayerDoorActionTarget>() :
                city.World.PlayerHome.GetComponent<PlayerDoorActionTarget>();
            Quaternion outside = Quaternion.LookRotation(-exterior.Plan.EntryFacingDirection);
            Quaternion inside = outside * Quaternion.Euler(0f, 180f, 0f);
            porch = exterior.HandlePosition - outside * exterior.Shot.grip;
            hillside = barDoor ? null : city.Layout.SummitHome;
            dock = Quaternion.Inverse(streetBasis) * (actor.position - sill);
            streetBasis = enteringStreetDoor ? outside : inside;
            dock = Basis * dock;
            facing = barDoor && !enteringStreetDoor ? Basis * handle.Gesture.EntryRotation :
                Basis * Quaternion.Euler(0f, 180f, 0f);
            player = city.Player;
            interaction = player.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            follow = city.Camera.GetComponent<PlayerCameraFollow>();
            view = city.Camera;
            follow.SetOrbitInputEnabled(false);
            originalPlayer = new Pose(player.Motor.transform.position, player.Motor.transform.rotation);

            // The plaster extends 21 cm behind the inside face of the door.
            // Seat it behind the facade so the two walls never share a plane.
            var interior = barDoor ? barRoom : world.Root;
            nativeDoor = barDoor ? BarSill : world.StreetDoor.position;
            worldOwner = interior.parent;
            room = new GameObject("Street threshold").transform;
            room.SetPositionAndRotation(porch + inside * (Vector3.forward * SillDepth - nativeDoor), inside);
            interior.SetParent(room, false);
            if (carriedLanding) carriedLanding.transform.SetParent(room, false);
            sill = enteringStreetDoor ? porch : room.TransformPoint(nativeDoor);
            streetExit = enteringStreetDoor ? room.TransformPoint(InsideSpawn) :
                barDoor ? barEntrance.ReturnPosition : city.World.PlayerHome.ReturnPosition;
            streetJoined = true;

            daylight = city.DayNight;
            cityGrade = daylight.ExteriorVolume;
            cityWeight = cityGrade ? cityGrade.weight : 0f;
            cityFog = RenderSettings.fog;
            fogDensity = RenderSettings.fogDensity;
            insideLight = new DoorLighting(inside, InteriorLighting);
            if (barDoor) JoinBar(handle.Shot);
            else MountLanding(handle);
            var lamps = daylight.HomeAtmosphere;
            // Unshadowed street fixtures can reach through plaster.
            for (int i = 0; lamps && i < lamps.StreetLightPool.Count; ++i)
            {
                var lamp = lamps.StreetLightPool[i];
                if (!lamp) continue;
                float reach = lamp.range + 3f;
                if ((lamp.transform.position - porch).sqrMagnitude <= reach * reach) nearbyLights.Add(i);
            }
            SetPalmSpot(handle.Shot);

            // The city's lot and the interior wall stay solid during normal play.
            originalArea = player.Motor.ExchangeWalkableArea(null);
            capsule = player.GameObject.GetComponent<CharacterController>();
            if (!enteringStreetDoor)
            {
                player.Motor.Teleport(sill + dock);
                player.Motor.transform.rotation = facing;
                player.Motor.SetInputEnabled(false);
                player.Interactor.SetInputEnabled(false);
                var pose = PlayerDoorActionPlan.CreateStationary(sill, sill + dock, facing * Vector3.forward);
                var action = player.GameObject.GetComponent<PlayerDoorActionController>();
                if (!interaction.BeginPositionedLoop(action.Definition, pose.ActionHipPosition, pose.ExitPose))
                    throw new InvalidOperationException("Cannot resume the street grip.");
            }
            capsule.enabled = false;
            rig = new DoorPassageRig(player, Path, FootOffset);
            hand = 1f;
            Physics.SyncTransforms();
            Present();
        }

        private void MountLanding(PlayerDoorActionTarget handle)
        {
            door = world.StreetDoor;
            if (enteringStreetDoor)
            {
                landingMood = Pivot(room, "Stairwell Atmosphere", Vector3.zero)
                    .gameObject.AddComponent<StairwellInteriorAtmosphere>();
                landingMood.Initialize();
            }
            else
            {
                landingMood = stairSource.Atmosphere;
                landingMood.transform.SetParent(room, false);
            }
            landingLight = landingMood.PracticalLights[0];
            tube = landingLight.GetComponent<StairwellLightFlicker>();
            entryLight = landingLight.intensity / tube.CurrentFactor;
            MountStreetDoor(outdoor.World.PlayerHome.transform.parent, handle.Shot);
        }

        // The leaf admits local spill before the eye crosses. The sky,
        // exposure and haze instead follow the lens, including the turn back.
        private void BlendStreet(Vector3 offset)
        {
            float depth = Vector3.Dot(offset, Basis * Vector3.back);
            float crossing = Ease((depth + .52f) / 1.56f);
            passed = Mathf.Max(passed, .55f * crossing + .45f * Ease((through - .12f) / .82f));
            float exterior = enteringStreetDoor ? 1f - passed : passed;
            var sample = daylight.CurrentSample;
            outsideLight = new DoorLighting(Quaternion.identity, sample);
            insideLight.BlendTo(outsideLight, exterior, exterior);
            CityDayNightController.BlendSkyFill(sample.NightFactor, exterior);
            RenderSettings.fogDensity = fogDensity * exterior;
            RenderSettings.fog = cityFog && exterior > 0f;
            if (cityGrade) cityGrade.weight = cityWeight * exterior;
            (barDoor ? barMood : landingMood.PostProcessVolume).weight = 1f - exterior;
            bool onLanding = enteringStreetDoor == Closing;
            float spill = Ease(Swing);
            if (barDoor) SetBarLight(onLanding ? 1f : spill);
            else landingLight.intensity = entryLight * tube.CurrentFactor * (onLanding ? 1f : spill);
            SetStreetSpill(onLanding ? spill : 1f);
            // The exterior facade casts into the temporary landing. Ease
            // away its shadow before switching to the interior shadow map.
            if (enteringStreetDoor && Closing && RenderSettings.sun)
                RenderSettings.sun.shadowStrength *= Ease(orbit);
        }

        private void SetLandingBounce(float weight)
        {
#if SURFACE_CACHE
            var gi = Rendering.InteriorSurfaceCacheGi.Current;
            if (!gi || !gi.IsForCamera(view)) return;
            if (!haveBounce)
            {
                bounceIntensity = gi.Settings.intensity.value;
                haveBounce = true;
            }
            gi.Settings.intensity.value = bounceIntensity * weight;
#endif
        }

        private void SetStreetSpill(float gain)
        {
            var lamps = daylight ? daylight.HomeAtmosphere : null;
            if (!lamps) return;
            foreach (int slot in nearbyLights) lamps.ApplyDoorSpill(slot, gain);
        }

        internal StairwellAmbiencePlayer TakeStreetAmbience(Transform owner)
        {
            if (!street || !enteringStreetDoor || !incomingBed) return null;
            incomingBed.transform.SetParent(owner, false);
            return (StairwellAmbiencePlayer)incomingBed;
        }

        internal StairwellInteriorAtmosphere TakeStreetAtmosphere(Transform owner)
        {
            if (!street || !enteringStreetDoor || !landingMood) return null;
            landingMood.transform.SetParent(owner, false);
            SceneAmbientLight.Apply(RuntimeSceneSetup.StairwellLighting.AmbientLightColor);
            return landingMood;
        }

        private void MountStreetDoor(Transform building, DoorShot spec)
        {
            var shell = building.GetComponentInChildren<PlayerHomeExteriorAssetRegistry>(true);
            Transform exteriorLeaf = null;
            foreach (var part in shell.Parts)
            {
                if (part.SourceName is "Recessed Entry Reveals" or "Player Home Entrance Threshold")
                    Hide(part.Renderer.transform);
                if (part.SourceName == "Player Home Entrance Door") exteriorLeaf = part.Renderer.transform;
                if (part.SourceName == "Entry Recess Back Wall") lining = part.Renderer.transform;
                if (part.SourceName == "Player Home Entrance Door Frame" && !enteringStreetDoor) Hide(part.Renderer.transform);
            }
            var exteriorGrip = building.Find("StreetIn Hardware");
            liningPosition = lining.localPosition;
            if (enteringStreetDoor)
            {
                Hide(door.Find("Street Door Leaf"));
                Hide(door.Find("Street Door Hardware"));
                lining.position += Basis * Vector3.forward * .875f;
                MovingLeaf = exteriorLeaf;
                fitting = exteriorGrip;
            }
            else
            {
                Hide(exteriorLeaf);
                Hide(exteriorGrip);
                Hide(lining);
                MovingLeaf = door.Find("Street Door Leaf");
                fitting = door.Find("Street Door Hardware");
            }

            var frame = Pivot(room, "Street door axis", Vector3.zero);
            frame.SetPositionAndRotation(sill, Basis);
            hinge = Pivot(frame, "Street hinge", Vector3.right * spec.hinge);
            lever = Pivot(hinge, "Street spindle", new Vector3(spec.spindle - spec.hinge, spec.grip.y, spec.grip.z));
            var reverse = Pivot(hinge, "Reverse fitting", Vector3.left * spec.hinge);
            reverse.localScale = new Vector3(1f, 1f, -1f);
            var copy = Instantiate(fitting, frame, true);
            copy.SetParent(reverse, false);
            reverseGrip = Pivot(reverse, "Reverse grip", spec.grip);
            freeEdge = Pivot(reverse, "Latch edge", new Vector3(-spec.width * .5f, spec.grip.y, 0f));
            gripPoint = Pivot(lever, "Press", Vector3.right * (spec.grip.x - spec.spindle));
            leafMount = new Mount(MovingLeaf, hinge);
            gripMount = new Mount(fitting, lever);
        }

        // Restore authored local coordinates exactly, including the FBX unit
        // conversion. Repeated visits must not accumulate world-space drift.
        private Mount leafMount, gripMount;
        private readonly struct Mount
        {
            private readonly Transform part, parent;
            private readonly Pose pose;
            private readonly Vector3 scale;

            internal Mount(Transform part, Transform pivot)
            {
                this.part = part;
                parent = part.parent;
                pose = new Pose(part.localPosition, part.localRotation);
                scale = part.localScale;
                part.SetParent(pivot, true);
            }

            internal void Restore()
            {
                if (!part || !parent) return;
                part.SetParent(parent, false);
                part.SetLocalPositionAndRotation(pose.position, pose.rotation);
                part.localScale = scale;
            }
        }

        private float StreetHeight(Vector3 position)
        {
            float y = porch.y;
            if (barEntrance && barEntrance.Forecourt != null)
                y = barEntrance.Forecourt.SampleTop(position);
            if (hillside != null && hillside.TrySampleApproach(new Vector2(position.x, position.z), out float top))
                y = top;
            return y + PlayerFactory.GroundedRootOffset;
        }

        internal void SealStreet()
        {
            if (sealedDoor || !streetJoined) return;
            sealedDoor = true;
            rig?.Restore();
            rig = null;
            hand = 0f;
            leafMount.Restore();
            gripMount.Restore();
            if (lining) lining.localPosition = liningPosition;
            foreach (var part in hidden) if (part) part.SetActive(true);
            if (landingMood)
            {
                landingMood.transform.SetParent(worldOwner, false);
                landingMood.PostProcessVolume.weight = 1f;
                if (landingLight) landingLight.intensity = entryLight * tube.CurrentFactor;
            }
            SetStreetSpill(1f);
            if (daylight)
            {
                var sample = daylight.CurrentSample;
                outsideLight = new DoorLighting(Quaternion.identity, sample);
                outsideLight.BlendTo(outsideLight, 0f, 1f);
                CityDayNightController.BlendSkyFill(sample.NightFactor, 1f);
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fog = cityFog;
                if (cityGrade) cityGrade.weight = cityWeight;
            }
            if (barDoor) RestoreBar();
            else world.Root.SetParent(worldOwner, false);
            room.gameObject.SetActive(false);
            Destroy(room.gameObject);
            if (originalArea != null) player.Motor.ExchangeWalkableArea(originalArea);
            if (capsule)
            {
                capsule.enabled = true;
                CombatCorpseTraversal.NotifyColliderEnabled(capsule);
            }
            player.Motor.CancelInteractionPoseMove();
            if (enteringStreetDoor)
            {
                player.Motor.SetInputEnabled(true);
                player.Interactor.SetInputEnabled(true);
                follow.SetOrbitInputEnabled(previousOrbit);
            }
            Physics.SyncTransforms();
        }

        private float SillDepth => barDoor ? BarDepth : .27f;
        private Vector3 InsideSpawn => barDoor ? barLayout.PlayerSpawn : Layout.StreetSpawn;
        private DayNightVisualSample InteriorLighting => barDoor ? RuntimeSceneSetup.BarLighting : RuntimeSceneSetup.StairwellLighting;
        internal void TrackLanding(StairwellInteriorRoot stairs) => TrackLoops(stairs, null);

        internal void ArriveInside(PlayerRuntime actor, PlayerCameraFollow camera)
        {
            if (barDoor) ReturnBarCast();
            // Map the camera with the same relative pose as the final stride.
            var rotation = Quaternion.Euler(0f, 180f, 0f);
            var map = rotation * Quaternion.Inverse(Basis);
            var eye = InsideSpawn + map * (view.transform.position - streetExit);
            var angle = map * view.transform.rotation;
            float lens = view.fieldOfView;
            streetBasis = rotation;
            sill = nativeDoor + Vector3.back * SillDepth;
            SetLoops(0f);
            player = actor;
            player.Motor.SetInputEnabled(false);
            player.Interactor.SetInputEnabled(false);
            follow = camera;
            follow.SetOrbitInputEnabled(false);
            view = follow.Camera;
            view.transform.SetPositionAndRotation(eye, angle);
            view.fieldOfView = lens;
            SetLandingBounce(0f);
            if (RenderSettings.sun) RenderSettings.sun.shadowStrength = 0f;
        }

        private void ReleaseStreet(bool committed)
        {
            if (haveBounce) SetLandingBounce(1f);
            if (enteringStreetDoor && returning && RenderSettings.sun)
                RenderSettings.sun.shadowStrength = InteriorLighting.ShadowStrength;
            if (waitingAction || waitingHandle) EndListening();
            SealStreet();
            if (follow)
            {
                follow.SetOrbitInputEnabled(true);
                player.Motor.SetInputEnabled(true);
                player.Interactor.SetInputEnabled(true);
            }
            if (committed) return;
            if (barDoor) CancelBarCast();
            EndCitySetup();
            if (sourceSun) sourceSun.enabled = true;
            if (streetJoined && player.Motor)
            {
                if (interaction) interaction.CancelActiveInteraction();
                player.Motor.Teleport(originalPlayer.position);
                player.Motor.transform.rotation = originalPlayer.rotation;
            }
            if (sourceFollow)
            {
                sourceFollow.SetOrbitInputEnabled(previousOrbit);
                var camera = sourceFollow.Camera;
                camera.tag = "MainCamera";
                camera.depth = sourceDepth;
                camera.GetComponent<AudioListener>().enabled = true;
            }
        }
    }
}
