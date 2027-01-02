using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // Floor meshes, collision, text mounts and desk origins come from the same metric plan.
    internal sealed class CityHallOffices
    {
        internal const string Folder = "City/Hall/";
        internal const string PlanPath = Folder + "OfficePlan";
        internal static readonly string[] Models = { "Office1", "Office2", "Office3", "Office4", "Office5",
            "OfficeDesk", "OfficeKey", "OfficeFolder", "OfficePen", "OfficeStamp", "OfficeReceiver" };

#pragma warning disable CS0649
        [Serializable] internal sealed class Plan { public Level[] floors; }
        [Serializable] internal sealed class Level
        {
            public string name;
            public float y;
            public Mount[] solids, signs, desks, seats, lights;
        }
        [Serializable] internal sealed class Mount
        {
            public string text;
            public float x,y,z,w,h,d,side;
            public int id, owner, stairLink;
            public CityHallWorker.Job job;
            public bool glazing;
            public Vector3 Position => new(x,y,z);
        }
#pragma warning restore CS0649
        private readonly Level[] levels;
        private readonly Transform[] shells = new Transform[6];
        private readonly Transform[] people = new Transform[6];
        private readonly List<CityHallWorker>[] occupants = new List<CityHallWorker>[6];
        private readonly List<Light>[] lights = new List<Light>[6];
        private readonly List<(Light lamp, int floor, int adjacent)> stairLights = new();
        private readonly MeshRenderer[] windows = new MeshRenderer[6];
        private readonly MaterialPropertyBlock windowTint = new();
        private readonly Light entrance;
        private readonly Transform minuteHand, hourHand;
        private readonly Quaternion minuteRest, hourRest;
        private int current = -1, lastMinute = -1;
        private Vector3 lightOrigin = Vector3.positiveInfinity;

        internal CityHallOffices(CityHallInteriorRoot room)
        {
            levels = JsonUtility.FromJson<Plan>(Resources.Load<TextAsset>(PlanPath).text).floors;
            var parent = room.transform;
            // Physics remains present across every landing. Nothing rebuilds on a change of floor.
            for (int i = 0; i < levels.Length; ++i)
            {
                var level = levels[i];
                var root = Child(parent, level.name, Vector3.up * level.y);
                shells[i] = Place(root, level.name, Vector3.zero, out windows[i]);
                people[i] = Child(root, "Office", Vector3.zero);
                occupants[i] = new List<CityHallWorker>();
                lights[i] = new List<Light>();
                BoxCollider pane = null;
                var seats = new Dictionary<int,BoxCollider>();
                foreach (var solid in level.solids)
                {
                    var box = CityHallWorld.Box(root, "Partition", solid.Position, new(solid.w,solid.h,solid.d));
                    if (solid.glazing) pane = box;
                    if (solid.owner != 0) seats.Add(solid.owner - 1,box);
                }
                if (i < 5)
                {
                    Vector3 delta = new(0, levels[i+1].y-level.y,6.9f);
                    Quaternion slope = Quaternion.LookRotation(delta);
                    var ramp = CityHallWorld.Box(root, "Stair",
                        new Vector3(0,0,2.5f) + delta*.5f - slope*Vector3.up*.06f, new(2.39f,.12f,delta.magnitude));
                    ramp.transform.localRotation = slope;
                    StairWalkableSurface.Stamp(ramp);
                }
                var lettering = Child(root, "Plates", Vector3.zero);
                foreach (var sign in level.signs) Lettering(lettering, sign);
                if (i == 0) continue;
                foreach (var lamp in level.lights)
                {
                    if (lamp.id == 1)
                    {
                        var shade = CityHallInteriorRoot.AddPractical(people[i], "Archive shade", lamp.Position,
                            lamp.Position + new Vector3(-.34f,-.48f,-.05f), new(.98f,.82f,.59f), .61f, 1.12f, 103f);
                        shade.shadows = LightShadows.None;
                        continue;
                    }
                    // The upper fixture must reach down to the middle treads.
                    bool landing = lamp.stairLink != 0;
                    var light = CityHallInteriorRoot.AddPractical(root, landing ? "Landing strip" : "Tube", lamp.Position,
                        lamp.Position - Vector3.up, i == 5 ? new(.81f,.89f,.83f) : new Color(.90f,.914f,.855f),
                        i == 5 ? 10f : 13f, lamp.stairLink < 0 ? 7.8f : 5.15f, 127f);
                    light.enabled = false;
                    if (landing) stairLights.Add((light, i, i + lamp.stairLink));
                    else lights[i].Add(light);
                }
                var actors = Child(root, "Residents", Vector3.zero);
                foreach (var desk in level.desks)
                {
                    Place(people[i], "OfficeDesk", desk.Position, out _);
                    var worker = new CityHallWorker(actors, desk.id, desk.Position + Vector3.forward*.734f, desk.job, room.WritingGrip);
                    // Keep the seated body solid to visitors and part of the
                    // speaker for the dialogue camera's line-of-sight test.
                    seats[desk.id].transform.SetParent(worker.Root,true);
                    occupants[i].Add(worker);
                    CityHallDesk.Build(people[i], desk.id, desk.Position, worker, null, null);
                }
                foreach (var seat in level.seats)
                    occupants[i].Add(new CityHallWorker(actors, seat.id, seat.Position, CityHallWorker.Job.Waiting, room.WritingGrip));
                if (i != 1) continue;
                var clerk = CityHallClerk.Place(people[i]);
                CityHallDesk.Build(people[i], CityHallInquiry.Information, new(4.2f,0,10.28f), null, clerk, pane);
                CityHallDesk.Build(people[i], CityHallInquiry.Collection, new(5.8f,0,10.28f), null, clerk, pane);
            }

            entrance = CityHallInteriorRoot.AddPractical(parent, "Entrance strip", new(0,3.82f,1.9f), new(0,.9f,1.14f),
                new(.80f,.89f,.91f), 24f, 6.2f, 123f);
            room.AddBallast(entrance);
            minuteHand = CityPedestrianHandProps.FindSocket(shells[1],"Minute");
            hourHand = CityPedestrianHandProps.FindSocket(shells[1],"Hour");
            minuteRest = minuteHand.localRotation;
            hourRest = hourHand.localRotation;
            var counter = CityHallInteriorRoot.AddPractical(people[1], "Counter hood", new(5,2.64f,10.85f),
                new(5,1.34f,11.17f), new(.98f,.88f,.78f), 6f, 3.8f, 114f);
            PracticalDust.Bind(parent, entrance, counter);
        }

        internal IReadOnlyList<CityHallWorker> Workers(int floor) => occupants[floor];

        internal void Refresh(Vector3 hero)
        {
            int floor = 0;
            while (floor < 5 && hero.y > (levels[floor].y + levels[floor+1].y)*.5f) floor++;
            bool changed = current != floor;
            if (changed)
            {
                current = floor;
                for (int i = 0; i < 6; i++)
                {
                    // The adjoining shell supplies the ceiling and the next flight, including its signs.
                    shells[i].gameObject.SetActive(Math.Abs(i-floor) <= 1);
                    people[i].gameObject.SetActive(i == floor);
                    foreach (var worker in occupants[i]) worker.Show(i == floor);
                    if (i != floor)
                        foreach (var lamp in lights[i]) lamp.enabled = false;
                }
                // Keep both ends of each visible flight lit through the floor
                // switch. Shadows stop the upstairs tubes leaking through slabs.
                foreach (var (lamp, owner, adjacent) in stairLights)
                    lamp.enabled = floor == owner || floor == adjacent;
                entrance.enabled = floor <= 1;
            }
            if (floor == 0) return;
            if (changed || lastMinute != GameSessionState.GameMinuteOfDay)
            {
                lastMinute = GameSessionState.GameMinuteOfDay;
                float t = Mathf.Clamp01(Mathf.Min(lastMinute - 345, 1170 - lastMinute) / 78f);
                windowTint.SetColor("_BaseColor", Color.Lerp(new(.045f,.064f,.078f),new(.64f,.71f,.687f),t));
                if (windows[floor]) windows[floor].SetPropertyBlock(windowTint);
                if (floor == 1)
                {
                    minuteHand.localRotation = Quaternion.AngleAxis(lastMinute % 60 * 6,Vector3.forward)*minuteRest;
                    hourHand.localRotation = Quaternion.AngleAxis(lastMinute * .5f,Vector3.forward)*hourRest;
                }
            }
            if (changed || (hero-lightOrigin).sqrMagnitude > .25f)
            {
                lightOrigin = hero;
                foreach (var lamp in lights[floor])
                {
                    var distance = hero - lamp.transform.position;
                    distance.y = 0;
                    lamp.enabled = true;
                    lamp.shadows = distance.sqrMagnitude <= 6.25f ? LightShadows.Soft : LightShadows.None;
                }
            }
            foreach (var actor in occupants[floor]) actor.Tick(hero,changed);
        }

        internal static Transform Child(Transform parent, string name, Vector3 position)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition = position;
            return t;
        }

        private static void Lettering(Transform parent, Mount sign)
        {
            bool desk = sign.text[0] == '@';
            string text = desk ? CityHallInquiry.Names[int.Parse(sign.text.Substring(1))] : sign.text;
            var host = Child(parent, text, sign.Position);
            host.localRotation = Quaternion.Euler(0,sign.side,0);
            var label = host.gameObject.AddComponent<TextMeshPro>();
            label.font = CemeteryPlaqueFont.Get();
            label.text = text;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = .1f;
            label.fontSizeMax = sign.h * 8.5f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new(sign.w,sign.h);
            label.color = desk || sign.h < .1f ? new Color(.106f,.08f,.058f) : new Color(.96f,.91f,.78f);
            label.renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal static Transform Place(Transform parent, string name, Vector3 position, out MeshRenderer window)
        {
            window = null;
            var asset = Resources.Load<GameObject>(Folder + name);
            var root = Object.Instantiate(asset,parent,false).transform;
            root.localPosition = position;
            var block = new MaterialPropertyBlock();
            foreach (var part in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string[] tokens = part.name.Split("__");
                string key = tokens[0];
                block.Clear();
                if (key == "Glass")
                {
                    part.sharedMaterial = HomeBalconyResources.GlassMaterial;
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    block.SetColor("_BaseColor",new Color(.12f,.19f,.156f,.22f));
                }
                else if (key.StartsWith("Lamp",StringComparison.Ordinal) || key == "Sky")
                {
                    part.sharedMaterial = CityNightResources.EmissiveMaterial;
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    if (key == "Sky") window = part;
                    block.SetColor("_BaseColor",key == "LampDesk" ? new Color(1.77f,1.28f,.78f) : new Color(1.1f,1.24f,1.13f));
                }
                else
                {
                    part.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(tokens[1].Split('.')[0]);
                    Color tint = key switch
                    {
                        "Cream" => new(.85f,.81f,.69f),
                        "Linoleum" => new(.55f,.56f,.45f),
                        "Green" => new(.36f,.48f,.423f),
                        "Enamel" => new(.14f,.235f,.218f),
                        "Strips" => new(.44f,.465f,.417f),
                        "Felt" => new(.19f,.27f,.236f),
                        "File" => new(.68f,.466f,.298f),
                        "Red" => new(.8f,.09f,.045f),
                        _ => TheaterWorld.SurfaceTint(key)
                    };
                    if (tint.a == 0) continue;
                    block.SetColor("_BaseColor",tint.linear);
                    block.SetFloat("_Smoothness",key is "Boards" or "Walnut" or "Linoleum" ? .31f : .15f);
                }
                part.SetPropertyBlock(block);
            }
            return root;
        }
    }
}
