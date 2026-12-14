using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    // Survey once, not each time a bank streams in. A room cannot acquire a
    // different household, flock or chore when seen from the Home balcony.
    internal sealed class CityFacadeLifePlan
    {
        internal readonly struct Visit
        {
            internal readonly int Role;
            internal readonly string Slot;
            internal Visit(int role, string slot) { Role = role; Slot = slot; }
        }

        internal readonly struct Flight
        {
            internal readonly Vector3 Start, End;
            internal Flight(Vector3 start, Vector3 end) { Start = start; End = end; }
        }

        private static readonly ConditionalWeakTable<CityLayout, CityFacadeLifePlan> Plans = new();
        internal static CityFacadeLifePlan For(CityLayout layout) =>
            Plans.GetValue(layout, static key => new CityFacadeLifePlan(key));

        internal readonly Dictionary<Vector2Int, Visit> Visits = new();
        internal readonly Dictionary<Vector2Int, Flight> Flights = new();

        private CityFacadeLifePlan(CityLayout layout)
        {
            // The first floor alone has operable cut-through doors. Reserve
            // the opposite one to the smoker and respect permanent airers.
            var occupied = new Dictionary<Vector2Int, string>();
            foreach (var smoker in CityBalconySmokerPlan.CreateCandidates(layout))
                occupied[smoker.LotCell] = smoker.BalconySlotStableId;

            var homes = new List<BuildingLot>();
            var spans = CityBalconyWashPlan.ForLayout(layout);
            foreach (var lot in layout.BuildingLots)
                if (ResidentialAddress.Applies(lot) && occupied.ContainsKey(lot.Cell)) homes.Add(lot);
            uint Rank(BuildingLot lot) => new ResidentialAddress(lot, layout.Seed).Key;
            homes.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            var provider = CityBuildingAssetProvider.LoadOrThrow();
            var templates = new Dictionary<int, CityBuildingAssetRegistry>();
            foreach (var lot in homes)
            {
                if (Visits.Count == 4) break;
                if (Visits.ContainsKey(lot.Cell)) continue;
                if (!templates.TryGetValue(lot.BuildingVariant, out var model))
                    templates.Add(lot.BuildingVariant, model = provider.GetPrefabOrThrow(
                        lot.District, lot.BuildingVariant).GetComponent<CityBuildingAssetRegistry>());
                var pose = CityBuildingPrototypePlacement.ResolveCityPose(lot, model);
                foreach (var deck in model.BalconySlots)
                {
                    if (deck.Floor != 1 || deck.StableId == occupied[lot.Cell]) continue;
                    Vector3 centre = pose.TransformPoint(deck.LocalNpcDock + Vector3.up * .94f);
                    bool busy = false;
                    foreach (var line in spans)
                        if ((line.Start-centre).sqrMagnitude < 3.6f || (line.End-centre).sqrMagnitude < 3.6f)
                        { busy = true; break; }
                    if (!busy) Visits.Add(lot.Cell, new Visit(Visits.Count, deck.StableId));
                    break;
                }
            }

            // Flights span a single open street between opposite flat eaves.
            // Both endpoints must be close to the same frontage normal.
            var used = new HashSet<Vector2Int>();
            foreach (var lot in homes)
            {
                if (Flights.Count == 3) break;
                if (used.Contains(lot.Cell)) continue;
                var p = CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                var origin = Eave(lot);
                foreach (var other in homes)
                {
                    if (lot == other || used.Contains(other.Cell) ||
                        Vector3.Dot(lot.FacadeForward, other.FacadeForward) > -.99f) continue;
                    if ((lot.Center-other.Center).sqrMagnitude > 42f*42f) continue;
                    var end = Eave(other);
                    Vector3 span = end - origin;
                    float distance = Vector3.Dot(span, lot.FacadeForward);
                    if (distance < 8 || distance > 18 || Mathf.Abs(span.y) > 4 ||
                        Mathf.Abs(Vector3.Dot(span, p.Rotation * Vector3.right)) > 3) continue;
                    Flights.Add(lot.Cell, new Flight(Quaternion.Inverse(p.Rotation) * (origin-p.Position),
                        Quaternion.Inverse(p.Rotation) * (end-p.Position)));
                    used.Add(lot.Cell);
                    used.Add(other.Cell);
                    break;
                }
            }
        }

        private static Vector3 Eave(BuildingLot lot)
        {
            var envelope = CityBuildingAssetProvider.GetExpectedEnvelope(lot.District, lot.BuildingVariant);
            return CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot)
                .TransformPoint(new Vector3(0, envelope.y - 1.02f, envelope.z * .5f - 1.39f));
        }

        internal static float Ramp(float from, float to, float seconds) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, seconds));

        // Integrated trapezoid: the rotor coasts to rest without jumping
        // backwards when a shift ends. n is an unwrapped daily time.
        internal static float RotorAngle(float n, float start, float end, float degreesPerSecond)
        {
            const float ramp = 7f;
            float t = Mathf.Clamp(n - start, 0, end - start);
            float tail = end - start - t;
            float turns = t < ramp ? t*t/(2*ramp) : tail < ramp ?
                end-start-ramp-tail*tail/(2*ramp) : t-ramp*.5f;
            return Mathf.Repeat(turns * degreesPerSecond, 360f);
        }
    }
}
