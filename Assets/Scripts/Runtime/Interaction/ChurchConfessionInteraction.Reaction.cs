using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class ChurchConfessionInteraction
    {
        private Transform leftEye, rightEye, mouth, chest;
        private NpcHandPose fingers;
        private AnatomicalHandFrame handFrame;
        private Vector3 indexPad;
        private AudioSource sob;
        private Renderer skin;
        private Material tear;
        private readonly List<Material> layers = new(2);
        private MaterialPropertyBlock water;
        private static readonly int Tear = Shader.PropertyToID("_Tear");
        private int filmSlot = -1;
        private PlayerFacialExpression expression;
        private float seatedSeconds, nextSob;
        internal float WipeTime { get; private set; } = -1f;
        private bool Wiping => WipeTime >= 0f;
        private Vector3 Eyes => (leftEye.position + rightEye.position) * .5f;

        private void BindReaction(Player3DAssetRegistry rig)
        {
            leftEye = head.Find("face.eye.L");
            rightEye = head.Find("face.eye.R");
            mouth = rig.Anchors.Mouth;
            chest = rig.Anchors.Chest;
            if (!leftEye || !rightEye || !mouth || !chest || !rig.TryGetComponent(out fingers))
                throw new System.InvalidOperationException("Missing Hero V2 prayer contacts.");

            skin = rig.FaceAtlas.Renderer;
            tear = Resources.Load<Material>("Church/ConfessionTear");
            if (!skin || !tear) throw new System.InvalidOperationException("Missing tear surface.");
            water = new MaterialPropertyBlock();
            var breath = new GameObject("Caught breath");
            breath.transform.SetParent(mouth, false);
            sob = breath.AddComponent<AudioSource>();
            sob.playOnAwake = false;
            sob.bypassReverbZones = true;
            sob.spatialBlend = .15f;
            sob.dopplerLevel = 0f;
            sob.volume = .29f;
            GameAudioMixer.Route(sob, GameAudioGroup.SfxWorld);
            sob.clip = Resources.Load<AudioClip>("Audio/ChurchSob");
        }

        // The visit clock survives dialogue cuts, but stops with the world.
        internal const float FirstSobSeconds = 24f;
        internal static float SobInterval(float seconds) => Mathf.Lerp(38f, 16f, Ease(FirstSobSeconds, 100f, seconds));

        private void AdvanceReaction(float delta)
        {
            seatedSeconds += delta;
            if (!Wiping)
            {
                if (seatedSeconds < nextSob || (!Choosing && shot != Shot.Waiting)) return;
                nextSob = seatedSeconds + SobInterval(seatedSeconds) + .85f * Mathf.Sin(seatedSeconds * .73f);
                if (!fingers.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical, exclusive: true)) return;
                handFrame = fingers.GetAnatomicalFrame(true);
                indexPad = fingers.ExtendedIndexPad(true);
                BeginTear();
                WipeTime = 0f;
                sob.pitch = 1f + .053f * Mathf.Sin(seatedSeconds * 1.36f);
                sob.Play();
            }
            WipeTime += delta;
            if (WipeTime >= 3.32f) StopReaction();
        }

        private void StopReaction()
        {
            if (!Wiping) return;
            WipeTime = -1f;
            EndTear();
            if (sob) sob.Stop();
            if (fingers) fingers.ReleaseGrip(this, true);
            if (hero) hero.ReleaseContextualFacialExpression(this);
            expression = PlayerFacialExpression.Neutral;
        }

        // Draw once more on the same skinned face for the wet film. No
        // duplicated bones, baked meshes or edits to the shared face material.
        private void BeginTear()
        {
            var light = church.Service.Cast.GrilleLight;
            water.SetVector("_SpillPosition", light.transform.position);
            water.SetColor("_SpillColor", light.color.linear * (light.intensity * 9f));
            skin.GetSharedMaterials(layers);
            filmSlot = layers.Count;
            layers.Add(tear);
            skin.SetSharedMaterials(layers);
        }

        private void SampleTear(float t)
        {
            if (filmSlot < 0) return;
            if (t >= 1.94f)
            {
                EndTear();
                return;
            }

            float slide = Ease(.35f, 1.47f, t);
            float wipe = Ease(1.61f, 1.94f, t);
            float size = Ease(.07f, .52f, t) * (1f - wipe);
            water.SetVector(Tear, new Vector4(slide * slide, size, wipe, 0f));
            skin.SetPropertyBlock(water, filmSlot);
        }

        private void EndTear()
        {
            if (skin && filmSlot >= 0)
            {
                skin.GetSharedMaterials(layers);
                if (layers.Count > filmSlot && layers[filmSlot] == tear)
                {
                    skin.SetPropertyBlock(null, filmSlot);
                    layers.RemoveAt(filmSlot);
                    skin.SetSharedMaterials(layers);
                }
            }
            filmSlot = -1;
        }

        // Sample over the current kneeling clip. The two catches match ChurchSob.
        private void FrameReaction(ref Vector3 eye, ref Vector3 focus, ref float fov, ref float roll)
        {
            float t = WipeTime;
            var face = t < .31f ? PlayerFacialExpression.Grimace :
                t < 2.28f ? PlayerFacialExpression.ClosedBlink : PlayerFacialExpression.HalfBlink;
            if (expression != face && hero.TrySetContextualFacialExpression(this, face)) expression = face;
            float hitch = Ease(.02f, .19f, t) - Ease(.19f, .35f, t)
                + .82f * (Ease(.35f, .51f, t) - Ease(.51f, .78f, t));
            float bow = Ease(.12f, .94f, t) - Ease(2.06f, 3.26f, t);
            chest.rotation = Quaternion.AngleAxis(1.9f * hitch, Vector3.right) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(-6f * bow - 2.2f * hitch, Vector3.right) * head.rotation;

            SampleTear(t);
            float reach = Ease(.92f, 1.61f, t) - Ease(2.19f, 2.98f, t);
            if (reach > 0f)
            {
                // The eyes are sockets out in front of the painted eyelids.
                // Offset the straight index target for the shortened, curled
                // fingertip. Brush outward just under the lower lid with the
                // pad, thumb above the little finger and palm against the cheek.
                Vector3 outward = (leftEye.position - rightEye.position).normalized;
                Vector3 front = mouth.up;
                Vector3 up = Vector3.ProjectOnPlane(Eyes - mouth.position, front).normalized;
                float sweep = Ease(1.61f, 2.19f, t);
                Vector3 contact = leftEye.position + outward * (-.016f + .028f * sweep)
                    - up * (.017f - .004f * sweep) + front * (.006f - .012f * sweep + .10f * (1f - reach));
                // Keep the thumb uppermost even as the head bows. The fingers
                // run across the cheek and the elbow comes out with the wrist.
                Vector3 across = Vector3.ProjectOnPlane(-outward - .19f * front, Vector3.up);
                Quaternion turn = handFrame.ResolveHandRotation(-front - .39f * Vector3.up,
                    across + Vector3.up * (.13f - .09f * sweep));
                Vector3 hint = shoulder.position + .34f * outward - .12f * Vector3.up + .30f * front;
                LimbTwoBoneIk.Solve(shoulder, elbow, wrist, contact - turn * indexPad,
                    turn, hint, reach, LimbTwoBoneIk.DefaultReachFraction, true);
            }
            fingers.SetOwnedGrip(this, true, .14f * reach, .09f * reach);

            // Vary the height on later cuts, staying on the hand side of the grille.
            float angle = Mathf.Sin((seatedSeconds - t - FirstSobSeconds) * .21f);
            eye = Center + new Vector3(.175f + .045f * angle, 1.205f - .043f * angle, -.138f);
            focus = Eyes + new Vector3(.015f, Choosing ? -.063f : -.035f, 0);
            fov = 51f - 9f * bow;
            roll = -3.2f - 1.6f * bow + .5f * hitch;
        }

        private void Sway(ref Vector3 eye, ref float roll)
        {
            float t = seatedSeconds;
            float drift = Ease(0, 85f, t);
            float wave = Mathf.Sin(t * .81f);
            float pulse = Mathf.Sin(t * 1.43f);
            float cross = Mathf.Sin(t * 2.27f + .8f);
            eye += new Vector3(.011f * wave + drift * (.016f * pulse + .007f * cross),
                .006f * pulse + .014f * drift * cross, (.009f + .009f * drift) * Mathf.Sin(t * .58f));
            roll += .33f * wave + drift * (1.43f * wave + .72f * cross + .39f * pulse);
        }
    }
}
