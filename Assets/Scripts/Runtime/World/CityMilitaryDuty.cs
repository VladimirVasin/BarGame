using System;
using System.Collections;
using UnityEngine;

namespace BarPromenade
{
    internal readonly struct CityMilitaryPost
    {
        internal readonly int Index;
        internal readonly Vector3 Door;
        internal readonly Quaternion Facing;

        internal CityMilitaryPost(int index, Vector3 door, Quaternion facing)
        {
            Index = index;
            Door = door;
            Facing = facing;
        }

        internal Vector3 At(float outward) => Door + Facing * Vector3.forward * outward;
    }

    // The district owns the bodies. Patrols share the residents' pavements,
    // traffic forecasts, crossing reservations, avoidance and footstep clock.
    [DefaultExecutionOrder(315)]
    internal sealed partial class CityMilitaryDuty : MonoBehaviour
    {
        private sealed class Soldier
        {
            internal VillageResidentPresentation Body;
            internal Transform Root;
            internal Transform Rifle;
            internal NpcHandPose Fingers;
            internal Quaternion Wrist;
            internal Vector3 GripOffset;
            internal float Gait, Speed, NextPose, Stop, Offset;
            internal bool Outside;
            internal CityAmbientWalking.Route Walk;
            internal int Goal;
            internal Vector3 Inspection;
            internal int Encounter, ContactSlot;
        }

        private CityGameRoot city;
        private CityMilitaryPost[] posts;
        private Soldier[] soldiers;
        private float seconds;
        private bool ready, ridge;
        private Collider[] overlaps = new Collider[8];
        private int regularPairs;
        internal const int MaximumSoldiers = 20; // 8 regular, 6 fixed posts, 6 relief
        internal int PatrolCount { get; private set; }
        internal int PostCount => posts?.Length ?? 0;
        internal Transform Member(int index) => soldiers[index].Root;

        internal IEnumerator Build(CityGameRoot city, bool ridge, CityMilitaryPost[] posts)
        {
            this.city = city;
            this.posts = posts;
            this.ridge = ridge;
            regularPairs = PatrolCount = ridge ? 1 : 3;
            pairs = new Patrol[regularPairs + (ridge ? 1 : 2)];
            soldiers = new Soldier[pairs.Length * 2 + posts.Length];
            var rifle = Resources.Load<GameObject>(EastGuardAssetProvider.RifleResourcePath);
            for (int i = 0; i < pairs.Length; i++)
            {
                int route = ridge ? (i == 0 ? 3 : 6) : i < 3 ? i : i + 1;
                var pair = pairs[i] = new Patrol(city, route);
                for (int j = 0; j < 2; j++)
                {
                    int slot = 2 * i + j;
                    int id = route * 2 + j + (route >= 4 ? CityWatchPlan.PostSlots : 0);
                    var man = soldiers[slot] = Create(id, pair.Position[j], pair.Facing, rifle, true);
                    man.Walk = new CityAmbientWalking.Route(pair.Link, pair.Direction, pair.Distance[j])
                        { Trip = new CityFootwayTrip(city.PedestrianPlan.Nodes.Count) };
                    man.Walk.Trip.Reset(man.Root);
                    man.Goal = 1;
                    man.Walk.Trip.Goal = pair.Nodes[1];
                    if (i >= regularPairs)
                    {
                        NpcFootstepSources.Unregister(man.Root);
                        man.Root.gameObject.SetActive(false);
                    }
                    yield return new CompositionStep("city_patrol", .924f);
                }
            }
            for (int i = 0; i < posts.Length; i++)
            {
                var post = posts[i];
                var sentry = soldiers[2 * pairs.Length + i] = Create(8 + post.Index, post.At(-.62f), post.Facing, rifle);
                sentry.Offset = -.62f;
                sentry.Stop = 4f + post.Index * 3.7f;
                yield return new CompositionStep("city_sentry", .925f);
            }
            ready = true;
            RefreshShift(true);
        }

