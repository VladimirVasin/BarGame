using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static BarPromenade.CityFacadeLifePlan;

namespace BarPromenade
{
    // Only loaded fronts register. The active wind field samples the clock and
    // observer once; no building performs a camera search or weather query.
    [DisallowMultipleComponent]
    public sealed partial class CityFacadeLife : MonoBehaviour
    {
        private static readonly List<CityFacadeLife> Sites = new();
        private static readonly Dictionary<string, MeshFilter> Parts = new(StringComparer.Ordinal);
        private static readonly int Clock = Shader.PropertyToID("_CityHouseClock");
        private static Camera observer;
        private static GameObject pigeon;
        private static Material plumage, paneGlass;
        private static int lastFrame = -1;
        private CityBuildingAssetRegistry building;
        private CityBuildingBalconySlot deck;
        private CityBuildingWindowSlot window;
        private uint key;
        private int role;
        private Flight? flight;
        private Vector3 focus, outlet, spout;
        private bool boiler, cobbler, laundry, gutter;
        private float plantOpen = 1680, plantClose = 4080;
        private Transform details, vent, board, flashing, transom, roomFan;
        private float nextVentDust;
        private ParticleSystem steam;
        private ParticleSystem.Particle[] puffs;
        private float nextFrame;
        private bool refresh;

        public bool IsWorkshop { get; private set; }
        public bool IsResidence => building && building.District == CityDistrictKind.Residential;
        public bool IsBalcony => deck != null;
        public bool IsExtractor { get; private set; }
        public bool HasBirds => flight.HasValue;
        public bool IsPresented => details && details.gameObject.activeSelf && isActiveAndEnabled;
        public Vector3 Focus => transform.TransformPoint(focus);
        public Vector3 Outward => IsWorkshop ? -transform.right : cobbler ? transform.right : transform.forward;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ReleaseRoomAudio();
            Sites.Clear();
            Parts.Clear();
            observer = null;
            pigeon = null;
            paneGlass = null;
            lastFrame = -1;
            if (plumage) Destroy(plumage);
            plumage = null;
        }

        internal static void Attach(CityBuildingAssetRegistry registry, CityLayout layout, BuildingLot lot)
        {
            if (layout == null) return;
            if (ResidentialAddress.Applies(lot))
            {
                CityFacadeLifePlan plan = For(layout);
                uint seed = new ResidentialAddress(lot, layout.Seed).Key;
                bool chore = plan.Visits.TryGetValue(lot.Cell, out Visit visit);
                bool flock = plan.Flights.TryGetValue(lot.Cell, out Flight path);
                if (!chore && !flock && seed % 3u == 0) return;
                var site = registry.gameObject.AddComponent<CityFacadeLife>();
                site.key = seed;
                site.cell = lot.Cell;
                site.building = registry;
                site.lowerHome = CityResidentialBank.Applies(layout, lot);
                if (flock) site.flight = path;
                if (chore)
                    foreach (var balcony in registry.BalconySlots)
                        if (balcony.StableId == visit.Slot) { site.deck = balcony; site.role = visit.Role; break; }
                site.ChoosePane();
                if (seed % 5u == 1)
                {
                    site.gutter = true;
                    Vector3 lip = new(registry.FrontageWidth * .22f, registry.RoofAttachmentBounds.min.y + .18f,
                        registry.Depth * .5f - 1.2f);
                    site.outlet = lip;
                    CityRainRunoffSite.AddLocalOutlet(registry.transform, lip + new Vector3(0, -.072f, .164f),
                        new Vector3(0, -1, .18f), .033f);
                }
                return;
            }
            if (!lot.HasFunctionalIndustrialPurpose) return;
            CityIndustrialPlan.Site works = CityIndustrialLife.Attach(registry.transform, layout, lot);
            if (lot.IndustrialPurpose == CityIndustrialPurpose.BoilerHouse)
            {
                var site = registry.gameObject.AddComponent<CityFacadeLife>();
                site.key = registry.WindowScheduleSeed;
                site.boiler = true;
                site.AssignHours(works);
                site.spout = site.focus = new Vector3(-5.9f, registry.Height, registry.Depth * .5f - .60f);
            }
            if (lot.IndustrialPurpose is CityIndustrialPurpose.CompressorHouse or CityIndustrialPurpose.ColdStorage)
            {
                float height = registry.RoofAttachmentBounds.min.y +
                    (lot.IndustrialPurpose == CityIndustrialPurpose.CompressorHouse ? .38f : .40f);
                Vent(registry.transform, new Vector3(2.3f, height, registry.Depth * .5f - .79f), false, works);
            }
        }

