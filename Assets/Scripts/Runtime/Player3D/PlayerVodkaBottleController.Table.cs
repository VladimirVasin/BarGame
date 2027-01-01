using UnityEngine;

namespace BarPromenade
{
    // The inventory bottle still owns opening, one swallow, stow and interruption.
    // The left hand takes the glass while the right retains the same bottle.
    public sealed partial class PlayerVodkaBottleController
    {
        internal bool TableDrink { get; private set; }
        private Vector3 tableGlassBase;

        private void BeginTableDrink()
        {
            if (!hands.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical, exclusive: true)) return;
            leftCaptured = TableDrink = true;
            visual.DiningView.SetGlass();
            tableGlassBase = visual.DiningView.Glass.Root.position;
        }

        private void EndTableDrink()
        {
            if (!TableDrink) return;
            TableDrink = false;
            if (visual && visual.DiningView) visual.DiningView.ReturnGlass();
            if (leftCaptured && hands) hands.ReleaseGrip(this, true);
            leftCaptured = false;
        }

        private void PresentTableDrink(float t, ref Vector3 bottlePosition, ref Quaternion bottleRotation)
        {
            var table = visual.DiningView;
            if (!table || !table.Seated) { EndTableDrink(); return; }
            var glass = table.Glass;
            bool up = Phase == BottlePhase.Raising;
            bool down = Phase == BottlePhase.Lowering;
            float reach = up ? Smooth(.035f, .29f, t) : down ? 1 - Smooth(.65f, .96f, t) : 1;
            float lift = up ? Smooth(.66f, 1, t) : down ? 1 - Smooth(.01f, .67f, t) : 1;
            float tilt = Phase == BottlePhase.Sipping ? Smooth(.05f, .49f, t) * (1 - Smooth(.61f, .98f, t)) : 0;
            float fill = up ? Smooth(.31f, .5f, t) : down ? 0 : 1 - Smooth(.46f, .67f, t);
            var spin = Quaternion.AngleAxis(-54f * tilt - 12f * lift, transform.right);
            Vector3 lip = SipLipPosition;
            Vector3 at = Vector3.Lerp(tableGlassBase, lip - spin * glass.RimLocalPosition, lift);
            at += Vector3.up * (.36f * lift * (1 - lift));
            glass.Root.SetPositionAndRotation(at, spin);
            glass.Vessel.SetFillProgress(fill);
            var wrist = leftFrame.ResolveCylinderPose(glass.Vessel.GripWorldPosition, glass.Root.up, -transform.forward);
            LimbTwoBoneIk.Solve(leftUpper, leftLower, leftHand, wrist.position, wrist.rotation,
                leftUpper.position - transform.right * .24f - Vector3.up * .25f, reach, .995f, true);
            hands.SetOwnedGrip(this, true, reach);
            if (Phase == BottlePhase.Sipping) MouthContactError = Vector3.Distance(glass.Mouth.position, lip);
            if (down && t > .12f)
                visual.TrySetContextualFacialExpression(this, t < .65f ? PlayerFacialExpression.Grimace : PlayerFacialExpression.HalfBlink);

            float extend = up ? Smooth(0f, .25f, t) : down ? 1 - Smooth(.58f, 1f, t) : 1;
            float pour = up ? Smooth(.14f, .31f, t) * (1 - Smooth(.5f, .64f, t)) : 0;
            var park = table.Ashtray.position + new Vector3(.02f, .14f, -.32f);
            var pourRotation = Quaternion.AngleAxis(112f, Vector3.forward) * Quaternion.Euler(0, 90, 0);
            var parkRotation = Quaternion.Euler(0, 90, 0);
            var spout = glass.Vessel.PourTargetWorldPosition + Vector3.up * .108f;
            var goal = Quaternion.Slerp(parkRotation, pourRotation, pour);
            Vector3 grip = Vector3.Lerp(park, spout + pourRotation * (gripLocal - mouthLocal), pour);
            grip.y += .15f * 4f * pour * (1 - pour);
            bottleRotation = Quaternion.Slerp(bottleRotation, goal, extend);
            bottlePosition = Vector3.Lerp(bottlePosition, grip - goal * gripLocal, extend);
        }

        private void UpdateTableStream(float t)
        {
            var table = visual.DiningView;
            var stream = table.Pour;
            bool flowing = Phase == BottlePhase.Raising && t >= .31f && t < .5f;
            if (flowing != stream.gameObject.activeSelf) stream.gameObject.SetActive(flowing);
            if (flowing)
            {
                var spout = Bottle.Mouth.position;
                var flow = table.Glass.Vessel.PourTargetWorldPosition - Vector3.up * .018f - spout;
                stream.SetPositionAndRotation(spout, Quaternion.LookRotation(flow, Vector3.forward));
                stream.localScale = new Vector3(.008f, .008f, flow.magnitude);
            }
        }
    }
}
