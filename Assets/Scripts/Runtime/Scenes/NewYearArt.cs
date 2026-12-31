using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // Fixed-metre wrappers for the passive film props. Each finish is allocated once per shoot.
    internal sealed class NewYearArt : IDisposable
    {
        internal static readonly Color RedWine = new(.89f, .035f, .085f);
        private const int JetSegments = 6;
        private readonly Dictionary<string, Material> finishes = new();
        private readonly Dictionary<string, GameObject> templates = new();

        internal Transform Place(string id, Transform parent, Vector3 localPosition, float yaw = 0f)
        {
            if (!templates.TryGetValue(id, out var template))
            {
                template = Resources.Load<GameObject>("NewYearSet/" + id);
                if (!template) throw new InvalidOperationException("Missing holiday model " + id);
                templates.Add(id, template);
            }

            var root = new GameObject(id).transform;
            root.SetParent(parent, false);
            root.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(0f, yaw, 0f));
            var model = Object.Instantiate(template, root, false);
            // Fill pivots are children 1..3, above the model at index 0.
            if (id == "Glass")
            {
                Pivot(root, "Bowl", .048f);
                Pivot(root, "Waist", .063f);
                Pivot(root, "Surface", .082f);
            }
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = part.name;
                int split = name.IndexOf("__", StringComparison.Ordinal);
                string key = name.Substring(0, split);
                // The table has one fused placeholder for all six flames.
                if (id=="Table" && key=="LampHoney")
                {
                    part.enabled=false;
                    continue;
                }
                if (id == "Glass")
                {
                    int layer = key switch
                    {
                        "ChampagneFoot" => 1,
                        "ChampagneWaist" => 2,
                        "Champagne" or "LampHoney" => 3,
                        _ => 0
                    };
                    if (layer != 0) part.transform.SetParent(root.GetChild(layer), true);
                    if (layer == 1 || layer == 2) key = "Champagne";
                }
                if (key == "Crystal")
                    part.sharedMaterial = BarDrinkServiceResources.GlassMaterial;
                else
                {
                    if (!finishes.TryGetValue(key, out var surface))
                    {
                        surface = Finish(key, name.Substring(split + 2));
                        finishes.Add(key, surface);
                    }
                    part.sharedMaterial = surface;
                }
                if (key.StartsWith("Lamp", StringComparison.Ordinal) || key is "Crystal" or "Champagne" or "WineSpill")
                    part.shadowCastingMode = ShadowCastingMode.Off;
                // Animate these pivots in metres, outside the FBX axis conversion.
                if (key is "Pom" or "HourHand" or "MinuteHand" or "SecondHand")
                {
                    part.transform.SetParent(root, true);
                    part.name = key;
                }
            }
            if (id == "Stream")
            {
                var first = Pivot(root, "Jet", 0f);
                model.transform.SetParent(first, false);
                for (int i = 1; i < JetSegments; i++)
                    Object.Instantiate(first, root, false);
                root.gameObject.SetActive(false);
            }
            return root;
        }

        // Miniatures share the topper's facets. Light both faces so the
        // karaoke pointer stays legible from the dark bar to the snow.
        internal Transform GoldStar(Transform parent, string name)
        {
            var star = Place("TransitionStar", parent, Vector3.zero);
            star.name = name;
            if (!finishes.TryGetValue("LampDial", out var cream))
                finishes.Add("LampDial", cream = Finish("LampDial", "Metal"));
            foreach (var part in star.GetComponentsInChildren<MeshRenderer>())
            {
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.sharedMaterial = part.name.StartsWith("Paint__", StringComparison.Ordinal)
                    ? cream : finishes["LampHoney"];
            }
            star.gameObject.SetActive(false);
            return star;
        }

        private static Transform Pivot(Transform parent, string name, float y)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = Vector3.up * y;
            return pivot;
        }

        // A cylindrical fill would intersect the tapered foot of the bowl.
        // Each layer's surface follows the inner radius up to the next shoulder.
        internal static void Fill(Transform glass, float fill)
        {
            float level = .048f + .067f * Mathf.Clamp01(fill);
            Layer(glass.GetChild(1), Mathf.InverseLerp(.048f, .063f, level), .011f / .032f);
            Layer(glass.GetChild(2), Mathf.InverseLerp(.063f, .082f, level), .032f / .0435f);
            Layer(glass.GetChild(3), Mathf.InverseLerp(.082f, .115f, level), 1f);
        }

        private static void Layer(Transform pivot, float height, float startRadius)
        {
            bool visible = height > .001f;
            if (pivot.gameObject.activeSelf != visible) pivot.gameObject.SetActive(visible);
            if (!visible) return;
            float width = Mathf.Lerp(startRadius, 1f, height);
            pivot.localScale = new Vector3(width, height, width);
        }

        // Endpoints in world metres. Six shared-model links approximate a falling
        // jet with constant horizontal velocity, narrowing as gravity accelerates it.
        internal static void Pour(Transform stream, Vector3 from, Vector3 to, float amount)
        {
            bool flowing = amount > .001f && from.y > to.y;
            if (stream.gameObject.activeSelf != flowing) stream.gameObject.SetActive(flowing);
            if (!flowing) return;
            stream.position = from;
            float width = Mathf.Sqrt(Mathf.Clamp01(amount));
            var delta = to - from;
            float drop = Mathf.Min(from.y - to.y, 1.5f * Vector3.ProjectOnPlane(delta, Vector3.up).magnitude);
            Vector3 start = Vector3.zero;
            for (int i = 0; i < JetSegments; i++)
            {
                float t = (i + 1f) / JetSegments;
                var end = stream.InverseTransformVector(delta * t + Vector3.up * (drop * t * (1f - t)));
                var link = stream.GetChild(i);
                Vector3 direction = end - start;
                link.SetLocalPositionAndRotation(start, Quaternion.FromToRotation(Vector3.up, direction));
                float radius = width * (1f - .31f * t);
                link.localScale = new Vector3(radius, direction.magnitude + .0005f, radius);
                start = end;
            }
        }

        internal static Transform Pom(Transform hat) => hat.Find("Pom");

        // Both rigs share the skin. The film adds the cap separately.
        internal Transform Faust(Transform parent, bool dancing)
        {
            const string skin = "NewYearSet/SphynxLap";
            if (!finishes.TryGetValue(skin, out var surface))
            {
                surface = new Material(Resources.Load<Material>(CemeteryEngraver.Art)) { name = "Фауст" };
                surface.SetTexture("_BaseMap", Resources.Load<Texture2D>(skin));
                surface.SetFloat("_Smoothness", .22f);
                finishes.Add(skin, surface);
            }
            var model = Object.Instantiate(Resources.Load<GameObject>(
                dancing ? "NewYearSet/SphynxDance" : skin), parent, false);
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
                part.sharedMaterial = surface;
            return model.transform;
        }

        internal static Transform CatJoint(Transform model, string name, Transform parent)
        {
            // Keep FBX axis corrections on the mesh. Drive the joint in metres, Y up.
            var mesh = CityPedestrianHandProps.FindSocket(model, name)
                ?? throw new InvalidOperationException(model.name + " needs " + name);
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.position = mesh.position;
            mesh.SetParent(joint, true);
            mesh.name = name + "Mesh";
            return joint;
        }

        internal Transform CatHat(Transform head)
        {
            // Centre the cuff between the ears, with the tip hanging towards the nape.
            var hat = Place("HatHero", head, new Vector3(.006f, .078f, .012f));
            hat.localScale = new Vector3(.325f, .425f, .345f);
            hat.localRotation = Quaternion.Euler(-4, -68, -3);
            return hat;
        }

        private static Material Finish(string key, string role)
        {
            bool glow = key.StartsWith("Lamp", StringComparison.Ordinal);
            var source = glow ? CityNightResources.EmissiveMaterial
                : key == "Champagne" ? BarDrinkServiceResources.LiquidMaterial
                : CityPortAssetProvider.GetSurfaceMaterial(role);
            var material = new Material(source) { name = "New Year " + key, hideFlags = HideFlags.HideAndDontSave };
            // Linear HDR for practical lights. Fabric, timber and metal use the
            // same metric texture projections as the original theatre.
            Color tint = key switch
            {
                "LampHoney" => new Color(3.3f, 1.52f, .35f),
                "LampPane" => new Color(1.19f, .52f, .16f),
                "LampDial" => new Color(1.06f, .79f, .46f),
                "ClockInk" or "HourHand" or "MinuteHand" => new Color(.085f,.11f,.17f),
                "SecondHand" => new Color(1f,.125f,.09f),
                "LampPink" => new Color(3.15f, .08f, .22f),
                "LampTeal" => new Color(.06f, 1.81f, .88f),
                "LampBlue" => new Color(.17f, .49f, 2.83f),
                "LampTube" => NewYearTape.Blue.linear,
                "LampRecord" => new Color(2.4f, .035f, .008f),
                "Graphite" => new Color(.27f, .259f, .24f),
                "Vent" => new Color(.071f, .076f, .09f),
                "Deck" => new Color(.61f, .59f, .53f),
                "WalnutCase" => new Color(.49f, .31f, .20f),
                "Champagne" => new Color(1f, .52f, .085f, .86f),
                "Cork" => new Color(.87f, .64f, .37f),
                "Rubber" => new Color(.23f, .24f, .25f),
                "Lacquer" => new Color(.97f, .085f, .145f),
                "Crimson" => new Color(.98f, .115f, .11f),
                "Rose" => new Color(.98f, .18f, .24f),
                "Wine" => new Color(.72f, .055f, .19f),
                "WineSpill" => RedWine,
                "Gold" => new Color(1f, .73f, .22f),
                "Silver" => new Color(.84f, .94f, 1f),
                "Berry" => new Color(.96f, .11f, .18f),
                "Blue" => new Color(.08f, .42f, .81f),
                "Porcelain" or "Icing" or "Tablecloth" or "Fleece" or "Pom" => new Color(1f, .98f, .89f),
                "Snow" => new Color(.92f, .97f, 1f),
                "Drift" => new Color(.74f, .82f, .91f),
                "Peak" => new Color(.26f, .29f, .37f),
                "Pine" or "Bottle" => new Color(.062f, .30f, .215f),
                "Fir" => new Color(.15f, .46f, .335f),
                "Mandarin" => new Color(1f, .46f, .06f),
                "Olivier" => new Color(.76f, .77f, .41f),
                "Stain" => new Color(.49f, .29f, .21f),
                "Paint" => new Color(.85f, .56f, .29f),
                "Stucco" => new Color(.94f, .83f, .71f),
                _ => throw new InvalidOperationException("Missing holiday finish " + key)
            };
            material.SetColor("_BaseColor", glow || key == "Champagne" ? tint : tint.linear);
            if (!glow && key != "Champagne")
            {
                bool lustre = key is "Gold" or "Silver" or "Berry" or "Blue";
                material.SetFloat("_Metallic", key == "Lacquer" ? .65f : lustre ? .46f : 0f);
                material.SetFloat("_Smoothness", key is "Lacquer" or "WineSpill" ? .81f : lustre ? .58f : key is "Bottle" or "Porcelain" ? .43f
                    : role == "Fabric" ? .035f : .14f);
            }
            return material;
        }

        public void Dispose()
        {
            foreach (var material in finishes.Values)
            {
                if (Application.isPlaying) Object.Destroy(material);
                else Object.DestroyImmediate(material);
            }
            finishes.Clear();
            templates.Clear();
        }
    }
}