        private void AssignHours(CityIndustrialPlan.Site site)
        {
            if (site == null) return;
            plantOpen = (float)(site.Opens / GameTimeState.GameMinutesPerRealSecond);
            plantClose = (float)((site.Opens + CityResidentWorkday.ShiftLength) / GameTimeState.GameMinutesPerRealSecond);
        }

        internal static void Vent(Transform parent, Vector3 foot, bool atLaundry, CityIndustrialPlan.Site works = null)
        {
            var site = parent.gameObject.AddComponent<CityFacadeLife>();
            site.key = parent.TryGetComponent<CityBuildingAssetRegistry>(out var house) ? house.WindowScheduleSeed : 7u;
            site.laundry = atLaundry;
            site.AssignHours(works);
            site.IsExtractor = true;
            site.outlet = site.focus = foot + Vector3.up * .651f;
            site.spout = site.outlet + new Vector3(0, .46f, -.34f);
        }

        internal static void Cobbler(Transform parent)
        {
            var site = parent.gameObject.AddComponent<CityFacadeLife>();
            site.cobbler = true;
            site.focus = new Vector3(1.146f, 2.594f, -3.56f);
        }

        private void ChoosePane()
        {
            // Recheck after terrain clipping. A buried window cannot own a leaf.
            window = null;
            foreach (var pane in building.WindowSlots)
            {
                var bit = 1UL << pane.Uv2SlotId;
                if (pane.Side != "Front" || pane.OpeningKind != CityBuildingOpeningKind.Window ||
                    (bit & building.GroundedWindowMask) != 0) continue;
                window ??= pane;
                if ((bit & building.GuaranteedWindowMask) != 0) { window = pane; break; }
            }
            focus = deck != null ? deck.LocalNpcDock + Vector3.up : window?.LocalCenter ?? Vector3.up * 2f;
        }

