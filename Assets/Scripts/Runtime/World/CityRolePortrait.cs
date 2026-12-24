using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using Cast = BarPromenade.DefaultNpcPopulation;

namespace BarPromenade
{
    // Authoring choices are keyed by existing population identities. No new wardrobe
    // slots or draws: other inhabitants keep their allocation and pool signatures.
    internal sealed class CityRolePortrait
    {
        internal const string City = "City/CityPortraits", Parish = "City/ParishPortrait", Hall = "City/HallPortraits";
        internal readonly string Name, Path;
        internal readonly float Build, Breadth;
        internal readonly ResidentGait Gait;
        internal readonly Dictionary<string, Color> Dyes;

        private CityRolePortrait(string name, int cloth = 0, int trim = 0, float build = .5f,
            float breadth = .4f, ResidentGait gait = ResidentGait.Ordinary, string path = City)
        {
            Name = name;
            Path = path;
            Build = build;
            Breadth = breadth;
            Gait = gait;
            if (cloth == 0) return; // Original patched coats, clergy, transit and janitor uniforms.
            static Color Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            Color main = Tint(cloth), binding = Tint(trim);
            Dyes = new Dictionary<string, Color>();
            foreach (string style in new[] { "work", "everyday", "warm", "cardigan", "overshirt", "coat" })
            {
                string prefix = "CLO_Outer_" + style;
                Dyes[prefix + (style == "everyday" ? "Vest" : "Body")] = main;
                foreach (string side in new[] { ".L", ".R" })
                {
                    Dyes[prefix + "Sleeve" + side] = main;
                    Dyes[prefix + "Pocket" + side] = Color.Lerp(main, binding, .18f);
                    Dyes[prefix + "PocketFlap" + side] = binding;
                    Dyes[prefix + "FrontBinding" + side] = binding;
                }
            }
            foreach (string piece in new[] { "workFold", "workCrown", "warmCrown", "everydayCrown", "everydayPeak" })
                Dyes["CLO_Hat_" + piece] = binding;
            Dyes["CLO_Hat_warmFrontFold"] = Color.Lerp(binding, new Color32(176, 160, 131, 255), .36f);
            Dyes["CLO_Hat_warmEarFlap.L"] = Dyes["CLO_Hat_warmEarFlap.R"] = binding;
            Dyes["CLO_ScarfNeck"] = Dyes["CLO_ScarfTail"] = Color.Lerp(binding, new Color32(179, 166, 135, 255), .52f);
            Dyes["CLO_ApronPanel"] = Color.Lerp(binding, new Color32(187,177,145,255), .35f);
            Dyes["CLO_ApronPocket"] = binding;
        }

