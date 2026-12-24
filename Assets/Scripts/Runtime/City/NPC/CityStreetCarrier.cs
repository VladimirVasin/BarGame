using UnityEngine;

namespace BarPromenade
{
    // An upper-body layer over the evaluated pose. No independent Update or
    // timers per prop. The walking graph still owns ground contact and travel.
    internal sealed class CityStreetCarrier
    {
        private readonly CityPedestrianPresentation body;
        private readonly Transform root, spine, head;
        private readonly Arm left, right;
        private CityGameRoot city;
        private CityStreetSupportPlan paving;
        private CityPedestrianActor actor;
        private CityWalkerLoadModels model;
        private CityWalkerLoad cached;
        private uint seed;
        private float coverCheck, windBrace, phase, flinch, flinchSide, flinchAngle, shelterPause, reach, dropPhase;
        private float rainHunch, rainPalm, hardRain, gripChange, handOff, side;
        private Vector3 lastPosition;
        private Quaternion spineBase, headBase;
        private bool wrotePose, outside, approaching, initialized;
        private float openPhase, foldDelay, wet;
        internal string Name => model != null && model.Root.gameObject.activeSelf ? model.Root.name : string.Empty;
        internal float Openness { get; private set; }
        private float nextShed, nextWake;
        internal bool Sheltered { get; private set; }
        internal CityWalkerLoad Kind { get; private set; }
        internal float Pace => Kind switch
        {
            CityWalkerLoad.Cart or CityWalkerLoad.Crate => .79f,
            CityWalkerLoad.Cycle or CityWalkerLoad.Board or CityWalkerLoad.Case => .89f,
            CityWalkerLoad.Market => 1f - handOff * .96f,
            _ => 1f
        };

        internal CityStreetCarrier(CityPedestrianPresentation body)
        {
            this.body = body;
            root = body.transform;
            head = body.Registry.HeadAnchor;
            var rig = body.Registry.ModelRoot;
            spine = CityPedestrianHandProps.FindSocket(rig, "spine");
            var hands = body.GetComponentInChildren<NpcHandPose>(true);
            left = new Arm(rig, hands, true);
            right = new Arm(rig, hands, false);
        }

        internal void Bind(CityGameRoot cityRoot, CityPedestrianActor walker, CityWalkerLoad kind, uint identity)
        {
            Release();
            city = cityRoot;
            actor = walker;
            Kind = kind;
            if (kind is CityWalkerLoad.Cart or CityWalkerLoad.Cycle) paving = CityStreetSupportPlan.ForLayout(city.Layout);
            seed = identity;
            phase = (identity & 1023) * (.00613592f);
            side = ((identity >> 16) & 1) == 0 ? -1f : 1f;
            dropPhase = Mathf.Repeat(phase, 1f);
            gripChange = 10f + ((identity >> 10) & 15u);
            lastPosition = root.position;
            coverCheck = -1f;
            initialized = false;
            if (model != null && cached != kind)
            {
                CityPedestrianResources.DestroyObject(model.Root.gameObject);
                model = null;
            }
            Apply(0f);
        }

        internal void Restore()
        {
            left.Restore();
            right.Restore();
            if (wrotePose)
            {
                if (spine) spine.localRotation = spineBase;
                if (head) head.localRotation = headBase;
                wrotePose = false;
            }
        }

        internal void Release()
        {
            Restore();
            left.Release();
            right.Release();
            if (model != null) model.Root.gameObject.SetActive(false);
            Kind = CityWalkerLoad.None;
            city = null;
            paving = null;
            actor = null;
            outside = approaching = Sheltered = false;
            windBrace = flinch = shelterPause = Openness = rainHunch = rainPalm = handOff = wet = 0f;
            openPhase = foldDelay = 0f;
        }

        private void EnsureModel()
        {
            if (Kind == CityWalkerLoad.None) return;
            if (model == null)
            {
                model = new CityWalkerLoadModels(root, Kind, seed);
                cached = Kind;
            }
            if (!model.Root.gameObject.activeSelf) model.Root.gameObject.SetActive(true);
        }

