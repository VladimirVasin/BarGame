using UnityEngine;
using static BarPromenade.HomeBalconySmokingInteraction;

namespace BarPromenade
{
    public sealed partial class PlayerStreetSmokingController
    {
        private const string LightClip = "BalconyLight";
        private static readonly Color DrawEmber = new(.98f, .29f, .075f);
        private NpcHandPose hands;
        private Transform upper, forearm, wrist, leftUpper, leftForearm, leftWrist;
        private Transform socket, mouth, pelvis, rightKnee;
        private GameObject pack, lighter;
        private Transform packedFilter, flame, spark, wheel;
        private Quaternion packWrist, lightWrist, wheelRest;
        private Vector3 packContact, lighterFlameInWrist;
        private HomeBalconySmokingExhaleEffect exhale;
        private Transform cigarette, paper, ember, ash;
        private Renderer emberRenderer;
        private Vector3 paperScale, tipScale;
        private Vector3 throwWristStart;
        private Quaternion throwWristRotation;
        private float clipLength;
        private int nextCue;
        private bool ready, ownsRightGrip, ownsLeftGrip;

        private bool Prepare()
        {
            if (!ready && !PrepareSharedProps()) return false;
            if (!AcquireClip(LightClip)) return false;
            ownsRightGrip = hands.TryCaptureGrip(this, false, NpcHandGripKind.Cigarette, exclusive: true);
            ownsLeftGrip = ownsRightGrip && hands.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical, exclusive: true);
            if (!ownsLeftGrip)
            {
                ReleasePose();
                return false;
            }

            cigarette = new GameObject("Street Cigarette").transform;
            cigarette.SetParent(socket, false);
            cigarette.localScale = InverseScale(socket.lossyScale);
            var longPart = new Vector3(.008f, .035f, .008f);
            var shortPart = new Vector3(.008f, .004f, .008f);
            paper = CreateCigarettePart(cigarette, "Paper", "Paper", longPart, new Color(.87f, .84f, .76f));
            Transform filter = CreateCigarettePart(cigarette, "Paper", "Filter", longPart, new Color(.56f, .35f, .22f));
            ember = CreateCigarettePart(cigarette, "Ember", "Ember", shortPart, ColdEmberColor);
            ash = CreateCigarettePart(cigarette, "Ember", "Ash", shortPart, new Color(.40f, .37f, .34f));
            paperScale = MetreScale(paper);
            tipScale = MetreScale(ember);
            emberRenderer = ember.GetComponent<Renderer>();
            SetCigarettePart(filter, paperScale, CigaretteDiameter, CigaretteBaseY, CigaretteFilterLength);
            RefreshBurn();
            cigarette.gameObject.SetActive(false);
            nextCue = 0;
            return true;
        }

        private bool PrepareSharedProps()
        {
            Player3DAssetRegistry registry = visual.Registry;
            if (!registry.RegisterRuntimeAnimationBank(SmokingBank, "smoking") ||
                !registry.TryGetAnimation(LightClip, out _) || !registry.TryGetAnimation(DeepDrawClip, out _))
                return false;

            Transform Bone(Player3DAnatomicalPart part) => registry.TryGetPart(part, out var binding) ? binding.Bone : null;
            upper = Bone(Player3DAnatomicalPart.RightUpperArm);
            forearm = Bone(Player3DAnatomicalPart.RightForearm);
            wrist = Bone(Player3DAnatomicalPart.RightHand);
            leftUpper = Bone(Player3DAnatomicalPart.LeftUpperArm);
            leftForearm = Bone(Player3DAnatomicalPart.LeftForearm);
            leftWrist = Bone(Player3DAnatomicalPart.LeftHand);
            rightKnee = Bone(Player3DAnatomicalPart.RightShin);
            socket = registry.Anchors.RightCigarette;
            mouth = registry.Anchors.Mouth;
            pelvis = registry.Anchors.Pelvis;
            hands = registry.GetComponent<NpcHandPose>();
            if (upper == null || forearm == null || wrist == null || leftUpper == null ||
                leftForearm == null || leftWrist == null || socket == null || mouth == null || pelvis == null || rightKnee == null ||
                registry.Anchors.LeftGrip == null || hands == null) return false;

            pack = CreateLightingProp(PackResource, registry.Anchors.LeftGrip);
            lighter = CreateLightingProp(LighterResource, registry.Anchors.LeftGrip);
            packedFilter = ResolvePropAnchor(pack, "SOCKET_Filter");
            flame = ResolvePropAnchor(lighter, "LighterFlame");
            spark = ResolvePropAnchor(lighter, "LighterSpark");
            wheel = ResolvePropAnchor(lighter, "LighterWheel");
            wheelRest = wheel.localRotation;
            AnatomicalHandFrame frame = hands.GetAnatomicalFrame(true);
            packContact = frame.CylinderCentreInHand;
            Vector3 lighterContact = packContact - frame.PalmNormalInHand * .011f + frame.ThumbDirectionInHand * .013f;
            packWrist = MountLightingProp(pack, leftWrist, frame, packContact, new Vector3(.74f, .08f, .67f));
            lightWrist = MountLightingProp(lighter, leftWrist, frame, lighterContact, new Vector3(.69f, .56f, .63f));
            lighterFlameInWrist = Quaternion.Inverse(leftWrist.rotation) * (flame.position - leftWrist.position);

            exhale = gameObject.AddComponent<HomeBalconySmokingExhaleEffect>();
            exhale.InitializeManual(mouth);
            ready = true;
            return true;
        }

