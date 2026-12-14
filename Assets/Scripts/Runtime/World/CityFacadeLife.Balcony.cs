using UnityEngine;
using static BarPromenade.CityFacadeLifePlan;

namespace BarPromenade
{
    public sealed partial class CityFacadeLife
    {
        private Vector2Int cell;
        private Transform balcony, towel, pitcher;
        private CityBalconyDoor door;
        public int ChoreMinute
        {
            get
            {
                int period = role == 3 ? 168 : 119;
                for (int minute = 610; minute < 665; ++minute)
                {
                    float work = Mathf.Repeat((float)(minute/GameTimeState.GameMinutesPerRealSecond) + key%103, period);
                    if (work >= 9 && work < 14) return minute;
                }
                return 632;
            }
        }
        private MaterialPropertyBlock dye;
        private Renderer towelSurface;
        private int lastDay = -1;
        private static readonly Vector3 Threshold = new(-.48f,0,-.68f);
        private static readonly Vector3 Rail = new(.18f,1.015f,.505f);

        private void BuildBalcony()
        {
            balcony = Group(details, "Household", deck.LocalNpcDock);
            door = new CityBalconyDoor(balcony, Threshold, cell, deck.StableId, true);
            MakeResident(balcony, role switch
            {
                0 => "city.facade.line.0", 1 => "city.facade.line.1",
                2 => "city.facade.rail.0", _ => "city.facade.rail.1"
            });
            if (role == 3)
            {
                var pot = Part(balcony, "Pot", "SteelRust", Rail + new Vector3(.06f,.014f,-.025f));
                Part(pot, "Leaves", "Steel");
                pitcher = Part(balcony, "Pitcher", "SteelService");
            }
            else
            {
                towel = Part(balcony, "Linen", "Fabric");
                Part(towel, "Border", "SteelService");
                dye = new MaterialPropertyBlock();
                towelSurface = towel.GetComponentInChildren<MeshRenderer>();
            }
        }

        private static bool LaundryOut(long slot)
        {
            if ((slot % 16 + 16)%16 is <4 or >=14) return false;
            WeatherKind kind = GameSessionState.DebugWeatherOverride ??
                GameWeatherRules.EvaluateSlotKind(GameSessionState.CitySeed,slot);
            return kind is WeatherKind.LightRain or WeatherKind.Clear;
        }

