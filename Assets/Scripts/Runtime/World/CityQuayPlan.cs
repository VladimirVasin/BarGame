using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The bank datum, not the road grid, owns every joint and railing contact.</summary>
    internal sealed class CityQuayPlan
    {
        internal enum Finish { Ashlar, Iron, Concrete, Paving }
        internal readonly struct Piece
        {
            internal readonly string Model;
            internal readonly Vector3 Centre, Size;
            internal readonly Quaternion Orientation;
            internal Piece(string model, Vector3 centre, Vector3 size, Quaternion orientation)
            {
                Model = model; Centre = centre; Size = size; Orientation = orientation;
            }
        }

        internal const int MaximumPieces = 2048;
        internal const float SectionLength = 52f;
        internal readonly Dictionary<(int, Finish), List<Piece>> Sections = new();
        internal int Count { get; private set; }
        private readonly CityRiverPlan river;
        private readonly float centreX, start, parkSouth, parkNorth, mouth, works;
        private readonly IReadOnlyList<Vector3> lamps;

        internal CityQuayPlan(CityLayout city, CityMountainBoundaryPlan mountain)
        {
            river = city.River;
            if (!river.IsEnabled) return;
            var channel = river.Segments[0].WaterBounds;
            centreX = channel.center.x;
            start = channel.yMin;
            foreach (var b in river.Bridges)
                switch (b.Definition.Style)
                {
                    case CityBridgeStyle.Mouth: mouth = b.DeckBounds.yMin; break;
                    case CityBridgeStyle.Works: works = b.DeckBounds.yMax; break;
                    case CityBridgeStyle.TimberPark:
                        parkSouth = parkNorth = b.DeckBounds.center.y;
                        foreach (var half in city.Park.Regions)
                        {
                            parkSouth = Mathf.Min(parkSouth, half.WalkableBounds.yMin);
                            parkNorth = Mathf.Max(parkNorth, half.WalkableBounds.yMax);
                        }
                        break;
                }
            lamps = CityRiverWorldBuilder.CreateQuayWallLampPositions(city);
            foreach (var bank in river.Promenades)
            {
                float edge = bank.WestBank ? channel.xMin : channel.xMax;
                foreach (var span in CityRiverWorldBuilder.QuayRailSpans(river, bank))
                    Run(bank, edge, span.Minimum, span.Maximum, false);
                if (mountain.HasRiverCave)
                {
                    var cave = mountain.RiverCave;
                    var extension = new CityRiverPromenadeDescriptor(bank.Id, bank.WestBank,
                        bank.WestBank ? cave.WestBankBounds : cave.EastBankBounds,
                        bank.WestBank ? cave.WestMouthBankY : cave.EastMouthBankY, bank.SouthY);
                    Run(extension, edge, extension.Bounds.yMin, extension.Bounds.yMax, true);
                }
            }
            foreach (var bridge in river.Bridges) Bridge(bridge);
            foreach (var landing in river.Landings) Landing(landing);
            foreach (var p in CityRiverWorldBuilder.CreatePromenadeLampPositions(city))
            {
                bool west = p.x < channel.center.x;
                Add(west ? "IronLampWest" : "IronLampEast", p + Vector3.up * (west ? 2.57f : 2.62f),
                    west ? new Vector3(.76f,.58f,.69f) : new Vector3(.63f,1.03f,.63f), Quaternion.identity, Finish.Iron);
            }
        }

        private void Add(string model, Vector3 centre, Vector3 size, Quaternion rotation, Finish finish)
        {
            if (++Count > MaximumPieces) throw new InvalidOperationException("Quay model budget exceeded.");
            var key = (Mathf.FloorToInt((centre.z - start) / SectionLength)*2 + (centre.x < centreX ? 0 : 1), finish);
            if (!Sections.TryGetValue(key, out var pieces)) Sections.Add(key, pieces = new List<Piece>());
            pieces.Add(new Piece(model, centre, size, rotation));
        }

        private bool ByLamp(float z, float edge)
        {
            foreach (var lamp in lamps)
                if (Mathf.Abs(z - lamp.z) < .85f && Mathf.Abs(edge - lamp.x) < 1f) return true;
            return false;
        }

        private void Run(CityRiverPromenadeDescriptor bank, float edge, float lo, float hi, bool cave)
        {
            float length = hi-lo;
            if (length < .02f) return;
            float facing = bank.WestBank ? 1f : -1f;
            float rail = edge - facing * CityRiverPlanner.QuayEdgeOffset;
            float grade = (bank.NorthY-bank.SouthY)/bank.Bounds.height;
            Quaternion upright = Quaternion.LookRotation(Vector3.right * facing);
            Quaternion pose = Quaternion.AngleAxis(-Mathf.Atan(grade)*Mathf.Rad2Deg, Vector3.right)*upright;
            float slope = Mathf.Sqrt(1f + grade*grade);
            Vector3 Point(float x, float z, float y) => new(x, bank.SampleTop(z)+y, z);
            int bays = Mathf.Max(1, Mathf.CeilToInt(length/2.8f));
            float pitch = length/bays;
            for (int i=0; i<=bays; i++)
            {
                float z = Mathf.Lerp(lo, hi, i/(float)bays);
                bool park = z >= parkSouth && z <= parkNorth;
                bool end = i == 0 || i == bays;
                bool pillar = !bank.WestBank && !park && (end || i%4==0);
                Add("IronPier",Point(rail,z,.50f),new Vector3(.136f,1f,.137f),upright,Finish.Iron);
                if (pillar || (end && z > mouth))
                    Add("StoneNewel",Point(rail,z,.535f),new Vector3(.328f,.907f,.328f),pose,Finish.Ashlar);
                else if (!park && (end || i%3==1))
                    Add("IronShoe",Point(rail,z,.351f),new Vector3(.246f,.439f,.236f),pose,Finish.Iron);
                if (i == bays) continue;
                float middle = z + pitch*.5f;
                bool open = middle >= parkSouth && middle <= parkNorth;
                // Top of each imported rail coincides with the shared elbow contact.
                Add(open ? "IronPark" : bank.WestBank ? "IronMill" : "IronCast",
                    Point(rail,middle,CityRiverWorldBuilder.QuayRailTop-(open ? .321f : .458f)),
                    new Vector3(pitch*slope,open ? .642f : .916f,.14f),pose,Finish.Iron);
            }

            // Separate panels avoid baking a repeated 300 m strip into either bank.
            int count = Mathf.Max(1,Mathf.RoundToInt(length/4.8f));
            float run = length/count;
            float inland = bank.WestBank ? bank.Bounds.xMin : bank.Bounds.xMax;
            float pathWidth = Mathf.Min(bank.Bounds.width, Mathf.Abs(inland-edge)-.942f);
            for (int i=0; i<count; i++)
            {
                float z = lo + (i+.5f)*run;
                bool garden = z >= parkSouth && z <= parkNorth;
                bool harbour = z > mouth-24f;
                bool service = bank.WestBank && !garden;
                bool end = i == 0 || i == count-1;
                bool byWorks = z < works+18f;
                bool landing = false;
                foreach (var l in river.Landings)
                    if (l.WestBank == bank.WestBank && Mathf.Abs(l.StairBounds.center.y-z) < run*.5f+2.4f)
                        landing = true;
                string front = harbour ? "StoneSea" : garden ? "StoneGarden" : service ? "StoneWorks" : "StoneTown";
                float width = run*slope-.011f;
                Add(front,Point(edge+facing*.037f,z,-1.042f),new Vector3(width,2.208f,.066f),pose,Finish.Ashlar);
                if (pathWidth > .35f)
                {
                    string pave = landing && !service ? "StonePavingSetts" : garden ? "StonePavingGarden" :
                        service ? "StonePavingWorks" : "StonePavingTown";
                    Add(pave,Point(inland+facing*pathWidth*.5f,z,-.011f),
                        new Vector3(width,pathWidth > 1f ? .044f : .037f,pathWidth-.014f),pose,Finish.Paving);
                }
                if (run<1.2f) continue;
                if (service && !harbour && !cave)
                {
                    Add("IronDuct",Point(edge+facing*.124f,z,-.339f),new Vector3(width,.19f,.165f),pose,Finish.Iron);
                    if ((i%4==1 || landing) && pathWidth>1.7f)
                        Add("IronHatch",Point(inland+facing*.74f,z,.006f),new Vector3(.76f,.049f,.56f),pose,Finish.Iron);
                }
                float pierZ = z + (i == 0 ? -1 : 1)*(run*.5f-.39f);
                if ((end || i%4==2) && !ByLamp(pierZ,edge))
                {
                    bool steel = service && byWorks && !cave;
                    Add(steel?"IronCorner":"StoneButtress",Point(edge+facing*.065f,pierZ,steel?-.969f:-1.054f),
                        steel ? new Vector3(.43f,1.21f,.18f) : new Vector3(.635f,2.23f,.23f),pose,
                        steel ? Finish.Iron : Finish.Ashlar);
                }
                if (!cave && !garden && i%3==(service?1:2) && !ByLamp(z,edge))
                    Add("IronGrille",Point(edge+facing*.093f,z,-.712f),new Vector3(.558f,.362f,.108f),pose,Finish.Iron);
            }
        }

        private void Bridge(CityRiverBridgeDescriptor b)
        {
            Rect span = b.SpanBounds;
            float deck = b.AverageY + CityStreetSurfacePlanner.RoadTop;
            for (int end = -1; end <= 1; end += 2)
            {
                float z = span.center.y + end*span.height*.5f;
                Quaternion face = Quaternion.LookRotation(Vector3.forward*end);
                if (b.Definition.Style == CityBridgeStyle.TimberPark)
                {
                    // Small bolted plates on the exposed tenons, below the timber deck.
                    const int bays = CityRiverDefinition.TimberRailingBays;
                    for (int i = 1; i < bays; i++)
                    {
                        float x = Mathf.Lerp(span.xMin+.07f,span.xMax-.07f,i/(float)bays);
                        Add("IronShoe",new Vector3(x,b.AverageY-.56f,span.center.y+end*1.398f),
                            new Vector3(.136f,.127f,.027f),face,Finish.Iron);
                    }
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                    if (b.Definition.Style == CityBridgeStyle.Works)
                        Add("IronCorner",new Vector3(span.center.x+side*span.width*.30f,deck-1.56f,z-.013f*end),
                            new Vector3(.47f,.57f,.09f),face,Finish.Iron);
                    else
                        Add("StoneButtress",new Vector3(span.center.x+side*(span.width*.5f-.21f),deck-1.54f,z+.089f*end),
                            new Vector3(.78f,1.2f,.177f),face,Finish.Ashlar);
            }
        }

        private void Landing(CityRiverLandingDescriptor l)
        {
            Rect floor = l.PlatformBounds;
            float side = l.WestBank ? 1f : -1f;
            float toward = l.DescentDirection.z;
            float back = l.WestBank ? floor.xMin : floor.xMax;
            float water = l.WestBank ? floor.xMax : floor.xMin;
            float terminal = floor.center.y+toward*floor.height*.5f;
            float height = l.UpperY-l.LowerY;
            Quaternion face = Quaternion.LookRotation(Vector3.right*side);
            bool industrial = l.BridgeStyle == CityBridgeStyle.Works;
            string stone = industrial ? (l.WestBank ? "StoneWorks":"StoneTown") : (l.WestBank ? "StoneSea":"StoneGarden");
            bool repair = industrial && l.WestBank;
            Add(repair ? "ConcreteCut" : stone,new Vector3(back+side*.014f,l.LowerY+height*.5f,floor.center.y),
                new Vector3(floor.height-.01f,height-.01f,.054f),face,repair ? Finish.Concrete : Finish.Ashlar);
            Add(stone,new Vector3(floor.center.x,l.LowerY+height*.5f,terminal-toward*.015f),
                new Vector3(floor.width-.012f,height-.01f,.054f),Quaternion.LookRotation(-l.DescentDirection),Finish.Ashlar);
            Add("StoneSea", new Vector3(water+side*.04f,l.LowerY-.426f,floor.center.y),
                new Vector3(floor.height-.01f,.781f,.063f),face,Finish.Ashlar);
            // The water side is a full-height wall until the platform cut.
            Add(stone,new Vector3(water+side*.038f,l.UpperY-(height+.79f)*.5f,l.StairBounds.center.y),
                new Vector3(l.StairBounds.height-.01f,height+.79f,.066f),face,Finish.Ashlar);
            // A stone return from every second riser, recessed behind the handrail.
            float step = l.StairBounds.height/l.StepCount;
            for (int i=0; i<l.StepCount; i+=2)
            {
                int n = Mathf.Min(2,l.StepCount-i);
                float z = l.StairBounds.center.y+toward*((i+n*.5f)*step-l.StairBounds.height*.5f);
                float h = height*(i+n)/l.StepCount;
                Add(stone,new Vector3(back+.011f*side,l.UpperY-h*.5f,z),
                    new Vector3(step*n-.008f,h,.052f),face,Finish.Ashlar);
            }
            if (l.WestBank)
            {
                Add(industrial?"IronCorner":"IronGrille",new Vector3(back+side*.063f,l.LowerY+height*.48f,floor.center.y),
                    industrial ? new Vector3(.39f,height*.81f,.12f) : new Vector3(.58f,.373f,.075f),face,Finish.Iron);
            }
            else
                foreach (int sign in new[]{-1,1})
                    Add("StoneNewel",new Vector3(water-side*.205f,l.LowerY+.47f,floor.center.y+sign*floor.height*.42f),
                        new Vector3(.302f,.92f,.302f),face,Finish.Ashlar);
        }
    }
}
