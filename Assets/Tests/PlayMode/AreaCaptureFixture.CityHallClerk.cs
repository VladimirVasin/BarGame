using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Check the municipal clerk at the closed counter and photograph the imported portrait.")]
        public IEnumerator CityHallClerkAtClosedCounter()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            var menu = new StartMenuModel();
            menu.Open();
            Assert.That(menu.OpenDebugMenu());
            Assert.That(menu.Confirm(), Is.EqualTo(StartMenuAction.ChooseStartTime));
            menu.SelectStartTime(13 * 60);
            Assert.That(menu.Confirm(), Is.EqualTo(StartMenuAction.ChooseLocation));
            Assert.That(menu.SelectLocation(NewGameLocation.CityHall));
            Assert.That(menu.Confirm(), Is.EqualTo(StartMenuAction.NewGame));
            Assert.That(NewGameStartService.TryStart(menu.SelectedLocation, menu.SelectedStartMinuteOfDay));
            float deadline = Time.realtimeSinceStartup + 45f;
            CityHallInteriorRoot room;
            do
            {
                yield return null;
                room = Object.FindAnyObjectByType<CityHallInteriorRoot>();
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
            } while (!room || SceneTransitionService.IsTransitioning);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.CityHallInterior));
            var clerk = room.GetComponentsInChildren<CityHallClerk>(true).Single();
            var follow = room.Camera.GetComponent<PlayerCameraFollow>();
            var desk = room.GetComponentsInChildren<BoxCollider>().Single(c => c.size.x == 3.89f);
            Assert.That(AudioListener.volume, Is.Zero);
            Physics.SyncTransforms();
            var subject = clerk.transform.position;
            room.Player.Motor.Teleport(new Vector3(4.2f,subject.y+PlayerFactory.GroundedRootOffset,9.16f));
            yield return null;
            yield return View("approach", subject+new Vector3(-1.45f,1.6f,-3.83f), subject+Vector3.up*1.32f, 62);
            yield return View("portrait", subject+new Vector3(.082f,1.57f,-1.54f), subject+Vector3.up*1.46f, 28);
            yield return View("side", subject+new Vector3(2.44f,1.38f,-2.02f), subject+Vector3.up*1.12f, 51);

            var skins = clerk.GetComponentsInChildren<SkinnedMeshRenderer>();
            var face = skins.Single(s => s.name == "Face");
            Assert.That(face.sharedMesh.GetBlendShapeIndex("Blink"), Is.GreaterThanOrEqualTo(0));
            Assert.That(face.sharedMaterial.name, Is.EqualTo("CharacterFace"));
            Assert.That(face.sharedMesh.subMeshCount, Is.EqualTo(7));
            var block = new MaterialPropertyBlock();
            Color Pigment(int slot)
            {
                face.GetPropertyBlock(block, slot);
                return block.GetColor("_BaseColor");
            }
            Assert.That(Pigment(3).grayscale, Is.LessThan(Pigment(1).grayscale * .35f), "Pupil against sclera");
            Assert.That(Pigment(4).grayscale, Is.LessThan(Pigment(0).grayscale), "Brow against forehead");
            Assert.That(Pigment(5).g, Is.LessThan(Pigment(0).g), "Lips against cheek");
            var bounds = new Bounds(subject + Vector3.up, Vector3.zero);
            var baked = new Mesh();
            try
            {
                foreach (var skin in skins)
                {
                    Assert.That(skin.HasPropertyBlock(), Is.True, skin.name);
                    skin.BakeMesh(baked);
                    foreach (var vertex in baked.vertices)
                        bounds.Encapsulate(skin.transform.TransformPoint(vertex));
                }
            }
            finally { Object.Destroy(baked); }
            Assert.That(bounds.min.y, Is.EqualTo(subject.y).Within(.005));
            Assert.That(bounds.size.y, Is.EqualTo(1.68f).Within(.005));
            Assert.That(bounds.min.z, Is.GreaterThan(desk.bounds.max.z));
            Assert.That(bounds.max.z, Is.LessThan(12f), "Booth clearance");
            Assert.That(desk.bounds.Contains(new Vector3(subject.x,subject.y+.94f,10.28f)));
            Assert.That(clerk.GetComponent<CapsuleCollider>().enabled);
            GameSessionState.BeginNewGame();

            IEnumerator View(string shot, Vector3 eye, Vector3 target, float fov)
            {
                follow.SetFixedPose(eye, Quaternion.LookRotation(target-eye), fov);
                yield return null;
                yield return null;
                CaptureCurrentCamera(room.Camera, "CityHallClerk", shot, 1920, 1080);
            }
        }
    }
}
