using System;
using UnityEngine;

namespace BarPromenade
{
    // Shared skin deltas. No cloth particles, scene queries or changes to the anatomical rig.
    internal sealed class PlayerJacketGaitRig
    {
        private readonly Player3DCharacterPresentation hero;
        private readonly Player3DRagdollController ragdoll;
        private readonly Transform[] followers = new Transform[7];
        private readonly PlayerJacketCloth.SurfaceBinding[] bindings;
        private readonly Transform[][] saved;
        private readonly Vector2[] sway = new Vector2[4], drape = new Vector2[4];
        private Vector2 collar, left, right;
        private readonly Vector3 rear, across, depthAxis, rearMetre, acrossMetre;
        private readonly Transform hip;
        private readonly SkinnedMeshRenderer neck;
        private readonly Transform[] neckBones;
        private readonly Mesh neckSource, neckPose;
        private readonly SkinnedMeshRenderer shell;
        private readonly MeshRenderer tape;
        private readonly Transform tapeMount;
        private float stillTime;
        private bool wasFalling;
        private readonly Renderer[] accessories;
        private readonly int wastingShape;
        private readonly Vector3 tapeScale;
        private float lastWasting = -1f;
        private int lastFrame = -1;
        private float impact, lastLanding;
        private Vector3 previousUp;
        private bool active;
        internal Vector3 Rear => hip.TransformDirection(rear);
#if UNITY_EDITOR
        internal static bool Simulate = true;
#endif

        // Closed-form damped response, including frames spanning several physics ticks.
        internal static float Swing(ref Vector2 state, float target, float frequency, float bound, float dt)
        {
            float delta = state.x - target;
            float damp = frequency * .76f;
            float omega = frequency * .65f;
            float fade = Mathf.Exp(-damp * dt);
            float c = Mathf.Cos(omega * dt), s = Mathf.Sin(omega * dt) / omega;
            float angle = target + fade * (delta * c + (state.y + damp * delta) * s);
            float rate = fade * (state.y * c - (frequency * frequency * delta + damp * state.y) * s);
            state = new Vector2(Mathf.Clamp(angle, -bound, bound), Mathf.Abs(angle) > bound ? 0f : rate);
            return state.x;
        }

