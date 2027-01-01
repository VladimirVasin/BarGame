using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        internal bool SeatedIdle { get; set; }
        internal HomeQuietMoments Quiet { get; set; }
        internal HomeDiningSeatView DiningView { get; set; }
        internal bool SeatHandFree(bool right) => hangoverHand && hangoverHand.isActiveAndEnabled &&
            SurfaceHandFree(right);

        // Called once on a fresh clip sample, after the pelvis has been aligned.
        // Do not accumulate offsets on LateUpdate or on a moving platform refresh.
        internal void ApplySeatPose(SeatedBalance motion, PlayerAnimatedInteractionPhase phase,
            float t, bool sideStool, float dose, bool planted)
        {
            if (!registry || !pelvisBone || !chestBone || !neckBone || !headBone || ragdollPoseActive) return;
            Transform frame = actorFacingTransform ? actorFacingTransform : transform;
            Vector3 right = frame.right, forward = frame.forward;
            bool loop = phase == PlayerAnimatedInteractionPhase.Looping;
            SeatedIdle = loop;
            bool rising = phase == PlayerAnimatedInteractionPhase.Exiting;
            if (Quiet && Quiet.Floor.OwnsActiveInteraction)
            {
                Quiet.PoseFloor(phase, t, leftFootBone, rightFootBone);
                return;
            }
            bool dining = motion.Support == SeatSupport.Chair && DiningView && DiningView.Active;
            float table = !dining ? 0f : loop ? 1f : rising ? 1f - Step(t, 0f, .21f) : Step(t, .76f, 1f);
            float carry = loop ? 1 : rising ? 1 - Step(t, 0, .16f) : 0;
            float bend = 0, yaw = 0, roll = 0, glance = 0;
            float pressure = 0;
            if (!loop)
            {
                if (motion.Support == SeatSupport.Passenger || t <= 0 && !rising || t >= 1) return;
                float push = rising ? Pulse(t, 0, .21f, .64f) : Pulse(t, .34f, .69f, .96f);
                float settle = rising ? Pulse(t, .48f, .71f, 1) : Pulse(t, .78f, .91f, 1);
                float turn = rising ? Pulse(t, .26f, .64f, 1) : Pulse(t, 0, .23f, .57f);
                // The side transfers already have a baked palm contact and a
                // leading gaze. Keep their loaded wrist fixed under the lean.
                float room = motion.Support switch
                {
                    SeatSupport.Chair or SeatSupport.Board or SeatSupport.Pew => .55f,
                    SeatSupport.Stool => .48f,
                    SeatSupport.Sofa => 1.18f,
                    _ => 1
                };
                bend = room * ((sideStool ? 0 : rising ? 14 : 9) + 6 * dose) * push;
                yaw = (sideStool ? 0 : 8 * room) * turn;
                roll = dose * room * (7 * turn - 10 * push + 6 * settle);
                glance = (sideStool ? 0 : 9 * turn) + (rising ? -6 : 8) * dose * settle;
                if (!sideStool && motion.Support != SeatSupport.Board)
                    pressure = rising ? Pulse(t, 0, .21f, .49f) : Pulse(t, .52f, .82f, 1);
            }

            Vector2 lean = (motion.Lean + motion.PassengerLean) * carry;
            float ebb = (1 - GameSessionState.DrinkingCourse.Fresh) * motion.Intensity;
            float fatigue = motion.Support == SeatSupport.Board ? 0 :
                (ebb * 3 + AlcoholMotion.Excess * 4) * motion.Weight * carry;
            if (Quiet) bend += HomeQuietMoments.Wear * (7f * carry + 6f * pressure);
            bend += fatigue - motion.Bump * carry * 4;
            float gesture = motion.Gesture * carry;
            float settleBack = motion.Support == SeatSupport.Sofa ? -5 : motion.Backed ? -1.2f : 0;
            bend += lean.y + carry * motion.Weight * (settleBack + .65f * motion.Breath);
            // After sliding across the chair, settle forward over the left
            // palm. Leave the far hand low and free for a bottle or a smoke.
            bend += 11f * table * (1f - motion.Slip);
            if (motion.GestureIndex == 4) bend += gesture * (sideStool ? 3 : 8);
            if (motion.GestureIndex == 0) bend -= gesture * 2;
            roll -= lean.x;
            yaw += motion.Look * .23f * carry;
            Vector3 l = leftHandBone.position, r = rightHandBone.position;
            Quaternion lr = leftHandBone.rotation, rr = rightHandBone.rotation;
            Vector3 le = leftForearmBone.position, re = rightForearmBone.position;
            Transform spine = registry.Anchors.Spine;
            Quaternion ribs = Quaternion.AngleAxis(roll, forward) * Quaternion.AngleAxis(bend, right) *
                Quaternion.AngleAxis(yaw, Vector3.up);
            if (spine && spine != chestBone) spine.rotation = Quaternion.Slerp(Quaternion.identity, ribs, .58f) * spine.rotation;
            chestBone.rotation = Quaternion.Slerp(Quaternion.identity, ribs, spine && spine != chestBone ? .42f : 1) * chestBone.rotation;
            Vector2 lag = motion.HeadLag * carry;
            Quaternion look = Quaternion.AngleAxis(glance + motion.Look * .77f * carry, Vector3.up) *
                Quaternion.AngleAxis(roll * -.18f - lag.x * .65f, forward) *
                Quaternion.AngleAxis(motion.Nod * carry + fatigue + lag.y * .65f - bend * .2f, right);
            neckBone.rotation = Quaternion.Slerp(Quaternion.identity, look, .52f) * neckBone.rotation;
            headBone.rotation = Quaternion.Slerp(Quaternion.identity, look, .48f) * headBone.rotation;

            if (sideStool && !loop && (carry <= 0 || motion.Weight <= 0))
            {
                if (dose > 0)
                {
                    LimbTwoBoneIk.Solve(leftUpperArmBone, leftForearmBone, leftHandBone, l, lr, le);
                    LimbTwoBoneIk.Solve(rightUpperArmBone, rightForearmBone, rightHandBone, r, rr, re);
                }
                return;
            }
            if (motion.Support == SeatSupport.Board) return;
            if (motion.Support == SeatSupport.Passenger)
            {
                // Keep the authored passenger grip unless inertia requires a brace.
                if (motion.PassengerLean.sqrMagnitude < 1 || !loop) return;
                gesture = 0;
            }
            float brace = Mathf.Max(motion.Brace, AlcoholMotion.Smooth(1, 7, motion.PassengerLean.magnitude)) * carry;
            if (gesture > 0 && motion.GestureIndex == 5 && motion.Support is SeatSupport.Bench or SeatSupport.Backed or SeatSupport.Sofa)
            {
                // Unload the heel before sliding the foot out. The other boot stays put.
                Vector3 ankle = leftFootBone.position + forward * (.086f * gesture) +
                    Vector3.up * (.028f * Mathf.Sin(gesture * Mathf.PI));
                LimbTwoBoneIk.Solve(leftThighBone, leftShinBone, leftFootBone, ankle,
                    leftFootBone.rotation, leftShinBone.position + forward * .16f);
            }
            if (!motion.Restrained && !planted && !sideStool && loop && motion.GestureIndex == 1)
                rightShinBone.rotation = Quaternion.AngleAxis(gesture * 5, right) * rightShinBone.rotation;
            Arm(false, l, lr, le);
            Arm(true, r, rr, re);

            void Arm(bool positive, Vector3 wrist, Quaternion rotation, Vector3 elbow)
            {
                if (!SeatHandFree(positive)) return;
                Vector3 outwards = positive ? right : -right;
                Transform upper = positive ? rightUpperArmBone : leftUpperArmBone;
                Transform lower = positive ? rightForearmBone : leftForearmBone;
                Transform hand = positive ? rightHandBone : leftHandBone;
                Transform knee = positive ? rightShinBone : leftShinBone;
                float reach = (positive == (lean.x > 0) || Mathf.Abs(lean.y) > Mathf.Abs(lean.x)) ? brace : 0;
                float rest = Mathf.Max(pressure, motion.GestureIndex == 4 ? gesture : 0);
                float count = sideStool && positive && loop ? motion.Counting * (1 - brace) : 0;
                if (count > 0) hangoverHand.SurfaceCurl(false, .78f * count);
                float contact = Mathf.Max(reach, Mathf.Max(rest, count * .76f));
                Vector3 point = Vector3.Lerp(pelvisBone.position, knee.position, .72f) + Vector3.up * .112f;
                Vector3 normal = Vector3.down, fingers = forward;
                if (table > 0 && positive)
                {
                    // Replace the chess loop's reach over the board. A free
                    // hand can still come up from the knee for a gesture.
                    contact = Mathf.Max(contact, table);
                }
                else if (table > 0)
                {
                    point = HomeDiningSeatPlan.SeatTopCenter + forward * .607f - right * .181f;
                    point.y = HomeInteriorWorldBuilder.TableDressingSurfaceHeight;
                    fingers = forward + right * .31f;
                    contact = table * (1f - Step(motion.Slip, .02f, .42f));
                }
                if (sideStool)
                {
                    // A 38 cm gap from the stool axis to the worktop edge.
                    point = pelvisBone.position + outwards * .246f + forward * .435f + Vector3.up * .095f;
                    contact *= 1 - Step(motion.Slip, .22f, .76f);
                }
                else if (reach > 0 && motion.Support is SeatSupport.Bench or SeatSupport.Backed or SeatSupport.Pew or SeatSupport.Sofa)
                {
                    point = Vector3.Lerp(point, pelvisBone.position + outwards * .31f + forward * .045f -
                        Vector3.up * CityBenchSitPlan.SeatClearance, reach);
                }
                if (positive && motion.GestureIndex == 2 && gesture > .001f)
                {
                    Vector3 mouth = registry.Anchors.Mouth.position + right * .047f + forward * .038f +
                        Vector3.up * (.018f * motion.Breath);
                    float blend = dining ? gesture : 1f;
                    point = Vector3.Lerp(point, mouth, blend);
                    normal = Vector3.Slerp(normal, -forward, blend);
                    fingers = Vector3.Slerp(fingers, Vector3.up - right * .5f, blend);
                    if (!dining) contact = gesture;
                }
                else if (!dining && motion.GestureIndex == 6 && gesture > .001f)
                {
                    point = pelvisBone.position + forward * .17f + outwards * .145f +
                        Vector3.up * (.18f + .025f * motion.Breath);
                    normal = -forward;
                    fingers = Vector3.down;
                    contact = gesture;
                }
                if (dining && !positive) hangoverHand.SurfaceCurl(true, 0f);
                else if (motion.GestureIndex is 2 or 6 or 1)
                    hangoverHand.SurfaceCurl(!positive, gesture * (.28f + .13f * motion.Breath));
                if (contact > .0001f)
                {
                    var anatomy = hangoverHand.GetAnatomicalFrame(!positive);
                    Quaternion palm = anatomy.ResolveHandRotation(normal, fingers);
                    Vector3 target = anatomy.ResolveHandPosition(point - normal * hangoverHand.PalmThickness(!positive), palm);
                    float arc = 4 * contact * (1 - contact);
                    wrist = Vector3.Lerp(wrist, target, contact) + arc * (.08f * outwards + .115f * Vector3.up + .05f * forward);
                    rotation = Quaternion.Slerp(rotation, palm, contact);
                    elbow = Vector3.Lerp(elbow, upper.position + outwards * .24f + forward * .12f - Vector3.up * .35f, contact);
                }
                else if (!loop && !sideStool) return;
                LimbTwoBoneIk.Solve(upper, lower, hand, wrist, rotation, elbow);
            }

            static float Step(float v, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));
            static float Pulse(float v, float a, float b, float c) => Step(v, a, b) * (1 - Step(v, b, c));
        }
    }
}
