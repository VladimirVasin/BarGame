#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Unity.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(180000)]
        [Explicit("Park casting, four pours, lamp response, local mirror cost and rendered views.")]
        public IEnumerator CityParkFountain()
        {
            bool background = Application.runInBackground;
            Application.runInBackground = true;
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareSupermarketReturn();
            GameSessionState.TryStartGameTimeAt(6 * 60);
            GameSessionState.TrySetDebugWeather(WeatherKind.LightRain);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
                CityGameRoot city = null;
                yield return WaitFor(() =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city != null && city.IsInitialized && city.LowerDistrictReady && !CompositionDriver.IsComposing;
                }, "Park not ready.");
                var mirror = city.World.Root.GetComponentsInChildren<CityFountainReflectionController>().Single();
                var root = mirror.transform.parent;
                var camera = city.Camera;
                var follow = camera.GetComponent<PlayerCameraFollow>();
                var player = city.Player;
                player.Motor.SetInputEnabled(false);
                player.Interactor.SetInputEnabled(false);
                follow.enabled = false;
                city.DayNight.enabled = false;
                var basin = root.GetComponentsInChildren<MeshRenderer>(true)
                    .First(r => r.sharedMaterial == CityFountainWaterResources.BasinMaterial);
                var approach = Shot.At("park", basin.bounds.center + new Vector3(3.2f, 1.9f, -3.2f),
                    basin.bounds.center, 53f);
                try
                {
                    MoveCityLightingObserver(city, approach);
                    yield return CheckFountainDemand(city, mirror, true);
                    yield return CheckParkFountainViews(city, mirror);
                }
                finally
                {
                    follow.enabled = true;
                    city.DayNight.enabled = true;
                }
            }
            finally
            {
                GameSessionState.TrySetDebugWeather(null);
                Application.runInBackground = background;
            }
        }

        // Undisplaced triangles before depth rejection. Report the footprint of each
        // draw separately. The basin shades foam in its water pass, without a decal.
        private static void LogFountainCoverage(Camera view, MeshRenderer jets, MeshRenderer basin)
        {
            double drops = 0, pours = 0, surface = 0;
            foreach (var part in new[] { jets, basin })
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                using var data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
                var source = data[0];
                using var vertices = new NativeArray<Vector3>(source.vertexCount, Allocator.Temp);
                using var motion = new NativeArray<Vector2>(source.vertexCount, Allocator.Temp);
                using var indices = new NativeArray<int>(source.GetSubMesh(0).indexCount, Allocator.Temp);
                source.GetVertices(vertices);
                source.GetIndices(indices, 0);
                if (part == jets) source.GetUVs(1, motion);
                var projected = new Vector2[source.vertexCount];
                for (int i = 0; i < vertices.Length; i++)
                {
                    var point = view.WorldToViewportPoint(part.transform.TransformPoint(vertices[i]));
                    Assert.That(point.z, Is.GreaterThan(view.nearClipPlane), part.name);
                    projected[i] = point;
                }
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = projected[indices[i]];
                    var b = projected[indices[i + 1]] - a;
                    var c = projected[indices[i + 2]] - a;
                    float area = .5f * (b.y * c.x - b.x * c.y);
                    if (area <= 0f) continue;
                    if (part == basin) surface += area;
                    else if (motion[indices[i]].x >= .5f) drops += area;
                    else pours += area;
                }
            }
            Debug.Log($"Park fountain projected area before clipping (% of view) basin {surface*100:F3}, " +
                $"pours {pours*100:F3}, drops {drops*100:F3}.");
        }

        private static IEnumerator CheckParkFountainViews(CityGameRoot city, CityFountainReflectionController mirror)
        {
            const string area = nameof(CityParkFountain);
            var root = mirror.transform.parent;
            var camera = city.Camera;
            var player = city.Player;
            var parts = root.GetComponentsInChildren<MeshRenderer>(true);
            var stone = parts.First(r => r.sharedMaterial == CityFountainWaterResources.MasonryMaterial);
            var jets = parts.First(r => r.sharedMaterial == CityFountainWaterResources.JetsMaterial);
            var basin = parts.First(r => r.sharedMaterial == CityFountainWaterResources.BasinMaterial);
            var capture = mirror.GetComponentInChildren<Camera>();
            Assert.That(capture.cullingMask, Is.EqualTo(1 << CityFountainReflectionController.CastingLayer));
            Assert.That(capture.farClipPlane, Is.LessThanOrEqualTo(6f));
            Assert.That(root.GetComponentsInChildren<Light>(), Is.Empty);
            Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
            foreach (var part in new[] { stone, jets, basin })
                Assert.That(UnityEditor.ShaderUtil.ShaderHasError(part.sharedMaterial.shader), Is.False, part.name);
            foreach (var part in new[] { stone, jets })
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord1), Is.True);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                Vector3 up = part.transform.InverseTransformDirection(Vector3.up);
                Debug.Log($"Park fountain {part.name} uses {part.sharedMaterial.shader.name}, " +
                    $"vertical in mesh space {up:F3}, local bounds {mesh.bounds.size:F4}.");
                Assert.That(Mathf.Abs(Vector3.Dot(part.transform.right, basin.transform.right)),
                    Is.GreaterThan(.999f), "The FBX must share the basin's horizontal X axis.");
                Vector3 localTop = mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, up);
                float clearance = part.bounds.max.y - part.transform.TransformPoint(localTop).y;
                Assert.That(clearance, Is.EqualTo(part == jets ? .23f : 0f).Within(.002f),
                    "Only the jets need extra culling space above the imported mesh for moving drops.");
            }
            Vector3 center = basin.transform.position;
            Vector3 origin = center - Vector3.up * CityFountainWaterBuilder.BasinWaterTopY;
            Vector3 front = basin.transform.forward, side = basin.transform.right;
            Assert.That(stone.bounds.min.y, Is.EqualTo(origin.y).Within(.02f));
            Assert.That(stone.bounds.size.y, Is.EqualTo(4.12f).Within(.02f));
            Assert.That(jets.bounds.min.y, Is.LessThan(center.y));
            Assert.That(jets.bounds.max.y - origin.y, Is.InRange(1.69f, 2.05f));
            var near = Shot.At("bowl", center + new Vector3(3.2f, 1.9f, -3.2f), center, 53f);
            var walk = Shot.At("walk", origin + front * 6.45f + side * 2.25f + Vector3.up * EyeHeight,
                origin + Vector3.up * 1.90f, 44f);
            var lateral = Shot.At("jets", origin - side * 3.9f + front * 1.2f + Vector3.up * 1.43f,
                origin + Vector3.up * 1.19f, 33f);
            var tangent = Shot.At("tangent", origin + side * 3.35f - front * 1.94f + Vector3.up * 1.17f,
                origin - front * 1.94f + Vector3.up * 1.15f, 39f);
            var overhead = Shot.At("overhead", center + Vector3.up * 6.9f - front * 1.6f,
                center, 52f);
            Assert.That(stone.gameObject.layer, Is.Not.EqualTo(CityFountainReflectionController.CastingLayer));
            var visible = player.GameObject.GetComponentsInChildren<Renderer>(true).Where(r => !r.forceRenderingOff).ToArray();
            try
            {
                foreach (var r in visible) r.forceRenderingOff = true;
                void Frame(Shot pose, string name)
                {
                    ApplyCityLightingPose(camera, pose);
                    city.Lighting.PrepareForCamera(camera);
                    CaptureCurrentCamera(camera, area, name, 1280, 720);
                }
                int count = mirror.CaptureCount;
                Frame(walk, "day");
                Frame(near, "bowl");
                LogFountainCoverage(camera, jets, basin);
                Frame(lateral, "outlets");
                Frame(tangent, "tangent");
                Frame(overhead, "overhead");
                GameSessionState.AdvanceGameTime((float)((18 * 60 + 30 - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                yield return WaitFor(() => mirror.CaptureCount > count, "Dusk reflection not published.");
                AssertCompleteWaterMirror(mirror);
                float dusk = jets.sharedMaterial.GetFloat("_NightFactor");
                Assert.That(dusk, Is.InRange(.2f, .8f));
                Assert.That(stone.sharedMaterial.GetFloat("_NightFactor"), Is.EqualTo(dusk).Within(.01f));
                Frame(walk, "dusk");
                count = mirror.CaptureCount;
                GameSessionState.AdvanceGameTime((float)((22 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                yield return WaitFor(() => mirror.CaptureCount > count, "Night reflection not published.");
                AssertCompleteWaterMirror(mirror);
                Assert.That(jets.sharedMaterial.GetFloat("_NightFactor"), Is.GreaterThan(.8f));
                Assert.That(stone.sharedMaterial.GetFloat("_NightFactor"), Is.GreaterThan(.8f));
                Frame(walk, "night");
                Frame(near, "night-bowl");
                Frame(lateral, "night-outlets");
                var portrait = Shot.At("bronze", origin + front * 4.2f + side * 1.55f + Vector3.up * EyeHeight,
                    origin + Vector3.up * 3.19f, 29f);
                Frame(portrait, "night-bronze");
                var data = camera.GetUniversalAdditionalCameraData();
                bool post = data.renderPostProcessing;
                try
                {
                    data.renderPostProcessing = false;
                    CaptureCurrentCamera(camera, area, "night-bronze-no-post", 1280, 720);
                }
                finally { data.renderPostProcessing = post; }
                count = mirror.CaptureCount;
                for (int i = 0; i < 10; i++) yield return null;
                Assert.That(mirror.CaptureCount, Is.EqualTo(count));

                var sounds = city.Soundscape;
                var loops = sounds.GetLoopSources();
                int voice = Enumerable.Range(0, loops.Count).Single(i =>
                    sounds.GetLoopDescriptor(i)?.Cue == CitySourceSoundId.ParkFountainLoop);
                var source = loops[voice];
                Vector3 anchor = source.transform.position;
                Vector3 offset = anchor - center;
                Assert.That(new Vector2(offset.x, offset.z).magnitude, Is.LessThan(.1f));
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
                Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                Assert.That(source.maxDistance, Is.GreaterThan(source.minDistance));
                MoveCityLightingObserver(city, walk);
                yield return WaitFor(() => source.volume > .001f, "No fountain sound on the park path.");
                var away = Shot.At("beyond-park", origin + front * (source.maxDistance + 4f) +
                    Vector3.up * EyeHeight, center, 53f);
                MoveCityLightingObserver(city, away);
                yield return WaitFor(() => source.volume < .0005f, "Fountain still audible beyond its radius.");
                MoveCityLightingObserver(city, near);
                yield return WaitFor(() => source.volume > .001f, "Fountain did not resume at the basin.");
                Assert.That(sounds.GetLoopSources()[voice], Is.SameAs(source));
                Assert.That(source.transform.position, Is.EqualTo(anchor));
                Debug.Log($"Park fountain loop radius {source.minDistance:F1}..{source.maxDistance:F1}, " +
                    $"spread {source.spread:F1}, offset {offset:F2}.");
            }
            finally
            {
                foreach (var r in visible) if (r != null) r.forceRenderingOff = false;
            }
        }
    }
}
#endif
