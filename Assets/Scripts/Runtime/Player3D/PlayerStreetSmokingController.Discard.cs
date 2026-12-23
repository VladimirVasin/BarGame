using UnityEngine;

namespace BarPromenade
{
    public sealed partial class PlayerStreetSmokingController
    {
        private const int MaximumButts = 4;
        private const float GroundLifetime = 35f;
        private const float GroundClearance = .005f;
        private readonly Butt[] butts = new Butt[MaximumButts];
        private readonly RaycastHit[] buttHits = new RaycastHit[8];
        private int nextButt;
        internal Transform LastButt { get; private set; }
        internal bool LastButtLanded { get; private set; }

        private struct Butt
        {
            public Transform Prop;
            public Renderer Ember;
            public Vector3 Velocity;
            public float Age;
            public bool Landed;
        }

        private void CaptureThrowStart()
        {
            throwWristStart = transform.InverseTransformPoint(wrist.position);
            throwWristRotation = Quaternion.Inverse(transform.rotation) * wrist.rotation;
            pack.SetActive(false);
            lighter.SetActive(false);
            visual.ReleaseContextualFacialExpression(this);
        }

        private void PresentThrow(float progress, bool allowEvents)
        {
            Vector3 start = transform.TransformPoint(throwWristStart);
            Vector3 up = transform.up;
            Vector3 right = transform.right;
            Vector3 forward = transform.forward;
            Vector3 windup = CarryPosition + up * .10f + forward * .055f;
            Vector3 flick = CarryPosition + right * .14f + up * .06f + forward * .12f;
            Vector3 position = progress < .30f
                ? Vector3.Lerp(start, windup, Ease(0f, .30f, progress))
                : Vector3.Lerp(windup, flick, Ease(.30f, ThrowRelease, progress));
            position = Vector3.Lerp(position, CarryPosition, Ease(.64f, 1f, progress));
            Quaternion rotation = Quaternion.AngleAxis(-32f * Window(progress, .28f, ThrowRelease, .69f, 1f), forward) *
                transform.rotation * throwWristRotation;
            LimbTwoBoneIk.Solve(upper, forearm, wrist, position, rotation,
                upper.position + right * .22f - up * .24f, 1f - Ease(.72f, 1f, progress), .995f, true);
            hands.SetOwnedGrip(this, false, 1f - Ease(.44f, ThrowRelease, progress));
            if (!released && allowEvents && progress >= ThrowRelease)
                ReleaseButt(right * 1.15f + forward * .85f + up * .36f);
        }

        internal void DropForFall()
        {
            // Before ignition the pack still owns the cigarette. Charge only
            // one that actually left the pack and is now being lost.
            if (cigarette != null && !released && cigarette.gameObject.activeSelf &&
                (lit || progress >= .41f && GameSessionState.TryLightCigarette(generation)))
                ReleaseButt(Vector3.zero);
            Finish();
        }

        private void ReleaseButt(Vector3 impulse)
        {
            released = true;
            cigarette.SetParent(null, true);
            cigarette.name = "Discarded Street Cigarette";
            ref Butt butt = ref butts[nextButt];
            if (butt.Prop != null) Destroy(butt.Prop.gameObject);
            butt = new Butt
            {
                Prop = cigarette,
                Ember = emberRenderer,
                Velocity = player.Motor.PlanarVelocity + impulse
            };
            nextButt = (nextButt + 1) % butts.Length;
            LastButt = cigarette;
            LastButtLanded = false;
            cigarette = null;
            DiscardCount++;
        }

        private void TickButts(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            for (int i = 0; i < butts.Length; i++)
            {
                ref Butt butt = ref butts[i];
                if (butt.Prop == null) continue;
                butt.Age += deltaTime;
                if (butt.Age >= GroundLifetime)
                {
                    Destroy(butt.Prop.gameObject);
                    butt = default;
                    continue;
                }
                if (butt.Landed) continue;

                float step = Mathf.Min(.05f, deltaTime);
                butt.Velocity += Physics.gravity * step;
                Vector3 displacement = butt.Velocity * step;
                float travel = displacement.magnitude;
                if (travel < .00001f) continue;
                Vector3 direction = displacement / travel;
                if (!TryHitSurface(butt.Prop.position, direction, travel, out RaycastHit hit))
                {
                    butt.Prop.Rotate(new Vector3(175f, 60f, 470f) * step);
                    butt.Prop.position += displacement;
                    continue;
                }

                if (Vector3.Dot(hit.normal, Vector3.up) < .45f)
                {
                    butt.Velocity = Vector3.ProjectOnPlane(butt.Velocity, hit.normal) * .65f;
                    butt.Prop.position = hit.point + hit.normal * GroundClearance;
                    continue;
                }

                Vector3 axis = Vector3.ProjectOnPlane(butt.Prop.up, hit.normal);
                if (axis.sqrMagnitude < .001f) axis = Vector3.ProjectOnPlane(transform.forward, hit.normal);
                butt.Prop.SetPositionAndRotation(hit.point + hit.normal * GroundClearance,
                    Quaternion.LookRotation(hit.normal, axis));
                butt.Ember.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
                RuntimePrimitiveFactory.SetColor(butt.Ember, HomeBalconySmokingInteraction.ColdEmberColor);
                butt.Landed = true;
                if (butt.Prop == LastButt) LastButtLanded = true;
            }
        }

        private bool TryHitSurface(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, buttHits, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = buttHits;
            if (count == buttHits.Length)
            {
                hits = Physics.RaycastAll(origin, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            closest = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= nearest || hit.collider is CharacterController ||
                    hit.collider.attachedRigidbody != null || hit.collider.transform.IsChildOf(transform)) continue;
                nearest = hit.distance;
                closest = hit;
            }
            return nearest < float.PositiveInfinity;
        }

        private void ClearButts()
        {
            for (int i = 0; i < butts.Length; i++)
            {
                if (butts[i].Prop != null) Destroy(butts[i].Prop.gameObject);
                butts[i] = default;
            }
            LastButt = null;
            LastButtLanded = false;
        }
    }
}
