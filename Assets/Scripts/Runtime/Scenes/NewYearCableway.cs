using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearCut;
using Particle = UnityEngine.ParticleSystem.Particle;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // The two grips travel in opposite directions. The cabin, every passenger
    // and the camera all sample the same pose, even on a seek.
    internal sealed class NewYearCableway
    {
        internal const float Meet=155.92f, Landing=162.88f, Snow=-3.45f;
        internal const float Release=Landing-1.02f;
        private const float Lane=2.8f, Speed=.64f;
        private const int Flakes=340, Spray=138;
        private static readonly Vector3 Pivot=new(0,3.3f,0);
        private readonly Transform first, second;
        private readonly ParticleSystem snow;
        private readonly Particle[] particles=new Particle[Flakes+Spray];

        internal NewYearCableway(Transform set,NewYearArt art)
        {
            Transform Group(string name)
            {
                var node=new GameObject(name).transform;
                node.SetParent(set,false);
                return node;
            }
            first=Group("Uphill");
            second=Group("Downhill");
            var span=Group("Cables");
            span.localPosition=Pivot+new Vector3(Lane,0,-23);
            // Carry the far ends past the mountain backdrop even in the
            // low-angle view from the snow. The spacing between lanes stays fixed.
            span.localScale=new Vector3(1,1,10.5f);
            var finish=new NightmareWear();
            var source=Resources.Load<GameObject>("Home/OpeningNightmare3D");
            foreach(var piece in source.GetComponentsInChildren<MeshRenderer>())
            {
                int split=piece.name.IndexOf('_');
                if(split<0) continue;
                string kind=piece.name.Substring(0,split);
                if(kind is not ("Cabin" or "Hanger" or "WindowSkirt" or "Tangent")) continue;
                var copy=Object.Instantiate(piece,kind=="Tangent" ? span : first,false);
                copy.transform.localScale=piece.transform.lossyScale;
                finish.Surface(copy,piece.name.Substring(split+1));
                if(kind=="Tangent")
                {
                    // Undo the grade of the source's paired straight section
                    // before stretching it along the level span above the set.
                    copy.transform.localRotation=Quaternion.Euler(-Atan(1.7f/31)*Rad2Deg,0,0)*copy.transform.localRotation;
                    continue;
                }
                var other=Object.Instantiate(piece,second,false);
                other.transform.localScale=piece.transform.lossyScale;
                finish.Surface(other,piece.name.Substring(split+1));
            }
            foreach(var car in new[]{first,second})
            {
                art.Place("Garland",car,new Vector3(0,2.04f,1)).localScale*=.4f;
                art.Place("Garland",car,new Vector3(0,.79f,-1.105f)).localScale*=.38f;
            }
            var host=Group("Powder");
            snow=CityNightResources.ManualBillboards(host.gameObject,particles.Length,CityNightResources.Flakes,.085f);
        }

        private static Vector3 Centre(float time,bool uphill)
        {
            float z=(time-Meet)*Speed;
            return new Vector3(uphill ? Lane : 0,0,uphill ? -z : z);
        }

        internal static float Swing(float time,bool uphill)
        {
            float s=time-Meet;
            float wave=Sin((s+.22f)*PI/(4*Step));
            if(uphill) return (2+3.6f*Smooth(-8,-5,s)*(1-Smooth(-4,-2,s)))*wave;
            float build=Smooth(.55f,4.2f,s);
            float release=Smooth(Release-.38f,Release+.32f,time);
            return (2+6*build)*wave*(1-.64f*release)-4*Sin((time-Release)*4)*release;
        }

        internal static Vector3 Ride(float time,bool uphill,Vector3 local) =>
            Centre(time,uphill)+Pivot+Quaternion.Euler(0,0,Swing(time,uphill))*(local-Pivot);

        private static Vector3 Launch => Ride(Release,false,new Vector3(-1.32f,1.22f,.08f));
        private static readonly Vector3 Velocity=new(-1.84f,0,Speed);
        internal static Vector3 Drift => new(Launch.x+Velocity.x*(Landing-Release),Snow,
            Launch.z+Speed*(Landing-Release));

        internal static Vector3 Flight(float time)
        {
            float flight=Landing-Release;
            float t=Clamp(time-Release,0,flight);
            var start=Launch;
            float up=(Snow+.86f-start.y+4.905f*flight*flight)/flight;
            return start+Velocity*t+Vector3.up*((up-4.905f*t)*t);
        }

        internal static Vector3 Track(float time)
        {
            float swap=Smooth(Meet-2.25f,Meet+2.25f,time);
            var axis=Vector3.Lerp(Centre(time,true),Centre(time,false),swap);
            return Vector3.Lerp(axis,Drift, Smooth(Release-.25f,Landing+.58f,time));
        }

        internal static void TipOver(ref NewYearBlocking p,float time)
        {
            const float pivot=.86f;
            float launch=Smooth(Release-.77f,Release,time);
            float lean=Smooth(Release-1.47f,Release-.45f,time);
            p.Energy*=1-Smooth(Release-1.8f,Release-1.08f,time);
            p.Balance=Smooth(Release-1.72f,Release-1.11f,time);
            if(lean<=0) return;
            Vector3 hips;
            if(time<Release)
            {
                var local=new Vector3(-.48f-.26f*lean-.58f*launch,
                    pivot+.36f*launch,.08f);
                hips=Ride(time,false,local);
                p.Roll+=22*lean+61*Pow(launch,1.48f);
            }
            else
            {
                float age=time-Release, flight=Landing-Release;
                float t=Min(age,flight);
                hips=Flight(time);
                float angle=83+Swing(Release,false);
                p.Roll=Lerp(angle,360,t/flight);
                p.Tuck=Smooth(.02f,.31f,age)*(1-Smooth(.61f,.98f,age));
                float plunge=time-Landing;
                float rise=Smooth(.43f,1.06f,plunge);
                hips.y-=1.95f*(1-Exp(-Max(0,plunge)*6.8f))-.89f*rise;
                p.Balance*=1-Smooth(.55f,.98f,age);
                p.Wave=Smooth(.84f,1.25f,plunge);
                p.Nod=-18*rise;
            }
            p.At=hips-Quaternion.Euler(0,0,p.Roll)*(Vector3.up*pivot);
        }

        internal void Tick(float time)
        {
            first.SetLocalPositionAndRotation(Ride(time,true,Vector3.zero),Quaternion.Euler(0,0,Swing(time,true)));
            second.SetLocalPositionAndRotation(Ride(time,false,Vector3.zero),Quaternion.Euler(0,0,Swing(time,false)));
            if(!snow.isPaused) { snow.Play(false); snow.Pause(false); }
            int count=0;
            void Flake(Vector3 position,float size,float alpha)
            {
                particles[count++]=new Particle {
                    position=position, startSize=size, startColor=new Color(.88f,.95f,1,alpha),
                    startLifetime=1,remainingLifetime=1
                };
            }
            for(int i=0;i<Flakes;i++)
            {
                float phase=i*2.39996f;
                Flake(new Vector3(Repeat(i*5.69f+time*.35f,15)-6,
                    Snow+Repeat(i*3.821f-time*(.79f+.19f*Sin(phase)),9),
                    Repeat(i*7.127f,16)-5),.033f+.012f*Sin(phase),.76f);
            }
            float age=time-Landing;
            if(age>=0 && age<1.55f)
            {
                var at=Drift;
                for(int i=0;i<Spray;i++)
                {
                    float a=i*2.39996f;
                    float t=age-.012f*(i%11);
                    float h=t*(2.9f+2.8f*Repeat(i*.389f,1)-4.905f*t);
                    if(t<0 || h<0) continue;
                    float r=.12f+t*(.75f+1.34f*Repeat(i*.223f,1));
                    Flake(at+new Vector3(Cos(a)*r,h,Sin(a)*r),
                        (.067f+.13f*Repeat(i*.51f,1))*(1-.6f*t),1-Smooth(.29f,1.17f,t));
                }
            }
            snow.SetParticles(particles,count);
        }
    }
}
