using UnityEngine;
using static BarPromenade.CityFacadeLifePlan;
using static BarPromenade.CityIndustrialModels;
using static BarPromenade.CityIndustrialPurpose;

namespace BarPromenade
{
    internal sealed partial class CityIndustrialLife
    {
        private CityStreetVisit.Actor actor;
        private Transform moving, wheel, rearWheel, flap, parcel;
        private float start, end, phaseOffset;

        private void BuildStation()
        {
            Station = Node(fittings, "Work bay", Layout.Bay);
            start = (float)(Layout.Opens / GameTimeState.GameMinutesPerRealSecond);
            end = (float)((Layout.Opens + CityResidentWorkday.ShiftLength) / GameTimeState.GameMinutesPerRealSecond);
            phaseOffset = Layout.Key % 16;
            Transform Part(string name, float x = 0, float y = 0, float z = 0) =>
                Place(Station, name, area, new Vector3(x,y,z));
            // Leave the metal stock racks and the open centre of the through bay alone.
            if (Layout.Purpose is not (RepairWorkshop or MetalWorkshop))
                Part(area.ToString());
            switch (Layout.Purpose)
            {
                case MetalWorkshop:
                    if (TryGetComponent<CityFacadeLife>(out var shop) && shop.IsWorkshop)
                        moving = Node(Station,"Hoist contact",CityMetalWorkshop.WindowLocal-Layout.Bay);
                    break;
                case DryWarehouse:
                    Part("Rack");
                    moving = Part("Case");
                    if (Layout.Receiving?.Carrier == true)
                    {
                        parcel = Place(moving, "Contents", area);
                        parcel.localRotation = Quaternion.Euler(0,90,0);
                    }
                    break;
                case ColdStorage:
                    Part("Drain", 0,0,.375f);
                    moving = Part("Trolley");
                    wheel = Place(moving,"Castors",area,new Vector3(.404f,.077f,0));
                    rearWheel = Place(moving,"Castors",area,new Vector3(-.404f,.077f,0));
                    break;
                case RepairWorkshop:
                    Station.localRotation = Quaternion.Euler(0,180,0);
                    Part("ShopWall");
                    Part("Lathe");
                    moving = Part("Slide");
                    Part("Stock", 3.82f,0,.51f);
                    break;
                case PackagingWorkshop:
                    Part("Pack");
                    Part("PackTimber");
                    Part(Layout.RepairCases ? "Stitched" : "Case",0,.908f);
                    if (Layout.RepairCases && Layout.Connection == null) Part("ReturnLid",0,1.355f);
                    moving = Part("Clamp");
                    if (Layout.Connection?.Carrier == true)
                    {
                        parcel = Part("Contents",0,.908f);
                        parcel.localRotation = Quaternion.Euler(0,90,0);
                    }
                    break;
                case BoilerHouse:
                    Part("Valve");
                    moving = Part("Tap",-.41f,1.14f,.416f);
                    break;
                case CompressorHouse:
                    Part("Pressure");
                    moving = Part("Needle",0,.774f,-.098f);
                    wheel = Part("Drive",0,.246f,.025f);
                    break;
                case RepairGarage:
                    Part("Skids");
                    Part("Jack",0,.014f);
                    moving = Part("Lift");
                    wheel = Place(moving,"Tyre",area,Vector3.up*.412f);
                    Part("Stock",-1.25f);
                    break;
            }
            if (Layout.Purpose is ColdStorage or MetalWorkshop or DryWarehouse or RepairGarage)
            {
                float h = Layout.Purpose == ColdStorage ? 3.92f : Layout.Purpose == MetalWorkshop ? 3.18f : 3.54f;
                flap = Place(Part("Baffle",0,h,.34f),"Flap",area);
            }
        }

        private void StopWorker()
        {
            if (actor == null || !actor.Body || !actor.Body.gameObject.activeSelf) return;
            actor.Body.ReleaseAnimation();
            actor.Body.gameObject.SetActive(false);
        }

