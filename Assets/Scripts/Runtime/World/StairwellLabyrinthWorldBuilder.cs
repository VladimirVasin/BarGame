using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>Places the finite Blender-authored route; collision and foot contacts share its measured plan.</summary>
    public static class StairwellLabyrinthWorldBuilder
    {
        private const string ResourcePath = "Stairwell/Labyrinth/Labyrinth3D";
        private static GameObject template;
        private static StairwellLabyrinthManifest manifest;

        public static Transform Build(Transform parent, StairwellLabyrinthPlan plan, List<Collider> stairColliders)
        {
            Transform result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, stairColliders, door => result = door));
            return result;
        }

        internal static System.Collections.IEnumerator BuildSteps(Transform parent, StairwellLabyrinthPlan plan,
            List<Collider> stairColliders, Action<Transform> ready)
        {
            if (template == null) template = Resources.Load<GameObject>(ResourcePath);
            if (manifest == null)
            {
                TextAsset source = Resources.Load<TextAsset>(ResourcePath);
                if (source != null) manifest = JsonUtility.FromJson<StairwellLabyrinthManifest>(source.text);
            }
            if (template == null || manifest?.parts == null)
                throw new InvalidOperationException("Missing authored Stairwell labyrinth. Run its Blender generator.");
            if (manifest.contract_signature != plan.ContractSignature)
                throw new InvalidOperationException("Stairwell labyrinth model/runtime graph are out of sync. Run its Blender generator.");
            var wrapper = new GameObject("Stairwell Labyrinth");
            wrapper.transform.SetParent(parent, false);
            GameObject model = Object.Instantiate(template, wrapper.transform, false);
            var byName = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true)) byName.Add(renderer.name, renderer);
            var presentation = wrapper.AddComponent<StairwellLabyrinthPresentation>();
            Shader abyssShader = Resources.Load<Shader>("Shaders/StairwellAbyss");
            if (abyssShader == null) throw new InvalidOperationException("Missing stairwell abyss shader.");
            var abyss = new Material(abyssShader) { name = "Shared Stairwell Abyss", hideFlags = HideFlags.DontSave };
            var wear = new NightmareWear();
            int index = 0;
            foreach (StairwellLabyrinthManifest.Part part in manifest.parts)
            {
                if (index++ % 32 == 0) yield return new CompositionStep("labyrinth", .8f);
                if (!byName.TryGetValue(part.name, out MeshRenderer renderer))
                    throw new InvalidOperationException("Labyrinth is missing " + part.name);
                ValidateBounds(wrapper.transform, renderer, part);
                if (part.role == "Abyss")
                {
                    renderer.sharedMaterial = abyss;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    continue;
                }
                if (part.role == "Collision" || part.role == "ShellCollision" || part.role == "DecorCollision")
                {
                    renderer.enabled = false;
                    MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    FootstepGround.Stamp(collider, part.stage == 1 ? FootstepGroundKind.Concrete : FootstepGroundKind.Metal);
                    // Authored route chunks merge the stair ramps with their flat landings.
                    if (part.role == "Collision") StairWalkableSurface.Stamp(collider);
                    stairColliders.Add(collider);
                    continue;
                }
                if (wear.DressLabyrinth(renderer, part.role, part.stage)) continue;
                if (part.role != "Weave" && part.role != "Cloth" && part.role != "Thread")
                {
                    renderer.sharedMaterial = part.role == "Lens" ?
                        WarehouseArenaAssetProvider.Surface(part.stage == 3 ? "EmergencyRoomLamp" : "FishStationLamp", part.stage == 3 ? "SignalRed" : "Lamp") :
                        WarehouseArenaAssetProvider.GetPropSurface(part.role);
                }
            }
            presentation.Prepare(manifest, byName, abyss);
            wrapper.AddComponent<StairwellLabyrinthPuzzles>().Prepare(manifest, byName);
            BuildFootProbes(wrapper.transform, plan);
            GameObject door = ApartmentEntranceDoor.Create(wrapper.transform, plan.DoorPosition, "Labyrinth Warehouse Door");
            ApartmentEntranceDoor.ApplyFinalWear(door);
            door.transform.localRotation = Quaternion.Euler(0f,180f,0f);
            // The new placement aligns the existing hardware with the production DoorUseLoop.
            // Its mesh and leaf remain shared with Home/the warehouse.
            float handleLift = PlayerFactory.GroundedRootOffset + 1.1148247f - 1.065f;
            foreach (string name in new[] { "Home Entry Door Handle Plates", "Home Entry Door Levers", "Home Entry Door Hardware Insets", "Home Entry Door Peephole" })
            {
                Transform part = door.transform.Find(name);
                if (part != null) part.localPosition += Vector3.up * handleLift;
            }
            ready(door.transform);
        }

        private static void BuildFootProbes(Transform root, StairwellLabyrinthPlan plan)
        {
            foreach (StairwellFlightPlan flight in plan.Flights)
            {
                Quaternion rotation = Quaternion.Euler(0f, Mathf.Atan2(flight.Direction.x, flight.Direction.y) * Mathf.Rad2Deg, 0f);
                for (int i=0;i<flight.StepCount;i++)
                {
                    var tread = new GameObject(flight.Id + " tread probe " + i);
                    tread.transform.SetParent(root,false);
                    Vector2 center = flight.Start + flight.Direction * ((i+.5f)*flight.StepDepth);
                    tread.transform.localPosition = new Vector3(center.x, flight.BaseElevation+(i+1)*flight.StepRise-.08f, center.y);
                    tread.transform.localRotation = rotation;
                    tread.transform.localScale = new Vector3(flight.Width,.16f,.25f);
                    FootProbeSurface.AddTreadCollider(tread, flight.StepDepth);
                }
            }
        }

        private static void ValidateBounds(Transform root, Renderer renderer, StairwellLabyrinthManifest.Part part)
        {
            Bounds world = renderer.bounds;Bounds local=default;
            for(int corner=0;corner<8;corner++)
            {
                Vector3 p=root.InverseTransformPoint(world.center+Vector3.Scale(world.extents,
                    new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1)));
                if(corner==0)local=new Bounds(p,Vector3.zero);else local.Encapsulate(p);
            }
            Vector3 lo=new Vector3(part.bounds_min[0],part.bounds_min[1],part.bounds_min[2]);
            Vector3 hi=new Vector3(part.bounds_max[0],part.bounds_max[1],part.bounds_max[2]);
            if(Vector3.Distance(local.min,lo)>.03f||Vector3.Distance(local.max,hi)>.03f)
                throw new InvalidOperationException("Labyrinth metre bounds mismatch: "+part.name+" "+local);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache(){template=null;manifest=null;}
    }
}
