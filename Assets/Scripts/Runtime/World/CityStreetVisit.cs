using UnityEngine;

namespace BarPromenade
{
    /// <summary>Authored metre-space actions. A shared load has one pose; both
    /// carriers solve their hands to it, including during the lift and turn.</summary>
    internal sealed partial class CityStreetVisit
    {
        internal sealed class Actor
        {
            internal readonly VillageResidentPresentation Body;
            private readonly Transform pelvis, spine, left, right, leftWrist, rightWrist;
            private readonly NpcHandPose hands;
            private readonly Vector3[] leftSole, rightSole;

            // Default footwear is rigidly weighted to one foot. Capture its
            // actual worn outline once in the bone frame, including any
            // character-specific scale. No per-frame skin bake or allocation.
            private static Vector3[] Sole(Transform foot, SkinnedMeshRenderer[] skins, Mesh scratch, string suffix)
            {
                foreach (var skin in skins)
                {
                    if (!skin.enabled || !skin.name.EndsWith(suffix,System.StringComparison.Ordinal)) continue;
                    skin.BakeMesh(scratch,true);
                    Vector3[] points = scratch.vertices;
                    var inverse = Quaternion.Inverse(foot.rotation);
                    for (int i=0;i<points.Length;i++)
                        points[i] = inverse * (skin.transform.TransformPoint(points[i])-foot.position);
                    return points;
                }
                return System.Array.Empty<Vector3>();
            }

            internal Actor(Transform root, string id)
            {
                Body = DefaultNpcFactory.CreateForCharacter(root, "city.street." + id);
                CityPortCrew.AlignWorkerModelWithPlacement(Body);
                hands = Body.GetComponent<NpcHandPose>();
                Transform Bone(string name) => CityPedestrianHandProps.FindSocket(Body.ModelRoot, name);
                leftWrist = Bone("hand.L");
                rightWrist = Bone("hand.R");
                pelvis = Bone("pelvis");
                spine = Bone("spine");
                left = Bone("foot.L");
                right = Bone("foot.R");
                var skins = Body.GetComponentsInChildren<SkinnedMeshRenderer>();
                var scratch = new Mesh();
                try
                {
                    leftSole = Sole(left,skins,scratch,"Sole.L");
                    rightSole = Sole(right,skins,scratch,"Sole.R");
                }
                finally
                {
                    if (Application.isPlaying) Object.Destroy(scratch);
                    else Object.DestroyImmediate(scratch);
                }
            }

            // Solve from the actual palm pad or finger cylinder, with the
            // elbow drawn back from the object while the actor bends.
            internal void Contact(bool isLeft, Vector3 centre, Vector3 normal, Vector3 axis,
                float weight, bool cylinder)
            {
                if (weight <= 0f) return;
                Transform wrist = isLeft ? leftWrist : rightWrist;
                var anatomy = hands.GetAnatomicalFrame(isLeft);
                var rotation = anatomy.ResolveHandRotation(normal,axis);
                var goal = cylinder ? anatomy.ResolveCylinderPose(centre,axis,normal) :
                    new Pose(anatomy.ResolveHandPosition(centre,rotation),rotation);
                Transform shoulder = wrist.parent.parent;
                var hint = shoulder.position + Body.transform.TransformDirection(
                    isLeft ? -.32f : .32f,-.31f,-.45f);
                Quaternion blend = Quaternion.Slerp(wrist.rotation,goal.rotation,weight);
                LimbTwoBoneIk.Solve(shoulder,wrist.parent,wrist,Vector3.Lerp(wrist.position,goal.position,weight),
                    blend,hint);
                hands.SetGrip(isLeft,Mathf.Lerp(.78f,cylinder ? 1f : .09f,weight));
            }