        // Called before any action which takes over the arms, including the
        // standing passenger's real grab ring. Never displace a held grip.
        internal void Stow()
        {
            Restore();
            left.Release();
            right.Release();
            if (model == null || !city) return;
            StowAtBody();
        }

        private void StowAtBody()
        {
            if (model == null) return;
            if (Kind == CityWalkerLoad.Umbrella)
            {
                openPhase = Openness = 0f;
                SetCanopy();
                Vector3 point = body.Registry.PelvisAnchor.position + root.right * .196f + root.forward * .117f;
                if (body.IsSeated)
                    point += root.up * .235f + root.forward * .154f;
                model.Root.SetPositionAndRotation(point, root.rotation * Quaternion.AngleAxis(174f, Vector3.right));
            }
            else if (Kind is CityWalkerLoad.Work or CityWalkerLoad.Market or CityWalkerLoad.Case)
            {
                Vector3 point = body.Registry.PelvisAnchor.position + (body.IsSeated
                    ? root.up * .441f + root.forward * .224f
                    : root.right * -.225f + root.up * .103f);
                model.Root.SetPositionAndRotation(point, root.rotation * Quaternion.Euler(0f, body.IsSeated ? 90f : 0f, 0f));
            }
        }

        internal void Apply(float delta)
        {
            if (!city || !body.isActiveAndEnabled || body.IsRestingAtRail || !spine || !head) return;
            float squared = (root.position - city.Player.GameObject.transform.position).sqrMagnitude;
            if (squared > 48f*48f && !body.IsInBus)
            {
                if (model != null && model.Root.gameObject.activeSelf) model.Root.gameObject.SetActive(false);
                left.Release();
                right.Release();
                initialized = false;
                return;
            }
            EnsureModel();
            bool transfer = body.IsInBus || body.AuthoredActionWeight > 0f || body.IsScolding ||
                body.RoadContact.Active || (actor && actor.IsPersonalSpaceReacting);
            if (transfer)
            {
                outside = false;
                left.Release();
                right.Release();
                StowAtBody();
                return;
            }

            bool near = squared < 225f;
            bool waiting = actor && actor.MotionState == CityPedestrianMotionState.WaitingAtStop;
            Vector3 rightDir = root.right;
            Vector3 forward = root.forward;
            float rain = city.Weather ? city.Weather.CurrentSample.RainIntensity : 0f;
            WindSample wind = city.Weather ? city.Weather.CurrentGust : default;
            hardRain = Mathf.InverseLerp(.47f, .94f, rain);
            coverCheck -= delta;
            if (coverCheck <= 0f)
            {
                coverCheck = near ? .23f + .07f * dropPhase : .61f + .16f * dropPhase;
                Sheltered = Cover(root.position);
                approaching = body.IsMoving && (Cover(root.position + forward * .9f) ||
                    actor && actor.QueueApproachTarget is Vector3 target && (target-root.position).sqrMagnitude < 2.56f);
            }
            outside = !Sheltered;
            wet = Mathf.MoveTowards(wet, outside ? rain : 0f, delta * (outside ? .5f : .14f));
            if (near && LocalAir.Near(root.position, 7f))
            {
                if (body.IsMoving && Time.time >= nextWake)
                {
                    nextWake = Time.time + .24f;
                    LocalAir.Push(root.position + Vector3.up, forward * .42f, .88f);
                }
                if (wet > .35f && Openness < .5f && Time.time >= nextShed)
                {
                    nextShed = Time.time + .35f + .25f * dropPhase;
                    LocalAir.Scatter(head.position - forward * .095f + rightDir * (.07f * side),
                        -forward * .21f, LocalAir.Water, 2, .019f, .13f, .27f);
                    if (!outside || rain < .48f)
                        LocalAir.Scatter(right.Wrist.position, forward * .14f, LocalAir.Water, 2, .021f, .12f, .32f);
                }
            }
            if (near && flinch <= 0f && CityStreetWake.Sample(root.position, out Vector3 push))
            {
                flinch = 1f;
                flinchSide = Vector3.Dot(rightDir, push);
                flinchAngle = Vector3.Dot(forward, push);
            }
            flinch = Mathf.MoveTowards(flinch, 0f, delta * 1.19f);
            float recoil = Smooth((1f - flinch) * 7f) * Smooth(flinch * 1.85f);
            float driven = outside && Kind != CityWalkerLoad.Umbrella ? hardRain : 0f;
            rainHunch = Mathf.MoveTowards(rainHunch, driven * (.68f + .32f * wind.Strength01), delta * 1.7f);
            float shield = driven * Smooth((Mathf.Sin(Time.time*.81f+phase) - .39f)*3f);
            rainPalm = Mathf.MoveTowards(rainPalm, Mathf.Max(shield, recoil), delta*4.4f);
            windBrace = Mathf.MoveTowards(windBrace, outside ? Mathf.InverseLerp(.58f,.85f,wind.Strength01) : 0f, delta * 4f);
            float squeeze = Mathf.Clamp01(Mathf.Max(Mathf.Abs(body.StreetShoulderTurn)/24f,
                waiting && body.NoticedBus != null ? 1f : 0f));
            shelterPause = Mathf.MoveTowards(shelterPause, squeeze, delta * 3.4f);
            bool heavy = Kind is CityWalkerLoad.Crate or CityWalkerLoad.Cart or CityWalkerLoad.Board;
            float tilt = Kind is CityWalkerLoad.Market or CityWalkerLoad.Case or CityWalkerLoad.Work ? side * 3.1f : 0f;
            bool idleHands = Kind == CityWalkerLoad.None;
            if (idleHands && (body.GreetingPartner || body.RespondingToGust ||
                rainPalm < .001f && rainHunch < .001f && recoil < .001f)) return;
            spineBase = spine.localRotation;
            headBase = head.localRotation;
            wrotePose = true;
            spine.rotation = Quaternion.AngleAxis((heavy ? 6f : 0f) + 6f * rainHunch + 14f * recoil * flinchAngle, rightDir) *
                Quaternion.AngleAxis(tilt - recoil * flinchSide * 18f, forward) * spine.rotation;
            head.rotation = Quaternion.AngleAxis(10f * rainHunch + 13f * recoil, rightDir) *
                Quaternion.AngleAxis(recoil * flinchSide * 24f, root.up) * head.rotation;

            Vector3 chest = (left.Shoulder.position + right.Shoulder.position) * .5f;
            reach = right.Length;
            left.Begin();
            right.Begin();
            float wave = Mathf.Sin(body.WalkCycle * 2f * Mathf.PI + .24f) * body.WalkWeight;
            switch (Kind)
            {
                case CityWalkerLoad.Umbrella:
                    Umbrella(delta, chest, rain, wind, waiting, recoil);
                    break;
                case CityWalkerLoad.Work:
                case CityWalkerLoad.Case:
                case CityWalkerLoad.Market:
                    CarryBag(delta, chest, wave);
                    break;
                case CityWalkerLoad.Paper:
                case CityWalkerLoad.Crate:
                    CarryBox(chest, wave);
                    break;
                case CityWalkerLoad.Board:
                    Plank(chest, wave);
                    break;
                case CityWalkerLoad.Cart:
                case CityWalkerLoad.Cycle:
                    Roll();
                    break;
                default:
                    if (near && rainPalm > 0f && !body.GreetingPartner && !body.RespondingToGust)
                    {
                        var shieldArm = side > 0 ? right : left;
                        Vector3 brow = head.position + forward * .156f + root.up * .092f + rightDir * (side * .052f);
                        shieldArm.Palm(brow, -root.up + forward*.35f, -side*rightDir+forward*.36f, root, rainPalm);
                    }
                    break;
            }
            left.Finish();
            right.Finish();
            initialized = true;
            lastPosition = root.position;
        }

