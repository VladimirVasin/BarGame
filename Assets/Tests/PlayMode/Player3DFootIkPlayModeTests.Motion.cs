using System.Collections;
using System.IO;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class Player3DFootIkPlayModeTests
    {
        // A single clock and input recording for the original and revised rig.
        private static KeyboardState StreetKeys(float t)
        {
            if (t < .35f || t >= 12.9f) return default;
            if (t < .45f) return new KeyboardState(Key.W);
            if (t < .94f) return default;
            if (t < 2.85f) return new KeyboardState(Key.W);
            if (t < 3.55f) return default;
            if (t < 4.4f) return new KeyboardState(Key.W);
            if (t < 4.58f) return default;
            if (t < 5.55f) return new KeyboardState(Key.W, Key.D);
            if (t < 6.45f) return new KeyboardState(Key.A);
            if (t < 7.35f) return new KeyboardState(Key.S);
            if (t < 7.87f) return default;
            if (t < 8.84f) return new KeyboardState(Key.W);
            if (t < 10.6f) return new KeyboardState(Key.W, Key.LeftShift);
            if (t < 11.45f) return new KeyboardState(Key.W);
            if (t < 12.1f) return new KeyboardState(Key.W, Key.LeftShift, Key.A);
            return new KeyboardState(Key.W, Key.LeftShift, Key.D);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator MovementContinuity_RealKeysFourViews()
        {
            // When exporting, compare with the retained independent motor and
            // original clip bank at the same final presentation boundary.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BARGAME_MOTION_TAKE")))
            {
                yield return ReplayMotion(true);
                yield return TearDown();
                yield return SetUp();
            }
            yield return ReplayMotion(false);
        }

        private IEnumerator ReplayMotion(bool legacy)
        {
            var input = new InputTestFixture();
            bool focus = GameInput.MovementFocused;
            int interval = OnDemandRendering.renderFrameInterval;
            var camera = cameraObject.GetComponent<Camera>();
            var follow = cameraObject.AddComponent<PlayerCameraFollow>();
            follow.Initialize(camera, playerObject.transform, false);
            if (legacy) player.Motor.BindWalkingCamera(null);
            var light = new GameObject("Gait light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.75f;
            light.transform.rotation = Quaternion.Euler(43f, 135f, 0f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.32f, .37f, .41f);
            groundObject.transform.localScale = new Vector3(80f, .2f, 80f);
            Physics.SyncTransforms();
            string take = legacy ? "legacy" : System.Environment.GetEnvironmentVariable("BARGAME_MOTION_TAKE");
            bool record = !string.IsNullOrEmpty(take) && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            string path = Path.Combine("Captures", "HeroContinuity", legacy ? "legacy" : "after");
            if (record) Directory.CreateDirectory(path);
            const int w = 384, h = 256;
            var rt = record ? new RenderTexture(w, h, 24) : null;
            var strip = record ? new Texture2D(w*2,h*2,TextureFormat.RGB24,false) : null;
            var anchors = registry.Anchors;
            var bones = new [] { playerObject.transform, anchors.Pelvis, anchors.Chest, anchors.Head,
                anchors.LeftFoot, anchors.RightFoot, anchors.LeftGrip, anchors.RightGrip, camera.transform };
            input.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                player.Motor.enabled = true;
                for (int i=0; i<6; i++) yield return null;
                OnDemandRendering.renderFrameInterval = 32;
                using var data = record ? new StreamWriter(Path.Combine(path,"frames.csv")) : null;
                float maxSpeed=0f, maxYawJump=0f, previousYaw=0f;
                float slip = 0f, penetration = 0f;
                int slipFrame = 0, soleSamples = 0;
                int ankleFrame = 0, hipFrame = 0, rollFrame = 0;
                float ankleJump = 0f, hipJump = 0f, rollJump = 0f;
                float hipY = anchors.Pelvis.position.y;
                var footPositions = new Vector3[2];
                var footSteps = new Vector3[2];
                var footAngles = new Quaternion[2];
                string slipSide = null;
                bool loaded = false;
                Vector3 patch = default, anchor = default;
#if UNITY_EDITOR
                double micros = 1e6 / System.Diagnostics.Stopwatch.Frequency;
                PlayerGaitCost.Start();
#endif
                var previous=playerObject.transform.rotation;
                var probe = playerObject.AddComponent<PlayerRecoveryPresentationProbe>();
                System.Exception failure = null;
                int frame = -1;
                int captured = 0;
                void Sample()
                {
                    try { ReadFrame(frame); ++captured; }
                    catch (System.Exception error) { failure = error; }
                }
                for (int n=0; n<14*60; ++n)
                {
                    InputSystem.QueueStateEvent(keyboard, StreetKeys(n/60f));
                    yield return null;
                    if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                    frame = n;
                    probe.Sample = Sample;
                }
                yield return null;
                if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                Assert.That(captured, Is.EqualTo(840));
                void ReadFrame(int i)
                {
                    float yaw = Mathf.DeltaAngle(previous.eulerAngles.y, playerObject.transform.eulerAngles.y)*60f;
                    maxYawJump = Mathf.Max(maxYawJump, Mathf.Abs(yaw-previousYaw));
                    previousYaw=yaw;
                    previous=playerObject.transform.rotation;
                    float speed=player.Motor.PlanarVelocity.magnitude;
                    float dy = Mathf.Abs(anchors.Pelvis.position.y - hipY);
                    if (dy>hipJump) { hipJump=dy; hipFrame=i; }
                    hipY = anchors.Pelvis.position.y;
                    for (int j=0; j<2; ++j)
                    {
                        var foot = j==0 ? anchors.LeftFoot : anchors.RightFoot;
                        var step = foot.position - footPositions[j];
                        float jump = (step-footSteps[j]).magnitude;
                        float roll = Quaternion.Angle(foot.rotation,footAngles[j]);
                        if (i>1 && jump>ankleJump) { ankleJump=jump; ankleFrame=i; }
                        if (i>0 && roll>rollJump) { rollJump=roll; rollFrame=i; }
                        footPositions[j]=foot.position;
                        footSteps[j]=step;
                        footAngles[j]=foot.rotation;
                    }
                    maxSpeed=Mathf.Max(speed,maxSpeed);
                    if (i%180==0) Debug.Log($"Motion replay {take} frame {i}, speed {speed:F2}");
                    // Track the same material point on the bottom of the boot throughout
                    // midstance, not the moving ankle or a newly chosen lowest vertex.
                    bool left = presentation.StreetPhase < .5f;
                    float phase = presentation.StreetPhase - (left ? 0f : .5f);
                    var boot = left ? registry.Anchors.LeftFoot : registry.Anchors.RightFoot;
                    string side = left ? "foot.L" : "foot.R";
                    if (speed>1.55f && speed<1.8f && i>94 && i<172)
                    {
                        float height = GetLowestVisibleMeshY(registry, side);
                        penetration = Mathf.Max(penetration,-height);
                        if (phase >= .13f && phase <= .35f)
                        {
                            if (!loaded)
                            {
                                anchor = SoleCentre(boot,height,side);
                                patch = boot.InverseTransformPoint(anchor);
                                loaded = true;
                            }
                            float drift = Vector3.ProjectOnPlane(boot.TransformPoint(patch)-anchor,Vector3.up).magnitude;
                            if (drift > slip) { slip = drift; slipFrame = i; slipSide = side; }
                            ++soleSamples;
                        }
                        else loaded = false;
                    }
                    else loaded = false;
                    if (!record) return;
                    data.Write(i);
                    Value(speed); Value(yaw); Value(presentation.ForwardGaitCycle);
                    Value(presentation.LocomotionBlend); Value(presentation.RunBlend);
                    foreach(var bone in bones)
                    {
                        var p=bone.position;
                        var r=bone.rotation;
                        Value(p.x);Value(p.y);Value(p.z);
                        Value(r.x);Value(r.y);Value(r.z);Value(r.w);
                    }
                    Value(presentation.PocketWeight);
                    Value(presentation.StreetChanges);
                    data.WriteLine();
                    if(i%2==0)
                    {
                        var original=new Pose(camera.transform.position,camera.transform.rotation);
                        var previousRt=RenderTexture.active;
                        float fov=camera.fieldOfView;
                        try
                        {
                            camera.targetTexture=rt;
                            View(0,1);
                            camera.fieldOfView=38;
                            var centre=playerObject.transform.position+Vector3.up*.94f;
                            Orbit(new Vector3(3.35f,.08f,0),1,1);
                            Orbit(new Vector3(-1.85f,.32f,2.9f),0,0);
                            Orbit(new Vector3(.73f,-.21f,-2.85f),1,0);
                            File.WriteAllBytes(Path.Combine(path,(i/2).ToString("D4")+".jpg"),strip.EncodeToJPG(89));
                            void Orbit(Vector3 offset, int x,int y)
                            {
                                camera.transform.SetPositionAndRotation(centre+offset, Quaternion.LookRotation(-offset));
                                View(x,y);
                            }
                            void View(int x,int y)
                            {
                                camera.Render();
                                RenderTexture.active=rt;
                                strip.ReadPixels(new Rect(0,0,w,h),x*w,y*h,false);
                            }
                        }
                        finally
                        {
                            RenderTexture.active=previousRt;
                            camera.targetTexture=null;
                            camera.fieldOfView=fov;
                            camera.transform.SetPositionAndRotation(original.position,original.rotation);
                        }
                    }
                }
                Debug.Log($"Motion replay {take} max speed {maxSpeed:F3}, max angular velocity change {maxYawJump:F2}");
                Debug.Log($"Motion replay {take} boot acceleration {ankleJump*1000:F2}mm@{ankleFrame} roll {rollJump:F2}@{rollFrame} pelvis {hipJump*1000:F2}mm@{hipFrame}");
                if (!legacy) Debug.Log($"Motion replay loaded sole {slip*1000:F2} mm at {slipFrame} {slipSide}, penetration {penetration*1000:F2} mm, samples {soleSamples}");
#if UNITY_EDITOR
                Debug.Log($"Motion replay mean new logic {PlayerGaitCost.Ticks*micros/840:F2} us, allocations {PlayerGaitCost.Bytes} B, " +
                    $"garment {PlayerGaitCost.ClothTicks*micros/840:F2} us, {PlayerGaitCost.ClothBytes} B, calls {PlayerGaitCost.ClothCalls}");
                PlayerGaitCost.Enabled = false;
#endif
                Assert.That(maxSpeed, Is.GreaterThan(3f));
                if (legacy) yield break;
                Assert.That(soleSamples, Is.GreaterThan(3));
                Assert.That(maxYawJump, Is.LessThan(28f), "Yaw speed must carry across key edges");
                Assert.That(slip, Is.LessThanOrEqualTo(.015f), $"support slip, frame {slipFrame}");
                Assert.That(penetration, Is.LessThanOrEqualTo(.005f));
                Assert.That(hipJump, Is.LessThan(.035f), $"abrupt vertical correction at {hipFrame}");
                Assert.That(rollJump, Is.LessThan(9f), $"boot rotation at {rollFrame}");
                Assert.That(ankleJump, Is.LessThan(.09f), $"boot displacement change at {ankleFrame}");
                Assert.That(player.Motor.PlanarVelocity.magnitude, Is.LessThan(.1f));
                void Value(float x)
                {
                    data.Write(',');
                    data.Write(x.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            finally
            {
#if UNITY_EDITOR
                PlayerGaitCost.Enabled = false;
#endif
                OnDemandRendering.renderFrameInterval = interval;
                GameInput.HandleApplicationFocus(focus);
                input.TearDown();
                if (rt) { rt.Release(); Object.Destroy(rt); }
                if (strip) Object.Destroy(strip);
                Object.Destroy(light.gameObject);
            }
        }
        private Vector3 SoleCentre(Transform foot, float height, string side)
        {
            Vector3 centre = default;
            int count = 0;
            foreach (var part in registry.MeshBindings)
            {
                if (part == null || part.BoneName != side ||
                    !(part.Renderer is SkinnedMeshRenderer skin) || !skin.enabled) continue;
                skin.BakeMesh(bakedFootMesh,true);
                bakedFootMesh.GetVertices(bakedFootVertices);
                foreach(var p in bakedFootVertices)
                {
                    Vector3 v = skin.transform.TransformPoint(p);
                    if (v.y > height + .003f) continue;
                    centre += v;
                    ++count;
                }
            }
            Assert.That(count,Is.Positive,foot.name);
            return centre/count;
        }

        // Replay at real InputSystem boundaries. The last pass injects a
        // 95ms frame into every second without changing command timestamps.
        [UnityTest, Timeout(240000)]
        public IEnumerator MovementContinuity_FrameRateTerrainAndInterruptions()
        {
            var input = new InputTestFixture();
            bool focus = GameInput.MovementFocused;
            int interval = OnDemandRendering.renderFrameInterval;
            var camera = cameraObject.GetComponent<Camera>();
            var follow = cameraObject.AddComponent<PlayerCameraFollow>();
            follow.Initialize(camera, playerObject.transform, false);
            var motor = player.Motor;
            var lane = new GameObject("Kerb, treads, narrow pavement and door");
            var panel = new GameObject("Door action");
            var door = panel.AddComponent<PlayerDoorActionTarget>();
            var start = Vector3.up * PlayerFactory.GroundedRootOffset;
            groundObject.transform.localScale = new Vector3(100f, .2f, 100f);
            Block(.12f, 1.2f, .12f, 1f);
            for (int i = 0; i < 7; i++)
                Block(.085f * (1 + Mathf.Min(i, 6-i)), 2.6f + i * .52f, .085f * (1 + Mathf.Min(i, 6-i)), .52f);
            Block(2f, 8f, 2f, .25f);
            Block(2f, 4f, 2f, 9f, .63f, .14f);
            var slope = Block(.22f, 6.5f, .12f, 1.3f);
            slope.transform.rotation = Quaternion.Euler(-8f, 0f, 0f);
            lane.SetActive(false);
            Physics.SyncTransforms();
            input.Setup();
            try
            {
                var keys = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                motor.enabled = true;
                Assert.That(motor.CameraRelativeWalking, Is.False);
                OnDemandRendering.renderFrameInterval = 32;
                float reference = -1f;
                foreach (int hz in new [] {30,60,120,0})
                {
                    float step = hz == 0 ? 1f/60f : 1f/hz;
                    Time.captureDeltaTime = step;
#if UNITY_EDITOR
                    PlayerJacketGaitRig.Simulate = hz != 60;
                    PlayerGaitCost.Start();
#endif
                    Debug.Log($"Motion matrix {hz} Hz, free gait");
                    ResetLane(false);
                    for(int i=0;i<6;i++) yield return null;
                    float travel = 0f, worst = 0f, maxPocket = 0f;
                    int sample = 0;
                    var acts = new System.Collections.Generic.HashSet<string>();
                    for(float t=0; t<22f;)
                    {
                        float dt = hz == 0 && sample%55 == 36 ? .095f : step;
                        Time.captureDeltaTime = dt;
                        var command = StreetKeys(t);
                        if(t>=14f && t<14.38f) command = new KeyboardState(Key.D);
                        if(t>=14.9f && t<16.40f) command = new KeyboardState(Key.A);
                        if(t>=16.9f && t<17.6f && (int)(t*11)%2 == 1) command = new KeyboardState(Key.W);
                        if(t>=17.9f && t<19f) command = new KeyboardState(Key.W, (int)(t*8)%2 == 1 ? Key.A : Key.D);
                        if(t>=19f && t<20.24f) command = new KeyboardState(Key.W,Key.LeftShift);
                        if(t>=20.24f && t<21.8f) command = new KeyboardState(Key.D);
                        InputSystem.QueueStateEvent(keys,command);
                        var before = playerObject.transform.position;
                        yield return null;
                        if(t<2.82f) travel += (playerObject.transform.position-before).magnitude;
                        if (presentation.StreetAction != null) acts.Add(presentation.StreetAction);
                        maxPocket = Mathf.Max(maxPocket, presentation.PocketWeight);
                        worst = Mathf.Max(worst, motor.PlanarVelocity.magnitude);
                        ++sample;
                        t+=dt;
                    }
                    Time.captureDeltaTime = step;
                    Debug.Log($"Motion matrix {hz} Hz, approach {travel:F3} m, pocket {maxPocket:F2}, peak {worst:F3}, " +
                        string.Join(" ",acts));
#if UNITY_EDITOR
                    Debug.Log($"Motion matrix {hz} Hz garment simulation={PlayerJacketGaitRig.Simulate} " +
                        $"{1e6*PlayerGaitCost.ClothTicks/System.Diagnostics.Stopwatch.Frequency/sample:F2} us, " +
                        $"total new logic {1e6*PlayerGaitCost.Ticks/System.Diagnostics.Stopwatch.Frequency/sample:F2} us");
                    PlayerGaitCost.Enabled = false;
                    PlayerJacketGaitRig.Simulate = true;
#endif
                    Assert.That(acts.Count,Is.GreaterThan(6));
                    Assert.That(worst, Is.InRange(3.7f,4.35f));
                    if(reference<0f) reference=travel;
                    Assert.That(travel, Is.EqualTo(reference).Within(.22f));
                    ResetLane(true);
                    float high=0f;
                    for(int i=0; i<Mathf.CeilToInt(6.8f/step); i++)
                    {
                        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.W));
                        yield return null;
                        high = Mathf.Max(high,playerObject.transform.position.y);
                    }
                    Vector3 end = playerObject.transform.position;
                    Debug.Log($"Motion matrix {hz} Hz, obstacle z={end.z:F2}, highest tread {high:F3}");
                    Assert.That(end.z,Is.GreaterThan(.7f).And.LessThan(8f));
                    Assert.That(high,Is.GreaterThan(.09f));
                    ResetLane(false);
                    for (int i=0;i<6;i++) yield return null;
                    Assert.That(motor.TryApplyStreetImpulse(Vector3.right * .85f),Is.True);
                    presentation.SetIntoxication(.96f);
                    motor.SetSpeedMultiplier(.68f);
                    motor.SetBalanceYawScale(.62f);
                    for(int i=0; i<Mathf.CeilToInt(1.45f/step); i++)
                    {
                        InputSystem.QueueStateEvent(keys,new KeyboardState(Key.W));
                        yield return null;
                    }
                    using (GameTimeScaleRuntime.AcquirePause())
                    {
                        var stopped = playerObject.transform.position;
                        for(int i=0;i<4;i++) yield return null;
                        Assert.That(Vector3.Distance(stopped,playerObject.transform.position),Is.LessThan(.002f));
                    }
                    motor.SetSpeedMultiplier(1f);
                    motor.SetBalanceYawScale(1f);
                    presentation.SetIntoxication(0f);
                    InputSystem.QueueStateEvent(keys,new KeyboardState());
                    for(int i=0; i<Mathf.CeilToInt(.9f/step); i++) yield return null;
                    var dock = playerObject.transform.position + Vector3.forward * .6f;
                    door.Configure(PlayerDoorActionPlan.CreateStationary(dock + Vector3.forward,dock,Vector3.forward));
                    InputSystem.QueueStateEvent(keys,new KeyboardState(Key.E));
                    yield return null;
                    bool pressed = GameInput.IsHeld(GameInputAction.Interact);
                    bool finished = false;
                    bool began = pressed && door.TryBegin(player.Interactor,()=>finished=true);
                    InputSystem.QueueStateEvent(keys,new KeyboardState());
                    for(int i=0; began && i<Mathf.CeilToInt(5f/step) && !finished; i++) yield return null;
                    Debug.Log($"Motion matrix {hz} Hz, door key {pressed} started {began}, completed {finished}");
                    Assert.That(finished, Is.True);
                    yield return null;
                }

                void ResetLane(bool terrain)
                {
                    lane.SetActive(terrain);
                    motor.Teleport(start);
                    playerObject.transform.rotation = Quaternion.identity;
                    InputSystem.QueueStateEvent(keys,new KeyboardState());
                    follow.Snap();
                    Physics.SyncTransforms();
                }
            }
            finally
            {
#if UNITY_EDITOR
                PlayerGaitCost.Enabled = false;
                PlayerJacketGaitRig.Simulate = true;
#endif
                Time.captureDeltaTime = PinnedFrameSeconds;
                OnDemandRendering.renderFrameInterval = interval;
                GameInput.HandleApplicationFocus(focus);
                input.TearDown();
                Object.Destroy(lane);
                Object.Destroy(panel);
            }

            GameObject Block(float top, float z, float height, float depth, float x = 0f, float width = 1.7f)
            {
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.transform.SetParent(lane.transform,false);
                block.transform.position = new Vector3(x,top-height*.5f,z);
                block.transform.localScale = new Vector3(width,height,depth);
                return block;
            }
        }
    }
}