            internal void Pose(Vector3 feet, float yaw, float time, float speed, float bend,
                Vector3? look, Vector3? gripR = null, Vector3? gripL = null, float contact = 1f)
            {
                Transform place = Body.transform;
                Transform root = place.parent;
                place.localPosition = feet;
                place.localRotation = Quaternion.Euler(0f, yaw, 0f);
                if (root.up.y < .99999f)
                    place.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(place.forward, Vector3.up));
                Vector3? Point(Vector3? point) => point.HasValue ? root.TransformPoint(point.Value) : null;
                Body.ApplyLocomotion(speed, gripR.HasValue && gripL.HasValue, time, Point(look));
                // Keep the placement at ground level. The sampled shoe pose
                // already accounts for this character's height and footwear.
                var a = new Pose(left.position,left.rotation);
                var b = new Pose(right.position,right.rotation);
                if (bend > 0f)
                {
                    pelvis.position -= (place.up * .42f + place.forward * .16f) * bend;
                    spine.rotation = Quaternion.AngleAxis(58f * bend, place.right) * spine.rotation;
                }
                if (gripR.HasValue || gripL.HasValue)
                {
                    var r = Point(gripR);
                    var l = Point(gripL);
                    bool reached = Body.ApplyHandContacts(r,l,contact);
                    if (!reached && bend > .6f && contact >= .999f)
                    {
                        // Accommodate short arms at a low handle without
                        // extending the legs or dragging a shoe sideways.
                        float extra = Mathf.Max(r.HasValue ? Body.RightGrip.position.y - r.Value.y : 0,
                            l.HasValue ? Body.LeftGrip.position.y - l.Value.y : 0);
                        if (extra > .001f)
                        {
                            pelvis.position -= place.up * Mathf.Min(.125f,extra) * bend;
                            Body.ApplyHandContacts(r,l,contact);
                        }
                    }
                    if (gripR.HasValue) hands.SetGrip(false, contact * .78f);
                    if (gripL.HasValue) hands.SetGrip(true, contact * .78f);
                }
                var incline = Quaternion.FromToRotation(place.up,root.up);
                Plant(left,a,leftSole);
                Plant(right,b,rightSole);

                void Plant(Transform foot, Pose shoe, Vector3[] sole)
                {
                    Vector3 target = place.position + incline * (shoe.position - place.position);
                    Quaternion rotation = incline * shoe.rotation;
                    if (sole.Length > 0)
                    {
                        // The centre of a work site is only a rough plane.
                        // Resolve heel and toe against the finished paving.
                        float floor = float.NegativeInfinity;
                        for (int i=0;i<2;i++)
                        {
                            var sample = target + place.forward * (i*.145f);
                            if (Physics.Raycast(sample+Vector3.up*.18f,Vector3.down,out var hit,.60f,
                                CityPedestrianCollision.NonPedestrianMask,QueryTriggerInteraction.Ignore) &&
                                hit.normal.y > .8f && Mathf.Abs(Vector3.Dot(hit.point-place.position,root.up)) < .115f)
                                floor = Mathf.Max(floor,hit.point.y);
                        }
                        if (!float.IsNegativeInfinity(floor))
                        {
                            Vector3 up = Quaternion.Inverse(rotation)*Vector3.up;
                            float lowest = float.PositiveInfinity;
                            foreach (var vertex in sole) lowest = Mathf.Min(lowest,Vector3.Dot(up,vertex));
                            float rise = floor+.004f-(target.y+lowest);
                            // Preserve the swing of a raised foot. Only a
                            // planted pose can settle down onto a lower slab.
                            target.y += speed < .001f ? Mathf.Max(-.05f,rise) : Mathf.Max(0,rise);
                        }
                    }
                    if (bend <= 0 && root.up.y >= .99999f && (foot.position-target).sqrMagnitude < .000001f) return;
                    LimbTwoBoneIk.Solve(foot.parent.parent, foot.parent, foot, target, rotation,
                        target + place.forward * .7f + place.up * .36f);
                }
            }
        }

        internal readonly Transform Root;
        internal readonly StreetErrand Kind;
        private readonly Actor first, second;
        private readonly Transform item, extra, spare, neck;
        private readonly Transform[] wheels, lead, tracks;
        private readonly CityDogPose dog;
        private readonly Vector3[] wheelCenters;

