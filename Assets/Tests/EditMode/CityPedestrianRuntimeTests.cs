using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityPedestrianRuntimeTests
    {
        [Test]
        public void ProductionFaces_ValidateOptionalLegacyAndDeclaredPngContracts()
        {
            Type setup = Type.GetType("BarPromenade.Editor.CityPedestrianAssetSetup, BarPromenade.Editor", true);
            MethodInfo validate = setup.GetMethod("ValidateFaceAtlasesOrThrow");
            Assert.That(validate, Is.Not.Null);
            try { validate.Invoke(null, null); }
            catch (TargetInvocationException failure)
            {
                Assert.Fail((failure.InnerException ?? failure).ToString());
            }
        }

        private const string LampshadeModelPath =
            "Assets/Pedestrians/Models/CityPedestrian3D.fbx";
        private const string ChairCarrierModelPath =
            "Assets/Pedestrians/Models/ChairCarrierPedestrian3D.fbx";
        private const string KettleHatModelPath =
            "Assets/Pedestrians/Models/KettleHatPedestrian3D.fbx";
        private const string LongArmModelPath =
            "Assets/Pedestrians/Models/LongArmPedestrian3D.fbx";
        private const string HelmetLampModelPath =
            "Assets/Pedestrians/Models/HelmetLampPedestrian3D.fbx";
        private const string PipebackRollerModelPath =
            "Assets/Pedestrians/Staged/Models/PipebackRoller3D.fbx";
        private const string PipebackRollerManifestPath =
            "Assets/Pedestrians/Staged/Models/PipebackRoller3D.json";
        private const string PipebackRollerPrefabPath =
            "Assets/Pedestrians/Staged/Prefabs/PipebackRoller3D.prefab";
        private const string PipebackRollerDesignId =
            "pipeback_roller_v1";
        // Every clip in the shared bank that is NOT a roaming design's
        // street pair or its declared ride. The name used to be
        // `StagedLocomotionClipCount`, back when "staged" and "off the
        // street" were the same thing; since seven residents were promoted
        // on 2026-09-02 they are not, and this constant tracks the second.
        //
        //   - The four designs taken off the street keep everything they
        //     had: an idle and a walk each, and a seated loop for all but
        //     the Helmet Lamp hopper, who never declared one.  4*2 + 3 = 11
        //   - The Pipeback Roller is staged and has never roamed.       2
        //   - Four library residents retain their placed idle/walk pairs. 8
        //   - Two default park residents each use a seated loop and a jeer. 4
        //   - The Lake Fisherman came off the street on 2026-09-02, so his
        //     four - the placed pair he leans on the мостки with and the
        //     street pair he no longer walks - now count here. They stay
        //     authored and bound: nothing plays them, and stripping them
        //     would move the animation manifest's signature for nothing. 4
        //   - The Chair Carrier followed him the same day, taking his idle,
        //     his walk and the seated loop that used to be counted through
        //     the catalog's own ride tally.                             3
        private const int NonRoamingLocomotionClipCount =
            11 + 2 + 8 + 4 + 4 + 3;

        private const string LocomotionManifestPath =
            "Assets/Pedestrians/Animations/" +
            "CityPedestrianLocomotion.json";
        private const string LocomotionAnimationPath =
            "Assets/Pedestrians/Animations/" +
            "CityPedestrianLocomotion.fbx";
        private const string PlayerModelPath =
            "Assets/Player3D/V2/Models/PlayerCharacter3DV2.fbx";
        private const string SharedMaterialPath =
            "Assets/Player3D/Materials/Player3DLit.mat";

        // The Kettle Hat walker's declared rig and atlas, spelled out by
        // hand like the material path above because this assembly does
        // not reference the editor pipeline that owns the constants.
        private const string KettleHatManifestPath =
            "Assets/Pedestrians/Models/KettleHatPedestrian3D.json";
        private const string KettleHatDetailAtlasPath =
            "Assets/Pedestrians/Textures/KettleHatDetailAtlas.png";
        private const int KettleHatDetailAtlasSize = 256;
        private const int KettleHatDetailAtlasUvInsetPixels = 1;
        private const string BoilingKettleEffectName = "boiling_kettle";
        private const string KettleLidAnchorName = "ANCHOR_KettleLid";
        private const string KettleSpoutAnchorName = "ANCHOR_KettleSpout";
        private const string KettleLidRendererName = "ACC_KettleLid";
        private const string KettleKnobRendererName = "ACC_KettleKnob";
        private const float KettleSpoutReachMinimumMetres = 0.35f;
        private const float KettleSpoutReachMaximumMetres = 0.65f;
        private const float KettlePivotRestTolerance = 0.00001f;
        // The palette variant the property-block check reads back; any
        // non-zero variant proves the tint is the binding's, not white.
        private const int KettleAtlasProbeVariant = 2;

        [TestCase(
            LampshadeModelPath,
            CityPedestrianResources.LampshadePrefabResourcePath,
            CityPedestrianResources.LampshadeDesignId,
            "LampshadeIdle",
            "LampshadeWalk")]
        [TestCase(
            ChairCarrierModelPath,
            CityPedestrianResources.ChairCarrierPrefabResourcePath,
            CityPedestrianResources.ChairCarrierDesignId,
            "ChairCarrierIdle",
            "ChairCarrierWalk")]
        [TestCase(
            KettleHatModelPath,
            CityPedestrianResources.KettleHatPrefabResourcePath,
            CityPedestrianResources.KettleHatDesignId,
            "KettleHatIdle",
            "KettleHatWalk")]
        [TestCase(
            LongArmModelPath,
            CityPedestrianResources.LongArmPrefabResourcePath,
            CityPedestrianResources.LongArmDesignId,
            "LongArmIdle",
            "LongArmWalk")]
        [TestCase(
            HelmetLampModelPath,
            CityPedestrianResources.HelmetLampPrefabResourcePath,
            CityPedestrianResources.HelmetLampDesignId,
            "HelmetLampIdle",
            "HelmetLampHop")]
        public void ProductionPrefabs_UseCustomLocomotionAndGroundedWalk(
            string modelPath,
            string prefabResourcePath,
            string designId,
            string idleClipName,
            string walkClipName)
        {
            ModelImporter importer =
                AssetImporter.GetAtPath(modelPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.animationType,
                Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(
                importer.avatarSetup,
                Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther));
            Assert.That(importer.sourceAvatar, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(importer.sourceAvatar),
                Is.EqualTo(PlayerModelPath));
            Assert.That(importer.importAnimation, Is.False);
            Assert.That(importer.preserveHierarchy, Is.True);
            Assert.That(importer.optimizeGameObjects, Is.False);
            Assert.That(importer.addCollider, Is.False);
            Assert.That(
                AssetDatabase.LoadAllAssetsAtPath(modelPath)
                    .OfType<AnimationClip>()
                    .Where(clip => !clip.name.StartsWith(
                        "__preview__",
                        StringComparison.Ordinal)),
                Is.Empty,
                "A pedestrian model FBX must remain animation-free.");

            ModelImporter locomotionImporter =
                AssetImporter.GetAtPath(LocomotionAnimationPath) as
                    ModelImporter;
            Assert.That(locomotionImporter, Is.Not.Null);
            Assert.That(
                locomotionImporter.animationType,
                Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(
                locomotionImporter.avatarSetup,
                Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther));
            Assert.That(locomotionImporter.sourceAvatar, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(locomotionImporter.sourceAvatar),
                Is.EqualTo(PlayerModelPath));
            Assert.That(locomotionImporter.importAnimation, Is.True);
            AnimationClip[] locomotionClips =
                AssetDatabase.LoadAllAssetsAtPath(LocomotionAnimationPath)
                    .OfType<AnimationClip>()
                    .Where(clip => !clip.name.StartsWith(
                        "__preview__",
                        StringComparison.Ordinal))
                    .OrderBy(clip => clip.name, StringComparer.Ordinal)
                    .ToArray();
            // One shared animation-only FBX carries an idle and a walk for
            // every production or staged design.
            CollectionAssert.AreEquivalent(
                new[]
                {
                    "ChairCarrierIdle",
                    "ChairCarrierWalk",
                    "KettleHatIdle",
                    "KettleHatWalk",
                    "LampshadeIdle",
                    "LampshadeWalk",
                    "LongArmIdle",
                    "LongArmWalk",
                    "HelmetLampIdle",
                    "HelmetLampHop",
                    "PipebackIdle",
                    "PipebackRoll",
                    "BabushkaSmoke",
                    "BabushkaBeat",
                    "WeigherCheck",
                    "WeighedPace",
                    "MournerMourn",
                    "MournerWalk",
                    "WatchmanWatch",
                    "WatchmanShuffle",
                    "FishermanLean",
                    "FishermanTrudge",
                    "ChessBrood",
                    "ChessJeer",
                    "CheckersMull",
                    "CheckersJeer",
                    "LampshadeSit",
                    "ChairCarrierSit",
                    "KettleHatSit",
                    "LongArmSit",
                    // The two residents promoted onto Route 01. The other
                    // three walk to the stop and watch the bus go: the
                    // mourner's coat hem, the babushka's housecoat and the
                    // fisherman's shouldered rod all reach further below or
                    // above the pelvis bone than a cushion can absorb.
                    "WeigherSit",
                    "WatchmanSit",
                    // The ordinary street gait, one pair per promoted
                    // resident. It is the hero's own eight-key walk cycle
                    // merged onto each design's base pose, which is why
                    // these designs share one recipe and still keep their
                    // own coats and posture.
                    "BabushkaStreetIdle",
                    "BabushkaStreetWalk",
                    "WeigherStreetIdle",
                    "WeigherStreetWalk",
                    "MournerStreetIdle",
                    "MournerStreetWalk",
                    "WatchmanStreetIdle",
                    "WatchmanStreetWalk",
                    "FishermanStreetIdle",
                    "FishermanStreetWalk",
                },
                locomotionClips.Select(
                    clip => NormalizeAnimationClipName(clip.name)));
            // The library residents own two street clips each plus the
            // rides they declare; everything else in the bank belongs to a
            // design that never roamed, or to the placed role of one that
            // did. The street pool itself is the default NPC catalog since
            // 2026-09-16 and owns nothing in this bank.
            IReadOnlyList<CityPedestrianArchetype> residents =
                CityPedestrianResources.OrdinaryResidentArchetypes;
            int seatedCount = residents
                .Count(archetype => archetype.CanRideBus);
            Assert.That(
                locomotionClips,
                Has.Length.EqualTo(
                    (residents.Count * 2) +
                    seatedCount +
                    NonRoamingLocomotionClipCount));
            Assert.That(locomotionClips.All(clip => clip.isLooping), Is.True,
                "The Ferryman's one-shot transitions belong to his dedicated sedan bank.");

            GameObject pedestrianPrefab =
                Resources.Load<GameObject>(prefabResourcePath);
            GameObject playerPrefab = Player3DResources.LoadPrefab();
            Material sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(SharedMaterialPath);
            Assert.That(pedestrianPrefab, Is.Not.Null);
            Assert.That(playerPrefab, Is.Not.Null);
            Assert.That(sharedMaterial, Is.Not.Null);

            Player3DAssetRegistry playerRegistry =
                playerPrefab.GetComponent<Player3DAssetRegistry>();
            CityPedestrianAssetRegistry registry =
                pedestrianPrefab.GetComponent<
                    CityPedestrianAssetRegistry>();
            Assert.That(playerRegistry, Is.Not.Null);
            Assert.That(registry, Is.Not.Null);
            Assert.That(registry.Animator, Is.Not.Null);
            Assert.That(
                registry.Animator.avatar,
                Is.SameAs(playerRegistry.Animator.avatar));
            Assert.That(registry.Animator.applyRootMotion, Is.False);
            Assert.That(registry.Animator.runtimeAnimatorController, Is.Null);
            Assert.That(
                registry.Animator.cullingMode,
                Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms));
            Assert.That(registry.DesignId, Is.EqualTo(designId));
            var modelManifest = JsonUtility.FromJson<PedestrianModelManifest>(
                File.ReadAllText(Path.ChangeExtension(modelPath, ".json")));
            Assert.That(modelManifest.design_id, Is.EqualTo(designId));
            Assert.That(
                registry.SourceTriangleCount,
                Is.EqualTo(modelManifest.triangle_count));
            Assert.That(registry.Renderers.Count, Is.EqualTo(modelManifest.mesh_count));
            Assert.That(
                registry.LocalBounds.min.y,
                Is.EqualTo(0f).Within(0.025f));
            Assert.That(
                registry.LocalBounds.size.y,
                Is.EqualTo(1.75f).Within(0.035f));
            Assert.That(
                AssetDatabase.GetAssetPath(registry.IdleClip),
                Is.EqualTo(LocomotionAnimationPath));
            Assert.That(
                AssetDatabase.GetAssetPath(registry.WalkClip),
                Is.EqualTo(LocomotionAnimationPath));
            Assert.That(
                NormalizeAnimationClipName(registry.IdleClip.name),
                Is.EqualTo(idleClipName));
            Assert.That(
                NormalizeAnimationClipName(registry.WalkClip.name),
                Is.EqualTo(walkClipName));
            Assert.That(registry.IdleClip.isLooping, Is.True);
            Assert.That(registry.WalkClip.isLooping, Is.True);

            // Seating aligns the shared rest pelvis to the cushion instead of
            // pinning the lowest sole, so a riding design has to bind that
            // bone and carry its own authored seated loop; a design that
            // declares no ride must carry neither.
            Assert.That(
                CityPedestrianResources.TryGetArchetype(
                    designId,
                    out CityPedestrianArchetype archetype),
                Is.True);
            if (archetype.CanRideBus)
            {
                Assert.That(registry.PelvisAnchor, Is.Not.Null);
                Assert.That(registry.PelvisAnchor.name, Does.Contain("pelvis"));
                Assert.That(registry.SitClip, Is.Not.Null);
                Assert.That(
                    AssetDatabase.GetAssetPath(registry.SitClip),
                    Is.EqualTo(LocomotionAnimationPath));
                string expectedSitClipName = idleClipName.Substring(
                    0,
                    idleClipName.Length - "Idle".Length) + "Sit";
                Assert.That(
                    NormalizeAnimationClipName(registry.SitClip.name),
                    Is.EqualTo(expectedSitClipName));
                Assert.That(registry.SitClip.isLooping, Is.True);
            }
            else
            {
                Assert.That(registry.SitClip, Is.Null);
            }

            AssertPassiveSharedPresentation(
                pedestrianPrefab,
                registry,
                sharedMaterial);
            AssertSolePresentationWiring(pedestrianPrefab);
            AssertLocomotionManifestContract(
                designId,
                idleClipName,
                walkClipName);
        }

        [TestCase(
            CityPedestrianResources.BabushkaDesignId,
            "BabushkaSmoke",
            "BabushkaBeat",
            "BabushkaStreetIdle",
            "BabushkaStreetWalk")]
        [TestCase(
            CityPedestrianResources.WeighAttendantDesignId,
            "WeigherCheck",
            "WeighedPace",
            "WeigherStreetIdle",
            "WeigherStreetWalk")]
        [TestCase(
            CityPedestrianResources.WatchmanDesignId,
            "WatchmanWatch",
            "WatchmanShuffle",
            "WatchmanStreetIdle",
            "WatchmanStreetWalk")]
        [TestCase(
            CityPedestrianResources.MournerDesignId,
            "MournerMourn",
            "MournerWalk",
            "MournerStreetIdle",
            "MournerStreetWalk")]
        public void PromotedResidents_KeepTheirPlacedRoleAndGainAStreetGait(
            string designId,
            string placedIdleClipName,
            string placedWalkClipName,
            string streetIdleClipName,
            string streetWalkClipName)
        {
            // The whole point of the promotion, in one assertion each way.
            //
            // A promoted resident could not simply have its walk slot
            // rewritten. The babushka's walk clip is `BabushkaBeat` - a
            // carpet being beaten on the spot, feet planted - and the drying
            // yard plays exactly that. So the design carries TWO pairs on one
            // prefab: the placed pair every staged presentation reads through
            // `IdleClip`/`WalkClip`, and the street pair the roaming pool
            // reads through `RoamingIdleClip`/`RoamingWalkClip`. Break either
            // half and the bug is silent - the yard stops beating its carpet,
            // or the pavement fills with people beating carpets as they walk.
            Assert.That(
                CityPedestrianResources.IsOrdinaryResident(designId),
                Is.True,
                $"'{designId}' was promoted to the street on 2026-09-02 " +
                "and is one of the ordinary library residents.");
            Assert.That(
                CityPedestrianResources.Roams(designId),
                Is.False,
                "Since 2026-09-16 only default NPC catalog models roam; " +
                "the residents keep their street gait for the balconies.");
            Assert.That(
                CityPedestrianResources.TryGetArchetype(
                    designId,
                    out CityPedestrianArchetype archetype),
                Is.True);

            GameObject prefab = CityPedestrianResources.LoadPrefab(archetype);
            Assert.That(
                prefab,
                Is.Not.Null,
                $"'{designId}' resolves by path, so its prefab must live " +
                "under Assets/Resources where the catalog can load it.");
            CityPedestrianAssetRegistry registry =
                prefab.GetComponent<CityPedestrianAssetRegistry>();
            Assert.That(registry, Is.Not.Null);
            Assert.That(registry.DesignId, Is.EqualTo(designId));

            Assert.That(
                NormalizeAnimationClipName(registry.IdleClip.name),
                Is.EqualTo(placedIdleClipName),
                "The placed role reads the idle slot and must not move.");
            Assert.That(
                NormalizeAnimationClipName(registry.WalkClip.name),
                Is.EqualTo(placedWalkClipName),
                "The placed role reads the walk slot and must not move.");

            Assert.That(registry.AmbientIdleClip, Is.Not.Null);
            Assert.That(registry.AmbientWalkClip, Is.Not.Null);
            Assert.That(
                NormalizeAnimationClipName(registry.RoamingIdleClip.name),
                Is.EqualTo(streetIdleClipName));
            Assert.That(
                NormalizeAnimationClipName(registry.RoamingWalkClip.name),
                Is.EqualTo(streetWalkClipName));
            Assert.That(registry.RoamingIdleClip.isLooping, Is.True);
            Assert.That(registry.RoamingWalkClip.isLooping, Is.True);
            Assert.That(
                AssetDatabase.GetAssetPath(registry.RoamingWalkClip),
                Is.EqualTo(LocomotionAnimationPath),
                "The street gait is authored into the shared pedestrian " +
                "bank. It cannot be a reference to the hero's own clip: the " +
                "pedestrian importer locks the root height and bakes the " +
                "pelvis arc into the pose, and the hero's importer does not.");

            // The two pairs have to be genuinely different clips, or the
            // promotion did nothing.
            Assert.That(
                registry.RoamingIdleClip,
                Is.Not.SameAs(registry.IdleClip));
            Assert.That(
                registry.RoamingWalkClip,
                Is.Not.SameAs(registry.WalkClip));
        }

        [Test]
        public void OffTheStreetDesigns_StillResolveWithoutAStreetGait()
        {
            // The four walkers taken off the street on 2026-09-02 are not
            // deleted and must not become undeletable-by-accident either:
            // the courtyard vignettes cast the Lampshade, the Long-Arm and
            // the Chair Carrier by name, and the mother's teapot is ten of
            // the Kettle Hat walker's renderers borrowed whole. They resolve;
            // they do not roam; and they carry no street gait, because
            // nothing would ever play it.
            string[] offTheStreet =
            {
                CityPedestrianResources.LampshadeDesignId,
                CityPedestrianResources.KettleHatDesignId,
                CityPedestrianResources.LongArmDesignId,
                CityPedestrianResources.HelmetLampDesignId
            };
            for (int index = 0; index < offTheStreet.Length; index++)
            {
                string designId = offTheStreet[index];
                Assert.That(
                    CityPedestrianResources.TryGetArchetype(
                        designId,
                        out CityPedestrianArchetype archetype),
                    Is.True,
                    $"'{designId}' must still resolve.");
                Assert.That(
                    CityPedestrianResources.Roams(designId),
                    Is.False,
                    $"'{designId}' must not be on the street.");

                GameObject prefab =
                    CityPedestrianResources.LoadPrefab(archetype);
                Assert.That(
                    prefab,
                    Is.Not.Null,
                    $"'{designId}' must stay loadable from Resources.");
                CityPedestrianAssetRegistry registry =
                    prefab.GetComponent<CityPedestrianAssetRegistry>();
                Assert.That(registry, Is.Not.Null);
                Assert.That(
                    registry.AmbientIdleClip,
                    Is.Null,
                    $"'{designId}' does not roam and must carry no street " +
                    "gait.");
                Assert.That(registry.AmbientWalkClip, Is.Null);
                Assert.That(
                    registry.RoamingIdleClip,
                    Is.SameAs(registry.IdleClip),
                    "With no street gait the roaming slots fall back to the " +
                    "design's own pair.");
                Assert.That(
                    registry.RoamingWalkClip,
                    Is.SameAs(registry.WalkClip));
            }
        }

        [Test]
        public void StagedPipebackRoller_ImportsPassiveWheelchairAndRemainsOutsidePool()
        {
            ModelImporter importer =
                AssetImporter.GetAtPath(PipebackRollerModelPath) as
                    ModelImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.animationType,
                Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(
                importer.avatarSetup,
                Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther));
            Assert.That(importer.sourceAvatar, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(importer.sourceAvatar),
                Is.EqualTo(PlayerModelPath));
            Assert.That(importer.importAnimation, Is.False);
            Assert.That(importer.preserveHierarchy, Is.True);
            Assert.That(importer.optimizeGameObjects, Is.False);
            Assert.That(importer.addCollider, Is.False);
            Assert.That(
                AssetDatabase.LoadAllAssetsAtPath(PipebackRollerModelPath)
                    .OfType<AnimationClip>()
                    .Where(clip => !clip.name.StartsWith(
                        "__preview__",
                        StringComparison.Ordinal)),
                Is.Empty,
                "The staged model FBX must remain animation-free.");

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                PipebackRollerPrefabPath);
            Material sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(SharedMaterialPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(sharedMaterial, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(prefab),
                Is.EqualTo(PipebackRollerPrefabPath));
            Assert.That(
                PipebackRollerPrefabPath,
                Does.Not.Contain("/Resources/"),
                "The staged design must not be loadable by the ambient " +
                "Resources catalog.");
            Assert.That(
                Resources.Load<GameObject>("Pedestrians/PipebackRoller3D"),
                Is.Null);

            CityPedestrianAssetRegistry registry =
                prefab.GetComponent<CityPedestrianAssetRegistry>();
            CityWheelchairNpcAssetRegistry wheelchairRegistry =
                prefab.GetComponent<CityWheelchairNpcAssetRegistry>();
            Assert.That(registry, Is.Not.Null);
            Assert.That(wheelchairRegistry, Is.Not.Null);
            Assert.That(
                wheelchairRegistry.PedestrianRegistry,
                Is.SameAs(registry));
            Assert.That(registry.DesignId, Is.EqualTo(PipebackRollerDesignId));
            Assert.That(registry.Animator, Is.Not.Null);
            Assert.That(registry.Animator.avatar, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(registry.Animator.avatar),
                Is.EqualTo(PlayerModelPath));
            Assert.That(registry.Animator.applyRootMotion, Is.False);
            Assert.That(registry.Animator.runtimeAnimatorController, Is.Null);
            Assert.That(registry.PreservesAirborneMotion, Is.False);
            Assert.That(registry.HeadLamp, Is.Null);
            Assert.That(registry.PelvisAnchor, Is.Not.Null);
            Assert.That(registry.LeftFootAnchor, Is.Not.Null);
            Assert.That(registry.RightFootAnchor, Is.Not.Null);
            Assert.That(registry.SitClip, Is.Null);
            Assert.That(
                NormalizeAnimationClipName(registry.IdleClip.name),
                Is.EqualTo("PipebackIdle"));
            Assert.That(
                NormalizeAnimationClipName(registry.WalkClip.name),
                Is.EqualTo("PipebackRoll"));
            Assert.That(
                registry.IdleClip.length,
                Is.EqualTo(3f).Within(1f / 24f));
            Assert.That(
                registry.WalkClip.length,
                Is.EqualTo(2f).Within(1f / 24f));
            Assert.That(registry.IdleClip.isLooping, Is.True);
            Assert.That(registry.WalkClip.isLooping, Is.True);
            Assert.That(
                AssetDatabase.GetAssetPath(registry.IdleClip),
                Is.EqualTo(LocomotionAnimationPath));
            Assert.That(
                AssetDatabase.GetAssetPath(registry.WalkClip),
                Is.EqualTo(LocomotionAnimationPath));
            Assert.That(
                registry.LocalBounds.min.y,
                Is.EqualTo(0f).Within(0.025f));
            Assert.That(
                registry.LocalBounds.size.y,
                Is.EqualTo(1.75f).Within(0.035f));
            AssertWheelchairVisualDimensions(prefab);

            var modelManifest = JsonUtility.FromJson<PedestrianModelManifest>(
                System.IO.File.ReadAllText(PipebackRollerManifestPath));
            Assert.That(modelManifest, Is.Not.Null);
            Assert.That(
                modelManifest.design_id,
                Is.EqualTo(PipebackRollerDesignId));
            Assert.That(
                modelManifest.triangle_budget,
                Is.EqualTo(new[] { 1400, 2400 }));
            Assert.That(modelManifest.staged, Is.True);
            Assert.That(modelManifest.pool_eligible, Is.False);
            Assert.That(
                modelManifest.wheel_radius_m,
                Is.EqualTo(0.30f).Within(0.0001f));
            CollectionAssert.AreEqual(
                new[]
                {
                    "PIVOT_Wheel.L",
                    "PIVOT_Wheel.R",
                    "PIVOT_Caster.L",
                    "PIVOT_Caster.R",
                    "PIVOT_Bellows",
                    "PIVOT_PipeBank"
                },
                modelManifest.pivot_names);
            Assert.That(
                registry.SourceTriangleCount,
                Is.EqualTo(modelManifest.triangle_count));
            Assert.That(
                registry.Renderers.Count,
                Is.EqualTo(modelManifest.mesh_count));
            CollectionAssert.AreEqual(
                new[] { "PipebackIdle", "PipebackRoll" },
                modelManifest.shared_clips);

            Transform[] pivots =
            {
                wheelchairRegistry.LeftWheelPivot,
                wheelchairRegistry.RightWheelPivot,
                wheelchairRegistry.LeftCasterPivot,
                wheelchairRegistry.RightCasterPivot,
                wheelchairRegistry.BellowsPivot,
                wheelchairRegistry.PipeBankPivot
            };
            Assert.That(pivots.All(pivot => pivot != null), Is.True);
            CollectionAssert.AreEqual(
                new[]
                {
                    "PIVOT_Wheel.L",
                    "PIVOT_Wheel.R",
                    "PIVOT_Caster.L",
                    "PIVOT_Caster.R",
                    "PIVOT_Bellows",
                    "PIVOT_PipeBank"
                },
                pivots.Select(pivot => pivot.name).ToArray());
            Assert.That(
                pivots.Distinct().Count(),
                Is.EqualTo(pivots.Length));
            Assert.That(
                pivots.All(pivot => pivot.IsChildOf(registry.ModelRoot)),
                Is.True);

            AssertPassiveSharedPresentation(
                prefab,
                registry,
                sharedMaterial);
            Assert.That(
                prefab.GetComponentsInChildren<Collider2D>(true),
                Is.Empty);
            Assert.That(
                prefab.GetComponentsInChildren<Rigidbody2D>(true),
                Is.Empty);
            Assert.That(prefab.GetComponentsInChildren<Camera>(true), Is.Empty);
            Assert.That(
                prefab.GetComponentsInChildren<AudioSource>(true),
                Is.Empty);
            Assert.That(
                prefab.GetComponentsInChildren<MonoBehaviour>(true)
                    .All(behaviour =>
                        behaviour is CityPedestrianAssetRegistry ||
                        behaviour is CityWheelchairNpcAssetRegistry ||
                        behaviour is CharacterJointDeformation),
                Is.True,
                "The staged prefab may carry passive asset registries and joint presentation only.");

            LocomotionManifest locomotionManifest =
                JsonUtility.FromJson<LocomotionManifest>(
                    System.IO.File.ReadAllText(LocomotionManifestPath));
            LocomotionClip[] ownedClips = locomotionManifest.clips
                .Where(clip => string.Equals(
                    clip.archetype,
                    PipebackRollerDesignId,
                    StringComparison.Ordinal))
                .ToArray();
            CollectionAssert.AreEquivalent(
                new[] { "PipebackIdle", "PipebackRoll" },
                ownedClips.Select(clip => clip.name));
            Assert.That(ownedClips.All(clip => clip.loop), Is.True);
            Assert.That(ownedClips.All(clip => clip.in_place), Is.True);
            Assert.That(
                ownedClips.All(clip => clip.keyed_bone_count == 31),
                Is.True);
            Assert.That(
                ownedClips.Single(clip => clip.name == "PipebackIdle")
                    .duration_seconds,
                Is.EqualTo(3f).Within(0.0001f));
            Assert.That(
                ownedClips.Single(clip => clip.name == "PipebackRoll")
                    .duration_seconds,
                Is.EqualTo(2f).Within(0.0001f));
            Assert.That(
                ownedClips.All(clip =>
                    clip.wheel_ground_min_m >= -0.002f),
                Is.True);
            Assert.That(
                ownedClips.All(clip =>
                    clip.wheel_ground_max_contact_gap_m <= 0.002f),
                Is.True);
            Assert.That(
                ownedClips.All(clip =>
                    clip.footrest_min_clearance_m >= 0.03f),
                Is.True);
            Assert.That(
                ownedClips.All(clip =>
                    clip.rim_hand_max_distance_m <= 0.10f),
                Is.True);

            Assert.That(
                CityPedestrianResources.TryGetArchetype(
                    PipebackRollerDesignId,
                    out _),
                Is.False);
            Assert.That(
                CityPedestrianResources.AllArchetypes.Any(archetype =>
                    string.Equals(
                        archetype.DesignId,
                        PipebackRollerDesignId,
                        StringComparison.Ordinal)),
                Is.False);
            foreach (CityPedestrianPopulationProfile profile in new[]
                     {
                         CityPedestrianPopulationProfile.City,
                         CityPedestrianPopulationProfile.HomeBalcony
                     })
            {
                Assert.That(
                    CityPedestrianResources.CreatePoolComposition(
                            profile.PoolSize)
                        .Any(archetype => archetype.DesignId ==
                            PipebackRollerDesignId),
                    Is.False,
                    $"The staged design leaked into the {profile.Id} pool.");
            }
        }

        [Test]
        public void Catalog_OffersEveryDefaultNpcModelToSpawnSelection()
        {
            // Since 2026-09-16 the street pool IS the default NPC catalog:
            // one street archetype per catalog model, derived rather than
            // registered, so a model added to the catalog is on the pavement
            // with no edit here. The library residents and the five
            // strange walkers still resolve, and none of them roams.
            IReadOnlyList<CityPedestrianArchetype> archetypes =
                CityPedestrianResources.Archetypes;
            Assert.That(
                archetypes.Select(archetype => archetype.DesignId).ToArray(),
                Is.EqualTo(DefaultNpcCatalog.ModelIds.ToArray()),
                "The street pool is the default NPC catalog, in its order.");
            foreach (CityPedestrianArchetype archetype in archetypes)
            {
                Assert.That(
                    archetype.PrefabResourcePath,
                    Is.EqualTo(
                        DefaultNpcCatalog.GetResourcePath(
                            archetype.DesignId)));
                Assert.That(
                    archetype.CanRideBus,
                    Is.EqualTo(!DefaultNpcCatalog.IsStreetChild(archetype.DesignId)),
                    "Adult street designs have a seated ride; children only walk.");
                Assert.That(
                    CityPedestrianResources.Roams(archetype.DesignId),
                    Is.True);
            }

            IReadOnlyList<CityPedestrianArchetype> residents =
                CityPedestrianResources.OrdinaryResidentArchetypes;
            Assert.That(
                residents.Select(archetype => archetype.DesignId).ToArray(),
                Is.EqualTo(
                    new[]
                    {
                        CityPedestrianResources.BabushkaDesignId,
                        CityPedestrianResources.WeighAttendantDesignId,
                        CityPedestrianResources.WatchmanDesignId,
                        CityPedestrianResources.MournerDesignId
                    }),
                "The library residents keep their stable order: the " +
                "balcony smokers are seeded against it.");
            Assert.That(
                residents.All(archetype =>
                    !CityPedestrianResources.Roams(archetype.DesignId)),
                Is.True,
                "No library design roams.");
            Assert.That(
                CityPedestrianResources.AllArchetypes.Count,
                Is.EqualTo(archetypes.Count + residents.Count + 5),
                "Five designs resolve without ever roaming again: the " +
                "Lampshade Walker, the Kettle Hat walker, the Long-Arm " +
                "Walker, the Helmet Lamp hopper and the Chair Carrier. " +
                "They are deliberately kept in the project: the mother's " +
                "teapot is built out of the Kettle Hat walker, and a design " +
                "withdrawn from the street is not a design deleted from " +
                "the world.");

            CityPedestrianAssetRegistry donor =
                CityPedestrianResources.LoadStreetClipDonor();
            Assert.That(donor, Is.Not.Null);
            Assert.That(donor.SitClip, Is.Not.Null);
            Assert.That(donor.PersonalSpaceGuardClip, Is.Not.Null);
            Assert.That(donor.PersonalSpaceShoveClip, Is.Not.Null);

            CityPedestrianPopulationProfile cityProfile =
                CityPedestrianPopulationProfile.City;
            Assert.That(
                cityProfile.PoolSize,
                Is.GreaterThan(cityProfile.DaytimePopulation),
                "The pool is intentionally larger than the active limit so " +
                "repeat encounters can vary the visible mix.");
            Assert.That(
                DefaultNpcPopulation.PedestrianCount,
                Is.EqualTo(CityResidentLifeRules.ResidentCount),
                "The permanent population is independent of the smaller " +
                "City presentation cache.");
            Assert.That(cityProfile.PoolSize,
                Is.LessThan(DefaultNpcPopulation.PedestrianCount));

            string[] addedResidentIds =
                Enumerable.Range(13, DefaultNpcPopulation.PedestrianCount - 13)
                    .Select(DefaultNpcPopulation.PedestrianId)
                    .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            string[] allocationIds = DefaultNpcPopulation.Characters
                .Select(character => character.Id).ToArray();
            int addedResidentsStart = Array.IndexOf(allocationIds, addedResidentIds[0]);
            Assert.That(addedResidentsStart, Is.GreaterThanOrEqualTo(13));
            string[] legacyIds = allocationIds.Take(addedResidentsStart).ToArray();
            Assert.That(legacyIds,
                Is.EqualTo(legacyIds.OrderBy(id => id, StringComparer.Ordinal)),
                "All existing characters, including the first eight Home " +
                "walkers, retain their original appearance allocation order.");
            Assert.That(legacyIds, Is.SupersetOf(Enumerable.Range(0, 13)
                .Select(DefaultNpcPopulation.PedestrianId)));
            Assert.That(allocationIds.Skip(addedResidentsStart).Take(addedResidentIds.Length),
                Is.EqualTo(addedResidentIds),
                "Additional residents remain one stable block before later roles.");
            Assert.That(DefaultNpcPopulation.PedestrianId(0), Is.EqualTo("city.pedestrian.00"));
            Assert.That(DefaultNpcPopulation.PedestrianId(100), Is.EqualTo("city.pedestrian.100"));

            // Slot i is the permanent walker city.pedestrian.i, whose model
            // the whole-world allocation chose least-used first, so every
            // catalog model is reachable by the spawn seed and the same
            // person comes back on the next load.
            IReadOnlyList<CityPedestrianArchetype> composition =
                CityPedestrianResources.CreatePoolComposition(
                    cityProfile.PoolSize);
            Assert.That(composition.Count, Is.EqualTo(cityProfile.PoolSize));
            for (int index = 0; index < composition.Count; index++)
            {
                Assert.That(
                    composition[index].DesignId,
                    Is.EqualTo(
                        DefaultNpcPopulation.GetAssignment(
                            DefaultNpcPopulation.PedestrianId(index))
                            .ModelId));
            }

            foreach (CityPedestrianArchetype archetype in archetypes)
            {
                Assert.That(
                    composition.Count(entry => string.Equals(
                        entry.DesignId,
                        archetype.DesignId,
                        StringComparison.Ordinal)),
                    Is.GreaterThanOrEqualTo(1),
                    $"'{archetype.DesignId}' must stay reachable by the " +
                    "spawn seed.");
            }

            Assert.That(
                composition.Select(entry => entry.DesignId)
                    .Distinct(StringComparer.Ordinal)
                    .Count(),
                Is.EqualTo(Math.Min(archetypes.Count, composition.Count)),
                "The allocation spreads the pool over every catalog model " +
                "before repeating one.");
            Assert.That(
                composition.Any(entry => string.Equals(
                    entry.DesignId,
                    CityPedestrianResources.HelmetLampDesignId,
                    StringComparison.Ordinal)),
                Is.False,
                "The hopper is off the street and must not be pooled.");
        }

        [Test]
        public void PooledDefaultNpc_IsBuiltFromThePopulationAndWearsARegistry()
        {
            // The body the street pool actually spawns: a population walker
            // dressed by the whole-world allocation, wearing a registry so
            // the director drives it like any library design, with the
            // village idle/walk pair of its own model and the clip donor's
            // seated loop and personal-space pair.
            GameObject parent = new GameObject("Pooled Default NPC Test");
            try
            {
                CityPedestrianAssetRegistry donor =
                    CityPedestrianResources.LoadStreetClipDonor();
                string characterId = DefaultNpcPopulation.PedestrianId(0);
                DefaultNpcPopulation.Assignment assignment =
                    DefaultNpcPopulation.GetAssignment(characterId);
                CityPedestrianAssetRegistry registry =
                    CityPedestrianDefaultNpcBody.Create(
                        parent.transform,
                        characterId,
                        donor);

                CityPedestrianDefaultNpcBody body =
                    registry.GetComponent<CityPedestrianDefaultNpcBody>();
                Assert.That(body, Is.Not.Null);
                Assert.That(body.CharacterId, Is.EqualTo(characterId));
                Assert.That(registry.DesignId, Is.EqualTo(assignment.ModelId));
                Assert.That(
                    CityPedestrianResources.Roams(registry.DesignId),
                    Is.True);
                Assert.That(
                    registry.transform.localScale,
                    Is.EqualTo(Vector3.one),
                    "The presentation root is unit scale; the character " +
                    "root below it carries the authored height scale.");
                Assert.That(
                    body.Character.transform.parent,
                    Is.SameAs(registry.transform));
                Assert.That(
                    body.Character.IsInitialized,
                    Is.False,
                    "The village sampler hands the Animator to the " +
                    "pedestrian presentation.");
                Assert.That(registry.Animator, Is.SameAs(body.Character.Animator));
                Assert.That(
                    registry.IdleClip,
                    Is.SameAs(body.Character.GetClip(VillageResidentAction.Idle)));
                Assert.That(
                    registry.WalkClip,
                    Is.SameAs(body.Character.GetClip(VillageResidentAction.Walk)));
                Assert.That(registry.SitClip, Is.SameAs(donor.SitClip));
                Assert.That(
                    registry.PersonalSpaceGuardClip,
                    Is.SameAs(donor.PersonalSpaceGuardClip));
                Assert.That(
                    registry.PersonalSpaceShoveClip,
                    Is.SameAs(donor.PersonalSpaceShoveClip));
                Assert.That(registry.HeadAnchor, Is.Not.Null);
                Assert.That(registry.PelvisAnchor, Is.Not.Null);
                Assert.That(registry.LeftFootAnchor, Is.Not.Null);
                Assert.That(registry.RightFootAnchor, Is.Not.Null);
                Assert.That(registry.HeadLamp, Is.Null);
                Assert.That(
                    registry.RendererBindings,
                    Is.Empty,
                    "The wardrobe owns every colour; no palette variant " +
                    "may repaint a coat the population chose.");
                Assert.That(
                    registry.Renderers.All(renderer => renderer.enabled),
                    Is.True,
                    "Only the garments the population equipped are listed.");
                Assert.That(
                    registry.Renderers.Count(renderer =>
                        renderer.name.EndsWith("Sole.L", StringComparison.Ordinal)),
                    Is.EqualTo(1),
                    "Exactly one equipped left boot sole feeds the leg layer.");
                var shape = body.Character.GetComponent<DefaultNpcBodyShape>();
                Assert.That(shape, Is.Not.Null);
                Assert.That(shape.HeightCm, Is.EqualTo(assignment.HeightCm));
                float headHeight = registry.transform.InverseTransformPoint(registry.HeadAnchor.position).y;
                float soleHeight = Mathf.Min(
                    registry.transform.InverseTransformPoint(registry.LeftFootAnchor.position).y,
                    registry.transform.InverseTransformPoint(registry.RightFootAnchor.position).y);
                Assert.That(registry.LocalBounds.max.y, Is.GreaterThan(headHeight));
                Assert.That(registry.LocalBounds.min.y, Is.LessThan(soleHeight));
                Assert.That(
                    NpcFootstepSources.Prune().Contains(body.Character.transform),
                    Is.False,
                    "Steps are heard from the presentation root, not twice.");

                var appearance =
                    body.Character.GetComponent<DefaultNpcAppearance>();
                var wardrobe = body.Character.GetComponent<NpcWardrobe>();
                Assert.That(appearance.CurrentFaceId, Is.EqualTo(assignment.FaceId));
                Assert.That(
                    appearance.CurrentHairColorId,
                    Is.EqualTo(assignment.HairColorId));
                CollectionAssert.AreEquivalent(
                    assignment.ItemIds,
                    wardrobe.EquippedItemIds);
                Assert.That(
                    wardrobe.GetEquippedItem("apron"),
                    Is.Null,
                    "A passer-by wears street clothes, never an apron.");

                // The presentation drives it like any pooled walker: the
                // graph builds on the village pair, the legs bind and the
                // model root faces the wrapper's +Z after alignment.
                CityPedestrianPresentation presentation =
                    registry.gameObject.AddComponent<CityPedestrianPresentation>();
                presentation.Initialize(registry);
                Assert.That(presentation.IsInitialized, Is.True);
                presentation.Advance(0.1f, true, true);
                Assert.That(
                    Vector3.Dot(
                        registry.ModelRoot.forward,
                        registry.transform.forward),
                    Is.LessThan(0f).Or.GreaterThan(0f),
                    "The model root has a facing.");
                Assert.That(
                    presentation.TrySeat(parent.transform,
                        CityPedestrianResources.TryGetArchetype(
                            registry.DesignId,
                            out CityPedestrianArchetype archetype)
                            ? archetype.SeatedRide
                            : null),
                    Is.True,
                    "A default NPC can take a Route 01 seat.");
                presentation.ClearSeat();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void StreetWardrobe_CombinesTheWornSkinAndRestoresForZoomAndActions()
        {
            var root = new GameObject("Street wardrobe");
            try
            {
                var registry = CityPedestrianDefaultNpcBody.Create(root.transform,
                    DefaultNpcPopulation.PedestrianId(0), CityPedestrianResources.LoadStreetClipDonor());
                var body = registry.gameObject.AddComponent<CityPedestrianPresentation>();
                body.Initialize(registry);
                registry.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var camera = root.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = 60f;
                registry.transform.position = Vector3.forward * 14f;
                var wardrobe = registry.GetComponentInChildren<NpcWardrobe>();
                var appearance = wardrobe.GetComponent<DefaultNpcAppearance>();
                var joints = wardrobe.GetComponent<CharacterJointDeformation>();
                var worn = appearance.PermanentRenderers.Concat(wardrobe.Items
                    .Where(item => wardrobe.IsEquipped(item.Id)).SelectMany(item => item.Parts)
                    .Select(part => part.Renderer)).OfType<SkinnedMeshRenderer>().Where(part => part.enabled).ToArray();
                var originalBounds = worn.Select(part => part.updateWhenOffscreen).ToArray();
                body.SetStreetDetail(196f, false);
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                var skin = registry.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Single(part => part.transform.parent == registry.transform);
                var originals = worn.Where(part => part.forceRenderingOff).ToArray();
                Assert.That(skin.enabled && skin.updateWhenOffscreen, Is.True);
                Assert.That(skin.sharedMesh.subMeshCount, Is.LessThan(originals.Length));
                Assert.That(originals.Any(part => part.name.StartsWith("CLO_", StringComparison.Ordinal)), Is.True);
                Assert.That(originals.Any(part => part.name.StartsWith("GEO_", StringComparison.Ordinal)), Is.True);
                Assert.That(originals.All(part => part.enabled && !part.updateWhenOffscreen), Is.True);

                var properties = new MaterialPropertyBlock();
                (Material, Texture, Color, Vector4, float) Finish(Renderer part, int slot = -1)
                {
                    if (slot < 0) part.GetPropertyBlock(properties);
                    else part.GetPropertyBlock(properties, slot);
                    return (slot < 0 ? part.sharedMaterial : part.sharedMaterials[slot],
                        properties.GetTexture("_BaseMap"), properties.GetColor("_BaseColor"),
                        properties.GetVector("_BaseMap_ST"), properties.GetFloat("_DetailNormalMapScale"));
                }
                foreach (float delta in new[] { .1f, .31f })
                {
                    body.Advance(delta, true, true);
                    joints?.ApplyPose();
                    CityPedestrianPresentation.PrepareStreetCamera(camera);
                    var ordered = Enumerable.Range(0, skin.sharedMesh.subMeshCount)
                        .SelectMany(slot => originals.Where(source => Finish(source).Equals(Finish(skin, slot)))).ToArray();
                    CollectionAssert.AreEquivalent(originals, ordered);
                    var expected = ordered.SelectMany(CityPedestrianShoeContacts.SkinWorldVertices).ToArray();
                    var actual = CityPedestrianShoeContacts.SkinWorldVertices(skin);
                    Assert.That(actual.Length, Is.EqualTo(expected.Length));
                    Assert.That(actual.Zip(expected, Vector3.Distance).Max(), Is.LessThan(.0002f));
                    CollectionAssert.AreEqual(ordered.SelectMany(source => source.sharedMesh.uv), skin.sharedMesh.uv);
                }
                camera.fieldOfView = 20f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(skin.enabled || skin.updateWhenOffscreen, Is.False);
                Assert.That(originals.All(part => !part.forceRenderingOff), Is.True);
                CollectionAssert.AreEqual(originalBounds, worn.Select(part => part.updateWhenOffscreen));
                camera.fieldOfView = 60f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(skin.enabled, Is.True);
                body.SetStreetDetail(196f, true);
                Assert.That(skin.enabled, Is.False);
                Assert.That(originals.All(part => !part.forceRenderingOff), Is.True);

                // A passenger continues to sit on the moving seat. The far
                // representation must contain this pose, not a standing bind pose.
                registry.transform.SetPositionAndRotation(Vector3.forward * 34f, Quaternion.Euler(0f, 27f, 0f));
                var seat = new GameObject("Seat").transform;
                seat.SetParent(registry.transform, false);
                seat.localPosition = Vector3.up * .52f;
                Assert.That(CityPedestrianResources.TryGetArchetype(registry.DesignId, out var archetype), Is.True);
                Assert.That(body.TrySeat(seat, archetype.SeatedRide), Is.True);
                body.SetStreetDetail(34f * 34f, true);
                body.Advance(.2f, false, true);
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                var pose = registry.GetComponentsInChildren<MeshRenderer>(true)
                    .Single(part => part.transform.parent == registry.transform && part.name == "Street pose");
                var poseMesh = pose.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(pose.enabled && !skin.enabled && !skin.updateWhenOffscreen, Is.True);
                Assert.That(pose.shadowCastingMode, Is.EqualTo(skin.shadowCastingMode));
                Assert.That(poseMesh.subMeshCount, Is.EqualTo(skin.sharedMesh.subMeshCount));
                Assert.That(worn.All(part => part.enabled && part.forceRenderingOff && !part.updateWhenOffscreen), Is.True);
                registry.transform.position += new Vector3(.37f, .16f, .23f);
                var posed = poseMesh.vertices;
                var bounds = poseMesh.bounds;
                bounds.Expand(.001f);
                Assert.That(posed.All(point => bounds.Contains(point)), Is.True);
                var world = posed.Select(point => pose.transform.TransformPoint(point)).ToArray();
                var seated = CityPedestrianShoeContacts.SkinWorldVertices(skin);
                Assert.That(world.Length, Is.EqualTo(seated.Length));
                Assert.That(world.Zip(seated, Vector3.Distance).Max(), Is.LessThan(.001f));
                camera.farClipPlane = 96f;
                registry.transform.position = Vector3.forward * 140f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(pose.enabled || skin.enabled, Is.False);
                Assert.That(worn.All(part => part.forceRenderingOff && !part.updateWhenOffscreen), Is.True);
                registry.transform.position = Vector3.forward * 6f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(body.IsSeated && !pose.enabled && !skin.enabled, Is.True);
                Assert.That(worn.All(part => !part.forceRenderingOff), Is.True);
                CollectionAssert.AreEqual(originalBounds, worn.Select(part => part.updateWhenOffscreen));
                var mesh = skin.sharedMesh;
                body.Shutdown();
                Assert.That(mesh == null && poseMesh == null, Is.True);
            }
            finally
            {
                CityPedestrianPresentation.PrepareStreetCamera(null);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void StreetWardrobe_PreparesBeforeRevealAndRejectsAnOutdatedOutfit()
        {
            var root = new GameObject("Prepared wardrobe");
            var preparation = new CityNpcDetail.Preparation();
            try
            {
                var camera = new GameObject("Observer").AddComponent<Camera>();
                camera.transform.SetParent(root.transform, false);
                camera.enabled = false;
                camera.fieldOfView = 60f;
                var registry = CityPedestrianDefaultNpcBody.Create(root.transform,
                    DefaultNpcPopulation.PedestrianId(0), CityPedestrianResources.LoadStreetClipDonor());
                var body = registry.gameObject.AddComponent<CityPedestrianPresentation>();
                body.Initialize(registry);
                var wardrobe = registry.GetComponentInChildren<NpcWardrobe>();
                registry.transform.position = Vector3.forward * 14f;
                body.SetStreetDetail(196f, false);
                SkinnedMeshRenderer Combined() => registry.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .SingleOrDefault(part => part.transform.parent == registry.transform);
                void Complete(Action afterCapture = null)
                {
                    preparation.Advance();
                    Assert.That(preparation.Pending, Is.True);
                    afterCapture?.Invoke();
                    Assert.That(System.Threading.SpinWait.SpinUntil(() =>
                    {
                        preparation.Advance();
                        return !preparation.Pending;
                    }, TimeSpan.FromSeconds(5)), Is.True);
                }

                foreach (var step in preparation.Warm(camera.transform.position)) { }
                int parts = CityNpcLod.PartCount;
                TestContext.WriteLine($"Prepared wardrobe parts {parts}, shared channel bytes {CityNpcLod.RetainedBytes}");
                Assert.That(parts, Is.Positive);
                Assert.That(CityNpcLod.RetainedBytes, Is.LessThanOrEqualTo(24L * 1024 * 1024));
                var full = Combined().sharedMesh;
                int vertices = full.vertexCount;
                Assert.That(Combined().enabled, Is.False);
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined().enabled && Combined().sharedMesh == full, Is.True);
                camera.transform.position = Vector3.back * 20f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined().sharedMesh, Is.SameAs(full));

                // Change outfit after the worker captured it but before publication.
                Complete(() => wardrobe.ApplyItems(wardrobe.EquippedItemIds));
                Assert.That(full == null, Is.True);
                Assert.That(Combined(), Is.Null);
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined(), Is.Null);
                Complete();
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined().sharedMesh.vertexCount, Is.LessThan(vertices));
                Assert.That(wardrobe.Street.DistantPose, Is.True);
                camera.fieldOfView = 20f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(wardrobe.Street.DistantPose || Combined().enabled, Is.False);
                Complete();
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined().enabled, Is.True);
                Assert.That(Combined().sharedMesh.vertexCount, Is.EqualTo(vertices));

                // Inside the close-up band the original stays visible. The
                // worker may already prepare the next representation.
                wardrobe.ApplyItems(wardrobe.EquippedItemIds);
                camera.fieldOfView = 60f;
                camera.transform.position = Vector3.forward * 5f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Complete();
                var anticipated = Combined().sharedMesh;
                Assert.That(Combined().enabled, Is.False);
                camera.transform.position = Vector3.zero;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(Combined().enabled && Combined().sharedMesh == anticipated, Is.True);
                Assert.That(CityNpcLod.PartCount, Is.EqualTo(parts));
                body.Shutdown();
            }
            finally
            {
                preparation.Dispose();
                CityPedestrianPresentation.PrepareStreetCamera(null);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void StreetWardrobe_DistantLodReducesVerticesAndPaletteAndRestoresAtZoom()
        {
            var root = new GameObject("Distant pedestrian");
            var camera = new GameObject("Observer").AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 60f;
            camera.transform.SetParent(root.transform, false);
            try
            {
                var registry = CityPedestrianDefaultNpcBody.Create(root.transform,
                    DefaultNpcPopulation.PedestrianId(0), CityPedestrianResources.LoadStreetClipDonor());
                var body = registry.gameObject.AddComponent<CityPedestrianPresentation>();
                body.Initialize(registry);
                registry.transform.position = Vector3.forward * 14f;
                body.SetStreetDetail(196f, false);
                body.Advance(.16f, true, true);
                registry.GetComponentInChildren<CharacterJointDeformation>()?.ApplyPose();
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                var skin = registry.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Single(part => part.transform.parent == registry.transform);
                var full = skin.sharedMesh;
                var materials = skin.sharedMaterials;
                var expected = CityPedestrianShoeContacts.SkinWorldVertices(skin);
                var uv = full.uv;
                camera.transform.position = Vector3.back * 20f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                var far = skin.sharedMesh;
                TestContext.WriteLine($"{registry.DesignId} street LOD vertices {full.vertexCount} -> {far.vertexCount}, " +
                    $"triangles {full.triangles.Length / 3} -> {far.triangles.Length / 3}, " +
                    $"bone matrices {full.bindposes.Length} -> {far.bindposes.Length}");
                Assert.That(far.vertexCount, Is.LessThan(full.vertexCount));
                Assert.That(far.triangles.Length, Is.LessThan(full.triangles.Length));
                Assert.That(far.bindposes.Length, Is.LessThan(full.bindposes.Length));
                Assert.That(far.subMeshCount, Is.EqualTo(full.subMeshCount));
                Assert.That(far.blendShapeCount, Is.EqualTo(full.blendShapeCount));
                Assert.That(CityNpcDetail.LodVerticesSaved, Is.GreaterThanOrEqualTo(full.vertexCount - far.vertexCount));
                Assert.That(CityNpcDetail.LodBonesSaved, Is.Positive);

                // A reduced vertex must match its own source in the current pose,
                // even where a shared hand or ankle had different FBX origins.
                var actual = CityPedestrianShoeContacts.SkinWorldVertices(skin);
                var reducedUv = far.uv;
                int cursor = 0;
                for (int i = 0; i < actual.Length; i++)
                {
                    while (cursor < expected.Length && (Vector3.Distance(expected[cursor], actual[i]) > .0002f ||
                        uv[cursor] != reducedUv[i])) cursor++;
                    if (cursor == expected.Length) Assert.Fail("No source for reduced vertex " + i);
                    cursor++;
                }
                var pose = registry.GetComponentsInChildren<MeshRenderer>(true)
                    .Single(item => item.transform.parent == registry.transform && item.name == "Street pose");
                CollectionAssert.AreEqual(materials, pose.sharedMaterials);
                Assert.That(pose.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(far.vertexCount));
                Assert.That(pose.enabled && !skin.enabled, Is.True);
                camera.fieldOfView = 20f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(skin.enabled && !pose.enabled && skin.sharedMesh == full, Is.True);
                camera.fieldOfView = 60f;
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                Assert.That(skin.sharedMesh, Is.SameAs(far));
                body.Shutdown();
                Assert.That(full == null && far == null, Is.True);
            }
            finally
            {
                CityPedestrianPresentation.PrepareStreetCamera(null);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void StreetWardrobe_SharesGaitAndPreservesGpuSkinning()
        {
            var root = new GameObject("Shared street motion");
            var camera = root.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 60f;
            var bodies = new List<CityPedestrianPresentation>();
            CityNpcCrowdSkin template = null;
            try
            {
                var material = Resources.Load<Material>("Shaders/CityNpcCrowdMaterial");
                Assert.That(material && material.enableInstancing, Is.True);
                Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
                var donor = CityPedestrianResources.LoadStreetClipDonor();
                CityPedestrianPresentation Walker(float phase)
                {
                    var registry = CityPedestrianDefaultNpcBody.Create(root.transform,
                        DefaultNpcPopulation.PedestrianId(0), donor);
                    registry.transform.SetPositionAndRotation(Vector3.forward * 34f, Quaternion.Euler(0f, 19f, 0f));
                    var actor = registry.gameObject.AddComponent<CityPedestrianPresentation>();
                    bodies.Add(actor);
                    actor.Initialize(registry);
                    registry.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    actor.ConfigureCycle(.92f, phase);
                    actor.SetStreetDetail(34f * 34f, false);
                    return actor;
                }

                // Two different phases within one authored frame. The third
                // body is a copy of the second using the ordinary graph.
                var a = Walker(.005f);
                var b = Walker(.006f);
                var reference = Walker(.006f);
                CityPedestrianPresentation.PrepareStreetCamera(camera);
                reference.GetComponentInChildren<NpcWardrobe>().Street.ResetMotion();
                a.Advance(0f, true, true);
                int before = CityNpcCrowd.GaitHits;
                b.Advance(0f, true, true);
                Assert.That(CityNpcCrowd.GaitHits, Is.EqualTo(before + 2));
                reference.Advance(0f, true, true);
                Assert.That(b.WalkCycle, Is.EqualTo(reference.WalkCycle).Within(.00001f));
                Assert.That(Mathf.Abs(a.WalkCycle - b.WalkCycle), Is.GreaterThan(.0005f));
                Assert.That(Vector3.Distance(reference.Registry.LeftFoot.position, b.Registry.LeftFoot.position),
                    Is.LessThan(.004f));
                Assert.That(Vector3.Distance(reference.Registry.RightFoot.position, b.Registry.RightFoot.position),
                    Is.LessThan(.004f));

                var sources = b.Registry.Renderers.OfType<SkinnedMeshRenderer>()
                    .Where(part => part.enabled && part.forceRenderingOff).ToArray();
                Assert.That(sources.Length, Is.GreaterThan(1));
                var surfaces = sources.Select(part => new CityNpcCrowdSkin.Surface(part, Vector4.one)).ToList();
                template = new CityNpcCrowdSkin(surfaces);
                var pose = new CityNpcCrowdSkin.Pose(template, surfaces);
                var mesh = template.Geometry;
                var joints = new List<Vector4>();
                var influence = new List<Vector4>();
                var morph = new List<Vector2>();
                mesh.GetUVs(1, joints);
                mesh.GetUVs(2, influence);
                mesh.GetUVs(3, morph);
                CollectionAssert.AreEqual(sources.SelectMany(source => source.sharedMesh.uv), mesh.uv);
                foreach (float delta in new[] { .13f, .24f })
                {
                    b.Advance(delta, true, true);
                    b.GetComponentInChildren<CharacterJointDeformation>()?.ApplyPose();
                    pose.Sample(b.transform.worldToLocalMatrix, new Vector4(1f, 1f, 0f, 0f));
                    var expected = sources.SelectMany(CityPedestrianShoeContacts.SkinWorldVertices).ToArray();
                    var vertices = mesh.vertices;
                    Assert.That(vertices.Length, Is.EqualTo(expected.Length));
                    float worst = 0f;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 point = vertices[i];
                        for (int d = 0; d < (int)morph[i].y; d++)
                        {
                            var change = template.Deltas[(int)morph[i].x + d].Position;
                            int shape = (int)change.w;
                            point += (Vector3)change * pose.Rows[template.WeightOffset + shape / 4][shape % 4];
                        }
                        Vector4 bind = new(point.x, point.y, point.z, 1f);
                        Vector3 local = default;
                        for (int j = 0; j < 4; j++)
                        {
                            if (influence[i][j] == 0f) continue;
                            int row = (int)joints[i][j];
                            local += influence[i][j] * new Vector3(Vector4.Dot(pose.Rows[row], bind),
                                Vector4.Dot(pose.Rows[row + 1], bind), Vector4.Dot(pose.Rows[row + 2], bind));
                        }
                        worst = Mathf.Max(worst, Vector3.Distance(b.transform.TransformPoint(local), expected[i]));
                    }
                    Assert.That(worst, Is.LessThan(.0002f), "Palette, morphs and contact seams");
                }
            }
            finally
            {
                CityPedestrianPresentation.PrepareStreetCamera(null);
                foreach (var body in bodies) body.Shutdown();
                if (template != null) UnityEngine.Object.DestroyImmediate(template.Geometry);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void KettleHatWalker_DeclaresItsBoilRigAndDetailAtlas()
        {
            // The kettle boils by declaration, the way the hopper's lamp
            // burns: the archetype says so, the prefab carries passive
            // anchors the editor measured in the bind pose, and the
            // runtime factory builds the effect from those. Nothing that
            // moves or emits lives in the asset.
            GameObject prefab = Resources.Load<GameObject>(
                CityPedestrianResources.KettleHatPrefabResourcePath);
            Assert.That(prefab, Is.Not.Null);
            CityPedestrianAssetRegistry registry =
                prefab.GetComponent<CityPedestrianAssetRegistry>();
            Assert.That(registry, Is.Not.Null);
            CityKettleHatRigAnchors anchors =
                prefab.GetComponent<CityKettleHatRigAnchors>();
            if (anchors == null)
            {
                Assert.Ignore(
                    "The Kettle Hat prefab has not been rebuilt with its " +
                    "boil rig yet: run NpcHumanV2AssetSetup.RunBatch after " +
                    "the generator and this contract becomes live.");
            }

            // The declaration itself, on the catalog and nowhere else.
            // Read from the WHOLE catalog rather than the street pool: the
            // Kettle Hat walker stopped roaming on 2026-09-02 and still has
            // to resolve, because the mother's teapot is ten of his
            // renderers borrowed whole.
            IReadOnlyList<CityPedestrianArchetype> archetypes =
                CityPedestrianResources.AllArchetypes;
            Assert.That(
                archetypes
                    .Where(archetype => archetype.CarriesBoilingKettle)
                    .Select(archetype => archetype.DesignId)
                    .ToArray(),
                Is.EqualTo(
                    new[] { CityPedestrianResources.KettleHatDesignId }),
                "Only the Kettle Hat walker declares a boiling kettle.");
            for (int index = 0; index < archetypes.Count; index++)
            {
                GameObject other = CityPedestrianResources.LoadPrefab(
                    archetypes[index]);
                Assert.That(
                    other,
                    Is.Not.Null,
                    $"'{archetypes[index].DesignId}' does not resolve.");
                bool isKettle = string.Equals(
                    archetypes[index].DesignId,
                    CityPedestrianResources.KettleHatDesignId,
                    StringComparison.Ordinal);
                Assert.That(
                    other.GetComponentInChildren<
                        CityKettleHatRigAnchors>(true) != null,
                    Is.EqualTo(isKettle),
                    $"'{archetypes[index].DesignId}' kettle anchors do not " +
                    "match its declaration.");
            }

            // The lid pivot: the head's own frame, under the head, and
            // the lid and knob re-skinned to it and to nothing else.
            Assert.That(anchors.PedestrianRegistry, Is.SameAs(registry));
            Transform head = registry.HeadAnchor;
            Transform pivot = anchors.LidPivot;
            Assert.That(pivot, Is.Not.Null);
            Assert.That(pivot.name, Is.EqualTo(KettleLidAnchorName));
            Assert.That(pivot.parent, Is.SameAs(head));
            Assert.That(
                pivot.localPosition.magnitude,
                Is.LessThanOrEqualTo(KettlePivotRestTolerance));
            Assert.That(
                Quaternion.Angle(pivot.localRotation, Quaternion.identity),
                Is.LessThanOrEqualTo(KettlePivotRestTolerance));
            Assert.That(
                Vector3.Distance(pivot.localScale, Vector3.one),
                Is.LessThanOrEqualTo(KettlePivotRestTolerance));

            Assert.That(anchors.LidRenderer, Is.Not.Null);
            Assert.That(anchors.KnobRenderer, Is.Not.Null);
            Assert.That(
                anchors.LidRenderer.name,
                Is.EqualTo(KettleLidRendererName));
            Assert.That(
                anchors.KnobRenderer.name,
                Is.EqualTo(KettleKnobRendererName));
            for (int index = 0; index < registry.Renderers.Count; index++)
            {
                var skinned = registry.Renderers[index] as SkinnedMeshRenderer;
                Assert.That(
                    skinned,
                    Is.Not.Null,
                    $"'{registry.Renderers[index].name}' must be skinned.");
                Transform[] bones = skinned.bones;
                int pivotReferences = bones.Count(bone => bone == pivot);
                int headReferences = bones.Count(bone => bone == head);
                bool ridesPivot =
                    skinned == anchors.LidRenderer ||
                    skinned == anchors.KnobRenderer;
                Assert.That(
                    pivotReferences,
                    Is.EqualTo(ridesPivot ? 1 : 0),
                    $"'{skinned.name}' pivot references.");
                if (ridesPivot)
                {
                    Assert.That(
                        headReferences,
                        Is.EqualTo(0),
                        $"'{skinned.name}' must be re-bound off the head.");
                    Assert.That(
                        skinned.sharedMesh.bindposes.Length,
                        Is.EqualTo(bones.Length),
                        $"'{skinned.name}' bind poses must still match " +
                        "its bone array: the repoint changes references, " +
                        "never bind poses.");
                }
            }

            // The spout mouth, on the head, at the far end of the spout.
            Transform spout = anchors.SpoutAnchor;
            Assert.That(spout, Is.Not.Null);
            Assert.That(spout.name, Is.EqualTo(KettleSpoutAnchorName));
            Assert.That(spout.parent, Is.SameAs(head));
            float reach = Vector3.Distance(spout.position, head.position);
            Assert.That(
                reach,
                Is.InRange(
                    KettleSpoutReachMinimumMetres,
                    KettleSpoutReachMaximumMetres));
            Assert.That(
                anchors.SpoutReachMetres,
                Is.EqualTo(reach).Within(0.001f));

            // Nothing that moves or emits is in the asset.
            Assert.That(
                prefab.GetComponentsInChildren<ParticleSystem>(true),
                Is.Empty);
            Assert.That(
                prefab.GetComponentsInChildren<CityKettleHatBoilEffect>(true),
                Is.Empty);
            Assert.That(prefab.GetComponentsInChildren<Light>(true), Is.Empty);

            // The detail atlas: one PNG on the import contract, bound
            // through the palette property block so the one shared
            // material survives, and the manifest vouching for its bytes.
            Assert.That(registry.DetailAtlas, Is.Not.Null);
            Assert.That(
                AssetDatabase.GetAssetPath(registry.DetailAtlas),
                Is.EqualTo(KettleHatDetailAtlasPath));
            Assert.That(
                registry.DetailAtlas.width,
                Is.EqualTo(KettleHatDetailAtlasSize));
            Assert.That(
                registry.DetailAtlas.height,
                Is.EqualTo(KettleHatDetailAtlasSize));
            AssertTextureImport(KettleHatDetailAtlasPath, false);

            var manifest = JsonUtility.FromJson<PedestrianModelManifest>(
                System.IO.File.ReadAllText(KettleHatManifestPath));
            Assert.That(manifest, Is.Not.Null);
            Assert.That(
                manifest.signature_effects,
                Is.EqualTo(new[] { BoilingKettleEffectName }));
            Assert.That(manifest.rig_anchors, Has.Length.EqualTo(2));
            Assert.That(
                manifest.rig_anchors.Select(anchor => anchor.name).ToArray(),
                Is.EqualTo(new[] { KettleLidAnchorName, KettleSpoutAnchorName }));
            Assert.That(
                manifest.rig_anchors.All(anchor => anchor.bone == "head"),
                Is.True);
            Assert.That(manifest.texture_bindings, Has.Length.EqualTo(1));
            PedestrianTextureBinding binding = manifest.texture_bindings[0];
            Assert.That(
                binding.texture_asset,
                Is.EqualTo(KettleHatDetailAtlasPath));
            Assert.That(binding.width_px, Is.EqualTo(KettleHatDetailAtlasSize));
            Assert.That(binding.height_px, Is.EqualTo(KettleHatDetailAtlasSize));
            Assert.That(binding.materials, Is.Empty);
            Assert.That(binding.shader_property, Is.EqualTo("_BaseMap"));
            Assert.That(binding.color_space, Is.EqualTo("sRGB"));
            Assert.That(binding.filter_mode, Is.EqualTo("Point"));
            Assert.That(binding.wrap_mode, Is.EqualTo("Clamp"));
            Assert.That(binding.mipmaps, Is.False);
            Assert.That(binding.compression, Is.EqualTo("Uncompressed"));
            Assert.That(binding.uv_channel, Is.EqualTo(0));
            Assert.That(binding.uv_origin, Is.EqualTo("bottom_left"));
            Assert.That(
                binding.uv_safe_inset_px,
                Is.EqualTo(KettleHatDetailAtlasUvInsetPixels));
            Assert.That(binding.material_tint_hex, Is.EqualTo("FFFFFF"));
            Assert.That(binding.tint_source, Is.EqualTo("renderer_palette"));
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                string actual = BitConverter
                    .ToString(sha.ComputeHash(
                        System.IO.File.ReadAllBytes(KettleHatDetailAtlasPath)))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
                Assert.That(
                    binding.sha256,
                    Is.EqualTo(actual).IgnoreCase,
                    "The committed atlas must be the one the generator " +
                    "hashed; repaint it through the generator.");
            }

            Assert.That(binding.regions, Is.Not.Empty);
            Dictionary<string, Renderer> renderersByName = registry.Renderers
                .ToDictionary(
                    renderer => renderer.name,
                    renderer => renderer,
                    StringComparer.Ordinal);
            var texturedRenderers = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < binding.regions.Length; index++)
            {
                PedestrianTextureRegion region = binding.regions[index];
                Assert.That(
                    renderersByName.TryGetValue(
                        region.renderer,
                        out Renderer renderer),
                    Is.True,
                    $"Region '{region.name}' names an unknown renderer " +
                    $"'{region.renderer}'.");
                Assert.That(
                    texturedRenderers.Add(region.renderer),
                    Is.True,
                    $"'{region.renderer}' is claimed by two regions.");
                AssertUvInsideRegion(
                    ((SkinnedMeshRenderer)renderer).sharedMesh,
                    binding,
                    region);
            }

            for (int index = 0; index < registry.RendererBindings.Count; index++)
            {
                CityPedestrianRendererBinding rendererBinding =
                    registry.RendererBindings[index];
                Assert.That(
                    rendererBinding.UsesDetailAtlas,
                    Is.EqualTo(
                        texturedRenderers.Contains(
                            rendererBinding.RendererName)),
                    $"'{rendererBinding.RendererName}' atlas flag.");
            }

            // The atlas reaches exactly the region renderers, tinted by
            // the palette — the inversion of the Hero V2 clothing
            // contract, where the atlas carries its own colour on a
            // material of its own. Checked on an instance: a property
            // block set on the asset's renderer is never serialized and
            // only dirties the asset.
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                CityPedestrianAssetRegistry instanceRegistry =
                    instance.GetComponent<CityPedestrianAssetRegistry>();
                instanceRegistry.ApplyPaletteVariant(KettleAtlasProbeVariant);
                var properties = new MaterialPropertyBlock();
                int baseMapId = Shader.PropertyToID("_BaseMap");
                int baseColorId = Shader.PropertyToID("_BaseColor");
                for (int index = 0;
                     index < instanceRegistry.RendererBindings.Count;
                     index++)
                {
                    CityPedestrianRendererBinding rendererBinding =
                        instanceRegistry.RendererBindings[index];
                    rendererBinding.Renderer.GetPropertyBlock(properties);
                    Texture bound = properties.GetTexture(baseMapId);
                    if (rendererBinding.UsesDetailAtlas)
                    {
                        Assert.That(
                            bound,
                            Is.SameAs(instanceRegistry.DetailAtlas),
                            $"'{rendererBinding.RendererName}' must sample " +
                            "the detail atlas.");
                        // The block stores the tint as float32 while the
                        // binding computes it from the serialized variant
                        // factors, so the two agree to a few thousandths,
                        // not to the bit.
                        const float tintTolerance = 0.002f;
                        Color tint = properties.GetColor(baseColorId);
                        Color expectedTint = rendererBinding.GetColor(
                            KettleAtlasProbeVariant);
                        float tintDifference = Mathf.Max(
                            Mathf.Abs(tint.r - expectedTint.r),
                            Mathf.Abs(tint.g - expectedTint.g),
                            Mathf.Abs(tint.b - expectedTint.b),
                            Mathf.Abs(tint.a - expectedTint.a));
                        Assert.That(
                            tintDifference,
                            Is.LessThan(tintTolerance),
                            $"'{rendererBinding.RendererName}' must keep " +
                            $"its palette tint under the atlas: expected " +
                            $"{expectedTint}, got {tint}.");
                    }
                    else
                    {
                        Assert.That(
                            bound,
                            Is.Null,
                            $"'{rendererBinding.RendererName}' has no " +
                            "atlas region and must stay flat colour.");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Actor_TurnsAtGraphCornerAndKeepsRootUpright()
        {
            GameObject root = new GameObject("Corner Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateCornerPlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation);

                // Simulate a small vertical correction from curb contact.
                // Graph steering must remain planar as the actor turns.
                actor.CharacterController.enabled = false;
                actor.transform.position = new Vector3(-0.001f, 0.24f, 0f);
                actor.CharacterController.enabled = true;
                Physics.SyncTransforms();
                actor.Advance(0.02f);

                Assert.That(
                    actor.MotionState,
                    Is.EqualTo(CityPedestrianMotionState.Walking));
                Assert.That(actor.PreviousNodeIndex, Is.EqualTo(1));
                Assert.That(actor.TargetNodeIndex, Is.EqualTo(2));
                AssertActorRootIsUpright(actor);

                actor.Advance(0.02f);
                Assert.That(actor.LastDisplacement.z, Is.GreaterThan(0f));
                AssertActorRootIsUpright(actor);
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Actor_InitialApproachChoosesClosestBranch()
        {
            GameObject root = new GameObject("Approach Branch Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateApproachBranchPlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation,
                    0xA341316Cu);

                actor.Advance(
                    2.1f,
                    false,
                    Vector3.zero,
                    new[] { 2f, 1f, 0f, 2f });

                Assert.That(
                    actor.PreviousNodeIndex,
                    Is.EqualTo(1));
                Assert.That(
                    actor.TargetNodeIndex,
                    Is.EqualTo(2),
                    "A hidden walker must take the branch that continues " +
                    "toward the stationary player.");
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [TestCase(0f, true)]
        [TestCase(1f, false)]
        public void Actor_AtCrosswalkUsesForcedChoice(
            float crosswalkRoll,
            bool shouldCross)
        {
            GameObject root = new GameObject("Crosswalk Choice Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateCrosswalkChoicePlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation);
                actor.ForceNextCrosswalkRoll(crosswalkRoll);

                actor.Advance(
                    1.1f,
                    false,
                    Vector3.zero);

                Assert.That(actor.CrosswalkDecisionCount, Is.EqualTo(1));
                Assert.That(
                    actor.CrosswalksTaken,
                    Is.EqualTo(shouldCross ? 1 : 0));
                Assert.That(
                    actor.TargetNodeIndex,
                    Is.EqualTo(shouldCross ? 3 : 2));
                Assert.That(
                    actor.MotionState,
                    Is.EqualTo(CityPedestrianMotionState.Walking));
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Actor_ResidentDestinationCrossesWaitsAndResumesFromDeadEnd()
        {
            GameObject root = new GameObject("Resident Destination Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateCrosswalkChoicePlan();
                actor = CreateBoundActor(root.transform, plan, plan.SpawnAnchors[0], 1, out presentation);
                IReadOnlyList<float> toCross = CityBusStopWaitPlanner.CreateNodeDistances(plan, 3);
                actor.SetResidentDestination(3, toCross);
                actor.ForceNextCrosswalkRoll(1f);
                actor.Advance(1.1f);
                Assert.That(actor.TargetNodeIndex, Is.EqualTo(3),
                    "A scheduled route must cross when required, regardless of the roaming crosswalk roll.");
                for (int step = 0; step < 14 && !actor.IsAtResidentDestination; step++) actor.Advance(.2f);
                Assert.That(actor.MotionState, Is.EqualTo(CityPedestrianMotionState.WaitingAtDestination));
                Assert.That(PlanarDistance(actor.Position, plan.Nodes[3].Position),
                    Is.LessThanOrEqualTo(CityPedestrianActor.ArrivalRadius + .001f));
                Vector3 arrived = actor.Position;
                actor.SetResidentDestination(3, toCross);
                actor.Advance(1f);
                Assert.That(actor.Position, Is.EqualTo(arrived), "Repeating the same task must preserve its waiting state.");

                actor.SetResidentDestination(2, CityBusStopWaitPlanner.CreateNodeDistances(plan, 2));
                actor.Advance(.01f);
                Assert.That(actor.TargetNodeIndex, Is.EqualTo(1),
                    "Leaving a destination at a dead end requires the link behind the walker.");
                for (int step = 0; step < 30 && !actor.IsAtResidentDestination; step++) actor.Advance(.2f);
                Assert.That(actor.IsAtResidentDestination, Is.True);
                Assert.That(actor.ResidentDestinationNode, Is.EqualTo(2));
                actor.ClearResidentDestination();
                Assert.That(actor.ResidentDestinationNode, Is.EqualTo(-1));
                Assert.That(actor.MotionState, Is.EqualTo(CityPedestrianMotionState.Walking));
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Actor_ResidentDestinationSurvivesStopOwnershipAndResume()
        {
            GameObject root = new GameObject("Resident Stop Override Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateCrosswalkChoicePlan();
                actor = CreateBoundActor(root.transform, plan, plan.SpawnAnchors[0], 1, out presentation);
                actor.SetResidentDestination(3, CityBusStopWaitPlanner.CreateNodeDistances(plan, 3));
                Assert.That(actor.BeginStopApproach(2, plan.Nodes[2].Position, Vector3.forward,
                    CityBusStopWaitPlanner.CreateNodeDistances(plan, 2)), Is.True);
                for (int step = 0; step < 160 && actor.MotionState != CityPedestrianMotionState.WaitingAtStop; step++)
                    actor.Advance(.05f);
                Assert.That(actor.MotionState, Is.EqualTo(CityPedestrianMotionState.WaitingAtStop));
                Assert.That(actor.ResidentDestinationNode, Is.EqualTo(3));

                actor.ResumeRoaming(2);
                actor.Advance(.01f);
                Assert.That(actor.TargetNodeIndex, Is.EqualTo(1));
                for (int step = 0; step < 30 && !actor.IsAtResidentDestination; step++) actor.Advance(.2f);
                Assert.That(actor.IsAtResidentDestination, Is.True);
                Assert.That(actor.ResidentDestinationNode, Is.EqualTo(3));
                actor.ReleasePresentation(root.transform);
                Assert.That(actor.ResidentDestinationNode, Is.EqualTo(-1), "A reused actor cannot inherit its former resident's task.");
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Presentation_ResidentLodPreservesElapsedTimeAndForcesActions()
        {
            GameObject root = new GameObject("Resident Animation LOD Test Root");
            CityPedestrianPresentation presentation = null;
            try
            {
                presentation = CreateStandalonePresentation(root.transform);
                int evaluations = 0;
                float elapsed = 0f;
                presentation.Advanced += delta => { evaluations++; elapsed += delta; };
                presentation.MinimumEvaluationInterval = .125f;
                for (int tick = 0; tick < 3; tick++) presentation.Advance(.03125f, true);
                Assert.That(evaluations, Is.Zero);
                presentation.Advance(.03125f, true);
                Assert.That(evaluations, Is.EqualTo(1));
                Assert.That(elapsed, Is.EqualTo(.125f));
                presentation.Advance(.03125f, true);
                presentation.Advance(0f, true, true);
                Assert.That(evaluations, Is.EqualTo(2));
                Assert.That(elapsed, Is.EqualTo(.15625f), "An immediate tick must consume the pending animation time exactly once.");

                presentation.MinimumEvaluationInterval = 10f;
                Assert.That(presentation.ApplyAuthoredAction(presentation.Registry.IdleClip, .5f, 1f), Is.True);
                presentation.Advance(.03125f, false);
                Assert.That(evaluations, Is.EqualTo(3), "Authored actions must evaluate even below the distance interval.");
                Assert.That(elapsed, Is.EqualTo(.1875f));
                presentation.ClearAuthoredAction();
                presentation.Advance(.03125f, true);
                presentation.ConfigureCycle(.91f, 0f);
                Assert.That(presentation.MinimumEvaluationInterval, Is.Zero);
                presentation.Advance(.03125f, true);
                Assert.That(evaluations, Is.EqualTo(4));
                Assert.That(elapsed, Is.EqualTo(.21875f), "Rebinding a cycle must drop its former resident's pending time.");
            }
            finally
            {
                presentation?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Factory_StaggersRandomizedFogBandSpawns()
        {
            GameObject root = new GameObject("Spawn Cap Test Root");
            CityPedestrianDirector director = null;
            try
            {
                CityPedestrianPopulationProfile profile = CreateLocalSpawnProfile();
                Transform player = CreatePlayer(root.transform);
                CityPedestrianPlan plan = CreateDistanceSpawnPlan(
                    CreateRingAnchorPositions(
                        profile.DaytimePopulation));
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    profile,
                    () => false);

                Assert.That(
                    director.Count,
                    Is.EqualTo(profile.DaytimePopulation));
                Assert.That(
                    director.PoolCapacity,
                    Is.EqualTo(profile.PoolSize));
                Assert.That(
                    director.PoolCapacity,
                    Is.GreaterThan(director.Count),
                    "Spare presentations let a repeat encounter vary the mix.");
                Assert.That(director.ActiveCount, Is.Zero);

                float initialDelay = director.TimeUntilNextSpawn;
                Assert.That(
                    initialDelay,
                    Is.InRange(
                        CityPedestrianDirector.MinimumInitialSpawnDelay,
                        CityPedestrianDirector.MaximumInitialSpawnDelay));
                director.Advance(initialDelay * 0.5f);
                Assert.That(
                    director.ActiveCount,
                    Is.Zero,
                    "The first pedestrian must honor its random delay.");
                director.Advance((initialDelay * 0.5f) + 0.01f);
                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(profile.MaximumSpawnsPerEvent),
                    "One event activates a bounded batch, not the street.");

                // Below the target population the next event follows on the
                // short fill cadence, so a street or a bus ride does not stay
                // empty for the long replacement delay.
                float fillDelay = director.TimeUntilNextSpawn;
                Assert.That(
                    fillDelay,
                    Is.InRange(
                        CityPedestrianDirector.MinimumFillSpawnDelay,
                        CityPedestrianDirector.MaximumFillSpawnDelay));
                director.Advance(fillDelay * 0.5f);
                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(profile.MaximumSpawnsPerEvent),
                    "Each event must honor its own random delay.");

                for (int step = 0;
                     step < profile.DaytimePopulation &&
                     director.ActiveCount < profile.DaytimePopulation;
                     step++)
                {
                    director.Advance(
                        director.TimeUntilNextSpawn + 0.01f);
                }

                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(profile.DaytimePopulation),
                    "The daytime population must reach the profile target.");
                Assert.That(
                    director.TimeUntilNextSpawn,
                    Is.InRange(
                        CityPedestrianDirector.MinimumSpawnCooldown,
                        CityPedestrianDirector.MaximumSpawnCooldown),
                    "At the target only replacements remain, so the long " +
                    "cadence returns.");
                CityPedestrianActor[] active = director.Actors
                    .Where(candidate => candidate.IsSpawned)
                    .ToArray();
                // Every pooled body is a different permanent person, so a
                // full population is always a mix of people even while the
                // catalog holds a single model.
                Assert.That(
                    active.Select(candidate => candidate.Presentation
                            .GetComponent<CityPedestrianDefaultNpcBody>()
                            ?.CharacterId)
                        .Distinct(StringComparer.Ordinal)
                        .Count(),
                    Is.EqualTo(active.Length),
                    "A full street must be made of distinct population " +
                    "walkers.");
                Assert.That(
                    active.Count(
                        candidate => string.Equals(
                            candidate.DesignId,
                            CityPedestrianResources.HelmetLampDesignId,
                            StringComparison.Ordinal)),
                    Is.LessThanOrEqualTo(1),
                    "Only one pooled hopper exists, so only one worn light " +
                    "can be in the world.");
                // Ordinary designs now repeat within their pooled instance
                // limits, so compare the distinct set against the catalog.
                CollectionAssert.IsSubsetOf(
                    active.Select(candidate => candidate.DesignId)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray(),
                    CityPedestrianResources.Archetypes
                        .Select(archetype => archetype.DesignId)
                        .ToArray(),
                    "Every active design must come from the shared catalog.");
                for (int index = 0; index < active.Length; index++)
                {
                    Assert.That(
                        CityPedestrianResources.TryGetArchetype(
                            active[index].DesignId,
                            out CityPedestrianArchetype archetype),
                        Is.True);
                    Assert.That(
                        active[index].MovementSpeed,
                        Is.InRange(
                            archetype.MinimumMovementSpeed,
                            archetype.MaximumMovementSpeed));
                    Assert.That(
                        active[index].AnimationSpeed,
                        Is.InRange(
                            archetype.MinimumAnimationSpeed,
                            archetype.MaximumAnimationSpeed));
                }

                Assert.That(
                    active.Select(candidate => candidate.SpawnAnchorId)
                        .Distinct(StringComparer.Ordinal).Count(),
                    Is.EqualTo(active.Length));
                for (int first = 0; first < active.Length; first++)
                {
                    for (int second = first + 1;
                         second < active.Length;
                         second++)
                    {
                        Assert.That(
                            PlanarDistance(
                                active[first].Position,
                                active[second].Position),
                            Is.GreaterThan(
                                (CityPedestrianPlanner.AgentRadius * 2f) +
                                CityPedestrianDirector
                                    .CollisionActivationPadding));
                    }
                }

                // The whole population, not just the first pair, must stay
                // inside the band proven hidden at the widest production 16:9
                // frustum corner after a combined camera and visual-envelope
                // depth offset.
                Assert.That(
                    ConservativeFogTransmittance(
                        CityPedestrianDirector.MinimumSpawnDistance),
                    Is.LessThan(0.002f),
                    "The spawn band must stay hidden.");
                for (int index = 0; index < active.Length; index++)
                {
                    CityPedestrianSpawnAnchor spawnAnchor =
                        plan.SpawnAnchors.Single(
                            candidate => string.Equals(
                                candidate.Id,
                                active[index].SpawnAnchorId,
                                StringComparison.Ordinal));
                    Assert.That(
                        PlanarDistance(
                            player.position,
                            spawnAnchor.Position),
                        Is.InRange(
                            CityPedestrianDirector.MinimumSpawnDistance,
                            CityPedestrianDirector.MaximumSpawnDistance));
                }

                AssertRuntimeCollisionContract(director);
                Vector3[] frozen = active
                    .Select(candidate => candidate.Position)
                    .ToArray();
                director.Advance(0f);
                CollectionAssert.AreEqual(
                    frozen,
                    active.Select(candidate => candidate.Position).ToArray());
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Factory_NightSpawnsMuchLessOftenAndOnlyOneActor()
        {
            GameObject root = new GameObject("Night Spawn Test Root");
            CityPedestrianDirector director = null;
            bool isNight = true;
            try
            {
                const int anchorCount = CityPedestrianDirector.NightMaximumActiveModels + 1;
                Transform player = CreatePlayer(root.transform);
                CityPedestrianPlan plan = CreateDistanceSpawnPlan(
                    CreateRingAnchorPositions(anchorCount));
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    CityPedestrianResources.LoadPrefab(),
                    () => isNight);

                Assert.That(director.IsNightSpawnMode, Is.True);
                Assert.That(
                    director.CurrentActiveLimit,
                    Is.EqualTo(
                        CityPedestrianDirector.NightMaximumActiveModels));
                Assert.That(
                    CityPedestrianDirector.NightMaximumActiveModels,
                    Is.LessThan(
                        CityPedestrianDirector.MaximumActiveModels),
                    "Night must stay markedly sparser than the day street.");
                Assert.That(
                    director.TimeUntilNextSpawn,
                    Is.InRange(
                        CityPedestrianDirector.MinimumNightInitialSpawnDelay,
                        CityPedestrianDirector.MaximumNightInitialSpawnDelay));
                Assert.That(
                    CityPedestrianDirector.MinimumNightInitialSpawnDelay,
                    Is.GreaterThanOrEqualTo(
                        CityPedestrianDirector.MaximumInitialSpawnDelay *
                        2f));

                AdvanceToNextSpawn(director);
                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(1),
                    "Night activates one walker per event, never a batch.");
                Assert.That(
                    director.TimeUntilNextSpawn,
                    Is.InRange(
                        CityPedestrianDirector.MinimumNightSpawnCooldown,
                        CityPedestrianDirector.MaximumNightSpawnCooldown),
                    "Night keeps its long cadence instead of the day fill " +
                    "cadence, even while below its own population.");
                Assert.That(
                    CityPedestrianDirector.MinimumNightSpawnCooldown,
                    Is.GreaterThanOrEqualTo(
                        CityPedestrianDirector.MaximumSpawnCooldown * 2f));

                for (int step = 0; step < anchorCount; step++)
                {
                    director.Advance(
                        CityPedestrianDirector.MaximumNightSpawnCooldown +
                        1f);
                }

                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(
                        CityPedestrianDirector.NightMaximumActiveModels),
                    "Night must settle exactly on its own population.");

                isNight = false;
                director.Advance(0f);
                Assert.That(director.IsNightSpawnMode, Is.False);
                Assert.That(
                    director.CurrentActiveLimit,
                    Is.GreaterThan(
                        CityPedestrianDirector.NightMaximumActiveModels));
                Assert.That(
                    director.TimeUntilNextSpawn,
                    Is.InRange(
                        CityPedestrianDirector.MinimumInitialSpawnDelay,
                        CityPedestrianDirector.MaximumInitialSpawnDelay));
                AdvanceToNextSpawn(director);
                Assert.That(
                    director.ActiveCount,
                    Is.GreaterThan(
                        CityPedestrianDirector.NightMaximumActiveModels),
                    "Day mode fills past the night population.");
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Factory_DaytimeFastForwardsAndCompletesInitialApproach()
        {
            GameObject root = new GameObject(
                "Distant Pedestrian Simulation Test Root");
            CityPedestrianDirector director = null;
            bool isNight = false;
            try
            {
                Transform player = CreatePlayer(root.transform);
                CityPedestrianPlan plan = CreateLongApproachPlan();
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    CityPedestrianResources.LoadPrefab(),
                    () => isNight);
                AdvanceToNextSpawn(director);

                CityPedestrianActor actor = director.Actors.Single(
                    candidate => candidate.IsSpawned);
                const float approachBudget = 50f;
                const float simulationStep = 0.1f;
                float elapsed = 0f;
                while (PlanarDistance(actor.Position, player.position) >
                           CityPedestrianDirector
                               .InitialApproachCompletionDistance &&
                       elapsed < approachBudget)
                {
                    director.Advance(simulationStep);
                    elapsed += simulationStep;
                }

                Assert.That(
                    PlanarDistance(actor.Position, player.position),
                    Is.LessThanOrEqualTo(
                        CityPedestrianDirector
                            .InitialApproachCompletionDistance + 0.01f),
                    "A daytime walker must enter the encounter radius " +
                    "while the player remains stationary.");
                const int actorIndex = 0;
                Assert.That(
                    director.IsActorInInitialApproach(actorIndex),
                    Is.False,
                    "Approach guidance must end after the first encounter.");

                actor.transform.position = new Vector3(0f, 0f, -70f);
                Physics.SyncTransforms();
                director.Advance(0f);
                Assert.That(
                    director.IsActorInInitialApproach(actorIndex),
                    Is.False,
                    "A walker must not resume pursuing the player after " +
                    "ordinary roaming carries it away.");

                actor.transform.position = new Vector3(
                    0f,
                    0f,
                    -CityPedestrianDirector
                        .DaytimeDistantSimulationInnerDistance + 1f);
                Physics.SyncTransforms();
                director.Advance(1f);
                // Against the CATALOG's own band rather than the planner's
                // `1.0`-`1.3`, which is the speed a walker is planned at
                // before its design overrides it. The two agreed only by
                // accident: the Chair Carrier led the catalog and his
                // `1.18`-`1.30` sat inside the planner band, so when he came
                // off the street on 2026-09-02 the babushka led it instead
                // and walked her authored `0.78`-`0.90` straight through this
                // assertion. What the test is actually for is the difference
                // between an AUTHORED gait and the distant-simulation
                // fast-forward, so it asks the designs.
                Assert.That(
                    CityPedestrianResources.TryGetArchetype(
                        CityPedestrianResources.BabushkaDesignId,
                        out CityPedestrianArchetype pooledDesign),
                    Is.True,
                    "This director pools the legacy single prefab.");
                float slowest = pooledDesign.MinimumMovementSpeed;
                float fastest = pooledDesign.MaximumMovementSpeed;
                Assert.That(
                    actor.LastDisplacement.magnitude,
                    Is.InRange(slowest - 0.01f, fastest + 0.01f),
                    "A walker near the renderable range must use its authored " +
                    "walking speed.");

                isNight = true;
                actor.transform.position = new Vector3(
                    0f,
                    0f,
                    -CityPedestrianDirector.MaximumSpawnDistance);
                Physics.SyncTransforms();
                director.Advance(1f);
                Assert.That(director.IsNightSpawnMode, Is.True);
                Assert.That(
                    actor.LastDisplacement.magnitude,
                    Is.InRange(slowest - 0.01f, fastest + 0.01f),
                    "Night walkers must retain their sparse authored pace.");
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Factory_DefaultHomeReturnReachesStationaryPlayer()
        {
            GameObject root = new GameObject(
                "Production Pedestrian Approach Test Root");
            CityPedestrianDirector director = null;
            try
            {
                const int citySeed = 20260727;
                CityLayout layout = CityLayoutGenerator.Generate(
                    CityBlueprintCatalog.Default,
                    CityGenerationSettings.Default,
                    citySeed);
                CityStreetSurfacePlan surfaces =
                    CityStreetSurfacePlanner.Create(layout);
                CityPedestrianPlan plan = CityPedestrianPlanner.Create(
                    layout,
                    citySeed,
                    surfaces);
                Transform player = CreatePlayer(root.transform);
                player.position =
                    layout.PlayerHome.SidewalkArrivalPosition +
                    Vector3.up *
                    (CityStreetSurfacePlanner.SidewalkTop +
                     PlayerFactory.GroundedRootOffset);
                int closestPlanNodeIndex = Enumerable.Range(
                        0,
                        plan.Nodes.Count)
                    .OrderBy(index => PlanarDistance(
                        plan.Nodes[index].Position,
                        player.position))
                    .First();
                CityPedestrianNode closestPlanNode =
                    plan.Nodes[closestPlanNodeIndex];
                float closestPlanNodeDistance = PlanarDistance(
                    closestPlanNode.Position,
                    player.position);
                HashSet<int> playerComponent = CollectReachableNodes(
                    plan,
                    closestPlanNodeIndex);
                float[] playerComponentAnchorDistances = plan.SpawnAnchors
                    .Where(anchor => playerComponent.Contains(
                        anchor.FirstNodeIndex))
                    .Select(anchor => PlanarDistance(
                        anchor.Position,
                        player.position))
                    .OrderBy(distance => distance)
                    .ToArray();
                int anchorsInSpawnBand = plan.SpawnAnchors.Count(
                    anchor => PlanarDistance(
                        anchor.Position,
                        player.position) >=
                              CityPedestrianDirector.MinimumSpawnDistance &&
                              PlanarDistance(
                                  anchor.Position,
                                  player.position) <=
                              CityPedestrianDirector.MaximumSpawnDistance);
                Physics.SyncTransforms();
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    CityPedestrianResources.LoadPrefab(),
                    () => false);

                const float encounterBudget = 60f;
                const float simulationStep = 0.1f;
                bool encountered = false;
                int maximumActiveCount = 0;
                float closestActorDistance = float.PositiveInfinity;
                float elapsed = 0f;
                while (!encountered && elapsed < encounterBudget)
                {
                    director.Advance(simulationStep);
                    elapsed += simulationStep;
                    maximumActiveCount = Mathf.Max(
                        maximumActiveCount,
                        director.ActiveCount);
                    for (int index = 0;
                         index < director.Actors.Count;
                         index++)
                    {
                        CityPedestrianActor actor =
                            director.Actors[index];
                        if (!actor.IsSpawned)
                        {
                            continue;
                        }

                        float actorDistance = PlanarDistance(
                            actor.Position,
                            player.position);
                        closestActorDistance = Mathf.Min(
                            closestActorDistance,
                            actorDistance);
                        if (actorDistance <=
                            CityPedestrianDirector
                                .InitialApproachCompletionDistance + 0.01f)
                        {
                            encountered = true;
                            break;
                        }
                    }
                }

                Assert.That(
                    encountered,
                    Is.True,
                    "The production home-return graph must deliver a " +
                    "walker to a stationary player within the daytime " +
                    $"encounter budget. Anchors in band: " +
                    $"{anchorsInSpawnBand}; maximum active: " +
                    $"{maximumActiveCount}; closest distance: " +
                    $"{closestActorDistance:0.00} m; closest graph node: " +
                    $"{closestPlanNode.Id} at " +
                    $"{closestPlanNodeDistance:0.00} m; player-component " +
                    $"anchor distances: " +
                    $"{string.Join(",", playerComponentAnchorDistances)}; " +
                    "actors: " +
                    string.Join(
                        "; ",
                        director.Actors.Select(actor =>
                            $"{actor.Position} target=" +
                            $"{actor.TargetNodeIndex} previous=" +
                            $"{actor.PreviousNodeIndex} state=" +
                            $"{actor.MotionState}")));
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Factory_DelaysSpawnUntilStaticOverlapClears()
        {
            GameObject root = new GameObject("Overlap Test Root");
            GameObject blocker = null;
            CityPedestrianDirector director = null;
            try
            {
                Transform player = CreatePlayer(root.transform);
                CityPedestrianPlan plan = CreateDistanceSpawnPlan(
                    new[] { new Vector3(0f, 0f, -76f) });
                blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blocker.name = "Spawn Blocker";
                blocker.transform.SetParent(root.transform, false);
                blocker.transform.position = new Vector3(0f, 0.85f, -76f);
                blocker.transform.localScale = new Vector3(2f, 2f, 2f);
                Physics.SyncTransforms();

                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    CityPedestrianResources.LoadPrefab(),
                    () => false);
                AdvanceToNextSpawn(director);

                Assert.That(director.ActiveCount, Is.Zero);
                Assert.That(director.Actors[0].CollisionEnabled, Is.False);

                UnityEngine.Object.DestroyImmediate(blocker);
                blocker = null;
                Physics.SyncTransforms();
                AdvanceToNextSpawn(director);

                Assert.That(director.ActiveCount, Is.EqualTo(1));
                Assert.That(director.Actors[0].CollisionEnabled, Is.True);
            }
            finally
            {
                director?.Shutdown();
                if (blocker != null)
                {
                    UnityEngine.Object.DestroyImmediate(blocker);
                }

                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AmbientWalkers_HeadOnClearOppositeShouldersOrYieldInTheTurnout(bool singleFile)
        {
            float halfWidth = singleFile ? .44f : .64f;
            var pavement = new RoadWalkableArea(new[] { Rect.MinMaxRect(-halfWidth, -8f, halfWidth, 8f) });
            if (singleFile) pavement.Add(Rect.MinMaxRect(-1.25f, -3.2f, halfWidth, -1.85f));
            var movement = new CityAmbientWalking(CreateAmbientTestWalk(), pavement);
            Assert.That(movement.HasClearance(new Vector3(.46f, 0f, 0f)), Is.False,
                "The previous fixed offset cannot fit on this pavement.");
            var north = new CityAmbientWalking.Route(0, -1, 7.95f);
            var south = new CityAmbientWalking.Route(0, 1, 6.05f);
            Vector3 northFeet = new Vector3(0f, 0f, .95f);
            Vector3 southFeet = new Vector3(0f, 0f, -.95f);
            var contacts = new CityAmbientWalking.Contact[2];
            bool yieldedInPocket = false;
            for (int step = 0; step < 230 && (northFeet.z > -3.7f || southFeet.z < .75f); step++)
            {
                contacts[1] = new CityAmbientWalking.Contact(2, southFeet, CityAmbientWalking.Radius, south);
                movement.Advance(ref north, 1, northFeet, .82f, .05f, contacts, contacts.Length, out northFeet, out _);
                contacts[0] = new CityAmbientWalking.Contact(1, northFeet, CityAmbientWalking.Radius, north);
                movement.Advance(ref south, 2, southFeet, .82f, .05f, contacts, contacts.Length, out southFeet, out _);
                yieldedInPocket |= south.InPocket && Mathf.Abs(southFeet.x) > .5f;
                Assert.That(PlanarDistance(northFeet, southFeet), Is.GreaterThanOrEqualTo(.565f));
                Assert.That(north.Direction, Is.EqualTo(-1));
                Assert.That(south.Direction, Is.EqualTo(1));
                Assert.That(pavement.Contains(northFeet, CityAmbientWalking.Radius), Is.True);
                Assert.That(pavement.Contains(southFeet, CityAmbientWalking.Radius), Is.True);
            }
            Assert.That(northFeet.z, Is.LessThanOrEqualTo(-3.7f), $"Priority walker ended at {northFeet}, yielding walker at {southFeet}.");
            Assert.That(southFeet.z, Is.GreaterThanOrEqualTo(.75f), $"Yielding walker ended at {southFeet}.");
            Assert.That(yieldedInPocket, Is.EqualTo(singleFile));
        }

        [Test]
        public void AmbientWalkers_ClearAStationaryResidentWithoutWaitingForThemToMove()
        {
            var pavement = new RoadWalkableArea(new[] { Rect.MinMaxRect(-1.02f, -8f, 1.02f, 8f) });
            var movement = new CityAmbientWalking(CreateAmbientTestWalk(), pavement);
            var walk = new CityAmbientWalking.Route(0, 1, 5.4f);
            Vector3 feet = new Vector3(0f, 0f, -1.6f);
            var contacts = new[] { new CityAmbientWalking.Contact(-2, Vector3.zero, .35f) };
            for (int step = 0; step < 140 && feet.z < 1.2f; step++)
            {
                movement.Advance(ref walk, 1, feet, .82f, .05f, contacts, contacts.Length, out feet, out _);
                Assert.That(PlanarDistance(feet, Vector3.zero), Is.GreaterThanOrEqualTo(.665f));
            }
            Assert.That(feet.z, Is.GreaterThanOrEqualTo(1.2f));
        }

        private static CityAmbientWalkPlan CreateAmbientTestWalk()
        {
            var street = new CityPedestrianPlan(1, 2, 3u, CityPedestrianPlanner.AgentRadius,
                new[]
                {
                    new CityPedestrianNode("south", new Vector3(0f, 0f, -7f), false),
                    new CityPedestrianNode("north", new Vector3(0f, 0f, 7f), false)
                },
                new[] { new CityPedestrianLink("street", 0, 1, CityPedestrianLinkKind.Sidewalk) },
                System.Array.Empty<CityPedestrianSpawnAnchor>(),
                new[] { Rect.MinMaxRect(-1.3f, -8f, 1.3f, 8f) });
            return new CityAmbientWalkPlan(street);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PassingActors_AtTurnoutCornerReachDestinationsWithoutTurningBack(bool obstacleOnExit)
        {
            GameObject root = new GameObject("Turnout Corner Passing Test");
            CityPedestrianDirector director = null;
            CityPedestrianActor guest = null, yielding = null;
            CityPedestrianPresentation guestPresentation = null, yieldingPresentation = null;
            try
            {
                CityPedestrianCollision.EnsureRuntimePolicy();
                var plan = new CityPedestrianPlan(1, 2, 3u, CityPedestrianPlanner.AgentRadius,
                    new[]
                    {
                        new CityPedestrianNode("north", new Vector3(0f, 0f, 3f), false),
                        new CityPedestrianNode("corner", Vector3.zero, false),
                        new CityPedestrianNode("east", new Vector3(4f, 0f, 0f), false)
                    },
                    new[]
                    {
                        new CityPedestrianLink("north-corner", 0, 1, CityPedestrianLinkKind.Sidewalk),
                        new CityPedestrianLink("corner-east", 1, 2, CityPedestrianLinkKind.Sidewalk)
                    },
                    new[]
                    {
                        new CityPedestrianSpawnAnchor("guest", new Vector3(0f, 0f, 2f), 0, 1),
                        new CityPedestrianSpawnAnchor("yielding", new Vector3(0f, 0f, .75f), 1, 0)
                    },
                    new[] { Rect.MinMaxRect(-1.2f, -1.2f, 5f, 4f) });
                guest = CreateBoundActor(root.transform, plan, plan.SpawnAnchors[0], 1, out guestPresentation);
                yielding = CreateBoundActor(root.transform, plan, plan.SpawnAnchors[1], 0, out yieldingPresentation);
                guest.ReleasePresentation(root.transform);
                yielding.ReleasePresentation(root.transform);
                Transform player = CreatePlayer(root.transform);
                player.position = new Vector3(0f, 0f, 20f);
                director = root.AddComponent<CityPedestrianDirector>();
                director.Initialize(plan, new[] { guest, yielding },
                    new[] { guestPresentation, yieldingPresentation }, player, root.transform, () => false);
                guest.PrepareSpawn(plan, plan.SpawnAnchors[0], 1, 1f, .91f, 0f, 0, 1u);
                guest.BindPresentation(guestPresentation);
                yielding.PrepareSpawn(plan, plan.SpawnAnchors[1], 0, 1f, .91f, 0f, 0, 2u);
                yielding.BindPresentation(yieldingPresentation);
                guest.SetResidentDestination(2, CityBusStopWaitPlanner.CreateNodeDistances(plan, 2));
                yielding.SetResidentDestination(0, CityBusStopWaitPlanner.CreateNodeDistances(plan, 0));
                Physics.SyncTransforms();

                // The northbound walker backs into the genuine east-side turnout.
                // Its guest then turns east at the corner, across that parked body.
                Assert.That(yielding.TryBeginPassingRetreat(guest.transform, .75f), Is.True);
                const float step = .05f;
                for (int frame = 0; frame < 80; frame++) yielding.Advance(step);
                Assert.That(yielding.IsPassingRetreat, Is.True);
                Assert.That(yielding.Position.x, Is.GreaterThan(.75f));
                Assert.That(Mathf.Abs(yielding.Position.z), Is.LessThan(.05f));
                Assert.That(yielding.LastDisplacement.sqrMagnitude, Is.LessThan(.000001f));

                if (obstacleOnExit)
                {
                    GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    obstacle.name = "Exit Path Obstacle";
                    obstacle.transform.SetParent(root.transform, false);
                    obstacle.transform.position = new Vector3(2f, 1f, 0f);
                    obstacle.transform.localScale = new Vector3(.6f, 2f, .7f);
                    Physics.SyncTransforms();
                }

                var trajectory = new List<string>(14);
                float minimumGap = PlanarDistance(guest.Position, yielding.Position);
                int frames = 0;
                Record(0);
                for (; frames < 240 &&
                    (!guest.IsAtResidentDestination || !yielding.IsAtResidentDestination); frames++)
                {
                    director.Advance(step);
                    minimumGap = Mathf.Min(minimumGap, PlanarDistance(guest.Position, yielding.Position));
                    if ((frames + 1) % 20 == 0) Record(frames + 1);
                    Assert.That(guest.ResidentDestinationNode, Is.EqualTo(2));
                    Assert.That(yielding.ResidentDestinationNode, Is.EqualTo(0));
                    Assert.That(guest.DetourCount, Is.Zero, "Passing must preserve the guest's forward journey.");
                    Assert.That(yielding.DetourCount, Is.Zero, "The turnout must resume the same journey.");
                    Assert.That(PlanarDistance(guest.Position, yielding.Position),
                        Is.GreaterThanOrEqualTo(guest.AgentRadius + yielding.AgentRadius - .025f),
                        "Passing walkers must keep their capsules apart.");
                }

                Record(frames);
                string progress = $"Obstacle={obstacleOnExit}; frames={frames}; minimumGap={minimumGap:F4}\n" +
                    string.Join("\n", trajectory);
                Assert.That(guest.IsAtResidentDestination, Is.True,
                    "The guest must pass the occupied turnout and reach the east destination.\n" + progress);
                Assert.That(yielding.IsAtResidentDestination, Is.True,
                    "The yielding walker must leave its bay and reach the north destination.\n" + progress);

                void Record(int frame) => trajectory.Add($"frame={frame}: guest {State(guest)}; yielding {State(yielding)}");

                string State(CityPedestrianActor actor) =>
                    $"pos={actor.Position:F3} state={actor.MotionState} leg={actor.PreviousNodeIndex}->{actor.TargetNodeIndex}" +
                    $" destination={actor.ResidentDestinationNode} yield={actor.IsYielding} retreat={actor.IsPassingRetreat}" +
                    $" displacement={actor.LastDisplacement:F4} lateral={actor.LateralOffset:F4}" +
                    $" blocked={actor.BlockedTime:F3} detours={actor.DetourCount}";
            }
            finally
            {
                if (director != null && director.IsInitialized) director.Shutdown();
                else
                {
                    ReleaseBoundActor(guest, guestPresentation, root.transform);
                    ReleaseBoundActor(yielding, yieldingPresentation, root.transform);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CollisionLayer_IsPhysicalButExcludedFromQueries()
        {
            Assert.That(
                LayerMask.NameToLayer(CityPedestrianCollision.LayerName),
                Is.EqualTo(CityPedestrianCollision.LayerIndex));
            CityPedestrianCollision.EnsureRuntimePolicy();
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    CityPedestrianCollision.DefaultLayerIndex,
                    CityPedestrianCollision.LayerIndex),
                Is.False);
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    CityPedestrianCollision.LayerIndex,
                    CityPedestrianCollision.LayerIndex),
                Is.True);

            int pedestrianBit =
                1 << CityPedestrianCollision.LayerIndex;
            int busBit = 1 << CityBusCollision.LayerIndex;
            Assert.That(
                PlayerInteractor.InteractionLayerMask & pedestrianBit,
                Is.Zero);
            Assert.That(
                PlayerInteractor.InteractionLayerMask & busBit,
                Is.Zero);

            GameObject root = new GameObject("Camera Mask Test Root");
            try
            {
                Camera camera = root.AddComponent<Camera>();
                GameObject target = new GameObject("Target");
                target.transform.SetParent(root.transform, false);
                PlayerCameraFollow follow =
                    root.AddComponent<PlayerCameraFollow>();
                follow.Initialize(camera, target.transform, false);
                Assert.That(
                    follow.CollisionLayerMask & pedestrianBit,
                    Is.Zero);
                Assert.That(
                    follow.CollisionLayerMask & busBit,
                    Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Director_IgnoresCameraAndReleasesBeyondPlayerRange()
        {
            GameObject root = new GameObject("Distance Lifecycle Test Root");
            CityPedestrianDirector director = null;
            try
            {
                Transform player = CreatePlayer(root.transform);
                Camera camera = CreateTestCamera(root.transform);
                Vector3 spawnPosition = new Vector3(0f, 0f, -76f);
                camera.transform.LookAt(
                    spawnPosition +
                    (Vector3.up *
                     CityPedestrianActor.CollisionCenterHeight));
                CityPedestrianPlan plan = CreateDistanceSpawnPlan(
                    new[] { spawnPosition });
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    CityPedestrianResources.LoadPrefab(),
                    () => false);
                AdvanceToNextSpawn(director);

                Assert.That(director.ActiveCount, Is.EqualTo(1));
                CityPedestrianActor actor = director.Actors[0];
                Vector3 viewport = camera.WorldToViewportPoint(
                    actor.Position +
                    (Vector3.up *
                     CityPedestrianActor.CollisionCenterHeight));
                Assert.That(
                    viewport.z,
                    Is.GreaterThan(0f));
                Assert.That(viewport.x, Is.InRange(0f, 1f));
                Assert.That(viewport.y, Is.InRange(0f, 1f));

                camera.transform.rotation = Quaternion.identity;
                director.Advance(0.2f);
                Assert.That(
                    director.ActiveCount,
                    Is.EqualTo(1),
                    "Camera direction must not affect pedestrian lifetime.");

                player.position = actor.Position +
                    (Vector3.forward *
                     (CityPedestrianDirector.DespawnDistance + 0.01f));
                director.Advance(0f);
                Assert.That(
                    director.ActiveCount,
                    Is.Zero,
                    "A pedestrian must despawn beyond the player radius.");
                Assert.That(
                    director.TimeUntilNextSpawn,
                    Is.InRange(
                        CityPedestrianDirector.MinimumFillSpawnDelay,
                        CityPedestrianDirector.MaximumFillSpawnDelay),
                    "A released slot drops the population below target, so " +
                    "its replacement uses the short randomized fill delay.");
                Assert.That(
                    actor.MotionState,
                    Is.EqualTo(CityPedestrianMotionState.Dormant));
                Assert.That(actor.SpawnAnchorId, Is.Empty);
                Assert.That(actor.CollisionEnabled, Is.False);
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void BlockedActor_TurnsBackInsteadOfStayingJammed()
        {
            GameObject root = new GameObject("Deadlock Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateApproachBranchPlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation,
                    0xA341316Cu);
                int blockedTarget = actor.TargetNodeIndex;
                int blockedPrevious = actor.PreviousNodeIndex;

                // A yield nothing ever clears is the shape of two walkers nose
                // to nose on a pavement too narrow to pass on.
                const float step = 0.1f;
                for (float elapsed = 0f;
                     elapsed <
                     CityPedestrianActor.BlockedEscapeSeconds - step;
                     elapsed += step)
                {
                    actor.Advance(step, true);
                }

                Assert.That(
                    actor.DetourCount,
                    Is.Zero,
                    "A brief wait must not be treated as a deadlock.");
                Assert.That(
                    actor.TargetNodeIndex,
                    Is.EqualTo(blockedTarget));

                actor.Advance(step * 2f, true);

                Assert.That(
                    actor.DetourCount,
                    Is.EqualTo(1),
                    "A walker held indefinitely must give up and turn back.");
                Assert.That(
                    actor.TargetNodeIndex,
                    Is.EqualTo(blockedPrevious),
                    "Turning back means heading for the node behind it.");
                Assert.That(
                    actor.PreviousNodeIndex,
                    Is.EqualTo(blockedTarget));
                Assert.That(
                    actor.MotionState,
                    Is.EqualTo(CityPedestrianMotionState.Walking));
                Assert.That(actor.BlockedTime, Is.Zero);
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Actor_QueuesAndLeansAsideWithoutLeavingItsLane()
        {
            GameObject root = new GameObject("Avoidance Test Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateApproachBranchPlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation,
                    0xA341316Cu);

                actor.SetAvoidance(1f, 0f);
                actor.Advance(0.25f);
                float openPace = actor.LastDisplacement.magnitude;
                Assert.That(openPace, Is.GreaterThan(0f));

                // Queueing behind someone slower keeps a walker moving; the
                // old behaviour stopped dead and set off again.
                actor.SetAvoidance(0.4f, 1f);
                actor.Advance(0.25f);
                float queuedPace = actor.LastDisplacement.magnitude;
                Assert.That(
                    queuedPace,
                    Is.GreaterThan(0f),
                    "Giving way must not mean standing still.");
                Assert.That(
                    queuedPace,
                    Is.LessThan(openPace),
                    "A queued walker must fall in behind, not push through.");

                for (int step = 0; step < 12; step++)
                {
                    actor.Advance(0.1f);
                }

                Assert.That(
                    Mathf.Abs(actor.LateralOffset),
                    Is.GreaterThan(0.01f),
                    "The walker must actually lean aside.");
                Assert.That(
                    Mathf.Abs(actor.LateralOffset),
                    Is.LessThanOrEqualTo(
                        CityPedestrianActor.MaximumLateralOffset + 0.0001f),
                    "A 1 m pavement affords a shoulder-shift, no more.");

                actor.SetAvoidance(1f, 0f);
                for (int step = 0; step < 12; step++)
                {
                    actor.Advance(0.1f);
                }

                Assert.That(
                    Mathf.Abs(actor.LateralOffset),
                    Is.LessThan(0.01f),
                    "A walker must re-centre once the way is clear.");
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Director_SpreadsPopulationAcrossLanesAndDirections()
        {
            GameObject root = new GameObject("Dispersion Test Root");
            CityPedestrianDirector director = null;
            try
            {
                CityPedestrianPopulationProfile profile = CreateLocalSpawnProfile();
                Transform player = CreatePlayer(root.transform);
                CityPedestrianPlan plan = CreateDistanceSpawnPlan(
                    CreateRingAnchorPositions(
                        profile.DaytimePopulation));
                director = CityPedestrianFactory.Create(
                    root.transform,
                    plan,
                    player,
                    CityPedestrianPlanner.CreateWalkableArea(plan),
                    profile,
                    () => false);
                for (int step = 0;
                     step <= profile.DaytimePopulation &&
                     director.ActiveCount < profile.DaytimePopulation;
                     step++)
                {
                    AdvanceToNextSpawn(director);
                }

                CityPedestrianActor[] active = director.Actors
                    .Where(candidate => candidate.IsSpawned)
                    .ToArray();
                Assert.That(
                    active.Length,
                    Is.EqualTo(profile.DaytimePopulation));

                // Every anchor in this plan is its own lane, so a full
                // population must occupy that many distinct lanes rather than
                // stacking on one street.
                Assert.That(
                    active.Select(candidate => candidate.SpawnAnchorId)
                        .Distinct(StringComparer.Ordinal)
                        .Count(),
                    Is.EqualTo(active.Length));
                for (int first = 0; first < active.Length; first++)
                {
                    for (int second = first + 1;
                         second < active.Length;
                         second++)
                    {
                        Assert.That(
                            PlanarDistance(
                                active[first].Position,
                                active[second].Position),
                            Is.GreaterThan(profile.MinimumPeerSeparation),
                            "Dispersion must keep the population spread out.");
                    }
                }

                // Only a small share may be steered at the hero; the rest take
                // a seeded direction, so the street shows opposing streams.
                Assert.That(
                    director.ApproachGuidedCount,
                    Is.LessThanOrEqualTo(profile.ApproachGuidedPopulation));
                Assert.That(
                    profile.ApproachGuidedPopulation,
                    Is.LessThan(profile.DaytimePopulation));

                int inbound = 0;
                int outbound = 0;
                for (int index = 0; index < active.Length; index++)
                {
                    Vector3 travel = active[index].TravelDirection;
                    Vector3 toPlayer = player.position - active[index].Position;
                    toPlayer.y = 0f;
                    if (travel.sqrMagnitude <= 0.0001f ||
                        toPlayer.sqrMagnitude <= 0.0001f)
                    {
                        continue;
                    }

                    if (Vector3.Dot(travel.normalized, toPlayer.normalized) >
                        0f)
                    {
                        inbound++;
                    }
                    else
                    {
                        outbound++;
                    }
                }

                Assert.That(
                    inbound + outbound,
                    Is.GreaterThan(0),
                    "The population must actually be walking.");
            }
            finally
            {
                director?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void AssertPassiveSharedPresentation(
            GameObject prefab,
            CityPedestrianAssetRegistry registry,
            Material sharedMaterial)
        {
            Assert.That(
                prefab.GetComponentsInChildren<Collider>(true),
                Is.Empty);
            Assert.That(
                prefab.GetComponentsInChildren<Rigidbody>(true),
                Is.Empty);
            // A walker is light-free unless it registers exactly one worn
            // lamp, which must stay a bounded shadowless Spot on the head.
            Light[] lights = prefab.GetComponentsInChildren<Light>(true);
            if (registry.HeadLamp == null)
            {
                Assert.That(lights, Is.Empty);
            }
            else
            {
                Assert.That(lights, Has.Length.EqualTo(1));
                Assert.That(lights[0], Is.SameAs(registry.HeadLamp));
                Assert.That(
                    registry.HeadLamp.type,
                    Is.EqualTo(LightType.Spot));
                Assert.That(
                    registry.HeadLamp.shadows,
                    Is.EqualTo(LightShadows.None));
                Assert.That(
                    registry.HeadLamp.range,
                    Is.LessThanOrEqualTo(8f));
                Assert.That(
                    registry.HeadLamp.transform.parent,
                    Is.SameAs(registry.HeadAnchor),
                    "The worn lamp must follow the animated head bone.");
            }

            Assert.That(
                prefab.GetComponentsInChildren<MonoBehaviour>(true)
                    .Any(behaviour => behaviour is IInteractable),
                Is.False);
            for (int index = 0; index < registry.Renderers.Count; index++)
            {
                Material[] materials =
                    registry.Renderers[index].sharedMaterials;
                Assert.That(materials, Is.Not.Empty);
                Assert.That(
                    materials.All(material => material == sharedMaterial),
                    Is.True);
            }
        }

        private static void AssertWheelchairVisualDimensions(
            GameObject prefab)
        {
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                instance.transform.SetPositionAndRotation(
                    Vector3.zero,
                    Quaternion.identity);
                instance.transform.localScale = Vector3.one;
                Renderer[] renderers =
                    instance.GetComponentsInChildren<Renderer>(true);
                Renderer leftWheel = renderers.Single(renderer =>
                    renderer.name == "ACC_WheelTyre.L");
                Renderer rightWheel = renderers.Single(renderer =>
                    renderer.name == "ACC_WheelTyre.R");
                Renderer seat = renderers.Single(renderer =>
                    renderer.name == "ACC_SeatCushion");

                foreach (Renderer wheel in new[] { leftWheel, rightWheel })
                {
                    Assert.That(
                        wheel.bounds.size.x,
                        Is.InRange(0.04f, 0.075f),
                        $"{wheel.name} has a shrunken tyre width.");
                    Assert.That(
                        wheel.bounds.size.y,
                        Is.InRange(0.55f, 0.65f),
                        $"{wheel.name} has a shrunken diameter.");
                    Assert.That(
                        wheel.bounds.size.z,
                        Is.InRange(0.55f, 0.65f),
                        $"{wheel.name} has a shrunken diameter.");
                    Assert.That(
                        wheel.bounds.min.y,
                        Is.EqualTo(instance.transform.position.y)
                            .Within(0.025f),
                        $"{wheel.name} no longer contacts the ground.");
                }

                Assert.That(
                    seat.bounds.size.x,
                    Is.InRange(0.40f, 0.48f));
                Assert.That(
                    seat.bounds.size.y,
                    Is.InRange(0.05f, 0.09f));
                Assert.That(
                    seat.bounds.size.z,
                    Is.InRange(0.38f, 0.48f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void AssertRuntimeCollisionContract(
            CityPedestrianDirector director)
        {
            Assert.That(
                director.Actors.Count(actor => actor.CollisionEnabled),
                Is.EqualTo(director.ActiveCount));
            for (int index = 0; index < director.Actors.Count; index++)
            {
                CityPedestrianActor actor = director.Actors[index];
                CharacterController controller = actor.CharacterController;
                Assert.That(controller, Is.Not.Null);
                Assert.That(
                    actor.gameObject.layer,
                    Is.EqualTo(CityPedestrianCollision.LayerIndex));
                if (actor.HasPresentation)
                {
                    var body = actor.Presentation.GetComponent<CityPedestrianDefaultNpcBody>();
                    var shape = body != null && body.Character != null
                        ? body.Character.GetComponent<DefaultNpcBodyShape>() : null;
                    float height = CityPedestrianActor.CollisionHeight * (shape != null ? shape.HeightRatio : 1f);
                    Assert.That(controller.height, Is.EqualTo(height).Within(.0001f));
                    Assert.That(controller.center, Is.EqualTo(Vector3.up * (height * .5f)));
                }
                Assert.That(
                    controller.radius,
                    Is.EqualTo(actor.AgentRadius).Within(0.0001f));
                Assert.That(
                    actor.CollisionEnabled,
                    Is.EqualTo(actor.HasPresentation));
            }
        }

        private static void AssertActorRootIsUpright(
            CityPedestrianActor actor)
        {
            Assert.That(
                Vector3.Dot(actor.transform.up, Vector3.up),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(
                actor.transform.forward.y,
                Is.EqualTo(0f).Within(0.0001f));
        }

        private static void AssertSolePresentationWiring(GameObject prefab)
        {
            // Deliberately narrow. A PlayableGraph writes no transforms in a
            // batch-mode EditMode run and AnimationClip.SampleAnimation drives
            // the rig on a different path than the runtime Avatar does, so a
            // motion claim made here would be either inert or misleading.
            // Grounding and hop height are proved instead by the deterministic
            // Blender validator and asserted from its shipped manifest in
            // AssertLocomotionManifestContract.
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianAssetRegistry registry =
                    instance.GetComponent<CityPedestrianAssetRegistry>();
                presentation =
                    instance.AddComponent<CityPedestrianPresentation>();
                presentation.Initialize(registry);
                presentation.SetMoving(true);
                Assert.That(presentation.WalkWeight, Is.EqualTo(1f));
                Assert.That(
                    float.IsFinite(GetLowestSoleHeight(registry)),
                    Is.True,
                    "The design exposes no sole renderer for grounding.");
                presentation.SetMoving(false);
                Assert.That(presentation.WalkWeight, Is.EqualTo(0f));
            }
            finally
            {
                presentation?.Shutdown();
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void AssertLocomotionManifestContract(
            string designId,
            string idleClipName,
            string walkClipName)
        {
            // The generator writes proven per-frame numbers into this manifest
            // and it ships beside the FBX, so asserting it here is a real
            // check on the data Unity actually imports.
            var manifest = JsonUtility.FromJson<LocomotionManifest>(
                System.IO.File.ReadAllText(LocomotionManifestPath));
            Assert.That(manifest, Is.Not.Null);
            Assert.That(manifest.clips, Is.Not.Null);

            LocomotionClip[] owned = manifest.clips
                .Where(clip => string.Equals(
                    clip.archetype,
                    designId,
                    StringComparison.Ordinal))
                .ToArray();
            Assert.That(
                CityPedestrianResources.TryGetArchetype(
                    designId,
                    out CityPedestrianArchetype archetype),
                Is.True);
            string sitClipName = idleClipName.Substring(
                0,
                idleClipName.Length - "Idle".Length) + "Sit";
            CollectionAssert.AreEquivalent(
                archetype.CanRideBus
                    ? new[] { idleClipName, walkClipName, sitClipName }
                    : new[] { idleClipName, walkClipName },
                owned.Select(clip => clip.name).ToArray(),
                "A design owns its two locomotion clips, plus one seated loop " +
                "when it declares a Route 01 ride.");

            bool airborne = Resources.Load<GameObject>(
                    ArchetypeResourcePath(designId))
                .GetComponent<CityPedestrianAssetRegistry>()
                .PreservesAirborneMotion;
            for (int index = 0; index < owned.Length; index++)
            {
                LocomotionClip clip = owned[index];
                if (clip.seated)
                {
                    // A seated clip leaves the pavement plane on purpose, so
                    // it proves cabin fit instead of sole contact: measured
                    // headroom above the seated pelvis, and nothing hanging
                    // past the 0.41 m cushion height below it.
                    Assert.That(
                        clip.seated_headroom_m,
                        Is.EqualTo(archetype.SeatedRide.SeatedHeadroom)
                            .Within(0.04f),
                        $"{clip.name} does not match its declared seated " +
                        "headroom.");
                    Assert.That(
                        clip.seated_drop_m,
                        Is.LessThanOrEqualTo(0.41f),
                        $"{clip.name} would pass through the cabin floor.");

                    // The runtime aligns the shared rest pelvis to the cushion
                    // anchor, so the declared lift has to match how far this
                    // design's own seated hips reach below that bone. A lift
                    // under the measurement buries the design in the seat -
                    // the nominal 0.015 sank the catalog by 4.6-11.1 cm - and
                    // a lift above it leaves the design hovering.
                    Assert.That(
                        archetype.SeatedRide.SeatLift,
                        Is.LessThanOrEqualTo(clip.seated_contact_m + 0.001f),
                        $"{clip.name} would hover above the cushion.");
                    Assert.That(
                        archetype.SeatedRide.SeatLift,
                        Is.GreaterThanOrEqualTo(
                            clip.seated_contact_m - 0.03f),
                        $"{clip.name} sinks more than 3 cm into the cushion; " +
                        $"its hips reach {clip.seated_contact_m:F4} m below " +
                        "the pelvis the runtime aligns.");
                    continue;
                }

                Assert.That(
                    clip.ground_min_m,
                    Is.GreaterThanOrEqualTo(-0.002f),
                    $"{clip.name} penetrates the pavement.");
                if (!airborne)
                {
                    Assert.That(
                        clip.ground_max_contact_gap_m,
                        Is.LessThanOrEqualTo(0.002f),
                        $"{clip.name} loses its grounded sole.");
                }
            }

            if (!airborne)
            {
                return;
            }

            float apex = owned.Max(clip => clip.apex_lift_m);
            Assert.That(
                apex,
                Is.InRange(0.08f, 0.40f),
                "An airborne design must ship a real hop, not a shuffle.");
        }

        private static string ArchetypeResourcePath(string designId)
        {
            CityPedestrianResources.TryGetArchetype(
                designId,
                out CityPedestrianArchetype archetype);
            return archetype.PrefabResourcePath;
        }

        [Serializable]
        private sealed class LocomotionManifest
        {
            public LocomotionClip[] clips;
        }

        [Serializable]
        private sealed class PedestrianModelManifest
        {
            public string design_id;
            public int mesh_count;
            public int triangle_count;
            public int[] triangle_budget;
            public string[] shared_clips;
            public bool staged;
            public bool pool_eligible;
            public float wheel_radius_m;
            public string[] pivot_names;

            // Present only on designs that declare them; JsonUtility
            // leaves each null everywhere else.
            public string[] signature_effects;
            public PedestrianRigAnchor[] rig_anchors;
            public PedestrianTextureBinding[] texture_bindings;
        }

        [Serializable]
        private sealed class PedestrianRigAnchor
        {
            public string name;
            public string bone;
            public string kind;
            public string[] parts;
            public string axis_from;
        }

        [Serializable]
        private sealed class PedestrianTextureBinding
        {
            public string texture_asset;
            public int width_px;
            public int height_px;
            public string[] materials;
            public string shader_property;
            public string color_space;
            public string filter_mode;
            public string wrap_mode;
            public bool mipmaps;
            public string compression;
            public int uv_channel;
            public string uv_origin;
            public int uv_safe_inset_px;
            public string material_tint_hex;
            public string tint_source;
            public string sha256;
            public PedestrianTextureRegion[] regions;
        }

        [Serializable]
        private sealed class PedestrianTextureRegion
        {
            public string name;
            public string renderer;
            public int x_px;
            public int y_px;
            public int width_px;
            public int height_px;
        }

        /// <summary>
        /// The flat pixel-art import contract, duplicated from the Hero V2
        /// pipeline tests because the two test files share no helper and
        /// this assembly cannot ask the editor pipeline for its values.
        /// </summary>
        private static void AssertTextureImport(
            string path,
            bool alphaIsTransparency)
        {
            TextureImporter importer =
                AssetImporter.GetAtPath(path) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.textureType,
                Is.EqualTo(TextureImporterType.Default));
            Assert.That(
                importer.textureShape,
                Is.EqualTo(TextureImporterShape.Texture2D));
            Assert.That(importer.sRGBTexture, Is.True);
            Assert.That(
                importer.alphaSource,
                Is.EqualTo(TextureImporterAlphaSource.FromInput));
            Assert.That(
                importer.alphaIsTransparency,
                Is.EqualTo(alphaIsTransparency));
            Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(importer.mipmapEnabled, Is.False);
            Assert.That(importer.isReadable, Is.False);
            Assert.That(
                importer.npotScale,
                Is.EqualTo(TextureImporterNPOTScale.None));
            Assert.That(
                importer.maxTextureSize,
                Is.EqualTo(KettleHatDetailAtlasSize));
            Assert.That(
                importer.textureCompression,
                Is.EqualTo(TextureImporterCompression.Uncompressed));
            TextureImporterPlatformSettings standalone =
                importer.GetPlatformTextureSettings("Standalone");
            Assert.That(standalone.overridden, Is.True);
            Assert.That(
                standalone.maxTextureSize,
                Is.EqualTo(KettleHatDetailAtlasSize));
            Assert.That(
                standalone.textureCompression,
                Is.EqualTo(TextureImporterCompression.Uncompressed));
            Assert.That(standalone.crunchedCompression, Is.False);
        }

        private static void AssertUvInsideRegion(
            Mesh mesh,
            PedestrianTextureBinding binding,
            PedestrianTextureRegion region)
        {
            Assert.That(mesh, Is.Not.Null);
            Vector2[] uv = mesh.uv;
            Assert.That(uv, Has.Length.EqualTo(mesh.vertexCount));
            Assert.That(uv, Is.Not.Empty);
            Vector2 minimum = new Vector2(
                (float)(region.x_px + binding.uv_safe_inset_px) /
                binding.width_px,
                (float)(region.y_px + binding.uv_safe_inset_px) /
                binding.height_px);
            Vector2 maximum = new Vector2(
                (float)(region.x_px + region.width_px -
                        binding.uv_safe_inset_px) /
                    binding.width_px,
                (float)(region.y_px + region.height_px -
                        binding.uv_safe_inset_px) /
                    binding.height_px);
            for (int index = 0; index < uv.Length; index++)
            {
                Assert.That(
                    uv[index].x,
                    Is.InRange(minimum.x - 0.0001f, maximum.x + 0.0001f),
                    $"'{region.renderer}' UV0[{index}] leaves '{region.name}'.");
                Assert.That(
                    uv[index].y,
                    Is.InRange(minimum.y - 0.0001f, maximum.y + 0.0001f),
                    $"'{region.renderer}' UV0[{index}] leaves '{region.name}'.");
            }
        }

        [Serializable]
        private sealed class LocomotionClip
        {
            public bool seated;
            public float seated_headroom_m;
            public float seated_drop_m;
            public float seated_contact_m;
            public string name;
            public string archetype;
            public float ground_min_m;
            public float ground_max_contact_gap_m;
            public float apex_lift_m;
            public float duration_seconds;
            public bool loop;
            public bool in_place;
            public int keyed_bone_count;
            public float wheel_ground_min_m;
            public float wheel_ground_max_contact_gap_m;
            public float footrest_min_clearance_m;
            public float rim_hand_max_distance_m;
        }

        private static float GetLowestSoleHeight(
            CityPedestrianAssetRegistry registry)
        {
            float lowest = float.PositiveInfinity;
            int soleRendererCount = 0;
            for (int index = 0;
                 index < registry.RendererBindings.Count;
                 index++)
            {
                CityPedestrianRendererBinding binding =
                    registry.RendererBindings[index];
                if (binding == null ||
                    !IsSoleRenderer(binding.RendererName) ||
                    !(binding.Renderer is SkinnedMeshRenderer renderer))
                {
                    continue;
                }

                soleRendererCount++;
                Mesh baked = new Mesh();
                try
                {
                    renderer.BakeMesh(baked);
                    Vector3[] vertices = baked.vertices;
                    for (int vertex = 0;
                         vertex < vertices.Length;
                         vertex++)
                    {
                        lowest = Mathf.Min(
                            lowest,
                            renderer.transform
                                .TransformPoint(vertices[vertex]).y);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                }
            }

            Assert.That(
                soleRendererCount,
                Is.EqualTo(2),
                "The production pedestrian must expose both sole meshes.");
            Assert.That(float.IsPositiveInfinity(lowest), Is.False);
            return lowest;
        }

        private static bool IsSoleRenderer(string rendererName)
        {
            if (string.IsNullOrEmpty(rendererName))
            {
                return false;
            }

            return rendererName.IndexOf(
                       "BootSole",
                       StringComparison.Ordinal) >= 0 ||
                   rendererName.IndexOf(
                       "ShoeSole",
                       StringComparison.Ordinal) >= 0;
        }

        private static string NormalizeAnimationClipName(string clipName)
        {
            if (string.IsNullOrEmpty(clipName))
            {
                return clipName;
            }

            int separator = clipName.LastIndexOf('|');
            return separator >= 0 && separator + 1 < clipName.Length
                ? clipName.Substring(separator + 1)
                : clipName;
        }

        [Test]
        public void Presentation_TurnsTheFaceAfterTheFocusAndReleasesToTheClip()
        {
            // Two identical bodies on the same idle: one is handed a focus,
            // the other never is. The glance must move the first one's face
            // the way it moves the hero's - to the right for a focus on the
            // right, down for a focus at the knees - and, once released,
            // leave the bones bit-for-bit where the clip alone puts them.
            GameObject root = new GameObject("Attention Presentation Root");
            CityPedestrianPresentation glancing = null;
            CityPedestrianPresentation twin = null;
            try
            {
                glancing = CreateStandalonePresentation(root.transform);
                twin = CreateStandalonePresentation(root.transform);
                Assert.That(glancing.HasAttentionHead, Is.True);
                Transform head = glancing.Registry.HeadAnchor;
                Transform twinHead = twin.Registry.HeadAnchor;
                Transform neck = FindAttentionBone(
                    glancing.Registry.Animator.transform,
                    "neck");
                Transform twinNeck = FindAttentionBone(
                    twin.Registry.Animator.transform,
                    "neck");
                Assert.That(neck, Is.Not.Null);
                for (int frame = 0; frame < 10; frame++)
                {
                    glancing.Advance(0.02f, false);
                    twin.Advance(0.02f, false);
                }

                Vector3 restFace = MeasureFaceDirection(twin.Registry);
                Assert.That(
                    Vector3.Dot(restFace, twin.transform.forward),
                    Is.GreaterThan(0.4f),
                    "The eyes must sit in front of the head bone for the " +
                    "measurement to mean anything.");

                Vector3 rightFocus = glancing.transform.position +
                                     (glancing.transform.right * 2f) +
                                     (glancing.transform.forward * 2f) +
                                     (Vector3.up * 1.5f);
                glancing.SetAttentionFocus(rightFocus);
                for (int frame = 0; frame < 40; frame++)
                {
                    glancing.Advance(0.02f, false);
                    twin.Advance(0.02f, false);
                }

                Assert.That(glancing.AttentionWeight, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(twin.AttentionWeight, Is.EqualTo(0f));
                float yaw = PlanarSignedAngle(
                    MeasureFaceDirection(twin.Registry),
                    MeasureFaceDirection(glancing.Registry));
                Assert.That(
                    yaw,
                    Is.GreaterThan(20f).And.LessThan(
                        PlayerAttentionRules.MaxHeadYawDegrees + 1f),
                    "A focus 45 degrees to the right must turn the face " +
                    "to the right, within what a neck can do.");

                Vector3 lowFocus = glancing.transform.position +
                                   (glancing.transform.forward * 2f) +
                                   (Vector3.up * 0.2f);
                glancing.SetAttentionFocus(lowFocus);
                for (int frame = 0; frame < 40; frame++)
                {
                    glancing.Advance(0.02f, false);
                    twin.Advance(0.02f, false);
                }

                Vector3 lowFace = MeasureFaceDirection(glancing.Registry);
                Vector3 twinFace = MeasureFaceDirection(twin.Registry);
                Assert.That(
                    lowFace.y,
                    Is.LessThan(twinFace.y - 0.15f),
                    "A focus at the knees must drop the chin.");
                Assert.That(
                    Mathf.Abs(PlanarSignedAngle(twinFace, lowFace)),
                    Is.LessThan(4f),
                    "A focus straight ahead must not leave the head " +
                    "turned to a side.");

                glancing.SetAttentionFocus(null);
                for (int frame = 0; frame < 40; frame++)
                {
                    glancing.Advance(0.02f, false);
                    twin.Advance(0.02f, false);
                }

                Assert.That(glancing.AttentionWeight, Is.EqualTo(0f));
                Assert.That(
                    Quaternion.Angle(head.localRotation, twinHead.localRotation),
                    Is.LessThan(0.01f),
                    "Released, the head must be exactly the clip's.");
                Assert.That(
                    Quaternion.Angle(neck.localRotation, twinNeck.localRotation),
                    Is.LessThan(0.01f),
                    "Released, the neck must be exactly the clip's.");
            }
            finally
            {
                glancing?.Shutdown();
                twin?.Shutdown();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Actor_NoticesTheHeroAheadKeepsHimAtTheEdgeAndDropsHimBehind()
        {
            // The hero's own notice rule, run from the walker: a fresh hero
            // is taken inside the notice cone only, kept out to the release
            // limits, and never noticed behind the walker's back.
            GameObject root = new GameObject("Attention Actor Root");
            CityPedestrianActor actor = null;
            CityPedestrianPresentation presentation = null;
            try
            {
                CityPedestrianPlan plan = CreateCornerPlan();
                actor = CreateBoundActor(
                    root.transform,
                    plan,
                    plan.SpawnAnchors[0],
                    1,
                    out presentation);
                actor.Advance(0.02f);
                Assert.That(actor.IsAttending, Is.False);
                Assert.That(presentation.AttentionFocus, Is.Null);

                Vector3 behind = HeroFaceAlong(actor, -2f);
                actor.Advance(0.02f, attentionCandidate: behind);
                Assert.That(actor.IsAttending, Is.False);
                Assert.That(presentation.AttentionFocus, Is.Null);

                Vector3 justOutside = HeroFaceAlong(
                    actor,
                    PlayerAttentionRules.NoticeRadius + 0.3f);
                actor.Advance(0.02f, attentionCandidate: justOutside);
                Assert.That(
                    actor.IsAttending,
                    Is.False,
                    "Past the notice radius a fresh hero is not taken.");

                Vector3 ahead = HeroFaceAlong(actor, 3f);
                actor.Advance(0.02f, attentionCandidate: ahead);
                Assert.That(actor.IsAttending, Is.True);
                Assert.That(presentation.AttentionFocus, Is.EqualTo(ahead));
                Assert.That(
                    presentation.AttentionWeight,
                    Is.GreaterThan(0f),
                    "The glance starts blending in the same frame.");

                Vector3 drifting = HeroFaceAlong(
                    actor,
                    PlayerAttentionRules.NoticeRadius + 0.3f);
                actor.Advance(0.02f, attentionCandidate: drifting);
                Assert.That(
                    actor.IsAttending,
                    Is.True,
                    "A hero already held survives inside the release radius.");

                Vector3 gone = HeroFaceAlong(
                    actor,
                    PlayerAttentionRules.ReleaseRadius + 0.3f);
                actor.Advance(0.02f, attentionCandidate: gone);
                Assert.That(actor.IsAttending, Is.False);
                Assert.That(presentation.AttentionFocus, Is.Null);

                actor.Advance(0.02f, attentionCandidate: HeroFaceAlong(actor, 3f));
                Assert.That(actor.IsAttending, Is.True);
                actor.Advance(0.02f);
                Assert.That(
                    actor.IsAttending,
                    Is.False,
                    "A frame with no candidate at all releases the head.");
                Assert.That(presentation.AttentionFocus, Is.Null);

                actor.Advance(0.02f, attentionCandidate: HeroFaceAlong(actor, 3f));
                Assert.That(actor.IsAttending, Is.True);
                actor.ReleasePresentation(root.transform);
                Assert.That(actor.IsAttending, Is.False);
                Assert.That(
                    presentation.AttentionFocus,
                    Is.Null,
                    "A pooled body must not carry the last glance to its " +
                    "next spawn.");
                Assert.That(presentation.AttentionWeight, Is.EqualTo(0f));
            }
            finally
            {
                ReleaseBoundActor(actor, presentation, root.transform);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Director_HandsWalkersTheHeroHeadOrAFaceHeightOverHisFeet()
        {
            GameObject root = new GameObject("Attention Director Root");
            try
            {
                Transform player = CreatePlayer(root.transform);
                player.position = new Vector3(3f, 0.5f, -2f);
                GameObject poolRoot = new GameObject("Pool");
                poolRoot.transform.SetParent(root.transform, false);
                CityPedestrianDirector director =
                    root.AddComponent<CityPedestrianDirector>();
                director.Initialize(
                    CreateCornerPlan(),
                    Array.Empty<CityPedestrianActor>(),
                    Array.Empty<CityPedestrianPresentation>(),
                    player,
                    poolRoot.transform,
                    () => false);

                Vector3 fallback = director.ResolveHeroFocus();
                Assert.That(
                    Vector3.Distance(
                        fallback,
                        player.position + (Vector3.up *
                            CityPedestrianDirector.HeroFocusFallbackHeight)),
                    Is.LessThan(0.0001f),
                    "A bare player root is looked at face-high over its feet.");

                Player3DAssetRegistry hero =
                    Player3DResources.Instantiate(player);
                Assert.That(hero.Anchors.Head, Is.Not.Null);
                Vector3 focus = director.ResolveHeroFocus();
                Assert.That(
                    Vector3.Distance(focus, hero.Anchors.Head.position),
                    Is.LessThan(0.0001f),
                    "With the rig mounted the walkers look at the head bone.");
                Assert.That(
                    focus.y - player.position.y,
                    Is.InRange(1.3f, 1.8f),
                    "The head bone sits at face height over the feet.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static CityPedestrianPresentation CreateStandalonePresentation(
            Transform parent)
        {
            CityPedestrianAssetRegistry registry =
                CityPedestrianResources.Instantiate(parent);
            CityPedestrianPresentation presentation =
                registry.GetComponent<CityPedestrianPresentation>();
            if (presentation == null)
            {
                presentation = registry.gameObject.AddComponent<
                    CityPedestrianPresentation>();
            }

            presentation.Initialize(registry);
            presentation.ConfigureCycle(0.91f, 0f);
            presentation.Advance(0f, false, true);
            return presentation;
        }

        /// <summary>The hero's face this far along the walker's facing.</summary>
        private static Vector3 HeroFaceAlong(
            CityPedestrianActor actor,
            float distance)
        {
            return actor.Position +
                   (actor.transform.forward * distance) +
                   (Vector3.up * CityPedestrianDirector.HeroFocusFallbackHeight);
        }

        /// <summary>
        /// Where the face points: from the head bone to the midpoint of the
        /// two eye bones, which ride the head and so turn with the glance.
        /// </summary>
        private static Vector3 MeasureFaceDirection(
            CityPedestrianAssetRegistry registry)
        {
            Transform bones = registry.Animator.transform;
            Transform leftEye = FindAttentionBone(bones, "face.eye.L");
            Transform rightEye = FindAttentionBone(bones, "face.eye.R");
            Assert.That(leftEye, Is.Not.Null);
            Assert.That(rightEye, Is.Not.Null);
            Vector3 eyes = (leftEye.position + rightEye.position) * 0.5f;
            return (eyes - registry.HeadAnchor.position).normalized;
        }

        private static float PlanarSignedAngle(Vector3 from, Vector3 to)
        {
            from.y = 0f;
            to.y = 0f;
            return Vector3.SignedAngle(from, to, Vector3.up);
        }

        private static Transform FindAttentionBone(
            Transform root,
            string boneName)
        {
            if (root.name == boneName)
            {
                return root;
            }

            for (int index = 0; index < root.childCount; index++)
            {
                Transform found = FindAttentionBone(
                    root.GetChild(index),
                    boneName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static CityPedestrianActor CreateBoundActor(
            Transform parent,
            CityPedestrianPlan plan,
            CityPedestrianSpawnAnchor anchor,
            int targetNodeIndex,
            out CityPedestrianPresentation presentation,
            uint behaviorSeed = 1u)
        {
            GameObject actorObject = new GameObject("Pedestrian Actor");
            actorObject.layer = CityPedestrianCollision.LayerIndex;
            actorObject.transform.SetParent(parent, false);
            CityPedestrianActor actor =
                actorObject.AddComponent<CityPedestrianActor>();
            actor.Initialize(
                CityPedestrianPlanner.CreateWalkableArea(plan),
                plan.AgentRadius);

            CityPedestrianAssetRegistry registry =
                CityPedestrianResources.Instantiate(parent);
            presentation = registry.GetComponent<
                CityPedestrianPresentation>();
            if (presentation == null)
            {
                presentation = registry.gameObject.AddComponent<
                    CityPedestrianPresentation>();
            }

            presentation.Initialize(registry);
            actor.PrepareSpawn(
                plan,
                anchor,
                targetNodeIndex,
                1f,
                0.91f,
                0f,
                0,
                behaviorSeed);
            actor.BindPresentation(presentation);
            return actor;
        }

        private static void ReleaseBoundActor(
            CityPedestrianActor actor,
            CityPedestrianPresentation presentation,
            Transform poolRoot)
        {
            if (actor != null && actor.IsSpawned)
            {
                actor.ReleasePresentation(poolRoot);
            }

            presentation?.Shutdown();
        }

        private static Transform CreatePlayer(Transform parent)
        {
            GameObject player = new GameObject("Player");
            player.transform.SetParent(parent, false);
            return player.transform;
        }

        private static Camera CreateTestCamera(Transform parent)
        {
            GameObject cameraObject = new GameObject("Camera");
            cameraObject.transform.SetParent(parent, false);
            cameraObject.transform.position = new Vector3(
                0f,
                CityPedestrianActor.CollisionCenterHeight,
                0f);
            cameraObject.transform.rotation = Quaternion.identity;
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.fieldOfView = 60f;
            camera.aspect = 1f;
            return camera;
        }

        private static CityPedestrianPlan CreateCornerPlan()
        {
            return new CityPedestrianPlan(
                1,
                2,
                3u,
                CityPedestrianPlanner.AgentRadius,
                new[]
                {
                    new CityPedestrianNode(
                        "approach",
                        new Vector3(-1f, 0f, 0f),
                        false),
                    new CityPedestrianNode(
                        "corner",
                        Vector3.zero,
                        false),
                    new CityPedestrianNode(
                        "exit",
                        new Vector3(0f, 0f, 1f),
                        false)
                },
                new[]
                {
                    new CityPedestrianLink(
                        "approach",
                        0,
                        1,
                        CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink(
                        "turn",
                        1,
                        2,
                        CityPedestrianLinkKind.Turn)
                },
                new[]
                {
                    new CityPedestrianSpawnAnchor(
                        "spawn:approach",
                        new Vector3(-0.5f, 0f, 0f),
                        0,
                        1)
                },
                new[] { Rect.MinMaxRect(-2f, -1f, 1f, 2f) });
        }

        private static CityPedestrianPlan CreateCrosswalkChoicePlan()
        {
            return new CityPedestrianPlan(
                1,
                2,
                3u,
                CityPedestrianPlanner.AgentRadius,
                new[]
                {
                    new CityPedestrianNode(
                        "approach",
                        new Vector3(-2f, 0f, 0f),
                        false),
                    new CityPedestrianNode(
                        "zebra",
                        Vector3.zero,
                        true),
                    new CityPedestrianNode(
                        "continue",
                        new Vector3(2f, 0f, 0f),
                        false),
                    new CityPedestrianNode(
                        "cross",
                        new Vector3(0f, 0f, 2f),
                        false)
                },
                new[]
                {
                    new CityPedestrianLink(
                        "approach",
                        0,
                        1,
                        CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink(
                        "continue",
                        1,
                        2,
                        CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink(
                        "cross",
                        1,
                        3,
                        CityPedestrianLinkKind.Crosswalk)
                },
                new[]
                {
                    new CityPedestrianSpawnAnchor(
                        "spawn:approach",
                        new Vector3(-1f, 0f, 0f),
                        0,
                        1)
                },
                new[] { Rect.MinMaxRect(-3f, -1f, 3f, 3f) });
        }

        private static CityPedestrianPopulationProfile CreateLocalSpawnProfile()
        {
            var limits = CityPedestrianPopulationProfile.City;
            return new CityPedestrianPopulationProfile("local-spawn-test", limits.DaytimePopulation,
                limits.NightPopulation, limits.PoolSize, limits.MaximumSpawnsPerEvent,
                limits.MinimumPeerSeparation, limits.MaximumWalkersPerStreetLane,
                limits.ApproachGuidedPopulation, fillsImmediately: false);
        }

        /// <summary>
        /// Rings the player with anchors inside the fog-hidden spawn band,
        /// spaced well beyond the director's dispersion separation so a full
        /// population can activate.
        /// </summary>
        private static Vector3[] CreateRingAnchorPositions(int count)
        {
            var positions = new Vector3[count];
            for (int index = 0; index < count; index++)
            {
                float radius = index % 2 == 0 ? 78f : 84f;
                float angle = index * (2f * Mathf.PI / count);
                positions[index] = new Vector3(
                    Mathf.Sin(angle) * radius,
                    0f,
                    Mathf.Cos(angle) * radius);
            }

            return positions;
        }

        private static float ConservativeFogTransmittance(
            float spawnDistance)
        {
            const float productionAspect = 16f / 9f;
            const float widestProductionFieldOfView = 70f;
            const float conservativeCameraAndVisualDepth = 6f;
            float verticalTangent = Mathf.Tan(
                widestProductionFieldOfView * 0.5f * Mathf.Deg2Rad);
            float horizontalTangent = verticalTangent * productionAspect;
            float cornerDepthRatio = 1f / Mathf.Sqrt(
                1f +
                (verticalTangent * verticalTangent) +
                (horizontalTangent * horizontalTangent));
            float depth = (spawnDistance * cornerDepthRatio) -
                          conservativeCameraAndVisualDepth;
            return Mathf.Exp(
                -Mathf.Pow(
                    RuntimeSceneSetup.CityFogDensity * depth,
                    2f));
        }

        private static CityPedestrianPlan CreateDistanceSpawnPlan(
            IReadOnlyList<Vector3> anchorPositions)
        {
            var nodes = new List<CityPedestrianNode>(
                anchorPositions.Count * 2);
            var links = new List<CityPedestrianLink>(
                anchorPositions.Count);
            var anchors = new List<CityPedestrianSpawnAnchor>(
                anchorPositions.Count);
            var rectangles = new List<Rect>(anchorPositions.Count);
            for (int index = 0; index < anchorPositions.Count; index++)
            {
                Vector3 anchorPosition = anchorPositions[index];
                int firstNode = nodes.Count;
                int secondNode = firstNode + 1;
                nodes.Add(new CityPedestrianNode(
                    $"route:{index}:first",
                    anchorPosition + (Vector3.back * 4f),
                    false));
                nodes.Add(new CityPedestrianNode(
                    $"route:{index}:second",
                    anchorPosition + (Vector3.forward * 4f),
                    false));
                links.Add(new CityPedestrianLink(
                    $"route:{index}",
                    firstNode,
                    secondNode,
                    CityPedestrianLinkKind.Sidewalk));
                // Mirrors the production ID shape `…:<lane>:<segment>`, so
                // each generated route reads as its own sidewalk lane for the
                // director's dispersion rule.
                anchors.Add(new CityPedestrianSpawnAnchor(
                    $"spawn:lane:{index}:0",
                    anchorPosition,
                    firstNode,
                    secondNode));
                rectangles.Add(Rect.MinMaxRect(
                    anchorPosition.x - 1f,
                    anchorPosition.z - 5f,
                    anchorPosition.x + 1f,
                    anchorPosition.z + 5f));
            }

            return new CityPedestrianPlan(
                1,
                2,
                3u,
                CityPedestrianPlanner.AgentRadius,
                nodes,
                links,
                anchors,
                rectangles);
        }

        private static CityPedestrianPlan CreateApproachBranchPlan()
        {
            return new CityPedestrianPlan(
                1,
                2,
                3u,
                CityPedestrianPlanner.AgentRadius,
                new[]
                {
                    new CityPedestrianNode(
                        "far",
                        new Vector3(0f, 0f, -80f),
                        false),
                    new CityPedestrianNode(
                        "junction",
                        new Vector3(0f, 0f, -76f),
                        false),
                    new CityPedestrianNode(
                        "near",
                        new Vector3(0f, 0f, -60f),
                        false),
                    new CityPedestrianNode(
                        "side",
                        new Vector3(20f, 0f, -76f),
                        false)
                },
                new[]
                {
                    new CityPedestrianLink(
                        "approach",
                        0,
                        1,
                        CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink(
                        "near",
                        1,
                        2,
                        CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink(
                        "side",
                        1,
                        3,
                        CityPedestrianLinkKind.Sidewalk)
                },
                new[]
                {
                    new CityPedestrianSpawnAnchor(
                        "spawn:approach",
                        new Vector3(0f, 0f, -78f),
                        0,
                        1)
                },
                new[] { Rect.MinMaxRect(-1f, -81f, 21f, -59f) });
        }

        private static CityPedestrianPlan CreateLongApproachPlan()
        {
            return new CityPedestrianPlan(
                1,
                2,
                3u,
                CityPedestrianPlanner.AgentRadius,
                new[]
                {
                    new CityPedestrianNode(
                        "far",
                        new Vector3(0f, 0f, -120f),
                        false),
                    new CityPedestrianNode(
                        "near",
                        Vector3.zero,
                        false)
                },
                new[]
                {
                    new CityPedestrianLink(
                        "approach",
                        0,
                        1,
                        CityPedestrianLinkKind.Sidewalk)
                },
                new[]
                {
                    new CityPedestrianSpawnAnchor(
                        "spawn:approach",
                        new Vector3(
                            0f,
                            0f,
                            -CityPedestrianDirector.MaximumSpawnDistance),
                        0,
                        1)
                },
                new[] { Rect.MinMaxRect(-1f, -121f, 1f, 1f) });
        }

        private static float PlanarDistance(Vector3 first, Vector3 second)
        {
            float deltaX = first.x - second.x;
            float deltaZ = first.z - second.z;
            return Mathf.Sqrt((deltaX * deltaX) + (deltaZ * deltaZ));
        }

        private static HashSet<int> CollectReachableNodes(
            CityPedestrianPlan plan,
            int startNode)
        {
            var result = new HashSet<int> { startNode };
            var pending = new Queue<int>();
            pending.Enqueue(startNode);
            while (pending.Count > 0)
            {
                int node = pending.Dequeue();
                IReadOnlyList<int> linkIndices = plan.GetLinkIndices(node);
                for (int index = 0; index < linkIndices.Count; index++)
                {
                    int other = plan.Links[linkIndices[index]].Other(node);
                    if (result.Add(other))
                    {
                        pending.Enqueue(other);
                    }
                }
            }

            return result;
        }

        private static void AdvanceToNextSpawn(
            CityPedestrianDirector director)
        {
            director.Advance(director.TimeUntilNextSpawn + 0.01f);
        }
    }
}
