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
        private NpcSpeechBubbleView calls;
        private readonly TheaterSpectator[] seats = new TheaterSpectator[DefaultNpcPopulation.TheaterSeatCount];
        private readonly List<(Light source, float power, float fade, float rest)> lights = new();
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
        internal bool MenuReady => curtainAt >= 0 && TimeOnStage >= curtainAt + 6f;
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
                (float fade, float rest) = light.name switch
                {
                    "Working light" => (-.9f,.48f),
                    "Ticket office pendant" or "Ticket window bounce" => (-4,.0f),
                    "Shaded sconce" => (-3.3f+.25f*(light.transform.position.z-4.36f),.075f),
                    "Chandelier" => (-1.9f,.07f),
                    "Apron bounce" => (-1.6f,.04f),
                    _ => (-3,.08f)
                };
                lights.Add((light,light.intensity,fade,rest));
            }
            Illuminate();
            var steps = Compose();
            if (!RuntimeComposition.TrySchedule(this, steps)) RuntimeComposition.RunSynchronously(steps);
        }

        private IEnumerator Compose()
        {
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
            calls.LineDurationSeconds = 1.35f;
            applause = gameObject.AddComponent<AudioSource>();
            applause.playOnAwake = false;
            applause.clip = Resources.Load<AudioClip>("City/Theater/Ovation");
            GameAudioMixer.Route(applause, GameAudioGroup.SfxWorld);
            var title = Resources.Load<Texture2D>("Home/EncoreInk");
            ink = new Material(Resources.Load<Shader>("Shaders/TheaterCurtain")) { mainTexture = title };
            ink.SetFloat("_InkAspect", (float)title.width / title.height);
            left = new TheaterCurtain(transform, room.Camera, ink, 1);
            right = new TheaterCurtain(transform, room.Camera, ink, -1);
            menu = LocalizationService.Get("encore.menu");
            for (int i = 0; i < seats.Length; i++)
            {
                seats[i] = new TheaterSpectator(transform, i, calls);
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
            if (Crossed(14)) applause.Play();
            if (Crossed(22.1f)) seats[4].Call("encore.bravo");
            if (Crossed(27.6f)) seats[11].Call("encore.bis");
            if (Crossed(30.5f)) seats[17].Call("encore.bravo");
            if (Crossed(36.4f)) seats[4].Call("encore.bravo");
            if (Crossed(41.3f)) seats[17].Call("encore.bis");
            if (Crossed(44.6f)) seats[11].Call("encore.bis");
            if (Remaining > 0)
            {
                foreach (var guest in seats)
                    if (guest.Advance(t,dt)) Remaining--;
                if (Remaining == 0)
                {
                    emptyAt = t;
                    RetroAudio.PlayAt(RetroSfxId.Door, Vector3.forward*.3f,.62f);
                }
            }
            room.Keeper.PerformEnding(dt, emptyAt < 0 ? -1 : t-emptyAt);
            if (room.Keeper.Asleep && curtainAt < 0)
            {
                calls.enabled = false;
                curtainAt = t+5;
            }
            if (!cursor) Illuminate();
            if (curtainAt >= 0 && !cursor)
            {
                float start = curtainAt - 2.7f;
                if (Crossed(start)) RetroAudio.PlayAt(RetroSfxId.HomeBedCloth, room.Camera.transform.position, .55f);
                left.Draw(t - start);
                right.Draw(t - start);
                ink.SetFloat("_Reveal", Ease(1.8f, 4.2f, t - curtainAt));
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

        private void Illuminate()
        {
            float t = TimeOnStage;
            float house = .33f + .42f*Ease(2,12,t) + .25f*Ease(49,56,t);
            foreach (var (source,power,fade,rest) in lights)
            {
                float strength = rest > .4f ? 1 : house;
                if (curtainAt >= 0)
                    strength = Mathf.Lerp(strength,rest,Ease(fade,fade+.86f,t-curtainAt));
                source.intensity = power*strength;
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
            if (boards) Destroy(boards);
        }
    }
}
