using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPigeonFlock
    {
        private int shoulder = -1, returnSite = -1;
        private CityPigeonKeeper keeper;
        private bool release, visited;
        private float perchedAt;
        internal int ShoulderLandings { get; private set; }
        internal int ShoulderBird => shoulder < 0 ? -1 : sites[shoulder].Occupant;
        internal float ShoulderAttention
        {
            get
            {
                int id = ShoulderBird;
                if (id < 0 || release) return 0f;
                Bird bird = birds[id];
                return bird.Destination < 0 ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(5f, 5.8f, clock - perchedAt)) :
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f,.93f,bird.Elapsed/bird.Duration));
            }
        }

        internal void BindKeeper(CityPigeonKeeper owner)
        {
            if (!owner || shoulder >= 0) throw new InvalidOperationException("Invalid loft keeper binding");
            keeper = owner;
            // Keep this last site out of the ordinary route lottery, including
            // the two existing roof indices and six reserved sleeping places.
            shoulder = sites.Length;
            Array.Resize(ref sites, shoulder + 1);
            sites[shoulder] = new Site();
        }

        internal bool TryNearestBird(Vector3 eye, out Vector3 position)
        {
            position = default;
            float best = 2.8f * 2.8f;
            for (int i = 0; i < BirdCount; i++)
            {
                Vector3 centre = birds[i].Host.position + Vector3.up*.15f;
                float d = (centre - eye).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                position = centre;
            }
            return best < 2.8f * 2.8f;
        }

        internal void ReleaseShoulder()
        {
            // A time jump or unloading the keeper can remove the support
            // mid-flight. The origin stays free until the checked flight out.
            int id = ShoulderBird;
            if (id >= 0)
            {
                Bird bird = birds[id];
                if (bird.Destination >= 0) FlyingCount--;
                bird.Destination = -1;
                bird.Site = returnSite;
                sites[returnSite].Occupant = id;
                sites[shoulder].Occupant = -1;
                returnSite = -1;
                Present(id);
            }
            release = true;
            visited = false;
            nextDecision = clock;
        }

        private void FollowShoulder()
        {
            if (shoulder < 0) return;
            if (!keeper || !keeper.ShoulderReady)
            {
                if (visited) ReleaseShoulder();
                return;
            }
            Site site = sites[shoulder];
            site.Feet = keeper.ShoulderPoint;
            site.Out = (keeper.Worker.transform.right*.62f + keeper.Worker.transform.forward).normalized;
            int id = site.Occupant;
            if (id >= 0 && birds[id].Destination == shoulder)
                birds[id].Route[4] = site.Feet;
        }

        private void ShoulderDecision(Transform observer, float distanceSquared)
        {
            if (shoulder < 0) return;
            int visitor = ShoulderBird;
            if (visitor >= 0)
            {
                if (IsFlying(visitor)) return;
                if (shelter || clock - perchedAt > 5.8f || !keeper || keeper.DayTaskTime > 23.5f)
                    release = true;
                if (release) Decide(visitor, observer, distanceSquared);
                return;
            }
            if (visited || !keeper || !keeper.InviteBird || shelter || FlyingCount >= AirCapacity ||
                distanceSquared > 36f*36f) return;
            // Pick one of the residents already outside. A blocked approach
            // spends the normal route budget. A failed visit costs no perch.
            for (int n = 0; n < Population && routeBudget > 1; n++)
            {
                int id = (n + cursor) % Population;
                var bird = birds[id];
                if (IsFlying(id) || sites[bird.Site].Kind is SiteKind.Shelf or SiteKind.Roof) continue;
                if (observer && (sites[shoulder].Feet - observer.position).sqrMagnitude < 1.1f) return;
                routeBudget--;
                if (!PrepareRoute(bird, sites[shoulder], id)) continue;
                visited = true;
                release = false;
                Depart(id, shoulder, distanceSquared);
                break;
            }
        }

        private void Depart(int id, int target, float distanceSquared)
        {
            var bird = birds[id];
            bird.Destination = target;
            bird.DepartureRotation = bird.Host.rotation;
            bird.Elapsed = 0f;
            bird.Ordinal++;
            if (target == shoulder) returnSite = bird.Site;
            else if (bird.Site == shoulder) returnSite = -1;
            sites[bird.Site].Occupant = -1;
            sites[target].Occupant = id;
            FlyingCount++;
            if (distanceSquared < 18f * 18f) Emit(id, wing, .25f);
        }

        private static float EaseAway(Vector3 position, Vector3 shoulderPoint) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.085f, .53f, Vector3.Distance(position, shoulderPoint)));
    }
}