        private void SampleStation(double minute, float seconds, float range, Vector3 flow, bool paused)
        {
            if (flap)
            {
                float draft = Vector3.Dot(flow, transform.forward);
                flap.localRotation = Quaternion.Euler(Mathf.Clamp(draft * (9f+4f*Mathf.Sin(4.5f*seconds+phaseOffset)), -23f,23f),0,0);
            }
            if (Layout.Purpose == MetalWorkshop)
            {
                // The glazed room sets the profile down at second 23 in its 80-second cycle.
                if (moving)
                {
                    float phase = Mathf.Repeat(seconds-1920,80);
                    Contact(moving,1,seconds is >= 1920 and < 3840 && phase >= 23 && phase-(seconds-lastTime) < 23,
                        range,seconds,paused,false);
                }
                return;
            }
            bool work = Layout.Working(minute);
            bool staff = work && Layout.Worker != null && range < (Staffed ? 24*24 : 21*21);
            if (staff)
            {
                if (actor == null)
                {
                    actor = new CityStreetVisit.Actor(Station, Layout.Worker);
                    actor.Body.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                if (!actor.Body.gameObject.activeSelf) actor.Body.gameObject.SetActive(true);
            }
            else StopWorker();

            // Hand tools stay parked without an operator. Motors and the
            // powered roller table continue independently of presentation LOD.
            float t = work ? Mathf.Repeat(seconds-start+phaseOffset, 16f) : 0;
            float stroke = Ramp(1,4,t) * Ramp(10,6,t);
            float reach = Ramp(0,1,t) * Ramp(12,10,t);
            float manual = Layout.Worker != null ? stroke : 0;
            float speed = Mathf.Abs(Ramp(1,4,t+.04f)*Ramp(10,6,t+.04f)-stroke) * 25;
            float impact = 4f;
            int sound = 1;
            Vector3 right, left;
            switch (Layout.Purpose)
            {
                case DryWarehouse:
                    if (parcel)
                    {
                        var link = Layout.Receiving;
                        float cycle = link.Phase(minute);
                        stroke = Ramp(3,4,cycle)*Ramp(5.99f,5,cycle);
                        SetParcel(link.Payload(minute) == CityIndustrialPlan.Cargo.Receiving);
                        impact = 4;
                        t = cycle;
                    }
                    moving.localPosition = new Vector3(Mathf.Lerp(-.95f,.95f,stroke),.678f,0);
                    right = moving.localPosition + new Vector3(.383f,.334f,.186f);
                    left = right - Vector3.forward*.364f;
                    if (staff)
                    {
                        float catchWeight = Ramp(.83f,1,stroke);
                        actor.Pose(new Vector3(1.739f,0,0),-90,seconds,0,.34f*stroke,
                            right,catchWeight > 0 ? right : null,catchWeight > 0 ? left : null,catchWeight);
                    }
                    sound = 2;
                    break;
                case ColdStorage:
                    float x = Mathf.Lerp(.31f,-.71f,manual);
                    moving.localPosition = Vector3.right*x;
                    wheel.localRotation = rearWheel.localRotation = Quaternion.Euler(0,0,-x/.077f*Mathf.Rad2Deg);
                    right = new Vector3(x+.404f,.9f,.162f);
                    if (staff) actor.Pose(new Vector3(x+.871f,0,0),-90,seconds,speed,.37f,
                        moving.localPosition+Vector3.up*.55f,right,right-Vector3.forward*.324f);
                    break;
                case RepairWorkshop:
                    moving.localPosition = new Vector3(Mathf.Lerp(-.232f,.014f,manual),.91f,0);
                    left = moving.localPosition + new Vector3(0,.09f,.18f);
                    if (staff) actor.Pose(new Vector3(-.769f,0,.22f),90,seconds,0,.28f+.12f*manual,
                        left,new Vector3(-.44f,1.17f,-.083f),left,.93f);
                    sound = 0;
                    break;
                case PackagingWorkshop:
                    if (parcel) SetParcel(Layout.Connection.Payload(minute) == CityIndustrialPlan.Cargo.Packing);
                    float press = manual * (.88f + .12f*Mathf.Cos((t-4)*4));
                    float top = Layout.RepairCases && !parcel ? 1.442f : 1.355f;
                    moving.localPosition = new Vector3(.223f,top,0);
                    moving.localRotation = Quaternion.Euler(0,0,Layout.Worker != null ? 16f*(1-press) : 0);
                    right = moving.localPosition + moving.localRotation * new Vector3(.201f,.142f,0);
                    left = new Vector3(.38f,1.267f,-.21f);
                    if (staff) actor.Pose(new Vector3(.83f,0,.107f),-90,seconds,0,.12f*reach,right,right,left,
                        1f);
                    sound = Layout.RepairCases ? 0 : 2;
                    break;
                case BoilerHouse:
                    moving.localRotation = Quaternion.Euler(0,0,88*manual-44);
                    right = moving.localPosition + moving.localRotation * Vector3.right*.21f;
                    if (staff) actor.Pose(new Vector3(.219f,0,.215f),-81,seconds,0,.158f,
                        right,right,new Vector3(-.36f,1.39f,.211f),.96f);
                    sound = 3;
                    break;
                case CompressorHouse:
                    wheel.localRotation = Quaternion.Euler(0,0,RotorAngle(seconds,start,end,275));
                    moving.localRotation = Quaternion.Euler(0,0,work ? Mathf.Lerp(55,-69,stroke) : 83);
                    right = moving.localPosition + new Vector3(.168f,.04f,0);
                    if (staff) actor.Pose(new Vector3(.68f,0,.122f),-90,seconds,0,.23f+.34f*reach,
                        moving.localPosition,right,null,reach);
                    sound = 3;
                    impact = 6;
                    break;
                case RepairGarage:
                    moving.localPosition = Vector3.up * Mathf.Lerp(.45f,.742f,manual);
                    wheel.localRotation = Quaternion.Euler(0,0,170*manual);
                    right = moving.localPosition + new Vector3(.43f,.22f,.14f);
                    if (staff) actor.Pose(new Vector3(.854f,0,.105f),-90,seconds,0,.63f-.33f*manual,
                        right,right,moving.localPosition+new Vector3(.296f,.445f,-.039f));
                    break;
            }
            bool automatic = Layout.Purpose is DryWarehouse or CompressorHouse;
            float elapsed = (seconds-lastTime) * (Layout.Receiving?.Carrier == true ? (float)GameTimeState.GameMinutesPerRealSecond : 1);
            Contact(moving,sound,work && (automatic || staff) && t >= impact && t-elapsed < impact,
                range,seconds,paused,false);
        }

        private void SetParcel(bool present)
        {
            if (present != parcel.gameObject.activeSelf) parcel.gameObject.SetActive(present);
        }
    }
}