        private Soldier Create(int id, Vector3 feet, Quaternion facing, GameObject rifle, bool patrol = false)
        {
            string identity = DefaultNpcPopulation.CityMilitaryId(id);
            var actor = DefaultNpcFactory.CreateForCharacter(transform, identity);
            var root = actor.transform;
            root.name = identity;
            root.SetPositionAndRotation(feet, facing);
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            // As with physical residents, the solver handles other walkers
            // through Contact. The capsule also keeps the hero outside.
            if (patrol) actor.gameObject.layer = CityPedestrianCollision.LayerIndex;
            var body = actor.gameObject.AddComponent<CapsuleCollider>();
            body.radius = CityAmbientWalking.Radius;
            body.height = 1.7f;
            body.center = Vector3.up * .86f;
            var carry = new GameObject("Shoulder sling").transform;
            carry.SetParent(root, false);
            carry.SetLocalPositionAndRotation(new Vector3(.207f, 1.036f, .189f), Quaternion.Euler(-5, 0, 5));
            Instantiate(rifle, carry, false);
            CityHallWorld.PlaceModel("City/Hall/CityHallSling", carry);
            var man = new Soldier { Body = actor, Root = root, Encounter = 1000001 + id, Gait = id * .31f };
            CityDutyLamp.Fit(actor);
            carry.SetParent(CityPedestrianHandProps.FindSocket(actor.ModelRoot, "chest"), true);
            man.Rifle = carry;
            man.Fingers = actor.GetComponent<NpcHandPose>();
            var palm = man.Fingers.GetAnatomicalFrame(false);
            var hand = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "hand.R");
            man.Wrist = Quaternion.Inverse(carry.rotation) * palm.ResolveCylinderPose(
                carry.position, carry.up, -carry.right - .85f * carry.forward).rotation;
            man.GripOffset = Quaternion.Inverse(hand.rotation) * (actor.RightGrip.position - hand.position)
                - palm.CylinderCentreInHand;
            SupportRifle(man);
            NpcNameplateTarget.Attach(actor.gameObject, "npc.name.east_guard", actor.Head, identity);
            return man;
        }

        // The wooden stock is broader than the hand rig's reference cylinder.
        // Seat the curled fingers on its front-right quadrant, below the sling.
        internal static Vector3 ForeEnd(Transform rifle) => rifle.TransformPoint(.013f, .225f, .013f);

        private static void SupportRifle(Soldier man)
        {
            Quaternion wrist = man.Rifle.rotation * man.Wrist;
            man.Body.ApplyHandContacts(ForeEnd(man.Rifle) + wrist * man.GripOffset, null, wrist, null);
            man.Fingers.SetGrip(false, .77f);
        }

        private void LateUpdate()
        {
            if (!ready || !city || !city.IsInitialized || city.IsDormant || !city.AmbientPedestrians ||
                !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused || Time.deltaTime <= 0) return;
            RefreshShift(false);
            city.AmbientPedestrians.RegisterDuty(this, ridge);
            float dt = Mathf.Min(Time.deltaTime, .1f);
            seconds += dt;
            for (int i = 0; i < posts.Length; i++)
                Watch(posts[i], soldiers[2 * pairs.Length + i], dt);
            var eye = city.Camera.transform.position;
            for (int i = 0; i < soldiers.Length; i++)
                if (soldiers[i].Root.gameObject.activeSelf) Present(soldiers[i], i, eye, dt);
            if (!ridge && city.ArchShelterConversations)
            {
                Transform head = city.ArchShelterConversations.Head(0);
                city.ArchShelterConversations.PatrolPassing = head && Passing(head.position - Vector3.up * 1.4f, 7f);
            }
        }

        internal void March(CityAmbientPedestrians street, CityAmbientWalking.Contact[] contacts, int count, float dt)
        {
            if (!GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused) return;
            for (int i = 0; i < pairs.Length; i++)
                if (soldiers[i * 2].Root.gameObject.activeSelf) March(street, contacts, count, i * 2, pairs[i], dt);
        }

