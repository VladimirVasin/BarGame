using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearCut;

namespace BarPromenade
{
    // Everything, including the broken glass, samples the same clock as the dance.
    // A seek back across the impact must put the bottle back together.
    internal sealed class NewYearWorkshop
    {
        internal const float Bump = 100.78f;
        private const float Release = Bump + .32f;
        private const float Radius = .0385f, Centre = .112f, Tilt = 22f, Gravity = 9.81f;
        private static readonly Vector3 Home = new(.42f, 0, -.31f);
        private static readonly Pose Launch = OnEdge(Release);
        private static readonly Vector3 LaunchCentre = Launch.position + Launch.rotation * (Centre * Vector3.up);
        private static readonly float Flight = Sqrt(2 * (LaunchCentre.y - Radius) / Gravity);
        internal static readonly float Impact = Release + Flight;

        private readonly Transform bench, label, spill;
        private readonly VodkaBottleView wine;
        private readonly Pose[] intact;
        private bool moving;

        internal NewYearWorkshop(Transform set, NewYearArt art)
        {
            bench = art.Place("Bench", set, Home);
            wine = VodkaBottleView.Create(set, InventoryItemId.WineBottle);
            wine.name = "Workshop wine";
            wine.enabled = false; // Refresh the gravity plane only while tipping.
            wine.SetOpened(true);
            wine.SetRemaining(.5f);

            // A low paper band leaves the meniscus visible from the front.
            var product = wine.GetComponentInChildren<SupermarketProductAssetRegistry>();
            label = new GameObject("Wine label").transform;
            label.SetParent(product.transform, false);
            var properties = new MaterialPropertyBlock();
            foreach (var part in product.Parts)
            {
                if (part.Role == "label") part.Renderer.transform.SetParent(label, true);
                if (part.Role is not ("liquid" or "liquid_surface")) continue;
                // Keep the gravity plane and bottle profile on both liquid meshes.
                // The glass cells keep their own green tint when they scatter.
                var red = NewYearArt.RedWine;
                red.a = part.Role == "liquid_surface" ? .96f : .9f;
                part.Renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", red);
                properties.SetColor("_Color", red);
                part.Renderer.SetPropertyBlock(properties);
            }
            label.localScale = new Vector3(1, .43f, 1);
            intact = new Pose[wine.GlassCells.Count];
            for (int i = 0; i < intact.Length; i++)
            {
                var cell = wine.GlassCells[i].transform;
                intact[i] = new Pose(cell.localPosition, cell.localRotation);
            }
            spill = art.Place("WineSpill", set, Vector3.zero);
            spill.gameObject.SetActive(false);
            var start = OnEdge(Bump);
            wine.transform.SetPositionAndRotation(start.position, start.rotation);
        }

        // The right feet stay on the floor as the left end lifts under the hand.
        internal static Pose Table(float song)
        {
            float t = song - Bump;
            float rock = Smooth(0, .14f, t) - Smooth(.14f, Release - Bump, t);
            var roll = Quaternion.AngleAxis(-2.6f * rock, Vector3.forward);
            var foot = .17f * Vector3.right;
            return new Pose(Home + .04f * Smooth(0, .18f, t) * Vector3.right + foot - roll * foot, roll);
        }

        internal static Vector3 Contact(float song)
        {
            var table = Table(song);
            return table.position + table.rotation * new Vector3(-.213f, .915f, .058f);
        }

        private static Pose OnEdge(float song)
        {
            var table = Table(song);
            float u = InverseLerp(Bump, Release, song);
            // As the bench rocks back, the bottle slides to the lip and tips on its rim.
            var tilt = Quaternion.AngleAxis(-Tilt * u * u, Vector3.forward);
            float x = .132f + .058f * u * u;
            var rim = Min(Radius, .19f - x) * Vector3.right;
            var bottom = new Vector3(x, .934f, .064f) + rim - tilt * rim;
            return new Pose(table.position + table.rotation * bottom, table.rotation * tilt);
        }

        private static Pose Falling(float song)
        {
            float t = Clamp(song - Release, 0, Flight);
            var spin = Quaternion.AngleAxis(-Lerp(Tilt, 90, t / Flight), Vector3.forward);
            var centre = LaunchCentre + t * new Vector3(.71f, -.5f * Gravity * t, .12f);
            return new Pose(centre - spin * (Centre * Vector3.up), spin);
        }

        internal void Show(float song)
        {
            if (song <= Bump && !moving) return;
            moving = song > Bump;
            var table = Table(song);
            bench.SetPositionAndRotation(table.position, table.rotation);
            var pose = song < Release ? OnEdge(song) : Falling(song);
            wine.transform.SetPositionAndRotation(pose.position, pose.rotation);
            bool broken = song >= Impact;
            bool wasBroken = spill.gameObject.activeSelf;
            if (broken != wasBroken)
            {
                spill.gameObject.SetActive(broken);
                label.gameObject.SetActive(!broken);
                wine.SetRemaining(broken ? 0 : .5f);
            }
            if (!broken)
            {
                wine.RefreshLiquid();
                if (!wasBroken) return;
            }
            float age = Max(0, song - Impact);
            if (broken)
            {
                spill.position = pose.position + new Vector3(Centre, -Radius, 0);
                float spread = Lerp(.15f, 1, Smooth(0, .23f, age));
                spill.localScale = new Vector3(spread, 1, spread);
            }
            for (int i = 0; i < intact.Length; i++)
            {
                var glass = wine.GlassCells[i];
                glass.transform.SetLocalPositionAndRotation(intact[i].position, intact[i].rotation);
                if (!broken) continue;
                // Reuse the original fracture cells. Keep the scatter low and inside the doorway.
                float angle = i * 2.4f;
                float speed = 1.18f + .18f * (i % 5);
                float t = Min(age, 2 * speed / Gravity);
                var drift = new Vector3(.14f + .68f * Cos(angle), speed - .5f * Gravity * t, .54f * Sin(angle));
                var part = glass.transform;
                part.RotateAround(glass.bounds.center, new Vector3(Cos(angle), 1, 0), (290 + 31*i) * t);
                float bottom = glass.bounds.min.y;
                float settle = bottom < 0 ? bottom : bottom * Smooth(0, .16f, t);
                part.position += t * drift - Vector3.up * settle;
            }
        }
    }
}
