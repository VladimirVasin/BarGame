using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Keep stable roots for speakers and reflections across day changes and district sleep.</summary>
    [DisallowMultipleComponent]
    public sealed class CityArchShelterDayController : MonoBehaviour
    {
        private IReadOnlyList<CityArchShelterNpcAnchorDescriptor> anchors;
        private IReadOnlyList<Transform> roots;
        private CityArchShelterActor[] cast;
        private CityArchShelterKit kit;
        private (Transform root, int day)[] furnishings;
        private CityArchShelterTea tea;
        private BoxCollider standCollider;
        private Transform stairChain;
        private Transform visitor;
        private Rect chainedArea;
        private bool waitingForExit;
        private CityArchShelterResidentProvider poses;
        private MaterialPropertyBlock finishes;
        private Camera viewer;
        private int appliedDay;
        private float clock, elapsed, steamClock, attention;
        internal const float HushAt = .7f;
        internal float ReactionSeconds { get; private set; }
        private readonly Transform[] company = new Transform[6];
        private Transform host;
        private int companySize;
        private Vector3 lastHostTarget;
        private Bounds passage;
        private CityArchShelterArgument argument;
        internal float MotionSeconds => clock;
        internal CityArchShelterArgument Argument => argument;

        internal void StartLine(int speaker, int partner, float duration)
        {
            argument = speaker != partner && appliedDay >= 2
                ? new CityArchShelterArgument(appliedDay, speaker, partner, clock, duration)
                : default;
        }

        internal void EndLine() => argument = default;
        private Vector3 eyeTarget;
        public bool Watching { get; private set; }

        internal void Initialize(CityArchShelterPlan plan,
            IReadOnlyList<Transform> residents, CityArchShelterKit fittings, CityArchShelterTea stand,
            BoxCollider collider, CityArchShelterResidentProvider poseSource)
        {
            finishes = new MaterialPropertyBlock();
            anchors = plan.NpcAnchors;
            var footprint = plan.Placement.PassageFootprint;
            passage.SetMinMax(new Vector3(footprint.xMin, plan.Steps.LowerSurfaceY - .5f, footprint.yMin),
                new Vector3(footprint.xMax, plan.Platform.SurfaceY + 2f, footprint.yMax));
            roots = residents;
            kit = fittings;
            tea = stand;
            standCollider = collider;
            stairChain = PlaceBarrier(plan.StairChain);
            chainedArea = plan.ChainedArea;
            furnishings = new (Transform, int)[plan.Covers.Count];
            for (int i = 0; i < furnishings.Length; i++)
                furnishings[i] = (PlaceBarrier(plan.Covers[i]), plan.Covers[i].Day);
            poses = poseSource;
            cast = new CityArchShelterActor[anchors.Count];
            Refresh();
        }

        private Transform PlaceBarrier(CityArchShelterCover cover)
        {
            var prop = kit.Place(transform, cover.Group);
            prop.position = cover.Base;
            var box = prop.gameObject.AddComponent<BoxCollider>();
            box.center = cover.Bounds.center - cover.Base;
            box.size = cover.Bounds.size;
            return prop;
        }

        internal void BindVisitor(Transform hero)
        {
            visitor = hero;
            RefreshChain();
        }

        private bool VisitorOnLanding() => visitor &&
            chainedArea.Contains(new Vector2(visitor.position.x, visitor.position.z));

        private void RefreshChain()
        {
            bool closed = appliedDay >= CityArchShelterPlan.ChainDay;
            waitingForExit = closed && VisitorOnLanding();
            stairChain.gameObject.SetActive(closed && !waitingForExit);
        }

        private void OnEnable()
        {
            if (roots != null) Refresh();
        }

        internal bool Observe(Transform hero, float step = 0)
        {
            bool inside = companySize > 0 && hero && passage.Contains(hero.position);
            if (inside) eyeTarget = hero.position + Vector3.up * 1.55f;
            if (inside != Watching)
            {
                Watching = inside;
                if (inside) ReactionSeconds = 0;
                tea.Hush(inside);
            }
            if (inside) ReactionSeconds = Mathf.Min(2.4f, ReactionSeconds + step);
            return inside;
        }

        private void OnDisable()
        {
            Watching = false;
            attention = ReactionSeconds = 0;
            if (tea) tea.Hush(false);
        }

        private void Update()
        {
            if (appliedDay != GameSessionState.CalendarAppearanceDayNumber) Refresh();
            if (waitingForExit && !VisitorOnLanding())
            {
                waitingForExit = false;
                stairChain.gameObject.SetActive(true);
            }
            if (GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning) return;
            elapsed += Time.deltaTime;
            if (elapsed < 1f / 30f) return;
            if (!viewer) viewer = Camera.main;
            if (viewer && (viewer.transform.position - tea.transform.position).sqrMagnitude > 30f * 30f &&
                elapsed < .25f) return;
            steamClock += elapsed;
            attention = Mathf.MoveTowards(attention, Watching ? 1 : 0, elapsed * 2.6f);
            if (!Watching) clock += elapsed;
            elapsed = 0;
            Sample(clock);
        }

        private void Refresh()
        {
            EndLine();
            bool wasClosed = appliedDay >= CityArchShelterPlan.ChainDay;
            appliedDay = GameSessionState.CalendarAppearanceDayNumber;
            // Changing between closed days must never open the chain for a visitor leaning on it.
            if (!wasClosed || appliedDay < CityArchShelterPlan.ChainDay) RefreshChain();
            if (appliedDay >= CityArchShelterPlan.ChainDay) kit.LightTerrace(stairChain, appliedDay);
            standCollider.enabled = appliedDay >= CityArchShelterTea.StandDay;
            companySize = 0;
            if (appliedDay == 1)
            {
                Observe(null);
                attention = ReactionSeconds = 0;
            }
            tea.SetDay(appliedDay);
            kit.LightTerrace(tea.transform, appliedDay);
            foreach (var (root, day) in furnishings)
            {
                root.gameObject.SetActive(appliedDay >= day);
                if (appliedDay >= day) kit.LightTerrace(root, appliedDay);
            }
            for (int i = 0; i < roots.Count; i++)
            {
                var slot = anchors[i];
                bool present = appliedDay >= slot.FirstDayNumber;
                Transform root = roots[i];
                if (present) root.gameObject.SetActive(true);
                // Speech registers its three head anchors once, even when the speakers arrive later.
                if (cast[i] == null && (slot.HasAuthoredLoop || present))
                    cast[i] = new CityArchShelterActor(root, slot, kit, tea, poses);
                if (!present) root.gameObject.SetActive(false);
                else
                {
                    cast[i].RestoreFinishes(finishes);
                    kit.LightTerrace(root, appliedDay);
                    if (slot.Stage == CityArchShelterNpcStageKind.StandingWarmer) host = root;
                    else company[companySize++] = cast[i].Face;
                }
            }
            // Sort once by bearing across the terrace, independent of population ID order.
            for (int i = 1; i < companySize; i++)
            {
                Transform next = company[i];
                int j = i;
                while (j > 0 && Bearing(company[j - 1]) > Bearing(next))
                {
                    company[j] = company[j - 1];
                    j--;
                }
                company[j] = next;
            }
            Sample(clock);
        }

        private float Bearing(Transform face)
        {
            Vector3 offset = face.position - host.position;
            return Mathf.Atan2(offset.x, offset.z);
        }

        private Vector3 AddressCompany()
        {
            if (ReactionSeconds >= 2.4f) return eyeTarget;
            var origin = host.position + Vector3.up * 1.54f;
            float sweep = Mathf.InverseLerp(.48f, 1.45f, ReactionSeconds) * (companySize - 1);
            int first = (int)sweep;
            var from = company[first].position - origin;
            var to = company[Mathf.Min(first + 1, companySize - 1)].position - origin;
            var direction = Vector3.Slerp(from.normalized, to.normalized, sweep - first);
            float turn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.9f, 2.4f, ReactionSeconds));
            return origin + Vector3.Slerp(direction, (eyeTarget - origin).normalized, turn) *
                Mathf.Lerp(3f, Vector3.Distance(eyeTarget, origin), turn);
        }

        internal void Sample(float seconds)
        {
            kit.Flex(steamClock);
            float weight = Mathf.SmoothStep(0, 1, attention);
            if (tea.isActiveAndEnabled)
            {
                tea.Sample(steamClock);
                tea.Tune(seconds, weight);
            }
            if (Watching) lastHostTarget = AddressCompany();
            float finger = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, HushAt, ReactionSeconds)) *
                           Mathf.SmoothStep(1, 0, Mathf.InverseLerp(1.4f, 1.9f, ReactionSeconds));
            for (int i = 0; i < cast.Length; i++)
            {
                if (!roots[i].gameObject.activeInHierarchy) continue;
                bool leader = roots[i] == host;
                cast[i].Sample(seconds, leader ? lastHostTarget : eyeTarget, weight, argument,
                    leader ? finger * weight : 0);
            }
        }
    }
}