        internal PlayerJacketGaitRig(Player3DAssetRegistry registry, PlayerJacketCloth.SurfaceBinding[] parts,
            PlayerJacketClothSurface[] surfaces, Transform leftArm, Transform rightArm,
            Player3DCharacterPresentation actor = null, Player3DRagdollController body = null,
            PlayerJacketGaitRig source = null)
        {
            hero = actor;
            ragdoll = body;
            hip = registry.Anchors.Pelvis;
            var root = registry.transform;
            rear = source?.rear ?? hip.InverseTransformDirection(-root.forward).normalized;
            across = source?.across ?? hip.InverseTransformDirection(root.right).normalized;
            depthAxis = Vector3.Scale(rear, rear);
            rearMetre = source?.rearMetre ?? hip.InverseTransformVector(-root.forward);
            acrossMetre = source?.acrossMetre ?? hip.InverseTransformVector(root.right);
            bindings = parts;
            saved = new Transform[parts.Length][];
            var chest = registry.Anchors.Chest;
            for (int i = 0; i < followers.Length; ++i)
            {
                var joint = new GameObject("Jacket follow " + i).transform;
                joint.SetParent(i < 4 ? hip : i == 4 ? chest : i == 5 ? leftArm : rightArm, false);
                followers[i] = joint;
            }
            for (int i = 0; i < parts.Length; ++i)
            {
                var part = parts[i];
                var slots = part.Renderer.bones;
                saved[i] = (Transform[])slots.Clone();
                if (part.Region == 0)
                {
                    int pelvis = Array.IndexOf(slots, hip);
                    if (pelvis >= 0)
                    {
                        int start = slots.Length;
                        Array.Resize(ref slots, start + 4);
                        Array.Copy(followers, 0, slots, start, 4);
                        BindHem(part, surfaces[i].Mesh, pelvis, start);
                    }
                    surfaces[i].FitOpenJacket(root);
                }
                else
                {
                    int arm = Array.IndexOf(slots, part.Region == 1 ? leftArm : rightArm);
                    if (arm >= 0) slots[arm] = followers[4 + part.Region];
                }
                part.Renderer.bones = slots;
            }
            shell = parts[0].Renderer;
            wastingShape = CharacterJointDeformation.FindShape(shell.sharedMesh, PlayerCorruptionAppearance.ShapeName);
            foreach (var part in registry.MeshBindings)
            {
                if (part.MeshName == "CLO_JacketPlacket.L")
                {
                    // This whole band sits between the pelvis/spine and spine/chest
                    // blends. Fit once in bind space even if a mirror starts mid-pose.
                    var spine = registry.Anchors.Spine;
                    var bind = parts[0].Source.bindposes[Array.IndexOf(saved[0], spine)];
                    var mount = bind * shell.transform.worldToLocalMatrix * root.localToWorldMatrix;
                    var asset = Resources.Load<GameObject>("Player/JacketWaistTape");
                    // Leave the FBX axis conversion and unit scale on the imported hierarchy.
                    tapeMount = new GameObject("Jacket waist").transform;
                    tapeMount.SetParent(spine, false);
                    tapeMount.SetLocalPositionAndRotation(mount.MultiplyPoint3x4(Vector3.up * 1.105f), mount.rotation);
                    tapeScale = mount.lossyScale;
                    tapeMount.localScale = tapeScale;
                    var model = UnityEngine.Object.Instantiate(asset, tapeMount, false);
                    tape = model.GetComponentInChildren<MeshRenderer>();
                    tape.sharedMaterial = part.Renderer.sharedMaterial;
                    var properties = new MaterialPropertyBlock();
                    part.Renderer.GetPropertyBlock(properties);
                    tape.SetPropertyBlock(properties);
                    tape.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    tape.gameObject.layer = shell.gameObject.layer;
                    tape.renderingLayerMask = shell.renderingLayerMask;
                    accessories = new Renderer[] { tape };
                    if (hero) hero.RegisterAccessoryRenderers(accessories);
                    SyncTape();
                }
                if (part.MeshName != "CLO_JacketCollar" || !(part.Renderer is SkinnedMeshRenderer skin)) continue;
                neck = skin;
                neckBones = skin.bones;
                var slots = (Transform[])neckBones.Clone();
                int index = Array.IndexOf(slots, chest);
                if (index >= 0) slots[index] = followers[4];
                neck.bones = slots;
                neckSource = skin.sharedMesh;
                neckPose = UnityEngine.Object.Instantiate(neckSource);
                neckPose.hideFlags = HideFlags.HideAndDontSave;
                var vertices = neckPose.vertices;
                OpenFront(root, skin, vertices, true);
                neckPose.vertices = vertices;
                neckPose.RecalculateNormals();
                if (neckPose.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                    neckPose.RecalculateTangents();
                neckPose.RecalculateBounds();
                neck.sharedMesh = neckPose;
            }
        }

        private void SyncTape()
        {
            if (tape.gameObject.layer != shell.gameObject.layer) tape.gameObject.layer = shell.gameObject.layer;
            bool visible = shell.enabled && !shell.forceRenderingOff &&
                shell.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            if (tape.enabled != visible) tape.enabled = visible;
            if (!visible || wastingShape < 0) return;
            float wasting = shell.GetBlendShapeWeight(wastingShape) * .01f;
            if (wasting == lastWasting) return;
            lastWasting = wasting;
            // Same eased trunk loss as the canvas at 1.105 m in player_corruption.
            tapeMount.localScale = Vector3.Scale(tapeScale,
                new Vector3(1f - .133f * wasting, 1f, 1f - .143f * wasting));
        }

        // Rest pose on the imported canvas only. Both thickness layers and facings
        // follow the same field. Keep the chest pockets, shoulder tabs and yoke fixed.
        internal static void OpenFront(Transform root, SkinnedMeshRenderer skin, Vector3[] points, bool isCollar)
        {
            var toBody = root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var toMesh = toBody.inverse;
            for (int i = 0; i < points.Length; ++i)
            {
                var p = toBody.MultiplyPoint3x4(points[i]);
                // 13 mm take-up on each side. The woven band gathers the
                // back more than the facings and releases above the hip pockets.
                float distance = p.y - 1.105f;
                float waist = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs(distance) / (distance < 0 ? .083f : .114f));
                if (waist > 0f)
                    points[i] += toMesh.MultiplyVector(new Vector3(-.070f * p.x, 0,
                        -(p.z > 0 ? .029f : .059f) * p.z) * waist);
                float front = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.032f, .068f, p.z));
                float inner = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.129f, .064f, Mathf.Abs(p.x)));
                float open = front * inner * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.28f, 1.444f, p.y));
                if (open <= 0f) continue;
                float tip = isCollar ? Mathf.InverseLerp(1.472f, 1.516f, p.y) : 0f;
                float width = Mathf.Lerp(p.x < 0 ? .028f : .031f, .023f, Mathf.InverseLerp(1.45f, 1.477f, p.y));
                points[i] += toMesh.MultiplyVector(new Vector3(Mathf.Sign(p.x) * (width + .014f * tip),
                    -.019f * tip, .006f + .007f * tip) * open);
            }
        }

        // Collapse the eight authored controls into four joined panels. Preserve
        // spine influence and the original slots for body/contact consumers.
        private static void BindHem(PlayerJacketCloth.SurfaceBinding part, Mesh mesh, int pelvis, int start)
        {
            var poses = mesh.bindposes;
            Array.Resize(ref poses, start + 4);
            for (int i = start; i < poses.Length; ++i) poses[i] = poses[pelvis];
            var weights = mesh.boneWeights;
            for (int i = 0; i < weights.Length; ++i)
            {
                var w = weights[i];
                bool first = w.boneIndex0 == pelvis;
                if (!first && (w.weight1 <= 0 || w.boneIndex1 != pelvis)) continue;
                int a = start + part.FirstNode[i] / 2, b = start + part.SecondNode[i] / 2;
                float t = a == b ? 0 : part.SecondWeight[i];
                if (t > .5f) { (a, b) = (b, a); t = 1f - t; }
                float total = first ? w.weight0 : w.weight1;
                int other = first ? w.boneIndex1 : w.boneIndex0;
                float rest = first ? w.weight1 : w.weight0;
                float major = total * (1f - t), minor = total * t;
                w = new BoneWeight { boneIndex0 = a, weight0 = major, boneIndex1 = b, weight1 = minor };
                if (rest >= major)
                {
                    w.boneIndex0 = other; w.weight0 = rest;
                    w.boneIndex1 = a; w.weight1 = major;
                    w.boneIndex2 = b; w.weight2 = minor;
                }
                else if (rest > minor)
                {
                    w.boneIndex1 = other; w.weight1 = rest;
                    w.boneIndex2 = b; w.weight2 = minor;
                }
                else { w.boneIndex2 = other; w.weight2 = rest; }
                weights[i] = w;
            }
            mesh.bindposes = poses;
            mesh.boneWeights = weights;
        }

        // Only the runtime hem mesh has weights for the appended followers.
        // Offline cuts keep the original palette. Sleeves still use their
        // in-place forearm replacement, which preserves the slot count.
        internal bool BindAuthoredHem(SkinnedMeshRenderer source, SkinnedMeshRenderer cut)
        {
            for (int i = 0; i < bindings.Length; ++i)
            {
                if (bindings[i].Renderer != source || bindings[i].Region != 0) continue;
                cut.bones = saved[i];
                return true;
            }
            return false;
        }

        internal int SourceBoneIndex(SkinnedMeshRenderer renderer, Transform bone)
        {
            for (int i = 0; i < bindings.Length; ++i)
                if (bindings[i].Renderer == renderer) return Array.IndexOf(saved[i], bone);
            return -1;
        }

        internal void CopyTo(PlayerJacketGaitRig target)
        {
            for (int i = 0; i < followers.Length; i++)
            {
                var joint = followers[i];
                target.followers[i].SetLocalPositionAndRotation(joint.localPosition, joint.localRotation);
                target.followers[i].localScale = joint.localScale;
            }
            target.SyncTape();
            target.active = true;
        }

        internal void Apply(bool worn, bool paused, bool reset)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(true);
