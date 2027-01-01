using UnityEngine;

namespace BarPromenade
{
    // Before PlayerCameraFollow. The capsule stays in the aisle, so keep
    // orbiting the visible sitter from the perch through the push to stand.
    [DefaultExecutionOrder(75)]
    internal sealed class HomeDiningSeatView : MonoBehaviour
    {
        private CityBenchSitInteraction seat;
        private PlayerCameraFollow follow;
        private Player3DCharacterPresentation hero;
        private Vector3 lastFocus;
        private bool guiding, focused, sofa;
        private float yaw, pitch, previousArc;
        internal Transform Ashtray { get; private set; }
        internal BarPatronDrinkProp Glass { get; private set; }
        internal Transform Pour { get; private set; }

        internal void SetGlass()
        {
            if (Glass == null)
            {
                Glass = BarPatronDrinkProp.Create(transform, BarPatronDrinkPropKind.ShotGlass,
                    BarDrinkPresentationCatalog.Get(DrinkId.Vodka));
                var stream = new GameObject("Pour into shot glass");
                Pour = stream.transform;
                Pour.SetParent(transform, false);
                stream.AddComponent<MeshFilter>().sharedMesh = HomeBrushingResources.Mesh("WaterStream");
                var renderer = stream.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = HomeBrushingResources.Water;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                stream.SetActive(false);
            }
            Glass.Root.gameObject.SetActive(true);
            ReturnGlass();
        }

        internal void ReturnGlass()
        {
            if (Glass == null || !Glass.Root) return;
            Glass.Root.SetPositionAndRotation(Ashtray.position + new Vector3(-.33f, -.024f, -.028f)
                - Glass.BaseLocalPosition, Quaternion.identity);
            Glass.Vessel.SetFillProgress(0f);
            Pour.gameObject.SetActive(false);
        }
        internal bool Active => isActiveAndEnabled && seat.OwnsActiveInteraction;
        internal bool Seated => Active && seat.IsSeated;

        internal void Initialize(Transform room, CityBenchSitInteraction target,
            Player3DCharacterPresentation sitter, PlayerCameraFollow view, bool sofa = false)
        {
            seat = target;
            follow = view;
            hero = sitter;
            this.sofa = sofa;
            if (!sofa)
            {
                hero.DiningView = this;
                Ashtray = room.Find("Home Table Ashtray");
            }
            seat.Controller.PhaseChanged += PhaseChanged;
        }

        private void PhaseChanged(PlayerAnimatedInteractionPhase phase)
        {
            if (phase == PlayerAnimatedInteractionPhase.Idle)
            {
                if (Glass != null && Glass.Root) Glass.Root.gameObject.SetActive(false);
                Release();
            }
            if (phase != PlayerAnimatedInteractionPhase.Entering || !seat.OwnsActiveInteraction ||
                !isActiveAndEnabled || !Available) return;
            // Prefer the ashtray side. Approaching from the other side keeps
            // the shorter arc instead of revolving all the way around him.
            float start = follow.WalkingYaw;
            float near = Mathf.DeltaAngle(start, sofa ? 5f : -66f);
            float far = Mathf.DeltaAngle(start, sofa ? 175f : 66f);
            yaw = Mathf.Abs(near) <= Mathf.Abs(far) + 12f ? near : far;
            pitch = (sofa ? 5f : 13f) - follow.TargetOrbitPitch;
            previousArc = 0f;
            guiding = true;
        }

        private bool Available => follow && follow.isActiveAndEnabled && !follow.FixedPoseActive &&
            !follow.PresentationSuspended && !follow.FreeAimActive && !follow.TargetLockActive &&
            !DebugFreeCamera.IsAnyActive && !SceneTransitionService.IsTransitioning;

        private void LateUpdate()
        {
            if (!seat || !seat.OwnsActiveInteraction || !hero || !Available)
            {
                Release();
                return;
            }
            var action = seat.Controller;
            if (action.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
            bool rising = action.Phase == PlayerAnimatedInteractionPhase.Exiting;
            float t = action.PhaseProgress;
            float amount = rising ? 1f - Ease(.44f, .96f, t) : seat.IsSeated ? 1f : Ease(.05f, .54f, t);
            if (amount > 0f)
            {
                // The hip is realigned after the camera pass. Use its authored
                // landing point so the pre-alignment clip cannot pull the lens
                // inside the torso. Keep the sweep sphere above the chair back.
                lastFocus = seat.Plan.ActionHipPosition + (sofa
                    ? new Vector3(.09f, .17f, 0f) : new Vector3(0f, .45f, .09f));
                follow.SetFocusOverride(lastFocus, amount);
                focused = true;
            }
            else ClearFocus();

            if (!guiding || !follow.OrbitInputEnabled || GameTimeScaleRuntime.IsPaused) return;
            // The first manual adjustment owns the rest of the shot,
            // including the rise. Never turn the player or hold the camera.
            if (follow.SampleOrbitInputDegrees(Time.unscaledDeltaTime).sqrMagnitude > .0001f)
            {
                guiding = false;
                return;
            }
            float arc = rising ? 1f - Ease(.05f, .82f, t) : seat.IsSeated ? 1f : Ease(.06f, .76f, t);
            follow.RotateYaw(yaw * (arc - previousArc));
            follow.RotatePitch(pitch * (arc - previousArc));
            previousArc = arc;
        }

        private static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void ClearFocus()
        {
            if (focused && follow && follow.FocusOverridePoint == lastFocus) follow.ClearFocusOverride();
            focused = false;
        }

        private void Release()
        {
            guiding = false;
            ClearFocus();
        }

        private void OnDisable() => Release();

        private void OnDestroy()
        {
            if (seat && seat.Controller) seat.Controller.PhaseChanged -= PhaseChanged;
            if (hero && hero.DiningView == this) hero.DiningView = null;
        }
    }
}
