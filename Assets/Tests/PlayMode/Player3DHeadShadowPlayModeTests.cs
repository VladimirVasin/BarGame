using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class Player3DHeadShadowPlayModeTests
    {
        [Test]
        public void FirstPersonHead_CastsItsSilhouetteAcrossOverlappingViews()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Rendered shadow needs a graphics device.");
            var hero = Object.Instantiate(Player3DResources.LoadPrefab());
            var registry = hero.GetComponentInChildren<Player3DAssetRegistry>(true);
            var head = new HashSet<Renderer>();
            foreach (var part in registry.MeshBindings)
                if (part?.Renderer != null && part.Renderer.enabled && Player3DHeadVisibility.IsHeadGeometry(part.BoneName))
                    head.Add(part.Renderer);
            Assert.That(head, Is.Not.Empty);
            var first = Player3DHeadVisibility.Hide(registry);
            var second = Player3DHeadVisibility.Hide(registry);
            try
            {
                first.Restore();
                Assert.That(Player3DHeadVisibility.IsHeadDrawn(registry), Is.False);
                VerifyProjectedHead(hero, head);
                second.Restore();
                Assert.That(Player3DHeadVisibility.IsHeadDrawn(registry), Is.True);
            }
            finally
            {
                first.Restore();
                second.Restore();
                Object.DestroyImmediate(hero);
            }
        }

        // Only the lit floor is inside this camera's crop. Removing the head
        // from the shadow pass must erase pixels at the end of the body's shadow.
        private static void VerifyProjectedHead(GameObject hero, HashSet<Renderer> head)
        {
            var setup = new GameObject("Head shadow proof");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(setup.transform, false);
            var surface = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            surface.SetColor("_BaseColor", new Color(.34f, .34f, .34f));
            floor.GetComponent<Renderer>().sharedMaterial = surface;
            floor.transform.localScale = new Vector3(12,.1f,8);
            var camera = new GameObject("Floor camera").AddComponent<Camera>();
            camera.transform.SetParent(setup.transform, false);
            var light = new GameObject("Low sun").AddComponent<Light>();
            light.transform.SetParent(setup.transform, false);
            var previousSun = RenderSettings.sun;
            var previousAmbient = RenderSettings.ambientMode;
            var previousAmbientLight = RenderSettings.ambientLight;
            var previousTarget = RenderTexture.active;
            var target = RenderTexture.GetTemporary(320,240,24);
            var pixels = new Texture2D(320,240,TextureFormat.RGB24,false);
            try
            {
                setup.transform.position = hero.transform.position = new Vector3(90,10,90);
                foreach (Transform part in hero.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = 29;
                floor.layer = 29;
                floor.transform.localPosition = Vector3.down*.05f;
                light.type = LightType.Directional;
                light.intensity = 2;
                light.shadows = LightShadows.Hard;
                light.transform.rotation = Quaternion.LookRotation(new Vector3(1,-.66f,0));
                RenderSettings.sun = light;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.gray * .16f;
                camera.cullingMask = 1 << 29;
                camera.orthographic = true;
                camera.orthographicSize = 1.2f;
                camera.transform.localPosition = new Vector3(2.3f,5,0);
                camera.transform.rotation = Quaternion.LookRotation(Vector3.down,Vector3.right);
                camera.targetTexture = target;
                Color32[] Frame(string name)
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,320,240),0,0);
                    pixels.Apply();
                    if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_HEAD_SHADOW") == "1")
                    {
                        string directory = System.IO.Path.Combine(Application.dataPath,"../Captures/FirstPersonShadow");
                        System.IO.Directory.CreateDirectory(directory);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,name+".png"),pixels.EncodeToPNG());
                    }
                    return pixels.GetPixels32();
                }
                var full = Frame("with-head");
                foreach (var part in head) part.enabled = false;
                var missing = Frame("without-head");
                int darker = 0;
                for (int i=0; i<full.Length; i++) if (full[i].r + 6 < missing[i].r) darker++;
                Assert.That(darker, Is.GreaterThan(20), "The hidden head must still darken the ground.");
            }
            finally
            {
                foreach (var part in head) part.enabled = true;
                RenderSettings.sun = previousSun;
                RenderSettings.ambientMode = previousAmbient;
                RenderSettings.ambientLight = previousAmbientLight;
                camera.targetTexture = null;
                RenderTexture.active = previousTarget;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(setup);
                Object.DestroyImmediate(surface);
            }
        }

    }
}
