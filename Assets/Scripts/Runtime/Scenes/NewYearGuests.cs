using System.Collections;
using UnityEngine;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // One company for all six sets. The ordered marks also define the
    // travelling arm wave, from the west docker to his partner on the east.
    internal sealed class NewYearGuests
    {
        // Cast the glass with the rig. TheaterGuest(1) has the cylindrical
        // grip on skin and gloves, but no wine or snifter bowl poses.
        private static readonly (string Id, BarPatronDrinkPropKind Glass, DrinkId Pour)[] Cast =
        {
            (DefaultNpcPopulation.PortWorkerId(4), BarPatronDrinkPropKind.WineGlass, DrinkId.RedWine),
            (DefaultNpcPopulation.ParkChessPlayer, BarPatronDrinkPropKind.WineGlass, DrinkId.WhiteWine),
            (DefaultNpcPopulation.TheaterGuest(1), BarPatronDrinkPropKind.ShotGlass, DrinkId.PepperVodka),
            (DefaultNpcPopulation.BarBartender, BarPatronDrinkPropKind.Snifter, DrinkId.CognacVs),
            (DefaultNpcPopulation.TheaterGuest(2), BarPatronDrinkPropKind.WineGlass, DrinkId.RedWine),
            (DefaultNpcPopulation.ParkCheckersPlayer, BarPatronDrinkPropKind.WineGlass, DrinkId.WhiteWine),
            (DefaultNpcPopulation.PortWorkerId(5), BarPatronDrinkPropKind.ShotGlass, DrinkId.PepperVodka)
        };
        private readonly Dancer[] dancers = new Dancer[Cast.Length];
        private readonly Transform root;
        private readonly NewYearArt art;
        private readonly NewYearSparklers sparklers;
        private NewYearDancingCat cat;
        internal int VisibleCount { get; private set; }

        internal NewYearGuests(Transform root, NewYearArt art)
        {
            this.root = root;
            this.art = art;
            sparklers = new NewYearSparklers(root, Cast.Length);
        }

        internal IEnumerator Prepare()
        {
            for (int i = 0; i < dancers.Length; i++)
            {
                var (id, glass, pour) = Cast[i];
                dancers[i] = new Dancer(root, art, id, i - 3, glass, pour);
                yield return null;
            }
            cat = new NewYearDancingCat(root, art, NewYearFaust.CounterTop, dancers[3].Root);
        }

        internal void Dispose() => cat?.Dispose();

        internal void Show(NewYearCut cut, float clock)
        {
            bool lit = cut.Shot is NewYearShot.Titles or NewYearShot.Speech or NewYearShot.Invite or NewYearShot.Toast;
            VisibleCount = 0;
            int present = 0;
            void At(int lane, float x, float z, float yaw)
            {
                int index = lane + 3;
                present |= 1 << index;
                ++VisibleCount;
                dancers[index].Play(cut, clock, lane, new Vector3(x, 0, z), yaw, lit ? sparklers : null);
            }

            switch (cut.Set)
            {
                case NewYearSet.Stage:
                    // The quartet keeps the stage from the first step through Sania's bow.
                    if (cut.Shot is NewYearShot.Television or NewYearShot.Early or
                        NewYearShot.Director or NewYearShot.Spotlight or NewYearShot.Bow) break;
                    if (cut.Shot == NewYearShot.Take)
                    {
                        // Leave room for the outer guests to lean inside the curved 4:3 mask.
                        At(-2, -1.91f, 1.52f, 146);
                        At(-1, -1.08f, 1.82f, 158);
                        At(0, -.15f, 1.9f, 180);
                        At(1, .78f, 1.68f, 201);
                        At(2, 1.73f, 1.32f, 224);
                    }
                    else
                    {
                        At(-2, -1.72f, 1.52f, 146);
                        At(-1, -.78f, 1.82f, 158);
                        At(0, .19f, 1.9f, 180);
                        At(1, 1.14f, 1.68f, 201);
                        At(2, 2.28f, 1.09f, 224);
                    }
                    break;
                case NewYearSet.Workshop:
                case NewYearSet.Cabin:
                    // Yulia's solo and the cable cars have no background dancers.
                    break;
                case NewYearSet.Bar:
                    At(0, -.15f, 3.4f, 180);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // Clear the aisle the camera retreats down from the WC.
                        if (cut.Shot == NewYearShot.Guests && side < 0)
                            At(side, -1.72f, -.24f, 212);
                        else At(side, side*2.30f, .88f, 180 + side*26);
                        At(side*2, side*1.29f, .86f, 180 + side*33);
                        At(side*3, -.15f + side*1.22f, 3.45f, 180 + side*15);
                    }
                    break;
                case NewYearSet.Quay:
                    At(-3, -1.15f, 1.35f, 165);
                    At(3, 1.15f, 1.35f, 195);
                    for (int lane = -2; lane <= 2; lane++)
                        At(lane, lane*1.02f, 3.12f - .065f*lane*lane, 180 + lane*9);
                    break;
                case NewYearSet.Village when cut.Crowd:
                    for (int lane = -3; lane <= 3; lane++)
                    {
                        float angle = lane * (80f/3);
                        var arc = Quaternion.Euler(0, angle, 0) * Vector3.forward * 2.48f;
                        var line = new Vector3(lane*1.15f, 0, 1.55f - .15f*lane*lane);
                        var mark = Vector3.Lerp(line, arc, cut.Ring);
                        At(lane, mark.x, mark.z, 180 + Lerp(lane*6, angle, cut.Ring));
                    }
                    break;
                case NewYearSet.Village when cut.Table:
                    // Frame the table from the sides. Keep the toast and the
                    // first burst over the glasses on a clear central axis.
                    At(-3, -4.26f, .96f, 111);
                    At(-2, -3.35f, 1.64f, 122);
                    At(-1, -2.45f, 2.15f, 137);
                    At(1, -1.46f, 2.29f, 149);
                    At(2, 1.39f, 1.24f, 216);
                    At(0, 2.48f, .52f, 238);
                    At(3, 3.79f, .52f, 249);
                    break;
                case NewYearSet.Village:
                    At(-3, -3.35f, 1.77f, 128);
                    At(-2, -2.09f, 2.71f, 148);
                    At(-1, -1.10f, 2.87f, 159);
                    At(0, -.17f, 3.07f, 180);
                    At(1, .78f, 3.16f, 199);
                    At(2, 1.68f, 4.21f, 214);
                    At(3, 3.51f, .48f, 238);
                    break;
            }
            for (int i = 0; i < dancers.Length; ++i)
                if ((present & (1 << i)) == 0) dancers[i].Hide();
            // Lane zero leads the duet. Read the bartender after both arms are posed.
            cat?.Show(cut);
            sparklers.Show(lit, clock);
        }

        internal static float CounterSway(float beat) => Sin(.5f*PI*(beat-406));

        // Let the guests keep their own time between passes of the arm wave.
        // The back row answers the leads together twice, clear of the ring.
        private enum Figure { Pump, Shoulders, Sweep, Row, Echo }

        private static Figure FigureAt(NewYearCut cut, int lane, out float echoBeat)
        {
            echoBeat = cut.Beat - (cut.Shot == NewYearShot.Company ? 430 : 474);
            if (cut.Crowd) return echoBeat is >= 0 and < 6 ? Figure.Echo : Figure.Pump;
            if (cut.Shot is not (NewYearShot.Snow or NewYearShot.Line or NewYearShot.Spin or NewYearShot.Stomp
                or NewYearShot.FaceOff or NewYearShot.Guests)) return Figure.Pump;
            return lane switch
            {
                -1 => Figure.Shoulders,
                1 => Figure.Sweep,
                -2 or 2 => Figure.Row,
                _ => Figure.Pump
            };
        }

        private sealed class Dancer
        {
            private enum Prop { None, Sparkler, Drink }

            private readonly Transform root, pelvis, spine, head, pom;
            private readonly Quaternion chestRest, headRest;
            private readonly Vector3 hipRest, pomRest;
            private readonly Limb[] legs = new Limb[2], arms = new Limb[2];
            private readonly Renderer[] parts;
            private readonly DefaultNpcAppearance appearance;
            private readonly NpcHandPose fingers;
            private readonly BarPatronDrinkProp drink;
            private readonly AnatomicalHandFrame grip;
            private Prop held;
            private bool left;
            private bool visible = true;
            private NewYearSet lastSet;

            internal Transform Root => root;

            internal Dancer(Transform parent, NewYearArt art, string id, int lane,
                BarPatronDrinkPropKind kind, DrinkId pour)
            {
                var actor = DefaultNpcFactory.CreateForCharacter(parent, id, initializeLocomotion:false);
                root = actor.transform;
                root.name = "Огонёк " + id;
                CityPortCrew.AlignWorkerModelWithPlacement(actor);
                // Keep the sampled idle as the neutral pose. No clip graph,
                // gameplay controller or step audio runs during the film.
                actor.ReleaseAnimation();
                actor.Animator.enabled = false;
                if (actor.TryGetComponent<NpcGlareReaction>(out var reaction)) reaction.enabled = false;
                if (id == DefaultNpcPopulation.BarBartender) BarBartenderFittings.Fit(actor);
                appearance = actor.GetComponent<DefaultNpcAppearance>();
                fingers = actor.GetComponent<NpcHandPose>();
                Transform Bone(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
                pelvis = Bone("pelvis");
                spine = Bone("spine");
                head = actor.Head;
                hipRest = root.InverseTransformPoint(pelvis.position);
                chestRest = spine.localRotation;
                headRest = head.localRotation;
                for (int side = 0; side < 2; side++)
                {
                    string suffix = side == 0 ? ".L" : ".R";
                    legs[side] = new Limb(root, Bone("thigh"+suffix), Bone("shin"+suffix), Bone("foot"+suffix));
                    arms[side] = new Limb(root, Bone("upper_arm"+suffix), Bone("forearm"+suffix), Bone("hand"+suffix));
                }
                var wardrobe = actor.GetComponent<NpcWardrobe>();
                if (wardrobe.GetEquippedItem("headwear") == null)
                {
                    var hat = art.Place(id == DefaultNpcPopulation.TheaterGuest(1) ? "HatArtist" : "HatHero",
                        root, root.InverseTransformPoint(head.position) + new Vector3(0, .161f, -.024f));
                    pom = NewYearArt.Pom(hat);
                    pomRest = pom.localPosition;
                    hat.SetParent(head, true);
                }
                else if (wardrobe.GetEquippedItem("scarf") == null)
                {
                    var trim = art.Place("TinselArtist", root, root.InverseTransformPoint(Bone("neck").position));
                    trim.SetParent(Bone("chest"), true);
                }
                parts = root.GetComponentsInChildren<Renderer>();
                // Use the bar's actual bowl radii, liquid and matching finger shapes.
                // Each guest keeps the same glass and hand across the bar edits.
                drink = BarPatronDrinkProp.Create(root, kind, BarDrinkPresentationCatalog.Get(pour));
                drink.Root.gameObject.SetActive(false);
                grip = fingers.GetAnatomicalFrame(lane > 0, drink.GripKind);
                Hide();
            }

            private void Hold(Prop next, bool onLeft)
            {
                if (held == next && (next == Prop.None || left == onLeft)) return;
                if (held != Prop.None) fingers.SetGrip(left, 0);
                held = next;
                left = onLeft;
                drink.Root.gameObject.SetActive(held == Prop.Drink);
                // BarDrinkVesselView resets the fill whenever a cut hides the prop.
                if (held == Prop.Drink)
                {
                    drink.Vessel.SetFillProgress(1);
                    // SetFillProgress restores the full width. A short pour
                    // sits low in the narrower base of the cognac bowl.
                    if (drink.Kind == BarPatronDrinkPropKind.Snifter)
                    {
                        var liquid = drink.Vessel.LiquidRoot;
                        liquid.localScale = Vector3.Scale(liquid.localScale, new Vector3(.78f, 1, .78f));
                    }
                }
                if (held != Prop.None)
                    fingers.SetGrip(left, 1, held == Prop.Drink ? drink.GripKind : NpcHandGripKind.Cylindrical);
            }

            internal void Hide()
            {
                Hold(Prop.None, false);
                if (visible) Reveal(false);
            }

            // Keep the wardrobe's equipped parts intact across rapid cuts.
            private void Reveal(bool value)
            {
                visible = value;
                foreach (var part in parts)
                {
                    part.forceRenderingOff = !value;
                    if (part is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = value && skin.enabled;
                }
            }

            internal void Play(NewYearCut cut, float clock, int lane, Vector3 mark, float yaw,
                NewYearSparklers lights)
            {
                bool bar = cut.Set == NewYearSet.Bar;
                Hold(bar ? Prop.Drink : lights != null ? Prop.Sparkler : Prop.None, bar ? lane > 0 : mark.x > 0);
                bool reset = !visible || lastSet != cut.Set;
                if (!visible) Reveal(true);
                lastSet = cut.Set;
                root.SetLocalPositionAndRotation(mark, Quaternion.Euler(0, yaw, 0));
                if (cut.Shot == NewYearShot.Take)
                {
                    StandBy(cut, lane, reset);
                    return;
                }
                var facing = root.rotation;
                bool counter = bar && (lane == 0 || Abs(lane) == 3);
                bool rivals = Abs(lane) == 2;
                bool dockers = cut.Set == NewYearSet.Quay && Abs(lane) == 3;
                float beat = cut.Dance && cut.Shot!=NewYearShot.Invite ? cut.Beat : clock * 1.14f;
                // The back row joins the cheer after the clink.
                float energy = cut.Shot switch
                {
                    NewYearShot.Toast => .08f + .75f * cut.Ease(2.8f, 4.3f),
                    NewYearShot.Speech or NewYearShot.Titles => .06f,
                    NewYearShot.Invite => Lerp(.17f,.08f,cut.ToastBlend),
                    NewYearShot.Fruit or NewYearShot.Pour => .17f,
                    NewYearShot.Offer => .26f,
                    NewYearShot.Photo or NewYearShot.Selfie => .75f,
                    _ => 1
                };
                float rhythm = beat * (rivals && !cut.Crowd ? .5f : 1) - lane * .085f;
                float swing = Sin(PI * rhythm);
                float bounce = (.5f + .5f * Cos(2 * PI * rhythm)) * energy;
                float sway = swing * (rivals ? .047f : .077f) * energy;
                float turn = 13f * swing * energy;
                float tilt = 5f * swing * energy;
                float nod = 7f * bounce + 3f * Sin(clock * 2.7f + lane) * (1-energy);
                float glance = 12f * Sin(clock * .89f + lane * 1.9f) * (1-energy);
                float wave = dockers ? .5f + .5f * Sin(PI * (beat - .34f)) :
                    Clamp01(1.6f - Abs(Repeat(beat - .34f*lane + 4, 8) - 4));
                var figure = FigureAt(cut, lane, out float echoBeat);
                float mix = energy * (1-wave), accent = 0;
                switch (figure)
                {
                    case Figure.Shoulders:
                        accent = Sin(2 * PI * rhythm);
                        turn += 11 * accent * mix;
                        tilt -= 5 * accent * mix;
                        break;
                    case Figure.Sweep:
                        accent = Sin(.5f * PI * rhythm);
                        turn = Lerp(turn, 18 * accent, mix);
                        tilt = Lerp(tilt, -8 * accent, mix);
                        break;
                    case Figure.Row:
                        // The two park players take turns pulling their elbows back.
                        accent = Sign(lane) * Cos(PI * rhythm);
                        nod += 8 * accent * mix;
                        bounce *= 1 + .32f * accent * mix;
                        break;
                    case Figure.Echo:
                        mix = NewYearCut.Smooth(0, 1, echoBeat) * (1-NewYearCut.Smooth(5, 6, echoBeat));
                        accent = Sin(PI * echoBeat);
                        tilt = Lerp(tilt, -8 * accent, mix);
                        break;
                }
                if (counter && cut.Shot==NewYearShot.Bartender)
                {
                    // The bartender leads a loose four-count sway. Both
                    // neighbours follow half a count later across the bar.
                    figure=Figure.Sweep;
                    accent=CounterSway(beat-(lane==0 ? 0 : .5f));
                    mix=1;
                    tilt=-11*accent;
                    turn=23*accent;
                    sway=.105f*accent;
                    glance=14*accent;
                }
                pelvis.position = root.TransformPoint(hipRest) + facing *
                    new Vector3(-sway, -.025f - bounce * .061f, 0);
                spine.localRotation = chestRest;
                spine.rotation = facing * Quaternion.Euler(3*bounce, turn, tilt) *
                    Quaternion.Inverse(facing) * spine.rotation;
                head.localRotation = headRest;
                head.rotation = Quaternion.AngleAxis(glance-turn*.64f, root.up) *
                    Quaternion.AngleAxis(nod, root.right) * head.rotation;
                appearance.SetEyesClosed(cut.Shot != NewYearShot.Photo && Repeat(clock + lane * 1.73f, 4.35f) < .10f);
                if (pom) pom.localPosition = pomRest + new Vector3(.012f*swing*energy, .014f*bounce, 0);

                float lower = 0;
                for (int side = 0; side < 2; side++)
                {
                    float lift = counter ? 0 : Max(0, side == 0 ? -swing : swing) * energy;
                    lower = Max(lower, legs[side].Plant(root, lift, rivals ? .22f : .115f, reset));
                }
                pelvis.position -= root.up * lower;
                var chest = facing * Quaternion.Euler(0, turn, 0);
                for (int side = 0; side < 2; side++)
                {
                    legs[side].Step(facing);
                    float sign = side == 0 ? -1 : 1;
                    bool propHand = (side == 0) == left;
                    if (held == Prop.Sparkler && propHand)
                    {
                        arms[side].Wave(chest, sign, clock, lane, fingers);
                        lights.Mount(lane + 3, fingers, left);
                        continue;
                    }
                    float reach = .5f + .5f * sign * swing;
                    float pump = Lerp(reach * (rivals ? .48f : .7f), 1, wave);
                    if (cut.Shot is NewYearShot.Photo or NewYearShot.Selfie)
                        pump = sign == Sign(lane) ? .92f + .08f*swing : .16f;
                    else if (cut.Shot is NewYearShot.Invite or NewYearShot.Toast)
                        pump = Lerp(pump,.68f + .31f * Cos(2*PI*rhythm),cut.ToastBlend);
                    if (held == Prop.Drink && propHand)
                        arms[side].Cheers(chest, sign, pump, accent * mix, counter, drink, grip);
                    else arms[side].Pump(chest, sign, pump, energy, figure, accent, mix);
                }
            }

            // Continuous tape time keeps a gesture alive across the three lines.
            // The back row settles in the gaps between the four hats, feet planted.
            private void StandBy(NewYearCut cut, int lane, bool reset)
            {
                float t = cut.Seconds - NewYearTiming.NoSignal;
                float prep = lane switch
                {
                    -2 => .28f, -1 => 1.35f, 0 => 2.68f, 1 => 3.63f, _ => .76f
                };
                float u = t - prep;
                float gesture = NewYearCut.Smooth(0,.52f,u)*(1-NewYearCut.Smooth(1.32f,1.94f,u));
                float stroke = NewYearCut.Smooth(.58f,1.26f,u);
                float settle = cut.Duration - NewYearTiming.Star - NewYearTiming.Kiss;
                float ready = cut.Ease(settle-.84f+.08f*lane,settle+.08f*lane);
                float breath = Sin(t*(1.93f+.13f*lane)+lane*2.2f);
                float shift = Sin(t*(1.27f-.09f*lane)+lane*1.65f)*(1-ready);

                // Those nearest the bottle flinch first. Their eyes follow the
                // cork, drop to Polya, then return to the lens for the kiss.
                float pop = cut.Seconds - NewYearTiming.PopTime - (.18f-.05f*lane);
                float recoil = NewYearCut.Smooth(0,.13f,pop)*(1-NewYearCut.Smooth(.19f,.54f,pop));
                float watch = NewYearCut.Smooth(.06f,.48f,pop)*(1-NewYearCut.Smooth(2.14f,2.83f,pop));
                float lookUp = NewYearCut.Smooth(.02f,.19f,pop)*(1-NewYearCut.Smooth(.44f,.94f,pop));
                float turn = (lane switch { -2 => -13, -1 => 6, 1 => -6, 2 => 9, _ => 0 }) * gesture;
                turn += 3*shift - 6*watch;
                float tilt = -2.3f*shift - lane*gesture + 2*recoil;
                float bow = 2*breath - 5*recoil + (lane is 0 or 1 ? 6 : 1)*gesture;
                var facing = root.rotation;
                pelvis.position = root.TransformPoint(hipRest) + facing *
                    new Vector3(.019f*shift,-.024f+.005f*breath-.023f*recoil,-.018f*recoil);
                spine.localRotation = chestRest;
                var torso = facing*Quaternion.Euler(bow,turn,tilt);
                spine.rotation = torso*Quaternion.Inverse(facing)*spine.rotation;
                head.localRotation = headRest;
                float lens = Vector3.SignedAngle(root.forward,
                    Vector3.ProjectOnPlane(NewYearDirector.Tripod-head.position,root.up),root.up);
                float gaze = lane switch { -2 => -29, -1 => 24, 0 => 0, 1 => -19, _ => lens };
                gaze = Lerp(lens+8*shift,gaze,gesture);
                gaze = Lerp(gaze,lane==2 ? 1 : -26,watch);
                float nod = (lane switch { -2 => 4, -1 => -5, 0 => 17, 1 => 11, _ => -3 }) * gesture;
                nod += 2*breath - 19*lookUp + 9*watch;
                head.rotation = Quaternion.AngleAxis(gaze-turn,root.up) *
                    Quaternion.AngleAxis(nod,root.right) * head.rotation;
                appearance.SetEyesClosed(pop is > 0 and < .125f ||
                    (ready < .9f && Repeat(t + lane*1.73f,4.35f) < .10f));
                if (pom) pom.localPosition = pomRest + new Vector3(.008f*shift,.014f*recoil+.003f*breath,0);

                float lower = 0;
                for (int i=0; i<2; ++i)
                    lower = Max(lower,legs[i].Plant(root,0,0,reset));
                pelvis.position -= root.up*lower;
                for (int i=0; i<2; ++i)
                {
                    legs[i].Step(facing);
                    float sign = i==0 ? -1 : 1;
                    arms[i].Pump(torso,sign,1,.045f+.19f*recoil,Figure.Pump,0,0);
                    if (gesture <= 0 || (lane<0 && i==0) || (lane>0 && i==1)) continue;
                    // Aim at the live brim or chest after the weight transfer.
                    var centre = (arms[0].Shoulder+arms[1].Shoulder)*.5f;
                    var right = Vector3.right;
                    var up = Vector3.up;
                    var front = Vector3.forward;
                    var (at, normal, tips) = lane switch
                    {
                        // Beckon a neighbour into the frame.
                        -2 => (centre+torso*new Vector3(-.05f+.11f*stroke,-.07f,.34f),
                            up, front-right),
                        // Straighten the side of the cap.
                        -1 => (head.position+torso*new Vector3(.136f,.113f+.032f*stroke,.041f),
                            -right, up),
                        // Smooth the apron with both hands.
                        0 => (centre+torso*new Vector3(.096f*sign,-.082f-.166f*stroke,.20f),
                            -front, -up-.44f*sign*right),
                        // Brush a speck off the opposite shoulder.
                        1 => (centre+torso*new Vector3(.086f+.104f*stroke,-.041f*stroke,.117f),
                            -front, right),
                        // Wave until he notices that the recorder is running.
                        _ => (centre+torso*new Vector3(-.153f+.041f*Sin(11*u),.121f,.382f),
                            front, up+right*(.24f*Sin(11*u-.53f)))
                    };
                    arms[i].Prepare(torso,sign,fingers.GetAnatomicalFrame(i==0),at,normal,tips,gesture);
                }
            }
        }

        private sealed class Limb
        {
            private readonly Transform upper, lower, end;
            private readonly Quaternion a, b, c, sole;
            private readonly Vector3 neutral;
            private readonly float reach;
            private Vector3 footprint;
            private Quaternion shoe;
            private bool airborne;
            internal Vector3 Shoulder => upper.position;

            internal Limb(Transform root, Transform upper, Transform lower, Transform end)
            {
                this.upper = upper;
                this.lower = lower;
                this.end = end;
                a = upper.localRotation;
                b = lower.localRotation;
                c = end.localRotation;
                sole = Quaternion.Inverse(root.rotation) * end.rotation;
                neutral = root.InverseTransformPoint(end.position);
                float first = Vector3.Distance(upper.position, lower.position);
                float second = Vector3.Distance(lower.position, end.position);
                reach = (first + second) * .998f;
            }

            internal float Plant(Transform root, float lift, float kick, bool cut)
            {
                Vector3 print = root.TransformPoint(neutral);
                // While the formation bends into a circle only the foot in
                // flight may follow its mark. A camera cut starts a new take.
                if (cut || lift > 0 || airborne || (print - footprint).sqrMagnitude > .095f)
                {
                    footprint = print + root.forward * (kick*lift) + root.up * (.087f*lift);
                    shoe = root.rotation * sole;
                }
                airborne = lift > 0;
                var gap = upper.position - footprint;
                float height = Vector3.Dot(gap, root.up);
                return Max(0, height - Sqrt(Max(0, reach*reach - gap.sqrMagnitude + height*height)));
            }

            internal void Step(Quaternion facing)
            {
                ResetPose();
                LimbTwoBoneIk.Solve(upper, lower, end, footprint, shoe,
                    upper.position + facing * Vector3.forward, 1, .999f, true);
            }

            internal void Prepare(Quaternion torso, float sign, in AnatomicalHandFrame hand, Vector3 at,
                Vector3 normal, Vector3 tips, float weight)
            {
                var rotation = hand.ResolveHandRotation(torso*normal,torso*tips);
                var wrist = hand.ResolveHandPosition(at,rotation);
                var elbow = upper.position + torso*new Vector3(.48f*sign,-.82f,.34f);
                LimbTwoBoneIk.Solve(upper,lower,end,wrist,rotation,elbow,weight,.98f,true);
            }

            internal void Wave(Quaternion chest, float sign, float time, int lane, NpcHandPose hand)
            {
                // Keep the fire on the outside of each guest. One neighbour
                // sweeps a whole arm, the next traces small arcs with the wrist.
                bool broad = (lane & 1) != 0;
                float phase = time*((broad ? 2.5f : 4.3f) + .127f*lane) + lane*2.4f;
                float arc = Sin(phase)*(.83f + .15f*Cos(lane*1.7f));
                var elbow = broad ? new Vector3(sign*(.46f + .22f*arc), .28f - .30f*arc*arc, .83f)
                                  : new Vector3(sign*.60f, -.42f, .48f);
                var wrist = broad ? new Vector3(sign*.52f*arc, .78f, .60f)
                                  : new Vector3(sign*.29f, .78f + .14f*Cos(phase), .68f);
                Bend(chest*elbow, chest*wrist);
                var axis = new Vector3(sign*(broad ? .27f*arc : .18f + .46f*arc), 1, -.46f);
                end.rotation = hand.GetSocketPose(sign < 0, Vector3.zero, chest*axis, chest*Vector3.left*sign).rotation;
            }

            internal void Cheers(Quaternion chest, float sign, float pump, float accent, bool counter,
                BarPatronDrinkProp drink, in AnatomicalHandFrame grip)
            {
                // Lift with the elbow. Keep the wrist close to the forearm's
                // heading and the glass upright even as the shoulders roll.
                float lift = counter ? .46f + .54f * pump : pump;
                var elbow = new Vector3(sign * .28f, -1 + .32f * lift, .21f + .52f * lift);
                var wrist = new Vector3(-sign * .18f + .24f * accent, .12f + .55f * lift, 1);
                Bend(chest * elbow, chest * wrist);
                var along = chest * new Vector3(wrist.x, 0, 1);
                var palm = Vector3.Cross(along, Vector3.up) * sign;
                end.rotation = grip.ResolveCylinderPose(Vector3.zero, Vector3.up, palm).rotation;
                var centre = end.position + end.rotation * grip.CylinderCentreInHand;
                drink.Root.SetPositionAndRotation(drink.RootPositionAtGrip(centre, chest), chest);
            }

            internal void Pump(Quaternion facing, float sign, float pump, float energy,
                Figure figure, float accent, float mix)
            {
                // Raise the forearms while keeping the upper sleeves down
                // against the coat. The scarf outfit has separate shoulder seams.
                var elbow = new Vector3(sign * (.18f + .22f*pump*energy), -1, -.12f + .86f*pump*energy);
                var wrist = Quaternion.Euler(Lerp(69f, 26f - 95f*pump, energy), -sign*12f, 0) * Vector3.forward;
                switch (figure)
                {
                    case Figure.Shoulders:
                        elbow = Vector3.Lerp(elbow, new Vector3(sign*.3f, -1, .14f + sign*.49f*accent), mix);
                        wrist = Vector3.Lerp(wrist, new Vector3(-sign*.24f, .85f + sign*.4f*accent, .84f), mix);
                        break;
                    case Figure.Sweep:
                        elbow = Vector3.Lerp(elbow, new Vector3(sign*.24f, -1, .45f), mix);
                        wrist = Vector3.Lerp(wrist, new Vector3(.53f*accent, .86f, .52f), mix);
                        break;
                    case Figure.Row:
                        elbow = Vector3.Lerp(elbow, new Vector3(sign*.32f, -1, .16f - .60f*accent), mix);
                        wrist = Vector3.Lerp(wrist, new Vector3(-sign*.06f, .16f + .46f*accent, 1), mix);
                        break;
                    case Figure.Echo:
                        elbow = Vector3.Lerp(elbow, new Vector3(sign*.35f, -1, .55f), mix);
                        wrist = Vector3.Lerp(wrist, new Vector3(-sign*.17f, .45f + sign*accent, .68f), mix);
                        break;
                }
                Bend(facing * elbow, facing * wrist);
            }

            private void Bend(Vector3 elbow, Vector3 wrist)
            {
                ResetPose();
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(end.position - lower.position, wrist) * lower.rotation;
            }

            private void ResetPose()
            {
                upper.localRotation = a;
                lower.localRotation = b;
                end.localRotation = c;
            }
        }
    }
}