        private static readonly Dictionary<string, CityRolePortrait> Roles = new()
        {
            [Cast.ChurchPreacher] = new("Preacher", path: Parish),
            [Cast.CityHallGuardLeft] = new("Vestibule", 0x414e50, 0x383c39, path: Hall),
            [Cast.CityHallGuardRight] = new("Landing", 0x455155, 0x313937, path: Hall),
            [Cast.ArchHost] = new("Host"),
            [Cast.ArchProfessor] = new("Professor"),
            [Cast.ArchSleeper] = new("Sleeper"),
            [Cast.ArchListener] = new("Listener", build: .23f, breadth: .25f, gait: ResidentGait.Careful),
            [Cast.ArchConductor] = new("Conductor", build: .66f, breadth: .71f, gait: ResidentGait.Confident),
            [Cast.ArchTailor] = new("Tailor", build: .29f, breadth: .18f, gait: ResidentGait.Slow),
            [Cast.ArchRelief] = new("Relief", build: .79f, breadth: .51f, gait: ResidentGait.Heavy),
            [Cast.PortWorkerId(0)] = new("Captain", 0x394853, 0x544a39, .69f, .86f, ResidentGait.Confident),
            [Cast.PortWorkerId(1)] = new("Deckhand", 0x55676c, 0x764837, .29f, .55f, ResidentGait.Energetic),
            [Cast.PortWorkerId(2)] = new("Winch", 0x646250, 0x454847, .61f, .53f, ResidentGait.Careful),
            [Cast.PortWorkerId(3)] = new("Lookout", 0x76604b, 0x424e54, .34f, .42f, ResidentGait.Restless),
            [Cast.PortWorkerId(4)] = new("Docker", 0x495650, 0x71503b, .72f, .94f, ResidentGait.Heavy),
            [Cast.DeliveryDriver] = new("Delivery", 0x5b493b, 0x3d413a, .74f, .54f, ResidentGait.Tired),
            [Cast.CanneryPreparation] = new("Preparation", 0x889490, 0x495f59, .31f, .41f, ResidentGait.Careful),
            [Cast.CanneryRetort] = new("Retort", 0x637276, 0x635646, .73f, .82f, ResidentGait.Heavy),
            [Cast.RidgeCellarKeeper] = new("Cellar", 0x6b5c46, 0x464936),
            [Cast.CityResidentialKioskSeller] = new("Knit", 0x7b554d, 0x55453e, .70f, .33f, ResidentGait.Slow),
            [Cast.CityIndustrialKioskSeller] = new("Counter", 0x465457, 0x5b4735, .31f, .38f, ResidentGait.Restless),
            [Cast.CityJanitorFirst] = new("Broom", build: .32f, breadth: .33f, gait: ResidentGait.Tired),
            [Cast.CityJanitorSecond] = new("Shovel", build: .62f, breadth: .81f, gait: ResidentGait.Energetic),
            ["city.facade.machinist"] = new("Machinist", 0x4c5b65, 0x404441, .55f, .75f, ResidentGait.Careful),
            [Cast.CityResidentialCourtyardCarrier] = new("Carrier", 0x736758, 0x474c42),
            [Cast.CourtDoorResident] = new("Tenant", 0x69634c, 0x584039, .68f, .33f, ResidentGait.Slow),
            [Cast.CityDogParkStandingOwner] = new("Leash", 0x536356, 0x423f35),
            [Cast.CityDogParkSeatedOwner] = new("Bench", 0x64534d, 0x414952),
            [Cast.FairVendorId(0)] = new("Fair0", 0x7b5943, 0x594539, .76f, .60f, ResidentGait.Heavy),
            [Cast.FairVendorId(1)] = new("Fair1", 0x5f6e63, 0x584b44, .23f, .42f, ResidentGait.Restless),
            [Cast.FairVendorId(2)] = new("Fair2", 0x61565b, 0x45413c, .38f, .25f, ResidentGait.Careful),
            [Cast.FairVendorId(3)] = new("Fair3", 0x665e43, 0x444f50, .57f, .77f, ResidentGait.Confident),
            [Cast.MotelGuestId(0)] = new("Motel0", 0x595348, 0x414340, .28f, .32f, ResidentGait.Tired),
            [Cast.MotelGuestId(1)] = new("Motel1", 0x53616c, 0x484544, .64f, .85f, ResidentGait.Confident),
            [Cast.MotelGuestId(2)] = new("Motel2", 0x795850, 0x4c4239, .44f, .22f, ResidentGait.Slow),
            [Cast.MotelGuestId(3)] = new("Motel3", 0x535b46, 0x374546, .37f, .48f, ResidentGait.Restless)
        };

        // Repeated jobs draw from the original assignment. Retain their own build,
        // gait, uniform selection and both transit-only face identities.
        private static readonly CityRolePortrait[] Duty = {
            new("Duty0", 0x535c4b, 0x383e32), new("Duty1", 0x515946, 0x3b4036),
            new("Duty2", 0x555d50, 0x384136), new("Duty3", 0x595f4f, 0x3c4337),
            new("Duty4", 0x505846, 0x383c31), new("Duty5", 0x565d4c, 0x3d443b)
        };
        private static readonly CityRolePortrait[] Trade = { new("Trade0"), new("Trade1"), new("Trade2"), new("Trade3") };
        private static readonly CityRolePortrait[] Transit = { new("Transit0"), new("Transit1") };

        internal static CityRolePortrait Resolve(string id, string face)
        {
            if (Roles.TryGetValue(id, out var role)) return role;
            if (id.StartsWith(Cast.BusDriverIdPrefix, StringComparison.Ordinal))
                return Transit[face == "face-05" ? 0 : 1];
            if (id.StartsWith(Cast.EastWatchPrefix, StringComparison.Ordinal) ||
                id.StartsWith(Cast.CityMilitaryPrefix, StringComparison.Ordinal) ||
                id.StartsWith(Cast.CityTowerPrefix, StringComparison.Ordinal))
                return Duty[DefaultNpcAppearanceSelection.Index(id, "duty-portrait", Duty.Length)];
            if (id.StartsWith("city.street.works.", StringComparison.Ordinal) ||
                id.StartsWith("city.ambient-driver.", StringComparison.Ordinal) ||
                id is "parking.residential.driver" or "parking.industrial.driver" or "city.street.cart")
                return Trade[DefaultNpcAppearanceSelection.Index(id, "trade-portrait", Trade.Length)];
            return null;
        }

        internal static bool HasCut(string id) => Roles.ContainsKey(id);

        // Shared uniforms have two independent facial controls. Reserve a
        // distinct combination per wearer, including across different scenes.
        private static readonly string[] Levels = { "low", "high", "mid" };
        private static readonly string[][] Dimensions = { Levels, Levels };

