using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed partial class CityParkingLife
    {
        private static readonly Vector3 CrateRest = new(0f, .815f, -1.715f);
        private const float StandX = 7.42f;
        private const float StandZ = 6.5f;
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly int Tint = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private Transform door, hatch, crate, stand;
        private readonly Transform[] wheels = new Transform[4];
        private Renderer rainShadow, headlamps, tailLamps;
        private MaterialPropertyBlock road;
        private MaterialPropertyBlock lampProperties;
        private int lightState = -1;
        private float previousFilm = -1f;

        private AudioSource engine, latch;
        private CityWorkSoundPath enginePath, latchPath;
        private bool audioPaused;

        private void BuildAudio()
        {
            AudioSource Emitter(string name, Vector3 local, bool loop)
            {
                var anchor = new GameObject(name);
                anchor.SetActive(false);
                anchor.transform.SetParent(Vehicle, false);
                anchor.transform.localPosition = local;
                var source = anchor.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = loop;
                anchor.SetActive(true);
                return source;
            }
            engine = Emitter("Engine bay", new Vector3(0f, .76f, 1.43f), true);
            latch = Emitter("Door catch", Vector3.zero, false);
            enginePath = new CityWorkSoundPath(engine, CityWorkAudio.Configure(engine, false, 3800f, 22f, false));
            latchPath = new CityWorkSoundPath(latch, CityWorkAudio.Configure(latch, false, 6400f, 13f, false));
            engine.clip = LastRouteCarAudio.GetLoopClip(LastRouteCarLoopKind.Engine);
            latch.clip = LastRouteCarAudio.GetCueClip(LastRouteCarCueKind.DoorLatch);
        }

        private void PauseAudio()
        {
            if (audioPaused || engine == null) return;
            engine.Pause();
            latch.Pause();
            audioPaused = true;
        }

        private void SampleAudio(float before, float seconds)
        {
            if (!Vehicle.gameObject.activeInHierarchy) return;
            if (audioPaused)
            {
                engine.UnPause();
                latch.UnPause();
                audioPaused = false;
            }
            float distance = (city.Camera.transform.position - Vehicle.position).sqrMagnitude;
            if (distance < 22f * 22f && (seconds <= 10.18f || seconds >= 75.52f))
            {
                float moving = blocked || seconds == before ? 0f : seconds < DriveIn ?
                    Mathf.Sin(Mathf.PI * seconds / DriveIn) : seconds < ReverseStop ?
                    Mathf.Sin(Mathf.PI * Mathf.InverseLerp(DriveOut, ReverseStop, seconds)) :
                    Mathf.Sin(Mathf.PI * Mathf.InverseLerp(ReverseStop + .45f, ClearLot, seconds));
                engine.pitch = LastRouteCarAudioMix.EnginePitchAtZero + .38f * moving;
                enginePath.Apply(.135f + .095f * moving, Vehicle);
                if (!engine.isPlaying) engine.Play();
            }
            else if (engine.isPlaying) engine.Stop();

            if (distance > 13f * 13f || seconds <= before || seconds - before > .16f) return;
            bool Closed(float time) => before < time && seconds >= time;
            bool rear = Closed(2f * TurnBack - 19.3f);
            if (!rear && !Closed(14.72f) && !Closed(2f * TurnBack - 10.45f)) return;
            latch.transform.localPosition = rear ? new Vector3(0f, .88f, -2.04f) : new Vector3(-.9f, .85f, .04f);
            latch.pitch = rear ? .86f : 1f;
            latchPath.ApplyContact(.27f, Vehicle);
            latch.Play();
        }

        private void BuildModel()
        {
            string key = van ? "CityParcelVan" : "CityEstate";
            var asset = Resources.Load<GameObject>("City/DistrictParking/" + key);
            if (!asset) throw new InvalidOperationException("Missing parking vehicle " + key);
            Vehicle = new GameObject(key).transform;
            Vehicle.SetParent(transform, false);
            var model = Instantiate(asset, Vehicle, false).transform;

            // Preserve the FBX unit conversion on the authored node. Its parent is a metre
            // frame, centred on the imported pivot, for the hinge/axle and collision.
            Transform Pivot(string name, Transform parent)
            {
                Transform part = CityPedestrianHandProps.FindSocket(model, name);
                if (!part) throw new InvalidOperationException(key + " is missing its " + name + " joint.");
                var frame = new GameObject(name + " joint").transform;
                frame.SetParent(parent, false);
                frame.position = part.position;
                part.SetParent(frame, true);
                return frame;
            }

            BindMaterials(model);
            door = Pivot("Door", Vehicle);
            hatch = Pivot("Hatch", Vehicle);
            wheels[0] = Pivot("FrontLeft", Vehicle);
            wheels[1] = Pivot("FrontRight", Vehicle);
            wheels[2] = Pivot("RearLeft", Vehicle);
            wheels[3] = Pivot("RearRight", Vehicle);
            crate = Pivot("Crate", transform);
            stand = Pivot("Stand", transform);
            stand.SetPositionAndRotation(Plan.Point(StandX, StandZ), level);
            var standCollider = stand.gameObject.AddComponent<BoxCollider>();
            standCollider.center = Vector3.up * .308f;
            standCollider.size = new Vector3(.748f, .611f, .525f);
            var load = crate.gameObject.AddComponent<BoxCollider>();
            load.size = new Vector3(.478f, .298f, .39f);
            var screen = Pivot("RainShadow", transform);
            screen.SetPositionAndRotation(bayPosition + Vector3.up * .001f,
                Quaternion.LookRotation(Plan.Point(0f, 2f) - Plan.Point(0f, 0f), tilted * Vector3.up));

            var body = Vehicle.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var solid = Vehicle.gameObject.AddComponent<BoxCollider>();
            float height = van ? 2.1f : 1.73f;
            solid.center = Vector3.up * ((height + .18f) * .5f);
            solid.size = new Vector3(1.79f, height - .18f, 4.17f);
            hull = new Bounds(solid.center, solid.size);
            var leaf = door.gameObject.AddComponent<BoxCollider>();
            leaf.center = new Vector3(0f, .6f, -.55f);
            leaf.size = new Vector3(.097f, 1.2f, 1.09f);
            var rear = hatch.gameObject.AddComponent<BoxCollider>();
            rear.center = Vector3.down * ((height - .715f) * .5f);
            rear.size = new Vector3(1.45f, height - .715f, .082f);
        }

        // Reuse the actual city's metal, glass, paint, tyre and lamp materials. Only the
        // vehicle paint colour and the lens emission differ from the moving sedan.
        private void BindMaterials(Transform model)
        {
            lampProperties = new MaterialPropertyBlock();
            var registry = LastRouteCarAssetRegistry.LoadPrefab().GetComponentInChildren<LastRouteCarAssetRegistry>(true);
            var paint = van ? new Color(.394f, .473f, .436f) : new Color(.44f, .238f, .19f);
            var properties = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                string role = renderer.name.Substring(renderer.name.IndexOf('_') + 1);
                if (role == "Asphalt")
                {
                    rainShadow = renderer;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.sharedMaterial = GroundSurfaceAppearance.SharedMaterial;
                    road = CityExteriorAppearance.CreateBuildingPerimeterProperties();
                    renderer.SetPropertyBlock(road);
                    continue;
                }
                if (role == "Wood")
                {
                    // The same industrial packing case travels to both lots.
                    CityBuildingSurfaceAppearance.Apply(renderer, CityDistrictKind.Industrial, CityBuildingSurfaceKind.CargoTimber,
                        new Color(.652f, .48f, .329f));
                    continue;
                }
                var slot = (LastRouteCarMaterialSlot)Enum.Parse(typeof(LastRouteCarMaterialSlot), role);
                Material finish = null;
                foreach (var item in registry.Bindings)
                    if (item.MaterialSlot == slot) { finish = item.Renderer.sharedMaterial; break; }
                if (!finish) throw new InvalidOperationException("Missing vehicle finish " + role);
                renderer.sharedMaterial = finish;
                if (slot == LastRouteCarMaterialSlot.Headlight) headlamps = renderer;
                if (slot == LastRouteCarMaterialSlot.TailLight) tailLamps = renderer;
                if (slot == LastRouteCarMaterialSlot.Glass) renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (slot is LastRouteCarMaterialSlot.Body or LastRouteCarMaterialSlot.AccentPaint
                    or LastRouteCarMaterialSlot.Glass)
                {
                    properties.Clear();
                    Color tint = slot == LastRouteCarMaterialSlot.Body ? paint :
                        slot == LastRouteCarMaterialSlot.Glass ? new Color(.492f, .55f, .524f, .28f) : paint * .84f;
                    properties.SetColor(Tint, tint);
                    properties.SetColor(ColorId, tint);
                    renderer.SetPropertyBlock(properties);
                }
            }
        }

        private void PlaceCrate(Vector3 position, Quaternion rotation) => crate.SetPositionAndRotation(position, rotation);

        private void SwingDoors(float t)
        {
            float doorAngle = Ease(10.45f, 11.64f, t) - Ease(13.63f, 14.72f, t);
            door.localRotation = Quaternion.AngleAxis(68f * doorAngle, Vector3.up);
            hatch.localRotation = Quaternion.AngleAxis(112f * Ease(19.3f, 21.8f, t), Vector3.right);
        }

        private void SampleWheels(float roll, float steer, float seconds)
        {
            Quaternion axle = Quaternion.AngleAxis(roll * Mathf.Rad2Deg / .326f, Vector3.right);
            Quaternion front = Quaternion.AngleAxis(steer, Vector3.up) * axle;
            for (int i = 0; i < wheels.Length; i++) wheels[i].localRotation = i < 2 ? front : axle;

            int signal = seconds is > 10.12f and < 75.7f ? 0 :
                seconds is > 8f and < 11f || (seconds > ReverseStop - 1f && seconds < ReverseStop + .44f) ? 2 : 1;
            if (signal == lightState) return;
            lightState = signal;
            lampProperties.SetColor(Emission, signal == 0 ? Color.black :
                LastRouteCarHeadlights.LensColor * LastRouteCarHeadlights.LensEmission);
            headlamps.SetPropertyBlock(lampProperties);
            lampProperties.SetColor(Emission, new Color(.62f, .098f, .045f) * signal);
            tailLamps.SetPropertyBlock(lampProperties);
        }

        // The same asphalt chart as the pad below. Under cover it stays damp. After
        // departure the current film catches up and the duplicate surface is retired.
        private void UpdateRainShadow(float seconds)
        {
            float cover = Ease(DriveIn, DriveIn + 16f, seconds) * (1f - Ease(DriveOut, ClearLot + 4f, seconds));
            bool visible = cover > .005f;
            if (rainShadow.enabled != visible) rainShadow.enabled = visible;
            if (!visible) return;
            float film = CityWetSurfaceRegistry.CurrentWetness * (1f - .76f * cover);
            if (Mathf.Abs(film - previousFilm) < .007f) return;
            previousFilm = film;
            CityWetSurfaceSample surface = CityWetSurfaceRules.Evaluate(CityWetSurfaceKind.Road, film);
            road.SetColor(Tint, surface.Tint);
            road.SetColor(ColorId, surface.Tint);
            road.SetFloat(Smoothness, surface.Smoothness);
            road.SetFloat(GroundSurfaceAppearance.WetnessId, film);
            rainShadow.SetPropertyBlock(road);
        }
    }
}
