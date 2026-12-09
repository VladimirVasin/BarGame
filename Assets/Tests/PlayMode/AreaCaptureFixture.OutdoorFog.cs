using System.Collections;
using System.Linq;
using BarPromenade.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        private const string OutdoorFogCapture = "OutdoorVolumetricFog";

        [UnityTest]
        [Explicit("Render the four exterior cameras, a shelter and the apartment return.")]
        public IEnumerator OutdoorVolumetricFogProfiles()
        {
            bool volumeEnabled = GraphicsEffectsSettings.CleanVolumeEnabled;
            try
            {
                GraphicsEffectsSettings.CleanVolumeEnabled = true;
                GameSessionState.BeginNewGame("Outdoor volumetric fog");
                Assert.That(GameSessionState.TryStartGameTimeAt(720), Is.True);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitHomeBalcony(() =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city != null && city.IsInitialized;
                }, "City fog camera");

                PlayerCameraFollow follow = city.Camera.GetComponent<PlayerCameraFollow>();
                follow.enabled = false;
                Transform hero = city.Player.GameObject.transform;
                var stop = CityBusNetworkFurniture.Stops(city.BusPlans)
                    .OrderBy(item => (item.ShelterPosition - hero.position).sqrMagnitude).First();
                var bench = CityBusStopWorldBuilder.DescribeShelterBenchSeat(stop);
                Vector3 underRoof = bench.SeatTopCenter + bench.FaceDirection * .33f;
                underRoof.y = bench.GroundY;
                Vector3 along = Vector3.Cross(Vector3.up, bench.FaceDirection);
                FrameCityFog(city, underRoof - along * 6f + bench.FaceDirection * .95f, along + bench.FaceDirection * .7f);
                yield return null;
                VerifyOutdoorFog(city.Camera, "city-day");
                AdvanceNightGradeClock(1380);
                city.DayNight.ApplyCurrentTime(true);
                VerifyOutdoorFog(city.Camera, "city-night");
                var cityTunnel = city.World.MountainBoundaryPlan.Tunnel;
                FrameCityFog(city, cityTunnel.PortalGroundCenter + cityTunnel.Axis * 2f, -cityTunnel.Axis);
                yield return WaitHomeBalcony(() => city.TunnelShelter.IsSheltered && city.Night.FogField.IsSheltered,
                    "City tunnel shelter");
                VerifyOutdoorFogInactive(city.Camera, "city-tunnel");
                Assert.That(city.Camera.farClipPlane, Is.EqualTo(96f));

                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                HomeInteriorRoot home = null;
                yield return WaitHomeBalcony(() =>
                {
                    home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                    return home != null && home.IsInitialized;
                }, "Home fog camera");
                Camera homeCamera = home.CameraFollow.GetComponent<Camera>();
                VerifyOutdoorFogInactive(homeCamera, "home-inside");
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(5.6f, PlayerFactory.GroundedRootOffset, -.5f)));
                yield return WaitHomeBalcony(() => home.ExteriorAtmosphere.IsBalconyVisibilityActive, "balcony fog profile");
                VerifyOutdoorFog(homeCamera, "home-balcony");
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(4.25f, PlayerFactory.GroundedRootOffset, -.5f)));
                yield return WaitHomeBalcony(() => !home.ExteriorAtmosphere.IsBalconyVisibilityActive, "return indoors");
                VerifyOutdoorFogInactive(homeCamera, "home-return");

                AdvanceNightGradeClock(720);
                yield return SceneManager.LoadSceneAsync(SceneIds.MountainRoad);
                MountainRoadRoot road = null;
                yield return WaitHomeBalcony(() =>
                {
                    road = Object.FindAnyObjectByType<MountainRoadRoot>();
                    return road != null && road.IsInitialized;
                }, "Mountain Road fog camera");
                var tunnel = road.Plan.Tunnel;
                FrameOutdoorFog(road.CameraFollow, road.Player.Motor, tunnel.PortalGroundCenter + tunnel.OutwardAxis * 14f,
                    tunnel.OutwardAxis);
                yield return null;
                VerifyOutdoorFog(road.CameraFollow.GetComponent<Camera>(), "mountain-road");

                yield return SceneManager.LoadSceneAsync(SceneIds.AlpineVillage);
                AlpineVillageRoot village = null;
                yield return WaitHomeBalcony(() =>
                {
                    village = Object.FindAnyObjectByType<AlpineVillageRoot>();
                    return village != null && village.IsInitialized;
                }, "Alpine Village fog camera");
                var lane = village.Plan.Lane.Sample(village.Plan.Lane.Length * .43f);
                FrameOutdoorFog(village.CameraFollow, village.Player.Motor, lane.Position,
                    village.Plan.MothersHouse.GroundCenter - lane.Position);
                yield return null;
                VerifyOutdoorFog(village.CameraFollow.GetComponent<Camera>(), "alpine-village");
                GraphicsEffectsSettings.CleanVolumeEnabled = false;
                VerifyOutdoorFogInactive(village.CameraFollow.GetComponent<Camera>(), "alpine-village-disabled");
            }
            finally
            {
                GraphicsEffectsSettings.CleanVolumeEnabled = volumeEnabled;
                GameSessionState.BeginNewGame();
            }
        }

        private static void FrameCityFog(CityGameRoot city, Vector3 ground, Vector3 direction)
        {
            FrameOutdoorFog(city.Camera.GetComponent<PlayerCameraFollow>(), city.Player.Motor, ground, direction);
            city.Weather.ApplyCurrentWeather(true);
        }

        private static void FrameOutdoorFog(PlayerCameraFollow follow, PlayerMotor motor, Vector3 ground, Vector3 direction)
        {
            follow.enabled = false;
            motor.Teleport(ground + Vector3.up * PlayerFactory.GroundedRootOffset);
            follow.transform.SetPositionAndRotation(ground + Vector3.up * EyeHeight,
                Quaternion.LookRotation(direction.normalized - Vector3.up * .04f));
        }

        private static void VerifyOutdoorFog(Camera camera, string shot)
        {
            var feature = FindVillageLightingFeature();
            var binding = camera.GetComponent<OutdoorFogCamera>();
            Assert.That(binding, Is.Not.Null, shot);
            CaptureCurrentCamera(camera, OutdoorFogCapture, shot, 640, 360);
            Assert.That(feature.DebugOutdoorFogResolution, Is.EqualTo(new Vector2Int(320, 180)), shot);
            binding.enabled = false;
            try
            {
                VerifyOutdoorFogInactive(camera, shot + "-fallback");
            }
            finally
            {
                binding.enabled = true;
            }
        }

        private static void VerifyOutdoorFogInactive(Camera camera, string shot)
        {
            CaptureCurrentCamera(camera, OutdoorFogCapture, shot, 640, 360);
            Assert.That(FindVillageLightingFeature().DebugOutdoorFogResolution, Is.EqualTo(Vector2Int.zero), shot);
        }
    }
}
