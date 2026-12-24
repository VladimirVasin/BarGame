using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class TheaterSceneSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            System.Type.GetType("BarPromenade.Editor.ProjectSceneSetup, BarPromenade.Editor", true)
                .GetMethod("ConfigureTheaterScene").Invoke(null,null);
#endif
        }
    }

    public sealed partial class CityTerracePilotPlayModeTests
    {
        private static readonly int[] TheaterLooks = { HeroCorruptionRules.FirstLevel, HeroCorruptionRules.LastLevel };

        [UnityTest, Category("TheaterEnding"), Timeout(60000)]
        public IEnumerator Theater_FallenHeroKeepsAppearance([ValueSource(nameof(TheaterLooks))] int level)
        {
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(level), Is.True);
            var room = new GameObject("Before the cut").AddComponent<TheaterInteriorRoot>();
            var actor = room.Player.GameObject.AddComponent<CombatActor>();
            actor.InitializeHero(room.Player, CombatLoadoutSelection.PistolOnly);
            var head = CityPedestrianHandProps.FindSocket(actor.DamageRigRoot, "head");
            var shot = new TheaterEnding.Shot(actor, head, head.position);
            Assert.That(SceneTransitionService.RequestEnding(shot), Is.True);
            while (SceneTransitionService.IsTransitioning) yield return null;
            pilotScene = SceneManager.GetActiveScene();
            var ending = Object.FindAnyObjectByType<TheaterEnding>();
            Assert.That(ending, Is.Not.Null);
            while (ending.TimeOnStage < 3f) yield return null;
            Assert.That(ending.GetComponent<CombatHeadDestruction>().DetachedSectorCountFor(ending.Hero), Is.Positive);
            Assert.That(ending.Hero.State.IsDefeated, Is.True);

            // Check even disabled pieces, as they supply the detached baked meshes.
            bool hair = false, face = false, visibleHair = false;
            foreach (var part in ending.Hero.DamageRigRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!part.name.StartsWith("Fracture Sector", System.StringComparison.Ordinal)) continue;
                var source = part.transform.parent.GetComponent<SkinnedMeshRenderer>();
                bool fringe = source.name.StartsWith("GEO_HairCurtain.", System.StringComparison.Ordinal);
                if (!fringe && source.name != "GEO_FaceSurface") continue;
                string channel = fringe ? (level == HeroCorruptionRules.FirstLevel ? "HeroHairShort" : "HeroHairLong")
                    : PlayerCorruptionAppearance.ShapeName;
                int shape = CharacterJointDeformation.FindShape(part.sharedMesh, channel);
                Assert.That(shape, Is.GreaterThanOrEqualTo(0), part.name + " lost " + channel);
                Assert.That(shape, Is.EqualTo(CharacterJointDeformation.FindShape(source.sharedMesh, channel)));
                float expected = fringe || level == HeroCorruptionRules.LastLevel ? 100f : 0f;
                Assert.That(part.GetBlendShapeWeight(shape), Is.EqualTo(expected).Within(.001f), part.name);
                var delta = new Vector3[part.sharedMesh.vertexCount];
                part.sharedMesh.GetBlendShapeFrameVertices(shape, 0, delta, null, null);
                if (!delta.Any(v => v.sqrMagnitude > 1e-14f)) continue;
                if (fringe) { hair = true; visibleHair |= part.enabled; }
                else face = true;
            }
            Assert.That(hair && face && visibleHair, Is.True, "The fallen hero must keep the authored face and fringe.");
            Assert.That(AudioListener.volume, Is.Zero);
            AreaCaptureFixture.CaptureCurrentCamera(ending.GetComponent<TheaterInteriorRoot>().Camera,
                "TheaterHero", "fallen-" + level, 1600, 900);
        }

        [UnityTest]
        public IEnumerator Theater_WaitingHandsSeparateAtTheWrist()
        {
            // Inspect both waiting poses without replaying the pistol sequence.
            var room = new GameObject("Theater pose check").AddComponent<TheaterInteriorRoot>();
            room.Keeper.gameObject.SetActive(false);
            var keeper = new GameObject("Keeper").AddComponent<TheaterKeeper>();
            keeper.transform.SetParent(room.transform,false);
            keeper.Initialize(room,true);
            var pair = new TheaterDuet(keeper);
            var camera = room.Camera;
            camera.GetComponent<PlayerCameraFollow>().enabled = false;
            yield return null;
            pair.Advance(.05f,25,-1);
            Frame("house",new Vector3(0,3.16f,14.34f),Quaternion.Euler(25,180,0),48);
            Portrait("keeper",keeper.transform);
            Portrait("engraver",pair.Artist.transform);

            var actor = keeper.Actor;
            var artist = pair.Artist;
            Assert.That(Vector3.Distance(actor.RightGrip.position,actor.LeftGrip.position),Is.InRange(.045f,.12f));
            Assert.That(artist.RightGrip.position.y-artist.LeftGrip.position.y,Is.InRange(.095f,.15f));
            Assert.That(artist.LeftGrip.position.x-artist.RightGrip.position.x,Is.InRange(.25f,.34f));
            Assert.That(AudioListener.volume,Is.Zero);

            var skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Keeper");
            var source = Resources.Load<GameObject>(TheaterKeeper.ModelPath)
                .GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Keeper");
            for (int i=0;i<source.sharedMesh.blendShapeCount;i++)
                Assert.That(source.GetBlendShapeWeight(i),Is.Zero,source.sharedMesh.GetBlendShapeName(i));
            int Shape(string key) => CharacterJointDeformation.FindShape(skin.sharedMesh,"Face."+key);
            foreach (string key in new[]{"Blink","Open","Round","Wide","Teeth","Raise","Frown","HalfSmile"})
                Assert.That(Shape(key),Is.GreaterThanOrEqualTo(0),key);
            int smile = Shape("HalfSmile");
            Assert.That(skin.GetBlendShapeWeight(smile),Is.Zero);
            // Just before the first line, the corner of his mouth lifts in silence.
            pair.Advance(.05f,35,9.66f);
            // Let Unity update the skinned buffers between camera captures.
            yield return null;
            Assert.That(skin.GetBlendShapeWeight(smile),Is.GreaterThan(98));
            Assert.That(skin.GetBlendShapeWeight(Shape("Open")),Is.Zero);
            var focus = keeper.transform.position+Vector3.up*1.57f;
            var close = focus + Quaternion.Euler(0,30,0)*Vector3.forward*.59f;
            Frame("half-smile",close,Quaternion.LookRotation(focus-close),40);
            var presenter = new SpeechFaceAtlasPresenter();
            Assert.That(presenter.ConfigureSculpt(skin),Is.True);
            var mouthShapes = new[]{"Open","Round","Wide","Teeth"}.Select(Shape).ToArray();
            foreach (SpeechMouthPose mouth in System.Enum.GetValues(typeof(SpeechMouthPose)))
            {
                presenter.Apply(new SpeechFacePose(mouth,SpeechFaceExpression.Rest));
                Assert.That(mouthShapes.Count(index=>skin.GetBlendShapeWeight(index)>0),
                    Is.EqualTo(mouth==SpeechMouthPose.Closed ? 0 : 1),mouth.ToString());
                Assert.That(skin.GetBlendShapeWeight(smile),Is.GreaterThan(98));
                if (mouth==SpeechMouthPose.Open)
                {
                    yield return null;
                    Frame("speaking-smile",close,Quaternion.LookRotation(focus-close),40);
                }
            }
            keeper.PerformEnding(.05f,0,0,0,0);
            Assert.That(skin.GetBlendShapeWeight(smile),Is.Zero);

            void Portrait(string name,Transform person)
            {
                var target = person.position+Vector3.up*1.19f;
                var eye = target+new Vector3(.18f,.09f,.95f);
                Frame(name,eye,Quaternion.LookRotation(target-eye),54);
            }

            void Frame(string name,Vector3 eye,Quaternion pose,float lens)
            {
                camera.transform.SetPositionAndRotation(eye,pose);
                camera.fieldOfView = lens;
                AreaCaptureFixture.CaptureCurrentCamera(camera,"TheaterPoses",name,1280,720);
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Theater_DebugStartWorkerAndBed()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu,LoadSceneMode.Single);
            Assert.That(NewGameStartService.TryStart(NewGameLocation.Theater,7*60+53),Is.True);
            var deadline = Time.realtimeSinceStartup+45f;
            TheaterInteriorRoot room;
            do
            {
                yield return null;
                room = Object.FindAnyObjectByType<TheaterInteriorRoot>();
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline));
            } while (!room || SceneTransitionService.IsTransitioning);
            pilotScene = SceneManager.GetActiveScene();
            Assert.That(pilotScene.name,Is.EqualTo(SceneIds.TheaterInterior));
            var keeper = room.Keeper;
            var actor = room.GetComponentsInChildren<VillageResidentPresentation>().Single();
            var label = actor.GetComponent<NpcNameplateTarget>();
            Assert.That(label.IsPresent && label.MatchesInteraction(keeper), Is.True);
            Assert.That(LocalizationService.Get(label.LocalizationKey), Is.EqualTo("Театрал"));
            Assert.That(keeper.Job,Is.EqualTo(TheaterKeeper.Duty.Open));
            var shoulder = CityPedestrianHandProps.FindSocket(actor.ModelRoot,"upper_arm.R");
            var elbow = CityPedestrianHandProps.FindSocket(actor.ModelRoot,"forearm.R");
            var hand = CityPedestrianHandProps.FindSocket(actor.ModelRoot,"hand.R");
            yield return View("ledger",new Vector3(-3.48f,1.55f,1.14f),new Vector3(-5.12f,1.25f,1.65f));
            float previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = .05f;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            for (int frame=0; frame<64; ++frame)
            {
                yield return null;
                Vector3 forearm = hand.position-elbow.position;
                Assert.That(Vector3.Angle(forearm,hand.up),Is.LessThan(18f),"Wrist folded at the counter");
                Assert.That(Vector3.Angle(shoulder.position-elbow.position,forearm),Is.InRange(65f,160f));
                Assert.That(Vector3.Dot(elbow.position-keeper.transform.position,keeper.transform.right),
                    Is.GreaterThan(.06f),"Elbow crossed the torso");
                Assert.That(hand.position.y,Is.GreaterThan(1.03f));
                minZ = Mathf.Min(minZ,hand.position.z);
                maxZ = Mathf.Max(maxZ,hand.position.z);
            }
            Assert.That(maxZ-minZ,Is.GreaterThan(.13f),"Hand must still move over the ledger");
            Time.captureDeltaTime = previousDelta;
            Seek(10*60+12);
            yield return null;
            yield return null;
            Assert.That(keeper.Job,Is.EqualTo(TheaterKeeper.Duty.Tickets));
            Assert.That(room.GetComponentsInChildren<CityBenchSitInteraction>().Length,Is.EqualTo(24));
            Assert.That(AudioListener.volume,Is.Zero);
            yield return View("window",new Vector3(-3.26f,1.50f,2.08f),new Vector3(-5,1.33f,2.15f));
            yield return View("inside",new Vector3(-5.53f,1.72f,.28f),new Vector3(-5.51f,1.15f,2.55f));
            Seek(19*60+1);
            yield return null;
            yield return null;
            Assert.That(keeper.Job,Is.EqualTo(TheaterKeeper.Duty.Perform));
            yield return View("actor",new Vector3(.66f,1.84f,10.51f),new Vector3(0,1.7f,12.6f));
            yield return View("portrait",new Vector3(.14f,2.34f,12.01f),new Vector3(0,2.29f,12.57f));
            var skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Keeper");
            var mesh = new Mesh();
            Assert.That(skin.sharedMaterial.GetTexture("_BaseMap"), Is.EqualTo(Resources.Load<Texture2D>(TheaterKeeper.ClothPath)));
            Assert.That(skin.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), Is.True);
            Bounds Measure()
            {
                skin.BakeMesh(mesh,true);
                var vertices = mesh.vertices;
                Bounds bounds = new Bounds(skin.transform.TransformPoint(vertices[0]),Vector3.zero);
                foreach (var p in vertices) bounds.Encapsulate(skin.transform.TransformPoint(p));
                Debug.Log("Theater skin bounds "+bounds.min.ToString("F4")+" to "+bounds.max.ToString("F4"));
                return bounds;
            }
            try
            {
                Bounds standing = Measure();
                Seek(22*60+59);
                yield return null;
                yield return null;
                yield return View("reader",new Vector3(.21f,1.44f,10.29f),new Vector3(1.47f,.9f,8.65f));
                Assert.That(keeper.Job,Is.EqualTo(TheaterKeeper.Duty.Read));
                Time.captureDeltaTime = .10f;
                GameSessionState.AdvanceGameTime(6);
                bool aisle = false, door = false;
                for (int i=0;i<260 && !keeper.Asleep;i++)
                {
                    yield return null;
                    var p = keeper.transform.position;
                    if (p.z > 4 && p.z < 8 && Mathf.Abs(p.x)<.5f) aisle = true;
                    if (Mathf.Abs(p.x+4.1f)<.15f && Mathf.Abs(p.z-.77f)<.13f) door = true;
                }
                Assert.That(aisle && door && keeper.Asleep,Is.True);
                Assert.That(actor,Is.SameAs(keeper.Actor));
                Assert.That(actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Spectacles").enabled,Is.False);
                yield return View("bed",new Vector3(-4.44f,1.6f,1.35f),new Vector3(-6.5f,.78f,1.49f));
                Bounds sleeping = Measure();
                Assert.That(standing.size.y,Is.EqualTo(1.72f).Within(.01f));
                Assert.That(sleeping.min.y-room.SofaSupport.position.y,Is.InRange(-.015f,.018f));
                Assert.That(sleeping.min.z,Is.GreaterThan(.27f));
                Assert.That(sleeping.max.z,Is.LessThan(2.71f));
                room.Player.Motor.Teleport(room.SofaApproach);
                yield return null;
                Assert.That(keeper.CanInteract(room.Player.Interactor),Is.True);
                keeper.Interact(room.Player.Interactor);
                for (int i=0;i<42;i++) yield return null;
                Assert.That(keeper.Asleep, Is.False);
                Assert.That(keeper.Job, Is.EqualTo(TheaterKeeper.Duty.Open));
            }
            finally { Object.Destroy(mesh); }
            void Seek(int minute) => GameSessionState.AdvanceGameTime(
                (float)((minute-GameSessionState.GameTimeOfDayMinutes)/GameTimeState.GameMinutesPerRealSecond));
            IEnumerator View(string id, Vector3 eye, Vector3 target)
            {
                room.Camera.GetComponent<PlayerCameraFollow>().SetFixedPose(eye,Quaternion.LookRotation(target-eye),54);
                yield return null;
                AreaCaptureFixture.CaptureCurrentCamera(room.Camera,"CityTheater",id,1280,720);
            }
        }

        [UnityTest, PrebuildSetup(typeof(TheaterSceneSetup)), Timeout(240000)]
        public IEnumerator Theater_CityOfficeRowsStairsAndReturn()
        {
            GameSessionState.PrepareTheaterReturn();
            yield return LoadProductionCity();
            var site = TheaterPlan.ForLayout(city.Layout);
            var front = Object.FindAnyObjectByType<TheaterDoor>();
            Assert.That(front, Is.Not.Null);
            Assert.That(new CityDistrictStreamingPlan(city.Layout).IsLower(site.Arrival),Is.True);
            Assert.That(front.transform.root.gameObject.scene.name,Is.EqualTo(SceneIds.City));
            var origin = site.Threshold;
            Assert.That(Vector3.Distance(city.Player.Motor.transform.position, site.Arrival),Is.LessThan(.15f));
            Assert.That(city.Map.PointsOfInterest.Single(p=>p.Kind==CityMapPointOfInterestKind.Theater).WorldPosition,
                Is.EqualTo(site.Arrival));
            var map = new CityMapCityTeleportGround(city.Layout);
            Assert.That(map.TryResolveStandingPosition(site.Footprint.center, out _), Is.False);
            Assert.That(map.TryClampArrival(site.Arrival,out var at), Is.True);
            Assert.That(Vector3.Distance(at,site.Arrival),Is.LessThan(.06f));
            Assert.That(AudioListener.volume, Is.Zero);
            var outside = front.transform.parent;
            CheckSize(outside,15.72f,10.43f);
            Debug.Log("Theater entrance, survey and street views.");
            GameSessionState.TryPrepareGameTimeAt(660);
            city.DayNight.ApplyCurrentTime(true);
            yield return null;
            yield return Frame(city.Camera,"street",origin+new Vector3(-4,1.72f,12.55f),origin+new Vector3(0,4,.2f));
            yield return Frame(city.Camera,"door",origin+new Vector3(3.65f,1.6f,4.18f),origin+new Vector3(.44f,1.79f,0));
            GameSessionState.TryPrepareGameTimeAt(1320);
            GameSessionState.TrySetDebugWeather(WeatherKind.LightRain);
            city.DayNight.ApplyCurrentTime(true);
            city.Rain?.SetIntensity(1f);
            city.Night?.Atmosphere?.RefreshImmediate();
            yield return null;
            yield return Frame(city.Camera,"night",origin+new Vector3(4,1.8f,12.18f),origin+new Vector3(0,3.8f,0));
#if UNITY_EDITOR
            if (System.Environment.GetEnvironmentVariable("BP_EXPORT_THEATER_SURVEY")=="1")
            {
                Debug.Log("Theater live map " + CityMapArtResources.CreateFingerprint(city.Map));
                System.Type.GetType("BarPromenade.Editor.CityMapArtReferenceExport, BarPromenade.Editor",true)
                    .GetMethod("ExportCurrent").Invoke(null,null);
                string survey = System.IO.File.ReadAllText("ArtSource/Maps/City/map-reference.json");
                Assert.That(JsonUtility.FromJson<CityMapArtResources.Metadata>(survey).fingerprint,
                    Is.EqualTo(CityMapArtResources.CreateFingerprint(city.Map)));
            }
            else
#endif
                Assert.That(CityMapArtResources.TryGet(city.Map,out _,out _),Is.True, "Theater map registration");
            var street = city.Player.Motor;
            street.SetInputEnabled(false);
            foreach (float x in new[]{-6f,6f,0f})
                yield return Walk(street,origin+new Vector3(x,PlayerFactory.GroundedRootOffset,2.27f));
            yield return Walk(street,site.DoorAction.EntryRootPosition);
            street.SetInputEnabled(true);
            yield return UseDoor(city.Player,city.Camera,front,SceneIds.TheaterInterior);
            var room = Object.FindAnyObjectByType<TheaterInteriorRoot>();
            Assert.That(city.IsDormant, Is.True);
            CheckSize(room.transform,15.18f,7.24f);
            Debug.Log("Theater stalls and stage traversal.");
            var motor = room.Player.Motor;
            motor.SetInputEnabled(false);
            yield return Frame(room.Camera,"lobby",new Vector3(-.82f,1.61f,.31f),new Vector3(2,1.43f,3.04f));
            yield return Frame(room.Camera,"tickets",new Vector3(-1.61f,1.56f,1.38f),new Vector3(-4.10f,1.35f,1.63f));
            Physics.SyncTransforms();
            var visitor = new Vector3(-3.25f,1.52f,2.15f);
            Assert.That(Physics.Raycast(visitor,Vector3.left,2f,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore),Is.False,"Ticket window is closed");
            Assert.That(Physics.Raycast(visitor - Vector3.up*.56f,Vector3.left,2f,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore),Is.True,"Missing counter");
            yield return FloorPoint(new Vector3(-2.50f,0,.77f));
            yield return FloorPoint(new Vector3(-5.32f,0,.77f));
            yield return Walk(motor,room.SofaApproach);
            yield return FloorPoint(new Vector3(-5.32f,0,2.17f));
            yield return Frame(room.Camera,"office",new Vector3(-5.70f,1.67f,.29f),new Vector3(-4.16f,1.31f,2.2f));
            yield return FloorPoint(new Vector3(-5.32f,0,.77f));
            yield return FloorPoint(new Vector3(-2.50f,0,.77f));
            yield return FloorPoint(new Vector3(0,0,1.6f));
            Assert.That(room.GetComponentsInChildren<VillageResidentPresentation>().Single(), Is.EqualTo(room.Keeper.Actor));
            yield return Frame(room.Camera,"stalls",new Vector3(0,1.67f,3.55f),new Vector3(0,2.28f,11.83f));
            yield return Frame(room.Camera,"aisle",new Vector3(6.25f,1.6f,4.12f),new Vector3(0,1.6f,10));
            // Enter the two gaps and walk the full width between the outer and centre aisles.
            foreach (float gap in new[] {5.875f,7.725f})
            {
                yield return FloorPoint(new Vector3(0,0,gap));
                yield return FloorPoint(new Vector3(-5.25f,0,gap));
                yield return FloorPoint(new Vector3(5.25f,0,gap));
                yield return FloorPoint(new Vector3(0,0,gap));
            }
            foreach (var point in new[]{new Vector3(0,0,9.60f), new Vector3(-5f,0,9.60f),
                new Vector3(-5f,0,8.45f),new Vector3(-6.2f,0,8.45f),new Vector3(-6.2f,.8f,10.94f),
                new Vector3(0,.8f,10.94f),new Vector3(0,.8f,13.45f)})
                yield return FloorPoint(point);
            yield return Frame(room.Camera,"from-stage",new Vector3(.8f,2.47f,13.73f),new Vector3(0,1.58f,5));
            foreach (var point in new[]{new Vector3(0,.8f,10.94f),new Vector3(6.2f,.8f,10.94f),
                new Vector3(6.2f,0,8.45f),new Vector3(5f,0,8.45f),new Vector3(5f,0,9.60f),
                new Vector3(0,0,9.60f),new Vector3(0,0,.80f)})
                yield return FloorPoint(point);
            motor.SetInputEnabled(true);
            yield return UseDoor(room.Player,room.Camera,room.Exit,SceneIds.City);
            Assert.That(Vector3.Distance(street.transform.position,site.Arrival),Is.LessThan(.15f));
            street.SetInputEnabled(false);
            yield return Walk(street,site.DoorAction.EntryRootPosition);
            street.SetInputEnabled(true);
            yield return UseDoor(city.Player,city.Camera,front,SceneIds.TheaterInterior);
            room = Object.FindAnyObjectByType<TheaterInteriorRoot>();
            Assert.That(room.Player.Motor.transform.position.z,Is.EqualTo(1.6f).Within(.15f));
            room.Player.Motor.SetInputEnabled(false);
            yield return Walk(room.Player.Motor,TheaterPlan.DoorAt(Vector3.zero).EntryRootPosition);
            room.Player.Motor.SetInputEnabled(true);
            yield return UseDoor(room.Player,room.Camera,room.Exit,SceneIds.City);

            IEnumerator FloorPoint(Vector3 point)
            {
                yield return Walk(motor,point+Vector3.up*PlayerFactory.GroundedRootOffset);
                for (int i=0;i<8 && !motor.IsGrounded;i++) yield return null;
                Assert.That(motor.transform.position.y,Is.EqualTo(point.y+PlayerFactory.GroundedRootOffset)
                    .Within(.10f),point.ToString());
            }
            static IEnumerator Walk(PlayerMotor hero, Vector3 target)
            {
                for (int i=0;i<135;i++)
                {
                    if (hero.MoveTowardsApproachWaypoint(target,.034f,.05f)) yield break;
                    yield return null;
                }
                Assert.Fail($"Stopped at {hero.transform.position} heading for {target}");
            }
            static void CheckSize(Transform parent,float width,float height)
            {
                var parts=parent.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r=>r.name.Contains("__")).ToArray();
                var bounds=parts.First().bounds;
                foreach (var part in parts) bounds.Encapsulate(part.bounds);
                Assert.That(bounds.size.x,Is.EqualTo(width).Within(.04f));
                Assert.That(bounds.size.y,Is.EqualTo(height).Within(.04f));
            }
            static IEnumerator Frame(Camera view,string id,Vector3 eye,Vector3 target)
            {
                view.GetComponent<PlayerCameraFollow>().SetFixedPose(eye,Quaternion.LookRotation(target-eye),66);
                yield return null;
                AreaCaptureFixture.CaptureCurrentCamera(view,"CityTheater",id,1280,720);
            }
        }
    }
}
