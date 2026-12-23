using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // The office, stalls and left stair form one route. Branches leave it only
    // through the clear cross aisles. The same resident owns the room all day.
    internal sealed class TheaterKeeper : MonoBehaviour, IInteractable
    {
        internal const string ModelPath = "City/Theater/TheaterKeeper";
        internal const string ClothPath = "City/Theater/KeeperCloth";
        internal enum Duty { Sleep, Open, Stalls, Tickets, Rehearse, Scenery, Perform, Read }
        private static readonly Vector3[] Route =
        {
            new(-5.33f,0,.77f), new(-2.45f,0,.77f), new(0,0,1.7f), new(0,0,4.04f),
            new(0,0,5.875f), new(0,0,7.725f), new(0,0,9.60f), new(-5.05f,0,9.60f),
            new(-5.05f,0,8.5f), new(-6.2f,0,8.5f), new(-6.2f,0,9),
            new(-6.2f,.8f,10.4f), new(-6.2f,.8f,10.92f), new(0,.8f,10.92f), new(0,.8f,12.62f)
        };
        private const string ReaderSeat = "theater.1.2.0";
        private static Material keeperMaterial;
        private TheaterInteriorRoot room;
        private NpcSpeechBubbleView speech;
        private Transform hero, book, pelvis, spine, rightHand, leftHand, rightShoulder, rightElbow;
        private readonly Transform[] legs = new Transform[6];
        private readonly Quaternion[] planted = new Quaternion[2];
        private SkinnedMeshRenderer body, spectacles;
        private Transform foldedGlasses;
        private int node, goal, blink, speak, exchange;
        private Vector3 station;
        private float yaw, seconds, lastPose, nextLine, wakeUntil, pose, lastMinute, performance;
        private bool onBranch, greeted, stageVisitor, occupied, audience, playing;
        public VillageResidentPresentation Actor { get; private set; }
        internal Duty Job { get; private set; }
        internal bool Asleep => Job == Duty.Sleep && pose >= .99f;
        internal bool Walking => node != goal || !onBranch || (transform.localPosition-station).sqrMagnitude > .0001f;
        public string PromptKey => Asleep ? "interaction.theater.wake" : "interaction.theater.talk";
        public Vector3 InteractionPosition => Job == Duty.Tickets && !Walking && hero.position.x > -4.1f
            ? new Vector3(-3.8f,1.1f,2.15f) : Actor.Head.position - Vector3.up * .41f;

        private bool ending;
        private int mark;
        private float pause, step;
        private static readonly Vector3[] ClosingRoute =
        {
            new(0,0,3.96f), new(-.24f,0,9.95f), new(0,0,4.04f), new(0,0,1.7f),
            new(-2.45f,0,.77f), new(-5.33f,0,.77f), new(-5.48f,0,1.49f)
        };

        internal void Initialize(TheaterInteriorRoot owner, bool finalPerformance = false)
        {
            room = owner;
            hero = room.Player.GameObject.transform;
            Actor = DefaultNpcFactory.CreateForCharacter(transform, DefaultNpcPopulation.TheaterKeeper, initializeLocomotion:false);
            var provider = Resources.Load<CityArchShelterResidentProvider>(CityArchShelterResidentProvider.ResourcePath);
            Actor.SetInteriorRest(provider.SleeperPrefab.GetComponentInChildren<CityArchShelterResidentAssetRegistry>(true).IdleClip);
            FitCostume();
            NpcNameplateTarget.Attach(Actor.gameObject, "npc.name.theater_keeper", Actor.Head,
                DefaultNpcPopulation.TheaterKeeper).SetInteractionRoot(transform);
            Actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            CityPortCrew.AlignWorkerModelWithPlacement(Actor);
            for (int i=0; i<2; ++i) planted[i] = legs[i*3+2].rotation;

            speech = gameObject.AddComponent<NpcSpeechBubbleView>();
            speech.Initialize(room.Camera, hero);
            speech.DeclareSpeaker(new NpcSpeaker(this, Actor.Head, DefaultNpcPopulation.TheaterKeeper,
                NpcEarshotProfile.Conversation, RussianVocalizerGender.Male));
            ending = finalPerformance;
            if (ending)
            {
                speech.UseSubtitles = true;
                speech.SubtitleBottom = RetroUiTheme.LogicalHeight-4;
                transform.position = new Vector3(-2.25f,0,3.63f);
                book.gameObject.SetActive(false);
                foldedGlasses.gameObject.SetActive(false);
                Job = Duty.Perform;
                return;
            }
            var trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0,.94f,.36f);
            trigger.radius = .76f;
            InstallSeats();
            Arrive();
        }

        private void InstallSeats()
        {
            var shared = hero.GetComponent<PlayerAnimatedInteractionController>();
            for (int side=-1; side<=1; side+=2)
            for (int row=0; row<3; ++row)
            for (int index=0; index<4; ++index)
            {
                string id = $"theater.{side}.{row}.{index}";
                var center = new Vector3(side*(1.47f+.85f*index),.5125f,4.996f+1.85f*row);
                var seat = new CityBenchSeat(id,center,.69f,.48f,-.01f,Vector3.forward,
                    sitPromptKey:"interaction.theater.seat",frontApproachOnly:true);
                var trigger = new GameObject(id).AddComponent<SphereCollider>();
                trigger.transform.SetParent(room.transform,false);
                trigger.transform.localPosition = center;
                trigger.isTrigger = true;
                trigger.radius = .29f;
                var interaction = trigger.gameObject.AddComponent<CityBenchSitInteraction>();
                interaction.Initialize(room.Player,shared,new CityBenchSitPlan(seat));
                interaction.SeatedChanged += AudienceChanged;
            }
        }

        private void AudienceChanged(CityBenchSitInteraction seat, bool seated)
        {
            audience = seated;
            if (seated && !Asleep && Job is Duty.Rehearse or Duty.Perform)
            {
                performance = 0;
                Say("seated");
            }
        }

        internal static Duty At(int minute) => (minute / 60) switch
        {
            < 7 or >= 23 => Duty.Sleep,
            7 => Duty.Open,
            8 or 9 => Duty.Stalls,
            10 or 11 or 17 or 18 => Duty.Tickets,
            < 15 => Duty.Rehearse,
            < 17 => Duty.Scenery,
            < 21 => Duty.Perform,
            _ => Duty.Read
        };

        internal void Arrive()
        {
            wakeUntil = nextLine = seconds;
            greeted = stageVisitor = audience = false;
            lastMinute = (float)GameSessionState.GameTimeOfDayMinutes;
            SetStation(At((int)lastMinute), (int)lastMinute, true);
            Present();
        }

        private void SetStation(Duty duty, int minute, bool arrival)
        {
            if (occupied && duty != Duty.Read) ReleaseSeat();
            Job = duty;
            (int stop, Vector3 point, float angle) = duty switch
            {
                Duty.Sleep => (0, new Vector3(-5.48f,0,1.49f), 90f),
                Duty.Open => (0, new Vector3(-5.21f,0,1.60f), 65f),
                Duty.Tickets => (0, new Vector3(-5.02f,0,2.15f), 90f),
                Duty.Stalls => (4 + minute/15%3, new Vector3((minute/15%2==0 ? -1 : 1)*(1.47f+.85f*(minute/15%4)),
                    0,5.875f+1.85f*(minute/15%3)),180f),
                Duty.Read => (6, new Vector3(1.47f,0,9.49f),0f),
                Duty.Scenery => (14,new Vector3(-2.3f,.8f,13.27f),0f),
                _ => (14,new Vector3(stageVisitor ? (hero.position.x >= 0 ? -2.1f : 2.1f) : 0,.8f,12.62f),180f)
            };
            if (duty == Duty.Read && !occupied) occupied = CityBenchSeatClaims.TryClaim(ReaderSeat,this);
            if (arrival)
            {
                node = stop;
                onBranch = true;
                transform.localPosition = point;
                transform.localRotation = Quaternion.Euler(0,angle,0);
                pose = 1;
            }
            else if (goal != stop || station != point)
            {
                // Finish the current segment before changing direction. Never cut across a row.
                if (goal != stop || stop != 14) onBranch = false;
            }
            goal = stop;
            station = point;
            yaw = angle;
        }

        internal void PerformEnding(float dt, float empty)
        {
            seconds += dt;
            bool waiting = empty < 3.2f;
            if (mark == ClosingRoute.Length)
            {
                Job = Duty.Sleep;
                onBranch = true;
                station = transform.localPosition;
                Turn(Quaternion.Euler(0,90,0),dt);
                float last = pose;
                pose = Mathf.MoveTowards(pose,1,dt*.36f);
                if (last < .18f && pose >= .18f) RetroAudio.PlayAt(RetroSfxId.HomeBedCloth,station,.63f);
                if (last < .58f && pose >= .58f) RetroAudio.PlayAt(RetroSfxId.HomeBedCreak,station,.72f);
                if (last < .94f && pose >= .94f) RetroAudio.PlayAt(RetroSfxId.HomeBedExhale,station,.78f);
                Present();
                return;
            }
            bool atStage = mark == 2 && pause < 7.5f;
            bool moving = !waiting && !atStage;
            if (moving)
            {
                if (mark == 2 && speech.IsDeclared(this)) speech.WithdrawSpeaker(this);
                Vector3 target = ClosingRoute[mark];
                Vector3 delta = target-transform.position;
                if (delta.sqrMagnitude > .0001f) Turn(Quaternion.LookRotation(delta),dt);
                transform.position = Vector3.MoveTowards(transform.position,target,dt*1.06f);
                if ((step -= dt) <= 0)
                {
                    RetroAudio.PlayAt(RetroSfxId.FootstepWood,transform.position,.52f);
                    step = .54f;
                }
                if (transform.position == target) mark++;
            }
            else if (atStage)
            {
                Turn(Quaternion.identity,dt);
                if (pause < 4.25f && pause+dt >= 4.25f) Say("encore");
                pause += dt;
            }
            // Present samples the same rig and speech visemes as the usual performance.
            onBranch = !moving;
            station = transform.localPosition;
            pose = 0;
            Present();
            if (waiting)
            {
                float lean = 1-TheaterEnding.Ease(2.45f,3.2f,empty);
                spine.rotation = Quaternion.AngleAxis(-12*lean,Vector3.right)*spine.rotation;
                Actor.Head.rotation = Quaternion.Euler(6*lean,14*lean,0)*Actor.Head.rotation;
                Actor.ApplyHandContacts(pelvis.position+new Vector3(-.15f,.29f,.19f),
                    pelvis.position+new Vector3(.15f,.22f,.19f),lean);
            }
            if (!atStage) return;
            float lift = TheaterEnding.Ease(1.25f,2.16f,pause)*(1-TheaterEnding.Ease(2.68f,3.5f,pause));
            float grin = TheaterEnding.Ease(2.74f,3.68f,pause)*(1-TheaterEnding.Ease(5.7f,6.85f,pause));
            Actor.Head.rotation = Quaternion.Euler(12,0,-7*grin)*Actor.Head.rotation;
            Vector3 bridge = Actor.Head.position + Actor.Head.up*.105f + transform.forward*.145f;
            Actor.ApplyHandContacts(bridge+Vector3.right*.04f+Vector3.up*(.02f*lift),null,
                Gesture(rightHand,Vector3.up+Vector3.forward),null,lift);
            if (!speech.IsShowing(this)) body.SetBlendShapeWeight(speak,grin*45);
        }

        private void LateUpdate()
        {
            if (ending) return;
            float dt = Time.deltaTime;
            if (dt <= 0 || SceneTransitionService.IsTransitioning || !Actor.isActiveAndEnabled) return;
            seconds += dt;
            float minute = (float)GameSessionState.GameTimeOfDayMinutes;
            float jump = Mathf.Abs(Mathf.DeltaAngle(lastMinute*.25f,minute*.25f))*4;
            lastMinute = minute;
            if (jump > 10) { Arrive(); return; } // Explicit time seek.
            Duty duty = At((int)minute);
            if (duty == Duty.Sleep && seconds < wakeUntil) duty = Duty.Open;
            bool visitor = hero.position.y > .66f && hero.position.z > 10.4f;
            if (visitor && !stageVisitor && duty is Duty.Rehearse or Duty.Perform) Say("stage");
            stageVisitor = visitor;
            if (Job != duty && pose > 0)
                pose = Mathf.MoveTowards(pose,0,dt*(Job == Duty.Sleep ? .54f : 1.35f));
            else
            {
                SetStation(duty,(int)minute,false);
                if (Walking)
                {
                    pose = 0;
                    Vector3 target = onBranch ? station : Route[node];
                    Vector3 delta = target - transform.localPosition;
                    if (delta.sqrMagnitude > .001f)
                        Turn(Quaternion.LookRotation(new Vector3(delta.x,0,delta.z)), dt);
                    transform.localPosition = Vector3.MoveTowards(transform.localPosition,target,dt*1.12f);
                    if (transform.localPosition == target && !onBranch)
                    {
                        if (node == goal) onBranch = true;
                        else node += goal > node ? 1 : -1;
                    }
                }
                else
                {
                    Turn(Quaternion.Euler(0,yaw,0),dt);
                    pose = Mathf.MoveTowards(pose,1,dt*(Job == Duty.Sleep ? .54f : 1.35f));
                }
            }
            float distance = (hero.position-transform.position).sqrMagnitude;
            if (!greeted && seconds > nextLine && distance < 13 && duty != Duty.Sleep && seconds > 1)
            {
                greeted = true;
                Say("welcome");
            }
            bool show = !Walking && !stageVisitor && (Job == Duty.Perform || Job == Duty.Rehearse && audience);
            if (show && !playing) performance = 0;
            playing = show;
            if (playing)
            {
                performance += dt;
                if (performance >= 32) performance = 0;
                if (performance >= 6 && performance-dt < 6 && seconds >= nextLine) Say("play");
            }
            if (distance < 49 || Walking || pose < 1 || seconds-lastPose > .075f) Present();
        }

        private void Turn(Quaternion target, float dt) =>
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation,target,dt*290);

        private void Present()
        {
            lastPose = seconds;
            Transform root = Actor.transform;
            root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            float t = Mathf.SmoothStep(0,1,pose);
            bool sleeping = Job == Duty.Sleep && t > 0;
            if (sleeping)
            {
                var support = room.SofaSupport;
                root.position = Vector3.Lerp(root.position,support.position + Vector3.up*.058f,t);
                root.rotation = Quaternion.Slerp(root.rotation,support.rotation*Quaternion.Euler(0,180,0),t);
                Actor.ApplyInteriorRest(seconds,t);
            }
            else Actor.Apply(Walking ? VillageResidentAction.Walk : VillageResidentAction.Idle,seconds);

            bool glassesOff = sleeping && t > .45f;
            spectacles.enabled = !glassesOff;
            foldedGlasses.gameObject.SetActive(glassesOff);
            float mouth = 0;
            if (speech.TryGetSpeechFaceSample(this,out var sample))
            {
                var viseme = SpeechFaceAnimation.Resolve(sample,SpeechFaceProfile.CanneryReceiver,seconds);
                mouth = viseme.Mouth switch { SpeechMouthPose.Closed => 0, SpeechMouthPose.Narrow => 36, _ => 90 };
            }
            body.SetBlendShapeWeight(speak,mouth);
            body.SetBlendShapeWeight(blink,Asleep ? 100 : Mathf.Clamp01(1-Mathf.Abs(seconds%4.27f-3.82f)*10)*100);
            bool reading = Job == Duty.Read && occupied || Job == Duty.Tickets;
            book.gameObject.SetActive(reading && t > .45f);
            if (sleeping || Walking) return;
            if (reading) Sit(t);
            float wave = Mathf.Sin(2.1f*seconds);
            float bow = playing && performance is > 15 and < 19 ? Mathf.Sin((performance-15)*Mathf.PI*.25f) : 0;
            bool cleaning = Job == Duty.Stalls || Job == Duty.Open;
            float bend = Job == Duty.Open ? 23+2*wave : Job == Duty.Stalls ? 33+5*wave : 2+bow*37;
            spine.rotation = Quaternion.AngleAxis(t*bend,root.right)*spine.rotation;
            if (reading)
            {
                var center = pelvis.position + root.forward*.342f + Vector3.up*(Job == Duty.Tickets ? .47f : .29f);
                book.SetPositionAndRotation(center,root.rotation*Quaternion.Euler(-31,0,0));
                Actor.ApplyHandContacts(center+root.right*.129f,center-root.right*.129f,
                    Gesture(rightHand,root.forward-root.right*.59f),Gesture(leftHand,root.forward+root.right*.59f),t);
                Actor.Head.rotation = Quaternion.AngleAxis(t*(19+2*wave),root.right)*Actor.Head.rotation;
            }
            else if (cleaning || Job == Duty.Scenery)
            {
                // Aim the wrist at the near edge of the ledger. Keep the elbow on the
                // working side and let the palm follow the forearm instead of locking it
                // to the world rotation of the hanging hand from the idle clip.
                Vector3 wrist = Job == Duty.Open
                    ? room.transform.TransformPoint(-4.61f,1.095f,1.73f+.10f*wave)
                    : root.position + root.forward*.50f + root.right*(.12f+.09f*wave)
                        + Vector3.up*(Job == Duty.Scenery ? 1.5f+.16f*wave : .71f);
                Vector3 elbowHint = rightShoulder.position + root.right*.32f - root.up*.45f - root.forward*.18f;
                LimbTwoBoneIk.Solve(rightShoulder,rightElbow,rightHand,wrist,Quaternion.identity,
                    elbowHint,t,.965f,writeTipRotation:false);
                Vector3 along = (rightHand.position-rightElbow.position).normalized;
                Vector3 fingers = Job == Duty.Open ? room.transform.right - room.transform.up*.25f : along;
                Vector3 direction = Vector3.RotateTowards(along,fingers.normalized,16f*Mathf.Deg2Rad,0);
                rightHand.rotation = Quaternion.Slerp(rightHand.rotation,Gesture(rightHand,direction),t);
            }
            else if (!stageVisitor)
            {
                float open = (playing ? .38f : .21f)+.11f*wave;
                Vector3 right = pelvis.position + root.forward*.36f + root.right*open + Vector3.up*(.36f+.17f*wave);
                Vector3 left = pelvis.position + root.forward*.32f - root.right*.11f + Vector3.up*.38f;
                Actor.ApplyHandContacts(right,left,
                    Gesture(rightHand,root.forward+root.right*.63f+Vector3.up*(.55f+wave)),
                    Gesture(leftHand,root.forward+root.right*1.3f+Vector3.up*.7f),t*(1-bow));
            }
        }

        private static Quaternion Gesture(Transform hand,Vector3 direction) =>
            Quaternion.FromToRotation(hand.up,direction)*hand.rotation;

        private void Sit(float t)
        {
            bool office = Job == Duty.Tickets;
            var support = office ? new Vector3(-5.02f,.507f,2.15f) : new Vector3(1.47f,.513f,8.72f);
            Actor.transform.position += (support + Vector3.up*.099f - pelvis.position)*t;
            for (int i=0; i<2; i++)
            {
                int n = 3*i;
                var foot = support + transform.right*(i==0 ? -.114f : .114f) + transform.forward*(.43f+.035f*i);
                foot.y = .094f;
                LimbTwoBoneIk.Solve(legs[n],legs[n+1],legs[n+2],foot,transform.rotation*planted[i],
                    legs[n].position+transform.forward,t,.999f,true);
            }
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (interactor != room.Player.Interactor || !interactor.InputEnabled || SceneTransitionService.IsTransitioning)
                return false;
            if (hero.position.z < 3 && transform.position.z > 3.4f && Mathf.Abs(hero.position.x)>1.25f) return false;
            if (transform.position.x < -4.3f && transform.position.z < 3 && hero.position.x > -4.1f)
                return Job == Duty.Tickets && !Walking && hero.position.z > 1.46f && hero.position.z < 2.72f;
            return (hero.position-transform.position).sqrMagnitude < 3.8f;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            if (Job == Duty.Sleep)
            {
                wakeUntil = seconds + 22;
                Say("wake");
                return;
            }
            Say(exchange++%3 == 1 ? "staff" : Job switch
            {
                Duty.Tickets or Duty.Open => "ticket", Duty.Read => "read", Duty.Stalls => "chair",
                Duty.Scenery => "light", _ => "hear"
            });
        }

        private void Say(string key)
        {
            speech.Show(this,LocalizationService.Get("theater."+key));
            nextLine = seconds+8;
        }

        private void ReleaseSeat()
        {
            CityBenchSeatClaims.Release(ReaderSeat,this);
            occupied = false;
        }

        private void OnDisable() => ReleaseSeat();

        private void FitCostume()
        {
            var model = Actor.ModelRoot;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = true;
            var bones = new Dictionary<string,Transform>();
            foreach (var joint in model.GetComponentsInChildren<Transform>(true)) bones[joint.name] = joint;
            pelvis = bones["pelvis"];
            spine = bones["spine"];
            rightHand = bones["hand.R"];
            rightShoulder = bones["upper_arm.R"];
            rightElbow = bones["forearm.R"];
            leftHand = bones["hand.L"];
            for (int i=0; i<2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                legs[3*i] = bones["thigh"+side];
                legs[3*i+1] = bones["shin"+side];
                legs[3*i+2] = bones["foot"+side];
            }
            // The catalog wrapper can already contain a stature correction.
            // Measure its uniform scale on the unchanged left femur in NpcHumanV2.
            float rigScale = Vector3.Distance(legs[0].position,legs[1].position) / new Vector3(.004f,.024f,.393f).magnitude;
            Actor.transform.localScale *= DefaultNpcPopulation.TheaterKeeperHeightCm / (175f*rigScale);
            var asset = Resources.Load<GameObject>(ModelPath);
            // A real shared material retains the atlas across the transition's unused-asset sweep.
            if (!keeperMaterial)
            {
                keeperMaterial = new Material(CityPortAssetProvider.OpaqueMaterial)
                {
                    name = "Theater • keeper and room", hideFlags = HideFlags.HideAndDontSave
                };
                var cloth = Resources.Load<Texture2D>(ClothPath);
                keeperMaterial.SetTexture("_BaseMap",cloth);
                keeperMaterial.SetTexture("_MainTex",cloth);
                keeperMaterial.SetFloat("_Smoothness",.14f);
                keeperMaterial.SetFloat("_Metallic",0);
            }
            foreach (var source in asset.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var part = new GameObject(source.name).AddComponent<SkinnedMeshRenderer>();
                part.transform.SetParent(model,false);
                part.transform.SetLocalPositionAndRotation(source.transform.localPosition,source.transform.localRotation);
                part.transform.localScale = source.transform.localScale;
                part.sharedMesh = source.sharedMesh;
                var links = source.bones;
                for (int i=0; i<links.Length; i++) links[i] = bones[links[i].name];
                part.bones = links;
                part.rootBone = source.rootBone ? bones[source.rootBone.name] : pelvis;
                part.localBounds = new Bounds(Vector3.zero,Vector3.one*3);
                part.updateWhenOffscreen = true;
                part.sharedMaterial = keeperMaterial;
                if (source.name == "Keeper") body = part;
                else spectacles = part;
            }
            blink = body.sharedMesh.GetBlendShapeIndex("Blink");
            speak = body.sharedMesh.GetBlendShapeIndex("Speak");

            foreach (var source in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                Transform prop = new GameObject(source.name).transform;
                prop.SetParent(room.transform,false);
                prop.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                prop.gameObject.AddComponent<MeshRenderer>().sharedMaterial = keeperMaterial;
                prop.localScale = source.transform.lossyScale;
                prop.rotation = source.transform.rotation;
                switch (source.name)
                {
                    case "PromptBook": book = prop; break;
                    case "Stool": prop.position = new Vector3(-5.02f,.464f,2.15f); break;
                    case "Pillow": prop.position = new Vector3(-6.57f,.605f,.85f); break;
                    case "Throw": prop.position = new Vector3(-6.48f,.56f,2.49f); break;
                    case "Desk": prop.position = new Vector3(-4.46f,1.013f,2.39f); break;
                    case "Kettle": prop.position = new Vector3(-5.49f,1.07f,2.71f); break;
                    case "Spare": prop.position = new Vector3(-6.52f,1.99f,2.78f); break;
                    case "Company": prop.position = new Vector3(-5.45f,1.88f,2.82f); break;
                    case "Cup": prop.position = new Vector3(-4.45f,1.013f,1.52f); break;
                    case "FoldedGlasses": foldedGlasses = prop; prop.position = new Vector3(-4.46f,1.038f,2.04f); break;
                }
            }
        }
    }
}
