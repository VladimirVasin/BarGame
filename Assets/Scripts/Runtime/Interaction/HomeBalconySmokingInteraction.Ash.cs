using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    public sealed partial class HomeBalconySmokingInteraction
    {
        private const float AshReachStartSeconds = .75f;
        private const float AshReachDurationSeconds = 2.35f;
        private const float AshReleaseProgress = .54f;
        private const float ExitAshReleaseProgress = .475f;
        private const float AshReachFraction = .995f;
        private const float AshGravity = .82f;
        private const int AshFleckCount = 5;
        private Transform ashUpperArm, ashForearm, ashHand;
        private ParticleSystem ashParticles;
        private Renderer ashBasin;
        private int ashGestureLoop = -1;
        private int ashEmittedLoop = -1;
        private bool ashEmittedOnExit;

        internal int AshFlickCount { get; private set; }
        internal ParticleSystem AshParticles => ashParticles;

        private void PrepareAshFlick(Player3DAssetRegistry registry)
        {
            Transform Bone(Player3DAnatomicalPart part) =>
                registry.TryGetPart(part, out var binding) ? binding.Bone : null;
            ashUpperArm = Bone(Player3DAnatomicalPart.RightUpperArm);
            ashForearm = Bone(Player3DAnatomicalPart.RightForearm);
            ashHand = Bone(Player3DAnatomicalPart.RightHand);
            if (ashUpperArm == null || ashForearm == null || ashHand == null)
                throw new System.InvalidOperationException("Balcony ash flick requires the production right arm.");
            ashBasin = home.Balcony.Find("Home Balcony Ashtray/Home Balcony Ashtray Basin")?.GetComponent<Renderer>();
            if (ashBasin == null)
                throw new System.InvalidOperationException("Balcony ash flick requires the permanent ashtray basin.");

            if (ashParticles == null)
            {
                var host = new GameObject("Balcony Cigarette Ash Particles");
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                ashParticles = host.AddComponent<ParticleSystem>();
                var main = ashParticles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = AshFleckCount;
                main.startSize3D = true;
                main.startRotation3D = true;
                main.startSpeed = 0f;
                main.gravityModifier = AshGravity;
                ashParticles.useAutoRandomSeed = false;
                ashParticles.randomSeed = 0x415348u;
                var emission = ashParticles.emission;
                emission.enabled = false;
                var shape = ashParticles.shape;
                shape.enabled = false;
                var renderer = host.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = cigaretteAsh.GetComponent<MeshFilter>().sharedMesh;
                renderer.sharedMaterial = cigaretteAsh.GetComponent<Renderer>().sharedMaterial;
                RuntimePrimitiveFactory.SetColor(renderer, new Color(.72f, .69f, .62f));
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                host.SetActive(true);
            }
            ResetAshFlick();
        }

        private bool TryGetAshFlick(out int loop, out float progress)
        {
            loop = -1;
            progress = 0f;
            if (controller.Phase != PlayerAnimatedInteractionPhase.Looping ||
                controller.IsNestedLoopActionActive || completedDraws == 0)
                return false;

            double loopDuration = definition.LoopDurationSeconds;
            loop = completedDraws;
            if (loop % 2 != 0 || (exitQueued && ashGestureLoop != loop))
                return false;

            float loopTime = controller.PhaseProgress * (float)loopDuration;
            progress = (loopTime - AshReachStartSeconds) / AshReachDurationSeconds;
            return progress > 0f && progress < 1f;
        }

        private void ApplyAshFlick()
        {
            if (controller.Phase == PlayerAnimatedInteractionPhase.Exiting)
            {
                float exitProgress = controller.ClipProgress;
                float exitReach = ContactWeight(exitProgress, .23f, .43f, .59f, .72f);
                float exitTap = ContactWeight(exitProgress, .40f, ExitAshReleaseProgress, .485f, .55f);
                if (exitReach > 0f)
                    ReachOverAshtray(exitReach, exitTap);
                if (!ashEmittedOnExit && exitProgress >= ExitAshReleaseProgress && exitReach > .75f)
                {
                    ashEmittedOnExit = true;
                    EmitAshFlecks();
                }
                return;
            }
            if (!TryGetAshFlick(out int loop, out float progress))
                return;

            ashGestureLoop = loop;
            float reach = SmoothGrip(Mathf.InverseLerp(0f, .38f, progress)) *
                (1f - SmoothGrip(Mathf.InverseLerp(.65f, 1f, progress)));
            float tap = SmoothGrip(Mathf.InverseLerp(.43f, AshReleaseProgress, progress)) *
                (1f - SmoothGrip(Mathf.InverseLerp(AshReleaseProgress, .65f, progress)));

            ReachOverAshtray(reach, tap);

            if (progress < AshReleaseProgress || ashEmittedLoop == loop)
                return;

            ashEmittedLoop = loop;
            EmitAshFlecks();
        }

        private float AshFramingWeight()
        {
            if (controller.Phase == PlayerAnimatedInteractionPhase.Exiting)
                return ContactWeight(controller.ClipProgress, .23f, .43f, .61f, .78f);
            return TryGetAshFlick(out _, out float progress) ? ContactWeight(progress, .13f, .42f, .66f, .90f) : 0f;
        }

        private void EmitAshFlecks()
        {
            Vector3 source = cigaretteAsh.position;
            Bounds dish = ashBasin.bounds;
            Vector3 basin = new Vector3(dish.center.x, dish.max.y + .002f, dish.center.z);
            Vector3 gravity = Physics.gravity * AshGravity;
            var room = home.transform;
            float height = Mathf.Max(.02f, Vector3.Dot(source - basin, room.up));
            float acceleration = Mathf.Max(.01f, -Vector3.Dot(gravity, room.up));
            if (!ashParticles.isPlaying) ashParticles.Play(false);
            for (int index = 0; index < AshFleckCount; index++)
            {
                float fraction = index / (float)(AshFleckCount - 1);
                float angle = index * 2.399963f;
                Vector3 spread = room.right * Mathf.Cos(angle) + room.forward * Mathf.Sin(angle);
                Vector3 landing = basin + spread * Mathf.Lerp(.009f, .036f, fraction);
                float downward = Mathf.Lerp(.03f, .30f, fraction);
                float flight = 2f * height / (Mathf.Sqrt(downward * downward + 2f * acceleration * height) + downward);
                float width = Mathf.Lerp(.008f, .0045f, fraction);
                var fleck = new ParticleSystem.EmitParams
                {
                    position = source + spread * .0015f,
                    velocity = (landing - source) / flight - .5f * gravity * flight,
                    startLifetime = flight,
                    startSize3D = Vector3.Scale(new Vector3(width, width * .42f, width * .72f), ashMetreScale),
                    rotation3D = new Vector3(index * 71f, index * 43f, 25f + index * 57f),
                    angularVelocity3D = new Vector3(2f + index, 3f, -4f + index)
                };
                ashParticles.Emit(fleck, 1);
            }
            AshFlickCount++;
            burnProgressAtAshFlick = displayedBurnProgress;
            RefreshCigaretteLength(force: true);
        }

        private void ReachOverAshtray(float weight, float tap)
        {
            Transform room = home.transform;
            Vector3 target = room.TransformPoint(plan.AshtrayPosition) + room.up * (.155f - .025f * tap);
            Quaternion rotation = Quaternion.AngleAxis(-17f * tap, room.forward) * ashHand.rotation;
            Vector3 offset = Quaternion.Inverse(ashHand.rotation) * (cigaretteAsh.position - ashHand.position);
            LimbTwoBoneIk.Solve(ashUpperArm, ashForearm, ashHand, target - rotation * offset,
                rotation, ashForearm.position, weight, AshReachFraction, true);
        }

        private void ResetAshFlick()
        {
            ashGestureLoop = ashEmittedLoop = -1;
            ashEmittedOnExit = false;
            AshFlickCount = 0;
            if (ashParticles != null)
                ashParticles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