        private void Watch(CityMilitaryPost post, Soldier sentry, float dt)
        {
            sentry.Speed = 0;
            sentry.Stop -= dt;
            if (sentry.Stop > 0) return;
            // Walk out to inspect the approaches, then back into the doorway.
            float goal = sentry.Outside ? -.62f : .76f;
            float next = Mathf.MoveTowards(sentry.Offset, goal, dt * .71f);
            Vector3 desired = post.At(next);
            if (next > .05f)
            {
                if (!Physics.Raycast(desired + Vector3.up * .24f, Vector3.down, out var floor,
                    .40f, ~0, QueryTriggerInteraction.Ignore) || floor.normal.y < .87f ||
                    Mathf.Abs(floor.point.y - sentry.Root.position.y) > .16f) return;
                desired.y = floor.point.y;
            }
            if (!city.AmbientPedestrians.ClearsAmbientBodies(sentry.Root.position, desired - sentry.Root.position,
                    CityAmbientWalking.Radius)) return;
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(desired + Vector3.up * .32f, desired + Vector3.up * 1.42f,
                       .26f, overlaps, ~0, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, count * 2);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(sentry.Root)) return;
            sentry.Speed = (next - sentry.Offset) / dt;
            sentry.Offset = next;
            sentry.Root.position = desired;
            if (next == goal)
            {
                sentry.Outside = !sentry.Outside;
                sentry.Stop = sentry.Outside ? 8f + post.Index * .8f : 26f + post.Index * 2f;
            }
        }

        private void Present(Soldier man, int slot, Vector3 eye, float dt)
        {
            man.Gait = Mathf.Repeat(man.Gait + man.Speed * dt / .95f,
                man.Body.ClipLength(VillageResidentAction.Walk));
            float square = (man.Root.position - eye).sqrMagnitude;
            if (square > 16f * 16f && seconds < man.NextPose) return;
            man.NextPose = seconds + (square < 35f * 35f ? .052f : square < 65f * 65f ? .15f : .55f);
            float phase = seconds + slot * 5.3f;
            float yaw = Mathf.Sin(phase * .67f) * (Mathf.Abs(man.Speed) < .02f ? 43f : 15f);
            Vector3 gaze = man.Root.position + Vector3.up * (1.72f + .66f * Mathf.Sin(phase * .51f))
                + Quaternion.AngleAxis(yaw, Vector3.up) * man.Root.forward * 3f;
            if (slot < pairs.Length * 2 && man.Stop > 0)
                gaze = man.Inspection + Vector3.up * 1.7f;
            if (Mathf.Abs(man.Speed) > .01f)
                man.Body.ApplyLocomotion(man.Speed, false, man.Gait, gaze);
            else
                man.Body.ApplyIdleVariation(phase, true, 0, gaze);
            SupportRifle(man);
        }

        internal bool Passing(Vector3 position, float range)
        {
            for (int i = 0; i < pairs.Length * 2; i++)
            {
                var root = soldiers[i].Root;
                if (!root.gameObject.activeSelf) continue;
                Vector3 delta = root.position - position;
                if (Mathf.Abs(delta.y) < 1.7f && delta.sqrMagnitude < range * range &&
                    CityPedestrianCollision.CanSeeBody(position + Vector3.up * 1.5f, root, 1.38f))
                    return true;
            }
            return false;
        }

        private void OnDisable()
        {
            if (city && city.AmbientPedestrians) city.AmbientPedestrians.UnregisterDuty(this, ridge);
            if (city && !ridge && city.ArchShelterConversations) city.ArchShelterConversations.PatrolPassing = false;
            if (soldiers == null) return;
            foreach (var man in soldiers)
            {
                if (man == null || !man.Root) continue;
                if (city && city.AmbientPedestrians) city.AmbientPedestrians.Movement.ReleaseCrossing(man.Root);
                NpcFootstepSources.Unregister(man.Root);
            }
        }

        private void OnEnable()
        {
            if (soldiers != null)
                foreach (var man in soldiers)
                    if (man != null && man.Root && man.Root.gameObject.activeSelf) NpcFootstepSources.Register(man.Root);
        }
    }
}
