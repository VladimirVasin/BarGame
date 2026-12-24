using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class DoorTransitionRoot : MonoBehaviour
    {
        private DoorShot shot;
        private float startOffset;
        public string ShotId => shot?.id;
        // Not the proportional 0.42 s: DoorCreak lasts 0.48 s with one voice,
        // so an earlier second creak is dropped, not overlapped.
        private const float SecondCreakDelay = 0.50f;

        private Vector3 cameraStartPosition, cameraLookTarget;

        private Light thresholdLight;
        private float thresholdLightIntensity;
        private Sprite blackOpeningSprite;
        private bool isPlaying;
        private float blackOpacity = 1f;

        public bool IsInitialized { get; private set; }
        public bool IsComplete { get; private set; }
        public DoorTransitionDirection Direction { get; private set; }
        public Camera Camera { get; private set; }
        public Transform DoorPivot { get; private set; }
        public Transform HandlePivot { get; private set; }
        public SpriteRenderer OpeningRenderer { get; private set; }
        public float BlackOpacity => blackOpacity;
        public DoorTransitionPose CurrentPose { get; private set; }

        public void Initialize(DoorTransitionDirection direction) =>
            Initialize(direction, DoorShot.Get(DoorShot.Preview(direction)), null, 0f);

        internal void Initialize(DoorTransitionDirection direction, DoorShot view, GameObject prepared, float elapsed)
        {
            if (IsInitialized)
            {
                return;
            }

            GameAudioMixer.ApplyProfile(
                GameAudioProfile.DoorTransition);
            Direction = direction;
            shot = view;
            startOffset = Mathf.Clamp(elapsed, 0f, DoorTransitionTimeline.HandleStartTime);
            cameraStartPosition = new Vector3(view.eye, view.height * .55f,
                -view.height * .62f / Mathf.Tan(view.lens * Mathf.Deg2Rad * .5f));
            cameraLookTarget = new Vector3(0f, view.height * .51f, 0f);
            Camera = RuntimeSceneSetup.EnsureDoorTransition();
            ConfigureEnvironment(direction);
            BuildPresentation(direction, prepared);
            IsInitialized = true;
            IsComplete = false;
            ApplyPose(DoorTransitionTimeline.Evaluate(0f));
        }

        public IEnumerator Play()
        {
            if (!IsInitialized || IsComplete)
            {
                yield break;
            }

            if (isPlaying)
            {
                while (isPlaying)
                {
                    yield return null;
                }

                yield break;
            }

            isPlaying = true;
            bool latchPlayed = false;
            bool firstCreakPlayed = false;
            bool secondCreakPlayed = false;
            float elapsedTime = startOffset;

            ApplyPose(DoorTransitionTimeline.Evaluate(elapsedTime));
            try
            {
                while (elapsedTime < DoorTransitionTimeline.TotalDuration)
                {
                    yield return null;
                    elapsedTime = Mathf.Min(
                        DoorTransitionTimeline.TotalDuration,
                        elapsedTime + Mathf.Max(0f, Time.unscaledDeltaTime));
                    ApplyPose(DoorTransitionTimeline.Evaluate(elapsedTime));

                    if (!latchPlayed &&
                        elapsedTime >=
                        DoorTransitionTimeline.HandleStartTime)
                    {
                        RetroAudio.PlayAt(
                            RetroSfxId.Door,
                            DoorPivot.position + Vector3.up * 1.35f);
                        latchPlayed = true;
                    }

                    if (!firstCreakPlayed &&
                        elapsedTime >=
                        DoorTransitionTimeline.DoorOpenStartTime)
                    {
                        RetroAudio.PlayAt(
                            RetroSfxId.DoorCreak,
                            DoorPivot.position + Vector3.up * 1.40f);
                        firstCreakPlayed = true;
                    }

                    if (!secondCreakPlayed &&
                        elapsedTime >=
                        DoorTransitionTimeline.DoorOpenStartTime +
                        SecondCreakDelay)
                    {
                        RetroAudio.PlayAt(
                            RetroSfxId.DoorCreak,
                            DoorPivot.position + Vector3.up * 1.40f);
                        secondCreakPlayed = true;
                    }
                }

                IsComplete = true;
            }
            finally
            {
                isPlaying = false;
            }
        }

        internal void ForceBlackout()
        {
            CurrentPose = DoorTransitionTimeline.Evaluate(
                DoorTransitionTimeline.TotalDuration);
            blackOpacity = 1f;
            IsComplete = true;
            isPlaying = false;
        }

        private void ConfigureEnvironment(
            DoorTransitionDirection direction)
        {
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight =
                UsesWarmInteriorPalette(direction)
                    ? new Color(0.055f, 0.035f, 0.028f)
                    : new Color(0.030f, 0.050f, 0.047f);
            RenderSettings.reflectionIntensity = 0f;
            DynamicGI.UpdateEnvironment();
        }

        private void BuildPresentation(DoorTransitionDirection direction, GameObject prepared)
        {
            Transform presentation =
                new GameObject("Door Transition Presentation").transform;
            presentation.SetParent(transform, false);

            BuildCamera(presentation);
            BuildLights(presentation, direction);
            BuildVoid(presentation);
            var facing = new GameObject(shot.id).transform;
            facing.SetParent(presentation, false);
            facing.localRotation = Quaternion.Euler(0f, 180f, 0f);
            shot.Build(facing, out Transform leaf, out Transform handle, prepared);
            DoorPivot = leaf;
            HandlePivot = handle;
        }

        private void BuildCamera(Transform parent)
        {
            GameObject cameraObject = Camera.gameObject;
            cameraObject.name = "Door Camera";
            cameraObject.transform.SetParent(parent, false);
            cameraObject.transform.localPosition = cameraStartPosition;
            cameraObject.transform.LookAt(cameraLookTarget);

            Camera.tag = "MainCamera";
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Color.black;
            Camera.fieldOfView = shot.lens;
            Camera.nearClipPlane = 0.05f;
            Camera.farClipPlane = 18f;
            Camera.allowHDR = true;
            Camera.allowMSAA = false;
        }

        private void BuildLights(
            Transform parent,
            DoorTransitionDirection direction)
        {
            Color keyColor =
                UsesWarmInteriorPalette(direction)
                    ? new Color(0.62f, 0.43f, 0.31f)
                    : new Color(0.36f, 0.49f, 0.47f);
            Color beyondColor =
                UsesWarmInteriorPalette(direction)
                    ? new Color(1f, 0.45f, 0.12f)
                    : new Color(0.28f, 0.54f, 0.48f);

            GameObject keyObject = new GameObject("Door Key Light");
            keyObject.transform.SetParent(parent, false);
            keyObject.transform.localRotation =
                Quaternion.Euler(38f, -28f, 0f);
            Light keyLight = keyObject.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = keyColor;
            keyLight.intensity = 1.32f;
            keyLight.shadows = LightShadows.Hard;
            keyLight.shadowStrength = 0.58f;
            RenderSettings.sun = keyLight;

            GameObject thresholdObject =
                new GameObject("Threshold Light");
            thresholdObject.transform.SetParent(parent, false);
            thresholdObject.transform.localPosition =
                new Vector3(0f, 1.38f, 0.58f);
            thresholdObject.transform.localRotation =
                Quaternion.LookRotation(Vector3.back, Vector3.up);
            thresholdLight = thresholdObject.AddComponent<Light>();
            thresholdLight.type = LightType.Spot;
            thresholdLight.color = beyondColor;
            thresholdLight.range = 6f;
            thresholdLight.spotAngle = 82f;
            thresholdLight.innerSpotAngle = 50f;
            thresholdLightIntensity =
                UsesWarmInteriorPalette(direction)
                    ? 2.25f
                    : 1.65f;
            thresholdLight.shadows = LightShadows.Hard;
            thresholdLight.shadowStrength = 0.72f;
        }

        private void BuildVoid(Transform parent)
        {
            CreateBox(
                "Black Void",
                parent,
                new Vector3(0f, 1.55f, 2.15f),
                new Vector3(8f, 6f, 0.20f),
                new Color(0.002f, 0.002f, 0.002f));
            BuildBlackOpening(parent);
            CreateBox(
                "Threshold Floor",
                parent,
                new Vector3(0f, -0.035f, -0.30f),
                new Vector3(5.5f, 0.07f, 4.8f),
                new Color(0.018f, 0.014f, 0.013f));
        }

        private void BuildBlackOpening(Transform parent)
        {
            blackOpeningSprite = Sprite.Create(
                Texture2D.whiteTexture,
                new Rect(0f, 0f, 1f, 1f),
                new Vector2(0.5f, 0.5f),
                1f,
                0u,
                SpriteMeshType.FullRect);
            blackOpeningSprite.name = "Black Door Opening Sprite";

            GameObject opening =
                new GameObject("Black Door Opening");
            opening.transform.SetParent(parent, false);
            opening.transform.localPosition =
                new Vector3(0f, 1.47f, 1.9f);
            opening.transform.localScale =
                new Vector3(1.82f, 2.86f, 1f);

            OpeningRenderer = opening.AddComponent<SpriteRenderer>();
            OpeningRenderer.sprite = blackOpeningSprite;
            OpeningRenderer.color = Color.black;
            OpeningRenderer.shadowCastingMode =
                ShadowCastingMode.Off;
            OpeningRenderer.receiveShadows = false;
            OpeningRenderer.lightProbeUsage =
                LightProbeUsage.Off;
            OpeningRenderer.reflectionProbeUsage =
                ReflectionProbeUsage.Off;
            OpeningRenderer.motionVectorGenerationMode =
                MotionVectorGenerationMode.ForceNoMotion;
        }

        internal void ApplyPose(DoorTransitionPose pose)
        {
            float t = Mathf.InverseLerp(DoorTransitionTimeline.DoorOpenStartTime, shot.finish, pose.ElapsedTime);
            float open = t * t * t * (10f + t * (6f * t - 15f));
            float turn = pose.HandleTurn * (1f - Mathf.SmoothStep(0f, 1f, t * 2.6f));
            CurrentPose = new DoorTransitionPose(pose.ElapsedTime, pose.NormalizedTime, turn,
                open, pose.CameraPush, pose.BlackOpacity, pose.IsComplete);
            blackOpacity = pose.BlackOpacity;
            DoorPivot.localRotation = Quaternion.Euler(0f, shot.swing * open, 0f);
            float press = shot.motion switch
            {
                "lever" => 32f * Mathf.Sign(shot.spindle),
                "latch" => 17f * Mathf.Sign(shot.spindle),
                "knob" => -40f,
                _ => 0f
            };
            HandlePivot.localRotation = Quaternion.Euler(shot.motion == "ring" ? 34f * turn : 0f, 0f, press * turn);
            float push = pose.CameraPush;
            var destination = new Vector3(-shot.hinge * (Mathf.Sign(shot.hinge) == Mathf.Sign(shot.grip.x) ? .46f : -.18f), shot.grip.y + .31f, .28f);
            Camera.transform.localPosition = Vector3.Lerp(cameraStartPosition, destination, push);
            Vector3 aim = Vector3.Lerp(cameraLookTarget, destination + Vector3.forward, push);
            Camera.transform.localRotation = Quaternion.LookRotation(aim - Camera.transform.localPosition);
            Camera.transform.Rotate(0f, 0f, shot.roll * Mathf.Sin(open * Mathf.PI) * (1f - push));
            Camera.fieldOfView = shot.lens + 4f * push;
            thresholdLight.intensity = thresholdLightIntensity * Mathf.Lerp(.24f, 1f, open);
        }

        private static GameObject CreateBox(
            string name,
            Transform parent,
            Vector3 localPosition,
            Vector3 size,
            Color color,
            Material sharedMaterial = null)
        {
            GameObject result = sharedMaterial == null
                ? StairwellAuthoredVisualFactory.CreateBox(
                    name,
                    parent,
                    localPosition,
                    size,
                    color,
                    false)
                : StairwellAuthoredVisualFactory.CreateBox(
                    name,
                    parent,
                    localPosition,
                    size,
                    color,
                    sharedMaterial,
                    false);
            DisableCollider(result);
            return result;
        }

        private static bool UsesWarmInteriorPalette(
            DoorTransitionDirection direction)
        {
            return direction == DoorTransitionDirection.EnterBar ||
                   direction ==
                   DoorTransitionDirection.EnterApartment ||
                   direction == DoorTransitionDirection.EnterChurch ||
                   direction == DoorTransitionDirection.EnterPawnshop;
        }

        private static void DisableCollider(GameObject target)
        {
            Collider primitiveCollider = target.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                primitiveCollider.enabled = false;
            }
        }

        private void OnGUI()
        {
            if (IsInitialized)
            {
                TransitionBlackoutOverlay.Draw(blackOpacity);
            }
        }

        private void OnDestroy()
        {
            if (blackOpeningSprite == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(blackOpeningSprite);
            }
            else
            {
                DestroyImmediate(blackOpeningSprite);
            }
        }
    }
}
