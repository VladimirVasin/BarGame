using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        private Pose bedroomPose;
        private float bedroomLens;
        private const int BodyLayer = 26;
        private const int BodyMask = 1 << BodyLayer;
        private Renderer ceiling;
        private bool ceilingWasHidden, passingCeiling, atBedside;

        private void EnterBedroomShaft()
        {
            // The lined mouth meets the real apartment ceiling. While the eye
            // is inside the shaft, its walls mask everything outside that opening.
            ceiling = home.Room.Find("Home Ceiling").GetComponent<Renderer>();
            ceilingWasHidden = ceiling.forceRenderingOff;
            ceiling.forceRenderingOff = true;
            passingCeiling = true;
            camera.cullingMask = (originalMask & ~BodyMask) | DreamMask;
        }

        private void RestoreCeiling()
        {
            if (!passingCeiling) return;
            if (ceiling) ceiling.forceRenderingOff = ceilingWasHidden;
            passingCeiling = false;
        }

        private void UpdateBedroomView(float remaining)
        {
            Vector3 face = anchors.Head.position + Vector3.up*.07f;
            Vector3 foot = home.Room.TransformDirection(home.BedInteractionPlan.HeadToFootAxis);
            Vector3 closeFocus = Vector3.Lerp(face,anchors.RightGrip.position,.40f);
            Vector3 wideFocus = Vector3.Lerp(anchors.Pelvis.position,face,.32f)+Vector3.up*.42f;
            Vector3 side = home.Room.right;
            float recognize = 1-Ramp(remaining,73,160);
            float land = 1-Ramp(remaining,0,21);
            Vector3 eye = Vector3.Lerp(wideFocus + side*3.35f + Vector3.up*1.26f + foot*1.31f,
                closeFocus + side*2.72f + Vector3.up*.94f + foot*.68f,recognize);
            eye = Vector3.Lerp(eye,closeFocus + side*.84f + Vector3.up*.73f + foot*.17f,land);
            // Leave space above the pillow for the incoming silhouette. The mattress
            // stays horizontal in the bedside shot while the sleeve meets the sleeper.
            ContactFocus = Vector3.Lerp(wideFocus,closeFocus+Vector3.up*(.60f*(1-land)),recognize);
            Vector3 up = Vector3.Slerp(Vector3.up,-foot,.32f*land);
            bedroomPose = new Pose(eye,Quaternion.LookRotation(ContactFocus-eye,up));
            bedroomLens = Mathf.Lerp(Mathf.Lerp(68,61,recognize),ContactFov,land);
        }
    }
}
