using System;
using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class HomePeephole
    {
        private Transform mount;
        private ContactPose contact;
        private float seatedTime;
        internal Vector3 LensPoint => mount.TransformPoint(Vector3.forward * .061f);
        internal Vector3 Dock => mount.parent.TransformPoint(new Vector3(-.029f, 0f, .40f));
        internal bool Braced => contact != null && contact.Braced;

        private void InstallEyepiece()
        {
            // The existing fitting spans both faces. Extend only the inside,
            // on the same moving part as the metal sleeve.
            mount = home.Room.Find("Home Entrance Door/Home Entry Door Peephole");
            foreach (var part in HomeInteriorModelLibrary.Load().Parts)
            {
                if (part.name != "Profile.Cylinder") continue;
                Seat("Inside Escutcheon", .026f, .036f, .068f, new Color(.53f, .37f, .18f));
                Seat("Eyepiece Barrel", .036f, .052f, .049f, new Color(.20f, .14f, .085f));
                Seat("Worn Eyepiece Lip", .052f, .058f, .052f, new Color(.72f, .55f, .31f));
                Seat("Eyepiece Glass", .058f, .061f, .032f, new Color(.027f, .046f, .046f));
                return;

                void Seat(string label, float back, float front, float diameter, Color colour)
                {
                    var fitting = HomeAuthoredVisualFactory.Place(part, label, mount,
                        Vector3.forward * ((front + back) * .5f), new Vector3(diameter, front - back, diameter),
                        RuntimePrimitiveFactory.DefaultMaterial, colour);
                    fitting.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
            }
            throw new InvalidOperationException("Missing Home eyepiece profile.");
        }

        private static float Ease(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

        // Run after the shared clip and pelvis alignment. Keep the world rig
        // planted against the door even while the camera looks down the hall.
        private void LateUpdate()
        {
            if (!modal.IsLocked || !actor || !actor.IsActive ||
                actor.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
            if (cameraLoan == null)
            {
                view = home.CameraFollow.Camera;
                previousPose = new Pose(view.transform.position, view.transform.rotation);
                previousLens = view.fieldOfView;
                previousFar = view.farClipPlane;
                cameraLoan = home.CameraFollow.SuspendPresentation();
            }

            float u = actor.Phase switch
            {
                PlayerAnimatedInteractionPhase.Entering => actor.PhaseProgress,
                PlayerAnimatedInteractionPhase.Looping => 1f,
                PlayerAnimatedInteractionPhase.Exiting => 1f - actor.PhaseProgress,
                _ => 0f
            };
            contact.Apply(mount, LensPoint, u);
            if (Viewing) return;
            if (actor.Phase == PlayerAnimatedInteractionPhase.Looping)
                seatedTime += Mathf.Min(.05f, Time.deltaTime);

            // Arc past the left shoulder before pushing into the profile.
            float arc = Ease(0f, .79f, u);
            float push = Ease(.40f, 1f, u);
            Vector3 side = mount.right * (1.08f - .33f * push);
            Vector3 position = LensPoint + side + mount.forward * (1.02f - .70f * push)
                + Vector3.up * (.18f - .12f * push);
            // Match the other door's close-up on the loaded palm, then lift
            // off the timber to the eyepiece as the shoulder leans in.
            float palm = Ease(.08f, .44f, u) * (1f - Ease(.50f, .84f, u));
            Vector3 aim = LensPoint + mount.forward * .11f - Vector3.up * (.18f - .12f * push + .10f * palm);
            Quaternion angle = Quaternion.LookRotation(aim - position) * Quaternion.Euler(0, 0, -2f * push);
            view.transform.SetPositionAndRotation(Vector3.Lerp(previousPose.position, position, arc),
                Quaternion.Slerp(previousPose.rotation, angle, arc));
            view.fieldOfView = Mathf.Lerp(previousLens, 56f - 8f * palm - 12f * push, arc);
        }

        internal sealed class ContactPose
        {
            private readonly Transform spine, chest, neck, head, leftEye, wrist, upperArm;
            private readonly Player3DProceduralLocomotionLayer layer;
            private readonly NpcHeroUpperBodyPose.Binding saved;
            internal bool Braced { get; private set; }

            internal ContactPose(Player3DAssetRegistry registry)
            {
                var anchors = registry.Anchors;
                spine = anchors.Spine;
                chest = anchors.Chest;
                head = anchors.Head;
                neck = head.parent;
                wrist = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "hand.R");
                upperArm = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "upper_arm.R");
                leftEye = head.Find("face.eye.L");
                layer = registry.GetComponent<Player3DCharacterPresentation>().Layer;
                saved = new NpcHeroUpperBodyPose.Binding(registry.ModelRoot);
            }

            internal void Restore()
            {
                saved.Restore();
                Braced = false;
            }

            internal void Apply(Transform mount, Vector3 lens, float u)
            {
                Restore();
                if (u <= 0f) return;
                saved.Capture();
                Lean(mount, lens, Ease(.35f, .97f, u));
                // The panel faces are recessed 16 mm behind the central stile.
                bool left = Brace(false, .245f, 1.382f, Ease(.04f, .50f, u));
                bool right = Brace(true, -.26f, 1.323f, Ease(.12f, .56f, u));
                Braced = left && right;
                saved.IncludeContactCorrections();

                bool Brace(bool rightHand, float x, float height, float weight) =>
                    layer.BraceDoor(new PlayerWallReachPose(rightHand,
                        mount.parent.TransformPoint(new Vector3(x, height, .010f)),
                        mount.forward, weight, SurfaceGesture.Brace, 0f, 0f));
            }

            internal void ApplyFlap(Transform room, Transform mount, VillageWorkroomHandContacts hands,
                Vector3 grip, float reach, float lean, float grasp, float recoil)
            {
                Restore();
                if (reach <= 0f) return;
                saved.Capture();
                Lean(mount, mount.position, lean);
                spine.rotation = Quaternion.Euler(-10f * recoil, 0f, -4f * recoil) * spine.rotation;
                head.rotation = Quaternion.Euler(15f * recoil, -11f * recoil, 0f) * head.rotation;
                Braced = layer.BraceDoor(new PlayerWallReachPose(false,
                    room.TransformPoint(new Vector3(.51f, 1.38f, .683f)), mount.forward,
                    reach, SurfaceGesture.Brace, 0f, 0f));
                if (grasp > 0f)
                {
                    // Lead with the fingers as the bolt arcs up. A hanging wrist
                    // puts the socket beyond the two-bone reach at the top.
                    Vector3 direction = grip - upperArm.position;
                    var align = Quaternion.FromToRotation(hands.RightGrip.position - wrist.position, direction);
                    wrist.rotation = Quaternion.Slerp(Quaternion.identity, align, grasp) * wrist.rotation;
                    hands.Apply(grip, null, grasp);
                }
                saved.IncludeContactCorrections();
            }

            private void Lean(Transform mount, Vector3 lens, float weight)
            {
                if (weight <= 0f) return;
                Quaternion back = spine.rotation, upper = chest.localRotation;
                Quaternion throat = neck.rotation, face = head.rotation;
                // The imported eye socket points back. Turn his nose slightly
                // aside so the left eye leads, leaving the right cheek clear.
                Vector3 right = -mount.right;
                Quaternion align = mount.rotation * Quaternion.Euler(0f, 16f, -4f)
                    * Quaternion.Inverse(leftEye.rotation);
                Quaternion neckAim = Quaternion.AngleAxis(10f, right) * align * throat;
                Quaternion headAim = align * face;
                neck.rotation = neckAim;
                head.rotation = headAim;
                Vector3 target = lens + mount.forward * .008f - (leftEye.position - neck.position);
                chest.rotation = Quaternion.AngleAxis(10f, right) * chest.rotation;
                Quaternion lean = Quaternion.FromToRotation(neck.position - spine.position, target - spine.position);
                spine.rotation = Quaternion.Slerp(back, lean * back, weight);
                chest.localRotation = Quaternion.Slerp(upper, chest.localRotation, weight);
                neck.rotation = Quaternion.Slerp(throat, neckAim, weight);
                head.rotation = Quaternion.Slerp(face, headAim, weight);
            }
        }
    }
}
