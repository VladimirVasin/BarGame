using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        private Player3DAssetRegistry body;
        private CharacterJointDeformation joints;
        private AnimationClip idle, gait, reverseGait, snowGait, reverseSnowGait, riding, alighting, falling;
        private Transform upper, leftUpper, forearm;
        private readonly List<(Transform dream, Transform sleeper)> pairedBones = new();
        private Pose[] movingPose;
        private Player3DHeadVisibility hiddenHead;
        private readonly List<(Renderer part, ShadowCastingMode casting)> shoulderParts = new();
        private float armReach;
        internal Vector3 DreamPelvis => body.Anchors.Pelvis.position;
        internal bool DreamBodyVisible => body.gameObject.activeSelf;
        internal Vector3 DreamGrip => body.Anchors.RightGrip.position;
        internal Vector3 DreamFoot => body.Anchors.RightFoot.position;
        internal int ArmLevel => body.GetComponent<PlayerCorruptionAppearance>().AppliedLevel;

        private void CreateBody()
        {
            body = Player3DResources.Instantiate(set);
            body.name = "Dreamer";
            var real = ((Player3DCharacterPresentation)home.Player.Visual).Registry;
            var realClothes = real.GetComponent<PlayerWardrobe>();
            var clothes = body.GetComponent<PlayerWardrobe>();
            if (realClothes && realClothes.IsConfigured && clothes && clothes.IsConfigured)
                clothes.RestoreOutfit(realClothes.CaptureOutfit());
            body.Animator.enabled = false;
            PlayerCorruptionAppearance.Ensure(body).ApplyLevel(HeroCorruptionRules.LastLevel);
            joints = body.GetComponent<CharacterJointDeformation>();
            foreach (Transform node in body.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = BodyLayer;
            foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            hiddenHead = Player3DHeadVisibility.Hide(body);
            foreach (var binding in body.MeshBindings)
            {
                if (binding.Renderer == null) continue;
                if (binding.BoneName is "upper_arm.L" or "upper_arm.R" || binding.MeshName == "CLO_JacketCollar")
                {
                    shoulderParts.Add((binding.Renderer,binding.Renderer.shadowCastingMode));
                    binding.Renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
                if (binding.Renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            void Pair(Transform dream, Transform sleeper)
            {
                pairedBones.Add((dream,sleeper));
                for (int i=0;i<dream.childCount;i++)
                {
                    Transform child = dream.GetChild(i);
                    Transform other = sleeper.Find(child.name);
                    if (other) Pair(child,other);
                }
            }
            Pair(body.Anchors.Pelvis,real.Anchors.Pelvis);
            movingPose = new Pose[pairedBones.Count];
            body.TryGetPart(Player3DAnatomicalPart.RightUpperArm,out var shoulder);
            body.TryGetPart(Player3DAnatomicalPart.LeftUpperArm,out var leftShoulder);
            body.TryGetPart(Player3DAnatomicalPart.RightForearm,out var elbow);
            upper = shoulder.Bone;
            leftUpper = leftShoulder.Bone;
            forearm = elbow.Bone;
            idle = Clip("Idle"); gait = Clip("Walk"); reverseGait = Clip("WalkBack");
            snowGait = Clip("SnowWalk"); reverseSnowGait = Clip("SnowWalkBackward");
            riding = Clip(AlpineCablewayCabinSeat.LoopClipName);
            alighting = Clip(AlpineCablewayCabinSeat.ExitClipName);
            falling = Clip("FallRight");
            AnimationClip Clip(string key) => body.TryGetAnimation(key,out var entry) ? entry.Clip :
                throw new System.InvalidOperationException("Missing dream body pose: "+key);
        }

        private void SetBodyPose(Pose eye, Vector3 target)
        {
            bool cabin = Phase == OpeningDreamPhase.Cabin;
            AnimationClip clip = idle;
            float sample;
            if (cabin && elapsed >= AlightStart)
            {
                clip = alighting;
                sample = Mathf.Clamp01((elapsed-AlightStart)/AlightDuration);
            }
            else if (Phase == OpeningDreamPhase.Street && gaitWeight > 0)
            {
                Vector3 forward = set.rotation*Quaternion.Euler(0,bodyYaw,0)*Vector3.forward;
                bool backwards = Vector3.Dot(lastStep,forward)<-.15f*lastStep.magnitude;
                clip = OnTimberDeck ? (backwards ? reverseGait : gait) : (backwards ? reverseSnowGait : snowGait);
                sample = Mathf.Repeat(stride/(2*StepLength),1);
            }
            else
            {
                if (cabin) clip = riding;
                sample = Mathf.Repeat(elapsed/Mathf.Max(.01f,clip.length),1);
            }
            clip.SampleAnimation(body.Animator.gameObject,sample*clip.length);
            if (Phase == OpeningDreamPhase.Street && gaitWeight > 0 && gaitWeight < 1)
            {
                for (int i=0;i<pairedBones.Count;i++)
                {
                    var bone = pairedBones[i].dream;
                    movingPose[i] = new Pose(bone.localPosition,bone.localRotation);
                }
                idle.SampleAnimation(body.Animator.gameObject,Mathf.Repeat(elapsed,idle.length));
                for (int i=0;i<pairedBones.Count;i++)
                {
                    var bone = pairedBones[i].dream;
                    bone.SetLocalPositionAndRotation(Vector3.Lerp(bone.localPosition,movingPose[i].position,gaitWeight),
                        Quaternion.Slerp(bone.localRotation,movingPose[i].rotation,gaitWeight));
                }
            }
            var root = body.transform;
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye.rotation*Vector3.forward,Vector3.up).normalized,Vector3.up);
            if (cabin) facing = set.rotation;
            if (Phase == OpeningDreamPhase.Threshold) facing = set.rotation*Quaternion.Euler(0,bodyYaw,0);
            if (Phase == OpeningDreamPhase.Street)
            {
                root.SetPositionAndRotation(walker.transform.position,set.rotation*Quaternion.Euler(0,bodyYaw,0));
                // The feet keep the travelled cadence. The torso and hanging arms
                // carry weight through starts, reversals and stops, even between steps.
                Vector3 axis = Vector3.Cross(set.up,set.TransformDirection(UpperBodyLag));
                float lag = Mathf.Min(axis.magnitude,1);
                if (lag > .0001f)
                {
                    body.Anchors.Chest.rotation = Quaternion.AngleAxis(15f*lag,axis)*body.Anchors.Chest.rotation;
                    Quaternion armDrag = Quaternion.AngleAxis(-42f*lag,axis);
                    upper.rotation = armDrag*upper.rotation;
                    leftUpper.rotation = armDrag*leftUpper.rotation;
                }
            }
            else
            {
                root.SetPositionAndRotation(eye.position,facing);
                root.position += eye.position - (body.Anchors.Head.position + root.forward*.145f + Vector3.up*.065f);
            }
            if (armReach > 0) Reach(Vector3.Lerp(DreamGrip,target,armReach));
            joints?.ApplyPose();
        }

        // The first-person body stays off for the entire corridor. Only the
        // bedside shot stages the double, already in the room above the mattress.
        private void SetBedsideDouble(float remaining)
        {
            if (!body.gameObject.activeSelf)
            {
                hiddenHead.Restore();
                foreach (var entry in shoulderParts) entry.part.shadowCastingMode = entry.casting;
                body.gameObject.SetActive(true);
            }
            falling.SampleAnimation(body.Animator.gameObject,falling.length*.62f);
            float matchPose = 1-Ramp(remaining,3,55);
            foreach (var pair in pairedBones)
            {
                pair.dream.localRotation = Quaternion.Slerp(pair.dream.localRotation,pair.sleeper.localRotation,matchPose);
                pair.dream.localPosition = Vector3.Lerp(pair.dream.localPosition,pair.sleeper.localPosition,matchPose);
            }
            Transform root = body.transform;
            Transform hips = body.Anchors.Pelvis;
            root.rotation = set.rotation*Quaternion.Euler(-22,12,-9);
            Quaternion aligned = anchors.Pelvis.rotation*Quaternion.Inverse(hips.rotation)*root.rotation;
            root.rotation = Quaternion.Slerp(root.rotation,aligned,matchPose);
            float p = Mathf.Clamp01(remaining/69);
            float height = 2.1f*Ramp(remaining,19,35) + .87f*(2*p-p*p) + .52f*Ramp(remaining,0,ImpactDistance);
            Vector3 footward = home.Room.TransformDirection(home.BedInteractionPlan.HeadToFootAxis);
            Vector3 target = anchors.Pelvis.position + Vector3.up*height + (home.Room.right*.12f+footward*.34f)*p;
            root.position += target - hips.position;
            joints?.ApplyPose();
            if (remaining <= 0) body.gameObject.SetActive(false);
        }

        private void Reach(Vector3 target)
        {
            Vector3 shoulder = upper.position;
            Vector3 towards = target-shoulder;
            float a = Vector3.Distance(shoulder,forearm.position), b = Vector3.Distance(forearm.position,DreamGrip);
            if (towards.sqrMagnitude < .00001f || a*b < .00001f) return;
            float d = Mathf.Clamp(towards.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
            Vector3 axis = towards.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(body.transform.right*.65f - body.transform.up,axis).normalized;
            float along = (a*a+d*d-b*b)/(2*d);
            Vector3 elbow = shoulder+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            upper.rotation = Quaternion.FromToRotation(forearm.position-shoulder,elbow-shoulder)*upper.rotation;
            forearm.rotation = Quaternion.FromToRotation(DreamGrip-forearm.position,shoulder+axis*d-forearm.position)*forearm.rotation;
        }
    }
}