        private bool AcquireClip(string clipName)
        {
            if (!visual.Registry.TryGetAnimation(clipName, out var binding) ||
                !visual.TryAcquireEquipmentPose(this, clipName, rightArmOnly: clipName == DeepDrawClip)) return false;
            clipLength = binding.Clip.length;
            return true;
        }

        private bool drawHeard;

        private bool StartDraw()
        {
            if (!AcquireClip(DeepDrawClip)) return false;
            drawHeard = exhaled = false;
            StartPhase(SmokingPhase.Drawing);
            return true;
        }

        private float progress, clipProgress, clipWeight;
        private bool allowEvents;
        internal float LeftHandContact => Phase == SmokingPhase.Lighting ? clipWeight : 0f;

        private bool SamplePose(float next, bool advance)
        {
            progress = next;
            allowEvents = advance;
            clipProgress = Phase == SmokingPhase.Drawing ? DrawClipProgress(progress) : progress;
            clipWeight = Phase switch
            {
                SmokingPhase.Lighting => Window(progress, 0f, .10f, .92f, 1f),
                SmokingPhase.Drawing => Window(clipProgress, 0f, .33f, .72f, 1f),
                _ => 0f
            };
            return visual.SampleEquipmentPose(this, clipProgress * clipLength, clipWeight);
        }