        private static Transform Group(Transform parent, string label, Vector3 position)
        {
            var node = new GameObject(label).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        private static Transform Part(Transform parent, string name, string surface, Vector3 position = default)
        {
            if (Parts.Count == 0)
            {
                var template = Resources.Load<GameObject>("City/FacadeLife");
                paneGlass = Resources.Load<Material>("Housing/FrontageGlass");
                if (!template) throw new InvalidOperationException("Missing City facade fittings");
                foreach (var part in template.GetComponentsInChildren<MeshFilter>(true)) Parts.Add(part.name, part);
            }
            var source = Parts[name];
            var wrapper = Group(parent, name, position);
            var model = Group(wrapper, "Imported", Vector3.zero);
            model.localRotation = source.transform.rotation;
            model.localScale = source.transform.lossyScale;
            model.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = model.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface == "Glass" ? paneGlass :
                CityPortAssetProvider.GetSurfaceMaterial(surface);
            renderer.shadowCastingMode = surface == "Glass" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            return wrapper;
        }

        private void OnEnable()
        {
            Sites.Add(this);
            refresh = true;
        }
        private void OnDisable()
        {
            Sites.Remove(this);
            if (audibleRoom == this) ReleaseRoomAudio();
            // Parent deactivation already disables the resident, doors and
            // presentation rig. Never reactivate children during bank unload.
            if (gameObject.activeInHierarchy && details) Hide();
            if (Sites.Count == 0) observer = null;
        }

        private void OnDestroy()
        {
            if (actor) NpcFootstepSources.Unregister(actor.transform);
        }

        internal static void Tick(Vector4 wind)
        {
            if (Sites.Count == 0 && !CityIndustrialLife.HasSites || lastFrame == Time.frameCount || CompositionDriver.IsComposing) return;
            lastFrame = Time.frameCount;
            if (!observer || !observer.isActiveAndEnabled) observer = Camera.main;
            if (!observer) { SilenceRoom(); return; }
            Vector3 eye = observer.transform.position;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            float seconds = (float)(minute / GameTimeState.GameMinutesPerRealSecond);
            float rain = GameWeatherRules.EvaluateCurrent().RainIntensity;
            float day = Ramp(320, 425, (float)minute) * Ramp(1430, 1260, (float)minute);
            Shader.SetGlobalVector(Clock, new Vector4(seconds, GameSessionState.GameDayIndex, day, rain));
            float now = Time.time;
            bool paused = GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning;
            Vector3 flow = new Vector3(wind.x, 0, wind.y) * wind.z;
            CityIndustrialLife.Tick(eye, minute, seconds, flow, now, paused);
            int roomBudget = 3;
            CityFacadeLife nearest = null;
            float radius = 11*11;
            for (int i = 0; i < Sites.Count; ++i)
            {
                var site = Sites[i];
                float distance = (eye-site.Focus).sqrMagnitude;
                float range = site.HasBirds || site.boiler || site.IsExtractor ? 52f : 34f;
                if (distance > (range+4f)*(range+4f))
                {
                    if (site.IsPresented) site.Hide();
                    continue;
                }
                if (!site.IsPresented && distance > range*range) continue;
                if (!paused && site.lowerHome && site.window != null && distance < 400)
                {
                    Vector3 offset = eye - site.transform.TransformPoint(site.window.LocalCenter);
                    if (offset.sqrMagnitude < radius && Vector3.Dot(offset, site.Outward) > 0)
                    {
                        radius = offset.sqrMagnitude;
                        nearest = site;
                    }
                }
                bool first = !site.IsPresented || site.refresh;
                if (!first && !paused && now < site.nextFrame) continue;
                if (!site.details)
                {
                    if (site.IsResidence && !site.IsBalcony && !site.HasBirds &&
                        distance > 144 && roomBudget-- <= 0) continue;
                    site.Build();
                }
                site.refresh = false;
                if (first)
                {
                    site.details.gameObject.SetActive(true);
                    site.ShowPassiveWorkshop(false);
                }
                if (paused && !first && site.lastSeconds == seconds && site.lastRain == rain) continue;
                site.lastSeconds = seconds;
                site.lastRain = rain;
                site.nextFrame = now + (distance > 625 ? .1f : distance > 144 ? .04f : 0f);
                site.Sample(seconds, rain, flow, distance);
            }
            if (nearest && nearest.transom) nearest.SoundRoom(seconds, rain);
            else SilenceRoom();
        }

        private float lastSeconds, lastRain;

        private void Hide()
        {
            door?.SetOpen(0f);
            ShowPassiveWorkshop(true);
            if (actor) actor.ReleaseAnimation();
            if (steam) steam.Clear();
            details.gameObject.SetActive(false);
        }

        private void Build()
        {
            details = Group(transform, "Street life", Vector3.zero);
            if (IsWorkshop) BuildWorkshop();
            if (IsResidence)
            {
                ChoosePane();
                if (window != null) BuildRoom();
                if (deck != null && (building.GroundedWindowMask & (3UL << deck.DoorSlotId)) == 0)
                    BuildBalcony();
            }
            if (flight.HasValue) BuildFlock();
            if (gutter)
            {
                Part(details, "Apron", "SteelService", outlet);
                flashing = Part(details, "Flashing", "Roof", outlet);
            }
            if (IsExtractor)
            {
                Part(details, "Outlet", "SteelDark", outlet);
                vent = Part(details, "Rotor", "SteelLight", outlet + Vector3.forward * .068f);
                vent.localScale = Vector3.one * 3f;
            }
            if (IsExtractor || boiler) CreateSteam();
            if (cobbler)
            {
                var bracket = Part(details, "Bracket", "SteelDark", focus);
                bracket.localRotation = Quaternion.Euler(0,90,0);
                board = Part(bracket, "Board", "Timber", new Vector3(0,0,.596f));
                Part(board, "Badge", "SteelService");
            }
        }

        private void BuildRoom()
        {
            var pane = window.LocalCenter;
            bool kitchen = (key & 1u) == 0;
            var inside = Group(details, "Room relief", pane + Vector3.forward*.032f);
            // Keep the original clear opening, outer bars and existing sill.
            inside.localScale = new Vector3(1, 1, .058f);
            if (kitchen)
            {
                Part(inside, "Kitchen", "Timber");
                Part(inside, "Crockery", "Plaster");
            }
            else
            {
                Part(inside, "FanStand", "SteelService", new Vector3(.055f, -.405f, .067f));
                roomFan = Part(inside, "Rotor", "SteelDark", new Vector3(.055f, -.405f, .109f));
            }
            transom = Part(details, "Transom", "SteelService", pane + new Vector3(0, .619f, .059f));
            Part(transom, "Pane", "Glass");
        }

        private void Sample(float seconds, float rain, Vector3 flow, float distance)
        {
            float t = seconds + key%97;
            if (IsWorkshop) SampleWorkshop(seconds);
            if (transom)
            {
                float f = Mathf.Repeat(t, 97f);
                float open = Ramp(0, 3f, f)*Ramp(63, 58f, f) * (1f-Ramp(.48f, .88f, rain)) *
                    Ramp(1440, 1480, seconds)*Ramp(5280, 5240, seconds);
                transom.localRotation = Quaternion.Euler(-24f*open, 0, 0);
                if (roomFan && CityPowerGrid.At(transform.position) > 0)
                    roomFan.localRotation = Quaternion.Euler(0, 0, RotorAngle(seconds, 1680, 5040, 310));
            }
            if (balcony) SampleBalcony(seconds, rain, flow, distance);
            if (flight.HasValue) SampleFlock(seconds);
            float gust = Vector3.Dot(flow, Outward);
            if (board) board.localRotation = Quaternion.Euler(0, 0,
                (Vector3.Dot(flow, transform.forward)*11f + Mathf.Sin(seconds*3.7f)*flow.magnitude*5f));
            if (flashing) flashing.localRotation = Quaternion.Euler(8f*Mathf.Abs(gust)*(.5f+.5f*Mathf.Sin(t*6.2f)), 0, 0);
            if (vent && CityPowerGrid.At(transform.position) > 0) vent.localRotation = Quaternion.Euler(0, 0, RotorAngle(seconds, laundry ? 1440 : plantOpen,
                laundry ? 5280 : plantClose, 193));
            if (steam)
            {
                float pulse = Mathf.Repeat(t, 23f);
                float active = laundry ? Ramp(1440,1452,seconds)*Ramp(5280,5274,seconds) :
                    Ramp(plantOpen,plantOpen+8,seconds)*Ramp(plantClose,plantClose-7,seconds);
                if (vent && active > .2f && rain < .01f && Time.time >= nextVentDust &&
                    CityPowerGrid.At(vent.position) > 0f)
                {
                    nextVentDust = Time.time + .37f;
                    LocalAir.Push(vent.position, transform.forward * .92f, 1.38f);
                    CityContactAir.Dust(vent.position + transform.forward * .075f, transform.forward * 2f + flow, .17f, 2);
                }
                Plume(t, flow, active * (laundry ? .4f : Ramp(0,1,pulse)*Ramp(7,4,pulse)));
            }
        }
    }
}
