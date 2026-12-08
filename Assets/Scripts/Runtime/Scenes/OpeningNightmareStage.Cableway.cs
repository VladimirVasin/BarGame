using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        [System.Serializable]
        private sealed class CablewayLayout
        {
            public float lane, arrival, departure, otherStart, floor, grade, gripHeight, wheelZ, rollerRadius;
            public float weightY, weightZ, idlerRadius;
            public Vector3 braceGrip;
            public float[] stations, profileZ, profileY;
            // Scaling the sag in the inclined bay moves a knot slightly along Z.
            // Intersect the same deformed chord as the visible jaw.
            public float GripY(float z, float extraSag)
            {
                float prevZ = profileZ[0], prevY = profileY[0];
                for (int i=1; i<profileZ.Length; i++)
                {
                    float end = profileZ[i], height = profileY[i];
                    if (end > stations[1] && end < stations[2])
                    {
                        float offset = extraSag*(height-CableY(end))/(1+grade*grade);
                        end += offset*grade;
                        height += offset;
                    }
                    if (z <= end)
                        return Mathf.Lerp(prevY,height,Mathf.InverseLerp(prevZ,end,z));
                    prevZ = end;
                    prevY = height;
                }
                return CableY(z);
            }

            public float CableY(float z) => floor + (arrival-z)*grade + gripHeight;
        }

        private CablewayLayout line;
        private Transform bullwheel, roller, partySet, lamp, stream, stain, hanger;
        private Transform pitLamp, shoeTongue, drinkerFace, loverFace, witnessFace, cheekFold;
        private Transform crosshead, tangent, ballast, haul, tail, idler;
        private Transform arrivingSpan, descendingSpan;
        private Transform[] rollers;
        private Light grateLight;
        private AudioSource farCreak, nearCreak, weightStop, glassKnock;
        private AudioSource shoeStrike, floorStrike;
        private int lastShoeBeat;
        private float previousRideTime;
        private float partyCueStart;
        private float PassTime => elapsed-partyCueStart;
        private float StationTime => elapsed-(AlightStart-27.5f);
        private AnimationCurve ropeTravel;
        private bool departed, haulFinished;
        private const float EmptyHold = 2.8f, ReturnRun = 27f;

        private AudioSource rollerKnock;
        private OpeningCabinParty party;
        private float previousTravel;
        internal Transform ArrivingCar => car;
        internal Transform DescendingCar => returnCar;
        internal OpeningCabinParty PassingParty => party;

        private void CreateLinePivots()
        {
            hanger = Pivot(car,"Jaw and hanger",Vector3.zero);
            returnCar = Pivot(set,"Descending party cabin",Vector3.zero);
            bullwheel = Pivot(set,"Station bullwheel",Vector3.zero);
            arrivingSpan = Pivot(set,"Loaded rope span",Vector3.zero);
            crosshead = Pivot(set,"Sliding return carriage",Vector3.zero);
            tangent = Pivot(set,"Terminal rope spans",Vector3.zero);
            ballast = Pivot(set,"Guided counterweight",Vector3.zero);
            haul = Pivot(set,"Horizontal tension lead",Vector3.zero);
            tail = Pivot(set,"Vertical tension lead",Vector3.zero);
            idler = Pivot(set,"Tension sheave",Vector3.zero);
            roller = Pivot(set,"Guide roller",Vector3.zero);
            partySet = Pivot(returnCar,"Cabin party",Vector3.zero);
            lamp = Pivot(partySet,"Amber saloon lamp",Vector3.zero);
            stream = Pivot(partySet,"Missed pour",Vector3.zero);
            stain = Pivot(partySet,"Wet deck",Vector3.zero);
            pitLamp = Pivot(partySet,"Inspection lamp under grating",Vector3.zero);
            shoeTongue = Pivot(returnCar,"Loose door shoe",Vector3.zero);
            drinkerFace = Pivot(partySet,"Drinker face",Vector3.zero);
            loverFace = Pivot(partySet,"Partner face",Vector3.zero);
            witnessFace = Pivot(partySet,"Standing passenger face",Vector3.zero);
            cheekFold = Pivot(partySet,"Joined cheeks",Vector3.zero);
        }

        private Transform LinePartOwner(string role) => role switch
        {
            "Wheel" => bullwheel, "Roller" => roller, "PartyLamp" => lamp,
            "Flex" => arrivingSpan, "Return" => crosshead, "Ballast" => ballast, "Tangent" => tangent,
            "Haul" => haul, "Tail" => tail, "Idler" => idler,
            "Pour" => stream, "Spill" => stain, "Saloon" => partySet, "WindowSkirt" => car,
            "Hanger" => hanger, "Cage" => returnCar, "Shoe" => shoeTongue, "PitLamp" => pitLamp,
            "Drinker" => drinkerFace, "Lover" => loverFace, "Witness" => witnessFace, "Cheek" => cheekFold,
            _ => ShaftPartOwner(role)
        };

        private void AssembleCableway()
        {
            float length = line.arrival-line.departure;
            float meet = (line.otherStart-line.departure)*.5f;
            const float brakingSeconds = 8f;
            float brakeStart = AlightStart-brakingSeconds;
            // Both cabins are already under way. Uniform braking at the platform
            // covers half as much rope as cruising for the same duration.
            float cruise = length/(brakeStart+.5f*brakingSeconds);
            ropeTravel = new AnimationCurve(new Keyframe(0,0,cruise,cruise),
                new Keyframe(brakeStart,brakeStart*cruise,cruise,cruise),
                new Keyframe(AlightStart,length,0,0));
            partyCueStart = meet/cruise-16.75f; // windows align during the cheek reveal
            bullwheel.localPosition = new Vector3(-line.lane*.5f,line.CableY(line.wheelZ),line.wheelZ);
            bullwheel.SetParent(crosshead,false);
            float lo = line.stations[1];
            arrivingSpan.localPosition = new Vector3(0,line.CableY(lo),lo);
            arrivingSpan.localRotation = Quaternion.Euler(Mathf.Atan(line.grade)*Mathf.Rad2Deg,0,0);
            descendingSpan = Object.Instantiate(arrivingSpan,set,false);
            descendingSpan.localPosition += Vector3.left*line.lane;
            float last = line.stations[line.stations.Length-1];
            tangent.localPosition = new Vector3(0,line.CableY(last),last);
            float top = line.CableY(line.wheelZ)+.67f;
            idler.localPosition = new Vector3(-line.lane*.5f,top,line.weightZ-line.idlerRadius);
            haul.localPosition = idler.localPosition + Vector3.up*line.idlerRadius;
            tail.localPosition = idler.localPosition + Vector3.forward*line.idlerRadius;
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
            Object.Instantiate(hanger,returnCar,false);
            shoeTongue.localPosition = new Vector3(-.87f,-.10f,.55f);
            pitLamp.localPosition = new Vector3(-.46f,-.09f,-.28f);
            lamp.localPosition = new Vector3(-.61f,2.055f,-1.23f);
            Light eaveLight = LightAt("Amber bulb in passing cabin",Vector3.zero,new Color(1f,.78f,.57f),3.1f,2.45f);
            eaveLight.transform.SetParent(lamp,false);
            eaveLight.transform.localPosition = new Vector3(0,-.075f,0);
            eaveLight.type = LightType.Spot;
            eaveLight.spotAngle = 116f;
            eaveLight.innerSpotAngle = 76f;
            eaveLight.transform.localRotation = Quaternion.LookRotation(new Vector3(.55f,-.74f,.64f));
            grateLight = LightAt("Light through the grating",Vector3.zero,new Color(.85f,.88f,.68f),3.15f,2.8f);
            grateLight.transform.SetParent(pitLamp,false);
            grateLight.transform.localPosition = new Vector3(0,-.202f,0);
            grateLight.transform.localRotation = Quaternion.LookRotation(new Vector3(.35f,1,-.08f));
            grateLight.type = LightType.Spot;
            grateLight.spotAngle = 88f;
            grateLight.innerSpotAngle = 65f;
            grateLight.shadows = LightShadows.Hard;
            grateLight.shadowNearPlane = .055f;
            grateLight.shadowBias = .015f;
            grateLight.shadowNormalBias = .015f;
            var weightLamp = LightAt("Counterweight inspection lamp",
                new Vector3(-line.lane*.5f+.48f,2.98f,line.weightZ-.35f),new Color(.94f,.77f,.54f),3.8f,3.2f);
            weightLamp.type = LightType.Spot;
            weightLamp.spotAngle = 78;
            weightLamp.innerSpotAngle = 44;
            weightLamp.transform.localRotation = Quaternion.LookRotation(new Vector3(-.48f,-1.49f,.35f));
            party = new OpeningCabinParty(partySet,stream,stain,line.braceGrip,
                drinkerFace,loverFace,witnessFace,cheekFold);
            farCreak = ShaftSound(Pivot(returnCar,"Strained hanger",Vector3.up*2.68f),RetroSfxId.RopeCreak,.95f);
            nearCreak = ShaftSound(shoe,RetroSfxId.RopeCreak,.72f);
            farCreak.pitch = nearCreak.pitch = .61f;
            farCreak.minDistance = 4.5f;
            weightStop = ShaftSound(ballast,RetroSfxId.RefrigeratorThunk,.70f);
            glassKnock = ShaftSound(party.LooseBottle,RetroSfxId.BottleOnWood,.72f);
            shoeStrike = ShaftSound(shoeTongue,RetroSfxId.BoothLatch,.82f);
            floorStrike = ShaftSound(Pivot(car,"Knock beneath the floor",Vector3.down*.19f),
                RetroSfxId.BoothLatch,.59f);
            shoeStrike.pitch = floorStrike.pitch = .60f;
        }

        private void PositionCars(float travel)
        {
            float z = line.departure+travel, otherZ = line.otherStart-travel;
            float joint = Mathf.Clamp01((z-line.stations[1])/1.9f);
            float kick = Mathf.Sin(2*Mathf.PI*joint)*(1-joint);
            float pass = PassTime;
            float tip = 3f*Ramp(pass,12,14) + 9f*Ramp(pass,14.3f,16.4f)
                - 13.4f*Ramp(pass,16.6f,19.6f) + 1.4f*Ramp(pass,19.6f,21.6f);
            float dock = StationTime;
            float floorJolt = Mathf.Sin((dock-27.05f)*32f)*Ramp(dock,27.05f,27.13f)*(1-Ramp(dock,27.13f,27.65f));
            MoveLine(travel,kick*1.8f+floorJolt*.85f,.7f*Mathf.Sin(travel*.6f)-tip);
            PositionTensionGear();
            if (Crossed(partyCueStart+12.7f) || Crossed(partyCueStart+14.3f)) farCreak.Play();
            if (Crossed(partyCueStart+14.75f)) glassKnock.Play();
            if (Crossed(partyCueStart+22.7f)) nearCreak.Play();
            if (Crossed(partyCueStart+30f)) floorStrike.Play();
            if (Crossed(AlightStart-.45f)) weightStop.Play();
            previousRideTime = elapsed;
            float gap = otherZ-z;
            float lit = 1-Ramp(Mathf.Abs(gap),8,17);
            grateLight.enabled = lit > .001f;
            grateLight.intensity = 2.8f*lit;
            float swing = Mathf.Sin(pass*2.35f)*12f-tip*1.4f;
            pitLamp.localRotation = Quaternion.Euler(swing*.4f,0,swing);
            lamp.localRotation = Quaternion.Euler(-12f*Ramp(gap,-1,-7),0,Mathf.Sin(pass*2.35f)*4);
            // The worn shoe lifts between joints, then strikes its stop at the next joint.
            float joints = travel/1.35f;
            shoeTongue.localRotation = Quaternion.Euler(-19f+57f*Mathf.Sin(Mathf.PI*Mathf.Repeat(joints,1)),0,0);
            int beat = Mathf.FloorToInt(joints);
            if (beat != lastShoeBeat && Mathf.Abs(gap) < 24) shoeStrike.Play();
            lastShoeBeat = beat;
            // The fold pass precedes transparent glass and drink surfaces. Retire the
            // saloon as a unit only on the opaque side of the bank, including its lamp.
            bool inView = Mathf.Abs(gap)<40f;
            if (partySet.gameObject.activeSelf != inView) partySet.gameObject.SetActive(inView);
            if (inView) party.Sample(Mathf.Max(0,pass),gap,car.TransformPoint(new Vector3(0,1.29f,-.14f)));
        }

        private void LeavePlatform()
        {
            if (haulFinished) return;
            rail.localRotation = Quaternion.Euler(0,0,85*(1-Ramp(elapsed,.35f,EmptyHold-.25f)));
            if (elapsed <= EmptyHold) return;
            float t = Mathf.Clamp01((elapsed-EmptyHold)/ReturnRun);
            float length = line.arrival-line.departure;
            // Reversible haul rope: by the middle of the return run both cabins are
            // inside the same dense bank when seen from the traversable platform.
            float travel = Mathf.Lerp(length,(line.otherStart-line.departure)*.5f,Mathf.SmoothStep(0,1,t));
            MoveLine(travel,0,0);
            if (!departed) { cable.Play(); departed = true; }
            cable.volume = .53f*Ramp(t,0,.13f)*(1-Ramp(t,.72f,1));
            if (t >= 1) { cable.Stop(); haulFinished = true; }
        }

        private void MoveLine(float travel, float arrivingRoll, float descendingRoll)
        {
            float z = line.departure+travel;
            SetSuspendedPose(car,arrivingSpan,0,z,Quaternion.Euler(0,0,arrivingRoll));
            SetSuspendedPose(returnCar,descendingSpan,-line.lane,line.otherStart-travel,Quaternion.Euler(0,180,descendingRoll-1.4f));
            float length = travel*Mathf.Sqrt(1+line.grade*line.grade);
            float incline = Mathf.Atan(line.grade)*Mathf.Rad2Deg;
            bullwheel.localRotation = Quaternion.Euler(incline,0,0) *
                Quaternion.AngleAxis(-length/(line.lane*.5f)*Mathf.Rad2Deg,Vector3.up);
            float angle = length/line.rollerRadius*Mathf.Rad2Deg;
            for (int i=0;i<rollers.Length;i++)
                rollers[i].localRotation = Quaternion.AngleAxis(i%2 == 0 ? -angle : angle,Vector3.right);
            foreach (float station in line.stations)
                if ((line.departure+previousTravel < station && z >= station) ||
                    (line.departure+previousTravel > station && z <= station)) rollerKnock.Play();
            previousTravel = travel;
        }

        private bool Crossed(float time) => previousRideTime < time && elapsed >= time;

        private void PositionTensionGear()
        {
            float lift = .24f*Ramp(StationTime,24.2f,26.3f) - .24f*Ramp(StationTime,26.76f,27.05f);
            float x = -line.lane*.5f;
            ballast.localPosition = new Vector3(x,line.weightY+lift,line.weightZ);
            crosshead.localPosition = new Vector3(0,lift*line.grade,-lift);
            float span = line.wheelZ-line.stations[line.stations.Length-1];
            float stretch = (span-lift)/span;
            tangent.localScale = new Vector3(1,stretch,stretch);
            // Both leads stay tangent to the fixed idler. Rising ballast pays
            // rope out horizontally and draws the return wheel down its guides.
            float lead = haul.localPosition.z-(line.wheelZ+.25f);
            haul.localScale = new Vector3(1,1,1+lift/lead);
            haul.localRotation = Quaternion.Euler(Mathf.Atan2(lift*line.grade,lead+lift)*Mathf.Rad2Deg,0,0);
            tail.localScale = new Vector3(1,1-lift/(tail.localPosition.y-line.weightY),1);
            idler.localRotation = Quaternion.AngleAxis(-lift/line.idlerRadius*Mathf.Rad2Deg,Vector3.right);
        }

        private void SetSuspendedPose(Transform cabin, Transform span, float x, float z, Quaternion rotation)
        {
            float u = Mathf.InverseLerp(line.stations[1],line.stations[2],z);
            float extraSag = 3.8f*u*(1-u);
            span.localScale = new Vector3(1,1+extraSag,1);
            Vector3 jaw = new(x,line.GripY(z,extraSag),z);
            cabin.SetLocalPositionAndRotation(jaw-rotation*(Vector3.up*line.gripHeight),rotation);
        }
    }
}
