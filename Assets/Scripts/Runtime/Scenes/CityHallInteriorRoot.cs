using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    public sealed class CityHallInteriorRoot : MonoBehaviour, IResidentArrival
    {
        private static readonly Vector3 Spawn = new Vector3(0f, PlayerFactory.GroundedRootOffset, 1.6f);
        private IntoxicationHudView hud;
        private IntoxicationStatusController status;
        public PlayerRuntime Player { get; private set; }
        public Camera Camera { get; private set; }
        public CityHallDoor Exit { get; private set; }

        private void Awake()
        {
            CityPowerGrid.Install(this);
            GameLog.SetScene(SceneIds.CityHallInterior);
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            Camera = RuntimeSceneSetup.EnsureSmallPublicInterior();
            SceneAmbientLight.Apply(new Color(.314f,.329f,.302f));
            RecordedFoley.Room(transform, "RoomCityHall");
            CityHallOffices.Child(transform, "City Hall Music", Vector3.zero).gameObject.AddComponent<CityHallMusicPlayer>();
            Offices = new CityHallOffices(this);
            Offices.Refresh(Spawn);
            // The movement area insets each rectangle by the capsule radius.
            // Overlap the entrance, main hall and clock wing across their full
            // shared spans. Physical walls close the different rooms on each floor.
            var bounds = new RoadWalkableArea(new[]
            {
                Rect.MinMaxRect(-1.22f, .08f, 1.20f, 2.50f),
                Rect.MinMaxRect(-1.22f, .50f, 15.50f, 12.10f),
                Rect.MinMaxRect(8.16f, -5.87f, 15.50f, 12.10f)
            });
            var ui = new GameObject("Runtime UI");
            ui.transform.SetParent(transform,false);
            var prompt = ui.AddComponent<InteractionPromptView>();
            hud = ui.AddComponent<IntoxicationHudView>();
            Player = PlayerFactory.Create(transform, Spawn, Camera, bounds, prompt);
            var follow = Camera.GetComponent<PlayerCameraFollow>() ?? Camera.gameObject.AddComponent<PlayerCameraFollow>();
            follow.Initialize(Camera, Player.GameObject.transform, true);
            status = ui.AddComponent<IntoxicationStatusController>();
            status.Initialize(Player, follow, hud);
            ui.AddComponent<InventoryController>().Initialize(Player, follow, hud);
            ui.AddComponent<JournalController>().Initialize(Player, follow, hud);
            ui.AddComponent<PauseMenuController>().Initialize(Player, follow, hud);
            Exit = CityHallDoor.Build(transform, PlayerDoorActionPlan.CreateStationary(
                new Vector3(.45f,1.05f,.19f), new Vector3(.19f,PlayerFactory.GroundedRootOffset,.85f),
                Vector3.back), false);
        }

        internal readonly CityHallWritingGrip WritingGrip = new();
        private void OnDestroy() => WritingGrip.Clear();

        internal CityHallOffices Offices { get; private set; }
        private AudioSource ballast;
        private void LateUpdate()
        {
            if (!GameTimeScaleRuntime.IsPaused) Offices.Refresh(Player.GameObject.transform.position);
            if (ballast) ballast.volume = .085f * CityPowerGrid.Room;
        }

        internal void AddBallast(Light lamp)
        {
            var clip = RecordedFoley.Master("StairPower");
            if (clip == null) return;
            var hum = ballast = lamp.gameObject.AddComponent<AudioSource>();
            hum.clip = clip;
            hum.loop = true;
            hum.playOnAwake = true;
            hum.volume = .085f;
            hum.spatialBlend = 1f;
            hum.dopplerLevel = 0f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            hum.minDistance = 1.5f;
            hum.maxDistance = 8f;
            hum.priority = 168;
            GameAudioMixer.Route(hum, GameAudioGroup.AmbienceDetails);
            lamp.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 850f;
            hum.Play();
        }

        internal static Light AddPractical(Transform transform, string name, Vector3 source, Vector3 target, Color color,
            float intensity, float range, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.SetLocalPositionAndRotation(source, Quaternion.LookRotation(target - source));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * .66f;
            light.shadows = LightShadows.Soft;
            light.shadowBias = .018f;
            light.shadowNormalBias = .05f;
            light.shadowNearPlane = .05f;
            var data = light.GetUniversalAdditionalLightData();
            data.usePipelineSettings = false;
            if (Application.isPlaying)
                data.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            return light;
        }

        void IResidentArrival.Resume()
        {
            GameAudioMixer.ApplyProfile(GameAudioProfile.Home);
            Camera = RuntimeSceneSetup.EnsureSmallPublicInterior();
            SceneAmbientLight.Apply(new Color(.314f,.329f,.302f));
            Offices.Refresh(Spawn);
            LocationArrival.EnterInterior(Player, Spawn, Camera, status, hud);
        }
    }
}
