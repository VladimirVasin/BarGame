using UnityEngine;
using Phase = BarPromenade.PlayerVodkaBottleController.BottlePhase;

namespace BarPromenade
{
    // Inventory holds intent. This layer owns only the passive model and the short
    // interval between releasing the right-hand controller and finishing the pass.
    // Resolve the passive grip after the choice has moved the chest and shoulders.
    [DefaultExecutionOrder(370), DisallowMultipleComponent]
    internal sealed class PlayerHandEquipmentController : MonoBehaviour
    {
        private PlayerRuntime player;
        private PlayerVodkaBottleController drinks;
        private PlayerCrowbarCombatController weapons;
        private PlayerAnimatedInteractionController interaction;
        private Player3DCharacterPresentation visual;
        private PlayerEquipmentContacts contacts;
        private NpcHandPose hands;
        private readonly Transform[] arms = new Transform[6];
        private readonly Quaternion[] original = new Quaternion[6], posed = new Quaternion[6];
        private int posedCount;
        private Transform model;
        private VodkaBottleView bottle;
        private CombatActor passiveOwner;
        private Vector3 gripLocal, start;
        private Quaternion startRotation;
        private NpcHandGripKind rightGrip, leftGrip;
        private int containerId;
        private float extension;
        internal float PassProgress { get; private set; }
        internal InventoryItemId LeftItem { get; private set; }
        internal bool HasLeft => model != null;
        internal Transform LeftModel => model;
        internal bool Passing => HasLeft && PassProgress < 1f;
        internal bool BlockDraw { get; private set; }
        internal bool KeepRightDrink(InventoryItemId id) => id != InventoryItemId.None &&
            GameSessionState.LeftHandItem == id && LeftItem != id;

        internal static PlayerHandEquipmentController Install(PlayerRuntime runtime, Player3DCharacterPresentation body,
            PlayerVodkaBottleController bottleController, PlayerCrowbarCombatController combat)
        {
            var owner = runtime.GameObject.AddComponent<PlayerHandEquipmentController>();
            owner.player = runtime;
            owner.weapons = combat;
            combat.Hands = owner;
            owner.drinks = bottleController;
            owner.interaction = runtime.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            owner.visual = body;
            body.HandEquipment = owner;
            owner.hands = body.Registry.GetComponent<NpcHandPose>();
            owner.contacts = body.Registry.GetComponent<PlayerEquipmentContacts>() ??
                body.Registry.gameObject.AddComponent<PlayerEquipmentContacts>();
            var parts = new[] { Player3DAnatomicalPart.LeftUpperArm, Player3DAnatomicalPart.LeftForearm,
                Player3DAnatomicalPart.LeftHand, Player3DAnatomicalPart.RightUpperArm,
                Player3DAnatomicalPart.RightForearm, Player3DAnatomicalPart.RightHand };
            for (int i = 0; i < parts.Length; i++)
                if (body.Registry.TryGetPart(parts[i], out var part)) owner.arms[i] = part.Bone;
            return owner;
        }

        internal void BeginFrame()
        {
            // Only undo our own corrections. Ragdoll/animation may have written newer rotations.
            for (int i = 0; i < posedCount; i++)
                if (arms[i] && Quaternion.Angle(arms[i].localRotation, posed[i]) < .01f)
                    arms[i].localRotation = original[i];
            posedCount = 0;
        }

