using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BarPromenade
{
    public sealed class CitySchoolWorld : MonoBehaviour
    {
        private Transform left, right;
        private Renderer classrooms, staff, hall, gym;
        private TextMeshPro plaque;
        private MaterialPropertyBlock dark;
        private Material unlit;
        private AudioSource bell;
        private int last = -1;
        private float opening;
        internal CitySchoolPlan Plan { get; private set; }
        public bool ClassesLit { get; private set; }
        public float DoorOpening => opening;

        internal static void Build(Transform world, CitySchoolPlan plan, List<Collider> shelters)
        {
            var host = new GameObject("School No. 3").transform;
            host.SetParent(world,false);
            host.SetPositionAndRotation(plan.Origin,plan.Rotation);
            var school = host.gameObject.AddComponent<CitySchoolWorld>();
            school.Plan = plan;
            Transform model = CityHallWorld.PlaceModel("City/School/CitySchool",host);
            school.left = CityPedestrianHandProps.FindSocket(model,"Leaf-1");
            school.right = CityPedestrianHandProps.FindSocket(model,"Leaf1");
            school.unlit = CityPortAssetProvider.GetSurfaceMaterial("Rubber");
            school.dark = new MaterialPropertyBlock();
            school.dark.SetTexture("_BaseMap",CityWindowAppearance.Texture);
            school.dark.SetColor("_BaseColor",new Color(.046f,.066f,.073f));
            school.dark.SetFloat("_Smoothness",.48f);
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            {
                string name = part.name;
                int separator = name.LastIndexOf("__", System.StringComparison.Ordinal);
                switch (separator < 0 ? name : name.Substring(0,separator))
                {
                    case "CitySchoolBrick": CityGlassReturnAssetProvider.ApplyBrick(part,new MaterialPropertyBlock()); break;
                    case "CitySchoolClass": school.classrooms = part; break;
                    case "CitySchoolStaff": school.staff = part; break;
                    case "CitySchoolHall": school.hall = part; break;
                    case "CitySchoolGym": school.gym = part; break;
                    case "CitySchoolDim": school.Window(part,false); break;
                    case "CitySchoolAsphalt": CityExteriorAppearance.ApplyRoadSurface(part); break;
                    case "CitySchoolEntry": Glow(part,new Color(2.13f,1.67f,1.03f)); break;
                    case "CitySchoolShelter": Glow(part,new Color(1.05f,1.31f,1.24f)); break;
                }
            }
            void Glow(Renderer renderer,Color colour)
            {
                renderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                CityNightGlowRegistry.Register(renderer,colour);
            }
            void Fixture(string name,Vector3 source, Vector3 target)
            {
                var fixture = new GameObject(CityNightAtmosphere.IndustrialTaskLightPrefix+name).transform;
                fixture.SetParent(host,false);
                fixture.SetLocalPositionAndRotation(source,Quaternion.LookRotation(target-source));
            }
            Fixture("SchoolPorch",new(0,3.04f,.94f),new(0,.4f,1.1f));
            Fixture("SchoolShelter",new(-6.52f,2.24f,2.75f),new(-6.25f,.1f,2.75f));
            for (int i=0;i<2;i++)
            {
                var tree = new GameObject("School tree").transform;
                tree.SetParent(host,false);
                tree.localPosition = new Vector3(i==0 ? -6.96f : 5.89f,.28f,6.52f);
                tree.localRotation = Quaternion.Euler(0,i*105,0);
                CityHillsideSiteDetails.BuildPlant(tree,CityMiscKind.ParkTree,i,true);
                Solid("Tree bed",tree.localPosition-Vector3.up*.14f,new(1.37f,.28f,1.34f));
            }
            void Solid(string label, Vector3 center, Vector3 size) => CityHallWorld.Box(host,label,center,size);
            Solid("Yard",new(0,-.27f,0),new(16.4f,.54f,16.4f));
            Solid("Classrooms",new(0,5,-4.7f),new(15.08f,10,5.68f));
            Solid("Gym",new(5.8f,3,1.25f),new(3.4f,6,6.4f));
            Solid("Vestibule",new(0,1.7f,-.94f),new(3.43f,3.4f,2.02f));
            Solid("Step",new(0,.09f,1.75f),new(3.57f,.18f,.34f));
            Solid("Landing",new(0,.16f,.79f),new(3.57f,.32f,1.58f));
            foreach (float x in new[]{-1.67f,1.67f}) Solid("Handrail",new(x,.75f,.94f),new(.086f,.95f,1.83f));
            Solid("Porch",new(0,3.47f,.1f),new(4.76f,.5f,4.53f));
            Solid("Roof",new(-6.52f,2.5f,2.75f),new(2.48f,.17f,3.93f));
            shelters.Add(CityHallWorld.Box(host,"Porch rain",new(0,1.60f,1.16f),new(4.63f,3.2f,2.31f),true));
            shelters.Add(CityHallWorld.Box(host,"Shelter rain",new(-6.52f,1.2f,2.75f),new(2.46f,2.4f,3.9f),true));
            foreach (float z in new[]{1.1f,4.4f})
            {
                Solid("Bench",new(-6.52f,.24f,z),new(1.86f,.48f,.49f));
                foreach (float x in new[]{-7.5f,-5.52f}) Solid("Post",new(x,1.22f,z),new(.11f,2.44f,.11f));
            }
            foreach (float x in new[]{-8f,8f}) Solid("Fence",new(x,.62f,0),new(.09f,1.24f,16));
            Solid("Retaining wall",new(0,1,-8.07f),new(16.4f,2.14f,.22f));
            Solid("Fence",new(-7,.62f,8),new(2,1.24f,.09f));
            Solid("Fence",new(-2.5f,.62f,8),new(3,1.24f,.09f));
            Solid("Fence",new(4.5f,.62f,8),new(7,1.24f,.09f));
            Solid("Bars",new(-2.8f,.83f,5.85f),new(2.4f,1.66f,.1f));
            Solid("Goal",new(3.83f,.75f,2.15f),new(.1f,1.5f,2.1f));
            var text = new GameObject("School plate").AddComponent<TextMeshPro>();
            school.plaque = text;
            text.transform.SetParent(host,false);
            text.transform.localPosition = new Vector3(0,2.99f,.175f);
            text.transform.localRotation = Quaternion.Euler(0,180,0);
            text.font = CemeteryPlaqueFont.Get();
            text.text = "ШКОЛА № 3";
            text.fontSize = 2.38f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta = new Vector2(2.12f,.39f);
            var voice = new GameObject("School bell").transform;
            voice.SetParent(host,false);
            voice.localPosition = new Vector3(-1.52f,2.52f,.38f);
            school.bell = voice.gameObject.AddComponent<AudioSource>();
            school.bell.playOnAwake = false;
            school.bell.spatialBlend = 1;
            school.bell.rolloffMode = AudioRolloffMode.Linear;
            school.bell.minDistance = 3;
            school.bell.maxDistance = 38;
            school.bell.volume = .32f;
            school.bell.pitch = 1.35f;
            GameAudioMixer.Route(school.bell, GameAudioGroup.SfxWorld);
            school.Refresh(false,0);
        }

        private void Window(Renderer pane, bool on, CityWindowFamily family = CityWindowFamily.Cold)
        {
            Material material = on ? CityWindowAppearance.ResolveLitMaterial(family) : unlit;
            if (pane.sharedMaterial == material) return;
            pane.sharedMaterial = material;
            pane.SetPropertyBlock(on ? null : dark);
        }

        internal void Refresh(bool passing,float delta)
        {
            int minute = GameSessionState.GameMinuteOfDay;
            int day = GameSessionState.GameDayNumber;
            int stamp = day * 1440 + minute;
            if (stamp != last)
            {
                bool open = CitySchoolSchedule.TeachingDay(day);
                ClassesLit = open && minute is >= 440 and < 845;
                Window(classrooms,ClassesLit);
                Window(staff,open && minute is >= 420 and < 905,CityWindowFamily.Warm);
                Window(hall,open && minute is >= 420 and < 1020,CityWindowFamily.Warm);
                Window(gym,open && minute is >= 480 and < 800 && !CitySchoolSchedule.Recess(minute));
                plaque.color = Color.Lerp(new Color(.12f,.11f,.095f), new Color(.68f,.63f,.51f),
                    CityPowerGrid.At(transform.position));
                if (open && last+1 == stamp && CitySchoolSchedule.Bell(minute) && CityPowerGrid.At(transform.position) > 0)
                {
                    if (!bell.clip) bell.clip = CityFairInteraction.CreateSound(CityFairInteractionKind.Bell);
                    bell.Play();
                }
                last = stamp;
            }
            float next = Mathf.MoveTowards(opening,passing ? 1 : 0,delta * 3);
            if (next == opening) return;
            opening = next;
            left.localRotation = Quaternion.Euler(0,88*opening,0);
            right.localRotation = Quaternion.Euler(0,-88*opening,0);
        }
        private void OnDisable()
        {
            if (bell) bell.Stop();
            last = -1;
        }
        private void OnDestroy()
        {
            if (bell && bell.clip) Destroy(bell.clip);
        }
    }
}
