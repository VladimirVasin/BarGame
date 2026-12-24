using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    public sealed class TheaterInteriorRoot : MonoBehaviour, IResidentArrival
    {
        private static readonly Vector3 Spawn = new Vector3(0, PlayerFactory.GroundedRootOffset, 1.6f);
        private IntoxicationHudView hud;
        private IntoxicationStatusController status;
        public PlayerRuntime Player { get; private set; }
        public Camera Camera { get; private set; }
        // Local +X of the shared sleeping loop runs along the mattress. The
        // approach is on the open side, clear of the desk even with the drawer handles.
        internal Pose SofaSupport => new Pose(transform.TransformPoint(-6.43f,
            HomeInteriorWorldBuilder.BedMattressSurfaceHeight,1.49f), transform.rotation * Quaternion.Euler(0,-90,0));
        internal Vector3 SofaApproach => transform.TransformPoint(-5.32f,PlayerFactory.GroundedRootOffset,1.49f);
        internal BoxCollider Stage { get; private set; }
        public TheaterDoor Exit { get; private set; }

        internal TheaterKeeper Keeper { get; private set; }

        private void Awake()
        {
            CityPowerGrid.Install(this);
            GameLog.SetScene(SceneIds.TheaterInterior);
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            Camera = RuntimeSceneSetup.EnsureSmallPublicInterior();
            TheaterWorld.Place(transform, true);
            RecordedFoley.Room(transform, "RoomTheater");
            TheaterWorld.Bills(transform, 2.56f, 1.65f, .111f);
            TheaterWorld.Bills(transform, 5.49f, 1.65f, .111f);
            TheaterWorld.Lettering(transform, "КАССА", new Vector3(-3.914f,2.31f,2.155f), 1.5f,1.06f,.26f, yaw:-90f);
            var bounds = InstallCollision();
            Illuminate();

            var ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform,false);
            var prompt = ui.AddComponent<InteractionPromptView>();
            if (SceneTransitionService.EndingShot is { } shot)
            {
                Player = PlayerFactory.Create(transform, new Vector3(-.62f, .80f + PlayerFactory.GroundedRootOffset, 11.55f),
                    Camera, bounds, prompt, ending: true);
                // The lens looks into the house. Spill from the existing proscenium illuminates faces.
                Spot("Apron bounce",new Vector3(0,3.2f,10.3f),new Vector3(0,1.35f,6.85f),
                    new Color(1,.87f,.75f),32f,8.3f,145f,false);
                // Spill from the foyer pendants catches the lever and the last glance.
                Spot("Entrance bounce",new Vector3(-.71f,2.43f,2.56f),new Vector3(-.91f,1.33f,.23f),
                    new Color(1,.85f,.65f),8.5f,3.8f,63f,false);
                InstallKeeper(true);
                gameObject.AddComponent<TheaterEnding>().Prepare(this, shot);
                return;
            }
            hud = ui.AddComponent<IntoxicationHudView>();
            Player = PlayerFactory.Create(transform, Spawn, Camera, bounds, prompt);
            var follow = Camera.GetComponent<PlayerCameraFollow>() ?? Camera.gameObject.AddComponent<PlayerCameraFollow>();
            follow.Initialize(Camera, Player.GameObject.transform, true);
            status = ui.AddComponent<IntoxicationStatusController>();
            status.Initialize(Player, follow, hud);
            ui.AddComponent<InventoryController>().Initialize(Player, follow, hud);
            ui.AddComponent<JournalController>().Initialize(Player, follow, hud);
            ui.AddComponent<PauseMenuController>().Initialize(Player, follow, hud);
            Exit = TheaterDoor.Build(transform, TheaterPlan.DoorAt(Vector3.zero), false);
            InstallKeeper(false);
        }

        private void InstallKeeper(bool ending)
        {
            var keeper = new GameObject("Театрал");
            keeper.transform.SetParent(transform, false);
            Keeper = keeper.AddComponent<TheaterKeeper>();
            Keeper.Initialize(this, ending);
        }

        private RoadWalkableArea InstallCollision()
        {
            var walk = new RoadWalkableArea(new[] { Rect.MinMaxRect(-7.18f,.10f,7.18f,14.50f) });
            if (SceneTransitionService.EndingShot == null)
                Box("Front",0,1.6f,0,14.6f,3.2f,.2f);
            else
                foreach (float side in new[] {-1f,1f})
                    Box("Front return",side*4.15f,1.6f,-.1f,6.3f,3.2f,.2f);
            Box("House breaker",-1.375f,1.36f,.13f,.445f,.72f,.26f);
            Box("Backdrop",0,3.4f,14.61f,14.6f,6.8f,.22f);
            Box("Foyer ceiling",0,3.26f,1.5f,14.6f,.18f,3.12f);
            Box("House ceiling",0,6.89f,8.8f,14.83f,.20f,11.9f);
            Box("Lintel",0,4.7f,3.05f,2.86f,4.1f,.36f);
            Box("Valance",0,5.9f,11.76f,10.2f,1.9f,.32f);
            Ground(Box("Foyer",0,-.1f,1.5f,14.6f,.2f,3), FootstepGroundKind.Tile);
            Ground(Box("Stalls",0,-.11f,8.8f,14.6f,.2f,11.6f), FootstepGroundKind.Wood);
            Stage = Box("Stage",0,.39f,12.50f,14.6f,.82f,4.20f);
            Ground(Stage,FootstepGroundKind.Wood);
            gameObject.AddComponent<FootstepGroundOverlay>().Initialize(FootstepGroundKind.Carpet,
                new[] { new RuntimeOrientedBox(new Vector3(0,-.004f,6.675f),Quaternion.identity,new Vector3(1.94f,.014f,7.35f)) });
            Solid("Garderobe",4.55f,.52f,1.66f,4.35f,1.04f,.60f);
            // Keep the service window open above the counter. The separate doorway
            // between the two jambs leads from the foyer into the cashier's office.
            Solid("Office door jamb",-4.10f,1.22f,.117f,.28f,2.44f,.234f);
            Solid("Window jamb",-4.10f,1.22f,1.45f,.28f,2.44f,.29f);
            Solid("Window return",-4.10f,1.22f,2.83f,.28f,2.44f,.25f);
            Box("Door lintel",-4.10f,2.78f,.77f,.27f,.8f,1.30f);
            Box("Window lintel",-4.10f,2.55f,2.155f,.26f,1.26f,1.44f);
            Solid("Ticket counter",-4.14f,.51f,2.155f,.96f,1.02f,1.45f);
            Solid("Bench",-2.67f,.51f,2.66f,1.68f,1.03f,.52f);
            Solid("Sleeping sofa",-6.56f,.28f,1.49f,HomeBedInteractionPlan.FurnitureDepth,
                HomeInteriorWorldBuilder.BedMattressSurfaceHeight,HomeBedInteractionPlan.FurnitureLength);
            Box("Sofa back",-7.02f,.82f,1.49f,.24f,.52f,2.55f);
            foreach (float z in new[] { .255f, 2.725f })
                Box("Sofa arm",-6.56f,.71f,z,1.15f,.30f,.09f);
            Solid("Scenery",-2.37f,2.02f,14.15f,2.35f,2.45f,.70f);
            foreach (float side in new[] {-1f,1f})
            {
                Box("Paneling",side*7.3f,3.4f,7.3f,.24f,6.8f,14.6f);
                Solid("Partition",side*4.32f,3.4f,3.1f,5.98f,6.8f,.44f);
                foreach (float row in new[] { 4.95f, 6.80f, 8.65f })
                    Solid("Stalls row",side*2.745f,.54f,row,3.51f,1.08f,.61f);
                Solid("Portal",side*6.02f,3.25f,11.78f,2.44f,4.90f,.58f);
                Solid("Drape",side*4.10f,3.38f,11.91f,1.66f,5.14f,.30f);
                Solid("Wing",side*5.61f,3.38f,13.24f,3.31f,5.16f,.095f);
                // Continuous walk plane through the five 16 cm risers. Its upper end is flush
                // with the boards. The capsule can step down from the stage on either side.
                var rise = new Vector3(0,.81f,1.40f);
                var pitch = Quaternion.LookRotation(rise);
                var ramp = Box("Stage stairs",side*6.20f,.395f,9.70f,1.40f,.16f,rise.magnitude);
                ramp.transform.localRotation = pitch;
                ramp.transform.localPosition -= pitch * Vector3.up * .08f;
                Ground(ramp,FootstepGroundKind.Wood);
            }
            return walk;

            void Ground(BoxCollider floor, FootstepGroundKind kind) => FootstepGround.Stamp(floor.gameObject,kind);
            BoxCollider Box(string name,float x,float y,float z,float w,float h,float d) =>
                CityHallWorld.Box(transform,name,new Vector3(x,y,z),new Vector3(w,h,d));
            void Solid(string name,float x,float y,float z,float w,float h,float d)
            {
                Box(name,x,y,z,w,h,d);
                walk.Exclude(new Rect(x-w*.5f,z-d*.5f,w,d));
            }
        }

        private void Illuminate()
        {
            Spot("Ticket office pendant",new Vector3(-5.07f,2.54f,1.83f),new Vector3(-5.40f,0,1.54f),
                new Color(1,.88f,.72f),14f,4.4f,135f,true);
            Spot("Ticket window bounce",new Vector3(-3.77f,1.84f,2.13f),new Vector3(-5.08f,1.39f,2.15f),
                new Color(1,.85f,.68f),2.1f,2.3f,86f,false);
            var amber = new Color(1,.79f,.54f);
            foreach (float side in new[] {-1f,1f})
            {
                Spot("Foyer pendant",new Vector3(side*3.34f,2.81f,1.50f),new Vector3(side*3.1f,0,1.6f),
                    new Color(1,.88f,.7f),19f,5.6f,139f,true);
                Spot("Curtain wash",new Vector3(side*3.9f,4.70f,10.08f),new Vector3(side*3.52f,2.72f,11.90f),
                    new Color(1,.80f,.65f),12f,6.3f,105f,false);
                foreach (float z in new[]{4.36f,7.04f,9.72f})
                    Spot("Shaded sconce",new Vector3(side*6.81f,2.59f,z),new Vector3(side*6.2f,.1f,z),
                        amber,4.2f,3.88f,130f,false);
            }
            var chandelier = Spot("Chandelier",new Vector3(0,4.53f,6.35f),new Vector3(0,0,6.4f),amber,47f,8.9f,144f,true);
            var stage = Spot("Working light", new Vector3(0,4.68f,10.06f),new Vector3(.22f,1.1f,12.88f),
                new Color(1,.87f,.68f),96f,8.4f,73f,true);
            PracticalDust.Bind(transform, chandelier, stage);
            var room = new GameObject("Stalls acoustics");
            room.transform.SetParent(transform,false);
            room.transform.localPosition = new Vector3(0,1.6f,9);
            var echo = room.AddComponent<AudioReverbZone>();
            echo.reverbPreset = AudioReverbPreset.Auditorium;
            echo.minDistance = 3f;
            echo.maxDistance = 8f;
        }

        private Light Spot(string name,Vector3 source,Vector3 target,Color color,float intensity,float range,
            float angle,bool shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform,false);
            light.transform.SetLocalPositionAndRotation(source,Quaternion.LookRotation(target-source));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle*.55f;
            if (!shadows) return light;
            light.shadows = LightShadows.Soft;
            light.shadowBias = .018f;
            light.shadowNormalBias = .05f;
            light.shadowNearPlane = .05f;
            var data = light.GetUniversalAdditionalLightData();
            data.usePipelineSettings = false;
            data.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            return light;
        }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            Camera = RuntimeSceneSetup.EnsureSmallPublicInterior();
            LocationArrival.EnterInterior(Player, Spawn, Camera, status, hud);
            Keeper.Arrive();
        }
    }
}
