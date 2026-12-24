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
            internal Light Lamp;
            internal Renderer Glass;
            internal bool Lit;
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
        private MaterialPropertyBlock glassTint;
        internal const int MaximumSoldiers = 14;
        internal int PatrolCount => pairs?.Length ?? 0;
        internal int PostCount => posts?.Length ?? 0;
        internal Transform Member(int index) => soldiers[index].Root;

        internal IEnumerator Build(CityGameRoot city, bool ridge, CityMilitaryPost[] posts)
        {
            this.city = city;
            this.posts = posts;
            this.ridge = ridge;
            pairs = new Patrol[ridge ? 1 : 3];
            soldiers = new Soldier[pairs.Length * 2 + posts.Length];
            glassTint = new MaterialPropertyBlock();
            var rifle = Resources.Load<GameObject>(EastGuardAssetProvider.RifleResourcePath);
            for (int i = 0; i < pairs.Length; i++)
            {
                int route = ridge ? 3 : i;
                var pair = pairs[i] = new Patrol(city, route);
                for (int j = 0; j < 2; j++)
                {
                    int slot = 2 * i + j;
                    int id = route * 2 + j;
                    var man = soldiers[slot] = Create(id, pair.Position[j], pair.Facing, rifle);
                    man.Walk = new CityAmbientWalking.Route(pair.Link, pair.Direction, pair.Distance[j])
                        { Trip = new CityFootwayTrip(city.PedestrianPlan.Nodes.Count) };
                    man.Walk.Trip.Reset(man.Root);
                    man.Goal = 1;
                    man.Walk.Trip.Goal = pair.Nodes[1];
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
        }

        private Soldier Create(int id, Vector3 feet, Quaternion facing, GameObject rifle)
        {
            string identity = DefaultNpcPopulation.CityMilitaryId(id);
            var actor = DefaultNpcFactory.CreateForCharacter(transform, identity);
            var root = actor.transform;
            root.name = identity;
            root.SetPositionAndRotation(feet, facing);
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            // As with physical residents, the solver handles other walkers
            // through Contact. The capsule also keeps the hero outside.
            if (id < 8) actor.gameObject.layer = CityPedestrianCollision.LayerIndex;
            var body = actor.gameObject.AddComponent<CapsuleCollider>();
            body.radius = CityAmbientWalking.Radius;
            body.height = 1.7f;
            body.center = Vector3.up * .86f;
            var carry = new GameObject("Shoulder sling").transform;
            carry.SetParent(root, false);
            carry.SetLocalPositionAndRotation(new Vector3(.20f, 1.11f, .15f), Quaternion.Euler(-10, 0, 13));
            Instantiate(rifle, carry, false);
            CityHallWorld.PlaceModel("City/Hall/CityHallSling", carry);
            var man = new Soldier { Body = actor, Root = root, Encounter = 1000001 + id, Gait = id * .31f };
            if (id < 8)
            {
                var lamp = new GameObject("Patrol torch").transform;
                lamp.SetParent(root, false);
                lamp.SetLocalPositionAndRotation(new Vector3(.185f, 1.27f, .242f), Quaternion.Euler(16f, 0, 0));
                var torch = CityWatchKit.Place(lamp, "HandLight");
                man.Glass = torch.Find("EEX_HandLight_Glow").GetComponent<Renderer>();
                SetLens(man, false);
                man.Lamp = torch.Find("Lens").gameObject.AddComponent<Light>();
                man.Lamp.transform.rotation = lamp.rotation;
                man.Lamp.enabled = false;
                man.Lamp.type = LightType.Spot;
                man.Lamp.color = new Color(.91f, .94f, .84f);
                man.Lamp.range = 8f;
                man.Lamp.innerSpotAngle = 14f;
                man.Lamp.spotAngle = 28f;
                man.Lamp.shadows = LightShadows.None;
                lamp.SetParent(carry, true);
            }
            carry.SetParent(CityPedestrianHandProps.FindSocket(actor.ModelRoot, "chest"), true);
            NpcNameplateTarget.Attach(actor.gameObject, "npc.name.east_guard", actor.Head, identity);
            return man;
        }

        private void SetLens(Soldier man, bool lit)
        {
            man.Lit = lit;
            Color tint = lit ? new Color(1.9f, 2f, 1.74f) : new Color(.09f, .10f, .09f);
            glassTint.SetColor("_BaseColor", tint);
            glassTint.SetColor("_Color", tint);
            man.Glass.SetPropertyBlock(glassTint);
        }

        private void LateUpdate()
        {
            if (!ready || !city || !city.IsInitialized || city.IsDormant || !city.AmbientPedestrians ||
                !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused || Time.deltaTime <= 0) return;
            city.AmbientPedestrians.RegisterDuty(this, ridge);
            float dt = Mathf.Min(Time.deltaTime, .1f);
            seconds += dt;
            for (int i = 0; i < posts.Length; i++)
                Watch(posts[i], soldiers[2 * pairs.Length + i], dt);
            var eye = city.Camera.transform.position;
            bool night = GameTimeDayNightRules.IsNight(GameSessionState.GameTimeOfDayMinutes);
            for (int i = 0; i < soldiers.Length; i++)
                Present(soldiers[i], i, eye, night, dt);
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
                March(street, contacts, count, i * 2, pairs[i], dt);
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

        private void Present(Soldier man, int slot, Vector3 eye, bool night, float dt)
        {
            man.Gait = Mathf.Repeat(man.Gait + man.Speed * dt / .95f,
                man.Body.ClipLength(VillageResidentAction.Walk));
            float square = (man.Root.position - eye).sqrMagnitude;
            if (man.Lamp)
            {
                if (night != man.Lit) SetLens(man, night);
                bool lit = night && square < 35f * 35f;
                if (man.Lamp.enabled != lit) man.Lamp.enabled = lit;
                if (lit) man.Lamp.intensity = 12f * Mathf.Clamp01((1225f - square) / 350f);
            }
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
            float adjust = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs(phase % 18f - 2.2f) / 1.2f);
            if (adjust > 0f && Mathf.Abs(man.Speed) < .02f)
                man.Body.ApplyHandContacts(man.Root.TransformPoint(new Vector3(.235f, 1.31f, .23f)), null, adjust);
        }

        internal bool Passing(Vector3 position, float range)
        {
            for (int i = 0; i < pairs.Length * 2; i++)
            {
                var root = soldiers[i].Root;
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
                    if (man != null && man.Root) NpcFootstepSources.Register(man.Root);
        }
    }
}
