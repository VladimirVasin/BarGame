#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(360000), Explicit("Cold case, snow clearing and teardown")]
        public IEnumerator LocalAirPresentation()
        {
            float step = Time.captureDeltaTime;
            IEnumerator Ready(System.Func<bool> ok)
            {
                for (int i = 0; i < 1800 && !ok(); i++) yield return null;
                Assert.That(ok(), Is.True);
                for (int i = 0; i < 6; i++) yield return null;
            }
            try
            {
                Time.captureDeltaTime = 1f / 24f;
                Vector3 up = Vector3.up;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                yield return SceneManager.LoadSceneAsync(SceneIds.SupermarketInterior);
                SupermarketInteriorRoot market = null;
                yield return Ready(() => (market = Object.FindAnyObjectByType<SupermarketInteriorRoot>()) && market.IsInitialized);
                market.CameraFollow.enabled = false;
                var camera = Camera.main;
                var chill = Object.FindAnyObjectByType<SupermarketInteriorAtmosphere>().Practicals[5].transform;
                var lip = chill.position - up * 1.48f;
                Shot shot = Shot.At("cooler", lip + chill.right * 1.14f - chill.forward * 1.67f + up * .23f, lip, 42f);
                ApplyCityLightingPose(camera, shot);
                for (int i = 0; i < 28; ++i) yield return null;
                var plume = market.Player.GameObject.transform.Find("Air in motion").GetComponent<ParticleSystem>();
                Assert.That(plume.particleCount, Is.Positive);

                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeFromWake();
                yield return SceneManager.LoadSceneAsync(SceneIds.AlpineVillage);
                AlpineVillageRoot village = null;
                yield return Ready(() => (village = Object.FindAnyObjectByType<AlpineVillageRoot>()) && village.IsInitialized);
                village.CameraFollow.enabled = false;
                camera = Camera.main;
                var field = village.Player.GameObject.transform;
                var clearing = village.Life.Clearing;
                var patch = clearing.Patches[0];
                var across = Vector3.Cross(up, patch.Facing);
                shot = Shot.At("snow", patch.Center + across * 1.61f - patch.Facing * .65f + up * .73f,
                    patch.Center + up * .16f, 42f);
                ApplyCityLightingPose(camera, shot);
                var snow = field.Find("Windblown flakes").GetComponent<ParticleSystem>();
                Assert.That(clearing.Advance(patch.StableId, clearing.Stage(patch.StableId)), Is.True);
                yield return null;
                Assert.That(snow.particleCount, Is.Positive);
                var air = field.GetComponent<LocalAir>();
                air.enabled = false;
                Assert.That(snow.particleCount, Is.Zero);
            }
            finally
            {
                Time.captureDeltaTime = step;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }
    }
}
#endif
