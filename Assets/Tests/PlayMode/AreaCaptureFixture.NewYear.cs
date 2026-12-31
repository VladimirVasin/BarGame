using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Act = BarPromenade.NewYearSpecialRoot.Act;
using Room = BarPromenade.NewYearEpilogueTiming;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        // A few camera readbacks in memory, without recording or exporting the film.
        [UnityTest, Explicit, Timeout(60000)]
        public IEnumerator NewYearSpecial_SignalAndCapturedSpeech()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.NewYearSpecial);
            var film = Object.FindAnyObjectByType<NewYearSpecialRoot>();
            Assert.That(film, Is.Not.Null);
            film.ManualClock = true;
            for (int i=0; i<MaximumReadyFrames && !film.Ready; ++i) yield return null;
            Assert.That(film.Ready, Is.True);
            Assert.That(AudioListener.volume, Is.Zero);
            var lens = film.Lens;
            lens.aspect = (float)Width / Height;
            var speech = lens.GetComponent<NpcSpeechBubbleView>();
            speech.UseManualClock = true;
            var wardrobe = film.transform.Find(NewYearScript.Roles[0]).GetComponentInChildren<PlayerWardrobe>();
            Assert.That(wardrobe.IsEquipped(HeroOutfit.Martens), Is.True);
            Assert.That(wardrobe.IsEquipped(HeroOutfit.Sneakers), Is.False);

            film.Advance(2.98f, 2.98f);
            var input = ReadFrostPixels(lens);
            var blue = input[Width * (Height / 3) + Width / 2];
            Assert.That((int)blue.b, Is.GreaterThan(blue.r + 70));
            Assert.That((int)input[Width * (Height / 2) + Width / 16].b, Is.LessThan(10));
            Assert.That(lens.transform.Find("NoSignal").GetComponent<TextMeshPro>().enabled, Is.True);
            Assert.That(film.Mouth(1).HasLine, Is.False);
            var tape = film.transform.Find("Tape").GetComponent<AudioSource>().clip;
            var hum = new float[tape.frequency / 10];
            Assert.That(tape.GetData(hum, tape.frequency), Is.True);
            Assert.That(Mathf.Max(hum), Is.InRange(.01f, .04f));
            film.Advance(3.01f, .03f);
            Assert.That(lens.transform.Find("NoSignal").GetComponent<TextMeshPro>().enabled, Is.False);
            var guest = film.transform.Find("Огонёк " + DefaultNpcPopulation.ParkCheckersPlayer);
            var wave = CityPedestrianHandProps.FindSocket(guest,"hand.L");
            film.Advance(NewYearTiming.NoSignal+1.55f,.1f);
            float raised = wave.position.y;

            film.Advance(NewYearTiming.FirstWord + .03f, .1f);
            Assert.That(lens.transform.Find("NoSignal").GetComponent<TextMeshPro>().enabled, Is.False);
            Assert.That(lens.cullingMask, Is.EqualTo(~0));
            float start = Time.unscaledTime;
            for (int i=0; i<90 && !film.Mouth(1).HasPhoneticTiming; ++i)
            {
                yield return null;
                speech.AdvanceTo(start);
            }
            Assert.That(film.Mouth(1).HasPhoneticTiming, Is.True);
            speech.AdvanceTo(start + .33f);
            yield return null;
            var withLine = ReadFrostPixels(lens);
            Assert.That(speech.LastRenderedText, Is.EqualTo(LocalizationService.Get("newspecial.serious")));
            Assert.That(lens.transform.Find("Speech").GetComponent<TextMeshPro>().text,
                Does.Contain("<mark=#020306F7"));
            speech.HideText = true;
            var withoutLine = ReadFrostPixels(lens);
            speech.HideText = false;
            int bright = 0;
            for (int i=0; i<Width*Height/5; ++i)
                if (withLine[i].g > withoutLine[i].g + 60) ++bright;
            Assert.That(bright, Is.GreaterThan(100), "Camera.Render must include the lettering");
            film.Advance(NewYearTiming.NoSignal+3.25f,.1f);
            Assert.That(raised-wave.position.y, Is.GreaterThan(.25f), "Guest stops waving as the take starts");

            film.Begin(Act.Opening, NewYearScript.Recording);
            float release = film.Cut.Duration - NewYearTiming.RecordingAt - NewYearTiming.Star;
            var sania = film.transform.Find(NewYearScript.Roles[1]);
            var hand = CityPedestrianHandProps.FindSocket(sania, "hand.L");
            var star = lens.transform.Find("TransitionStar");
            film.Advance(release-1.4f,.1f);
            Assert.That(NewYearBlocking.For(film.Cut,1,film.Line,release-1.4f,release+NewYearTiming.Star).Kiss,
                Is.Zero, "Hold the look before lifting the hand");
            film.Advance(release-.28f,.1f);
            Assert.That(NewYearBlocking.For(film.Cut,1,film.Line,release-.28f,release+NewYearTiming.Star).Press,
                Is.GreaterThan(.99f));
            film.Advance(release-.1f, .1f);
            Assert.That(star.gameObject.activeSelf, Is.False);
            var atLips = hand.position;
            Assert.That(Vector3.Distance(atLips, CityPedestrianHandProps.FindSocket(sania,"head").position),
                Is.LessThan(.23f));
            film.Advance(release+.09f, .19f);
            Assert.That(star.gameObject.activeSelf, Is.True);
            Vector2 palm = lens.WorldToViewportPoint(CityPedestrianHandProps.FindSocket(hand,"SOCKET_Grip.L").position);
            Vector2 spot = lens.WorldToViewportPoint(star.position);
            Assert.That(Vector2.Distance(palm,spot), Is.LessThan(.025f), "The star leaves the open palm");
            film.Advance(release+.42f, .33f);
            Assert.That(Vector3.Distance(atLips,hand.position), Is.GreaterThan(.25f));
            Assert.That(lens.transform.Find("Stardust").gameObject.activeSelf, Is.True);
            film.Advance(release+NewYearTiming.Star-.01f, .38f);
            Assert.That(Vector2.Distance(lens.WorldToViewportPoint(star.position), new Vector2(.5f,.5f)),
                Is.LessThan(.01f));
            Assert.That(Resources.Load<AudioClip>("NewYearSet/AirKiss"), Is.Not.Null);
            film.Next();
            Assert.That(film.Scene, Is.EqualTo(Act.Title));
            var tree=film.transform.Find("Village/Tree");
            var topper=tree.TransformPoint(Vector3.up*4.45f);
            Assert.That(topper.x,Is.Positive);
            film.Advance(.38f,.1f);
            float gap=Vector3.Distance(star.position,topper);
            film.Advance(.65f,.1f);
            Assert.That(Vector3.Distance(star.position,topper),Is.LessThan(gap));
            film.Advance(NewYearTiming.StarDock,.1f);
            Assert.That(star.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(star.position,topper), Is.LessThan(.001f));
            Assert.That(Vector3.Angle(star.forward,tree.forward),Is.LessThan(.1f));
            Assert.That(lens.WorldToViewportPoint(topper).x, Is.InRange(.55f,.93f));
            film.Advance(NewYearTiming.TitleReveal+.02f,.1f);
            Assert.That(star.gameObject.activeSelf, Is.False);
            speech.DismissAll();

            if (film.SongLength > 170f)
            {
                film.Begin(Act.Friends,NewYearScript.Music);
                var right=CityPedestrianHandProps.FindSocket(sania,"SOCKET_Grip.R");
                float swipe=film.Cut.Duration-film.Cut.Seconds-NewYearMusicWipe.Lead;
                film.Advance(swipe-.14f,.1f);
                var low=lens.WorldToViewportPoint(right.position);
                film.Advance(swipe+.08f,.22f);
                var source=lens.WorldToViewportPoint(right.position);
                Assert.That(source.x,Is.InRange(.1f,.8f));
                Assert.That(source.y,Is.InRange(.2f,.85f));
                var flash=ReadFrostPixels(lens)[Width*(int)(source.y*Height)+(int)(source.x*Width)];
                Assert.That((int)flash.r,Is.GreaterThan(flash.b+25),"Gold starts at the throwing hand");
                film.Advance(swipe+.31f,.23f);
                var high=lens.WorldToViewportPoint(right.position);
                Assert.That(high.x-low.x,Is.GreaterThan(.08f));
                Assert.That(high.y-low.y,Is.GreaterThan(.10f));
                film.Next();
                var splice = ReadFrostPixels(lens)[Height/2*Width+Width/2];
                Assert.That((int)splice.g, Is.GreaterThan(50), "Gold star covers the splice");
                Assert.That(star.gameObject.activeSelf, Is.False);
                if (film.transform.Find("Music").GetComponent<AudioSource>().clip.name.StartsWith("Стекловата"))
                    VerifyKaraoke(film);
                VerifyNewYearRide(film);
                film.Advance(169f, .1f);
                Assert.That(film.Cut.Set, Is.EqualTo(NewYearSet.Bar));
                VerifyGuestDrinks(film, "bar");
                if (film.SongLength>230f) VerifyToastEntry(film);
            }
            if (film.Scene!=Act.Toast) film.Begin(Act.Toast, 0);
            Assert.That(lens.transform.Find("LyricStar")?.gameObject.activeSelf ?? false, Is.False);
            film.Next();
            VerifyMidnight(film);
            int AtEdge(float t)
            {
                film.Advance(NewYearTiming.TrackingLoss+t, .1f);
                var frame = ReadFrostPixels(lens);
                return frame[Width*(Height/2)+Width/16].b;
            }
            foreach (float t in new[]{.16f,.8f,1.2f,1.8f})
                Assert.That(AtEdge(t), Is.LessThan(10), "All subsequent failures stay inside the 4:3 tube");
            var status = lens.transform.Find("NoSignal").GetComponent<TextMeshPro>();
            film.Advance(NewYearTiming.BlueAt-.05f,.1f);
            var dark = ReadFrostPixels(lens)[Height/2*Width+Width/2];
            Assert.That(dark.r+dark.g+dark.b, Is.LessThan(10));
            Assert.That(status.enabled, Is.False);
            film.Advance(NewYearTiming.BlueAt, .1f);
            Assert.That(status.enabled, Is.True);
            film.Advance(NewYearTiming.BlueAt+4.99f, .1f);
            var last = ReadFrostPixels(lens)[Width*(Height/3)+Width/2];
            Assert.That((int)last.b, Is.GreaterThan(last.r+70));
            Assert.That(film.Scene, Is.EqualTo(Act.Toast));
            Assert.That(lens.transform.Find("Record").GetComponent<TextMeshPro>().enabled, Is.False);
            yield return VerifyEpilogue(film, status);
        }

        private static IEnumerator VerifyEpilogue(NewYearSpecialRoot film, TextMeshPro status)
        {
            var lens = film.Lens;
            var viewer = film.Viewer;
            var stem = film.transform.Find("RoomTone").GetComponent<AudioSource>().clip;
            var samples = new float[stem.frequency / 10 * stem.channels];
            int original = GameSessionState.HeroCorruptionLevel;
            void Seek(float t) => film.Advance(Room.Start + t, .1f);
            float Peak(float t)
            {
                Assert.That(stem.GetData(samples, Mathf.RoundToInt(stem.frequency*(t+.95f))), Is.True);
                float peak = 0;
                foreach (float sample in samples) peak = Mathf.Max(peak,Mathf.Abs(sample));
                return peak;
            }

            // GPU-resident props and skinned faces refresh on the following
            // player loop. A same-frame readback can combine two different poses.
            IEnumerator Pose(float t)
            {
                Seek(t);
                yield return null;
                yield return null;
            }
            yield return Pose(0);
            var blue = ReadFrostPixels(lens)[Width*(Height/3)+Width/2];
            float startZ = lens.transform.position.z;
            yield return Pose(Room.Reverse-.03f);
            Assert.That(film.transform.Find("Фауст").gameObject.activeInHierarchy, Is.False);
            Assert.That(film.transform.Find("Bottle").gameObject.activeInHierarchy, Is.False);
            foreach (var actor in NewYearScript.Roles)
                Assert.That(film.transform.Find(actor).gameObject.activeInHierarchy, Is.False);
            float endZ = lens.transform.position.z;
            var wide = ReadFrostPixels(lens);
            Vector3 screen = lens.WorldToViewportPoint(status.transform.position);
            yield return Pose(Room.Reverse+.5f);
            yield return Pose(Room.Tear+2.4f);
            bool tear = viewer.TearVisible;
            float gap = viewer.GripGap;
            yield return Pose(Room.Raise+1.14f);
            float lastFov = lens.fieldOfView;
            float lip = 0, maxStep = 0;
            for (int i = 0; i < Room.VisibleGulps; i++)
            {
                yield return Pose(Room.At(i)+.09f);
                var lips = lens.WorldToViewportPoint(viewer.Mouth);
                var neck = lens.WorldToViewportPoint(viewer.BottleNeck);
                Assert.That(lips.x, Is.InRange(.38f,.62f));
                Assert.That(lips.y, Is.InRange(.38f,.62f));
                Assert.That(neck.x, Is.InRange(.35f,.65f));
                Assert.That(neck.y, Is.InRange(.35f,.65f));
                lip = Mathf.Max(lip,viewer.LipGap);
                gap = Mathf.Max(gap,viewer.GripGap);
                maxStep = Mathf.Max(maxStep,lens.fieldOfView/lastFov);
                lastFov = lens.fieldOfView;
            }
            Seek(Room.Black-.01f);
            Assert.That(lens.cullingMask, Is.Not.Zero);
            yield return Pose(Room.Black+.01f);
            var pixels = ReadFrostPixels(lens);
            Assert.That(blue.b, Is.GreaterThan(blue.r+70));
            Assert.That(startZ-endZ, Is.GreaterThan(2.4f));
            Assert.That(screen.x,Is.InRange(.25f,.75f));
            var signal = wide[(int)((screen.y-.052f)*Height)*Width+(int)(screen.x*Width)];
            Assert.That(signal.b, Is.GreaterThan(signal.r+60));
            Assert.That(viewer.Level, Is.EqualTo(HeroCorruptionRules.LastLevel));
            Assert.That(GameSessionState.HeroCorruptionLevel,Is.EqualTo(original));
            Assert.That(tear, Is.True);
            Assert.That(lip, Is.LessThan(.012f));
            Assert.That(gap, Is.LessThan(.015f));
            Assert.That(maxStep, Is.LessThan(.9f));
            Assert.That(lens.cullingMask, Is.Zero);
            Assert.That(System.Array.TrueForAll(pixels, c => c.r < 3 && c.g < 3 && c.b < 3), Is.True,
                "The last swallows should play in complete darkness");
            Assert.That(stem.channels, Is.EqualTo(2));
            Assert.That(Peak(Room.At(Room.Gulps-1)+.79f), Is.GreaterThan(Peak(Room.Portrait)*2));
            for (int i = 0; i < Room.Gulps; i++)
            {
                Seek(Room.At(i));
                if (i >= 2)
                    Assert.That(Room.At(i) - Room.At(i-1), Is.GreaterThan(Room.At(i-1) - Room.At(i-2)));
                Assert.That(lens.cullingMask == 0, Is.EqualTo(i >= Room.Gulps - 2));
                Assert.That(Peak(Room.At(i)), Is.GreaterThan(.18f), $"Swallow {i}");
            }
            Seek(Room.Black+4.99f);
            Assert.That(lens.cullingMask, Is.Zero);
            Assert.That(Room.End - Room.Black,Is.EqualTo(5).Within(.001f));
            Seek(-.1f);
            Assert.That(lens.cullingMask, Is.Not.Zero);
            Assert.That(status.transform.parent,Is.EqualTo(lens.transform));
            Assert.That(status.enabled, Is.True);
            Assert.That(film.transform.Find("Village").gameObject.activeInHierarchy,Is.True);
        }

        private static void VerifyToastEntry(NewYearSpecialRoot film)
        {
            const float frame=1f/60;
            film.Advance(film.SongLength-frame,frame);
            Assert.That(film.Cut.Shot,Is.EqualTo(NewYearShot.Invite));
            var heads=new Transform[5];
            var before=new Quaternion[5];
            var rims=new Vector3[4];
            for (int i=0;i<4;i++)
            {
                heads[i]=CityPedestrianHandProps.FindSocket(film.transform.Find(NewYearScript.Roles[i]),"head");
                rims[i]=film.Rim(i);
            }
            heads[4]=film.transform.Find("Фауст/Head");
            for (int i=0;i<heads.Length;i++) before[i]=heads[i].rotation;
            var spark=film.transform.Find("Sparklers/Sparkler 4");
            Assert.That(spark.gameObject.activeInHierarchy, Is.True);
            var grip=spark.position;
            var eye=film.Lens.transform.position;
            film.Advance(film.SongLength,frame);
            Assert.That(film.Scene,Is.EqualTo(Act.Toast));
            Assert.That(Vector3.Distance(eye,film.Lens.transform.position),Is.LessThan(.001f));
            Assert.That(Vector3.Distance(grip,spark.position),Is.LessThan(.06f));
            for (int i=0;i<heads.Length;i++)
                Assert.That(Quaternion.Angle(before[i],heads[i].rotation),Is.LessThan(2f),heads[i].name);
            for (int i=0;i<4;i++)
                Assert.That(Vector3.Distance(film.Rim(i),rims[i]),Is.LessThan(.01f));
        }

        private static void VerifyKaraoke(NewYearSpecialRoot film)
        {
            var lens = film.Lens;
            var line = lens.transform.Find("Lyric").GetComponent<TextMeshPro>();
            Assert.That(lens.transform.Find("LyricNext"),Is.Null);
            var pointer = lens.transform.Find("LyricStar");
            Assert.That(line.enabled || pointer.gameObject.activeSelf, Is.False);
            film.Advance(28.65f,.1f);
            Assert.That(line.enabled && pointer.gameObject.activeSelf, Is.True);
            string first = line.text;
            float left = lens.WorldToViewportPoint(pointer.position).x;
            film.Advance(30.42f,.1f);
            Assert.That(lens.WorldToViewportPoint(pointer.position).x, Is.GreaterThan(left+.05f));
            var info = line.textInfo;
            Assert.That((int)info.meshInfo[0].colors32[0].b, Is.LessThan(70));
            Assert.That((int)info.meshInfo[0].colors32[info.characterInfo[info.characterCount-1].vertexIndex].b,
                Is.GreaterThan(220));
            var withWords = ReadFrostPixels(lens);
            line.enabled = false;
            var withoutWords = ReadFrostPixels(lens);
            line.enabled = true;
            int ink = 0;
            for (int j=0; j<Width*Height/5; ++j)
                if (withWords[j].r > withoutWords[j].r+50) ++ink;
            Assert.That(ink,Is.GreaterThan(120),"Sung words are part of the camera render");
            film.Advance(32.3f,.1f);
            Assert.That(line.text, Is.Not.EqualTo(first));
            Assert.That(line.textInfo.lineCount, Is.EqualTo(1));
            film.Advance(38f,.1f);
            Assert.That(line.enabled || pointer.gameObject.activeSelf, Is.False);
            film.Advance(228.95f,.1f);
            Assert.That(line.enabled, Is.True);
            film.Advance(231f,.1f);
            Assert.That(line.enabled || pointer.gameObject.activeSelf, Is.False);
        }

        private static void VerifyNewYearRide(NewYearSpecialRoot film)
        {
            var cat = film.transform.Find("Фауст");
            var head = cat.Find("Head");
            float beat = NewYearCut.Pickup+16*NewYearCut.Step;
            film.Advance(beat,.1f);
            var down = head.localRotation;
            film.Advance(beat+.5f*NewYearCut.Step,.1f);
            Assert.That(Quaternion.Angle(down,head.localRotation), Is.GreaterThan(8f));

            var dial = film.transform.Find("Village/ChaletB/GableClock");
            Assert.That(QwenSpeechBank.Current.TryFind(NewYearScript.Roles[0],
                LocalizationService.Get("newspecial.us"), out var toast), Is.True);
            float midnight = film.SongLength + (float)toast.Samples / RussianVocalizerSynthesis.SampleRate
                + 1.06f + NewYearSky.Midnight;
            void CheckReading(float song)
            {
                // Midway through a second both hands are on their actual detents.
                float remaining = Mathf.Floor(midnight-song)+.5f;
                film.Advance(midnight-remaining,.1f);
                float minuteAngle = 6*Mathf.Ceil(remaining/60);
                float secondAngle = 6*Mathf.Ceil(remaining);
                Assert.That(Mathf.DeltaAngle(dial.Find("MinuteHandPivot").localEulerAngles.z,minuteAngle),
                    Is.EqualTo(0).Within(.01f));
                Assert.That(Mathf.DeltaAngle(dial.Find("SecondHandPivot").localEulerAngles.z,secondAngle),
                    Is.EqualTo(0).Within(.01f));
            }
            CheckReading(58f);
            CheckReading(NewYearCableway.Meet);
            film.Advance(NewYearCableway.Meet,.1f);
            Assert.That(film.transform.Find("Cabin/ChaletB/GableClock"), Is.SameAs(dial));
            var screen = film.Lens.WorldToViewportPoint(dial.position);
            Assert.That(screen.z, Is.Positive);
            Assert.That(screen.x, Is.InRange(.02f,.5f));
            Assert.That(screen.y, Is.InRange(.05f,.95f));
            var second = dial.Find("SecondHandPivot");
            var initial = second.localRotation;
            film.Advance(NewYearCableway.Meet+1,.1f);
            Assert.That(Quaternion.Angle(initial, second.localRotation), Is.EqualTo(6f).Within(.01f));
            film.Advance(NewYearCableway.Release,.1f);
            var car = film.transform.Find("Cabin/Downhill");
            foreach (var side in new[]{"L","R"})
            {
                var paw = cat.Find($"Brace/Body/Shoulder{side}/Elbow{side}/Paw{side}");
                Assert.That(paw.gameObject.activeInHierarchy, Is.True);
                var contact = car.InverseTransformPoint(paw.position);
                Assert.That(contact.x, Is.EqualTo(-.948f).Within(.012f));
                Assert.That(contact.y, Is.EqualTo(.811f).Within(.012f));
            }
            float up = Vector3.Dot(head.forward,car.up);
            film.Advance(NewYearCableway.Release+.54f,.1f);
            Assert.That(Vector3.Dot(head.forward,car.up), Is.LessThan(up-.35f));
            film.Advance(NewYearCableway.Meet,.1f);
            Assert.That(Quaternion.Angle(initial, second.localRotation), Is.LessThan(.05f));
            Assert.That(cat.Find("Brace").gameObject.activeSelf, Is.False);
            film.Advance(58f,.1f);
            Assert.That(film.transform.Find("Village/ChaletB/GableClock"), Is.SameAs(dial));
        }

        [UnityTest, Explicit, Timeout(60000)]
        public IEnumerator NewYearSpecial_MenuToToast()
        {
            MainMenuRoot.ClearLegacyOpeningRequest();
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
            var menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu.SelectOption(StartMenuOption.NewYearSpecial), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            while (SceneTransitionService.IsTransitioning) yield return null;
            var film = Object.FindAnyObjectByType<NewYearSpecialRoot>();
            Assert.That(film, Is.Not.Null);
            while (!film.Ready) yield return null;
            Assert.That(AudioListener.volume, Is.Zero);
            Assert.That(film.Scene, Is.EqualTo(Act.Opening));
            film.ManualClock = true;
            var speech = film.Lens.GetComponent<NpcSpeechBubbleView>();
            speech.UseManualClock = true;
            var tripod = film.Lens.transform.position;
            var aim = film.Lens.transform.rotation;
            float openingFov = film.Lens.fieldOfView;
            var hostActor=film.transform.Find(NewYearScript.Roles[0]);
            var hostRig=hostActor.GetComponentInChildren<Player3DAssetRegistry>();
            Assert.That(hostRig.GetComponent<PlayerCorruptionAppearance>().AppliedLevel,
                Is.EqualTo(HeroCorruptionRules.FirstLevel));
            var heroSpeech=Resources.Load<Texture2D>("NewYearSet/HeroSpeech");
            Assert.That(heroSpeech,Is.Not.Null);
            var tab=hostActor.Find("FlyPull");
            var barCat=film.transform.Find("DanceCat");
            var polya=film.transform.Find(NewYearScript.Roles[3]);
            var cat=film.transform.Find("Фауст");
            Assert.That(cat,Is.Not.Null);
            var cap=cat.Find("Head/HatHero");
            Assert.That(cap.localScale.x,Is.InRange(.28f,.36f));
            Assert.That(cap.localPosition.y,Is.InRange(.07f,.09f));
            var skin=cat.Find("Head/HeadMesh").GetComponent<MeshRenderer>().sharedMaterial;
            var atlas=Resources.Load<Texture2D>("NewYearSet/SphynxLap");
            Assert.That(atlas,Is.Not.Null);
            Assert.That(skin.GetTexture("_BaseMap"),Is.SameAs(atlas));
            Assert.That(barCat.Find("Body/Head/HeadMesh").GetComponent<MeshRenderer>().sharedMaterial,Is.SameAs(skin));

            IEnumerator Still(string id)
            {
                Assert.That(barCat.gameObject.activeInHierarchy,Is.EqualTo(film.Cut.Shot==NewYearShot.Bartender),id);
                bool seated=polya.gameObject.activeInHierarchy ||
                    film.Cut.Shot is NewYearShot.Counter or NewYearShot.Rescue;
                Assert.That(cat.gameObject.activeInHierarchy,Is.EqualTo(seated),id);
                Assert.That(cap.gameObject.activeInHierarchy,Is.EqualTo(seated),id);
                Assert.That(seated && barCat.gameObject.activeInHierarchy,Is.False,id);
                void Support(string name, bool active, float height)
                {
                    var prop=film.transform.Find(name);
                    Assert.That(prop.gameObject.activeInHierarchy,Is.EqualTo(active),id);
                    if (active) Assert.That(Vector3.Distance(cat.position,prop.position+Vector3.up*height),
                        Is.LessThan(.001f),id);
                }
                Support("FaustStool",seated && film.Cut.Set==NewYearSet.Stage,.46f);
                Support("FaustCrate",seated && film.Cut.Set==NewYearSet.Quay,.46f);
                Support("FaustParcel",seated && film.Cut.Set==NewYearSet.Village && !film.Cut.Table,.396f);
                if (film.Cut.Set==NewYearSet.Cabin)
                {
                    var car=film.transform.Find("Cabin/Downhill");
                    var onSeat=car.InverseTransformPoint(cat.position);
                    float age=film.Cut.Song-NewYearCableway.Release;
                    if (age<=-.44f || age>=-.10f)
                        Assert.That(Vector3.Distance(onSeat,new Vector3(age<=-.44f ? -.19f : -.8f,.546f,-.711f)),
                            Is.LessThan(.001f),id);
                    else Assert.That(onSeat.y,Is.GreaterThan(.546f),id);
                    Assert.That(Vector3.Angle(cat.up,car.up),Is.LessThan(.1f),id);
                }
                Assert.That(tab.gameObject.activeInHierarchy,Is.EqualTo(film.Cut.Shot==NewYearShot.Guests),id);
                bool firstDance=film.Cut.Shot is NewYearShot.Television or NewYearShot.Early or
                    NewYearShot.Director or NewYearShot.Spotlight or NewYearShot.Bow;
                if (firstDance || film.Cut.Set is NewYearSet.Cabin or NewYearSet.Workshop)
                    Assert.That(film.GuestCount, Is.Zero, id);
                else
                    Assert.That(film.GuestCount, Is.Positive, id);
                if (firstDance)
                    foreach (var role in NewYearScript.Roles)
                        Assert.That(film.transform.Find(role).gameObject.activeInHierarchy,Is.True,id);
                VerifyGuestDrinks(film,id);
                if (film.Cut.Shot==NewYearShot.Take)
                {
                    Assert.That(film.Lens.transform.position,Is.EqualTo(tripod),id);
                    Assert.That(film.Lens.transform.rotation,Is.EqualTo(aim),id);
                    Assert.That(film.Lens.fieldOfView,Is.EqualTo(openingFov),id);
                    if (film.Cut.Seconds>=NewYearTiming.Setup+2.75f) VerifyCamcorderGroup(film);
                }
                // The GPU resident drawer and skinning need a full player loop after
                // a cut. Rendering in the seek call would mix two different poses.
                yield return null;
                yield return null;
                CaptureCurrentCamera(film.Lens, SceneIds.NewYearSpecial, id, 768, 432);
                yield return null;
            }
            int voices = 0;
            IEnumerator Speak(int count,int first=0)
            {
                float start = Time.unscaledTime;
                for (int frame=0; frame<90; ++frame)
                {
                    yield return null;
                    speech.AdvanceTo(start);
                    int ready = 0;
                    for (int i=first; i<first+count; i++) if (film.Mouth(i).HasPhoneticTiming) ++ready;
                    if (ready == count)
                    {
                        voices += ready;
                        speech.AdvanceTo(start+.33f);
                        break;
                    }
                }
            }

            Assert.That(LocalizationService.Get("newspecial.serious"),Is.EqualTo("Ну, давайте как репетировали!"));
            Assert.That(LocalizationService.Get("newspecial.recording"),Is.EqualTo("А, мы уже пишем?"));
            Assert.That(LocalizationService.Get("newspecial.thanks"),Is.EqualTo("Сань, Юль, Поль, с Новым годом!"));
            Assert.That(LocalizationService.Get("newspecial.friends"),
                Is.EqualTo("Сейчас времена такие, что проще собраться вчетвером в одной игре."));
            Assert.That(NewYearScript.Roles[3],Is.EqualTo("newspecial.guest"));
            Assert.That(polya,Is.Not.Null);
            Transform Grip(string side)
            {
                var hand=CityPedestrianHandProps.FindSocket(polya,"hand."+side);
                var grip=CityPedestrianHandProps.FindSocket(hand,"ANCHOR_HandGripCentre."+side);
                Assert.That(grip,Is.Not.Null,side);
                return grip;
            }
            var leftGrip=Grip("L");
            var rightGrip=Grip("R");
            var record=film.Lens.transform.Find("Record").GetComponent<TextMeshPro>();
            var tape=film.transform.Find("Tape").GetComponent<AudioSource>();
            float openingDuration=film.Cut.Duration;
            Assert.That(film.GetComponent<Volume>().profile.TryGet(out DepthOfField focus),Is.True);
            Assert.That(tape.clip.length,Is.EqualTo(film.Cut.Duration).Within(.001f));
            Assert.That(tape.clip.length,Is.GreaterThan(12));
            Assert.That(Resources.Load<Shader>("Shaders/NewYearTape").isSupported,Is.True);
            const float av = NewYearTiming.NoSignal;
            film.Advance(1f,1f);
            Assert.That(NewYearTiming.Power(film.Cut.Seconds),Is.Zero);
            Assert.That(record.enabled,Is.False);
            yield return Still("opening");
            film.Advance(av+.07f,av-.93f);
            Assert.That(NewYearTiming.Power(film.Cut.Seconds),Is.Zero);
            film.Advance(av+.28f,.21f);
            Assert.That(NewYearTiming.Power(film.Cut.Seconds),Is.InRange(.2f,.4f));
            yield return Still("power");
            var handL=CityPedestrianHandProps.FindSocket(film.transform.Find(NewYearScript.Roles[1]),"hand.L");
            film.Advance(av+.56f,.28f);
            var startHand=handL.position;
            Assert.That(NewYearTiming.Power(film.Cut.Seconds),Is.EqualTo(1f).Within(.001f));
            Assert.That(focus.active,Is.EqualTo(GraphicsEffectsSettings.DepthOfFieldEnabled));
            if (focus.active) Assert.That(focus.focusDistance.value,Is.GreaterThan(1.6f));
            yield return Still("focus-far");
            film.Advance(av+1.07f,.51f);
            var nearHand=handL.position;
            Assert.That(nearHand.y-startHand.y,Is.GreaterThan(.035f));
            if (focus.active) Assert.That(focus.focusDistance.value,Is.LessThan(.43f));
            yield return Still("focus-near");
            film.Advance(NewYearTiming.Setup-.04f,.41f);
            Assert.That(nearHand.y-handL.position.y,Is.GreaterThan(.01f));
            if (focus.active) Assert.That(focus.focusDistance.value,Is.InRange(.52f,.60f));
            Assert.That(record.enabled,Is.False);
            yield return Still("focus-lock");
            film.Advance(NewYearTiming.RecordKey+.03f,.32f);
            Assert.That(focus.active,Is.False);
            Assert.That(record.enabled,Is.True);
            yield return Still("key");
            film.Advance(NewYearTiming.FirstWord-.12f,.36f);
            Assert.That(film.Mouth(1).HasLine,Is.False,"Let the latch settle before Sania speaks");
            yield return Still("camera");
            film.Advance(NewYearTiming.FirstWord+.03f,.15f);
            yield return Speak(1,1);
            Assert.That(film.Mouth(1).HasPhoneticTiming,Is.True);
            film.Advance(NewYearTiming.Setup+1.87f,.1f);
            yield return Still("rehearsal");
            film.Advance(NewYearTiming.Setup+3.46f,.1f);
            Assert.That(film.Line,Is.Zero);
            yield return Still("quartet");
            film.Advance(NewYearTiming.SlateAt,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Slate));
            yield return Speak(1,2);
            film.Advance(.25f,.1f);
            yield return Still("take");
            film.Advance(1.22f,.1f);
            yield return Still("bottle");
            const float release=NewYearTiming.PopTime-NewYearTiming.SlateAt;
            film.Advance(release-.03f,.1f);
            Transform cork=film.transform.Find("Cork"), bottle=film.transform.Find("Bottle");
            var foam=film.transform.Find("Champagne foam").GetComponent<ParticleSystem>();
            Assert.That(foam.gameObject.activeSelf,Is.False);
            Assert.That(Vector3.Distance(leftGrip.position,bottle.position),Is.LessThan(.001f));
            Assert.That(Vector3.Distance(cork.position,bottle.position+bottle.up*.217f),Is.LessThan(.001f));
            yield return Still("cork");
            float startY=cork.position.y;
            film.Advance(release+.16f,.19f);
            yield return Still("launch");
            film.Advance(release+.45f,.29f);
            float peak=cork.position.y;
            Assert.That(peak-startY,Is.InRange(.92f,1.08f));
            var inFrame=film.Lens.transform.InverseTransformPoint(cork.position);
            float halfHeight=inFrame.z*Mathf.Tan(film.Lens.fieldOfView*Mathf.Deg2Rad*.5f);
            Assert.That(Mathf.Abs(inFrame.y),Is.LessThan(halfHeight*.95f));
            Assert.That(Mathf.Abs(inFrame.x),Is.LessThan(halfHeight*1.30f));
            var bubbles=new ParticleSystem.Particle[200];
            Assert.That(foam.GetParticles(bubbles),Is.GreaterThan(35));
            Assert.That(Vector3.Distance(bubbles[0].position,bottle.position+bottle.up*.217f),Is.LessThan(.001f));
            yield return Still("champagne");
            film.Advance(release+.78f,.33f);
            Assert.That(cork.position.y,Is.LessThan(peak-.35f));
            yield return Still("falling-cork");
            speech.AdvanceTo(Time.unscaledTime+2.5f);
            film.Advance(release+1.85f,.10f);
            Assert.That(foam.gameObject.activeSelf || cork.gameObject.activeSelf,Is.False);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Slate));
            Assert.That(film.Mouth(0).HasLine,Is.False);
            yield return Still("after-pop");
            film.Advance(release+2.58f,.10f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Slate));
            yield return Still("shrug");
            film.Advance(NewYearTiming.RecordingAt-NewYearTiming.SlateAt+.001f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Recording));
            yield return Speak(1);
            film.Advance(1.2f,.1f);
            var faceBlock=new MaterialPropertyBlock();
            hostRig.FaceAtlas.Renderer.GetPropertyBlock(faceBlock);
            Assert.That(faceBlock.GetTexture("_BaseMap"),Is.SameAs(heroSpeech));
            yield return Still("recording");
            speech.AdvanceTo(Time.unscaledTime+2.6f);
            float takeEnd=openingDuration-NewYearTiming.RecordingAt;
            float launch=takeEnd-NewYearTiming.Star;
            film.Advance(launch-1.4f,.1f);
            var wipe=film.Lens.transform.Find("TransitionStar");
            Assert.That(wipe.gameObject.activeInHierarchy,Is.False);
            var kiss=NewYearBlocking.For(film.Cut,1,film.Line,launch-1.4f,takeEnd);
            Assert.That(kiss.Point,Is.Zero);
            Assert.That(kiss.Kiss,Is.Zero);
            yield return Still("host");
            film.Advance(launch-.28f,.1f);
            Assert.That(wipe.gameObject.activeInHierarchy,Is.False);
            yield return Still("kiss");
            film.Advance(launch+.1f,.1f);
            film.Advance(launch+.73f,.1f);
            Assert.That(film.Scene,Is.EqualTo(Act.Opening));
            Assert.That(record.enabled,Is.True,"Only the star can mask the recording");
            yield return Still("star-in");
            film.Advance(takeEnd-.04f,.1f);
            yield return Still("star-cover");
            film.Advance(takeEnd+.02f,.1f);
            Assert.That(film.Scene,Is.EqualTo(Act.Title));
            Assert.That(record.enabled || tape.isPlaying || cork.gameObject.activeSelf ||
                foam.gameObject.activeSelf,Is.False);
            var lights=film.transform.Find("Village/Table/Candlelight");
            Assert.That(lights.gameObject.activeInHierarchy,Is.True,"Table must enter with the village");
            Assert.That(bottle.gameObject.activeInHierarchy,Is.True);
            var seat=film.transform.Find("Stool");
            Assert.That(seat.gameObject.activeInHierarchy,Is.True);
            var sticks=film.transform.Find("Sparklers");
            Assert.That(sticks.gameObject.activeInHierarchy,Is.True);
            Assert.That(sticks.childCount,Is.EqualTo(7));
            Assert.That(sticks.GetComponent<ParticleSystem>().particleCount,Is.GreaterThan(7));
            Assert.That(wipe.gameObject.activeInHierarchy,Is.True);
            yield return Still("star-full");
            film.Advance(.36f,.1f);
            yield return Still("star-out");
            film.Advance(NewYearTiming.TitleReveal+.03f,1);
            Assert.That(wipe.gameObject.activeInHierarchy,Is.False);
            yield return Still("title");
            film.Advance(3.65f,.11f);
            VerifyPolyaAtTable(film);
            yield return Still("table-entry");
            film.Advance(4.21f,.1f);
            Assert.That(film.Scene,Is.EqualTo(Act.Friends));
            yield return Speak(1);
            VerifyPolyaAtTable(film);
            yield return Still("friends");
            var flames=lights.GetComponent<ParticleSystem>();
            var sparks=new ParticleSystem.Particle[72];
            Assert.That(flames.GetParticles(sparks),Is.InRange(66,72));
            var tip=sparks[10].position;
            var glow=lights.GetComponentInChildren<Light>();
            float warmth=glow.intensity;
            var angles=new Quaternion[sticks.childCount];
            for(int i=0;i<angles.Length;i++) angles[i]=sticks.GetChild(i).rotation;
            film.Advance(.31f,.31f);
            float fast=0, slow=180;
            for(int i=0;i<angles.Length;i++)
            {
                float delta=Quaternion.Angle(angles[i],sticks.GetChild(i).rotation);
                fast=Mathf.Max(fast,delta);
                slow=Mathf.Min(slow,delta);
            }
            Assert.That(fast-slow,Is.GreaterThan(1f),"Different guests must wave out of phase");
            Assert.That(flames.GetParticles(sparks),Is.InRange(66,72));
            Assert.That(Vector3.Distance(tip,sparks[10].position),Is.GreaterThan(.0001f));
            Assert.That(glow.intensity,Is.Not.EqualTo(warmth));
            yield return Still("candles");
            film.Advance(1.35f,.1f);
            VerifyPolyaAtTable(film);
            var shoulder=CityPedestrianHandProps.FindSocket(polya,"upper_arm.R");
            Assert.That(rightGrip.position.y,Is.GreaterThan(shoulder.position.y+.12f),"Polya waves to the camera");
            var kittyHead=CityPedestrianHandProps.FindSocket(cat,"Head");
            var tail=CityPedestrianHandProps.FindSocket(cat,"Tail");
            var hello=kittyHead.localRotation;
            var flick=tail.localRotation;
            yield return Still("polya-wave");
            film.Advance(3.52f,.1f);
            Assert.That(film.Line,Is.Zero);
            VerifyPolyaAtTable(film);
            Assert.That(Quaternion.Angle(hello,kittyHead.localRotation), Is.GreaterThan(1));
            Assert.That(Quaternion.Angle(flick,tail.localRotation), Is.GreaterThan(.1f));
            Assert.That(film.PetGap,Is.LessThan(.05f),"Polya strokes the cat's cheek");
            yield return Still("acknowledge");
            // Bracket both cuts using the new recorded takes and their pauses.
            const float greeting=2.62463f+1.41f, together=4.14857f+1.62f;
            film.Advance(greeting-.01f,.1f);
            Assert.That(film.Line,Is.Zero);
            film.Advance(greeting+.01f,.02f);
            Assert.That(film.Line,Is.EqualTo(1));
            yield return Speak(1);
            film.Advance(1.23f,.1f);
            yield return Still("together");
            film.Advance(2.54f,.1f);
            VerifyPolyaAtTable(film);
            yield return Still("glance");
            film.Advance(5.07f,.1f);
            Assert.That(film.Line,Is.EqualTo(1));
            VerifyPolyaAtTable(film);
            yield return Still("answer");
            film.Advance(together-.01f,.1f);
            Assert.That(film.Line,Is.EqualTo(1));
            film.Advance(together+.01f,.02f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Wishes));
            yield return Speak(1);
            film.Advance(2.37f,.1f);
            VerifyPolyaAtTable(film);
            yield return Still("polya-yulia");
            film.Advance(4.08f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Wishes));
            yield return Still("wishes");
            film.Advance(4.15f,.07f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Question));
            Assert.That(film.Mouth(0).HasLine,Is.True,"Let the end of the toast play under Yulia's interruption.");
            yield return Speak(1,2);
            Assert.That(speech.HeldSubtitle,Is.EqualTo("А когда игру-то доделаешь?"));
            film.Advance(.54f,.1f);
            yield return Still("year");
            Assert.That(speech.LastRenderedText,Is.EqualTo(speech.HeldSubtitle));
            float wide = film.Lens.fieldOfView;
            film.Advance(1.26f,.1f);
            Assert.That(film.Lens.fieldOfView,Is.LessThan(wide-8f));
            yield return Still("zoom");
            film.Advance(1.56f,.1f);
            yield return Still("raising");
            film.Advance(2.36f,.1f);
            yield return Still("look");
            VerifyClutch(film);
            film.Advance(3.35f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Question));
            Assert.That(speech.HeldSubtitle,Is.Null);
            VerifyClutch(film);
            yield return Still("silent-look");
            film.Advance(3.76f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Call));
            yield return Speak(1);
            film.Advance(.4f,.1f);
            yield return Still("sanya");
            VerifyClutch(film);
            film.Advance(1.26f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Call));
            yield return Still("cue");
            film.Advance(2.09f,.1f);
            yield return Still("stand");
            film.Advance(2.24f,.1f);
            Assert.That(film.Line,Is.EqualTo(NewYearScript.Music));
            yield return Speak(1,1);
            film.Advance(.74f,.1f);
            yield return Still("music");
            film.Advance(.74f+film.Cut.Duration-film.Cut.Seconds+.01f,.1f);
            Assert.That(film.Scene, Is.EqualTo(Act.Dance));
            Assert.That(lights.gameObject.activeInHierarchy,Is.False);
            Assert.That(sticks.gameObject.activeInHierarchy,Is.False);
            Assert.That(cat.gameObject.activeInHierarchy,Is.True);
            Assert.That(Vector3.Distance(cat.position,polya.position),Is.GreaterThan(.8f));
            Assert.That(film.SongLength, Is.GreaterThan(230));
            VerifyMusicEdits(film.SongLength);
            var edits = new System.Collections.Generic.HashSet<NewYearShot>();
            float sipGap = float.PositiveInfinity;
            bool flowing = false;
            float AtBeat(float b) => NewYearCut.Pickup+b*NewYearCut.Step;
            foreach (var (label,offset) in new (string,float)[]
            {
                ("first",2.56f),
                ("exchange",AtBeat(13)),
                ("television",9f),
                ("cut-in",9.84f),
                ("eager",19f),
                ("foreman",20.49f),
                ("join",AtBeat(53)),
                ("backstep",26.91f),
                ("centre",28.12f),
                ("director",31.66f),
                ("solo",35.97f),
                ("windmill",AtBeat(86.1f)),
                ("running",AtBeat(89.5f)),
                ("disco",40.02f),
                ("star",44.24f),
                ("cross",48.86f),
                ("return",51.65f),
                ("bow",53.63f),
                ("curtain",56.4f),
                ("snow",62.31f),
                ("match",63.58f),
                ("village",64.98f),
                ("line",71.32f),
                ("boots",71.92f),
                ("spin",82.61f),
                ("graver",85.2f),
                ("window",88.7f),
                ("star-jump",AtBeat(211)),
                ("workshop-wide",93.66f),
                ("artist",94.2f),
                ("workshop-turn",97.12f),
                ("pop",AtBeat(225.65f)),
                ("nudge",NewYearWorkshop.Bump+.08f),
                ("falling-wine",NewYearWorkshop.Impact-.13f),
                ("shards",NewYearWorkshop.Impact+.20f),
                ("offer",104.23f),
                ("sip",108f),
                ("carrot",110.13f),
                ("clockwork",AtBeat(260.6f)),
                ("stomp",115.42f),
                ("heel",AtBeat(270.4f)),
                ("glide",AtBeat(272.5f)),
                ("battle",122.03f),
                ("referee",123.37f),
                ("challenger",125.54f),
                ("low",AtBeat(288.4f)),
                ("hero",127.34f),
                ("duet",AtBeat(295)),
                ("break",AtBeat(300.5f)),
                ("reach",133.56f),
                ("palm",133.76f),
                ("hand",133.94f),
                ("judge",135.13f),
                ("bump",140.12f),
                ("floor",142.14f),
                ("rescue",145.64f),
                ("couple",150.34f),
                ("climb",153.46f),
                ("swap",156.11f),
                ("pass",157.32f),
                ("lurch",159.21f),
                ("sway",160.25f),
                ("brace",161.39f),
                ("tip",NewYearCableway.Release),
                ("tumble",162.29f),
                ("drop",162.67f),
                ("powder",163.18f),
                ("hat",163.66f),
                ("safe",164.51f),
                ("dockers",165.04f),
                ("door",168.26f),
                ("guest",168.73f),
                ("zip-start",169.76f),
                ("zip-end",170.38f),
                ("caught",171.14f),
                ("selfie",172.32f),
                ("cat-step",177.52f),
                ("bartender",178.29f),
                ("photo",181.35f),
                ("company",185.23f),
                ("unison",AtBeat(433)),
                ("ring",196.08f),
                ("overhead",197.84f),
                ("chorus",205.19f),
                ("ball",209.77f),
                ("fruit",211.14f),
                ("pour",216.74f),
                ("invite",226.3f),
                ("approach",233.95f),
            })
            {
                film.Advance(offset,.1f);
                edits.Add(film.Cut.Shot);
                if(label=="sip") sipGap=film.LipGap(3);
                if(label=="carrot")
                {
                    var carrot=film.transform.Find("Carrot");
                    Assert.That(carrot.gameObject.activeInHierarchy,Is.True);
                    Assert.That(Vector3.Distance(rightGrip.position,carrot.position),Is.LessThan(.001f));
                }
                if(label=="heel") VerifyGlide(film);
                if(label=="pour") flowing=film.Pouring;
                if (label=="door" || label=="caught")
                {
                    var door=CityPedestrianHandProps.FindSocket(film.transform.Find("Bar"),BarInteriorWorldBuilder.WashroomDoorName);
                    Assert.That(door.gameObject.activeInHierarchy,Is.True);
                    float threshold=hostActor.position.z-door.position.z;
                    float angle=Quaternion.Angle(door.localRotation,Quaternion.identity);
                    Assert.That(label=="door" ? threshold>0 && angle>70 : threshold<0 && angle<1,Is.True,label);
                }
                if (label is "zip-start" or "zip-end")
                {
                    var waist=CityPedestrianHandProps.FindSocket(hostActor,"pelvis");
                    Assert.That(tab.position.y-waist.position.y,
                        Is.EqualTo(label=="zip-start" ? -.031f : .052f).Within(.001f),label);
                    Assert.That(film.Lens.WorldToViewportPoint(tab.position).y,Is.InRange(.05f,.95f),label);
                }
                if (label is "cat-step" or "bartender")
                {
                    var barman=film.transform.Find("Огонёк "+DefaultNpcPopulation.BarBartender);
                    var hat=barCat.Find("Body/Head/HatHero");
                    Assert.That(hat.gameObject.activeInHierarchy,Is.True);
                    var point=film.Lens.WorldToViewportPoint(hat.position);
                    Assert.That(point.x,Is.InRange(.05f,.95f),label);
                    Assert.That(point.y,Is.InRange(.05f,.95f),label);
                    foreach (var side in new[]{"L","R"})
                    {
                        var limb=barCat.Find("Body/Shoulder"+side);
                        var upper=CityPedestrianHandProps.FindSocket(barman,"upper_arm."+side);
                        var lower=CityPedestrianHandProps.FindSocket(barman,"forearm."+side);
                        Assert.That(Vector3.Angle(limb.Find("Elbow"+side).position-limb.position,
                            lower.position-upper.position),Is.LessThan(1),label);
                    }
                }
                yield return Still(label);
                if (label=="hand") VerifyLensClearance(film);
                if (label is "join" or "backstep" or "centre" or "solo" or "curtain" or "match")
                    VerifyStageLights(film);
                if (film.Cut.Shot is NewYearShot.Director or NewYearShot.Spotlight or NewYearShot.Bow)
                    VerifySolo(film);
                if (label=="graver") VerifyWorkshop(film);
                if (film.Cut.Set==NewYearSet.Workshop) VerifyWorkshopWine(film,label);
                if (label=="swap")
                {
                    for(int i=0;i<4;++i)
                    {
                        var rider=film.transform.Find(NewYearScript.Roles[i]);
                        Assert.That(rider.gameObject.activeInHierarchy,Is.True);
                        var head=CityPedestrianHandProps.FindSocket(rider,"head");
                        Assert.That(film.Lens.WorldToViewportPoint(head.position).x,Is.InRange(.04f,.96f));
                    }
                }
                if (label=="tip" || label=="tumble" || label=="drop" || label=="safe")
                {
                    var head=CityPedestrianHandProps.FindSocket(film.transform.Find(NewYearScript.Roles[3]),"head");
                    var point=film.Lens.WorldToViewportPoint(head.position);
                    Assert.That(point.z,Is.Positive,label);
                    Assert.That(point.x,Is.InRange(.04f,.96f),label);
                    Assert.That(point.y,Is.InRange(.04f,.96f),label);
                    if (label=="safe") Assert.That(head.position.y-NewYearCableway.Snow,Is.InRange(.1f,.85f));
                }
            }
            Assert.That(lights.gameObject.activeInHierarchy,Is.True);
            Assert.That(flames.particleCount,Is.GreaterThanOrEqualTo(66));
            VerifyCameraMoves(film.Lens,film.SongLength,openingDuration);
            film.Next();
            Assert.That(film.Scene, Is.EqualTo(Act.Toast));
            Assert.That(sticks.gameObject.activeInHierarchy,Is.True);
            Assert.That(sticks.GetComponent<ParticleSystem>().particleCount,Is.GreaterThan(7));
            yield return Still("toast");
            film.Next();
            yield return Speak(4);
            Assert.That(film.Mouth(3).HasPhoneticTiming,Is.True,"Polya joins the chorus");
            film.Advance(.17f,.17f);
            var rims = new Vector3[4];
            var hats = new[] { "HatHero", "HatKeeper", "HatArtist", "HatForeman" };
            for (int i=0;i<4;i++)
            {
                Transform actor = film.transform.Find(NewYearScript.Roles[i]);
                Transform head = CityPedestrianHandProps.FindSocket(actor, "head");
                Transform hand = CityPedestrianHandProps.FindSocket(actor, i is 0 or 3 ? "hand.L" : "hand.R");
                Assert.That(head.Find(hats[i]), Is.Not.Null, hats[i]);
                Transform glass = CityPedestrianHandProps.FindSocket(hand, "Glass");
                Assert.That(glass, Is.Not.Null, actor.name);
                if (i==3) Assert.That(glass.parent, Is.EqualTo(leftGrip));
                Assert.That(glass.localPosition, Is.EqualTo(Vector3.zero), actor.name);
                rims[i] = film.Rim(i);
            }
            yield return Still("clink");
            Assert.That(speech.LastRenderedText,Is.EqualTo(LocalizationService.Get("newspecial.cheer")));
            VerifyMidnight(film);
            film.Advance(3.04f,.1f);
            var gaps=new float[4];
            for (int i=0; i<4; ++i) gaps[i]=film.LipGap(i);
            yield return Still("drink");
            film.Advance(6.93f,.1f);
            yield return Still("rocket");
            film.Advance(8.7f,.1f);
            yield return Still("fireworks");
            film.Advance(10.74f,.1f);
            yield return Still("ruby");
            var title = film.Lens.transform.Find("Title").GetComponent<TextMeshPro>();
            var first = title.textInfo.meshInfo[0].colors32[0];
            film.Advance(12.78f,.1f);
            yield return Still("dedication");
            Assert.That(title.text, Is.EqualTo("Счастливого Нового года!"));
            Assert.That(title.textInfo.meshInfo[0].colors32[0], Is.Not.EqualTo(first),
                "Letters should catch the colour of the shells.");
            var bounds = title.GetComponent<MeshRenderer>().bounds;
            Assert.That(film.Lens.WorldToViewportPoint(bounds.min).y, Is.GreaterThan(.72f));
            Assert.That(film.Lens.WorldToViewportPoint(bounds.max).y, Is.LessThan(.98f));
            Assert.That(film.Lens.transform.Find("Dedication").GetComponent<TextMeshPro>().text, Is.Empty);
            film.Next();
            while (SceneTransitionService.IsTransitioning) yield return null;
            Assert.That(Object.FindAnyObjectByType<StartMenuRoot>(), Is.Not.Null);
            Assert.That(!film, Is.True);
            Assert.That(edits.Count,Is.EqualTo(System.Enum.GetValues(typeof(NewYearShot)).Length-4));
            Assert.That(flowing, Is.True, "Champagne must flow into the glass");
            Assert.That(sipGap, Is.LessThan(.015f), "Polya must drink from the rim");
            Assert.That(gaps, Is.All.LessThan(.015f), "All four toast glasses touch the lips");
            Assert.That(voices, Is.EqualTo(13), "Opening, greeting and chorus takes must reach PCM presentation.");
            for (int i=0;i<4;i++)
            {
                var expected = new Vector3(i==0 || i==3 ? -.046f : .046f, 1.395f, i<2 ? .046f : -.046f);
                Assert.That(Vector3.Distance(rims[i], expected), Is.LessThan(.005f), $"Glass {i}: {rims[i]:F4}");
            }
        }

        private static void VerifyGuestDrinks(NewYearSpecialRoot film,string id)
        {
            int count=0;
            foreach (var vessel in film.GetComponentsInChildren<BarDrinkVesselView>())
            {
                var hand=vessel.GetComponentInParent<NpcHandPose>();
                if (!hand || !hand.name.StartsWith("Огонёк ",System.StringComparison.Ordinal)) continue;
                ++count;
                bool left=hand.LeftGripWeight==1;
                if (hand.name=="Огонёк "+DefaultNpcPopulation.TheaterGuest(1))
                    Assert.That(vessel.Kind,Is.EqualTo(BarDrinkVesselKind.ShotGlass),id);
                Assert.That(vessel.FillProgress,Is.EqualTo(1f),id);
                Assert.That(left ? hand.RightGripWeight : hand.LeftGripWeight,Is.Zero,id);
                Assert.That(left ? hand.LeftGripWeight : hand.RightGripWeight,Is.EqualTo(1),id);
                Assert.That(hand.GetGripKind(left),Is.EqualTo(NpcHandPose.GripKindForVessel(vessel.Kind)),id);
                Assert.That(Vector3.Distance(vessel.GripWorldPosition,hand.AnatomicalCylinderCentre(left)),
                    Is.LessThan(.001f),id);
                Assert.That(Vector3.Angle(vessel.OpeningDirection,Vector3.up),Is.LessThan(.1f),id);
            }
            Assert.That(count,Is.EqualTo(film.Cut.Set==NewYearSet.Bar ? 7 : 0),id);
        }

        private static void VerifyMidnight(NewYearSpecialRoot film)
        {
            var dial=film.transform.Find("Village/ChaletB/GableClock");
            var hour=dial.Find("HourHandPivot");
            var minute=dial.Find("MinuteHandPivot");
            var second=dial.Find("SecondHandPivot");
            var flash=film.transform.Find("Village/Snow and fireworks/Light from the shells").GetComponent<Light>();
            Assert.That(dial.GetComponent<AudioSource>().clip.name,Is.EqualTo("MidnightBell"));
            film.Advance(NewYearSky.Midnight-.25f,.1f);
            Assert.That(flash.enabled,Is.False);
            foreach (var hand in new[]{minute,second})
                Assert.That(hand.localEulerAngles.z,Is.EqualTo(6).Within(.001f));
            film.Advance(NewYearSky.Midnight,.1f);
            Assert.That(flash.enabled,Is.True);
            foreach (var hand in new[]{hour,minute,second})
                Assert.That(Vector3.Angle(hand.up,dial.up),Is.LessThan(.1f));
            foreach (var side in new[]{Vector3.up,Vector3.down,Vector3.left,Vector3.right})
            {
                var point=film.Lens.WorldToViewportPoint(dial.TransformPoint(side*.954f));
                Assert.That(point.z,Is.Positive);
                Assert.That(point.x,Is.InRange(.015f,.5f));
                Assert.That(point.y,Is.InRange(.5f,.985f));
            }
            film.Advance(NewYearSky.Midnight+1,.1f);
            Assert.That(second.localEulerAngles.z,Is.EqualTo(354).Within(.001f));
            Assert.That(minute.localEulerAngles.z,Is.EqualTo(0).Within(.001f));
        }

        // Sweep the authored camera paths without advancing the music or
        // simulating performers. Allow intentional cuts between distinct shots.
        private static void VerifyCameraMoves(Camera lens,float length,float openingDuration)
        {
            var director=new NewYearDirector(lens);
            NewYearShot? previous=null;
            float travel=0, turn=0, zoom=0;
            void Check(NewYearCut cut)
            {
                var pose=lens.transform;
                var eye=pose.position;
                var rotation=pose.rotation;
                float fov=lens.fieldOfView;
                director.Shoot(cut,0,cut.Seconds,cut.Duration,-1);
                bool continuous=cut.Shot==previous ||
                    cut.Shot is NewYearShot.Spotlight or NewYearShot.Bow or NewYearShot.Shuffle or NewYearShot.Sway or NewYearShot.Circle or
                        NewYearShot.Chorus or NewYearShot.Floor or NewYearShot.Rescue;
                if (continuous)
                {
                    if (cut.Shot==NewYearShot.Spotlight)
                        Assert.That(Vector3.Distance(eye,pose.position),Is.LessThan(.006f),"Solo camera drift");
                    travel=Mathf.Max(travel,Vector3.Distance(eye,pose.position));
                    turn=Mathf.Max(turn,Quaternion.Angle(rotation,pose.rotation));
                    zoom=Mathf.Max(zoom,Mathf.Abs(fov-lens.fieldOfView));
                }
                previous=cut.Shot;
            }
            for(int f=0;f<openingDuration*60;++f)
                Check(new NewYearCut(NewYearShot.Take,NewYearSet.Stage,f/60f,openingDuration));
            for(int f=0;f<length*60;++f) Check(NewYearCut.Music(f/60f,length));
            Assert.That(travel,Is.LessThan(.12f),"Position jump inside a take");
            Assert.That(turn,Is.LessThan(3f),"Rotation jump inside a take");
            Assert.That(zoom,Is.LessThan(1.35f),"Lens jump inside a take");
        }

        private static void VerifyMusicEdits(float length)
        {
            NewYearCut Beat(float b) => NewYearCut.Music(NewYearCut.Pickup+b*NewYearCut.Step,length);
            Assert.That(Beat(141).Set,Is.EqualTo(NewYearSet.Quay));
            Assert.That(Beat(145).Set,Is.EqualTo(NewYearSet.Stage));
            Assert.That(Beat(149).Set,Is.EqualTo(NewYearSet.Village));
            Assert.That(Beat(151).Set,Is.EqualTo(NewYearSet.Village));
            var before=NewYearBlocking.For(Beat(141.999f),1,0,0,0);
            var after=NewYearBlocking.For(Beat(142.001f),1,0,0,0);
            Assert.That(after.At,Is.EqualTo(before.At));
            Assert.That(after.Beat-before.Beat,Is.EqualTo(.002f).Within(.0001f));
            Assert.That(Beat(265.75f).Song,Is.LessThan(Beat(265.25f).Song));
            Assert.That(Beat(268).Beat,Is.EqualTo(268).Within(.0001f));
            var grip=Vector3.up*3.3f;
            for(int b=339;b<378;b++)
            {
                var cut=Beat(b);
                var a=NewYearCableway.Ride(cut.Song,true,grip);
                var other=NewYearCableway.Ride(cut.Song,false,grip);
                Assert.That(a.x-other.x,Is.EqualTo(2.8f).Within(.001f));
                Assert.That(a.y,Is.EqualTo(3.3f).Within(.001f));
                Assert.That(other.y,Is.EqualTo(a.y).Within(.001f));
                Assert.That(a.z>other.z,Is.EqualTo(cut.Song<NewYearCableway.Meet));
            }

            NewYearBlocking Mark(float b,int id) => NewYearBlocking.For(Beat(b),id,0,0,0);
            foreach(float change in new[]{84,88,96,104})
                Assert.That(Mark(change+.5f,1).FromWeight,Is.InRange(.01f,.90f));
            Assert.That(Mark(86.1f,1).Energy,Is.EqualTo(1));
            foreach(float edge in new[]{35.05f,52.45f})
                foreach(float offset in new[]{-.01f,.01f})
                    Assert.That(NewYearBlocking.For(NewYearCut.Music(edge+offset,length),1,0,0,0).Energy,
                        Is.LessThan(.01f));
            Assert.That(Mark(6,3).Energy,Is.GreaterThan(.7f));
            Assert.That(Mark(13,0).Gaze,Is.LessThan(-30));
            Assert.That(Mark(13,1).Gaze,Is.GreaterThan(30));
            Assert.That(Mark(19,1).Gaze,Is.LessThan(-30));
            Assert.That(Mark(19,2).Gaze,Is.GreaterThan(30));
            for(int i=0;i<3;++i)
            {
                float join=16+4*i;
                Assert.That(Mark(join, i).Energy, Is.Zero);
                Assert.That(Mark(join+5,i).Energy, Is.InRange(.2f,.3f));
                Assert.That(Mark(53,i).Energy, Is.GreaterThan(.85f));
            }
            var seen=new System.Collections.Generic.HashSet<NewYearStep>();
            for(int b=0;b<482;++b)
                for(int i=0;i<4;++i)
                {
                    var actor=Mark(b+.75f,i);
                    if (!actor.Hidden && actor.Energy>.2f) seen.Add(actor.Step);
                    if (actor.Step==NewYearStep.Automaton)
                    {
                        Assert.That(i,Is.EqualTo(3));
                        Assert.That(b,Is.InRange(258,262));
                    }
                }
            foreach(NewYearStep step in System.Enum.GetValues(typeof(NewYearStep)))
                if (step!=NewYearStep.Still) Assert.That(seen.Contains(step),Is.True,step.ToString());
            Assert.That(Mark(279,1).Step,Is.EqualTo(NewYearStep.ShoulderRoll));
            Assert.That(Mark(279,0).Step,Is.EqualTo(NewYearStep.Slouch));
            Assert.That(Mark(286.25f,0).FromWeight,Is.EqualTo(.5f).Within(.001f));
            Assert.That(Mark(288,0).Step,Is.EqualTo(NewYearStep.LowRock));
            foreach (float b in new[]{294.5f,425.5f,433.5f,476.5f})
            {
                var leader=Mark(b,0);
                for(int i=1;i<(b<300 ? 2 : 4);++i)
                {
                    var partner=Mark(b,i);
                    Assert.That(partner.Hidden,Is.False);
                    Assert.That(partner.Step,Is.EqualTo(leader.Step));
                    Assert.That(partner.Beat,Is.EqualTo(leader.Beat));
                    Assert.That(partner.Energy,Is.EqualTo(1));
                }
            }
        }

        private static void VerifyGlide(NewYearSpecialRoot film)
        {
            var actor=film.transform.Find(NewYearScript.Roles[3]);
            var left=CityPedestrianHandProps.FindSocket(actor,"foot.L");
            var right=CityPedestrianHandProps.FindSocket(actor,"foot.R");
            for(int i=0;i<2;++i)
            {
                Transform pivot=i==0 ? left : right, sliding=i==0 ? right : left;
                film.Advance(NewYearCut.Pickup+(270.25f+i)*NewYearCut.Step,0);
                var fixedAt=pivot.position;
                var start=sliding.position;
                film.Advance(NewYearCut.Pickup+(270.75f+i)*NewYearCut.Step,0);
                Assert.That(Vector3.Distance(pivot.position,fixedAt),Is.LessThan(.025f));
                Assert.That(Vector3.Dot(start-sliding.position,actor.forward),Is.GreaterThan(.16f));
            }
            film.Advance(NewYearCut.Pickup+270.4f*NewYearCut.Step,0);
        }

        private static void VerifyClutch(NewYearSpecialRoot film)
        {
            var actor = film.transform.Find(NewYearScript.Roles[0]);
            var hat = CityPedestrianHandProps.FindSocket(actor, "HatHero");
            var pose = actor.GetComponentInChildren<NpcHandPose>();
            foreach (var hand in pose.Hands)
            {
                var frame = pose.GetAnatomicalFrame(hand.IsLeft);
                var centre = hand.Hand.position + hand.Hand.rotation * frame.PalmCentreInHand;
                var normal = pose.AnatomicalPalmNormal(hand.IsLeft);
                var contact = centre + normal * pose.PalmThickness(hand.IsLeft);
                var local = hat.InverseTransformPoint(contact);
                Assert.That(local.x*(hand.IsLeft ? -1 : 1),Is.InRange(.10f,.13f));
                Assert.That(Mathf.Abs(local.y),Is.LessThan(.02f));
                Assert.That(local.z,Is.InRange(.05f,.09f));
                Assert.That(film.Lens.WorldToViewportPoint(centre).x,Is.InRange(.06f,.94f));
            }
        }

        private static void VerifyStageLights(NewYearSpecialRoot film)
        {
            float focus=film.Cut.SoloLight;
            if (film.Cut.Shot==NewYearShot.Early && film.Cut.Song>26)
                Assert.That(focus,Is.InRange(.25f,.75f));
            else if (film.Cut.Shot is NewYearShot.Director or NewYearShot.Spotlight)
                Assert.That(focus,Is.EqualTo(1));
            else Assert.That(focus,Is.LessThan(.1f));
            int beams=0;
            foreach(var lamp in film.GetComponentsInChildren<Light>())
            {
                if(lamp.type!=LightType.Spot) continue;
                ++beams;
                float angle=Vector3.Angle(lamp.transform.forward,
                    film.transform.Find(NewYearScript.Roles[1]).position+Vector3.up-lamp.transform.position);
                Assert.That(angle,Is.LessThan(lamp.innerSpotAngle*.5f));
                if (focus==1) Assert.That(lamp.spotAngle,Is.LessThan(42));
                if (focus<.1f) Assert.That(lamp.spotAngle,Is.GreaterThan(90));
            }
            Assert.That(beams,Is.EqualTo(2));
        }

        private static void VerifyPolyaAtTable(NewYearSpecialRoot film)
        {
            var yulia=film.transform.Find(NewYearScript.Roles[2]);
            var polya=film.transform.Find(NewYearScript.Roles[3]);
            Assert.That(yulia.gameObject.activeInHierarchy,Is.True);
            // Everyone sits behind a plate along the long side of the same table.
            float previousSeat=0;
            for (int place=0;place<4;++place)
            {
                int actor = place<2 ? 1-place : place;
                var seat = film.transform.Find(NewYearScript.Roles[actor]).position;
                Assert.That(seat.x,Is.EqualTo(-1.26f+.842f*place).Within(.03f));
                Assert.That(seat.z,Is.EqualTo(-.27f).Within(.01f));
                if (place>0) Assert.That(seat.x-previousSeat,Is.EqualTo(.84f).Within(.001f));
                previousSeat=seat.x;
            }
            Assert.That(polya.position.x-yulia.position.x,Is.EqualTo(.84f).Within(.02f));
            var body=CityPedestrianHandProps.FindSocket(polya,"PolyaBody");
            Assert.That(body,Is.Not.Null);
            var skin=body.GetComponent<SkinnedMeshRenderer>();
            Assert.That(skin,Is.Not.Null);
            Assert.That(skin.sharedMesh,Is.Not.Null);
            Assert.That(skin.gameObject.activeInHierarchy && skin.enabled && !skin.forceRenderingOff,Is.True);
            var pelvis=CityPedestrianHandProps.FindSocket(polya,"pelvis");
            Assert.That(pelvis.position.y-polya.position.y,Is.InRange(.39f,.60f));
            int seats=0;
            bool seated=false;
            foreach (Transform seat in film.transform)
            {
                if (seat.name!="Stool" || !seat.gameObject.activeInHierarchy) continue;
                ++seats;
                if (Vector3.Distance(seat.position,polya.position)<.05f) seated=true;
            }
            Assert.That(seats,Is.EqualTo(4));
            Assert.That(seated,Is.True,"Polya needs a stool next to Yulia");
            var head=CityPedestrianHandProps.FindSocket(polya,"head");
            void InFrame(Vector3 point,float width,float height,string subject)
            {
                var p=film.Lens.transform.InverseTransformPoint(point);
                float h=p.z*Mathf.Tan(.5f*film.Lens.fieldOfView*Mathf.Deg2Rad);
                Assert.That(Mathf.Abs(p.x)+width,Is.LessThan(h*16/9),subject);
                Assert.That(Mathf.Abs(p.y)+height,Is.LessThan(h),subject);
            }
            InFrame(head.position,.10f,.16f,"Polya");
            InFrame(CityPedestrianHandProps.FindSocket(yulia,"head").position,.10f,.16f,"Yulia");
            if (film.Cut.Shot!=NewYearShot.Speech) return;
            var cat=film.transform.Find("Фауст");
            var face=CityPedestrianHandProps.FindSocket(cat,"Head");
            Assert.That(face,Is.Not.Null);
            Assert.That(face.gameObject.activeInHierarchy,Is.True);
            Assert.That(cat.InverseTransformPoint(face.position).y,Is.InRange(.205f,.225f),
                "The neck must stay above the torso after FBX axis conversion");
            InFrame(face.position+Vector3.up*.045f,.08f,.08f,"Фауст");
        }

        private static void VerifyCamcorderGroup(NewYearSpecialRoot film)
        {
            var lens=film.Lens;
            float tan=Mathf.Tan(lens.fieldOfView*Mathf.Deg2Rad*.5f);
            foreach (string role in NewYearScript.Roles)
            {
                var actor=film.transform.Find(role);
                Assert.That(actor.gameObject.activeInHierarchy,Is.True,role);
                var head=CityPedestrianHandProps.FindSocket(actor,"head");
                var p=lens.transform.InverseTransformPoint(head.position);
                float h=tan*p.z;
                Assert.That(Mathf.Abs(p.x)+.14f,Is.LessThan(h*4/3),role);
                Assert.That(Mathf.Abs(p.y)+.28f,Is.LessThan(h),role);
                Assert.That(h,Is.LessThan(1.2f),"Keep the four faces close in 4:3");
            }
        }

        private static void VerifySolo(NewYearSpecialRoot film)
        {
            var camera = film.Lens;
            Assert.That(film.GuestCount, Is.GreaterThanOrEqualTo(4));
            for (int i=0;i<4;i++)
            {
                Transform actor = film.transform.Find(NewYearScript.Roles[i]);
                Assert.That(actor.gameObject.activeInHierarchy, Is.True, actor.name);
                if (i==1) continue;
                Assert.That(actor.position.z, Is.GreaterThan(.5f), actor.name);
                var head = CityPedestrianHandProps.FindSocket(actor, "head");
                var p = camera.transform.InverseTransformPoint(head.position);
                float h = p.z*Mathf.Tan(.5f*camera.fieldOfView*Mathf.Deg2Rad);
                Assert.That(Mathf.Abs(p.x),Is.LessThan(h*16/9),actor.name);
                Assert.That(Mathf.Abs(p.y),Is.LessThan(h),actor.name);
            }
        }

        private static void VerifyWorkshopWine(NewYearSpecialRoot film,string label)
        {
            var set=film.transform.Find("Workshop");
            var wine=set.GetComponentInChildren<VodkaBottleView>();
            var bench=set.Find("Bench");
            Assert.That(wine.ItemId,Is.EqualTo(InventoryItemId.WineBottle));
            Assert.That(wine.IsOpened,Is.True);
            bool broken=label=="shards";
            Assert.That(wine.Remaining,Is.EqualTo(broken ? 0f : .5f),label);
            Assert.That(set.Find("WineSpill").gameObject.activeInHierarchy,Is.EqualTo(broken),label);
            var colour=set.Find("WineSpill").GetComponentInChildren<MeshRenderer>(true).sharedMaterial.GetColor("_BaseColor");
            Assert.That(colour.r,Is.GreaterThan(.6f),label);
            Assert.That(colour.r,Is.GreaterThan(5*Mathf.Max(colour.g,colour.b)),label);
            var block=new MaterialPropertyBlock();
            foreach (var part in wine.GetComponentInChildren<SupermarketProductAssetRegistry>().Parts)
            {
                if (part.Role is not ("liquid" or "liquid_surface")) continue;
                part.Renderer.GetPropertyBlock(block);
                colour=block.GetColor("_BaseColor");
                Assert.That(colour.r,Is.GreaterThan(5*Mathf.Max(colour.g,colour.b)),label);
            }
            if (label=="nudge")
            {
                var julia=film.transform.Find(NewYearScript.Roles[2]);
                var grip=CityPedestrianHandProps.FindSocket(julia,"ANCHOR_HandGripCentre.L");
                var edge=bench.TransformPoint(new Vector3(-.19f,.915f,.058f));
                Assert.That(Vector3.Distance(grip.position,edge),Is.LessThan(.045f));
                Assert.That(bench.right.y,Is.LessThan(-.01f));
            }
            else if (label=="falling-wine")
            {
                Assert.That(wine.transform.position.x,Is.GreaterThan(bench.position.x+.19f));
                Assert.That(wine.transform.position.y,Is.InRange(.25f,.65f));
                Assert.That(wine.transform.up.x,Is.GreaterThan(.8f));
            }
            else if (broken)
            {
                Assert.That(film.Cut.Duration-film.Cut.Seconds,Is.InRange(.05f,.4f));
                var bounds=wine.GlassCells[0].bounds;
                foreach (var cell in wine.GlassCells) bounds.Encapsulate(cell.bounds);
                Assert.That(bounds.min.y,Is.GreaterThanOrEqualTo(-.001f));
                Assert.That(bounds.size.z,Is.GreaterThan(.17f));
                Assert.That(film.Lens.WorldToViewportPoint(bounds.center).x,Is.GreaterThan(.7f));
                Assert.That(film.Lens.fieldOfView,Is.EqualTo(45f).Within(.01f));
            }
            else
            {
                Assert.That(bench.InverseTransformPoint(wine.transform.position).y,Is.EqualTo(.934f).Within(.001f));
                Assert.That(wine.LiquidPlaneDistance,Is.GreaterThan(.07f));
            }
        }

        private static void VerifyWorkshop(NewYearSpecialRoot film)
        {
            var santa = Resources.Load<Texture2D>("NewYearSet/SantaWorkshop");
            Assert.That(santa,Is.Not.Null);
            var city=Resources.Load<Material>(CemeteryEngravingWorkshop.ResourcePath);
            Assert.That(city.GetTexture("_BaseMap"),Is.Not.EqualTo(santa));
            // The rear rack and Yulia must be in the same frame.
            var stone=film.Lens.transform.InverseTransformPoint(new Vector3(-1.005f,1.02f,2.49f));
            float h=stone.z*Mathf.Tan(.5f*film.Lens.fieldOfView*Mathf.Deg2Rad);
            Assert.That(stone.z,Is.Positive);
            Assert.That(stone.x,Is.InRange(-1.45f*h,-.25f*h));
            Assert.That(Mathf.Abs(stone.y),Is.LessThan(.77f*h));
            int hidden = 0, portraits = 0;
            foreach (var part in film.transform.Find("Workshop").GetComponentsInChildren<MeshRenderer>(true))
            {
                if (part.name is "Easel" or "Fittings")
                {
                    Assert.That(part.sharedMaterial,Is.Not.SameAs(city));
                    Assert.That(part.sharedMaterial.GetTexture("_BaseMap"),Is.EqualTo(santa));
                    Assert.That(part.sharedMaterial.GetTexture("_MainTex"),Is.EqualTo(santa));
                    ++portraits;
                }
                if (!part.name.StartsWith("COL_", System.StringComparison.Ordinal)) continue;
                Assert.That(part.enabled, Is.False, part.name);
                ++hidden;
            }
            Assert.That(hidden, Is.Positive);
            Assert.That(portraits, Is.EqualTo(2));
        }

        private static void VerifyLensClearance(NewYearSpecialRoot film)
        {
            var pose = film.transform.Find(NewYearScript.Roles[0]).GetComponentInChildren<NpcHandPose>();
            var camera = film.Lens;
            var mesh = new Mesh();
            var points = new System.Collections.Generic.List<Vector3>();
            float nearest = float.PositiveInfinity;
            try
            {
                // Check the actual deformed palm and digits, including the roll into
                // the stopping pose. The wrist socket alone can clear a clipped finger.
                for (int frame = 0; frame <= 68; ++frame)
                {
                    film.Advance(133.03f + frame / 60f, 0);
                    var toLens = camera.transform.worldToLocalMatrix;
                    foreach (var hand in pose.Hands)
                    {
                        if (!hand.IsLeft) continue;
                        foreach (var skin in hand.Renderers)
                        {
                            skin.BakeMesh(mesh, false);
                            mesh.GetVertices(points);
                            // BakeMesh(false) already includes the FBX unit scale.
                            var matrix = toLens * Matrix4x4.TRS(skin.transform.position,
                                skin.transform.rotation, Vector3.one);
                            foreach (var point in points)
                                nearest = Mathf.Min(nearest, matrix.MultiplyPoint3x4(point).z);
                        }
                    }
                }
                Assert.That(nearest, Is.InRange(camera.nearClipPlane + .03f, .19f),
                    "Open palm should approach the lens without crossing the near plane.");
                Assert.That(Vector3.Dot(pose.AnatomicalPalmNormal(true), -camera.transform.forward),
                    Is.GreaterThan(.98f));
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}