        private void SampleBalcony(float seconds, float rain, Vector3 flow, float distance)
        {
            int today = GameSessionState.GameDayIndex;
            if (towel && today != lastDay)
            {
                lastDay = today;
                Color towelTint = ((today+role)%3) switch
                {
                    0 => new Color(.54f,.48f,.39f), 1 => new Color(.45f,.54f,.54f), _ => new Color(.59f,.58f,.53f)
                };
                dye.SetColor("_BaseColor", towelTint);
                towelSurface.SetPropertyBlock(dye);
            }

            // Start gathering on the approach of a downpour. The two households
            // stagger their work. Absolute phase also covers reloads and jumps.
            const float slotSeconds = (float)(GameWeatherRules.SlotMinutes/GameTimeState.GameMinutesPerRealSecond);
            float time = seconds + 12f - role * 4f;
            long slot = (long)(today*16 + Mathf.FloorToInt(time/slotSeconds));
            bool before = LaundryOut(slot-1), after = LaundryOut(slot);
            float t = Mathf.Repeat(time,slotSeconds);
            bool gathering = before && !after;
            bool change = before != after && t < 25f;
            bool daylight = seconds >= 1440f && seconds < 5040f;
            bool visit = change;
            if (!change)
            {
                // Short visits to straighten a draped sheet. The other two
                // households shake out a blanket and tend a flower pot.
                t = Mathf.Repeat(seconds + key % 103,role == 3 ? 168f : 119f);
                visit = t < 25f && daylight && (role == 3 || (after && rain < .8f));
            }
            if (role >= 2 && change) visit = daylight && role == 3;
            bool outside = visit && distance <= 34f*34f;
            if (actor.gameObject.activeSelf != outside) actor.gameObject.SetActive(outside);
            if (pitcher && pitcher.gameObject.activeSelf != outside) pitcher.gameObject.SetActive(outside);
            float wind = flow.magnitude;
            float ripple = wind*(3f+Mathf.Sin(seconds*4.9f+role)*3f);
            bool clothAtRest = role < 2 && after;
            if (!outside)
            {
                door.SetOpen(0f);
                if (towel)
                {
                    if (towel.gameObject.activeSelf != clothAtRest) towel.gameObject.SetActive(clothAtRest);
                    towel.SetLocalPositionAndRotation(Rail, Quaternion.Euler(-ripple,0,0));
                    towel.localScale = Vector3.one;
                }
                return;
            }

            bool carriesOut = role == 2 || (change && !gathering);
            bool takesBack = role == 2 || (change && gathering);
            float approach = Ramp(2.2f,4.7f,t)*Ramp(22.8f,20.3f,t);
            float railWeight = Ramp(4.7f,6,t)*Ramp(20.3f,19f,t);
            float turn = Ramp(18.45f,20.15f,t);
            float doors = Ramp(.8f,2.35f,t)*Ramp(5.9f,4.8f,t)+Ramp(18.8f,20.3f,t)*Ramp(24.8f,23.55f,t);
            door.SetOpen(doors);
            Vector3 inside = Threshold + new Vector3(.04f,0,-.78f);
            Vector3 foot = Vector3.Lerp(inside,Threshold+new Vector3(.045f,0,.483f),approach);
            foot = Vector3.Lerp(foot,new Vector3(.18f,0,.038f),railWeight);
            foot += Vector3.right * (.91f*Ramp(22.8f,23.85f,t));
            actor.transform.SetLocalPositionAndRotation(foot,Quaternion.Euler(0,turn*180f,0));
            float walk = t is >2.2f and <6f or >19f and <23.85f ? .62f : 0f;
            float action = Ramp(6,8,t)*Ramp(18.5f,16,t);
            float reach = Ramp(5.9f,6.9f,t)*Ramp(19f,18f,t);
            Vector3 right, left;
            float grip;
            if (role == 3)
            {
                float pour = Ramp(9,11,t)*Ramp(15,13,t);
                float height = Mathf.Lerp(1.08f,1.43f,action);
                Vector3 rest = actor.transform.TransformPoint(new Vector3(.045f,height,.305f));
                pitcher.SetPositionAndRotation(Vector3.Lerp(rest,balcony.TransformPoint(new Vector3(.25f,1.46f,.272f)),action),
                    actor.transform.rotation*Quaternion.Euler(51f*pour,0,0));
                right = pitcher.TransformPoint(new Vector3(0,0,-.13f));
                left = pitcher.TransformPoint(new Vector3(-.059f,-.117f,.029f));
                grip = 1f;
            }
            else
            {
                if (!towel.gameObject.activeSelf) towel.gameObject.SetActive(true);
                float shake = Mathf.Sin(t*5.55f) * action;
                float hold = role == 2 ? action : carriesOut ? Ramp(10,7,t) : takesBack ? Ramp(10,13,t) : 0f;
                float carried = carriesOut && takesBack ? 1-action : hold;
                float raise = role == 2 ? 1f : Mathf.Max(carried, action*.5f);
                Vector3 handPoint = actor.transform.TransformPoint(new Vector3(0,1.11f,.29f));
                Vector3 edge = balcony.TransformPoint(Rail + new Vector3(0,.315f+.145f*shake,.068f+.043f*shake));
                Vector3 top = Vector3.Lerp(balcony.TransformPoint(Rail), edge, raise);
                top = Vector3.Lerp(top,handPoint,carried);
                towel.SetPositionAndRotation(top,Quaternion.Slerp(balcony.rotation,actor.transform.rotation,carried)*Quaternion.Euler(
                    -ripple-10f*shake,0,shake*4));
                towel.localScale = new Vector3(1-.48f*carried,1-.38f*carried,1);
                right = towel.TransformPoint(new Vector3(.262f,0,0));
                left = towel.TransformPoint(new Vector3(-.262f,0,0));
                grip = Mathf.Max(reach,carried);
            }
            ContactPose(t,walk,grip*railWeight*14f,right,left,grip);
            float latch = Ramp(.1f,.96f,t)*Ramp(3,2.1f,t)+Ramp(18.65f,19.4f,t)*Ramp(21,20.2f,t);
            if (latch>0f) actor.ApplyHandContacts(door.Handle,null,latch);
        }
    }
}