#endif
            SyncTape();
            if (reset) Clear();
            if (!worn || !hero || !hero.isActiveAndEnabled) { Clear(); return; }
            if (paused || GameTimeScaleRuntime.IsPaused) return;
            float dt = lastFrame == Time.frameCount ? 0f : Mathf.Min(.08f, Time.deltaTime);
            lastFrame = Time.frameCount;

            // The street gait fades during a fall. Keep the same springs alive
            // on the physical pelvis through landing, rest and recovery.
            var up = hip.InverseTransformDirection(Vector3.up);
            float backUp = Vector3.Dot(up, rear);
            float downSide = -Vector3.Dot(up, across);
            float prone = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .86f, backUp));
            // Leave room over the seat while upright. On the stomach the
            // back loses its stand-off and the edge rolls towards the legs.
            if (dt <= 0f) { FitHem(prone); return; }
            var tip = active ? Vector3.ClampMagnitude((up - previousUp) / dt, 6f) : Vector3.zero;
            previousUp = up;
            active = true;
            bool falling = hero.RagdollPoseActive || hero.FightingFall || hero.FallAmount > .001f ||
                           (ragdoll && ragdoll.IsActive);
            float landing = falling && ragdoll && ragdoll.IsSimulating ? ragdoll.LandingSpeed : 0f;
            if (landing > lastLanding) impact = Mathf.Max(impact, Mathf.Clamp01((landing - lastLanding) / 5f));
            lastLanding = landing;
            var pose = hero.MovementDynamics;
            float walk = hero.MovementWeight;
            float wave = Mathf.Sin(hero.StreetPhase * Mathf.PI * 2f) * hero.LocomotionBlend * walk;
            float twist = pose.Hem * walk;
            float push = Vector3.Dot(pose.Acceleration, hero.transform.forward) * walk;
            float roll = Vector3.Dot(tip, across);
            float pitch = Vector3.Dot(tip, rear);
            float gravity = falling ? 1f : .32f;
            bool still = falling == wasFalling && tip.sqrMagnitude < .000001f && impact < .0001f &&
                Mathf.Abs(wave) + Mathf.Abs(twist) + Mathf.Abs(push) +
                walk * (Mathf.Abs(pose.Cuff) + Mathf.Abs(pose.Collar)) < .0001f && hero.PocketWeight == 0f;
            wasFalling = falling;
            stillTime = still ? stillTime + dt : 0f;
            if (stillTime > .8f) return;
