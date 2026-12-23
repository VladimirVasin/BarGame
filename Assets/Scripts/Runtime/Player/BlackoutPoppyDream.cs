using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // A second camera sees only this short-lived set. The street listener and the
    // real fallen body stay at the chosen waking place throughout the interlude.
    internal sealed class BlackoutPoppyDream
    {
        internal const float Seconds = 27f;
        private const int Layer = 27;
        private static readonly int BreathTime = Shader.PropertyToID("_BreathTime");
        private readonly Transform set;
        private readonly Camera street;
        private readonly bool streetEnabled;
        private readonly Material soil;
        private Material petals;
        private readonly Transform picked;
        private readonly VolumeProfile profile;
        private readonly DepthOfField focus;
        private readonly Player3DAssetRegistry body;
        private readonly GroundedArm leftArm, rightArm;
        private readonly Transform spine, chest, head;
        private readonly Vector3 spineRest, chestRest, headRest;
        private readonly Quaternion chestRotation, headRotation;
        private readonly CharacterJointDeformation joints;
        private readonly AnimationClip sleep;
        private readonly Transform veil;
        private readonly AudioSource sound;
        private readonly AudioClip inhale, exhale, rustle;
        private int cue;
        private bool paused;
        internal Camera View { get; }
        internal float Shutter { get; private set; }

        internal static BlackoutPoppyDream TryCreate(Camera street, Player3DCharacterPresentation hero)
        {
            var meadow = Resources.Load<GameObject>("Player/BlackoutPoppies3D");
            var shader = Resources.Load<Shader>("Shaders/BlackoutPoppy");
            if (!street || !hero || !hero.Registry || !meadow || !shader ||
                !hero.Registry.TryGetAnimation("BedSleepLoop", out var rest) || !rest.Clip)
                return null;
            return new BlackoutPoppyDream(street, hero.Registry, meadow, shader, rest.Clip);
        }

        private BlackoutPoppyDream(Camera street, Player3DAssetRegistry real, GameObject meadow, Shader shader, AnimationClip sleep)
        {
            this.street = street;
            this.sleep = sleep;
            streetEnabled = street.enabled;
            set = new GameObject("Poppy field").transform;
            set.position = new Vector3(0f, 1500f, 0f);
            set.gameObject.layer = Layer;
            var field = Object.Instantiate(meadow, set, false);
            petals = new Material(shader);
            petals.SetVector("_FieldOrigin", set.position);
            soil = new Material(petals);
            soil.EnableKeyword("FIELD_SOIL");
            soil.SetTexture("_SoilMap", Resources.Load<Texture2D>("City/Surfaces/CityGroundSoilAlbedo"));
            veil = new GameObject("Drifting petal").transform;
            veil.SetParent(set, false);
            foreach (var part in field.GetComponentsInChildren<MeshRenderer>())
            {
                part.sharedMaterial = part.name == "FieldSoil" ? soil : petals;
                if (part.name == "WakePoppy")
                {
                    picked = part.transform;
                    picked.gameObject.SetActive(false);
                }
                if (part.name == "LastPetal") part.transform.SetParent(veil, true);
            }

            body = Player3DResources.Instantiate(set);
            var clothes = body.GetComponent<PlayerWardrobe>();
            var worn = real.GetComponent<PlayerWardrobe>();
            if (clothes && worn && clothes.IsConfigured && worn.IsConfigured) clothes.RestoreOutfit(worn.CaptureOutfit());
            var appearance = PlayerCorruptionAppearance.Ensure(body);
            PlayerCorruptionAppearance.Ensure(real).CopyAppearanceTo(appearance);
            // This copy has no live character presenter to pose the 3D lids with the atlas.
            const PlayerFacialExpression sleeping = PlayerFacialExpression.ClosedBlink;
            var faceAtlas = new Player3DFaceAtlasPresenter();
            faceAtlas.Configure(body.FaceAtlas);
            faceAtlas.Apply(sleeping, false, appearance.FaceTexture);
            new Player3DFaceDeformation(body.FaceAtlas).Apply(sleeping);
            body.Animator.enabled = false;
            joints = body.GetComponent<CharacterJointDeformation>();
            var hands = body.GetComponent<NpcHandPose>();
            leftArm = new GroundedArm(body, hands, true);
            rightArm = new GroundedArm(body, hands, false);
            foreach (var collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var child in set.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = Layer;
            sleep.SampleAnimation(body.Animator.gameObject, 0f);
            spine = body.Anchors.Spine;
            chest = body.Anchors.Chest;
            head = body.Anchors.Head;
            spineRest = spine.localPosition;
            chestRest = chest.localPosition;
            headRest = head.localPosition;
            chestRotation = chest.localRotation;
            headRotation = head.localRotation;
            var axis = Vector3.ProjectOnPlane(body.Anchors.Head.position - body.Anchors.Pelvis.position, Vector3.up);
            body.transform.rotation = Quaternion.FromToRotation(axis.normalized, Vector3.forward) * body.transform.rotation;
            body.transform.position += set.position + Vector3.up * PlayerCharacterDimensions.SupinePelvisSupportOffset - body.Anchors.Pelvis.position;
            // The disabled Animator never updates the imported standing bounds.
            // All parts remain inside this fixed supine envelope for every shot.
            var sleeperBounds = new Bounds(set.position + Vector3.up * .30f, new Vector3(1.6f,1.3f,2.6f));
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.updateWhenOffscreen = true;
                skin.bounds = sleeperBounds;
            }

            var cameraObject = new GameObject("Field camera", typeof(BarPromenade.Rendering.ScenePresentationExclusion));
            cameraObject.transform.SetParent(set, false);
            View = cameraObject.AddComponent<Camera>();
            View.clearFlags = CameraClearFlags.SolidColor;
            View.backgroundColor = Color.black;
            View.cullingMask = 1 << Layer;
            View.nearClipPlane = .025f;
            View.farClipPlane = 15f;
            View.rect = street.rect;
            View.depth = street.depth + 1f;
            var data = View.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            data.volumeTrigger = View.transform;
            data.volumeLayerMask = 1 << Layer;
            var volume = set.gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(.51f);
            bloom.intensity.Override(.78f);
            bloom.scatter.Override(.78f);
            bloom.clamp.Override(2.6f);
            bloom.maxIterations.Override(5);
            focus = profile.Add<DepthOfField>(true);
            focus.mode.Override(DepthOfFieldMode.Bokeh);
            focus.aperture.Override(1.4f);

            LightAt("Cold key", new Vector3(-1.25f,1.7f,.65f), new Color(.63f,.77f,1f), 7.5f);
            LightAt("Petal bounce", new Vector3(.9f,.62f,-.45f), new Color(.90f,.51f,.51f), 1.15f);
            sound = set.gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
            GameAudioMixer.Route(sound, GameAudioGroup.Master);
            var audio = RetroAudioService.EnsureInstalled();
            inhale = audio.GetClip(RetroSfxId.HomeBedInhale);
            exhale = audio.GetClip(RetroSfxId.HomeBedExhale);
            rustle = audio.GetClip(RetroSfxId.HomeBedCloth);
            street.enabled = false;
            cameraObject.tag = "MainCamera";
            Tick(0f);
        }

        private void LightAt(string name, Vector3 position, Color color, float energy)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(set, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.color = color;
            light.range = 5f;
            light.intensity = energy;
            light.cullingMask = 1 << Layer;
        }

        private void Pose(float seconds)
        {
            // Reset channels which the imported loop may leave unkeyed. A seek,
            // a pause or a second render of the same frame must give the same pose.
            spine.localPosition = spineRest;
            chest.SetLocalPositionAndRotation(chestRest, chestRotation);
            head.SetLocalPositionAndRotation(headRest, headRotation);
            sleep.SampleAnimation(body.Animator.gameObject, Mathf.Repeat(seconds, sleep.length));
            Vector3 skull = head.position;
            Quaternion facing = head.rotation;
            float breath = InhaleWeight(seconds);
            spine.position += Vector3.up * (.009f * breath);
            chest.position += Vector3.up * (.023f * breath);
            chest.rotation = Quaternion.AngleAxis(3.1f * breath, Vector3.right) * chest.rotation;
            // The sternum rises most. The neck follows, the head stays on the soil.
            head.SetPositionAndRotation(skull + Vector3.up * (.002f * breath), facing);
            leftArm.RestOnSoil(set.position.y, body.Anchors.Pelvis.position);
            rightArm.RestOnSoil(set.position.y, body.Anchors.Pelvis.position);
            joints?.ApplyPose();
        }

        private static float InhaleWeight(float seconds)
        {
            // Begin partway through a breath. Follow the same uneven timing as
            // the sound, with a small pause between expansion and release.
            float weight = 1f;
            for (int i = 0; i < BreathTimes.Length && seconds >= BreathTimes[i]; i++)
            {
                bool inhale = (i & 1) != 0;
                float t = Ramp(0f, inhale ? 1.72f : 2.05f, seconds - BreathTimes[i]);
                weight = inhale ? t : 1f - t;
            }
            return weight;
        }

        // Both elbows and the backs of the hands rest on bare earth beside the hips.
        private readonly struct GroundedArm
        {
            private readonly Transform upper, forearm, wrist;
            private readonly float upperLength, lowerLength;
            private readonly Quaternion upperRoll, forearmRoll;
            private readonly AnatomicalHandFrame hand;

            internal GroundedArm(Player3DAssetRegistry rig, NpcHandPose hands, bool left)
            {
                rig.TryGetPart(left ? Player3DAnatomicalPart.LeftUpperArm : Player3DAnatomicalPart.RightUpperArm, out var shoulder);
                rig.TryGetPart(left ? Player3DAnatomicalPart.LeftForearm : Player3DAnatomicalPart.RightForearm, out var elbow);
                rig.TryGetPart(left ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand, out var palm);
                upper = shoulder.Bone;
                forearm = elbow.Bone;
                wrist = palm.Bone;
                hand = hands.GetAnatomicalFrame(left);
                Vector3 palmNormal = wrist.rotation * hand.PalmNormalInHand;
                Vector3 upperAxis = forearm.position - upper.position;
                Vector3 lowerAxis = wrist.position - forearm.position;
                upperLength = upperAxis.magnitude;
                lowerLength = lowerAxis.magnitude;
                upperRoll = Quaternion.Inverse(Quaternion.LookRotation(upperAxis, palmNormal)) * upper.rotation;
                forearmRoll = Quaternion.Inverse(Quaternion.LookRotation(lowerAxis, palmNormal)) * forearm.rotation;
            }

            internal void RestOnSoil(float ground, Vector3 hips)
            {
                Vector3 outward = Vector3.right * Mathf.Sign(upper.position.x - hips.x);
                Vector3 palmNormal = Vector3.up - outward * .38f;
                // Joint centres clear the soil by the thickness of the sleeve and hand.
                Vector3 elbowDirection = ToHeight(Vector3.back + outward * .27f, ground + .041f - upper.position.y, upperLength);
                upper.rotation = Quaternion.LookRotation(elbowDirection, palmNormal) * upperRoll;
                Vector3 wristDirection = ToHeight(Vector3.back + outward * .025f, ground + .019f - forearm.position.y, lowerLength);
                forearm.rotation = Quaternion.LookRotation(wristDirection, palmNormal) * forearmRoll;
                wrist.rotation = hand.ResolveHandRotation(palmNormal, Vector3.ProjectOnPlane(wristDirection, Vector3.up));
            }

            private static Vector3 ToHeight(Vector3 horizontal, float drop, float length)
            {
                float slope = Mathf.Clamp(drop / length, -.99f, .99f);
                return horizontal.normalized * Mathf.Sqrt(1f - slope * slope) + Vector3.up * slope;
            }
        }

        private static float Ramp(float start, float end, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        internal void Tick(float seconds)
        {
            SetPaused(false);
            Pose(seconds);
            petals.SetFloat(BreathTime, seconds);
            Vector3 palm = body.Anchors.LeftGrip.position;
            Vector3 face = body.Anchors.Mouth.position + Vector3.forward * .04f;
            Vector3 target, eye;
            float roll, lens;
            if (seconds < 8f)
            {
                float t = Ramp(0, 8, seconds);
                float side = Mathf.Sign(palm.x - set.position.x);
                target = Vector3.Lerp(palm + new Vector3(side * .66f,.04f,-.15f), palm, t);
                // Finish over the hollow beside the hip. The last stems slide out of
                // the sightline and the resting fingers fill the centre of the frame.
                Vector3 start = palm + new Vector3(side * 1.64f,.24f,-.49f);
                Vector3 end = Vector3.Lerp(body.Anchors.Pelvis.position,palm,.83f) + new Vector3(side*.11f,.29f,-.43f);
                eye = Vector3.Lerp(start,end,t);
                roll = Mathf.Lerp(-4f,-1f,t);
                lens = 39f;
            }
            else if (seconds < 18f)
            {
                float t = Ramp(8, 18, seconds);
                target = set.position + Vector3.up * .10f;
                eye = target + new Vector3(Mathf.Lerp(1.15f,.82f,t),3.6f,-3.1f);
                roll = Mathf.Lerp(4f,1f,t);
                lens = 48f;
            }
            else
            {
                float t = Ramp(18,24,seconds);
                target = face;
                eye = face + new Vector3(Mathf.Lerp(.75f,.38f,t), Mathf.Lerp(.93f,.76f,t), -.36f);
                roll = Mathf.Lerp(-4f,-1f,t);
                lens = 31f;
            }
            var shot = View.transform;
            shot.SetPositionAndRotation(eye, Quaternion.LookRotation(target-eye) * Quaternion.Euler(0,0,roll));
            View.fieldOfView = lens;
            focus.active = GraphicsEffectsSettings.DepthOfFieldEnabled;
            focus.focusDistance.Override(Vector3.Distance(eye,target));
            focus.focalLength.Override(seconds < 8f ? 66f : seconds < 18f ? 40f : 70f);
            veil.gameObject.SetActive(seconds >= 18f);
            if (veil.gameObject.activeSelf)
            {
                float pass = Ramp(24.6f, Seconds, seconds);
                veil.SetPositionAndRotation(shot.TransformPoint(new Vector3(Mathf.Lerp(-.113f,-.033f,pass),-.031f,.115f)),
                    shot.rotation * Quaternion.Euler(-83f,0f,-12f));
                veil.localScale = Vector3.one * Mathf.Lerp(.064f,.115f,pass);
            }
            Shutter = Mathf.Max(1f - Ramp(0f,1.25f,seconds), Ramp(26.35f,Seconds,seconds));
            if (cue < BreathTimes.Length && seconds >= BreathTimes[cue])
            {
                sound.PlayOneShot((cue & 1) == 0 ? exhale : inhale, .45f);
                cue++;
            }
            if (rustleCue < RustleTimes.Length && seconds >= RustleTimes[rustleCue])
            {
                sound.PlayOneShot(rustle, .22f);
                rustleCue++;
            }
        }

        private int rustleCue;
        private static readonly float[] BreathTimes = { .8f, 3.45f, 6.2f, 9f, 11.8f, 14f, 16.4f, 19f, 22.4f, 24.75f };
        private static readonly float[] RustleTimes = { 3.9f, 14f };
        internal void SetPaused(bool value)
        {
            if (value == paused) return;
            paused = value;
            if (value) sound.Pause();
            else sound.UnPause();
        }

        internal BlackoutWakePoppy TakePoppy(AlcoholBlackout owner, Player3DCharacterPresentation hero, PlayerRiseModel rise)
        {
            if (!picked || !hero || !hero.Registry || rise == null) return null;
            var hands = hero.Registry.GetComponent<NpcHandPose>();
            if (!hands || !hands.TryCaptureGrip(owner, false, NpcHandGripKind.Cigarette, true)) return null;

            // Transfer the one loose stem and its pigment, never the field or the dream body.
            picked.SetParent(null, true);
            picked.gameObject.layer = hero.gameObject.layer;
            petals.SetVector("_FieldOrigin", new Vector4(0f, 0f, 0f, 1f));
            var flower = new BlackoutWakePoppy(owner, hands, picked, petals, rise);
            petals = null;
            return flower;
        }

        internal void Dispose()
        {
            if (set) set.gameObject.SetActive(false);
            if (street) street.enabled = streetEnabled;
            Object.Destroy(profile);
            Object.Destroy(petals);
            Object.Destroy(soil);
            if (set) Object.Destroy(set.gameObject);
        }
    }
}
