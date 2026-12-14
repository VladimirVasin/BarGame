using UnityEngine;
using static BarPromenade.CityFacadeLifePlan;

namespace BarPromenade
{
    public sealed partial class CityFacadeLife
    {
        private VillageResidentPresentation actor;
        private Transform spine, loadChain, hook, stock, slings, cart, crate;
        private NpcHandPose fingers;
        private Transform passiveShop;
        private Renderer[] fixedParts;
        private const float ShopFloor = .1575f;
        private static readonly Vector3 ChainMount = new(-5.98f, 2.74f, .98f);
        private static readonly Vector3 HookEye = new(-5.98f, 1.755f, 1.084f);
        private static readonly Vector3 NearPile = new(-4.62f, ShopFloor, -1.42f);
        private static readonly Vector3 FarPile = new(-4.62f, ShopFloor, -.60f);

        public float LiftMetres { get; private set; }
        public bool ResidentVisible => actor && actor.gameObject.activeInHierarchy;

        internal static void Workshop(CityBuildingAssetRegistry registry, Transform shop)
        {
            var site = registry.gameObject.AddComponent<CityFacadeLife>();
            site.building = registry;
            site.focus = CityMetalWorkshop.WindowLocal;
            site.IsWorkshop = true;
            site.passiveShop = shop;
        }

        private void MakeResident(Transform parent, string id)
        {
            actor = DefaultNpcFactory.CreateForCharacter(parent, id);
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            NpcFootstepSources.Unregister(actor.transform);
            actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            spine = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "spine");
            fingers = actor.GetComponent<NpcHandPose>();
        }

        private void BuildWorkshop()
        {
            // Old parts combine the vise screw, hook and chain in two batches.
            // Split only these and the held profile, using the identical source
            // solids. Restore the fixed model when the moving layer retires.
            fixedParts = new Renderer[3];
            int index = 0;
            foreach (var part in passiveShop.GetComponentsInChildren<MeshRenderer>(true))
                if (part.name is "Hoist" or "Chain" or "Stock") fixedParts[index++] = part;
            Part(details, "Block", "SteelDark");
            Part(details, "Vice", "SteelRust");
            loadChain = Part(details, "LoadChain", "SteelLight");
            hook = Part(details, "Hook", "SteelRust");
            stock = Part(details, "Profile", "SteelLight");
            slings = Part(details, "Slings", "Fabric");
            cart = Part(details, "Dolly", "Steel");
            cart.localRotation = Quaternion.Euler(0,90,0);
            Part(cart, "Wheels", "Rubber");
            for (int tier = 0; tier < 2; ++tier)
            {
                Part(details, "Crate", "Timber", NearPile + Vector3.up * (.34f*tier));
                Part(details, "Crate", "Timber", FarPile + Vector3.up * (.34f*tier));
            }
            crate = Part(details, "Crate", "Timber");
            MakeResident(details, "city.facade.machinist");
        }

        private void ShowPassiveWorkshop(bool visible)
        {
            if (fixedParts == null) return;
            foreach (var part in fixedParts)
                if (part) part.forceRenderingOff = !visible;
        }

