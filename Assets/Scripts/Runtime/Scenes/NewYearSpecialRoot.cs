using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // The standalone player and the menu both enter this exact, non-story cut.
    public sealed class NewYearSpecialRoot : MonoBehaviour
    {
        internal enum Act { Opening, Friends, Toast, Title, Dance }
        private NewYearDirector director;
        private NewYearDrinks drinks;
        private NewYearTape tape;
        private NewYearEpilogue epilogue;
        internal NewYearViewer Viewer => epilogue.Viewer;
        private NewYearMusicWipe musicWipe;
        private NewYearKaraoke karaoke;
        private NewYearFoley foley;
        private AudioClip pop;
        private float shutter;
        internal NewYearCut Cut { get; private set; }
        internal bool Pouring => drinks.Flowing;
        internal float PetGap => cast[3].PetGap;
        internal float LipGap(int actor) => Vector3.Distance(cast[actor].Edge,cast[actor].Lips);
        private readonly NewYearPerformer[] cast = new NewYearPerformer[4];
        private readonly Transform[] heads = new Transform[4];
        private NewYearArt art;
        private NewYearSpeech voices;
        private NewYearStudio studio;
        private AudioSource music, effects, air;
        private AudioClip clink, ovation, wind, port;
        private TextMeshPro title, subtitle;
        private Transform star;
        private readonly Transform[] glints = new Transform[7];
        private readonly float[] tableStarts = new float[NewYearScript.Sections[(int)Act.Friends].Length];
        private float time, cueStart, elapsed, length, clock, fade;
        private float openingEnd, tableEnd, speechStart, speechDuration, toastLead;
        private int speaker;
        private bool leaving;
        private bool awaitingSpeech;
        private float speechRequested;
        internal bool ManualClock { get; set; }
        private double songStart;
        internal float SongLength => music.clip ? music.clip.length : 0;
        private bool HasTrack => music.clip && music.clip.loadState != AudioDataLoadState.Failed;
        private float DanceDuration => HasTrack ? SongLength : 19.2f;
        internal Camera Lens { get; private set; }
        internal Act Scene { get; private set; }
        internal int Line { get; private set; }
        internal bool Ready { get; private set; }
        internal int GuestCount => studio.GuestCount;
        internal Vector3 Rim(int actor) => cast[actor].Rim;
        internal SpeechFaceSample Mouth(int actor) => voices.Sample(actor);

        private IEnumerator Start()
        {
            var cameraHost = new GameObject("Огонёк");
            cameraHost.transform.SetParent(transform, false);
            cameraHost.tag = "MainCamera";
            Lens = cameraHost.AddComponent<Camera>();
            cameraHost.AddComponent<AudioListener>();
            Lens.cullingMask = 0;
            Lens.clearFlags = CameraClearFlags.SolidColor;
            Lens.backgroundColor = Color.black;
            art = new NewYearArt();
            studio = new NewYearStudio(transform, art, Lens);
            director = new NewYearDirector(Lens);
            drinks = new NewYearDrinks(transform,art);
            var dance = new NewYearDance();
            title = Caption("Title", 5.2f);
            subtitle = Caption("Dedication", 2.3f);
            star = art.Place("TransitionStar",Lens.transform,Vector3.zero);
            star.gameObject.SetActive(false);
            foreach (var face in star.GetComponentsInChildren<MeshRenderer>())
                face.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i=0; i<glints.Length; ++i)
                glints[i]=art.GoldStar(Lens.transform,"Stardust");
            musicWipe = new NewYearMusicWipe(Lens);
            music = Source("Music", GameAudioGroup.Music);
            effects = Source("Foley", GameAudioGroup.SfxWorld);
            air = Source("Air", GameAudioGroup.AmbienceBeds);
            air.loop = true;
            wind = RecordedFoley.Master("AirAlpine");
            port = RecordedFoley.Master("AirPort");
            clink = RecordedFoley.Master("BarClink");
            pop = CorkPop();
            ovation = Resources.Load<AudioClip>("City/Theater/Ovation");
            foley = new NewYearFoley(effects,ovation,clink);
            MusicMix.Register(music);
            music.volume = .7f;
            var tracks = Resources.LoadAll<AudioClip>("NewYearMusic");
            if (tracks.Length > 0)
            {
                System.Array.Sort(tracks, (a,b) => string.CompareOrdinal(a.name, b.name));
                music.clip = tracks[0];
                music.clip.LoadAudioData();
                if (NewYearKaraoke.Matches(music.clip))
                    karaoke = new NewYearKaraoke(Lens, Caption("Lyric", 18f),
                        art.GoldStar(Lens.transform, "LyricStar"));
            }
            yield return studio.Prepare();
            for (int i=0; i<cast.Length; ++i)
            {
                cast[i] = new NewYearPerformer(transform, art, dance, i);
                heads[i] = cast[i].Head;
                yield return null;
            }
            voices = new NewYearSpeech(Lens, heads, Caption("Speech", 13f));
            toastLead = voices.Duration(Act.Toast,0) + 1.06f;
            openingEnd = NewYearTiming.RecordingAt + voices.Duration(Act.Opening,NewYearScript.Recording)
                + NewYearTiming.Reaction + NewYearTiming.Star;
            for (int i=0; i<tableStarts.Length; i++)
            {
                tableStarts[i] = tableEnd;
                tableEnd += voices.Duration(Act.Friends,i) + NewYearTiming.TableHold(i);
            }
            tape = new NewYearTape(Lens, Caption("Record",2.15f), Caption("Timecode",2.15f),
                Caption("AV",2.95f), Caption("NoSignal",2.65f),
                Source("Tape", GameAudioGroup.SfxWorld), openingEnd);
            epilogue = new NewYearEpilogue(Lens, studio, tape);
            yield return epilogue.Prepare(art, Source("RoomTone", GameAudioGroup.SfxWorld));
            while (SceneTransitionService.IsTransitioning) yield return null;
            Lens.backgroundColor = new Color(.039f, .073f, .163f);
            Lens.cullingMask = ~0;
            Begin(Act.Opening, 0);
            // Present the blue first field even if the last loading frame was long.
            yield return null;
            Ready = true;
        }

        private AudioSource Source(string label, GameAudioGroup bus)
        {
            var node = new GameObject(label);
            node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            GameAudioMixer.Route(source, bus);
            return source;
        }

        private TextMeshPro Caption(string label, float size)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(Lens.transform, false);
            var text = obj.AddComponent<TextMeshPro>();
            text.font = CemeteryPlaqueFont.Get();
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta = new Vector2(14,2);
            text.fontSize = size;
            text.color = new Color(1,.84f,.53f);
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = 3;
            text.outlineColor = new Color32(35, 12, 26, 255);
            text.outlineWidth = .23f;
            return text;
        }

        private void Card(bool end)
        {
            title.text = end ? "Счастливого Нового года!" : "НОВОГОДНИЙ ОГОНЁК";
            title.fontSize = end ? 4.05f : 5.15f;
            subtitle.text = end ? string.Empty : "БАРНЫЙ ПРОМЕНАД   •   ПРЕДСТАВЛЯЕТ";
        }

        internal void Begin(Act act, int cue)
        {
            epilogue.Hide();
            Scene=act;
            Line=cue;
            elapsed=0;
            speechStart=speechDuration=0;
            awaitingSpeech=false;
            // Anchor each cut to its own mark. A long frame over a cut must
            // not get counted again during the next line of the countdown.
            time=cueStart=act switch
            {
                Act.Opening when cue==NewYearScript.Slate => NewYearTiming.SlateAt,
                Act.Opening when cue==NewYearScript.Recording => NewYearTiming.RecordingAt,
                Act.Friends => tableStarts[cue],
                Act.Toast when cue!=0 => toastLead,
                _ => 0
            };
            if(act==Act.Opening && cue==0) tape.Start();
            if(act!=Act.Opening) tape.Stop();
            speaker=-2;
            if(act==Act.Title)
            {
                Card(false);
                length=NewYearTiming.TitleDuration;
            }
            else if(act==Act.Dance)
            {
                length=DanceDuration;
                songStart=AudioSettings.dspTime;
                if(HasTrack) music.Play();
                else effects.PlayOneShot(ovation,.42f);
            }
            else
            {
                speaker=NewYearScript.Sections[(int)act][cue].Actor;
                speechDuration=voices.Duration(act,cue);
                if(act==Act.Toast && cue==0)
                {
                    music.Stop();
                    effects.Stop();
                    Card(true);
                }
                if (act==Act.Opening)
                {
                    // The latch and the operator's check of the viewfinder precede speech.
                    if (cue==0) speechStart=NewYearTiming.FirstWord;
                    length=(cue switch
                    {
                        0 => NewYearTiming.SlateAt,
                        NewYearScript.Slate => NewYearTiming.RecordingAt,
                        _ => openingEnd
                    }) - time;
                }
                else if (act==Act.Friends)
                {
                    length=speechDuration + NewYearTiming.TableHold(cue);
                    awaitingSpeech=true;
                    speechRequested=Time.unscaledTime;
                }
                else if(speaker==NewYearScript.All)
                {
                    length=NewYearEpilogueTiming.Start + NewYearEpilogueTiming.End;
                    effects.PlayOneShot(clink,.95f);
                }
                else length=toastLead;
                // Lease voices only after the new speaker is back on set.
                Frame(0);
                if (speechStart==0) voices.Play(act,cue,speechDuration);
            }
            Frame(0);
        }

        internal void Next()
        {
            if(Scene==Act.Title) Begin(Act.Friends,0);
            else if(Scene==Act.Dance) Begin(Act.Toast,0);
            else if(Line+1<NewYearScript.Sections[(int)Scene].Length) Begin(Scene,Line+1);
            else if(Scene==Act.Toast) Leave();
            else Begin(Scene==Act.Opening ? Act.Title : Act.Dance,0);
        }

        private void LateUpdate()
        {
            if (leaving) return;
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) { Leave(); return; }
            if (!Ready || ManualClock) return;
            float dt = Time.unscaledDeltaTime;
            float position = elapsed + dt;
            if (awaitingSpeech)
            {
                var sample = voices.Sample(speaker);
                // Start the move on the voice's clock, not the disk read.
                awaitingSpeech = !sample.HasPhoneticTiming &&
                    Time.unscaledTime-speechRequested < NpcSpeechBubbleView.SynthesisStartupGraceSeconds;
                position = sample.HasPhoneticTiming ? (float)sample.ElapsedSeconds : 0;
            }
            if (Scene == Act.Dance && music.clip && music.isPlaying)
                position = (float)(AudioSettings.dspTime - songStart);
            Advance(position, dt);
        }

        internal void Advance(float position, float dt)
        {
            clock+=dt;
            float previous=elapsed;
            elapsed=position;
            float before=time;
            time=cueStart+position;
            if(previous<speechStart && elapsed>=speechStart)
                voices.Play(Scene,Line,speechDuration);
            if(Scene==Act.Friends && Line==NewYearScript.Question && elapsed>speechDuration+.30f)
                voices.ClearQuestion();
            if(Scene==Act.Opening && before<NewYearTiming.PopTime && time>=NewYearTiming.PopTime)
                effects.PlayOneShot(pop,.65f);
            foley.Advance(Scene,Line,previous,elapsed,length);
            if(elapsed>=length) Next();
            else Frame(dt);
        }

        private void Frame(float dt)
        {
            float finale=Scene==Act.Toast && speaker==NewYearScript.All ? elapsed : -1;
            Cut=Scene switch
            {
                Act.Dance => NewYearCut.Music(elapsed,length),
                Act.Opening => new NewYearCut(NewYearShot.Take,NewYearSet.Stage,time,openingEnd),
                Act.Title => new NewYearCut(NewYearShot.Titles,NewYearSet.Village,time,length),
                Act.Friends => new NewYearCut(NewYearShot.Speech,NewYearSet.Village,time,tableEnd),
                _ => new NewYearCut(NewYearShot.Toast,NewYearSet.Village,time,toastLead+NewYearTiming.BlueAt)
            };
            if (Scene==Act.Toast && speaker==NewYearScript.All)
            {
                float roomTime = finale - NewYearEpilogueTiming.Start;
                epilogue.Frame(roomTime);
                if (roomTime < 0) tape.Closing(finale);
                if (finale >= NewYearTiming.BlueAt)
                {
                    title.enabled=false;
                    air.volume=0;
                    return;
                }
            }
            // The final table shot continues across the end of the music and both lines.
            float stamp=Cut.Dance ? Cut.Song : Scene==Act.Toast ? DanceDuration+time : clock;
            director.Shoot(Cut,Line,elapsed,length,finale);
            FrameCard(finale);
            // Count back from the common cheer, including time spent off the
            // village set. A seek must give the same reading as continuous play.
            float villageTime = Scene switch
            {
                Act.Title => time-length-tableEnd-DanceDuration-toastLead,
                Act.Friends => time-tableEnd-DanceDuration-toastLead,
                Act.Dance => elapsed-length-toastLead,
                Act.Toast when speaker != NewYearScript.All => elapsed-length,
                _ => finale
            };
            studio.Show(Cut,stamp,dt,villageTime,title);
            var bed=Cut.Set is NewYearSet.Village or NewYearSet.Cabin ? wind : Cut.Set==NewYearSet.Quay ? port : null;
            if(air.clip!=bed)
            {
                air.Stop();
                air.clip=bed;
                if(bed) air.Play();
            }
            air.volume=Cut.Dance ? .035f : .115f;
            if (finale >= NewYearTiming.TrackingLoss)
                air.volume *= 1-NewYearCut.Smooth(NewYearTiming.TrackingLoss,NewYearTiming.BlueAt,finale);
            for(int i=0;i<cast.Length;++i)
            {
                // Speaking gestures end with the recorded words. The actors have
                // their own smaller reactions during the remaining silent beats.
                float word=elapsed-speechStart;
                float gesture=(speaker==i || speaker==NewYearScript.All) ?
                    SmoothStep(0,1,word*3)*SmoothStep(0,1,(speechDuration-word)*3.5f) : 0;
                if (Scene==Act.Toast && Line==0)
                    gesture*=.68f*NewYearCut.Smooth(0,.52f,word);
                var mark=NewYearBlocking.For(Cut,i,Line,elapsed,length);
                cast[i].Pose(Cut,mark,stamp,gesture,voices.Sample(i),Lens.transform);
            }
            drinks.Frame(Cut,cast);
            director.Inserts(Cut,Line,elapsed,length,finale,cast);
            bool cueMusic=Scene==Act.Friends && Line==NewYearScript.Music;
            musicWipe.Frame(cueMusic ? elapsed-length : Scene==Act.Dance ? elapsed : -1,
                cueMusic ? cast[1].Grip : Vector3.zero);
            FrameStar();
            // Keep singing across the rewind and the freeze-frame.
            karaoke?.Frame(Scene==Act.Dance ? elapsed : -1);
            fade=0;
            shutter=0;
            if(Cut.Shot==NewYearShot.Photo)
                shutter=.58f*NewYearCut.Smooth(180.51f,180.70f,elapsed)*(1-NewYearCut.Smooth(180.72f,181.36f,elapsed));
            if(Cut.Shot==NewYearShot.Hide) fade=Cut.Ease(3.93f,4.24f);
            if(Cut.Shot==NewYearShot.Counter) fade=1-Cut.Ease(0,.32f);
        }

        // Evaluate after arm IK. The star starts at the projected palm even
        // if the film is advanced directly to the middle of the gesture.
        private void FrameStar()
        {
            bool village = Scene == Act.Title;
            float wipe = village ? elapsed :
                Scene==Act.Opening && Line==NewYearScript.Recording ? elapsed-length : -NewYearTiming.Star;
            bool crossing = wipe > -NewYearTiming.Star && wipe < NewYearTiming.TitleReveal;
            if (Scene==Act.Opening) tape.Frame(time,wipe,crossing);
            if (star.gameObject.activeSelf!=crossing)
            {
                star.gameObject.SetActive(crossing);
                if (!crossing) foreach (var spark in glints) spark.gameObject.SetActive(false);
            }
            if (crossing)
            {
                const float depth=.17f;
                float size=depth*Tan(.5f*Deg2Rad*Lens.fieldOfView);
                float cover=size*Sqrt(1+Lens.aspect*Lens.aspect)*1.12f/.05f;
                if (village)
                {
                    DockStar(wipe,depth,cover);
                    return;
                }
                float flight=NewYearTiming.Star+wipe;
                var hand=Lens.transform.InverseTransformPoint(cast[1].KissPalm);
                var launch=hand*(depth/Max(hand.z,depth));
                // Leave the wrist before he lowers it. Hover briefly on the
                // breath, then accelerate towards the glass on the last jingle.
                float travel=NewYearCut.Smooth(.15f,.80f,flight);
                float arc=4*travel*(1-travel);
                star.localPosition=Vector3.Lerp(launch,Vector3.forward*depth,travel)
                    + new Vector3(.07f,.21f,0)*(size*arc);
                float seed=.48f*depth/Max(hand.z,depth)*NewYearCut.Smooth(0,.10f,flight);
                float rise=NewYearCut.Smooth(.35f,NewYearTiming.Star,flight);
                star.localScale=Vector3.one*Lerp(Lerp(seed,size*2.2f,travel),cover,rise*rise*rise);
                star.localRotation=Quaternion.Euler(0,0,82*wipe);
                for (int i=0; i<glints.Length; ++i)
                {
                    var spark=glints[i];
                    float age=InverseLerp(.08f+i*.103f,.62f+i*.103f,NewYearTiming.Star+wipe);
                    bool lit=age>0 && age<1;
                    if (spark.gameObject.activeSelf!=lit) spark.gameObject.SetActive(lit);
                    if (!lit) continue;
                    float angle=i*2.4f+.58f*age;
                    var offset = new Vector3(Cos(angle),Sin(angle),0)*(.16f+.40f*age);
                    offset.y-=.32f*age*age;
                    spark.localPosition=star.localPosition + offset*size + Vector3.forward*.002f;
                    spark.localScale=Vector3.one*(size*.42f*Sin(PI*age));
                    spark.localRotation=Quaternion.Euler(0,0,angle*Rad2Deg+85*age);
                }
            }
        }

        // The tree mesh has its topper baked at 4.45 m. Fly from the lens to
        // the real centre so the narrowing shot cannot separate the two stars.
        private void DockStar(float t, float depth, float cover)
        {
            var tree=studio.VillageTree;
            var centre=tree.TransformPoint(Vector3.up*4.45f);
            float u=Clamp01(t/NewYearTiming.StarDock);
            float travel=SmoothStep(0,1,u);
            var start=Lens.transform.TransformPoint(Vector3.forward*depth);
            star.position=Vector3.Lerp(start,centre,travel*travel*travel);
            // One fifth-turn puts each point back on a point. The thicker
            // glowing topper swallows the painted star at the end of the move.
            float twist=72*u*(1+u-u*u);
            star.rotation=Quaternion.Slerp(Lens.transform.rotation,tree.rotation,travel)
                * Quaternion.Euler(0,0,twist);
            float fit=.354f/.1f*tree.lossyScale.y;
            float tuck=NewYearCut.Smooth(NewYearTiming.StarDock-.06f,NewYearTiming.StarDock+.09f,t);
            star.localScale=Vector3.one*(Lerp(cover,fit,travel)*(1-.38f*tuck));
            // Reuse the seven flecks from the palm, now in world metres.
            for (int i=0; i<glints.Length; ++i)
            {
                var spark=glints[i];
                float age=InverseLerp(-.04f,.36f,t-NewYearTiming.StarDock-.012f*i);
                bool lit=age>0 && age<1;
                if (spark.gameObject.activeSelf!=lit) spark.gameObject.SetActive(lit);
                if (!lit) continue;
                float angle=i*(2*PI/glints.Length);
                var ray=new Vector3(Sin(angle),Cos(angle),0)*(.15f+.51f*age);
                ray.y-=.14f*age*age;
                spark.position=centre+Lens.transform.rotation*(ray-Vector3.forward*.2f);
                spark.localScale=Vector3.one*(.62f*Sin(PI*age));
                spark.localRotation=Quaternion.Euler(0,0,angle*Rad2Deg+72*age);
            }
        }

        private void FrameCard(float finale)
        {
            bool opening = Scene == Act.Title;
            bool show = opening || finale >= NewYearSky.GreetingStart;
            bool entering = show && !title.enabled;
            if (title.enabled != show) title.enabled = show;
            if (subtitle.enabled != opening) subtitle.enabled = opening;
            if (!show) return;
            float h = .36f * Tan(Lens.fieldOfView*Deg2Rad*.5f);
            if (opening)
            {
                float alpha=Min((time-.49f)*3,(length-.79f-time)*1.6f);
                Label(title,h,.49f,alpha);
                Label(subtitle,h,.701f,alpha);
                return;
            }
            // Keep the greeting in open sky as the camera cranes above the square.
            Label(title,h,.69f+.045f*NewYearCut.Smooth(8,9.45f,finale),1);
            if (entering) title.ForceMeshUpdate();
        }

        private static void Label(TextMeshPro label, float h, float y, float alpha)
        {
            label.transform.localPosition = new Vector3(0,y*h,.36f);
            label.transform.localScale = Vector3.one * (h*.42f);
            label.alpha = Clamp01(alpha);
        }

        private static AudioClip CorkPop()
        {
            const int rate=24000;
            float[] data=new float[rate/2];
            var noise=new System.Random(3112);
            for(int i=0;i<data.Length;++i)
            {
                float t=(float)i/rate;
                float pressure=Sin(2*PI*(136*t+4*(1-Exp(-85*t))))*Exp(-32*t);
                float fizz=(float)noise.NextDouble()*2-1;
                data[i]=.7f*pressure+fizz*(.28f*Exp(-153*t)+.09f*Exp(-9*t));
            }
            var sound=AudioClip.Create("Champagne cork",data.Length,1,rate,false);
            sound.SetData(data,0);
            return sound;
        }

        private void OnGUI()
        {
            if(shutter>0 && Event.current.type==EventType.Repaint)
            {
                Color saved=GUI.color;
                GUI.color=new Color(1,.96f,.87f,shutter);
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
                GUI.color=saved;
            }
            if(fade>0) TransitionBlackoutOverlay.Draw(fade);
        }

        private void Leave()
        {
            if (SceneTransitionService.IsTransitioning) return;
            if (Application.CanStreamedLevelBeLoaded(SceneIds.MainMenu))
                leaving = SceneTransitionService.RequestLoad(SceneIds.MainMenu);
            else
            {
                leaving = true;
                Application.Quit();
            }
        }

        private void OnDisable()
        {
            Ready = false;
            StopAllCoroutines();
            epilogue?.Dispose();
            tape?.Dispose();
            musicWipe?.Dispose();
            foley?.Dispose();
            voices?.Dispose();
            foreach (var performer in cast) performer?.Dispose();
            studio?.Dispose();
            art?.Dispose();
            if (music)
            {
                MusicMix.Unregister(music);
                music.Stop();
                effects.Stop();
                air.Stop();
            }
            if (pop) Destroy(pop);
        }
    }
}
