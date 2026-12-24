using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // The hat occupies the reserved worker headwear slot. Only this instance
    // borrows the new meshes, leaving the catalogue and other assignments intact.
    internal sealed class LastRouteFerrymanPortrait
    {
        internal const string ModelPath = "City/LastRouteFerryman";
        internal static readonly Dictionary<string, Color> Dyes = new()
        {
            ["CLO_Hat_everydayCrown"] = new Color32(41,45,43,255),
            ["CLO_Hat_everydayPeak"] = new Color32(41,45,43,255),
            ["CLO_Hat_everydayBand"] = new Color32(87,65,46,255),
            ["CLO_FerrymanCoatBody"] = new Color32(48,54,55,255),
            ["CLO_FerrymanCoatFacing.L"] = new Color32(56,62,62,255),
            ["CLO_FerrymanCoatFacing.R"] = new Color32(56,62,62,255)
        };

        private readonly SkinnedMeshRenderer face;
        private readonly SpeechFaceAtlasPresenter.Sculpt speech;
        private readonly int blink, left, right, lift;
        private float clock, attention, gaze, headTurn;
        internal InteractionPromptView StopPrompt;
        internal LastRouteRideSpeechView RoadSpeech;

        internal LastRouteFerrymanPortrait(VillageResidentPresentation actor)
        {
            var donor = Resources.Load<GameObject>(ModelPath);
            if (!donor) throw new InvalidOperationException("Missing Ferryman portrait and oilskin.");
            face = CounterWorkerFittings.Fit(actor, donor, "CLO_FerrymanCoat");
            speech = new SpeechFaceAtlasPresenter.Sculpt(face);
            int Shape(string name) => CharacterJointDeformation.FindShape(face.sharedMesh, name);
            blink = Shape("Face.Blink");
            left = Shape("LookLeft");
            right = Shape("LookRight");
            lift = Shape("UnderBrim");
            if (blink < 0 || left < 0 || right < 0 || lift < 0)
                throw new InvalidOperationException("Incomplete Ferryman gaze.");
        }

        internal void Apply(LastRouteFerrymanPresentation driver, float step)
        {
            if (!face || step <= 0f) return;
            clock += step;
            bool waiting = driver.IsWaiting;
            var head = driver.Rig.HeadAnchor;
            var ear = WorldSoundListener.Active;
            Vector3 offset = waiting && ear ? ear.Ear - head.position : Vector3.zero;
            var forward = driver.transform.forward;
            float distance = Vector3.Dot(offset, forward);
            bool nearby = waiting && distance > .15f && offset.sqrMagnitude < 25f;
            if (!face.isVisible && !nearby && !driver.IsDriving && attention == 0f) return;

            var bubbles = driver.IsDriving ? (RoadSpeech ? RoadSpeech.Bubbles : null)
                : waiting && StopPrompt ? StopPrompt.SpokenBubbles : null;
            SpeechFaceSample sample = default;
            bool speaking = bubbles && bubbles.TryGetSpeechFaceSample(driver, out sample);
            var mouth = speaking
                ? SpeechFaceAnimation.Resolve(sample, SpeechFaceProfile.EastGuardSenior, clock).Mouth
                : SpeechMouthPose.Closed;
            // Keep the mouth in sync with the actual line. The driver never
            // borrows a speaker's emotional tics or a second playback clock.
            speech.Apply((int)mouth);

            // Eyes lead, then the chin comes up. Catch by feel, even when
            // someone approaches during the throw. Look past them afterwards.
            float target = nearby && (speaking || offset.sqrMagnitude < 13f) ? 1f : 0f;
            attention = Mathf.MoveTowards(attention, target, step * (target > 0f ? 2.7f : .78f));
            float angle = nearby ? Mathf.Atan2(Vector3.Dot(offset, driver.transform.right), distance) * Mathf.Rad2Deg : 0f;
            headTurn = Mathf.MoveTowards(headTurn, Mathf.Clamp(angle, -19f, 19f) * attention, 26f * step);
            float side = waiting ? Mathf.Clamp((angle - headTurn) / 22f, -1f, 1f) * attention
                : driver.IsDriving && speaking ? .52f : 0f;
            gaze = Mathf.MoveTowards(gaze, side, step * 6f);
            float reveal = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.34f, 1f, attention));
            if (waiting)
            {
                var pitch = Quaternion.AngleAxis(3.5f - 8f * reveal, driver.transform.right);
                head.rotation = Quaternion.AngleAxis(headTurn, Vector3.up) * pitch * head.rotation;
            }
            float pause = Mathf.Abs(Mathf.Repeat(clock, 7.41f) - 5.37f);
            float shut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.026f, .145f, pause));
            float open = 1f - shut;
            face.SetBlendShapeWeight(blink, 100f * shut);
            face.SetBlendShapeWeight(left, 100f * open * Mathf.Max(0f, -gaze));
            face.SetBlendShapeWeight(right, 100f * open * Mathf.Max(0f, gaze));
            face.SetBlendShapeWeight(lift, 75f * open * reveal);
        }
    }
}
