using UnityEngine;

namespace BarPromenade
{
    // Four child bones on the existing jacket skin. Body and gameplay anchors
    // stay untouched. The same parent-space delta drives every joined panel.
    internal sealed class PlayerJacketGaitRig
    {
        private readonly Player3DCharacterPresentation hero;
        private readonly Transform[] followers = new Transform[4];
        private readonly PlayerJacketCloth.SurfaceBinding[] bindings;
        private readonly Transform[][] saved;
        private bool active;
        private Vector2 hem, collar, left, right;
        private int lastFrame = -1;
        private readonly Vector3 rear, depthAxis, rearMetre;
        private readonly Transform hip;
        internal Vector3 Rear => hip.TransformDirection(rear);
#if UNITY_EDITOR
        internal static bool Simulate = true;
#endif

        // Analytic damped spring. Response is finite even when a render frame
        // spans several physics ticks. One coordinate per joined panel keeps
        // UV seams closed and the original skin weights intact.
        private static float Swing(ref Vector2 state, float target, float frequency, float bound, float dt)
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

        internal PlayerJacketGaitRig(Player3DCharacterPresentation actor,
            PlayerJacketCloth.SurfaceBinding[] parts, Transform pelvis, Transform chest, Transform left, Transform right)
        {
            hero = actor;
            hip = pelvis;
            rear = pelvis.InverseTransformDirection(-actor.transform.forward).normalized;
            depthAxis = Vector3.Scale(rear, rear);
            rearMetre = pelvis.InverseTransformVector(-actor.transform.forward);
            bindings = parts;
            saved = new Transform[parts.Length][];
            Transform[] parents = { pelvis, chest, left, right };
            for (int i = 0; i < parts.Length; i++)
            {
                var renderer = parts[i].Renderer;
                var slots = renderer.bones;
                for (int j = 0; j < slots.Length; j++)
                {
                    if (!slots[j]) continue;
                    int joint = System.Array.IndexOf(parents, slots[j]);
                    if (joint < 0) continue;
                    if (!followers[joint])
                    {
                        var pivot = new GameObject("Jacket follow " + joint).transform;
                        pivot.SetParent(slots[j], false);
                        followers[joint] = pivot;
                    }
                    saved[i] ??= renderer.bones;
                    slots[j] = followers[joint];
                }
                if (saved[i] != null) renderer.bones = slots;
            }
        }

        // Followers replace transforms in place. The mesh bind poses still
        // use the slots of the original anatomical bones.
        internal int SourceBoneIndex(SkinnedMeshRenderer renderer, Transform bone)
        {
            for (int i = 0; i < bindings.Length; ++i)
                if (bindings[i].Renderer == renderer && saved[i] != null)
                    return System.Array.IndexOf(saved[i], bone);
            return -1;
        }

        // The hem below 0.965 m shares the pelvis skin with the trousers.
        // Expand depth about the *front* panel, keeping the pocket opening
        // still. This clearance is geometric and survives a motionless
        // ragdoll, a hand/knee support pose, a mirror, and paused time.
        private void FitSeat()
        {
            var panel = followers[0];
            if (!panel || !hip) return;
            float prone = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .86f, Rear.y));
            float ease = .092f + prone * .062f;
            panel.localScale = Vector3.one + depthAxis * ease;
            panel.localPosition = rearMetre * (.126f * ease);
        }

        internal void Apply(bool worn)
        {
            FitSeat();
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(true);
            if (!Simulate) { Clear(); return; }
#endif
            float weight = worn && hero && hero.isActiveAndEnabled ? hero.MovementWeight : 0f;
            if (weight <= 0f) { Clear(); return; }
            active = true;
            var pose = hero.MovementDynamics;
            var actor = hero.transform;
            float freedom = 1f - hero.PocketWeight * .8f;
            float dt = lastFrame == Time.frameCount || GameTimeScaleRuntime.IsPaused ? 0f : Mathf.Min(.1f, Time.deltaTime);
            lastFrame = Time.frameCount;
            float wave = Mathf.Sin(hero.StreetPhase * Mathf.PI * 2f) * hero.LocomotionBlend;
            float load = pose.Cuff + .32f * wave;
            float clearance = .45f + .55f * freedom;
            Turn(0, Vector3.up, Swing(ref hem, pose.Hem + .68f * wave, 19f, 3.3f, dt) * clearance);
            Turn(1, actor.right, Swing(ref collar, pose.Collar, 31f, .85f, dt) * .55f);
            Turn(2, actor.right, Swing(ref left, load + wave * .85f, 24f, 1.6f, dt) * freedom);
            Turn(3, actor.right, Swing(ref right, load - wave * .85f, 24f, 1.6f, dt) * freedom);

            void Turn(int index, Vector3 axis, float angle)
            {
                var joint = followers[index];
                if (joint) joint.localRotation = Quaternion.AngleAxis(angle * weight,
                    joint.parent.InverseTransformDirection(axis));
            }
        }

        internal void Clear()
        {
            if (!active) return;
            foreach (var bone in followers) if (bone) bone.localRotation = Quaternion.identity;
            active = false;
            hem = collar = left = right = default;
        }

        internal void Dispose()
        {
            for (int i = 0; i < bindings.Length; i++)
                if (saved[i] != null && bindings[i].Renderer) bindings[i].Renderer.bones = saved[i];
            foreach (var bone in followers) if (bone) Object.Destroy(bone.gameObject);
        }
    }
}
