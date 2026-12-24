using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class HomeBalconySmokingInteraction
    {
        internal const string SmokingBank = "Player/PlayerBalconySmokingActions";
        internal const string PackResource = "Player/BalconyCigarettePack";
        internal const string LighterResource = "Player/BalconyLighter";
        public const string SmokingActionsAssetPath = "Assets/Resources/" + SmokingBank + ".fbx";
        public const string PackAssetPath = "Assets/Resources/" + PackResource + ".fbx";
        public const string LighterAssetPath = "Assets/Resources/" + LighterResource + ".fbx";

        internal const string DeepDrawClip = "BalconyDeepDraw";
        internal const string ExhaleClip = "BalconyExhale";
        private const string RestClip = "BalconySmokeRest";
        private const int ExhaleFrames = 56;
        private const float ExhaleFramesPerSecond = 24f;
        private const float RestBeforeDraw = .78f;
        private const float FirstStrikeContact = .714f;
        private const float SecondStrikeContact = .814f;
        internal const float FilterInsertionDepth = .009f;
        internal static readonly Color ColdEmberColor = new Color(.26f, .22f, .19f);
        internal static readonly Color LitEmberColor = new Color(.92f, .14f, .025f);
        private static readonly float[] DrawDurations = { 4.4f, 4.8f, 5.3f, 5.8f };
        private static readonly (float Time, int Count, float Strength)[] ExhalePuffs =
        {
            (.263f, 3, 1f), (.31f, 3, .98f), (.36f, 3, .93f),
            (.413f, 3, .86f), (.467f, 2, .77f), (.525f, 2, .67f)
        };
        private static readonly (float Progress, RetroSfxId Cue)[] LightingCues =
        {
            (.142f, RetroSfxId.BalconyPackDraw),
            (.358f, RetroSfxId.BalconyCigaretteDraw),
            (FirstStrikeContact, RetroSfxId.BalconyLighterStrike),
            (SecondStrikeContact, RetroSfxId.BalconyLighterIgnite)
        };
        private static readonly PlayerAnimatedInteractionDefinition[] Draws =
            Array.ConvertAll(DrawDurations, duration => new PlayerAnimatedInteractionDefinition(
                DeepDrawClip, RestClip, ExhaleClip,
                enterFrameCount: 120, enterFramesPerSecond: 120f / duration,
                loopFrameCount: 1, loopFramesPerSecond: 12f,
                exitFrameCount: ExhaleFrames, exitFramesPerSecond: ExhaleFramesPerSecond));
        private static readonly PlayerAnimatedInteractionDefinition FirstExhale =
            new PlayerAnimatedInteractionDefinition(ExhaleClip, RestClip, RestClip,
                enterFrameCount: ExhaleFrames, enterFramesPerSecond: ExhaleFramesPerSecond,
                loopFrameCount: 1, loopFramesPerSecond: 12f, exitFrameCount: 1);

        private Player3DCharacterPresentation smokingVisual;
        private Transform mouthContact, leftUpperArm, leftForearm, leftWrist, leftGrip, pelvis;
        private GameObject cigarettePack, lighter;
        private Transform packedFilter, lighterFlame, lighterSpark, lighterWheel;
        private AnatomicalHandFrame leftHandFrame, rightHandFrame;
        private Quaternion packWristInHero, lighterWristInHero, lighterWheelRest;
        private Vector3 packContactInWrist, packUpInWrist, lighterContactInWrist, flameInWrist;
        private Renderer emberRenderer;
        private System.Random drawRandom;
        private int drawVariant = -1;
        private int completedDraws;
        private int nextExhalePuff;
        private int nextLightingCue;
        private bool lightingAudioPaused;
        private float thumbStrikeWeight;
        private bool drawHeard;
        private bool firstExhalePending, playingFirstExhale, playingDraw, lit, pursingLips, cigaretteInPackPose;

        internal bool PackVisible => cigarettePack != null && cigarettePack.activeSelf;
        internal bool LighterVisible => lighter != null && lighter.activeSelf;
        internal bool LighterFlameVisible => LighterVisible && lighterFlame.gameObject.activeSelf;
        internal bool LighterSparkVisible => LighterVisible && lighterSpark.gameObject.activeSelf;
        internal bool IsCigaretteLit => lit;
        internal Transform PackedFilter => packedFilter;
        internal int LightingCueCount { get; private set; }
        internal float ActiveDrawDuration => playingDraw ? DrawDurations[drawVariant] : 0f;
        internal Vector3 FilterEnd =>
            cigaretteProp.transform.TransformPoint(Vector3.up * CigaretteBaseY);

        private void PrepareLightingAndDraw(Player3DCharacterPresentation visual, Transform mouth)
        {
            smokingVisual = visual;
            mouthContact = mouth;
            Player3DAssetRegistry registry = visual.Registry;
            if (!registry.RegisterRuntimeAnimationBank(SmokingBank, "smoking") ||
                !registry.TryGetAnimation(definition.EnterClipName, out _) ||
                !registry.TryGetAnimation(definition.LoopClipName, out _) ||
                !registry.TryGetAnimation(DeepDrawClip, out _) ||
                !registry.TryGetAnimation(ExhaleClip, out _))
                throw new InvalidOperationException("The balcony smoking action bank is incomplete.");

            Transform Bone(Player3DAnatomicalPart part) =>
                registry.TryGetPart(part, out var binding) ? binding.Bone : null;
            leftUpperArm = Bone(Player3DAnatomicalPart.LeftUpperArm);
            leftForearm = Bone(Player3DAnatomicalPart.LeftForearm);
            leftWrist = Bone(Player3DAnatomicalPart.LeftHand);
            leftGrip = registry.Anchors.LeftGrip;
            pelvis = registry.Anchors.Pelvis;
            if (leftUpperArm == null || leftForearm == null || leftWrist == null || leftGrip == null || pelvis == null)
                throw new InvalidOperationException("Balcony smoking requires the production left arm and grip.");
            leftHandFrame = handPose.GetAnatomicalFrame(true);
            rightHandFrame = handPose.GetAnatomicalFrame(false);

            cigarettePack = CreateLightingProp(PackResource, leftGrip);
            lighter = CreateLightingProp(LighterResource, leftGrip);
            packedFilter = ResolvePropAnchor(cigarettePack, "SOCKET_Filter");
            lighterFlame = ResolvePropAnchor(lighter, "LighterFlame");
            lighterSpark = ResolvePropAnchor(lighter, "LighterSpark");
            lighterWheel = ResolvePropAnchor(lighter, "LighterWheel");
            lighterWheelRest = lighterWheel.localRotation;
            // The pack rests across the palm. The narrower lighter sits closer to
            // the heel of the thumb, so its wheel is reachable with the fingers curled.
            packContactInWrist = leftHandFrame.CylinderCentreInHand;
            lighterContactInWrist = packContactInWrist - leftHandFrame.PalmNormalInHand * .011f +
                leftHandFrame.ThumbDirectionInHand * .013f;
            packWristInHero = MountLightingProp(cigarettePack, packContactInWrist, new Vector3(.74f, .08f, .67f));
            lighterWristInHero = MountLightingProp(lighter, lighterContactInWrist, new Vector3(.69f, .56f, .63f));
            Transform packTop = ResolvePropAnchor(cigarettePack, "SOCKET_Top");
            Transform packGrip = ResolvePropAnchor(cigarettePack, "SOCKET_Grip");
            packUpInWrist = Quaternion.Inverse(leftWrist.rotation) * (packTop.position - packGrip.position).normalized;
            FitLighterThumbContact();
            flameInWrist = Quaternion.Inverse(leftWrist.rotation) * (lighterFlame.position - leftWrist.position);
            lighterFlame.gameObject.SetActive(false);
            lighterSpark.gameObject.SetActive(false);
            emberRenderer = cigaretteEmber.GetComponent<Renderer>();
            drawRandom ??= new System.Random(unchecked(GameSessionState.CitySeed * 397 ^ Environment.TickCount));
            ResetLightingAndDraw();
        }

        internal static GameObject CreateLightingProp(string path, Transform grip)
        {
            GameObject prefab = Resources.Load<GameObject>(path);
            if (prefab == null)
                throw new InvalidOperationException($"Missing balcony smoking prop at {path}.");

            GameObject prop = Instantiate(prefab, grip, false);
            prop.transform.localScale = Vector3.Scale(prop.transform.localScale, InverseScale(grip.lossyScale));
            foreach (MeshRenderer part in prop.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool emissive = part.name is "LighterFlame" or "LighterSpark";
                part.sharedMaterial = emissive ? CityNightResources.EmissiveMaterial : RuntimePrimitiveFactory.DefaultMaterial;
                Color color = part.name switch
                {
                    "PackBody" or "PackBack" or "PackBottom" or "PackLeft" or "PackRight" => new Color(.71f, .66f, .52f),
                    "PackCollar" => new Color(.39f, .34f, .27f),
                    "PackFoil" => new Color(.58f, .54f, .49f),
                    "LighterBody" => new Color(.32f, .20f, .16f),
                    "LighterFlame" => new Color(1f, .49f, .12f),
                    "LighterSpark" => new Color(1f, .70f, .35f),
                    _ => new Color(.48f, .45f, .41f)
                };
                RuntimePrimitiveFactory.SetColor(part, color);
            }
            prop.SetActive(false);
            return prop;
        }

        internal static Transform ResolvePropAnchor(GameObject prop, string name)
        {
            Transform anchor = prop.transform.Find(name);
            if (anchor == null)
                throw new InvalidOperationException($"Missing {name} on {prop.name}.");
            return anchor;
        }

        private Quaternion MountLightingProp(GameObject prop, Vector3 contactInWrist, Vector3 distalInHero)
            => MountLightingProp(prop, leftWrist, leftHandFrame, contactInWrist, distalInHero);

        internal static Quaternion MountLightingProp(GameObject prop, Transform wrist,
            AnatomicalHandFrame frame, Vector3 contactInWrist, Vector3 distalInHero)
        {
            Transform grip = ResolvePropAnchor(prop, "SOCKET_Grip");
            Transform top = ResolvePropAnchor(prop, "SOCKET_Top");
            Transform front = ResolvePropAnchor(prop, "SOCKET_Front");
            Quaternion wristInHero = frame.ResolveHandRotation(Vector3.Cross(Vector3.up, distalInHero), distalInHero);
            Quaternion propInHero = Quaternion.LookRotation(Vector3.right + Vector3.forward * .55f, Vector3.up);
            Quaternion mounted = wrist.rotation * Quaternion.Inverse(wristInHero) * propInHero;
            Quaternion imported = Quaternion.LookRotation(front.position - grip.position, top.position - grip.position);
            prop.transform.rotation = mounted * Quaternion.Inverse(imported) * prop.transform.rotation;
            prop.transform.position += wrist.position + wrist.rotation * contactInWrist - grip.position;
            return wristInHero;
        }

        private void FitLighterThumbContact()
        {
            handPose.MeasureCylindricalThumbTravel(true, out Vector3 open, out Vector3 curled);
            Vector3 travel = curled - open;
            Vector3 wheel = Quaternion.Inverse(leftWrist.rotation) * (lighterWheel.position - leftWrist.position);
            thumbStrikeWeight = Mathf.Clamp(Vector3.Dot(wheel - open, travel) / Mathf.Max(.000001f, travel.sqrMagnitude), .68f, 1f);
            Vector3 pad = Vector3.Lerp(open, curled, thumbStrikeWeight);
            Vector3 rim = wheel - travel.normalized * .004f;
            Vector3 correction = Vector3.ClampMagnitude(pad - rim, .006f);
            lighter.transform.position += leftWrist.rotation * correction;
            lighterContactInWrist += correction;
        }

        private void UpdateSmokingBeats()
        {
            if (controller.Phase != PlayerAnimatedInteractionPhase.Looping || controller.IsNestedLoopActionActive)
                return;

            playingFirstExhale = false;
            if (firstExhalePending && !exitQueued)
            {
                if (controller.BeginNestedLoopAction(FirstExhale))
                {
                    firstExhalePending = false;
                    playingFirstExhale = true;
                    nextExhalePuff = 0;
                }
                return;
            }
            if (playingDraw)
            {
                completedDraws++;
                playingDraw = false;
            }
            if (exitQueued || controller.PhaseProgress < RestBeforeDraw || TryGetAshFlick(out _, out _))
                return;

            int next = drawVariant < 0
                ? drawRandom.Next(Draws.Length)
                : (drawVariant + 1 + drawRandom.Next(Draws.Length - 1)) % Draws.Length;
            if (controller.BeginNestedLoopAction(Draws[next]))
            {
                drawVariant = next;
                playingDraw = true;
                drawHeard = false;
                nextExhalePuff = 0;
            }
        }

        private void ApplyLightingAndDrawContacts()
        {
            bool entering = controller.Phase == PlayerAnimatedInteractionPhase.Entering;
            float progress = controller.ClipProgress;
            RestoreCigaretteSocketPose();
            SetPropVisible(cigarettePack, entering && progress >= .13f && progress < .49f);
            SetPropVisible(lighter, entering && progress >= .52f && progress < .93f);
            SetPropVisible(lighterSpark.gameObject, entering && progress >= FirstStrikeContact && progress < .73f);
            SetPropVisible(lighterFlame.gameObject, entering && progress >= SecondStrikeContact && progress < .886f);
            if (entering && progress >= .823f)
                SetEmberLit(true);

            float lipWeight = 0f;
            float lightingPucker = 0f;
            if (entering)
            {
                float packGrip = ContactWeight(progress, .075f, .13f, .49f, .515f);
                float lighterHold = ContactWeight(progress, .49f, .52f, .93f, .96f);
                float thumbStroke = ContactWeight(progress, .693f, FirstStrikeContact, .721f, .751f) +
                    ContactWeight(progress, .792f, SecondStrikeContact, .824f, .851f);
                float lighterThumb = Mathf.Lerp(thumbStrikeWeight - .43f, thumbStrikeWeight, thumbStroke);
                handPose.SetOwnedGrip(this, true, Mathf.Max(packGrip * .80f, lighterHold * .80f),
                    Mathf.Max(packGrip * .80f, lighterHold * lighterThumb));
                lightingPucker = ContactWeight(progress, .655f, FirstStrikeContact, .722f, .766f) * .78f +
                    ContactWeight(progress, .778f, SecondStrikeContact, .849f, .899f);
                PresentPack(progress);
                lipWeight = ContactWeight(progress, .525f, .625f, .895f, .96f);
                PullCigaretteFromPack(progress);
            }
            else if (playingDraw && controller.NestedLoopActionPhase == PlayerAnimatedInteractionPhase.Entering)
            {
                lipWeight = ContactWeight(controller.NestedLoopActionClipProgress, .36f, .47f, .70f, .82f);
                if (!drawHeard && lipWeight > .72f)
                {
                    drawHeard = true;
                    RetroAudio.PlayAt(RetroSfxId.Puff, mouthContact.position);
                }
            }

            if (lipWeight > 0f)
            {
                Quaternion aim = Quaternion.FromToRotation(cigaretteProp.transform.up, mouthContact.up) * ashHand.rotation;
                Quaternion wrist = Quaternion.RotateTowards(ashHand.rotation, aim, 16f);
                Vector3 target = mouthContact.position - mouthContact.up * FilterInsertionDepth;
                if (!entering)
                    target = FilterEnd + Vector3.ClampMagnitude(target - FilterEnd, .038f);
                ReachRightHand(target, wrist, ashForearm.position, lipWeight);
            }
            bool exhaling = TryGetExhaleProgress(out float exhaleProgress);
            SetPursedLips(lipWeight > .85f || exhaling && exhaleProgress is >= .21f and < .72f);
            if (entering && pursingLips)
                smokingVisual.SetContextualMouth(this, Mathf.Lerp(15f, 5f, lightingPucker),
                    Mathf.Lerp(43f, 96f, lightingPucker));
            if (exhaling)
                EmitExhalePuffs(exhaleProgress);

            if (entering)
                PresentLighter(progress);
            UpdateLightingAudio(entering, progress);
        }

        private void UpdateLightingAudio(bool entering, float progress)
        {
            bool paused = GameTimeScaleRuntime.IsPaused || AudioListener.pause;
            if (lightingAudioPaused != paused)
            {
                lightingAudioPaused = paused;
                RetroAudioService.Instance?.SetPresentationPaused(this, paused);
            }
            if (paused || !entering) return;

            while (nextLightingCue < LightingCues.Length && progress >= LightingCues[nextLightingCue].Progress)
            {
                var cue = LightingCues[nextLightingCue++];
                // A skipped contact is never replayed on the later pose after a hitch.
                if (progress - cue.Progress > .025f) continue;
                Vector3 position = cue.Cue == RetroSfxId.BalconyPackDraw ? packedFilter.position :
                    cue.Cue == RetroSfxId.BalconyCigaretteDraw ? FilterEnd : lighterWheel.position;
                object previous = RetroAudio.SetPresentationCueOwner(this);
                try
                {
                    if (RetroAudio.PlayAt(cue.Cue, position)) LightingCueCount++;
                }
                finally { RetroAudio.SetPresentationCueOwner(previous); }
            }
        }

        private void PresentPack(float progress)
        {
            float weight = ContactWeight(progress, .035f, .125f, .49f, .515f);
            if (weight <= 0f)
                return;

            float lift = ContactWeight(progress, .13f, .246f, .432f, .49f);
            Vector3 up = playerRoot.up;
            Vector3 shown = pelvis.position - playerRoot.right * .095f + playerRoot.forward * .28f + up * .315f;
            // Move outward across the jacket seam before lifting, then settle as
            // the other hand takes the cigarette. Reverse the path on the return.
            Vector3 grip = Vector3.Lerp(JacketPocket, shown, lift) + playerRoot.forward * (.23f * lift * (1f - lift));
            Quaternion wrist = playerRoot.rotation * Quaternion.AngleAxis(22f * (1f - lift), Vector3.right) * packWristInHero;
            ReachLeftHand(grip - wrist * packContactInWrist, wrist, weight);
        }

        private void PullCigaretteFromPack(float progress)
        {
            if (!PackVisible)
                return;
            Vector3 abovePack = leftWrist.rotation * packUpInWrist;
            float lift = SmoothGrip(Mathf.InverseLerp(.346f, .437f, progress));
            float clear = SmoothGrip(Mathf.InverseLerp(.421f, .47f, progress));
            Vector3 filter = packedFilter.position + abovePack * (.094f * lift) + playerRoot.right * (.028f * clear);
            float weight = ContactWeight(progress, .242f, .322f, .437f, .495f);
            Transform prop = cigaretteProp.transform;
            // Keep the pinch axis on the filter and tip the back of the hand
            // toward the reach. A shortest-arc rotation of the prop alone can
            // turn the wrist the wrong way as the cigarette becomes vertical.
            Vector3 axisInWrist = Quaternion.Inverse(ashHand.rotation) * prop.up;
            Vector3 distal = Vector3.ProjectOnPlane(rightHandFrame.FingerDirectionInHand, axisInWrist);
            if (distal.sqrMagnitude < .04f)
                distal = rightHandFrame.ThumbDirectionInHand;
            Vector3 inward = playerRoot.forward * .60f - playerRoot.right;
            Quaternion align = Quaternion.LookRotation(-abovePack, inward) *
                Quaternion.Inverse(Quaternion.LookRotation(axisInWrist, distal));
            Quaternion wrist = Quaternion.Slerp(align, ashHand.rotation, clear);
            if (weight > 0f)
            {
                Vector3 elbow = ashUpperArm.position + playerRoot.right * .17f - playerRoot.up * .25f;
                ReachRightHand(filter, wrist, elbow, weight);
            }

            float inPack = 1f - SmoothGrip(Mathf.InverseLerp(.346f, .397f, progress));
            if (inPack > 0f)
            {
                Quaternion upright = Quaternion.FromToRotation(prop.up, -abovePack) * prop.rotation;
                Quaternion rotation = Quaternion.Slerp(prop.rotation, upright, inPack);
                Vector3 filterOffset = prop.TransformVector(Vector3.up * CigaretteBaseY);
                Vector3 offset = rotation * Quaternion.Inverse(prop.rotation) * filterOffset;
                prop.SetPositionAndRotation(Vector3.Lerp(FilterEnd, filter, inPack) - offset, rotation);
                cigaretteInPackPose = true;
            }
        }

        private void RestoreCigaretteSocketPose()
        {
            if (!cigaretteInPackPose)
                return;
            if (cigaretteProp != null)
                cigaretteProp.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            cigaretteInPackPose = false;
        }

        private void ReachRightHand(Vector3 filter, Quaternion wrist, Vector3 elbow, float weight)
        {
            Vector3 offset = Quaternion.Inverse(ashHand.rotation) * (FilterEnd - ashHand.position);
            LimbTwoBoneIk.Solve(ashUpperArm, ashForearm, ashHand, filter - wrist * offset,
                wrist, elbow, weight, .999f, true);
        }

        private Vector3 JacketPocket =>
            pelvis.position - playerRoot.right * .205f + playerRoot.forward * .09f + playerRoot.up * .16f;

        private void PresentLighter(float progress)
        {
            float weight = ContactWeight(progress, .49f, .52f, .93f, .965f);
            if (weight <= 0f)
                return;

            float reach = ContactWeight(progress, .533f, .698f, .885f, .93f);
            float retreat = ContactWeight(progress, .728f, .759f, .782f, .813f);
            float rolls = SmoothGrip(Mathf.InverseLerp(FirstStrikeContact - .008f, .726f, progress)) +
                SmoothGrip(Mathf.InverseLerp(SecondStrikeContact - .008f, .830f, progress));
            lighterWheel.localRotation = lighterWheelRest * Quaternion.AngleAxis(-75f * rolls, Vector3.right);
            Vector3 above = playerRoot.up;
            Vector3 flame = cigaretteEmber.position - above * (.004f + .040f * retreat) -
                playerRoot.right * (.024f * retreat);
            Quaternion wrist = playerRoot.rotation * Quaternion.AngleAxis(27f * (1f - reach) + 10f * retreat, Vector3.right) *
                lighterWristInHero;
            Vector3 pocket = JacketPocket - wrist * lighterContactInWrist +
                playerRoot.forward * (.18f * reach * (1f - reach));
            ReachLeftHand(Vector3.Lerp(pocket, flame - wrist * flameInWrist, reach), wrist, weight);
        }

        private bool TryGetExhaleProgress(out float progress)
        {
            progress = controller.NestedLoopActionClipProgress;
            return playingFirstExhale && controller.NestedLoopActionPhase == PlayerAnimatedInteractionPhase.Entering ||
                playingDraw && controller.NestedLoopActionPhase == PlayerAnimatedInteractionPhase.Exiting;
        }

        private void EmitExhalePuffs(float progress)
        {
            while (nextExhalePuff < ExhalePuffs.Length && progress >= ExhalePuffs[nextExhalePuff].Time)
            {
                var puff = ExhalePuffs[nextExhalePuff];
                if (!exhaleEffect.EmitManualPuff(puff.Count, nextExhalePuff == 0, puff.Strength))
                    return;
                if (nextExhalePuff == 0) RetroAudio.PlayAt(RetroSfxId.SmokeOut, mouthContact.position);
                nextExhalePuff++;
            }
        }

        private void ReachLeftHand(Vector3 wristTarget, Quaternion wrist, float weight)
        {
            Vector3 handDirection = wrist * leftHandFrame.FingerDirectionInHand;
            Vector3 elbow = wristTarget - handDirection * Vector3.Distance(leftForearm.position, leftWrist.position) -
                playerRoot.right * .09f - playerRoot.up * .12f;
            LimbTwoBoneIk.Solve(leftUpperArm, leftForearm, leftWrist, wristTarget,
                wrist, elbow, weight, LimbTwoBoneIk.DefaultReachFraction, true);
        }

        private static float ContactWeight(float progress, float start, float full, float release, float end) =>
            SmoothGrip(Mathf.InverseLerp(start, full, progress)) *
            (1f - SmoothGrip(Mathf.InverseLerp(release, end, progress)));

        private static void SetPropVisible(GameObject prop, bool visible)
        {
            if (prop != null && prop.activeSelf != visible)
                prop.SetActive(visible);
        }

        private void SetPursedLips(bool pursed)
        {
            if (pursed == pursingLips)
                return;
            if (pursed)
                pursingLips = smokingVisual.TrySetContextualFacialExpression(this, PlayerFacialExpression.Spit);
            else
            {
                smokingVisual?.ReleaseContextualFacialExpression(this);
                pursingLips = false;
            }
        }

        private void SetEmberLit(bool value)
        {
            if (lit == value || emberRenderer == null)
                return;
            lit = value;
            emberRenderer.sharedMaterial = lit ? CityNightResources.EmissiveMaterial : RuntimePrimitiveFactory.DefaultMaterial;
            RuntimePrimitiveFactory.SetColor(emberRenderer, lit ? LitEmberColor : ColdEmberColor);
        }

        private void ResetLightingAndDraw()
        {
            SetPropVisible(cigarettePack, false);
            SetPropVisible(lighter, false);
            SetPursedLips(false);
            SetEmberLit(false);
            RestoreCigaretteSocketPose();
            completedDraws = 0;
            nextLightingCue = LightingCueCount = 0;
            lightingAudioPaused = false;
            RetroAudioService.Instance?.ReleasePresentation(this);
            firstExhalePending = true;
            playingFirstExhale = playingDraw = false;
            nextExhalePuff = 0;
        }

        private void ReleaseLightingProps()
        {
            ResetLightingAndDraw();
            DestroyPresentationProp(cigarettePack);
            DestroyPresentationProp(lighter);
            cigarettePack = lighter = null;
            packedFilter = lighterFlame = lighterSpark = lighterWheel = null;
            emberRenderer = null;
            smokingVisual = null;
        }
    }
}
