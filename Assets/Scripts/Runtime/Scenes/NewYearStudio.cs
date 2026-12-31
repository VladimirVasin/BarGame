using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    internal enum NewYearSet { Stage, Workshop, Quay, Village, Cabin, Bar }

    // Only passive scenery runs here. No traffic, shop UI, story listeners or
    // simulated weather clock. Each cut switches a prepared set under one lens.
    internal sealed class NewYearStudio : IDisposable
    {
        private readonly Transform root;
        private readonly NewYearArt art;
        private readonly Transform[] sets = new Transform[6];
        private readonly NewYearGuests guests;
        private readonly Transform[] curtain = new Transform[2];
        private readonly Transform ornament;
        private readonly VolumeProfile profile;
        private readonly DepthOfField focus;
        private readonly Light key, edge;
        private static readonly Vector3 KeyHome = new(-1.55f,3.05f,-2.8f);
        private static readonly Vector3 EdgeHome = new(2.3f,2.65f,1.8f);
        private Light leftWash, rightWash;
        private float lastFocus = -1;
        private Material engraving;
        private NewYearWorkshop workshop;
        private Transform banquet;
        private NewYearCandles candles;
        private NewYearCableway cableway;
        private NewYearSky sky;
        private NewYearClock gableClock;
        private Transform villageChalet, cabinChalet;
        internal Transform VillageTree { get; private set; }
        private Transform washroomDoor;
        private Light washroomLight;
        private Transform current;
        internal NewYearSet Location { get; private set; }
        internal int GuestCount => guests.VisibleCount;

        internal void RoomFocus(float distance, bool room, float lift = 0)
        {
            profile.TryGet(out Vignette vignette);
            vignette.intensity.value = room ? .325f : .19f;
            focus.active = room && distance > 0 && GraphicsEffectsSettings.DepthOfFieldEnabled;
            if (!focus.active) return;
            focus.focusDistance.value = distance;
            focus.focalLength.value = Mathf.Lerp(42f, 54f, lift);
            focus.aperture.value = Mathf.Lerp(4.8f, 2.8f, lift);
        }

        internal NewYearStudio(Transform parent, NewYearArt kit, Camera camera)
        {
            root = parent;
            guests = new NewYearGuests(parent,kit);
            ornament = kit.Place("Ornament",camera.transform,Vector3.zero);
            ornament.gameObject.SetActive(false);
            art = kit;
            camera.nearClipPlane = .04f;
            camera.farClipPlane = 95;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.allowHDR = true;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.62f,.62f,.71f);
            key = Lamp(root, KeyHome, new Color(1,.84f,.66f), 21);
            key.type = LightType.Spot;
            key.shadows = LightShadows.Soft;
            key.shadowBias = .025f;
            key.shadowNormalBias = .16f;
            edge = Lamp(root, EdgeHome, new Color(.52f,.68f,1), 10);
            var volume = root.gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 4;
            volume.profile = profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(.26f);
            bloom.scatter.Override(.53f);
            profile.Add<Vignette>(true).intensity.Override(.19f);
            focus = profile.Add<DepthOfField>(true);
            focus.mode.Override(DepthOfFieldMode.Bokeh);
            focus.active = false;
        }

        private static Light Lamp(Transform parent, Vector3 at, Color color, float power)
        {
            var lamp = new GameObject("Practical").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = at;
            lamp.type = LightType.Point;
            lamp.range = 10;
            lamp.color = color;
            lamp.intensity = power;
            return lamp;
        }

        private static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        internal IEnumerator Prepare()
        {
            for (int i = 0; i < sets.Length; ++i)
            {
                var location = (NewYearSet)i;
                var set = sets[i] = Group(root, location.ToString());
                switch (location)
                {
                    case NewYearSet.Stage: Theater(set); break;
                    case NewYearSet.Workshop: Workshop(set); break;
                    case NewYearSet.Quay: Quay(set); break;
                    case NewYearSet.Village:
                    case NewYearSet.Cabin: Village(set, location == NewYearSet.Cabin); break;
                    case NewYearSet.Bar: Bar(set); break;
                }
                set.gameObject.SetActive(false);
                yield return null;
            }
            yield return guests.Prepare();
        }

        private void Theater(Transform set)
        {
            var room = Group(set, "Театр");
            TheaterWorld.Place(room, true);
            room.localPosition = new Vector3(0, -.8f, -11.33f);
            for (int i = -1; i <= 0; i++)
            {
                var panel = Object.Instantiate(Resources.Load<GameObject>("City/Theater/TheaterCurtain"), set, false);
                // Draw the velvet in front of the stored flats and their timber stays.
                panel.transform.localPosition = new Vector3(3.4f*i, 0, 2.365f);
                panel.transform.localRotation = Quaternion.Euler(0, 180, 0);
                panel.transform.localPosition += Vector3.right*3.4f;
                var fabric = panel.GetComponentInChildren<MeshRenderer>();
                fabric.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial("Fabric");
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_BaseColor", new Color(.62f,.035f,.08f).linear);
                fabric.SetPropertyBlock(tint);
                curtain[i+1] = Object.Instantiate(panel,root,false).transform;
                curtain[i+1].GetComponentInChildren<MeshRenderer>().SetPropertyBlock(tint);
                curtain[i+1].gameObject.SetActive(false);
            }
            art.Place("Tree", set, new Vector3(-3.18f,0,1.32f)).localScale *= .76f;
            art.Place("Garland", set, new Vector3(0,2.94f,2.16f)).localScale *= 1.33f;
            leftWash=Lamp(set, new Vector3(-1.8f,1.8f,1.35f), new Color(1,.35f,.12f), 6);
            rightWash=Lamp(set, new Vector3(1.8f,1.2f,1.45f), new Color(1,.19f,.1f), 4);
        }

        // Reuse the four theatre lights. The colours in the garland stay
        // lit while the wash fades and the two beams meet on Sania's mark.
        private void LightStage(NewYearCut cut,float time)
        {
            float focus=cut.SoloLight;
            var frost=new Color(.52f,.68f,1);
            var colour=cut.Dance ? Color.Lerp(Color.HSVToRGB(Mathf.Repeat(.12f*time,1),.75f,1),
                frost,cut.ToastBlend) : frost;
            edge.color=Color.Lerp(colour,new Color(.54f,.78f,1),focus);
            if (cut.Shot==NewYearShot.Guests)
            {
                key.transform.localPosition=new Vector3(-2.67f,2.55f,.93f);
                key.transform.LookAt(root.TransformPoint(NewYearBarExit.Position(cut.Seconds)+Vector3.up));
                key.spotAngle=82;
                key.innerSpotAngle=54;
                key.intensity=5.4f;
                lastFocus=-1;
                return;
            }
            if (lastFocus==focus) return;
            lastFocus=focus;
            key.transform.localPosition=Vector3.Lerp(KeyHome,new Vector3(-.94f,4.24f,-2.6f),focus);
            key.transform.LookAt(root.TransformPoint(Vector3.up));
            key.spotAngle=Mathf.Lerp(102,38,focus);
            key.innerSpotAngle=Mathf.Lerp(62,22,focus);
            key.intensity=Mathf.Lerp(cut.Set is NewYearSet.Workshop or NewYearSet.Bar ? 14 : 21,48,focus);
            edge.intensity=Mathf.Lerp(10,16,focus);
            edge.transform.localPosition=Vector3.Lerp(EdgeHome,new Vector3(1.08f,3.85f,.87f),focus);
            if (cut.Set==NewYearSet.Stage)
            {
                edge.transform.LookAt(root.TransformPoint(Vector3.up));
                edge.spotAngle=Mathf.Lerp(126,39,focus);
                edge.innerSpotAngle=Mathf.Lerp(92,24,focus);
                leftWash.intensity=Mathf.Lerp(6,1.32f,focus);
                rightWash.intensity=Mathf.Lerp(4,.88f,focus);
            }
        }

        private void Workshop(Transform set)
        {
            workshop = new NewYearWorkshop(set, art);
            var shop = CemeteryEngravingWorkshop.CreateShell(set, gameplay: false);
            shop.localPosition = new Vector3(.05f,-.04f,1.08f);
            // Keep the holiday atlas on the material itself through set
            // deactivation and instancing. Never retheme the city resource.
            var atlas=Resources.Load<Texture2D>("NewYearSet/SantaWorkshop");
            if (!atlas) throw new InvalidOperationException("Missing Santa workshop atlas");
            engraving=new Material(Resources.Load<Material>(CemeteryEngravingWorkshop.ResourcePath));
            engraving.SetTexture("_BaseMap",atlas);
            engraving.SetTexture("_MainTex",atlas);
            foreach (var part in shop.GetComponentsInChildren<MeshRenderer>())
                if (part.name is "Easel" or "Fittings") part.sharedMaterial=engraving;
            art.Place("Garland", set, new Vector3(.05f,2.13f,1.67f)).localScale *= .82f;
            art.Place("Tree", set, new Vector3(-1.38f,0,1.63f)).localScale *= .29f;
            Lamp(set, new Vector3(.54f,1.59f,.97f), new Color(1,.66f,.37f), 2.5f);
            Lamp(set,new Vector3(-.32f,1.92f,-.66f),new Color(1,.82f,.68f),1.3f);
            Lamp(set,new Vector3(-1.14f,1.73f,1.87f),new Color(1,.86f,.69f),.96f).range=1.55f;
        }

        private void Quay(Transform set)
        {
            CityPortAssetProvider.Create("Dock", set).transform.localPosition = new Vector3(0,-1.5f,4.65f);
            CityPortAssetProvider.Create("Trawler", set).transform.SetLocalPositionAndRotation(
                new Vector3(-3.1f,-1.5f,8.2f), Quaternion.Euler(0,-90,0));
            for (int i = -1; i <= 1; i+=2)
            {
                var crane = CityPortAssetProvider.Create("CraneBase", set).transform;
                crane.localPosition = new Vector3(i*4,0,2.3f);
                CityPortAssetProvider.Create("CraneBoom", crane).transform.localPosition = new Vector3(0,5.9f,0);
                Lamp(set, new Vector3(i*2,3.8f,4), new Color(1,.65f,.42f), 24);
            }
            art.Place("Garland", set, new Vector3(0,3.26f,2)).localScale *= 1.6f;
        }

        private void Village(Transform set, bool cabin)
        {
            float ground=cabin ? NewYearCableway.Snow : 0;
            art.Place("Snow", set, Vector3.up*ground);
            for (int side = -1; side <= 1; side += 2)
            {
                var at = new Vector3(7.1f*side, ground, 8.7f);
                var house = art.Place(side > 0 ? "ChaletA" : "ChaletB", set, at, side*14);
                if (side < 0)
                {
                    if (cabin) cabinChalet = house;
                    else
                    {
                        villageChalet = house;
                        gableClock = new NewYearClock(house,art);
                    }
                }
                art.Place("Pines", set, new Vector3(side*8,ground,2), 28*side);
                art.Place("Pines", set, new Vector3(side*3,ground,15), -50*side);
                Lamp(set, at - Vector3.forward*3 + Vector3.up*2, new Color(1,.53f,.24f), 19);
            }
            var moon = Lamp(set, Vector3.up*10, new Color(.45f,.62f,1), .81f);
            moon.type = LightType.Directional;
            moon.transform.rotation = Quaternion.Euler(42, -128, 0);
            if (cabin)
            {
                cableway=new NewYearCableway(set,art);
                return;
            }
            VillageTree=art.Place("Tree", set, new Vector3(3.45f,0,2.92f));
            art.Place("Tree", set, new Vector3(-3.42f,0,4)).localScale *= .72f;
            Lamp(set, new Vector3(2.77f,2.16f,1.87f), new Color(1,.42f,.12f), 6);
            banquet = art.Place("Table", set, new Vector3(0,0,-1.27f));
            candles=new NewYearCandles(banquet);
            sky = new NewYearSky(set);
        }

        private void Bar(Transform set)
        {
            var layout = BarInteriorLayoutPlanner.Generate(GameSessionState.DefaultCitySeed, "bar-interior");
            var room = BarInteriorWorldBuilder.Build(set, layout);
            room.localPosition = NewYearBarExit.RoomOrigin;
            washroomDoor = room.Find(BarInteriorWorldBuilder.WashroomDoorName);
            if (!washroomDoor) throw new InvalidOperationException("Missing bar washroom door");
            // In gameplay the mirror hides its overlapping source meshes.
            // The film only needs the real walls visible through the door.
            foreach (Transform part in room)
                if (part.name.StartsWith(BarWashroomMirrorWorld.SourcePrefix, StringComparison.Ordinal))
                    part.gameObject.SetActive(false);
            washroomLight = Lamp(room,BarWashroomLayout.LightPosition,new Color(1,.86f,.65f),3.1f);
            washroomLight.range = 3.3f;
            art.Place("Garland", room, new Vector3(0,2.69f,3.23f));
            Lamp(room, new Vector3(.4f,2.45f,1.9f), new Color(1,.58f,.24f), 5.5f);
        }

        internal void Show(NewYearCut cut, float time, float dt, float finale, TextMeshPro title)
        {
            NewYearSet scene = cut.Set;
            guests.Show(cut, time);
            Transform next = sets[(int)scene];
            if (next != current)
            {
                if (current) current.gameObject.SetActive(false);
                current = next;
                Location = scene;
                if (scene == NewYearSet.Village) gableClock.Mount(villageChalet);
                if (scene == NewYearSet.Cabin) gableClock.Mount(cabinChalet);
                current.gameObject.SetActive(true);
                edge.type=scene==NewYearSet.Stage ? LightType.Spot : LightType.Point;
                lastFocus=-1;
                RenderSettings.fog = scene is NewYearSet.Village or NewYearSet.Quay or NewYearSet.Cabin;
                RenderSettings.fogColor = new Color(.099f,.15f,.265f);
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = .022f;
            }
            LightStage(cut,time);
            focus.active = cut.Shot == NewYearShot.Take && cut.Seconds >= NewYearTiming.NoSignal &&
                cut.Seconds < NewYearTiming.Setup + .1f &&
                GraphicsEffectsSettings.DepthOfFieldEnabled;
            if (focus.active)
            {
                // The ring is linear in dioptres. Stop down before the counter appears.
                float ring = NewYearTiming.FocusRing(cut.Seconds);
                float stop = cut.Ease(NewYearTiming.Setup-.17f,NewYearTiming.Setup+.1f);
                focus.focusDistance.value = 1f / (.28f + 2.35f * ring);
                focus.focalLength.value = Mathf.Lerp(34, 16, stop);
                focus.aperture.value = Mathf.Lerp(1.6f, 24, stop * stop);
            }
            if (scene == NewYearSet.Workshop) workshop.Show(cut.Song);
            if (scene == NewYearSet.Bar)
            {
                bool exit = cut.Shot == NewYearShot.Guests;
                washroomLight.enabled = exit;
                washroomDoor.localRotation = exit ? NewYearBarExit.Door(cut.Seconds) : Quaternion.identity;
            }
            if (scene is NewYearSet.Village or NewYearSet.Cabin)
                gableClock.Tick(finale - NewYearSky.Midnight);
            if (scene == NewYearSet.Village)
            {
                if (banquet.gameObject.activeSelf != cut.Table) banquet.gameObject.SetActive(cut.Table);
                if (cut.Table) candles.Tick(time);
                sky.Tick(dt, finale, title);
            }
            if (scene == NewYearSet.Cabin)
            {
                cableway.Tick(cut.Song);
                var track=NewYearCableway.Track(cut.Song);
                key.transform.localPosition=KeyHome+track;
                edge.transform.localPosition=EdgeHome+track;
            }
            // Close in front of the bow and open onto the square without a black frame.
            float shut=cut.Shot==NewYearShot.Bow ? cut.Ease(3.36f,4.28f) :
                cut.Shot==NewYearShot.Snow ? 1-cut.Ease(.06f,.97f) : 0;
            for(int i=0;i<2;++i)
            {
                var panel=curtain[i];
                if(panel.gameObject.activeSelf!=(shut>0)) panel.gameObject.SetActive(shut>0);
                if(shut>0) panel.position=new Vector3(3.4f*i+(i*2-1)*(1-shut)*3.4f,0,-1.29f);
            }
            // A gilded bauble passes right over the lens. Match its round silhouette
            // to the mandarin on the table before the closing toast.
            bool wipe=(cut.Shot is NewYearShot.Chorus or NewYearShot.Fruit) &&
                Mathf.Abs(cut.Song-209.83f)<.73f;
            if (ornament.gameObject.activeSelf!=wipe) ornament.gameObject.SetActive(wipe);
            if(wipe)
            {
                float u=NewYearCut.Smooth(209.1f,210.56f,cut.Song);
                ornament.localPosition=new Vector3(Mathf.Lerp(.43f,-.43f,u),0,.132f);
                ornament.localRotation=Quaternion.Euler(5,270*u,14);
            }
        }

        public void Dispose()
        {
            guests.Dispose();
            sky?.Dispose();
            if (engraving) Object.Destroy(engraving);
            if (profile) Object.Destroy(profile);
        }
    }
}
