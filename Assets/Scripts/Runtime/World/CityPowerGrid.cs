using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // Fractions of a game minute, independent of frame rate, streaming order and player position.
    internal static class CityPowerSchedule
    {
        internal const float Restore = 240f;
        internal const int Branches = 32;
        internal static float Delay(int branch, int day)
        {
            uint seed = unchecked((uint)(branch * 73856093 ^ day * 19349663));
            return branch == 0 ? 0 : (branch + ((seed >> 5) & 7) / 10f) * .116f;
        }

        internal static float Voltage(double minute, int branch, int day)
        {
            if (minute >= 1439)
            {
                float t = (float)(minute - 1439);
                return 1f - .39f * Mathf.Clamp01(1f - Mathf.Abs(t - .38f) * 8);
            }
            if (minute >= 245) return 1;
            if (minute >= 4 && minute < Restore) return 0;
            float delay = Delay(branch, day);
            float local = (float)minute - delay;
            if (minute < Restore)
            {
                if (local <= 0) return 1;
                // One failed recovery followed by the lamp's afterglow.
                if (local < .06f) return Mathf.Lerp(1, .23f, local / .06f);
                if (local < .10f) return Mathf.Lerp(.23f, .60f, (local - .06f) / .04f);
                return .60f * Mathf.Clamp01(1 - (local - .10f) / .18f);
            }
            float rise = (float)(minute - Restore) - delay * 1.18f;
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01(rise / .36f));
        }
    }

    // Distinct instances for retained interiors and the street. No changes to the day/night
    // clock or the original demand of an appliance. The same physical service feeds a balcony.
    [DefaultExecutionOrder(-400)]
    internal sealed class CityPowerGrid : MonoBehaviour
    {
        private static readonly Dictionary<Scene, CityPowerGrid> Grids = new();
        private readonly Dictionary<Vector2Int, int> taps = new();
        private readonly float[] power = new float[CityPowerSchedule.Branches];
        private readonly List<Pane> panes = new();
        private readonly List<(Renderer jet, AudioSource voice, int line)> pumps = new();

        internal static void Pump(Renderer jet, AudioSource voice = null)
        {
            var grid = Active;
            if (!grid) return;
            int line = grid.Branch(jet.bounds.center);
            grid.pumps.Add((jet, voice, line));
            jet.forceRenderingOff = grid.power[line] < .05f;
            if (voice) voice.mute = jet.forceRenderingOff;
        }

        private MaterialPropertyBlock properties;
        private static readonly int Loss = Shader.PropertyToID("_CityGridLoss");
        private BuildingLot home;
        private bool interior;
        private int room;
        private int previousStep = int.MinValue, previousDay = -1;
        private int dirtyFrame = -1;
        private uint dirtyLines;
        internal static int Revision { get; private set; }
        internal static CityPowerGrid Active
        {
            get
            {
                Grids.TryGetValue(SceneManager.GetActiveScene(), out var grid);
                return grid;
            }
        }
        internal static CityPowerGrid ForScene(Scene scene) =>
            Grids.TryGetValue(scene, out var grid) ? grid : null;
        internal bool MusicPowerRestored => !interior || power[room] > 0f;
        internal static float Room => Active is { } g ? g.power[g.room] : 1;
        internal static float At(Vector3 p) => Active is { } g ? g.power[g.Branch(p)] : 1;
        internal static int Line(Vector3 p) => Active is { } g ? g.Branch(p) : 0;
        internal static float Supply(int line) => Active is { } g ? g.power[line] : 1;
        internal static bool Changed(int line)
        {
            var grid = Active;
            return !grid || grid.dirtyFrame != Time.frameCount || (grid.dirtyLines & (1u << line)) != 0;
        }

        internal static void Install(Component owner, CityLayout layout = null)
        {
            Scene scene = owner.gameObject.scene;
            if (Grids.ContainsKey(scene)) return;
            var grid = owner.gameObject.AddComponent<CityPowerGrid>();
            Grids[scene] = grid;
            grid.properties = new MaterialPropertyBlock();
            grid.interior = scene.name != SceneIds.City;
            if (layout == null)
                layout = CityLayoutCache.GetLayoutForBarSelection(CityBlueprintCatalog.Resolve(
                    GameSessionState.CityBlueprintId), CityGenerationSettings.Default, GameSessionState.CitySeed);
            grid.Bind(layout, scene.name);
            if (grid.interior) owner.gameObject.AddComponent<CityIndoorPower>();
            grid.Refresh();
            owner.gameObject.AddComponent<CityPowerSound>().Initialize(grid.station, grid.interior, grid.room);
        }

        private Vector3 station;
        private static Vector2Int Cell(Vector3 p) => new(Mathf.RoundToInt(p.x / 16f), Mathf.RoundToInt(p.z / 16f));
        private int Branch(Vector3 point)
        {
            if (home != null) point = PlayerHomeBalconyGeometry.ToCityWorld(home, point);
            else if (interior) return room;
            return WorldLine(point);
        }

        private int WorldLine(Vector3 p)
        {
            var key = Cell(p);
            if (taps.TryGetValue(key, out int line)) return line;
            // Unwired furniture shares the nearest street section. West works, docks,
            // housing, then both climbs. No randomness tied to scene load order.
            int phase = p.z < -180 ? 24 + Mathf.Clamp(Mathf.FloorToInt((-p.z - 180) / 34), 0, 7)
                : p.z > 122 ? 8 + Mathf.Clamp((key.x + 12) / 6, 0, 3)
                : p.x < 0 ? Mathf.Clamp((key.y + 10) / 3, 0, 7)
                : 12 + Mathf.Clamp((key.x + 1) / 3 + (key.y + 10) / 3, 0, 11);
            return phase;
        }

        private void Bind(CityLayout layout, string scene)
        {
            var plan = CityCoastalInfrastructurePlan.ForLayout(layout);
            if (plan.IsEnabled)
            {
                station = plan.Facilities[0].Position;
                taps[Cell(station)] = 0;
                foreach (var span in plan.CableSpans)
                    if (span.IsServiceDrop) taps[Cell(span.End)] = WorldLine(span.Start);
                var feeds = new Dictionary<string,int>();
                foreach (var service in plan.ServiceConnections)
                {
                    if (string.IsNullOrEmpty(service.SuppliedById) ||
                        !feeds.TryGetValue(service.SuppliedById, out int branch))
                        branch = WorldLine(service.End);
                    feeds[service.StableId] = branch;
                    taps[Cell(service.End)] = branch;
                }
            }
            room = WorldLine(layout.PlayerHome.Center);
            if (scene == SceneIds.HomeInterior) home = layout.PlayerHome;
            if (scene == SceneIds.SupermarketInterior) room = WorldLine(layout.Supermarket.Center);
            if (scene == SceneIds.BarInterior)
                foreach (var lot in layout.BuildingLots)
                    if (lot.IsBar && lot.BarId == GameSessionState.ActiveBarId) room = WorldLine(lot.Center);
        }

        private readonly struct Pane
        {
            internal readonly Renderer Glass;
            internal readonly int Branch;
            internal Pane(Renderer glass, int branch) { Glass = glass; Branch = branch; }
        }

        internal static int Window(Renderer glass, Vector3 cityPoint, MaterialPropertyBlock block)
        {
            var g = Active;
            if (!g) return -1;
            int line = g.WorldLine(cityPoint);
            g.panes.Add(new Pane(glass, line));
            block.SetFloat(Loss, 1 - g.power[line]);
            return line;
        }

        private void Update() => Refresh();
        internal void Refresh()
        {
            double minute = GameSessionState.GameTimeOfDayMinutes;
            int day = GameSessionState.GameDayIndex;
            int step = minute >= 245 && minute < 1439 ? -1 : minute >= 4 && minute < 240 ? -2 : (int)(minute * 48);
            if (previousStep == step && previousDay == day) return;
            previousStep = step;
            previousDay = day;
            uint dirty = 0;
            for (int i = 0; i < power.Length; i++)
            {
                float voltage = CityPowerSchedule.Voltage(minute, i, day);
                if (power[i] == voltage) continue;
                power[i] = voltage;
                dirty |= 1u << i;
            }
            if (dirty == 0) return;
            dirtyFrame = Time.frameCount;
            dirtyLines = dirty;
            Revision++;
            for (int i = pumps.Count - 1; i >= 0; i--)
            {
                var pump = pumps[i];
                if (!pump.jet) { pumps.RemoveAt(i); continue; }
                pump.jet.forceRenderingOff = power[pump.line] < .05f;
                if (pump.voice) pump.voice.mute = pump.jet.forceRenderingOff;
            }
            for (int i = panes.Count - 1; i >= 0; i--)
            {
                var pane = panes[i];
                if (!pane.Glass) { panes.RemoveAt(i); continue; }
                if ((dirty & (1u << pane.Branch)) == 0) continue;
                pane.Glass.GetPropertyBlock(properties);
                properties.SetFloat(Loss, 1 - power[pane.Branch]);
                pane.Glass.SetPropertyBlock(properties);
            }
        }

        private void OnDestroy()
        {
            Grids.Remove(gameObject.scene);
            Revision++;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGrids() { Grids.Clear(); Revision = 0; }
    }
}
