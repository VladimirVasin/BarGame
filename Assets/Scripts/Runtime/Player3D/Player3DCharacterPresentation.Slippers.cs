using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private HomeSlippers slippers;

        internal void EnsureWornSlippers()
        {
            if (slippers != null) return;
            var pair = HomeViewingCorner.CreateWornSlippers(actorFacingTransform);
            RegisterAccessoryRenderers(pair.GetComponentsInChildren<Renderer>(true));
            slippers = new HomeSlippers(this, pair, null);
            slippers.Present();
        }

        internal void BindHomeSlippers(HomeApartmentDressing room, HomeBedInteraction bed)
        {
            slippers = new HomeSlippers(this, room.transform, bed.Plan.SeatHipPosition);
            slippers.Present();
        }

        // Only the apartment pair can return to its place beside the bed.
        // Both pairs follow the same ankle axes during gait.
        private sealed class HomeSlippers
        {
            private readonly Player3DCharacterPresentation hero;
            private readonly Slipper left, right;

            private readonly GameObject wornPair;

            public HomeSlippers(Player3DCharacterPresentation hero, Transform room, Vector3? bed)
            {
                this.hero = hero;
                if (!bed.HasValue) wornPair = room.gameObject;
                Vector3 seat = bed.GetValueOrDefault();
                foreach (var foot in hero.bootDeformation.Bindings)
                {
                    if (foot.Side == FootSide.Left)
                        left = new Slipper(room.Find("LeftSlipper"), foot, hero.leftThighBone, seat, true);
                    else
                        right = new Slipper(room.Find("RightSlipper"), foot, hero.rightThighBone, seat, false);
                }
            }

            public bool Worn { get; private set; }
            private bool Available => hero.pocketWardrobe && hero.pocketWardrobe.SlippersSelected &&
                !hero.pocketWardrobe.HasAppearanceLease &&
                hero.pocketWardrobe.GetEquippedItem("boots") == null;

            public void GuideFeet(string clip, float t)
            {
                if (wornPair || clip is not ("BedExit" or "BedEnter")) return;
                bool rising = clip == "BedExit";
                bool dressing = Available;
                right.Guide(rising, t, dressing);
                left.Guide(rising, t, dressing);
            }

            public void RestoreLegs()
            {
                left.Restore();
                right.Restore();
            }

            public void Present()
            {
                bool available = Available;
                if (wornPair)
                {
                    if (wornPair.activeSelf != available) wornPair.SetActive(available);
                    Worn = available;
                    if (available)
                    {
                        left.FollowFoot();
                        right.FollowFoot();
                    }
                    return;
                }
                string clip = hero.ActiveClipName;
                float t = hero.activeClipNormalizedTime;
                bool leftOn = left.Place(available, clip, t);
                bool rightOn = right.Place(available, clip, t);
                Worn = leftOn && rightOn;
            }
        }

        private sealed class Slipper
        {
            private readonly Transform sole, foot, shin, thigh;
            private readonly Vector3 dock, seatedHeel;
            private readonly Quaternion flat, restAxes;
            private readonly float contact, side;
            private Quaternion hipPose, kneePose, anklePose;
            private bool guided;
            private static readonly Vector3 SoleOffset = new Vector3(0f, -.116f, .070f);

            public Slipper(Transform sole, PlayerBootDeformation.FootBinding binding,
                Transform thigh, Vector3 seat, bool left)
            {
                this.sole = sole;
                this.thigh = thigh;
                foot = binding.Foot;
                shin = binding.Shin;
                restAxes = Quaternion.LookRotation(binding.FootForwardLocal, binding.FootUpLocal);
                flat = Quaternion.Euler(0, left ? 85f : 97f, 0);
                side = left ? 1f : -1f;
                seatedHeel = new Vector3(seat.x + HomeBedInteractionPlan.DoorSideSeatInset - .105f,
                    HomeInteriorWorldBuilder.BedMattressSurfaceHeight + .105f, seat.z + side * .122f);
                dock = new Vector3(seat.x + (left ? .50f : .53f), .002f,
                    seat.z + side * .13f);
                contact = left ? .858f : .737f;
            }

            private void ReachEdge(float t, float weight, Vector3 heelEntry, Vector3 kneeAtFloor)
            {
                // Anchor in sofa space so the waiting heel doesn't ride the pelvis.
                // Unweight, clear the cushion lip, then let the shin hang a little.
                float reach = Mathf.SmoothStep(0f, 1f, side < 0f
                    ? Mathf.InverseLerp(.31f, .407f, t) : Mathf.InverseLerp(.439f, .543f, t));
                float lift = 4f * reach * (1f - reach);
                Vector3 ankle = seatedHeel + new Vector3(
                    (side < 0f ? .365f : .446f) * reach,
                    .056f * lift - .075f * reach * reach,
                    side * (.048f * lift + .026f * reach));
                // Continue directly from the extended leg. Draw the toes behind
                // the strap before the heel arrives. The other leg waits its turn.
                float descent = Mathf.InverseLerp(contact - .159f, contact - .061f, t);
                float drop = Mathf.SmoothStep(0f, 1f, descent);
                float height = Mathf.Lerp(ankle.y, heelEntry.y, drop);
                ankle = Vector3.Lerp(ankle, heelEntry, Mathf.SmoothStep(0f, 1f, descent / .82f));
                ankle.y = height;
                float toeAngle = (-22f + 13f * reach - 9f * lift) * (1f - drop);
                Vector3 knee = thigh.position + new Vector3(.18f, .4f, side * (.07f + .05f * lift));
                GuideAnkle(ankle, flat * Quaternion.AngleAxis(toeAngle, Vector3.right),
                    Vector3.Lerp(knee, kneeAtFloor, drop), weight);
            }

            public void Guide(bool rising, float t, bool dressing)
            {
                if (!rising && !dressing) return;
                Vector3 knee = thigh.position + flat * Vector3.forward * .48f;
                Vector3 seated = dock - flat * SoleOffset;
                Vector3 entry = seated + flat * new Vector3(0, .013f, -.151f);
                if (rising && t < contact - .061f)
                {
                    // Both palm pushes also play when no slippers are selected.
                    float weight = dressing ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.255f, .307f, t))
                        : WakeGesture(t, .255f, .307f, .55f, .625f);
                    if (weight > 0f) ReachEdge(t, weight, entry, knee);
                    return;
                }
                if (!dressing) return;
                // First clear the rear lip, then slide the toes horizontally
                // under the strap. Keep the heel down through the seated pause.
                float blend = rising
                    ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.927f, .995f, t))
                    : WakeGesture(t, .075f, .215f, .238f, .277f);
                if (blend <= 0f) return;
                float back = rising ? 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(contact - .055f, contact, t))
                    : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.223f, .26f, t));
                GuideAnkle(Vector3.Lerp(seated, entry, back), flat, knee, blend);
            }

            private void GuideAnkle(Vector3 ankle, Quaternion rotation, Vector3 knee, float weight)
            {
                hipPose = thigh.localRotation;
                kneePose = shin.localRotation;
                anklePose = foot.localRotation;
                guided = true;
                LimbTwoBoneIk.Solve(thigh, shin, foot, ankle, rotation * Quaternion.Inverse(restAxes),
                    knee, weight, .999f, true);
            }

            public void Restore()
            {
                if (!guided) return;
                thigh.localRotation = hipPose;
                shin.localRotation = kneePose;
                foot.localRotation = anklePose;
                guided = false;
            }

            public void FollowFoot()
            {
                Quaternion rotation = foot.rotation * restAxes;
                sole.SetPositionAndRotation(foot.position + rotation * SoleOffset, rotation);
            }

            public bool Place(bool available, string clip, float t)
            {
                float worn = !available ? 0f : clip switch
                {
                    "BedSleepLoop" => 0f,
                    "BedEnter" => 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.19f, .224f, t)),
                    "BedExit" => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(contact - .012f, contact + .018f, t)),
                    _ => 1f
                };
                Quaternion rotation = foot.rotation * restAxes;
                Vector3 position = foot.position + rotation * SoleOffset;
                position.y = Mathf.Max(-.011f, position.y);
                sole.SetPositionAndRotation(Vector3.Lerp(dock, position, worn), Quaternion.Slerp(flat, rotation, worn));
                return worn >= 1f;
            }
        }
    }
}
