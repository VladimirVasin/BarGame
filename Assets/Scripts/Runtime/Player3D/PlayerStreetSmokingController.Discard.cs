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
        private Transform discardTray;
        private Pose trayContact;
        internal Transform LastButt { get; private set; }
        internal bool LastButtLanded { get; private set; }

        private struct Butt
        {
            public Transform Prop;
            public Renderer Ember;
            public Vector3 Velocity;
            public float Age;
            public bool Landed;
            public Transform Tray;
            public Pose Release;
            public Vector3 Rest;
        }

        private void CaptureThrowStart()
        {
            throwWristStart = transform.InverseTransformPoint(wrist.position);
            throwWristRotation = Quaternion.Inverse(transform.rotation) * wrist.rotation;
            var dining = visual.DiningView;
            discardTray = dining && dining.Seated ? dining.Ashtray : null;
            if (discardTray)
            {
                // Work from the actual burning end, including a partly smoked
                // cigarette. Aim into the near half of the dish, over its lip.
                var tilt = Quaternion.FromToRotation(cigarette.up, transform.forward - transform.up * .78f);
                var end = discardTray.position - transform.forward * .032f + transform.up * .027f;
                trayContact = new Pose(end - tilt * (ash.position - wrist.position), tilt * wrist.rotation);
            }
            pack.SetActive(false);
            lighter.SetActive(false);
            visual.ReleaseContextualFacialExpression(this);
        }

        private void PresentThrow(float progress, bool allowEvents)
        {
            if (discardTray)
            {
                PresentTrayDiscard(progress, allowEvents);
                return;
            }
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

        private void PresentTrayDiscard(float t, bool advance)
        {
            float reach = Ease(0f, .48f, t);
            float withdraw = Ease(.56f, .98f, t);
            Vector3 start = transform.TransformPoint(throwWristStart);
            Vector3 hand = Vector3.Lerp(Vector3.Lerp(start, trayContact.position, reach), CarryPosition, withdraw);
            // Lift over the front edge in both directions.
            hand += transform.up * (.21f * 4f * (reach * (1f - reach) + withdraw * (1f - withdraw)));
            var rotation = Quaternion.Slerp(transform.rotation * throwWristRotation, trayContact.rotation, reach);
            LimbTwoBoneIk.Solve(upper, forearm, wrist, hand, Quaternion.Slerp(rotation, wrist.rotation, withdraw),
                upper.position + transform.right * .24f - transform.up * .28f, 1f - Ease(.78f, 1f, t), .995f, true);
            hands.SetOwnedGrip(this, false, 1f - Ease(.47f, ThrowRelease, t));
            if (released || !advance || t < ThrowRelease) return;
            int slot = nextButt;
            ReleaseButt(Vector3.zero);
            ref Butt butt = ref butts[slot];
            butt.Tray = discardTray;
            butt.Release = new Pose(butt.Prop.position, butt.Prop.rotation);
            // Four parallel tracks in the clear centre. The enamel dish is
            // decorative, so a physics cast would find the table below it.
            butt.Rest = discardTray.position + transform.right * ((slot - 1.5f) * .016f)
                - transform.forward * .037f - transform.up * .005f;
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

                if (butt.Tray)
                {
                    float fall = Mathf.Clamp01(butt.Age / .14f);
                    var flat = Quaternion.LookRotation(butt.Tray.up, butt.Tray.forward);
                    butt.Prop.SetPositionAndRotation(Vector3.Lerp(butt.Release.position, butt.Rest, fall * fall),
                        Quaternion.Slerp(butt.Release.rotation, flat, fall));
                    if (fall >= 1f) Extinguish(ref butt);
                    continue;
                }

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
                Extinguish(ref butt);
            }
        }

        private void Extinguish(ref Butt butt)
        {
            butt.Ember.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            RuntimePrimitiveFactory.SetColor(butt.Ember, HomeBalconySmokingInteraction.ColdEmberColor);
            butt.Landed = true;
            if (butt.Prop == LastButt) LastButtLanded = true;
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
