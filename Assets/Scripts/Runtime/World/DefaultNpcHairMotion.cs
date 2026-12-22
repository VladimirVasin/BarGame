using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Secondary motion of the free ends only. The neck and chest skin always carries the length.</summary>
    [DefaultExecutionOrder(415), DisallowMultipleComponent]
    public sealed class DefaultNpcHairMotion : MonoBehaviour
    {
        [Serializable]
        private struct Length
        {
            public SkinnedMeshRenderer Skin;
            public int Left, Right, Lift;

            public void Set(Vector2 motion)
            {
                Skin.SetBlendShapeWeight(Left, Mathf.Max(0f, -motion.x) * 100f);
                Skin.SetBlendShapeWeight(Right, Mathf.Max(0f, motion.x) * 100f);
                Skin.SetBlendShapeWeight(Lift, motion.y * 100f);
            }
        }

        [SerializeField] private Transform head, leftArm, rightArm;
        [SerializeField] private Vector3 nape;
        [SerializeField] private Length[] lengths = Array.Empty<Length>();
        private Camera observer;
        private NpcWardrobe wardrobe;
        private CityGameRoot city;
        private AlpineVillageRoot village;
        private MountainRoadRoot road;
        private int active = -1;
        private Vector3 lastAnchor;
        private Vector2 motion, speed, trailing;
        private float nextCheck;

        public void Configure(Transform joint, Transform left, Transform right, params SkinnedMeshRenderer[] skins)
        {
            head = joint;
            leftArm = left;
            rightArm = right;
            Vector3 back = Vector3.Cross(transform.up, right.position - left.position).normalized;
            nape = head.InverseTransformDirection(back * .13f);
            lengths = new Length[skins.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                int Channel(string name)
                {
                    int channel = CharacterJointDeformation.FindShape(skins[i].sharedMesh, name);
                    if (channel < 0) throw new InvalidOperationException(skins[i].name + " lacks " + name);
                    return channel;
                }
                lengths[i] = new Length { Skin = skins[i], Left = Channel("HairFlowLeft"),
                    Right = Channel("HairFlowRight"), Lift = Channel("HairFlowLift") };
                // Imported morph frame weights must not become the prefab's rest pose.
                lengths[i].Set(Vector2.zero);
            }
        }

        private void OnEnable()
        {
            foreach (var length in lengths) length.Set(Vector2.zero);
            wardrobe = GetComponent<NpcWardrobe>();
            city = GetComponentInParent<CityGameRoot>();
            village = GetComponentInParent<AlpineVillageRoot>();
            road = GetComponentInParent<MountainRoadRoot>();
            nextCheck = 0f;
        }

        private void Clear()
        {
            if (active >= 0 && lengths[active].Skin) lengths[active].Set(Vector2.zero);
            active = -1;
            motion = speed = trailing = Vector2.zero;
        }

        private void OnDisable() => Clear();

        private void LateUpdate()
        {
            if (!head || Time.time < nextCheck || GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning)
                return;
            if (!observer || !observer.isActiveAndEnabled) observer = Camera.main;
            float distance = observer ? Vector3.Distance(observer.transform.position, head.position) : float.MaxValue;
            int index = distance < 16f ? ActiveLength(true) : -1;
            if (index < 0)
            {
                if (active >= 0) Clear();
                nextCheck = Time.time + .2f;
                return;
            }

            WindSample wind = default;
            if (city && city.Weather != null) wind = city.Weather.CurrentGust;
            else if (village && village.Weather != null) wind = village.Weather.CurrentWind;
            else if (road && road.Weather != null) wind = road.Weather.CurrentWind;
            ApplyMotion(Time.deltaTime, distance, wind, index);
        }

        private int ActiveLength(bool requireVisible)
        {
            for (int i = 0; i < lengths.Length; i++)
            {
                SkinnedMeshRenderer skin = lengths[i].Skin;
                if (skin.enabled && skin.gameObject.activeInHierarchy &&
                    (!requireVisible || skin.isVisible || wardrobe && wardrobe.StreetVisible)) return i;
            }
            return -1;
        }

        internal void ApplyMotion(float dt, float distance, WindSample wind) =>
            ApplyMotion(dt, distance, wind, distance < 16f ? ActiveLength(false) : -1);

        private void ApplyMotion(float dt, float distance, WindSample wind, int index)
        {
            // Sample off the head axis so turning in place also gives the ends momentum.
            Vector3 anchor = head.position + head.TransformDirection(nape);
            Vector3 delta = anchor - lastAnchor;
            lastAnchor = anchor;
            if (index != active || dt > .2f || delta.sqrMagnitude > .25f)
            {
                Clear();
                active = index;
                if (active >= 0) lengths[active].Set(Vector2.zero);
                return;
            }
            if (index < 0 || dt <= 0f) return;
            // The wrapper can face away from the imported body. Positive
            // Blender X points to the wearer's left on both catalog rigs.
            Vector3 air = wind.Velocity(1.25f) - delta / dt;
            Vector3 up = transform.up;
            Vector3 left = Vector3.ProjectOnPlane(leftArm.position - rightArm.position, up).normalized;
            Vector3 back = Vector3.Cross(left, up);
            Vector2 target = new Vector2(Vector3.Dot(air, left) * .59f,
                Mathf.Max(0f, .32f * Vector3.Dot(air, back) - .2f * Vector3.Dot(air, up)));
            target = Vector2.ClampMagnitude(target, 1f);
            motion = Vector2.SmoothDamp(motion, target, ref speed, .14f, 8f, dt);
            trailing = Vector2.Lerp(trailing, motion, 1f - Mathf.Exp(-16f * dt));
            lengths[index].Set(Vector2.Lerp(motion, trailing, .42f) * Mathf.InverseLerp(16f, 10f, distance));
        }
    }
}