#if UNITY_EDITOR
            if (!Simulate) { Clear(); return; }
#endif
            for (int i = 0; i < 4; ++i)
            {
                bool front = i == 0 || i == 3;
                float side = i < 2 ? -1f : 1f;
                float freedom = front ? 1f - .86f * hero.PocketFill(i == 0) : .68f;
                // Ground-facing panels travel less. Inward travel at the back
                // is limited by the clearance above the actual trouser seat.
                float facing = front ? -backUp : backUp;
                float free = freedom * Mathf.Clamp01(1f + .8f * Mathf.Min(0, facing - side * downSide));
                float spread = gravity * Mathf.Max(0, facing) * (front ? .024f : .008f);
                float lateral = (.009f * wave + .003f * twist) * (front ? 1 : -.65f)
                    + .017f * gravity * downSide + .003f * roll + side * (spread + .014f * impact);
                float depth = .0017f * push + side * (.006f * wave + .002f * twist)
                    + .003f * pitch + (front ? -.013f : .009f) * impact;
                if (front) depth -= .006f * gravity * Mathf.Max(0, -backUp);
                else depth = Mathf.Max(-.004f, depth);
                float frequency = front ? 15f : 18f;
                Swing(ref sway[i], lateral * free, frequency, .031f, dt);
                Swing(ref drape[i], depth * free, frequency, .022f, dt);
            }
            FitHem(prone);
            impact *= Mathf.Exp(-17f * dt);
            float load = pose.Cuff * walk + .32f * wave;
            Turn(4, Swing(ref collar, .45f * pose.Collar * walk + .13f * pitch, 25f, .8f, dt));
            Turn(5, Swing(ref left, load + wave * .85f, 24f, 1.6f, dt) * (1f - hero.PocketWeight * .8f));
            Turn(6, Swing(ref right, load - wave * .85f, 24f, 1.6f, dt) * (1f - hero.PocketWeight * .8f));

            void Turn(int index, float angle)
            {
                var joint = followers[index];
                joint.localRotation = Quaternion.AngleAxis(angle, joint.parent.InverseTransformDirection(hero.transform.right));
            }
        }

        private void FitHem(float prone)
        {
            float ease = .092f - .057f * prone;
            var fold = Quaternion.AngleAxis(-6f * prone, across);
            for (int i = 0; i < 4; ++i)
            {
                var panel = followers[i];
                panel.localScale = Vector3.one + depthAxis * ease;
                panel.SetLocalPositionAndRotation(
                    rearMetre * (.126f * ease + drape[i].x) + acrossMetre * sway[i].x,
                    i == 0 || i == 3 ? Quaternion.identity : fold);
            }
        }

        internal void Disable()
        {
            if (tape) tape.enabled = false;
            Clear();
        }

        private void Clear()
        {
            if (!active) return;
            foreach (var bone in followers)
                if (bone)
                {
                    bone.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    bone.localScale = Vector3.one;
                }
            active = false;
            lastFrame = -1;
            stillTime = impact = lastLanding = 0;
            collar = left = right = default;
            Array.Clear(sway, 0, 4);
            Array.Clear(drape, 0, 4);
        }

        internal void Dispose()
        {
            for (int i = 0; i < bindings.Length; i++)
                if (bindings[i].Renderer) bindings[i].Renderer.bones = saved[i];
            if (neck)
            {
                neck.bones = neckBones;
                if (neck.sharedMesh == neckPose) neck.sharedMesh = neckSource;
            }
            if (hero && accessories != null) hero.UnregisterAccessoryRenderers(accessories);
            if (tapeMount) UnityEngine.Object.Destroy(tapeMount.gameObject);
            if (neckPose) PlayerScarfResources.DestroyOwned(neckPose);
            foreach (var bone in followers) if (bone) UnityEngine.Object.Destroy(bone.gameObject);
        }
    }
}