        private bool Present()
        {
            if (interaction.AllowsHandEquipment) interaction.RefreshActiveClipAlignment();

            if (Phase == SmokingPhase.Throwing)
            {
                PresentThrow(progress, allowEvents);
                return true;
            }

            bool lighting = Phase == SmokingPhase.Lighting;
            pack.SetActive(lighting && progress is >= .075f and < .49f);
            lighter.SetActive(lighting && progress is >= .50f and < .96f);
            if (ownsLeftGrip) hands.SetOwnedGrip(this, true, pack.activeSelf || lighter.activeSelf ? .8f : 0f);
            if (pack.activeSelf) PresentPack(progress);
            cigarette.gameObject.SetActive(!lighting || progress >= .322f);
            cigarette.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            float hold = lighting ? Ease(.32f, .36f, progress) : 1f;
            hands.SetOwnedGrip(this, false, hold * (1f - .35f * visual.HandWithdrawal));
            if (lighting && progress is >= .322f and < .41f) PresentPackExtraction(progress);

            float lip = lighting
                ? Window(progress, .525f, .625f, .895f, .96f)
                : Phase == SmokingPhase.Drawing ? Window(clipProgress, .31f, .47f, .70f, .91f) : 0f;
            if (!lighting || progress >= .93f)
                SolveCarry((1f - clipWeight) * (lighting ? Ease(.93f, 1f, progress) : 1f));
            lip *= 1f - visual.HandWithdrawal;
            if (allowEvents && Phase == SmokingPhase.Drawing && !drawHeard && lip > .72f)
            {
                drawHeard = true;
                RetroAudio.PlayAt(RetroSfxId.Puff, cigarette.position);
            }
            if (lip > 0f)
            {
                Quaternion aimed = Quaternion.FromToRotation(cigarette.up, mouth.up) * wrist.rotation;
                ReachFilter(mouth.position - mouth.up * FilterInsertionDepth, aimed, lip);
            }

            if (visual.HandWithdrawal > 0f && cigarette.gameObject.activeSelf)
                SolveCarry(visual.HandWithdrawal);

            bool breathingOut = Phase == SmokingPhase.Exhaling && progress is >= .10f and < .85f;
            if (lip > .80f || breathingOut)
                visual.TrySetContextualFacialExpression(this, PlayerFacialExpression.Spit);
            else visual.ReleaseContextualFacialExpression(this);

            RefreshBurn();
            if (lighter.activeSelf) PresentLighterContact(progress);
            if (lighting && allowEvents && !PlayLightContacts(progress)) return false;
            if (lit)
                RuntimePrimitiveFactory.SetColor(emberRenderer, lip > .8f ? DrawEmber : LitEmberColor);

            if (breathingOut && allowEvents && !exhaled && progress >= .16f)
            {
                WindSample wind = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(), Time.time);
                exhale.ApplyBalconyWind(wind.HorizontalDirection * (wind.Strength01 * 4f));
                RetroAudio.PlayAt(RetroSfxId.SmokeOut, cigarette.position);
                exhale.EmitManualBurst();
                exhaled = true;
                PuffCount++;
                if ((PuffCount & 1) == 1) visual.QueueCough();
            }
            return true;
        }

        private float SeatedPoseWeight => !interaction.AllowsHandEquipment ? 0f : interaction.Phase switch
        {
            PlayerAnimatedInteractionPhase.Entering => Ease(.22f, .68f, interaction.PhaseProgress),
            PlayerAnimatedInteractionPhase.Looping => 1f,
            PlayerAnimatedInteractionPhase.Exiting => 1f - Ease(.25f, .80f, interaction.PhaseProgress),
            _ => 0f
        };

        private Vector3 CarryPosition => Vector3.Lerp(
            pelvis.position + transform.right * .25f + transform.forward * .13f - transform.up * .16f,
            rightKnee.position + transform.right * .11f - transform.forward * .13f + transform.up * .16f,
            SeatedPoseWeight);

        private void SolveCarry(float weight) =>
            LimbTwoBoneIk.Solve(upper, forearm, wrist, CarryPosition, wrist.rotation,
                upper.position + transform.right * .19f - transform.up * .25f + transform.forward * (.16f * SeatedPoseWeight),
                weight, .995f, true);

        private static float DrawClipProgress(float progress)
        {
            // Spend two seconds at the lips while keeping the raise and lower legible.
            if (progress < .25f) return Mathf.Lerp(0f, .47f, progress / .25f);
            if (progress < .75f) return Mathf.Lerp(.47f, .70f, (progress - .25f) / .50f);
            return Mathf.Lerp(.70f, 1f, (progress - .75f) / .25f);
        }

        private void PresentPack(float progress)
        {
            float lift = Window(progress, .10f, .245f, .432f, .49f);
            Vector3 pocket = pelvis.position - transform.right * .205f + transform.forward * .09f + transform.up * .16f;
            Vector3 shown = pelvis.position - transform.right * .095f + transform.forward * .28f + transform.up * .315f;
            Quaternion rotation = transform.rotation * packWrist;
            Vector3 position = Vector3.Lerp(pocket, shown, lift) - rotation * packContact;
            SolveLeft(position, rotation, Window(progress, .075f, .13f, .46f, .49f));
        }

        private void PresentPackExtraction(float progress)
        {
            float pull = Ease(.348f, .410f, progress);
            Vector3 target = packedFilter.position;
            Vector3 above = (packedFilter.position - pack.transform.position).normalized;
            Quaternion aligned = Quaternion.FromToRotation(cigarette.up, -above) * wrist.rotation;
            ReachFilter(target, aligned, 1f - pull);
            if (pull < 1f)
            {
                Vector3 filter = cigarette.TransformPoint(Vector3.up * CigaretteBaseY);
                Quaternion propRotation = Quaternion.Slerp(Quaternion.FromToRotation(cigarette.up, -above) * cigarette.rotation,
                    cigarette.rotation, pull);
                cigarette.SetPositionAndRotation(Vector3.Lerp(target, filter, pull) -
                    propRotation * (Vector3.up * CigaretteBaseY), propRotation);
            }
        }

        private void PresentLighterContact(float progress)
        {
            Quaternion rotation = transform.rotation * lightWrist;
            Vector3 target = ember.position - transform.up * .004f - rotation * lighterFlameInWrist;
            float reach = Window(progress, .533f, .698f, .88f, .96f);
            // The first strike can pass beside the tip. Return to the measured
            // flame centre before the real ignition and its single inventory commit.
            float miss = Mathf.Max(missedStrike, AlcoholMotion.DexterityLoss) * AlcoholMotion.Pulse(progress, .56f, .714f, .797f);
            target -= (transform.right * .042f + transform.up * .019f) * miss;
            SolveLeft(target, rotation, reach);
            float turn = Window(progress, .692f, .714f, .723f, .753f) +
                Window(progress, .791f, LightContact, .835f, .865f);
            hands.SetOwnedGrip(this, true, .8f, Mathf.Lerp(.45f, .88f, turn));
            wheel.localRotation = wheelRest * Quaternion.AngleAxis(-75f * turn, Vector3.right);
            spark.gameObject.SetActive(progress is >= .714f and < .722f);
            flame.gameObject.SetActive(lit && progress < .885f);
        }

        private void SolveLeft(Vector3 position, Quaternion rotation, float weight) =>
            LimbTwoBoneIk.Solve(leftUpper, leftForearm, leftWrist, position, rotation,
                leftUpper.position - transform.right * .20f - transform.up * .25f, weight, .995f, true);

        private void ReachFilter(Vector3 target, Quaternion rotation, float weight)
        {
            Vector3 filter = cigarette.TransformPoint(Vector3.up * CigaretteBaseY);
            Vector3 offset = Quaternion.Inverse(wrist.rotation) * (filter - wrist.position);
            LimbTwoBoneIk.Solve(upper, forearm, wrist, target - rotation * offset, rotation,
                upper.position + transform.right * .20f - transform.up * .25f, weight, .999f, true);
        }

        private bool PlayLightContacts(float progress)
        {
            if (nextCue == 0 && progress >= .142f) { nextCue++; RetroAudio.PlayAt(RetroSfxId.BalconyPackDraw, packedFilter.position); }
            if (nextCue == 1 && progress >= .358f) { nextCue++; RetroAudio.PlayAt(RetroSfxId.BalconyCigaretteDraw, cigarette.position); }
            if (nextCue == 2 && progress >= .714f) { nextCue++; RetroAudio.PlayAt(RetroSfxId.BalconyLighterStrike, wheel.position); }
            if (nextCue == 3 && progress >= LightContact)
            {
                if (!GameSessionState.TryLightCigarette(generation)) return false;
                nextCue++;
                lit = true;
                emberRenderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                flame.gameObject.SetActive(true);
                RetroAudio.PlayAt(RetroSfxId.BalconyLighterIgnite, wheel.position);
            }
            return true;
        }

        private void RefreshBurn()
        {
            float fraction = Mathf.Clamp01(burnSeconds / BurnSeconds);
            float start = CigaretteBaseY + CigaretteFilterLength;
            float length = Mathf.Lerp(CigarettePaperLength, CigaretteStubPaperLength, fraction);
            SetCigarettePart(paper, paperScale, CigaretteDiameter, start, length);
            SetCigarettePart(ember, tipScale, CigaretteDiameter, start + length, CigaretteEmberLength);
            SetCigarettePart(ash, tipScale, CigaretteDiameter, start + length + CigaretteEmberLength,
                Mathf.Lerp(.001f, .006f, fraction));
        }

        private void ReleasePose()
        {
            visual.ReleaseEquipmentPose(this);
            visual.ReleaseContextualFacialExpression(this);
            if (ownsLeftGrip) hands.ReleaseGrip(this, true);
            if (ownsRightGrip) hands.ReleaseGrip(this, false);
            ownsLeftGrip = ownsRightGrip = false;
            if (pack != null) pack.SetActive(false);
            if (lighter != null) lighter.SetActive(false);
            if (cigarette != null)
            {
                cigarette.gameObject.SetActive(false);
                Destroy(cigarette.gameObject);
                cigarette = null;
            }
        }

        private static float Ease(float low, float high, float progress)
        {
            float value = Mathf.InverseLerp(low, high, progress);
            return value * value * (3f - 2f * value);
        }

        private static float Window(float progress, float begin, float peak, float release, float end) =>
            Ease(begin, peak, progress) * (1f - Ease(release, end, progress));
    }
}
