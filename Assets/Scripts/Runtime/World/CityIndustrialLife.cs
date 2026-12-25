using System.Collections.Generic;
using UnityEngine;
using static BarPromenade.CityIndustrialModels;
using static BarPromenade.CityIndustrialPlan;

namespace BarPromenade
{
    // One observer, clock and gust from the facade driver. No local simulation
    // to catch up when a bank streams back in, including from the Home view.
    [DisallowMultipleComponent]
    internal sealed partial class CityIndustrialLife : MonoBehaviour
    {
        private static readonly List<CityIndustrialLife> Live = new();
        internal const string Lamp = "WorkBay";
        internal static bool HasSites => Live.Count != 0;
        internal Site Layout { get; private set; }
        internal Transform Station { get; private set; }
        internal Transform Carrier { get; private set; }
        internal bool Staffed => actor != null && actor.Body && actor.Body.gameObject.activeInHierarchy;
        private Vector3 focus;
        private Quarter area;
        private bool dock, refresh, wasPaused;
        private Transform fittings, load;
        private Transform[] fans;
        private float length, nextSample, lastTime = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear()
        {
            Live.Clear();
            ReleaseClips();
        }

        internal static Site Attach(Transform parent, CityLayout layout, BuildingLot lot)
        {
            if (!layout.SpatialPlan.IsCompactCoastal || !CityIndustrialPlan.For(layout).Sites.TryGetValue(lot, out Site site))
                return null;
            var life = parent.gameObject.AddComponent<CityIndustrialLife>();
            life.Layout = site;
            life.area = site.Area;
            life.focus = site.Bay + Vector3.up;
            // The staffed L-court alone has the second tool beside the fixed motor.
            if (site.Purpose == CityIndustrialPurpose.RepairWorkshop && site.Worker != null)
                ServiceProps.Place(parent, "Press", new Vector3(2.78f, 1.21f, -1f), -8f);
            if (site.Worker != null || site.Connection?.Carrier == true)
            {
                // Fixed lights are discovered before streaming. Retain a real
                // diffuser even where the detailed machinery has retired.
                bool rear = site.Purpose == CityIndustrialPurpose.RepairWorkshop;
                var frame = Node(parent, "Apron light", site.Bay);
                if (rear) frame.localRotation = Quaternion.Euler(0,180,0);
                var lamp = Place(frame, "BenchLamp", site.Area, new Vector3(0,2.39f,rear ? .91f : 1.31f), site.Purpose);
                var source = Node(lamp, CityNightAtmosphere.IndustrialTaskLightPrefix+Lamp, Vector3.down*.068f);
                source.localRotation = Quaternion.LookRotation(new Vector3(0,-1,-.79f), Vector3.forward);
            }
            return site;
        }

        internal static void Refrigeration(Transform parent, bool port)
        {
            var life = parent.gameObject.AddComponent<CityIndustrialLife>();
            life.dock = port;
            life.area = Quarter.Docks;
            life.focus = port ? new Vector3(-5,5.904f,-14.58f) : new Vector3(-4,4.944f,-2.88f);
            CityRainRunoffSite.AddLocalOutlet(parent,
                port ? new Vector3(-7.47f,1.72f,-11.59f) : new Vector3(-7.79f,.24f,7.26f),
                new Vector3(0,-.13f,.15f), .069f);
        }

        private void OnEnable()
        {
            Live.Add(this);
            refresh = true;
        }

        private void OnDisable()
        {
            Live.Remove(this);
            Hide();
            if (Live.Count == 0) ReleaseClips();
        }

        private void Hide()
        {
            if (Station) StopWorker();
            Silence();
            if (fittings) fittings.gameObject.SetActive(false);
            lastTime = -1;
        }

        internal static void Tick(Vector3 eye, double minute, float seconds, Vector3 wind, float now, bool paused)
        {
            int builds = 3;
            for (int i = 0; i < Live.Count; i++)
                Live[i].Present(eye, minute, seconds, wind, now, paused, ref builds);
        }