        private void SampleWorkshop(float seconds)
        {
            const float start = 8f * GameTimeState.RealSecondsPerGameDay / 24f;
            const float end = start * 2f;
            bool working = seconds >= start && seconds < end;
            float t = working ? Mathf.Repeat(seconds-start, 80f) : 0f;
            float hoist = Ramp(3,9,t)*Ramp(23,16,t);
            // Hook, suspended steel and slings share the same eye. Damp the
            // lateral motion before the profile meets the block on the bench.
            LiftMetres = hoist*.34f;
            float sway = .043f * hoist * Mathf.Sin(t*3.1f);
            Vector3 lift = new Vector3(0,LiftMetres,sway);
            Quaternion angle = Quaternion.Euler(sway*43,0,0);
            stock.localRotation = slings.localRotation = angle;
            stock.localPosition = slings.localPosition = HookEye + lift - angle*HookEye;
            hook.localPosition = lift;
            Vector3 restAxis = Vector3.down*(2.74f-1.877f);
            Vector3 axis = restAxis+lift;
            loadChain.localRotation = Quaternion.FromToRotation(restAxis,axis);
            loadChain.localScale = new Vector3(1,axis.magnitude/restAxis.magnitude,1);
            loadChain.localPosition = ChainMount - loadChain.localRotation * Vector3.Scale(ChainMount,loadChain.localScale);

            float push = Ramp(37,42,t)*Ramp(51,46,t);
            cart.localPosition = new Vector3(-7.048f,ShopFloor,-.326f+push*1.88f);
            // An empty crate joins the second stack. At the return end the
            // worker brings the next one back before going to the hoist.
            float transfer = Ramp(61,64,t)*Ramp(71,68,t);
            float carry = Ramp(59,61,t)*Ramp(66,64,t)+Ramp(66,68,t)*Ramp(73,71,t);
            crate.localPosition = Vector3.Lerp(NearPile,FarPile,transfer)+
                new Vector3(-.34f*carry,.68f+.30f*carry,0);

            if (actor.gameObject.activeSelf != working) actor.gameObject.SetActive(working);
            if (!working) return;
            Vector3 station = new(-5.21f,ShopFloor,.92f);
            Vector3 corner = new(-5.21f,ShopFloor,-1.31f);
            Vector3 handle = cart.localPosition - Vector3.forward*.984f;
            float route = Ramp(25,30,t)*Ramp(79,74,t);
            float aisle = Ramp(31,35,t)*Ramp(57,53,t);
            float packing = Ramp(57,59,t)*Ramp(74,73,t);
            Vector3 pose = Vector3.Lerp(station,corner,route);
            pose = Vector3.Lerp(pose,handle,aisle);
            pose = Vector3.Lerp(pose,new Vector3(-5.42f,ShopFloor,crate.localPosition.z),packing);
            float yaw = -90 - 90*Ramp(24,26,t) + 90*Ramp(29,31,t) + 90*Ramp(34,36,t) +
                90*Ramp(51,53,t) - 90*Ramp(73,75,t) - 90*Ramp(77,79,t);

            float speed = t switch
            {
                >25 and <30 or >74 and <79 => .46f,
                >31 and <35 or >53 and <57 => .42f,
                >37 and <42 or >46 and <51 => .41f,
                >61 and <64 or >68 and <71 => .27f,
                _ => 0f
            };
            actor.transform.SetLocalPositionAndRotation(pose, Quaternion.Euler(0,yaw,0));
            Vector3 right, left;
            float grip, lean;
            if (t < 25 || t > 79)
            {
                float pull = Ramp(2,4,t)*Ramp(23,21,t) * (1-Ramp(9,10,t)*Ramp(16,15,t));
                float offset = Mathf.Sin(t*4.1f)*.101f*pull;
                right = new Vector3(-5.90f,1.945f+offset,.89f);
                left = new Vector3(-5.83f,2.12f-offset,.87f);
                grip = Ramp(.5f,2,t)*Ramp(24,23,t);
                lean = 14f*grip;
            }
            else if (t <= 57)
            {
                right = cart.localPosition + new Vector3(.215f,1.02f,-.486f);
                left = cart.localPosition + new Vector3(-.215f,1.02f,-.486f);
                grip = Ramp(35,37,t)*Ramp(53,51,t);
                lean = 21f*grip;
            }
            else
            {
                right = crate.localPosition + new Vector3(-.32f,.27f,-.23f);
                left = crate.localPosition + new Vector3(-.32f,.27f,.23f);
                grip = Ramp(57,59,t)*Ramp(74,73,t);
                lean = Mathf.Lerp(28,12,carry)*grip;
            }
            ContactPose(t, speed, lean, details.TransformPoint(right), details.TransformPoint(left), grip);
        }

        private void ContactPose(float seconds, float speed, float lean, Vector3 right, Vector3 left, float grip)
        {
            actor.ApplyLocomotion(speed, grip > .01f, seconds, grip > .02f ? (right+left)*.5f : null);
            if (grip <= .001f) return;
            spine.rotation = Quaternion.AngleAxis(lean, actor.transform.right) * spine.rotation;
            actor.ApplyHandContacts(right, left, grip);
            fingers.SetGrip(false, grip*.83f);
            fingers.SetGrip(true, grip*.83f);
        }
    }
}
