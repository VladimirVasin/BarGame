using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>A customer borrows the site's surveyed footpath. Both people
    /// sample the same load from shift time, including after streaming or a seek.</summary>
    internal sealed class RidgeParcelVisit
    {
        private const float Speed = 1.05f;
        private readonly Transform root;
        private readonly string role;
        private readonly float bearing;
        private readonly CityWalkingPath path;
        private CityStreetVisit.Actor visitor;
        private Transform bag, load, can;
        private Vector3 feet;
        private Quaternion face;
        private float yaw, speed, lastTouch = -1;
        internal Transform Load => load;
        internal bool Present => visitor != null && visitor.Body.gameObject.activeSelf;

        internal RidgeParcelVisit(Transform parent, string role, float yaw, List<Vector3> approach)
        {
            this.role = role;
            root = new GameObject("Customer " + role).transform;
            root.SetParent(parent, false);
            path = new CityWalkingPath(approach);
            bearing = yaw;
        }

        internal void Hide()
        {
            if (Present) visitor.Body.gameObject.SetActive(false);
            Show(load, false);
            Show(can, false);
            Show(bag, false);
            lastTouch = -1;
        }

        private static void Show(Transform prop, bool value)
        {
            if (prop && prop.gameObject.activeSelf != value) prop.gameObject.SetActive(value);
        }

        private static float Ease(float t, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        // t=0 is arrival, t=12 departure. A crate or a pair remains on its
        // support in the interval between the drop-off and the return visit.
        private bool Approach(float t)
        {
            float travel = Mathf.Max(-t, t - 12f);
            if (travel > path.Length / Speed)
            {
                if (Present) visitor.Body.gameObject.SetActive(false);
                return false;
            }
            visitor ??= new CityStreetVisit.Actor(root, role);
            if (!Present) visitor.Body.gameObject.SetActive(true);
            float along = path.Length - Mathf.Max(0, travel) * Speed;
            feet = path.Sample(along, out var direction);
            if (t > 12f) direction = -direction;
            float previous = Mathf.Max(0f, along - .22f);
            float ahead = Mathf.Min(path.Length, along + .22f);
            var axis = path.Sample(ahead, out _) - path.Sample(previous, out _);
            if (axis.sqrMagnitude > .00001f) direction = t > 12f ? -axis : axis;
            yaw = Mathf.LerpAngle(bearing, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, Ease(travel, -.35f, .35f));
            face = Quaternion.Euler(0, yaw, 0);
            speed = Speed * Ease(travel, -.1f, .14f);
            return true;
        }

        internal static RidgeParcelVisit AtCellar(Transform parent, RidgeCellarPlan site)
        {
            var route = new List<Vector3>();
            for (int i = site.WalkRoute.Count - 1; i >= 0; --i)
            {
                var point = site.WalkRoute[i];
                route.Add(parent.InverseTransformPoint(point));
                if ((new Vector2(point.x, point.z) - site.StairFoot).sqrMagnitude < .001f) break;
            }
            route.Add(new Vector3(6.5f, 0, 6.5f));
            route.Add(new Vector3(7.94f, 0, 6.65f));
            return new RidgeParcelVisit(parent, "cellar", 90, route);
        }

        internal void Cellar(float elapsed)
        {
            // One slatted crate and a paper bag trade places on the cart bed.
            // The worker's potato, the scale and both sorting boxes stay free.
            float second = Mathf.Repeat(elapsed, 266f);
            bool collecting = second >= 133f;
            float t = second % 133f - 55f;
            bool atCart = Approach(t);
            if (!load) load = CityStreetProps.Create(root, "Produce");
            if (!bag) bag = CityStreetProps.Create(root, "Sack", emptySack: true);
            float put = Ease(t, 1, 3), pick = Ease(t, 7, 9);
            float crateHold = collecting ? pick : 1f - put, bagHold = collecting ? 1f - put : pick;
            Show(load, atCart || crateHold < .01f);
            Show(bag, atCart || bagHold < .01f);
            Vector3 boxDock = new(8.67f, .542f, 6.65f), sackDock = new(8.67f, .542f, 6.25f);
            Vector3 chest = feet + face * new Vector3(0, .86f, .35f);
            Vector3 side = feet + face * new Vector3(.29f, .47f, .15f);
            var box = Vector3.Lerp(boxDock, chest, crateHold) + Vector3.up * (crateHold * (1f - crateHold) * .94f);
            var sack = Vector3.Lerp(sackDock, side, bagHold) + Vector3.up * (bagHold * (1f - bagHold) * 1.28f);
            load.SetLocalPositionAndRotation(box, Quaternion.Slerp(Quaternion.Euler(0, 90, 0), face, crateHold));
            bag.SetLocalPositionAndRotation(sack, Quaternion.Slerp(Quaternion.Euler(0, 90, 0), face, bagHold));
            if (!atCart) return;
            bool crate = collecting == (t > 5f);
            float reach = 1f - Ease(t, 3, 4) + Ease(t, 6, 7);
            float bend = reach * (1f - Mathf.Max(crateHold, bagHold));
            Vector3 middle = box + Vector3.up * .20f;
            Vector3 edge = load.localRotation * Vector3.right * .223f;
            Vector3 grip = sack + Vector3.up * .4f;
            visitor.Pose(feet, yaw, elapsed, speed, bend * .5f,
                speed > .5f ? null : crate ? middle : grip, crate ? middle + edge : grip,
                crate ? middle - edge : null, reach);
        }

        internal static RidgeParcelVisit AtBus(Transform parent, CityCobblerWorkerPlan plan)
        {
            var path = plan.Commute;
            var points = new List<Vector3>();
            int last = path.Points.Count - 2, first = last;
            while (first > 0 && path.Distances[last] - path.Distances[first] < 9f) first--;
            for (int i = first; i <= last; ++i) points.Add(parent.InverseTransformPoint(path.Points[i]));
            points.Add(new Vector3(.085f, .48f, 2.61f));
            return new RidgeParcelVisit(parent, "shoes", 0, points);
        }

        internal const float ShoeVisitSeconds = 228f;
        internal float Shoes(float elapsed, out Vector3 inspect)
        {
            // The same local resident returns for her pair. The original boot
            // under the awl is a separate job, left on its mat for the whole shift.
            float second = Mathf.Repeat(elapsed, 2f * ShoeVisitSeconds);
            bool collecting = second >= ShoeVisitSeconds;
            float t = second % ShoeVisitSeconds - 52f;
            bool atDesk = Approach(t);
            float carry = collecting ? Ease(t, 8, 10) : 1f - Ease(t, 1, 3);
            float check = Ease(t, 3.5f, 4.8f) * (1f - Ease(t, 6.3f, 7.6f));
            inspect = Vector3.zero;
            if (!atDesk && carry > .99f) { Show(load, false); return 0; }
            if (!load) load = CityStreetProps.Create(root, "RepairPair");
            Show(load, true);
            Vector3 spot = new(.016f, 1.192f, 3.105f);
            Vector3 centre = Vector3.Lerp(spot, feet + face * new Vector3(0, .98f, .31f), carry);
            centre += new Vector3(-.333f, .297f, -.258f) * check + Vector3.up * (.36f * carry * (1f - carry));
            load.SetLocalPositionAndRotation(centre,
                Quaternion.Slerp(Quaternion.Euler(0, 14 * check, -15 * check), face, carry));
            inspect = root.TransformPoint(centre + load.localRotation * new Vector3(-.06f, .075f, -.07f));
            if (!atDesk) return 0;
            Vector3 middle = centre + load.localRotation * new Vector3(0, .084f, -.072f);
            Vector3 grip = load.localRotation * Vector3.right * .062f;
            float reach = collecting ? Ease(t, 7.5f, 8) : 1f - Ease(t, 3, 3.5f);
            visitor.Pose(feet, yaw, elapsed, speed, .36f * reach * (1f - carry), speed > .5f ? null : middle,
                middle + grip, middle - grip, reach);
            return Ease(t, 2.7f, 3.5f) * (1 - Ease(t, 7.6f, 8.4f));
        }

        internal static RidgeParcelVisit AtWindow(Transform parent, CityGlassReturnSitePlan site, CityLayout layout)
        {
            var ground = CityHillsideGroundPlan.ForLayout(layout);
            var start = CityGlassReturnSitePlan.PavingForLayout(layout).SidewalkContact;
            var origin = new Vector3(start.x, site.Approach.y, start.y);
            foreach (var street in CityHillsideStreetPlan.ForLayout(layout).Routes)
                if (street.TrySampleTop(start, out var top, out _)) { origin.y = top; break; }
            var points = new List<Vector3> { parent.InverseTransformPoint(origin) };
            Leg(site.Approach);
            // Leave a free approach to the hero's centre dock, including during E.
            Leg(parent.TransformPoint(new Vector3(.81f, 0, 2.15f)));
            return new RidgeParcelVisit(parent, "returns", 192, points);

            void Leg(Vector3 end)
            {
                Vector3 from = parent.TransformPoint(points[points.Count - 1]);
                int divisions = Mathf.CeilToInt((end - from).magnitude / .32f);
                for (int i = 1; i <= divisions; i++)
                {
                    var p = Vector3.Lerp(from, end, (float)i / divisions);
                    if (ground.TrySampleTop(new Vector2(p.x, p.z), out var top)) p.y = top;
                    points.Add(parent.InverseTransformPoint(p));
                }
            }
        }

        internal float Returns(float elapsed, Transform bottle, out Vector3 glassGrip, out Vector3 tinGrip)
        {
            float t = Mathf.Repeat(elapsed, 179f) - 35f;
            glassGrip = tinGrip = Vector3.zero;
            if (!Approach(t)) { Hide(); return 0; }
            if (!bag)
            {
                bag = CityStreetProps.Create(root, "Sack", emptySack: true);
                load = Object.Instantiate(bottle, root, true);
                load.name = "Customer bottle";
                can = CityStreetProps.Create(root, "Tin");
            }
            Show(bag, true);
            Show(load, t < 8.8f);
            Show(can, t < 8.8f);
            var handle = feet + face * new Vector3(-.32f, .87f, .16f);
            bag.SetLocalPositionAndRotation(handle - Vector3.up * .40f, face);
            Vector3 reach = feet + face * new Vector3(.19f, 1.11f, .32f);
            Vector3 glass = Vector3.Lerp(reach - Vector3.up * .19f, new Vector3(.48f, 1.02f, 1.67f), Ease(t, .7f, 2.1f));
            glass.y += .185f * Ease(t, 0, 1) * (1f - Ease(t, 1.4f, 2.1f));
            Vector3 tin = Vector3.Lerp(handle - Vector3.up * .2f, new Vector3(.66f, 1.08f, 1.67f), Ease(t, 4, 5.2f));
            tin.y += .34f * Ease(t, 3.2f, 4) * (1f - Ease(t, 4.23f, 5.2f));
            float take = Ease(t, 6.8f, 8.8f);
            Vector3 slide = new Vector3(-.10f, 0, -.42f) * take + Vector3.up * (.7f * take * (1-take));
            glass += slide; tin += slide;
            load.localPosition = glass;
            can.localPosition = tin;
            Vector3 hand = Vector3.Lerp(glass + Vector3.up * .19f, tin, Ease(t, 2.1f, 3.2f));
            float release = Ease(t, 5.25f, 6.15f);
            visitor.Pose(feet, yaw, elapsed, speed, .23f * Ease(t, .25f, 1f) * (1f - release),
                speed > .5f ? null : glass, Vector3.Lerp(hand, reach - Vector3.up * .21f, release), handle);
            if (((lastTouch < 2.1f && t >= 2.1f) || (lastTouch < 5.2f && t >= 5.2f)) && t - lastTouch < .25f)
                RetroAudio.PlayAt(RetroSfxId.BottleInTray, root.TransformPoint(t < 4f ? glass : tin));
            lastTouch = t;
            glassGrip = root.TransformPoint(glass + Vector3.up * .19f);
            tinGrip = root.TransformPoint(tin);
            return Ease(t, 5.4f, 6.8f) * (1f - Ease(t, 8.8f, 9.65f));
        }
    }
}