        internal static void AssignContours(Cast.Assignment[] assignments)
        {
            var used = new Dictionary<string, int>(StringComparer.Ordinal);
            static float Weight(string level) => level == "low" ? 0f : level == "mid" ? 50f : 100f;
            foreach (var a in assignments)
            {
                var portrait = a.Portrait;
                if (portrait == null || !(Array.IndexOf(Duty, portrait) >= 0 || Array.IndexOf(Trade, portrait) >= 0))
                    continue;
                var choice = DefaultNpcAppearanceSelection.Choose(a.CharacterId, Dimensions,
                    values => portrait.Name + values[0] + values[1], used);
                a.PortraitWeights = new Vector2(Weight(choice[0]), Weight(choice[1]));
            }
        }

        // The actor keeps its renderer identities, hand sockets, wardrobe and animation graph.
        // A single donor skin includes the nape, ears, lids and facial hair.
        internal void Fit(VillageResidentPresentation actor, DefaultNpcAppearance appearance, NpcWardrobe wardrobe, Vector2 weights)
        {
            var source = Resources.Load<GameObject>(Path);
            if (!source) throw new InvalidOperationException("Missing portrait library " + Path);
            var shape = actor.GetComponent<DefaultNpcBodyShape>();
            using var lease = ListPool<SkinnedMeshRenderer>.Get(out var donors);
            source.GetComponentsInChildren(true, donors);
            using var live = DictionaryPool<string, Transform>.Get(out var joints);
            using var all = ListPool<Transform>.Get(out var nodes);
            actor.ModelRoot.GetComponentsInChildren(true, nodes);
            foreach (var node in nodes) joints[node.name] = node;
            SkinnedMeshRenderer Part(string name) => joints[name].GetComponent<SkinnedMeshRenderer>();
            foreach (string name in Replaced) Hide(Part(name));

            // Neither the street renderer list nor the driver's visibility group
            // should collect these retired skins, even under an inactive parent.
            static void Hide(SkinnedMeshRenderer skin)
            {
                skin.enabled = false;
                skin.gameObject.SetActive(false);
            }
            // The everyday vest exposes shirt sleeves. A closed coat covers them.
            string outer = wardrobe.GetEquippedItem("outerwear");
            string cut = outer == null || outer == "outerwear.everyday"
                ? "CLO_Shirt_" + wardrobe.GetEquippedItem("shirt").Substring("shirt.".Length)
                : "CLO_Outer_" + outer.Substring("outerwear.".Length);
            bool fittedBody = false;
            var hat = wardrobe.GetEquippedItem("headwear");
            bool apron = wardrobe.IsEquipped("apron.work");
            string prefix = hat == null ? null : "CLO_Hat_" + hat.Substring("headwear.".Length);
            SkinnedMeshRenderer face = null;
            foreach (var donor in donors)
            {
                string key = donor.name;
                bool portrait = key == Name;
                if (!portrait && !key.StartsWith(cut, StringComparison.Ordinal) &&
                    !(apron && key.StartsWith("CLO_ApronStrap.", StringComparison.Ordinal)) &&
                    !(prefix != null && key.StartsWith(prefix, StringComparison.Ordinal))) continue;
                var surface = Part(portrait ? "GEO_FaceSurface" : key);
                var bones = donor.bones;
                for (int i = 0; i < bones.Length; i++) bones[i] = joints[bones[i].name];
                surface.sharedMesh = donor.sharedMesh;
                surface.bones = bones;
                surface.localBounds = donor.localBounds;
                if (portrait)
                {
                    face = surface;
                    // Do not inherit weights by index from the previous topology.
                    for (int index = 0; index < surface.sharedMesh.blendShapeCount; index++)
                        surface.SetBlendShapeWeight(index, 0f);
                }
                else
                {
                    if (key.EndsWith("Body", StringComparison.Ordinal)) fittedBody = true;
                    shape.RebindSurface(surface);
                }
            }
            if (!face) throw new InvalidOperationException("Missing portrait " + Name);
            if (Path != Parish)
            {
                var deformation = actor.GetComponent<CharacterJointDeformation>();
                if (!fittedBody) throw new InvalidOperationException("Missing portrait garment " + cut);
                var coat = Part(cut + "Body");
                foreach (string sleeve in Sleeves)
                {
                    var skin = Part(cut + sleeve);
                    Hide(skin);
                    deformation.RedirectSurface(skin, coat);
                }
            }
            appearance.BindPortrait(face, weights);
        }

        private static readonly string[] Sleeves = { "Sleeve.L", "Sleeve.R" };
        private static readonly string[] Replaced = { "GEO_Head", "HAIR_Crown", "HAIR_Sides", "HAIR_Chin",
            "GEO_Ear.L", "GEO_Ear.R", "GEO_EarFold.L", "GEO_EarFold.R" };
    }
}
