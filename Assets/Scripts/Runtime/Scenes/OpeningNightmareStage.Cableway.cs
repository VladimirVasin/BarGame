using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        [System.Serializable]
        private sealed class CablewayLayout
        {
            public float lane, arrival, departure, otherStart, floor, grade, gripHeight, wheelZ, rollerRadius;
            public float[] stations;
            public float CableY(float z) => floor + (arrival-z)*grade + gripHeight;
        }

        private CablewayLayout line;
        private Transform bullwheel, roller, partySet, lamp, stream, stain, windowSkirt;
        private Transform[] rollers;
        private AudioSource rollerKnock;
        private OpeningCabinParty party;
        private float previousTravel;
        internal Transform ArrivingCar => car;
        internal Transform DescendingCar => returnCar;
        internal OpeningCabinParty PassingParty => party;

        private void CreateLinePivots()
        {
            windowSkirt = Pivot(car,"Window sill",Vector3.zero);
            bullwheel = Pivot(set,"Station bullwheel",Vector3.zero);
            roller = Pivot(set,"Guide roller",Vector3.zero);
            partySet = Pivot(set,"Cabin party",Vector3.zero);
            lamp = Pivot(partySet,"Amber saloon lamp",Vector3.zero);
            stream = Pivot(partySet,"Missed pour",Vector3.zero);
            stain = Pivot(partySet,"Wet deck",Vector3.zero);
        }

        private Transform LinePartOwner(string role) => role switch
        {
            "Wheel" => bullwheel, "Roller" => roller, "PartyLamp" => lamp,
            "Pour" => stream, "Spill" => stain, "Saloon" => partySet, "WindowSkirt" => windowSkirt,
            _ => ShaftPartOwner(role)
        };

        private void AssembleCableway()
        {
            bullwheel.localPosition = new Vector3(-line.lane*.5f,line.CableY(line.wheelZ),line.wheelZ);
            rollers = new Transform[line.stations.Length*2];
            for (int i=0;i<rollers.Length;i++)
            {
                float z = line.stations[i/2];
                Transform guide = i == 0 ? roller : Object.Instantiate(roller,set,false);
                guide.localPosition = new Vector3(i%2 == 0 ? 0 : -line.lane,line.CableY(z)+line.rollerRadius,z);
                rollers[i] = guide;
            }
            var shoe = Pivot(car,"Roller contact above the roof",Vector3.up*line.gripHeight);
            rollerKnock = ShaftSound(shoe,RetroSfxId.BoothLatch,.70f);
            returnCar.name = "Descending party cabin";
            returnCar.Find(windowSkirt.name).localScale = new Vector3(1,.53f,1);
            partySet.SetParent(returnCar,false);
            lamp.localPosition = new Vector3(-.73f,2.06f,-.02f);
            Light light = LightAt("Amber bulb in passing cabin",Vector3.zero,new Color(1f,.76f,.54f),3.2f,1.65f);
            light.transform.SetParent(lamp,false);
            light.transform.localPosition = new Vector3(-.08f,-.13f,.07f);
            light.type = LightType.Spot;
            light.spotAngle = 112f;
            light.innerSpotAngle = 72f;
            light.transform.localRotation = Quaternion.LookRotation(new Vector3(.88f,-.62f,-.22f));
            party = new OpeningCabinParty(partySet,stream,stain);
        }

        private float PositionCars(float dock)
        {
            float travel = (line.arrival-line.departure)*dock;
            float z = line.departure+travel, otherZ = line.otherStart-travel;
            // Both jaws follow opposite branches of the same rope. The cabin
            // swings below its jaw; even the wheel-crossing jolt keeps that contact.
            float joint = Mathf.Clamp01((z-line.stations[1]) / 1.9f);
            float kick = Mathf.Sin(2*Mathf.PI*joint)*(1-joint);
            SetSuspendedPose(car,0,z,Quaternion.Euler(0,0,kick*1.8f));
            SetSuspendedPose(returnCar,-line.lane,otherZ,Quaternion.Euler(0,180,1.2f*Mathf.Sin(travel*.6f)));
            float length = travel*Mathf.Sqrt(1+line.grade*line.grade);
            float incline = Mathf.Atan(line.grade)*Mathf.Rad2Deg;
            bullwheel.localRotation = Quaternion.Euler(incline,0,0) *
                Quaternion.AngleAxis(-length/(line.lane*.5f)*Mathf.Rad2Deg,Vector3.up);
            float angle = length/line.rollerRadius*Mathf.Rad2Deg;
            for (int i=0;i<rollers.Length;i++)
                rollers[i].localRotation = Quaternion.AngleAxis(i%2 == 0 ? -angle : angle,Vector3.right);
            foreach (float station in line.stations)
                if (line.departure+previousTravel < station && z >= station) rollerKnock.Play();
            previousTravel = travel;
            party.Sample(elapsed,otherZ-z);
            return kick;
        }

        private void SetSuspendedPose(Transform cabin, float x, float z, Quaternion rotation)
        {
            Vector3 jaw = new(x,line.CableY(z),z);
            cabin.SetLocalPositionAndRotation(jaw-rotation*(Vector3.up*line.gripHeight),rotation);
        }
    }
}