        private readonly Transform hinge;

        internal CityStreetVisit(Transform parent, StreetErrand kind, Transform hinge = null)
        {
            this.hinge = hinge;
            Root = new GameObject("Visit " + kind).transform;
            Root.SetParent(parent, false);
            Kind = kind;
            bool pair = kind is StreetErrand.Table or StreetErrand.Chair or StreetErrand.Rug or StreetErrand.Quay;
            string role = kind.ToString().ToLowerInvariant();
            first = new Actor(Root, pair ? role + ".0" : role);
            if (pair) second = new Actor(Root, role + ".1");
            Transform Part(string name) => CityStreetProps.Create(Root, name);
            Transform Household(string name) => CityResidentialBank.Place(Root, name, Vector3.zero, Quaternion.identity);
            switch (kind)
            {
                case StreetErrand.Stool:
                    item = Household("Stool"); extra = Household("Driver");
                    break;
                case StreetErrand.Linen:
                    item = Household("Basket");
                    spare = Household("Rack");
                    extra = new GameObject("Linen folds").transform;
                    extra.SetParent(Root,false);
                    folds = new Transform[6];
                    for (int i=0; i<folds.Length; i++)
                        folds[i] = CityResidentialBank.Place(extra,"Sheet",Vector3.zero,Quaternion.identity);
                    break;
                case StreetErrand.Chair: case StreetErrand.Rug: case StreetErrand.Table:
                    item = Part(kind.ToString());
                    break;
                case StreetErrand.Groceries:
                    item = Part("Sack"); extra = Part("Tin"); spare = Part("Tin");
                    break;
                case StreetErrand.Salvage:
                    item = Part("Pan"); extra = Part("Tin"); spare = Part("Sack");
                    break;
                case StreetErrand.Garage:
                    second = new Actor(Root, "garage.neighbour");
                    item = Part("Spanner"); extra = Part("Rag");
                    break;
                case StreetErrand.WestSteps: case StreetErrand.EastSteps:
                    item = Part(kind == StreetErrand.WestSteps ? "Sack" : "Produce");
                    break;
                case StreetErrand.Coins:
                    item = Part("Coin"); extra = Part("Coin"); spare = Part("Coin");
                    break;
                case StreetErrand.Cart:
                    item = Part("Cart");
                    wheels = new Transform[4]; wheelCenters = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        wheels[i] = Part("Wheel");
                        wheels[i].localScale = Vector3.one * .56f;
                        wheelCenters[i] = new Vector3((i % 2 == 0 ? -.31f : .31f), .101f, i < 2 ? -.302f : .302f);
                    }
                    tracks = new[] { Part("Tracks"), Part("Tracks") };
                    break;
                case StreetErrand.Dog:
                    item = new GameObject("Dog on lead").transform;
                    item.SetParent(Root, false);
                    var model = CityDogParkAssetProvider.CreateDog(item, 1);
                    dog = new CityDogPose(item, model.transform);
                    neck = CityDogParkAssetProvider.FindPart(model.transform, "MOVE_Head");
                    lead = new[] { Part("Lead"), Part("Lead"), Part("Lead"), Part("Lead") };
                    break;
            }
        }

        private static float Ease(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        private static float Hold(float t, float start, float end, float blend = 1f) =>
            Ease(t, start, start + blend) * (1f - Ease(t, end - blend, end));
        private static void Place(Transform prop, Vector3 local, float pitch = 0f, float yaw = 0f, float roll = 0f)
        {
            prop.localPosition = local;
            prop.localRotation = Quaternion.Euler(pitch, yaw, roll);
        }

        internal void Sample(Pose place, float t, float time)
        {
            Root.SetPositionAndRotation(place.position, place.rotation);
            switch (Kind)
            {
                case StreetErrand.Stool: RepairStool(t, time); break;
                case StreetErrand.Linen: Gather(t, time); break;
                case StreetErrand.Chair: case StreetErrand.Table: case StreetErrand.Rug: Carry(t, time); break;
                case StreetErrand.Dog: WalkDog(t, time); break;
                case StreetErrand.Groceries: Collect(t, time, false); break;
                case StreetErrand.Salvage: Collect(t, time, true); break;
                case StreetErrand.Garage: Inspect(t, time); break;
                case StreetErrand.WestSteps: case StreetErrand.EastSteps: Rest(t, time); break;
                case StreetErrand.Coins: Count(t, time); break;
                case StreetErrand.Cart: Roll(t, time); break;
                case StreetErrand.Quay: Watch(t, time); break;
            }
        }

        private void Carry(float t, float time)
        {
            bool rug = Kind == StreetErrand.Rug, chair = Kind == StreetErrand.Chair;
            float half = rug ? 1.02f : chair ? .35f : .6f;
            float travel = rug ? 1.84f : 1.12f;
            float approach = Ease(t, 4f, 7f);
            float lift = Hold(t, 9f, 39f, 2.1f);
            float contact = Hold(t, 8f, 40f, 1f);
            float walk = Ease(t, 12f, 16f) * .45f + Ease(t, 30f, 34f) * .55f;
            float turn = chair ? 14f * Hold(t, 16f, 30f, 3f) : 0f;
            float h = rug ? .128f : 0f;
            float gripY = rug ? -.035f : chair ? .65f : .704f;
            float speed = travel * (.18f * Hold(t, 12f, 16f) + .22f * Hold(t, 30f, 34f));
            float bob = Mathf.Sin(time * 5.4f) * .024f * speed;
            Vector3 centre = new(0f, Mathf.Lerp(h, 1.01f - gripY + bob, lift), (walk - .5f) * travel);
            Place(item, centre, 0f, turn, chair ? 7f * Hold(t, 18f, 28f, 3f) : 0f);
            float release = Ease(t, 41f, 45f);
            float bend = (rug ? 1f : .5f) * contact * (1f - lift);
            for (int i = 0; i < 2; ++i)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 Grip(float hand) => centre + item.localRotation *
                    new Vector3(-side * hand * (rug ? .095f : chair ? .31f : .242f), gripY,
                        side * (half - (rug ? .067f : .035f)));
                Vector3 feet = new Vector3(side * (.12f * (1f - approach) + release * .21f), 0f, centre.z)
                    + item.localRotation * Vector3.forward * (side * (half + .375f));
                float yaw = (i == 0 ? 0f : 180f) + turn + side * 78f * release;
                (i == 0 ? first : second).Pose(feet, yaw, time + i * .27f, speed, bend,
                    centre + Vector3.up * gripY, Grip(1f), Grip(-1f), contact);
            }
        }

        private void Collect(float t, float time, bool salvage)
        {
            // Pick up the two cans in order. A found pan is taken away by its handle.
            float down = Hold(t, 5, 32, 3);
            float one = Ease(t, 10, 13), two = Ease(t, 20, 23);
            float take = Ease(t, 29, 32);
            Vector3 bag = new(-.205f, 0f, .175f);
            Vector3 can = new(.20f, .061f, .235f), other = new(.087f, .061f, .38f);
            Vector3 high = bag + new Vector3(.025f, .50f, 0f);
            Vector3 tin = Vector3.Lerp(can, high, one) - Vector3.up * (.28f * Ease(t, 13, 14));
            Vector3 tin2 = Vector3.Lerp(other, high, two) - Vector3.up * (.28f * Ease(t, 23, 24));
            float turn = Ease(t, 33, 37) * -78f;
            Quaternion facing = Quaternion.Euler(0f, turn, 0f);
            Vector3 feet = new(-.18f * Ease(t, 37, 39), 0f, -.14f);
            Vector3 carry = feet + facing * new Vector3(.31f, .84f, .17f);
            Vector3 handle = bag + new Vector3(.1f, .4f, 0f);
            if (salvage)
            {
                Place(spare, bag);
                Place(extra, Vector3.Lerp(can, new Vector3(.24f, .062f, .12f), one));
                handle = other + Vector3.right * .21f;
                var tilt = facing * Quaternion.AngleAxis(-56f * take, Vector3.forward);
                item.localRotation = tilt;
                item.localPosition = Vector3.Lerp(handle, carry, take) - tilt * Vector3.right * .21f;
            }
            else
            {
                Place(item, Vector3.Lerp(bag, carry - Vector3.up * .4f, take), 0f, turn);
                Place(extra, tin);
                Place(spare, tin2);
                extra.gameObject.SetActive(t < 14);
                spare.gameObject.SetActive(t < 24);
            }
            Vector3 reach = Vector3.Lerp(extra.localPosition, salvage ? handle : tin2, Ease(t, 15, 19));
            reach = Vector3.Lerp(reach, handle, Ease(t, 24, 28));
            var target = Vector3.Lerp(reach, carry, take);
            first.Pose(feet, turn, time, Hold(t, 37, 39) * .15f, down, target,
                target, down > .3f ? bag + Vector3.up * .38f : null, Ease(t, 6, 9));
        }

        // Metres in the imported garage. The left tip is the end of the
        // exposed fork, transformed by the same -27 degrees as the moped.
        internal static readonly Vector3 Fork = new(4.87f, 0f, -2.0f);
        private float previousToolTime = -1f;

        private void Inspect(float t, float time)
        {
            // Start at the detached wheel leaning against the trestle, round
            // the stand on its east side and return without crossing the frame.
            Vector3 bench = new Vector3(6.30f, 0, -4.18f) - Fork;
            Vector3 corner = new Vector3(5.96f, 0, -1.46f) - Fork;
            Vector3 dock = new Vector3(5.01f, 0, -1.46f) - Fork;
            float walk = Ease(t, 8, 12) - Ease(t, 44, 48);
            float step = Ease(t, 12, 14) - Ease(t, 42, 44);
            Vector3 feet = Vector3.Lerp(Vector3.Lerp(bench, corner, walk), dock, step);
            float yaw = 180 + 173 * Hold(t, 7, 12.5f, .9f) + 90 * Hold(t, 11.7f, 15, .6f)
                - 84 * Hold(t, 41, 44.5f, .8f) + 7 * Hold(t, 44, 48, .5f);
            float lookUp = Hold(t, 13.5f, 18) + Hold(t, 37, 42);
            yaw += 85 * lookUp;
            Quaternion facing = Quaternion.Euler(0, yaw, 0);
            float loose = Hold(t, .6f, 7.7f, 1.4f) + Hold(t, 48, 55.7f, 1.5f);
            float down = Hold(t, 18, 37, 2.2f);
            Vector3 stand = new Vector3(4.17f, 0, -1.32f) - Fork;
            float arrive = Ease(t, 11, 15) - Ease(t, 40, 44);
            Vector3 helper = stand + Vector3.forward * (2.16f * (1f - arrive));
            float helperYaw = 180 - 90 * Ease(t, 14, 15) - 90 * Ease(t, 40, 41);
            Quaternion across = Quaternion.Euler(0, helperYaw, 0);
            float pass = Hold(t, 14.5f, 18f, 1f) + Hold(t, 37, 40.5f, 1f);
            float took = Hold(t, 16, 39, .9f);
            Vector3 meeting = (stand + dock) * .5f + new Vector3(0, 1.08f, -.14f);
            Vector3 carried = helper + across * new Vector3(-.28f, .84f, .20f);
            Vector3 palm = feet + facing * new Vector3(.20f, 1.02f, .26f);
            Vector3 tip = new Vector3(4.706f, .291f, -2.052f) - Fork;
            float turn = Mathf.Sin(t * 3.2f);
            Quaternion working = Quaternion.Euler(-22 + 22 * turn, 181, 0);
            Vector3 key = Vector3.Lerp(Vector3.Lerp(carried, palm, took), meeting, pass);
            key = Vector3.Lerp(key, tip - working * Vector3.forward * .126f, down);
            item.SetLocalPositionAndRotation(key, Quaternion.Slerp(Quaternion.Slerp(across, facing, took), working, down));
            Vector3 wheel = new Vector3(6.42f, .54f, -4.62f) - Fork;
            Vector3 wipe = Vector3.Lerp(feet + facing * new Vector3(-.22f, .93f, .22f),
                wheel + Vector3.right * (.067f * turn), loose);
            wipe = Vector3.Lerp(wipe, new Vector3(4.92f,.50f,-2.06f) - Fork, down);
            Vector3 hand = Vector3.Lerp(wheel + Vector3.left * .16f, key, Mathf.Max(took, pass));
            first.Pose(feet, yaw, time, .85f * (Hold(t,8,14,.6f) + Hold(t,42,48,.6f)),
                loose * .69f + down * .89f, lookUp > .5f ? helper + Vector3.up * 1.52f : down > .1f ? tip : wipe,
                loose > .1f || took + pass > .05f ? hand : null, wipe);
            extra.SetPositionAndRotation(first.Body.LeftGrip.position, first.Body.LeftGrip.rotation);
            bool visiting = t > 10f && t < 45f;
            if (second.Body.gameObject.activeSelf != visiting) second.Body.gameObject.SetActive(visiting);
            if (item.gameObject.activeSelf != visiting) item.gameObject.SetActive(visiting);
            if (visiting)
            {
                float take = Mathf.Max(pass, 1f - took);
                float press = Hold(t, 12.6f, 14.5f, .46f);
                Vector3 door = new Vector3(3.81f, 1.20f, helper.z + Fork.z - .18f) - Fork;
                second.Pose(helper, helperYaw, time + .7f, .61f * (Hold(t,11,15) + Hold(t,40,44)),
                    .06f * pass, down > .3f ? tip : feet + Vector3.up * 1.54f,
                    press > .01f ? Vector3.Lerp(helper + across * new Vector3(.21f, .88f, .2f), door, press) : null,
                    key, take);
            }
            if (hinge)
            {
                hinge.localRotation = Quaternion.Euler(0, -2.5f * Hold(t, 12.7f, 14.9f, .62f), 0);
                if (previousToolTime < 12.82f && t >= 12.82f && t - previousToolTime < .3f)
                    RetroAudio.PlayAt(RetroSfxId.DoorCreak, hinge.position + Vector3.up);
            }
            if (previousToolTime < 20.2f && t >= 20.2f && t - previousToolTime < .3f)
                RetroAudio.PlayAt(RetroSfxId.BinFoundMetal, Root.TransformPoint(tip));
            previousToolTime = t;
        }

        private void Rest(float t, float time)
        {
            bool crate = Kind == StreetErrand.EastSteps;
            bool rain = GameWeatherRules.EvaluateCurrent().Kind != WeatherKind.Clear;
            float set = Hold(t, 6, 45, 2.5f);
            float reach = 1f - Hold(t, 8.5f, 42.5f, 1f);
            float turn = Hold(t, 12, 40, 2);
            float yaw = (crate ? 59f : -63f) * turn;
            Quaternion facing = Quaternion.Euler(0, yaw, 0);
            Vector3 feet = new(0, 0, -.19f);
            Vector3 at = new(crate ? 0f : .21f, 0, .19f);
            Vector3 centre = Vector3.Lerp(new Vector3(at.x, crate ? .84f : .47f, .15f), at, set);
            Place(item, centre);
            Vector3 hand = centre + Vector3.up * (crate ? .2f : .4f);
            Vector3 side = Vector3.right * (crate ? .225f : 0f);
            float shield = rain ? turn : Hold(t, 20, 25);
            Vector3 brow = feet + facing * new Vector3(.12f, 1.58f, .20f);
            first.Pose(feet, yaw, time, 0, set * reach * (crate ? .92f : .70f),
                set * reach > .1f ? centre : feet + facing * new Vector3(0, 1.48f, 2.7f),
                shield > 0 ? brow : hand + side, crate && reach > 0 ? hand - side : null,
                Mathf.Max(reach, shield));
        }

        private void Count(float t, float time)
        {
            float count = Hold(t, 4, 44, 2);
            float pinch = .5f + .5f * Mathf.Cos(t * 3.15f);
            Vector3 palm = new(-.073f, 1.085f, .32f);
            Vector3 finger = palm + new Vector3(.029f + .138f * pinch, .012f + .058f * pinch, 0f);
            first.Pose(Vector3.zero, -8f, time, 0f, count * .065f, count > .2f ? palm : Vector3.forward * 2f + Vector3.up,
                finger, palm, count);
            var hand = first.Body.LeftGrip;
            item.position = hand.position + Vector3.up * .018f;
            extra.position = item.position + Root.right * .032f;
            spare.position = first.Body.RightGrip.position;
            bool visible = count > .78f;
            item.gameObject.SetActive(visible); extra.gameObject.SetActive(visible); spare.gameObject.SetActive(visible);
        }

        private void Watch(float t, float time)
        {
            float away = Ease(t, 28, 30);
            float walk = Ease(t, 30, 32);
            first.Pose(new Vector3(-.47f, 0f, 0f), 8f, time, 0f, 0f,
                Vector3.up * 1.2f + Vector3.forward * 6f + Vector3.right * Mathf.Sin(t * .23f));
            second.Pose(new Vector3(.42f + .88f * walk, 0f, -.12f * walk),
                99f * away - 5f, time + .68f, Hold(t, 30, 32, .58f) * .64f, 0f, null);
        }

        private void Roll(float t, float time)
        {
            float travel = Ease(t, 9, 14) * 1.1f + Ease(t, 24, 29) * .94f;
            float speed = Hold(t, 9, 14, 2f) * .34f + Hold(t, 24, 29, 2f) * .28f;
            Vector3 centre = new(0f, 0f, travel - .68f);
            Place(item, centre);
            for (int i = 0; i < wheels.Length; i++)
                Place(wheels[i], centre + wheelCenters[i], travel * Mathf.Rad2Deg / .101f);
            Vector3 handle = centre + new Vector3(0, .96f, -.5f);
            first.Pose(centre - Vector3.forward * .92f, 0f, time, speed, .08f, centre + Vector3.forward,
                handle + Vector3.right * .21f, handle - Vector3.right * .21f, Hold(t, 6, 35));
            for (int i = 0; i < tracks.Length; i++)
            {
                float filled = Mathf.Clamp01(travel - i);
                var track = tracks[i];
                track.gameObject.SetActive(filled > .04f && CityWetSurfaceRegistry.CurrentWetness > .12f);
                track.localScale = new Vector3(1f, 1f, filled);
                Place(track, new Vector3(0, .004f, -.94f + i));
            }
        }

        private void WalkDog(float t, float time)
        {
            float step = Ease(t, 3, 8) + Ease(t, 25, 30);
            float speed = .32f * (Hold(t, 3, 8) + Hold(t, 25, 30));
            float sniff = Hold(t, 10, 23, 2);
            Vector3 feet = new(-.24f, 0f, step - 1.2f);
            Vector3 pet = feet + new Vector3(.51f, 0f, .38f + .10f * sniff);
            Place(item, pet, 0, 37f * sniff);
            dog.Apply(time, step, speed, new CityDogActivity.Sample(pet.x, pet.z, 0, speed, step, sniff, 0, 0));
            first.Pose(feet, 12f * sniff, time, speed, 0, pet, feet + new Vector3(.27f, .93f, .23f));
            Vector3 a = first.Body.RightGrip.position, b = neck.position;
            Vector3 start = a;
            for (int i = 0; i < lead.Length; i++)
            {
                float u = (i + 1f) / lead.Length;
                Vector3 end = Vector3.Lerp(a, b, u) - Vector3.up * (.44f * u * (1f-u));
                lead[i].SetPositionAndRotation(start, Quaternion.LookRotation(end - start));
                lead[i].localScale = new Vector3(1f, 1f, (end - start).magnitude);
                start = end;
            }
        }
    }
}