        internal void Tick(bool canRead, bool needsBoth)
        {
            if (GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused) return;
            var actor = weapons.Actor;
            BlockDraw = false;
            if (canRead && !needsBoth && GameSessionState.LeftHandItem != InventoryItemId.None &&
                GameInput.SwapHandsPressed && !Passing && !drinks.IsAutomaticMedicineUse)
                GameSessionState.SwapHands();
            var wanted = GameSessionState.LeftHandItem;
            if (!HasLeft && wanted == InventoryItemId.None) return;
            if (!drinks.CanPresentHands || actor && !actor.BodyDamage.CanUseLeftHand)
            {
                if (HasLeft) Release();
                return;
            }
            if (!canRead && (!interaction.AllowsHandEquipment || InventoryController.IsAnyOpen)) { BlockDraw = Passing; return; }
            if (Passing)
            {
                bool beforeTransfer = PassProgress < .5f;
                PassProgress = Mathf.MoveTowards(PassProgress, 1f, Time.deltaTime / .96f);
                if (beforeTransfer && PassProgress >= .5f)
                    RetroAudio.PlayAt(RetroSfxId.HandPass, transform.position + Vector3.up * 1.2f);
                if (Passing) { BlockDraw = true; return; }
                hands.ReleaseGrip(this, false);
            }

            bool reserved = needsBoth || actor && (actor.Firearm?.ReloadPending == true ||
                actor.State.Phase != MeleePhase.Ready || actor.State.IsBlocking) ||
                drinks.Phase is Phase.Opening or Phase.Closing ||
                drinks.Phase == Phase.Drawing && !GameSessionState.DrinkOpened(drinks.ItemId);
            bool changed = LeftItem != wanted || bottle && GameSessionState.DrinkContainerId(LeftItem) != containerId;
            if (HasLeft && (changed || reserved))
            {
                extension = Mathf.MoveTowards(extension, 0f, Time.deltaTime / .38f);
                if (extension <= 0f) Release();
                BlockDraw = changed;
                return;
            }
            if (wanted == InventoryItemId.None) return;
            if (reserved)
            {
                BlockDraw = !needsBoth && InventoryState.Weapon(wanted) && actor && actor.HasWeaponInHand;
                return;
            }
            if (!HasLeft)
            {
                bool transfer = InventoryState.Weapon(wanted)
                    ? actor && (actor.IsSwitchingWeapon || actor.HasWeaponInHand &&
                        actor.WeaponId == (wanted == InventoryItemId.CombatPistol ? CombatWeaponId.Pistol : CombatWeaponId.Crowbar))
                    : drinks.Bottle && drinks.ItemId == wanted;
                BlockDraw = transfer;
                if (!Acquire(wanted, transfer, actor)) return;
            }
            extension = Mathf.MoveTowards(extension, 1f, Time.deltaTime / .4f);
            if (actor) actor.CarryingInLeft = true;
        }

        private bool Acquire(InventoryItemId item, bool transfer, CombatActor actor)
        {
            if (InventoryState.Weapon(item))
            {
                if (!actor || actor.IsSwitchingWeapon || actor.HasWeaponInHand && !transfer) return false;
                bool pistol = item == InventoryItemId.CombatPistol;
                model = actor.TakePassiveWeapon(pistol ? CombatWeaponId.Pistol : CombatWeaponId.Crowbar);
                if (!model) return false;
                passiveOwner = actor;
                rightGrip = pistol ? NpcHandGripKind.Pistol : NpcHandGripKind.Cylindrical;
                gripLocal = pistol ? Vector3.zero : Vector3.up * actor.CrowbarGripStation;
            }
            else
            {
                containerId = GameSessionState.DrinkContainerId(item);
                if (containerId == 0) return false;
                bottle = transfer ? drinks.GiveToLeft() : VodkaBottleView.Create(transform, item);
                if (!bottle) return false;
                model = bottle.transform;
                model.SetParent(transform, true);
                if (!transfer)
                {
                    bottle.SetOpened(GameSessionState.DrinkOpened(item));
                    bottle.SetRemaining((float)GameSessionState.DrinkRemainingMl(item) / bottle.Profile.FullMl);
                }
                contacts.Register(this, bottle.gameObject);
                gripLocal = model.InverseTransformPoint(bottle.Grip.position);
                rightGrip = bottle.Profile.GripKind;
            }
            LeftItem = item;
            PassProgress = transfer ? 0f : 1f;
            extension = transfer ? 1f : 0f;
            start = transform.InverseTransformPoint(model.TransformPoint(gripLocal));
            startRotation = Quaternion.Inverse(transform.rotation) * model.rotation;
            leftGrip = rightGrip;
            if (!hands.TryCaptureGrip(this, true, leftGrip, exclusive: true) ||
                transfer && !hands.TryCaptureGrip(this, false, rightGrip, exclusive: true))
            { Release(); return false; }
            return true;
        }

