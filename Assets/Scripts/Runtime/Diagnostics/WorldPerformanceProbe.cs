#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // A route runs in its own measurement Player. An observer can also accompany
    // CityPerformanceJourney, joining the two streams by Time.frameCount.
    [DefaultExecutionOrder(32000)]
    internal sealed partial class WorldPerformanceProbe : MonoBehaviour
    {
        private const string Flag = "-bp-world-probe";
        internal const string TraceFlag = "-bp-world-record";
        private static WorldPerformanceProbe instance;
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private static bool Free => !SceneTransitionService.IsTransitioning && !AreaTravelService.IsTraveling;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, Flag);
            if (at < 0) return;
            AudioListener.volume = 0f;
            Application.runInBackground = true;
            if (at + 2 >= args.Length || !Path.IsPathRooted(args[at + 2]) || File.Exists(args[at + 2]))
            {
                Debug.LogError("Expected a route and a new absolute output path.");
                Application.Quit(2);
                return;
            }

            var host = new GameObject("World performance probe");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<WorldPerformanceProbe>();
            instance.route = args[at + 1];
            instance.output = args[at + 2];
            instance.review = Array.IndexOf(args, "-bp-world-review") >= 0;
            if (Array.IndexOf(args, TraceFlag) < 0) return;
            if (instance.review || !Debug.isDebugBuild || UnityEngine.Profiling.Profiler.enabled ||
                Array.IndexOf(args, "-bp-city-pso-record") >= 0)
            {
                instance.Fail("Recording requires an idle Development Player and a single trace.");
                return;
            }
            instance.trace = new GraphicsStateCollection();
            if (!instance.trace.BeginTrace()) instance.Fail("Graphics state trace unavailable.");
        }

        internal static void Observe(in CameraData data, int visibleLights)
        {
            if (!instance || !data.camera || data.renderType != CameraRenderType.Base ||
                data.camera.cameraType != CameraType.Game) return;
            instance.width = data.cameraTargetDescriptor.width;
            instance.height = data.cameraTargetDescriptor.height;
            instance.lights = visibleLights;
            instance.cameras++;
            string name = data.camera.gameObject.scene.name;
            if (name == SceneIds.DoorTransition || name == SceneIds.AreaLoading) instance.screen = name;
        }

        private struct Sample
        {
            internal string Phase, Scene;
            internal double Time, Interval, Gpu, Main, Render;
            internal int Frame, Count, Focus, Width, Height, Lights, Cameras, Collections;
            internal long Draw, Pass, Triangles, Shadows, Memory, Managed, MainLoop, Allocated;
            internal uint Uploads;
            internal long Reservation, Sensor, Schedule, Port, Truck, TruckView, Garland, Snow, Posture, HouseReflection;
        }

        private string route, output, screen, phase = "Boot", scene = SceneIds.MainMenu;
        private int index, width, height, lights, cameras;
        private double start, last, progress;
        private bool done, review;
        private Camera panCamera;
        private Quaternion rotation;
        private GraphicsStateCollection trace;
        private readonly Sample[] samples = new Sample[112000];
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private ulong stamp;
        private ProfilerRecorder draw, passes, triangles, shadows, memory, managed, loop, allocated;

        private static long Read(ProfilerRecorder recorder) =>
            recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;

        private void Awake()
        {
            start = last = progress = Now;
            draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            shadows = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            managed = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory");
            allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            loop = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            SceneManager.activeSceneChanged += Changed;
            SceneManager.sceneLoaded += Loaded;
            Application.quitting += Save;
        }

        private void Changed(Scene from, Scene to) => scene = to.name;
        private void Loaded(Scene loaded, LoadSceneMode mode) =>
            Debug.Log($"WORLD LOAD {Now:F3} {loaded.name} {mode}");

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= Changed;
            SceneManager.sceneLoaded -= Loaded;
            Application.quitting -= Save;
            draw.Dispose(); passes.Dispose(); triangles.Dispose(); shadows.Dispose();
            memory.Dispose(); managed.Dispose(); allocated.Dispose(); loop.Dispose();
            if (trace)
            {
                if (trace.isTracing) trace.EndTrace();
                Destroy(trace);
            }
            instance = null;
        }

        private void Update()
        {
            if (done) return;
            double time = Now;
            if (index == samples.Length || time - start > 430 || AudioListener.volume != 0f)
            {
                Fail("Sample limit, timeout or unmuted audio.");
                return;
            }
            ref Sample s = ref samples[index++];
            s.Time = time;
            s.Interval = (time - last) * 1000;
            last = time;
            s.Frame = Time.frameCount;
            s.Phase = phase;
            s.Scene = screen ?? scene;
            screen = null;
            s.Count = SceneManager.sceneCount;
            s.Focus = Application.isFocused ? 1 : 0;
            s.Width = width; s.Height = height; s.Lights = lights; s.Cameras = cameras;
            cameras = 0;
            s.Collections = GC.CollectionCount(0);
            s.Draw = Read(draw); s.Pass = Read(passes); s.Triangles = Read(triangles); s.Shadows = Read(shadows);
            s.Memory = Read(memory); s.Managed = Read(managed); s.MainLoop = Read(loop); s.Allocated = Read(allocated);
            s.Uploads = UnityEngine.Shaders.VariantsUploadedToGpuLastFrame.count;
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp != stamp)
            {
                stamp = timing[0].frameStartTimestamp;
                s.Gpu = timing[0].gpuFrameTime;
                s.Main = timing[0].cpuMainThreadFrameTime;
                s.Render = timing[0].cpuRenderThreadFrameTime;
            }
            s.Reservation = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Reservation);
            s.Sensor = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Sensor);
            s.Schedule = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Schedule);
            s.Port = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Port);
            s.Truck = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Truck);
            s.TruckView = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.TruckView);
            s.Garland = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Garland);
            s.Snow = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Snow);
            s.Posture = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Posture);
            s.HouseReflection = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.HouseReflection);
            FrameTimingManager.CaptureFrameTimings();
            if (time - progress > 10)
            {
                Debug.Log($"WORLD PROGRESS {phase} {time:F2} {index}");
                progress = time;
            }
        }

        private void LateUpdate()
        {
            if (panCamera) panCamera.transform.rotation = rotation;
        }

        private void Mark(string name)
        {
            if (phase == name) return;
            phase = name;
            Debug.Log($"WORLD PHASE {Now:F4} {phase} {index} {scene} {Screen.width}x{Screen.height}");
        }

        private IEnumerator Frames(string name, int count)
        {
            Mark(name);
            for (int i = 0; i < count; i++) yield return null;
            if (!review || name is not ("idle" or "return_stair" or "after_walk" or
                "warehouse_after_ambush" or "lab_ready_Zombie")) yield break;
            // Image readback changes frame pacing. Only do it on separate review runs.
            yield return new WaitForEndOfFrame();
            string path = Path.ChangeExtension(output, name + ".png");
            Require(!File.Exists(path), "Review image exists");
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(path, image.EncodeToPNG()); }
            finally { Destroy(image); }
        }

        private IEnumerator WaitFor(string name, Func<bool> ready, double seconds = 90)
        {
            Mark(name);
            double deadline = Now + seconds;
            while (!ready())
            {
                if (Now > deadline) throw new TimeoutException(name);
                yield return null;
            }
        }

        private IEnumerator Pan(string name, Camera view)
        {
            if (!view) throw new InvalidOperationException("No camera for " + name);
            Mark(name);
            var original = view.transform.rotation;
            panCamera = view;
            for (int i = 1; i <= 180; i++)
            {
                rotation = Quaternion.AngleAxis(i * 2f, Vector3.up) * original;
                yield return null;
            }
            panCamera = null;
            view.transform.rotation = original;
        }

        private void Fail(string message)
        {
            Debug.LogError($"WORLD FAILED {route} {phase} {message}");
            done = true;
            Application.Quit(3);
        }

        private void Save()
        {
            if (done) return;
            done = true;
            if (route != "journey") GraphicCosts.Stop();
            if (trace)
            {
                trace.EndTrace();
                if (trace.totalGraphicsStateCount == 0 || !trace.SaveToFile(output))
                    throw new IOException("No graphics states exported.");
                Debug.Log($"WORLD RECORDED {route} {trace.totalGraphicsStateCount}");
                return;
            }
            if (review)
            {
                Debug.Log($"WORLD REVIEW {route}");
                return;
            }
            using var writer = new StreamWriter(output, false);
            writer.WriteLine("phase,scene,t,ms,f,n,focus,w,h,lights,cams,gen,draw,setpass,tri,shad,gc,mem,managed,mt,up,gpu,main,render,reservationNs,sensorNs,scheduleNs,portNs,truckNs,truckViewNs,garlandNs,snowNs,postureNs,houseReflectionNs");
            for (int i = 0; i < index; i++)
            {
                ref Sample r = ref samples[i];
                writer.WriteLine(FormattableString.Invariant($"{r.Phase},{r.Scene},{r.Time:F6},{r.Interval:F5},{r.Frame},{r.Count},{r.Focus},{r.Width},{r.Height},{r.Lights},{r.Cameras},{r.Collections},{r.Draw},{r.Pass},{r.Triangles},{r.Shadows},{r.Allocated},{r.Memory},{r.Managed},{r.MainLoop},{r.Uploads},{r.Gpu:F5},{r.Main:F5},{r.Render:F5},{r.Reservation},{r.Sensor},{r.Schedule},{r.Port},{r.Truck},{r.TruckView},{r.Garland},{r.Snow},{r.Posture},{r.HouseReflection}"));
            }
            Debug.Log($"WORLD SAVED {route} {index}");
        }

        private IEnumerator Start()
        {
            yield return null;
            Debug.Log($"WORLD INFO {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} {Application.unityVersion} {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (route == "journey") { Mark("Journey"); yield break; }
            if (!trace) GraphicCosts.Begin();
            var stack = new Stack<IEnumerator>();
            stack.Push(Route());
            try
            {
                while (stack.Count > 0 && !done)
                {
                    object next;
                    try
                    {
                        var step = stack.Peek();
                        if (!step.MoveNext()) { stack.Pop(); continue; }
                        next = step.Current;
                    }
                    catch (Exception error) { Fail(error.ToString()); yield break; }
                    if (next is IEnumerator nested) stack.Push(nested);
                    else yield return next;
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            }
            if (!done)
            {
                Save();
                Application.Quit(0);
            }
        }
    }
}
#endif