        private void Present(Vector3 eye, double minute, float seconds, Vector3 wind, float now, bool paused, ref int builds)
        {
            var centre = transform.TransformPoint(Layout == null ? focus : Vector3.up*3);
            float distance = (eye - centre).sqrMagnitude;
            bool visible = fittings && fittings.gameObject.activeSelf;
            if (distance > (visible ? 54*54 : 49*49))
            {
                if (visible) Hide();
                return;
            }
            if (!fittings)
            {
                if (distance > 20*20 && builds-- <= 0) return;
                Build();
            }
            if (!visible) fittings.gameObject.SetActive(true);
            float range = (eye - transform.TransformPoint(focus)).sqrMagnitude;
            bool near = range <= 29*29 || Station && Station.gameObject.activeSelf && range <= 33*33;
            if (Layout != null && near && !Station)
            {
                if (range > 14*14 && builds-- <= 0) return;
                BuildStation();
                refresh = true;
            }
            if (Station && Station.gameObject.activeSelf != near)
            {
                if (!near)
                {
                    StopWorker();
                    StopSound(voice);
                }
                Station.gameObject.SetActive(near);
                refresh = true;
            }
            if (visible && !refresh && wasPaused == paused &&
                (paused ? seconds == lastTime : now < nextSample && Mathf.Abs(seconds-lastTime) < .5f))
                return;
            refresh = false;
            nextSample = now + (range < 14*14 || Carrier ? 0 : range < 24*24 ? .04f : .12f);
            if (CityPowerGrid.At(transform.position) <= .05f)
            {
                Silence();
                return;
            }
            if (fans != null) Cool(seconds, range, paused);
            if (Carrier) Transport(eye, minute, seconds, paused);
            if (Station && near) SampleStation(minute, seconds, range, wind, paused);
            lastTime = seconds;
            wasPaused = paused;
        }

        private void Build()
        {
            fittings = Node(transform, "Industrial frontage");
            if (Layout == null)
            {
                Place(fittings, dock ? "Dock" : "Hall", area);
                fans = new Transform[3];
                for (int i = 0; i < fans.Length; i++)
                    fans[i] = Place(fittings, "Rotor", area, focus + Vector3.right*((i-1)*1.14f));
                return;
            }
            Place(fittings, $"Front{(int)Layout.Purpose}{Layout.Family}", area);
            var link = Layout.Connection;
            if (link == null) return;
            var span = Node(fittings, link.Carrier ? "Case conveyor" : "District heating", link.From);
            span.localRotation = Quaternion.LookRotation(link.To - link.From);
            length = Vector3.Distance(link.From, link.To);
            Place(span, link.Carrier ? "Rail" : "Mains", area).localScale = new Vector3(1,1,length);
            int intervals = Mathf.CeilToInt(length / (link.Carrier ? 1.6f : 2.5f));
            for (int i = 0; i <= intervals; i++)
                Place(span, link.Carrier ? "Rib" : "Sleeve", area,
                    Vector3.forward * Mathf.Lerp(.22f, length-.22f, (float)i/intervals));
            for (int i = 0; i < 2; i++)
            {
                var end = Place(span, "Support", area, Vector3.forward * (i * length));
                end.localRotation = Quaternion.Euler(0,i*180,0);
                if (link.Carrier) Place(end, "Terminal", area);
            }
            if (!link.Carrier) return;
            Carrier = Place(span, "Carrier", area);
            Place(Carrier, "Stitched", area, Vector3.down*.685f).localRotation = Quaternion.Euler(0,90,0);
            load = Place(Carrier, "Contents", area, Vector3.down*.685f);
        }

        private void Cool(float seconds, float range, bool paused)
        {
            // Cold storage keeps running overnight with staggered thermostats.
            for (int i = 0; i < fans.Length; i++)
            {
                float t = Mathf.Repeat(seconds + i*24, 90);
                fans[i].localRotation = Quaternion.Euler(0,0,CityFacadeLifePlan.RotorAngle(t,0,67,222));
            }
            FanSound(range, paused, seconds);
        }

        private void Transport(Vector3 eye, double minute, float seconds, bool paused)
        {
            var link = Layout.Connection;
            float t = link.Journey(minute);
            Carrier.localPosition = Vector3.forward * Mathf.Lerp(.85f, length-.85f, t);
            // Both load changes take place inside the terminal hoods.
            bool loaded = link.Payload(minute) == Cargo.Travelling;
            if (load.gameObject.activeSelf != loaded) load.gameObject.SetActive(loaded);
            float old = link.Journey(lastTime * GameTimeState.GameMinutesPerRealSecond);
            Contact(Carrier, 1, (t == 0 && old > 0) || (t == 1 && old < 1),
                (eye-Carrier.position).sqrMagnitude, seconds, paused, true);
        }
    }
}