        private bool Cover(Vector3 position)
        {
            var ray = new Ray(position + Vector3.up*1.53f, Vector3.up);
            var contacts = city.Rain != null ? city.Rain.Contacts : null;
            if (contacts != null && contacts.CoversWalker(ray)) return true;
            return Physics.Raycast(ray, out var hit, 2.55f, CityPedestrianCollision.NonPedestrianMask,
                QueryTriggerInteraction.Ignore) && hit.distance > .22f && hit.normal.y < -.55f;
        }

        private void Umbrella(float dt, Vector3 chest, float rain, WindSample wind, bool waiting, float recoil)
        {
            // Fold in two beats, closing the ribs before lowering the shaft.
            // A transfer can assume ownership at any point and take a closed prop.
            bool boarding = waiting && body.NoticedBus != null;
            bool open = rain >= ((seed & 1) == 0 ? .35f : .59f) && outside && !approaching && !boarding;
            if (!initialized) openPhase = open ? 1f : 0f;
            if (!open) foldDelay = .33f;
            else foldDelay = Mathf.Max(0f, foldDelay - dt);
            openPhase = Mathf.MoveTowards(openPhase, open && foldDelay <= 0f ? 1f : 0f, dt * (open ? 1.04f : 1.73f));
            float previousOpen = Openness;
            Openness = Smooth((openPhase - .42f)/.58f);
            if (previousOpen > .79f && Openness <= .79f && wet > .22f && LocalAir.Near(root.position))
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    var radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    LocalAir.Scatter(model.Canopy.TransformPoint(radial * .48f - Vector3.up * .22f),
                        radial * .55f, LocalAir.Water, 3, .031f, .29f, .46f);
                }
            }
            float lift = Smooth(openPhase/.57f);
            Vector3 folded = chest + root.right*.297f - root.up*(reach*.75f) + root.forward*.08f;
            Vector3 raised = chest + root.right*(.129f - .048f*shelterPause) +
                root.forward*.243f + root.up*(.071f + .047f * shelterPause);
            Vector3 target = Vector3.Lerp(folded, raised, lift) + root.forward*(.157f * Mathf.Sin(lift*Mathf.PI));
            Vector3 windTilt = wind.HorizontalDirection * (-.15f*windBrace) +
                root.right * (-.132f - .17f*flinchSide*recoil) - root.forward*.164f;
            Vector3 upright = (root.up + windTilt).normalized;
            Quaternion orientation = Quaternion.FromToRotation(root.up, upright) * root.rotation *
                Quaternion.AngleAxis(163f*(1f-lift), Vector3.right);
            Vector3 axis = orientation * Vector3.up;
            // The curved end turns in the palm during the lift. Keep the thumb
            // moving continuously through the exchange instead of flipping 180°.
            Vector3 thumb = Quaternion.AngleAxis(180f * Smooth((lift-.27f)/.46f),
                orientation * Vector3.right) * -axis;
            Vector3 held = right.Cylinder(target, thumb, -root.right, root);
            model.Root.SetPositionAndRotation(held, orientation);
            float assist = Mathf.Max(windBrace * lift, Smooth(Mathf.Sin(Mathf.PI * openPhase) * 1.6f));
            if (assist > .001f)
                left.Cylinder(held + axis*.125f, thumb, root.right, root, assist);
            SetCanopy();
        }

        private void SetCanopy()
        {
            float spread = Mathf.Lerp(.082f, 1f, Openness);
            model.Canopy.localScale = new Vector3(spread, Mathf.Lerp(2.09f,1f,Openness), spread);
            // The ribs deflect around their common ferrule, the shaft stays in the hand.
            model.Canopy.localRotation = Quaternion.Euler(0, 0, Openness * windBrace *
                (6f + 4f * Mathf.Sin(10.2f * Time.time + phase)));
        }

        private void CarryBag(float delta, Vector3 chest, float wave)
        {
            if (Kind == CityWalkerLoad.Market && shelterPause < .5f)
            {
                gripChange -= delta;
                if (gripChange < -2.1f)
                {
                    side = -side;
                    gripChange = 14f + (seed & 7u);
                }
            }
            float progress = Mathf.Clamp01(-gripChange/2.1f);
            float blend = Smooth((progress - .14f)/.72f);
            handOff = Smooth(Mathf.Min(progress,1f-progress)/.32f);
            float horizontal = side * (1f - 2f*blend);
            float hug = Mathf.Max(handOff, shelterPause*.8f);
            Vector3 target = chest + root.right * (horizontal * (.32f-.111f*hug)) +
                root.forward * (.067f + .256f*hug + .065f*wave*horizontal) -
                root.up*(reach * (.825f-.313f*hug));
            float take = Smooth((progress - .255f)/.22f);
            float release = Smooth((.746f-progress)/.22f);
            var first = side > 0f ? right : left;
            var second = side > 0f ? left : right;
            Vector3 a = first.Cylinder(target + root.forward*(.041f*handOff), root.forward, -side*root.right, root,release);
            Vector3 b = second.Cylinder(target - root.forward*(.041f*handOff), root.forward, side*root.right, root,take);
            Vector3 grip = Vector3.Lerp(a-root.forward*(.041f*handOff), b+root.forward*(.041f*handOff),
                Smooth((progress-.475f)/.05f));
            model.Root.SetPositionAndRotation(grip, root.rotation * Quaternion.Euler(
                8f * wave * horizontal, 7f * shelterPause, handOff*3f));
            if (Kind == CityWalkerLoad.Work && rainPalm > .01f)
                second.Palm(head.position + root.forward*.16f + root.up*.07f,
                    root.forward-root.up, side*root.right, root, rainPalm);
        }

        private void CarryBox(Vector3 chest, float wave)
        {
            bool crate = Kind == CityWalkerLoad.Crate;
            Quaternion rotation = root.rotation * Quaternion.Euler(wave*1.65f, shelterPause*13f, 0f);
            Vector3 centre = chest + root.forward*((crate ? .374f : .246f)-.032f*shelterPause) -
                root.up*(reach * (crate ? .737f : .553f) - .057f*shelterPause);
            if (crate)
            {
                Vector3 a = left.Cylinder(centre + rotation*new Vector3(-.207f,.162f,0f), rotation*Vector3.forward,
                    rotation*Vector3.right, root);
                Vector3 b = right.Cylinder(centre + rotation*new Vector3(.207f,.162f,0f), rotation*Vector3.forward,
                    rotation*Vector3.left, root);
                centre = (a+b)*.5f - rotation * (Vector3.up*.162f);
            }
            else
            {
                left.Palm(centre+rotation*new Vector3(-.075f,-.003f,0f), rotation*Vector3.up, root.forward, root,1f);
                right.Palm(centre+rotation*new Vector3(.081f,.125f,.092f), -root.forward, -root.right, root,1f);
            }
            model.Root.SetPositionAndRotation(centre,rotation);
        }

        private void Plank(Vector3 chest, float wave)
        {
            Vector3 centre = chest + root.right*(.29f - .023f*shelterPause) + root.forward*.144f -
                root.up*(.287f-.052f*shelterPause);
            Quaternion rotation = root.rotation * Quaternion.Euler(-12f-28f*shelterPause, 0f, wave*2f);
            // The wrist can fall short of the requested pose on a short arm.
            // Put the underside on the resolved palm, including during a turn.
            Vector3 offset = rotation * new Vector3(.021f, -.023f, .09f);
            Vector3 held = right.Palm(centre + offset, rotation * Vector3.up, root.forward, root, 1f);
            model.Root.SetPositionAndRotation(held - offset, rotation);
        }

        private void Roll()
        {
            bool cart = Kind == CityWalkerLoad.Cart;
            Vector3 f = root.forward;
            Vector3 position = root.position + f*(cart ? .58f : .097f) + root.right*(cart ? 0f : .37f);
            Vector3 offset = f * (cart ? .31f : .45f);
            Vector3 back = Ground(cart ? position : position-offset), front = Ground(position+offset);
            Quaternion rotation = Quaternion.LookRotation((front-back).normalized, Vector3.up);
            position = cart ? back : (back+front)*.5f;
            model.Root.SetPositionAndRotation(position,rotation);
            model.Roll(Vector3.Dot(root.position-lastPosition, f));
            if (cart)
            {
                left.Cylinder(position+rotation*new Vector3(-.129f,.94f,-.217f),root.right,-root.up,root);
                right.Cylinder(position+rotation*new Vector3(.129f,.94f,-.217f),-root.right,-root.up,root);
            }
            else right.Cylinder(position+rotation*new Vector3(-.147f,.968f,.25f),-root.right,-root.up,root);
        }

        private Vector3 Ground(Vector3 point)
        {
            if (paving.TrySampleTop(new Vector2(point.x,point.z), out float height, out _) && Mathf.Abs(point.y-height)<.32f)
                point.y = height;
            return point;
        }

        internal bool Drip(out Vector3 point, out float phaseOffset)
        {
            bool fromCanopy = Kind == CityWalkerLoad.Umbrella && Openness > .93f;
            phaseOffset = dropPhase;
            point = default;
            if (!outside || !city || wet < .52f || body.IsInBus || body.IsRestingAtRail) return false;
            point = fromCanopy
                ? model.Canopy.TransformPoint(new Vector3(.484f,-.226f,0f))
                : right.Wrist.position + root.right*.022f;
            return true;
        }

        private static float Smooth(float t) => Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t));

        private sealed class Arm
        {
            internal readonly Transform Shoulder, Wrist;
            internal float Length => LimbTwoBoneIk.ChainLength(Shoulder, elbow, Wrist);
            private readonly Transform elbow;
            private readonly NpcHandPose fingers;
            private AnatomicalHandFrame frame => fingers.GetAnatomicalFrame(left);
            private readonly bool left;
            private Quaternion upperBase, lowerBase, handBase;
            private bool written, held, requested;

            internal Arm(Transform rig, NpcHandPose fingers, bool left)
            {
                this.left = left;
                this.fingers = fingers;
                Wrist = CityPedestrianHandProps.FindSocket(rig,left ? "hand.L" : "hand.R");
                elbow = Wrist.parent;
                Shoulder = elbow.parent;
            }

            internal void Begin() => requested = false;

            internal Vector3 Cylinder(Vector3 centre, Vector3 axis, Vector3 normal, Transform root, float weight=1f)
            {
                if (weight < .001f) return centre;
                if (!held && !fingers.TryCaptureGrip(root,left,NpcHandGripKind.Cylindrical)) return centre;
                held = true;
                gripOwner = root;
                if (!fingers.SetOwnedGrip(root,left,weight)) { held = false; return centre; }
                requested = true;
                Pose pose = frame.ResolveCylinderPose(centre,axis,normal);
                Place(pose.position,pose.rotation,root,weight);
                return Wrist.position + Wrist.rotation * frame.CylinderCentreInHand;
            }

            internal Vector3 Palm(Vector3 centre, Vector3 normal, Vector3 fingersAlong, Transform root, float weight)
            {
                Quaternion rotation = frame.ResolveHandRotation(normal,fingersAlong);
                Place(frame.ResolveHandPosition(centre,rotation),rotation,root,weight);
                return Wrist.position + Wrist.rotation * frame.PalmCentreInHand;
            }

            private void Place(Vector3 target, Quaternion rotation, Transform root, float weight)
            {
                upperBase = Shoulder.localRotation;
                lowerBase = elbow.localRotation;
                handBase = Wrist.localRotation;
                written = true;
                Vector3 pole = Shoulder.position + root.right * (left ? -.34f : .34f) - root.up*.39f - root.forward*.121f;
                LimbTwoBoneIk.Solve(Shoulder,elbow,Wrist,target,rotation,pole,weight,.992f,true);
            }

            internal void Restore()
            {
                if (!written) return;
                if (Shoulder) Shoulder.localRotation = upperBase;
                if (elbow) elbow.localRotation = lowerBase;
                if (Wrist) Wrist.localRotation = handBase;
                written = false;
            }

            private Transform gripOwner;
            internal void Finish() { if (!requested) Release(); }
            internal void Release()
            {
                if (held && fingers && gripOwner) fingers.ReleaseGrip(gripOwner,left);
                held = false;
            }
        }
    }
}