        private static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void LateUpdate()
        {
            if (!model) return;
            posedCount = Passing ? 6 : 3;
            for (int i = 0; i < posedCount; i++) original[i] = arms[i].localRotation;
            float t = PassProgress;
            var pelvis = visual.Registry.Anchors.Pelvis.position;
            var side = transform.right;
            var forward = transform.forward;
            var up = Vector3.up;
            bool seated = interaction.AllowsHandEquipment;
            bool neck = leftGrip == NpcHandGripKind.Bottle;
            var carry = pelvis - side * (neck ? .35f : .325f) + forward * (seated ? .30f : neck ? .105f : .17f) +
                up * (seated ? .30f : neck ? -.095f : .055f);
            var dock = pelvis - side * .21f + up * .23f + forward * .14f;
            var meet = pelvis + up * .26f + forward * .36f;
            float receive = Ease(.54f, 1f, t);
            bool pistol = LeftItem == InventoryItemId.CombatPistol;
            var upright = bottle ? Quaternion.LookRotation(side, up) : transform.rotation;
            // The receiving hand slides from the shoulder of the bottle to the
            // narrow neck. The hanging bottle tips forward clear of the sleeve.
            var resting = neck ? Quaternion.AngleAxis(-19f, (side - forward * .37f).normalized) * upright :
                bottle ? upright : transform.rotation * (pistol
                ? Quaternion.Euler(62f, -12f, 0f) : Quaternion.Euler(-18f, 0f, 10f));
            var rotation = Quaternion.Slerp(transform.rotation * startRotation, upright, Ease(0f, .46f, t));
            rotation = Quaternion.Slerp(rotation, resting, receive);
            var grip = Vector3.Lerp(transform.TransformPoint(start), meet, Ease(0f, .45f, t));
            var offset = pistol ? forward * .089f + up * .06f : -up * (bottle ? .085f : .10f);
            float slide = Ease(.62f, .91f, t);
            // The fingers span 70 mm. Seat the lowest one at the start of the
            // straight glass, above the flare. The right-hand anchor stays fixed.
            if (neck)
            {
                float station = bottle.Profile.ItemId == InventoryItemId.VodkaBottle
                    ? VodkaBottleDimensions.NeckStartHeight + .036f : gripLocal.y - .008f;
                offset = Vector3.Lerp(offset - side * .017f, rotation * up * (station - gripLocal.y), slide);
            }
            else offset *= 1f - slide;
            grip = Vector3.Lerp(grip, Vector3.Lerp(dock, carry, Ease(0f, 1f, extension)), receive);
            if (Passing)
            {
                float release = Ease(.54f, .73f, t);
                Solve(false, grip + side * (.12f * release), rotation * up, -side,
                    1f - Ease(.69f, .96f, t), 1f - release);
            }
            // Thumb points down on the hanging neck. The liquid stays gravity-level.
            var axis = rotation * (neck ? -up : up);
            var palm = neck ? Vector3.Slerp(side, (side * .19f - forward).normalized, receive) : side;
            float closure = Ease(.34f, .52f, t) * (neck ? Mathf.Lerp(.57f, 1f, slide) : 1f);
            var centre = Solve(true, grip + offset, axis, palm, Ease(.02f, .43f, t), closure);
            grip = Vector3.Lerp(grip, centre - offset, Ease(.48f, .56f, t));
            model.SetPositionAndRotation(grip - rotation * gripLocal, rotation);
            if (pistol && passiveOwner) passiveOwner.CommitPassiveWeaponPose();
            if (!Passing && weapons.Actor && !(weapons.PistolChoice && weapons.PistolChoice.Active))
                weapons.Actor.BindPairedPistolGrip();
            for (int i = 0; i < posedCount; i++) posed[i] = arms[i].localRotation;
        }

        private Vector3 Solve(bool left, Vector3 grip, Vector3 axis, Vector3 palm, float weight, float closure)
        {
            int i = left ? 0 : 3;
            var kind = left ? leftGrip : rightGrip;
            var frame = hands.GetAnatomicalFrame(left, kind);
            if (kind == NpcHandGripKind.Pistol)
            {
                // The authored handle frame differs from the neutral thumb direction.
                var inverse = Quaternion.Inverse(arms[i+2].rotation);
                frame = new AnatomicalHandFrame(frame.PalmCentreInHand, frame.FingerDirectionInHand,
                    inverse * hands.CylinderAxis(left), inverse * hands.PalmNormal(left), frame.CylinderCentreInHand);
            }
            var wrist = frame.ResolveCylinderPose(grip, axis, palm);
            var elbow = arms[i].position - palm * .26f - Vector3.up * .32f - transform.forward * .09f;
            LimbTwoBoneIk.Solve(arms[i], arms[i+1], arms[i+2], wrist.position, wrist.rotation,
                elbow, weight, .999f, true);
            hands.SetOwnedGrip(this, left, closure);
            return arms[i+2].position + arms[i+2].rotation * frame.CylinderCentreInHand;
        }

        internal void DropForFall()
        {
            if (bottle)
            {
                ThrownVodkaBottle.Drop(bottle, player.Motor.PlanarVelocity, transform, null);
                bottle = null;
                GameSessionState.DropHeldDrink(LeftItem, containerId);
            }
            Release();
        }

        private void Release()
        {
            BeginFrame();
            if (hands)
            {
                hands.ReleaseGrip(this, true);
                hands.ReleaseGrip(this, false);
            }
            if (contacts) contacts.Unregister(this);
            if (bottle) Destroy(bottle.gameObject);
            if (passiveOwner) passiveOwner.ReturnPassiveWeapon();
            if (weapons && weapons.Actor) weapons.Actor.CarryingInLeft = false;
            model = null;
            passiveOwner = null;
            bottle = null;
            LeftItem = InventoryItemId.None;
            BlockDraw = false;
        }

        private void OnDisable() => Release();
        private void OnDestroy()
        {
            if (visual && visual.HandEquipment == this) visual.HandEquipment = null;
        }
    }
}
