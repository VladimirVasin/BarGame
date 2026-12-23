using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    // The choice and the stage have separate scene lifetimes. Only rig-space data crosses the cut.
    [DefaultExecutionOrder(390)]
    internal sealed class TheaterEnding : MonoBehaviour
    {
        internal sealed class Shot
        {
            private readonly Dictionary<string, Quaternion> rotations = new();
            private readonly Vector3 contact, direction, grip;
            private readonly Quaternion gun;

            internal Shot(CombatActor source, Transform head, Vector3 point)
            {
                foreach (var body in source.Ragdoll.Bodies)
                    rotations[body.name] = body.transform.localRotation;
                contact = head.InverseTransformPoint(point);
                direction = head.InverseTransformDirection(source.PistolMuzzle.forward);
                grip = head.InverseTransformPoint(source.Weapon.transform.position);
                gun = Quaternion.Inverse(head.rotation) * source.Weapon.transform.rotation;
            }

            internal CombatImpact Pose(CombatActor hero, Transform head)
            {
                foreach (var body in hero.Ragdoll.Bodies)
                    if (rotations.TryGetValue(body.name, out var rotation))
                        body.transform.localRotation = rotation;
                hero.Weapon.transform.SetPositionAndRotation(head.TransformPoint(grip), head.rotation * gun);
                Vector3 ray = head.TransformDirection(direction);
                return new CombatImpact(hero, hero, 1, head.TransformPoint(contact), -ray, ray,
                    hero.State.Health, 0, MeleeHitResult.Hit, new MeleeHitLocation(MeleeBodyRegion.Head, MeleeHitSide.Right),
                    part: Player3DAnatomicalPart.Head, localPoint: contact, kind: CombatImpactKind.Projectile,
                    localDirection: direction, bodyRegion: BodyDamageRegion.Head);
            }
        }

        private TheaterInteriorRoot room;
        private Shot shot;
        private CombatActor hero;
        private CombatHeadDestruction fracture;
        private CombatBloodEffects blood;
        private AudioSource applause;
        private AudioClip relay;
        private Material petals;
        internal Transform Bouquet { get; private set; }
        internal int Clapping { get; private set; }
        internal int AudienceCalls { get; private set; }
        private NpcSpeechBubbleView calls;
        private readonly TheaterSpectator[] seats = new TheaterSpectator[DefaultNpcPopulation.TheaterSeatCount];
        // Values are seconds from the lever hitting its lower stop.
        private enum Circuit { Chandelier, Rear, Middle, Front, Foyer, Stage = Foyer+3 }
        private readonly List<(Light source, float power, Circuit circuit, bool constant)> lights = new();
        private readonly List<(Renderer shade, Circuit circuit)> bulbs = new();
        private MaterialPropertyBlock unlit;
        private Transform exitLeft, exitRight;
        private Quaternion closedLeft, closedRight;
        internal TheaterDuet Duet { get; private set; }
        internal Vector3 GuestPosition(int i) => seats[i].Position;
        private Material ink;
        private PhysicsMaterial boards;
        private TheaterCurtain left, right;
        private GUIStyle button;
        private string menu;
        private Rect menuRect;
        private bool ready, fired, exiting, cursor;
        private static TheaterEnding current;
        internal static bool Active => current && current.isActiveAndEnabled;
        private float emptyAt = -1, curtainAt = -1;
        internal float TimeOnStage { get; private set; }
        internal int Remaining { get; private set; }
        internal bool MenuReady => curtainAt >= 0 && TimeOnStage >= curtainAt + 5.52f;
        internal CombatActor Hero => hero;
        internal float CurtainProgress => Mathf.Min(left.Progress, right.Progress);
        internal float HemLag => left.HemLag;

        internal void Prepare(TheaterInteriorRoot theater, Shot sample)
        {
            current = this;
            room = theater;
            shot = sample;
            var camera = room.Camera;
            camera.transform.SetPositionAndRotation(new Vector3(0,3.16f,14.34f), Quaternion.Euler(25,180,0));
            camera.fieldOfView = Mathf.Max(48, Camera.HorizontalToVerticalFieldOfView(79,camera.aspect));
            camera.nearClipPlane = .06f;
            // Let the boots slide as the knees give way, instead of bracing
            // the hips between a planted heel and the back of the skull.
            boards = new PhysicsMaterial("Polished boards")
            {
                staticFriction = .18f, dynamicFriction = .13f, frictionCombine = PhysicsMaterialCombine.Minimum
            };
            room.Stage.sharedMaterial = boards;
            foreach (var light in GetComponentsInChildren<Light>())
            {
                Circuit circuit = light.name switch
                {
                    "Chandelier" => Circuit.Chandelier,
                    "Shaded sconce" when light.transform.position.z < 6 => Circuit.Rear,
                    "Shaded sconce" when light.transform.position.z < 8 => Circuit.Middle,
                    "Shaded sconce" or "Apron bounce" => Circuit.Front,
                    "Working light" or "Curtain wash" => Circuit.Stage,
                    _ => Circuit.Foyer
                };
                lights.Add((light,light.intensity,circuit,light.name == "Working light"));
            }
            unlit = new MaterialPropertyBlock();
            unlit.SetColor("_BaseColor",new Color(.047f,.039f,.031f));
            foreach (Circuit circuit in System.Enum.GetValues(typeof(Circuit)))
            {
                var lamp = CityPedestrianHandProps.FindSocket(transform,"Lamp"+circuit);
                bulbs.Add((lamp.GetComponentInChildren<MeshRenderer>(),circuit));
            }
            Illuminate();
            var steps = Compose();
            if (!RuntimeComposition.TrySchedule(this, steps)) RuntimeComposition.RunSynchronously(steps);
        }

        private IEnumerator Compose()
        {
            exitLeft = CityPedestrianHandProps.FindSocket(transform,"ExitLeft");
            exitRight = CityPedestrianHandProps.FindSocket(transform,"ExitRight");
            closedLeft = exitLeft.rotation;
            closedRight = exitRight.rotation;
            applause = gameObject.AddComponent<AudioSource>();
            applause.playOnAwake = false;
            applause.clip = Resources.Load<AudioClip>("City/Theater/Ovation");
            GameAudioMixer.Route(applause, GameAudioGroup.SfxWorld);
            relay = Resources.Load<AudioClip>("City/Theater/HouseRelay");
            Duet = new TheaterDuet(room.Keeper,applause);
            yield return new CompositionStep("Duet", .04f);
            var player = room.Player;
            player.GameObject.transform.rotation = Quaternion.Euler(0,180,0);
            hero = player.GameObject.AddComponent<CombatActor>();
            hero.InitializeHero(player, CombatLoadoutSelection.PistolOnly);
            hero.Pistol.Restore(PistolState.EmptySnapshot());
            yield return new CompositionStep("Stage", .08f);
            fracture = gameObject.AddComponent<CombatHeadDestruction>();
            fracture.PrepareActor(hero);
            yield return new CompositionStep("Stage rig", .16f);
            blood = gameObject.AddComponent<CombatBloodEffects>();
            blood.StageFloor = room.Stage;
            blood.Initialize(transform);
            blood.PrepareActor(hero);
            yield return new CompositionStep("Stage effects", .24f);
            calls = gameObject.AddComponent<NpcSpeechBubbleView>();
            calls.Initialize(room.Camera, player.GameObject.transform);
            calls.UseSubtitles = true;
            calls.SubtitleBottom = RetroUiTheme.LogicalHeight-4;
            calls.UseManualClock = true;
            Bouquet = new GameObject("Маки").transform;
            Bouquet.SetParent(transform,false);
            var flowers = Instantiate(Resources.Load<GameObject>("City/Theater/PoppyBouquet"),Bouquet,false);
            petals = new Material(Resources.Load<Shader>("Shaders/BlackoutPoppy"));
            petals.SetVector("_FieldOrigin",new Vector4(0,0,0,1));
            flowers.GetComponentInChildren<MeshRenderer>().sharedMaterial = petals;
            var title = Resources.Load<Texture2D>("Home/EncoreInk");
            ink = new Material(Resources.Load<Shader>("Shaders/TheaterCurtain")) { mainTexture = title };
            ink.SetFloat("_InkAspect", (float)title.width / title.height);
            left = new TheaterCurtain(transform, room.Camera, ink, 1);
            right = new TheaterCurtain(transform, room.Camera, ink, -1);
            menu = LocalizationService.Get("encore.menu");
            for (int i = 0; i < seats.Length; i++)
            {
                seats[i] = new TheaterSpectator(transform, i, calls, i == 16 ? Bouquet : null);
                yield return new CompositionStep("Stalls", .25f + .75f * (i + 1) / seats.Length);
            }
            Remaining = seats.Length;
            ready = true;
        }

        private void Strike()
        {
            fired = true;
            var hit = shot.Pose(hero, fracture.HeadFrameFor(hero));
            shot = null;
            Physics.SyncTransforms();
            hero.BeginTheaterFall(hit);
            blood.Emit(hit);
            fracture.Apply(hit, blood, ending:true);
            RetroAudio.PlayAt(RetroSfxId.PistolFire, hit.Point, 1f);
        }

        private void LateUpdate()
        {
            if (!ready || SceneTransitionService.IsTransitioning || exiting) return;
            if (!fired) Strike();
            float dt = Time.deltaTime;
            float before = TimeOnStage;
            TimeOnStage += dt;
            float t = TimeOnStage;
            bool Crossed(float cue) => before < cue && t >= cue;
            if (before < 26)
            {
                blood.Tick(dt);
                fracture.Tick(dt);
                if (Crossed(.62f)) RetroAudio.PlayAt(RetroSfxId.PistolCasingBounce, hero.Weapon.transform.position,.75f);
            }
            if (Crossed(4)) applause.Play();
            if (Crossed(26.05f)) RetroAudio.PlayAt(RetroSfxId.Door, Vector3.forward*.3f,.48f);
            if (Remaining > 0)
            {
                calls.AdvanceTo(t);
                void Shout(float cue, int seat, string key, float window)
                {
                    if (Crossed(cue) && seats[seat].Call(key,t,window)) AudienceCalls++;
                }
                Shout(10.18f,4,"encore.bravo",1.46f);
                Shout(11.92f,11,"encore.bis",1.35f);
                Shout(13.52f,11,"encore.expression",2.26f);
                Shout(16.06f,17,"encore.acting",1.94f);
                Shout(18.35f,4,"encore.performance",2.74f);
                Shout(21.36f,17,"encore.bravo",1.45f);
                Shout(23.04f,11,"encore.believe",2.92f);
                Shout(26.26f,17,"encore.bis",1.48f);
                Clapping = 0;
                foreach (var guest in seats)
                {
                    if (guest.Advance(t,dt)) Remaining--;
                    if (guest.Clapping) Clapping++;
                }
                if (Remaining == 0)
                {
                    emptyAt = t;
                    RetroAudio.PlayAt(RetroSfxId.Door, Vector3.forward*.3f,.62f);
                }
            }
            Duet.Advance(dt,t, emptyAt < 0 ? -1 : t-emptyAt);
            if (Duet.PowerCutAt < 0)
            {
                if (t >= 26.05f && (emptyAt < 0 || before < emptyAt+1))
                    Doors(Ease(26.05f,27.25f,t)*(emptyAt < 0 ? 1 : 1-Ease(0,1,t-emptyAt)));
            }
            else
            {
                float elapsed = t-Duet.PowerCutAt;
                if (curtainAt < 0)
                {
                    calls.enabled = false;
                    curtainAt = Duet.PowerCutAt+(int)Circuit.Stage+.82f;
                }
                if (Crossed(Duet.PowerCutAt+.18f) || Crossed(Duet.PowerCutAt+4.18f))
                    RetroAudio.PlayAt(RetroSfxId.Door, Vector3.forward*.3f,.52f);
                if (before < Duet.PowerCutAt+5.28f)
                    Doors(Ease(.18f,1.22f,elapsed)*(1-Ease(4.18f,5.28f,elapsed)));
            }
            if (before < 25 || Duet.PowerCutAt >= 0 && before < curtainAt) Illuminate();
            if (curtainAt >= 0 && !cursor)
            {
                float start = curtainAt;
                if (Crossed(start)) RetroAudio.PlayAt(RetroSfxId.HomeBedCloth, room.Camera.transform.position, .55f);
                left.Draw(t - start);
                right.Draw(t - start);
            }
            if (!MenuReady) return;
            if (!cursor)
            {
                cursor = true;
                GameCursor.Capture(this,CursorLockMode.None,true,100);
                return;
            }
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            bool clicked = mouse != null && mouse.leftButton.wasPressedThisFrame &&
                menuRect.Contains(mouse.position.ReadValue());
            if (GameCursor.ApplicationFocused && (clicked || keys != null &&
                (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)))
                exiting = SceneTransitionService.RequestLoad(SceneIds.MainMenu);
        }

        internal static float Ease(float a,float b,float time) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,time));

        private void Doors(float open)
        {
            exitLeft.rotation = Quaternion.AngleAxis(92*open,Vector3.up)*closedLeft;
            exitRight.rotation = Quaternion.AngleAxis(-92*open,Vector3.up)*closedRight;
        }

        private void Illuminate()
        {
            float t = TimeOnStage;
            float house = .33f + .42f*Ease(1,4,t) + .25f*Ease(22,25,t);
            float elapsed = Duet != null && Duet.PowerCutAt >= 0 ? t-Duet.PowerCutAt : -1;
            for (int i=lights.Count-1; i>=0; --i)
            {
                var (source,power,circuit,constant) = lights[i];
                if (elapsed >= (int)circuit)
                {
                    source.enabled = false;
                    lights.RemoveAt(i);
                    continue;
                }
                if (elapsed < 0 && !constant) source.intensity = power*house;
            }
            for (int i=bulbs.Count-1; i>=0; --i)
            {
                var (shade,circuit) = bulbs[i];
                if (elapsed < (int)circuit) continue;
                // One contactor per circuit, regardless of how many bulbs share it.
                // The main breaker already includes the first impact.
                if (circuit != Circuit.Chandelier)
                    applause.PlayOneShot(relay,circuit == Circuit.Stage ? .78f : .51f);
                if (circuit == Circuit.Stage) petals.SetFloat("_HouseDim",.94f);
                shade.SetPropertyBlock(unlit);
                bulbs.RemoveAt(i);
            }
        }

        private void OnGUI()
        {
            if (!MenuReady || Event.current.type != EventType.Repaint) return;
            float w = Screen.width, h = Screen.height;
            int font = Mathf.Max(12, Mathf.RoundToInt(h*.028f));
            if (button == null || button.fontSize != font)
                button = RetroUiTheme.CreateButtonStyle(font,TextAnchor.MiddleCenter,RetroUiTheme.AccentPale);
            Rect rect = new Rect(w*.5f-h*.208f,h*.77f,h*.416f,h*.074f);
            menuRect = new Rect(rect.x,h-rect.yMax,rect.width,rect.height);
            var mouse = Mouse.current;
            bool over = mouse != null && menuRect.Contains(mouse.position.ReadValue());
            var edge = new Color(.96f, .78f, .48f, over ? 1 : .52f);
            RetroUiTheme.FillRect(rect, new Color(.17f, .018f, .034f, over ? .94f : .74f));
            RetroUiTheme.FillRect(new Rect(rect.x,rect.y,rect.width,1),edge);
            RetroUiTheme.FillRect(new Rect(rect.x,rect.yMax,rect.width,1),edge);
            GUI.Label(rect,menu,button);
        }

        private void OnDisable()
        {
            if (current == this) current = null;
            GameCursor.Release(this);
            if (applause) applause.Stop();
        }

        private void OnDestroy()
        {
            if (ink) Destroy(ink);
            if (petals) Destroy(petals);
            if (boards) Destroy(boards);
        }
    }
}
