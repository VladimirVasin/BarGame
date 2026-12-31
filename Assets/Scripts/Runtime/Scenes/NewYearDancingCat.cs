using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // The bartender leads. Copy the live sleeve directions after the guest
    // pose, keeping the kitten's own lengths, planted feet and balance.
    internal sealed class NewYearDancingCat : IDisposable
    {
        private readonly Transform root, body, head, tail, pom;
        private readonly Vector3 hips, pomHome;
        private readonly Side left, right;
        private readonly Transform leader;

        internal NewYearDancingCat(Transform parent, NewYearArt art, Vector3 counterTop, Transform bartender)
        {
            root = new GameObject("DanceCat").transform;
            root.SetParent(parent, false);
            var model = art.Faust(root, dancing: true);
            Transform Joint(string name, Transform link) => NewYearArt.CatJoint(model, name, link);

            body = Joint("Body", root);
            hips = body.localPosition;
            head = Joint("Head", body);
            tail = Joint("Tail", body);
            leader = bartender;
            left = new Side("L", root, body, leader, Joint);
            right = new Side("R", root, body, leader, Joint);

            var hat = art.CatHat(head);
            pom = NewYearArt.Pom(hat);
            pomHome = pom.localPosition;
            root.localPosition = counterTop;
            root.gameObject.SetActive(false);
        }

        internal void Show(NewYearCut cut)
        {
            bool visible = cut.Shot == NewYearShot.Bartender;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible) return;

            root.rotation = leader.rotation;
            // Same four-count as lane zero. The haunches counterbalance
            // the chest while both soles stay flat on the bar.
            float beat = cut.Beat;
            float sway = NewYearGuests.CounterSway(beat);
            float bounce = .5f + .5f * Cos(2 * PI * beat);
            body.SetLocalPositionAndRotation(hips + new Vector3(-.031f * sway, -.019f * bounce, 0),
                Quaternion.Euler(3 * bounce, 23 * sway, -11 * sway));
            head.localRotation = Quaternion.Euler(7 * bounce - 5, -sway, 5 * sway);
            tail.localRotation = Quaternion.Euler(9 * Sin(PI * beat - .6f), 24 * sway, -14 * sway);
            pom.localPosition = pomHome + new Vector3(.013f * sway, .016f * Sin(2 * PI * beat - .8f), 0);
            left.Pose(root, bounce);
            right.Pose(root, bounce);
        }

        private sealed class Side
        {
            private readonly Transform thigh, shin, foot, shoulder, elbow, paw;
            private readonly Vector3 sole, upperAxis, lowerAxis;
            private readonly Transform sleeve, cuff, hand;

            internal Side(string side, Transform root, Transform body, Transform source,
                Func<string, Transform, Transform> joint)
            {
                thigh = joint("Thigh" + side, body);
                shin = joint("Shin" + side, thigh);
                foot = joint("Foot" + side, shin);
                sole = root.InverseTransformPoint(foot.position);
                shoulder = joint("Shoulder" + side, body);
                elbow = joint("Elbow" + side, shoulder);
                paw = joint("Paw" + side, elbow);
                upperAxis = elbow.localPosition;
                lowerAxis = paw.localPosition;
                string suffix = "." + side;
                sleeve = CityPedestrianHandProps.FindSocket(source, "upper_arm" + suffix);
                cuff = CityPedestrianHandProps.FindSocket(source, "forearm" + suffix);
                hand = CityPedestrianHandProps.FindSocket(source, "hand" + suffix);
            }

            internal void Pose(Transform root, float bounce)
            {
                // Rebuild from neutral even when the editor seeks straight
                // into this cut. The solver never inherits a previous twist.
                thigh.localRotation = shin.localRotation = Quaternion.identity;
                LimbTwoBoneIk.Solve(thigh, shin, foot, root.TransformPoint(sole), root.rotation,
                    thigh.position + root.forward, 1, .999f, true);

                var facing = root.rotation;
                shoulder.rotation = Quaternion.FromToRotation(facing * upperAxis, cuff.position - sleeve.position) * facing;
                elbow.rotation = Quaternion.FromToRotation(facing * lowerAxis, hand.position - cuff.position) * facing;
                paw.localRotation = Quaternion.Euler(16 * bounce - 7, 0, 0);
            }
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
