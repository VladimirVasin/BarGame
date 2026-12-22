using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The same authored court dressing is visible in City and Home.</summary>
    public static class CityResidentialCourtyardWorldBuilder
    {
        public const string RootName = "Residential Courtyards";
        public static GameObject Build(Transform parent, CityResidentialCourtyardPlan plan,
            HomeExteriorContextPlan home = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (home != null) return BuildHomeExterior(parent, plan, home);
            GameObject result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, root => result = root).GetEnumerator());
            return result;
        }

        internal static IEnumerable<CompositionStep> BuildSteps(Transform parent,
            CityResidentialCourtyardPlan plan, Action<GameObject> completed)
        {
            int pending = 0;
            var root = new GameObject(RootName);
            root.transform.SetParent(parent, false);
            foreach (CityResidentialCourtyardDescriptor court in plan.Courts)
            foreach (CityResidentialCourtyardPropDescriptor prop in court.Props)
            {
                GameObject model = CityResidentialCourtyardAssetProvider.Create(root.transform,
                    prop.Kind, prop.Position, prop.Rotation);
                model.name = prop.StableId;
                CityCourtyardLod.Register(root.transform, model.transform, court.Cell);
                if (++pending == 24)
                {
                    pending = 0;
                    yield return new CompositionStep("street_court_props", .874f);
                }
            }
            CityStaticCollisionBuilder.AddColliderGroup(root.transform, "Court Solid Contacts", plan.CollisionBounds);
            yield return new CompositionStep("street_court_play", .875f);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.Playground);
            yield return new CompositionStep("street_court_play", .876f);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.SlidePlayground);
            yield return new CompositionStep("street_court_play", .877f);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.BridgePlayground);
            yield return new CompositionStep("street_court_play", .878f);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.SeesawPlayground);
            completed(root);
        }

        // Only the four steel bases and the ends of their posts bed into the final slope.
        // Keep the shared FBX, roof, shelves, interaction anchors and finishes intact.
        internal static void FitShelterFeet(Transform root, CityResidentialCourtyardPlan plan, CityGrassSurface grade)
        {
            foreach (var prop in plan.Props)
            {
                if (prop.Kind != CityResidentialCourtyardPropKind.UtilityShelter) continue;
                Transform model = root.Find(prop.StableId);
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!filter.name.StartsWith("UtilityBoltedSupports", StringComparison.Ordinal)) continue;
                    var toWorld = filter.transform.localToWorldMatrix;
                    var fromWorld = filter.transform.worldToLocalMatrix;
                    var toModel = model.worldToLocalMatrix * toWorld;
                    Mesh source = filter.sharedMesh;
                    Vector3[] vertices = source.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 local = toModel.MultiplyPoint3x4(vertices[i]);
                        if (local.y > .055f || Mathf.Abs(local.x) < 1.02f || Mathf.Abs(local.z) < .38f) continue;
                        Vector3 world = toWorld.MultiplyPoint3x4(vertices[i]);
                        world.y = grade.SupportY(world) + local.y;
                        vertices[i] = fromWorld.MultiplyPoint3x4(world);
                    }
                    Mesh fitted = UnityEngine.Object.Instantiate(source);
                    fitted.vertices = vertices;
                    fitted.RecalculateBounds();
                    fitted.UploadMeshData(true);
                    filter.sharedMesh = fitted;
                    filter.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(fitted);
                }
            }
        }

        public static GameObject BuildHomeExterior(Transform parent, HomeExteriorContextPlan home)
            => BuildHomeExterior(parent, CityResidentialCourtyardPlan.ForLayout(home.Layout), home);

        public static GameObject BuildHomeExterior(Transform parent, CityResidentialCourtyardPlan plan,
            HomeExteriorContextPlan home)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (home == null) throw new ArgumentNullException(nameof(home));
            var root = new GameObject("Home " + RootName);
            root.transform.SetParent(parent, false);
            foreach (CityResidentialCourtyardPropDescriptor prop in plan.Props)
            {
                Vector3 local = PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, prop.Position);
                float radius = new Vector2(prop.Bounds.extents.x, prop.Bounds.extents.z).magnitude;
                if (local.x - radius < HomeExteriorViewBuilder.ContextMinimumX ||
                    new Vector2(local.x - PlayerHomeBalconyGeometry.HomeFacadeX, local.z).magnitude - radius > HomeExteriorContextPlanner.ViewRadius) continue;
                // The provider returns passive geometry. Home neither copies
                // the physical obstacles nor runs the court population.
                GameObject model = CityResidentialCourtyardAssetProvider.Create(root.transform,
                    prop.Kind, prop.Position, prop.Rotation);
                model.name = prop.StableId;
                model.transform.localPosition = local;
                model.transform.localRotation = Quaternion.LookRotation(
                    PlayerHomeBalconyGeometry.ToHomeLocalDirection(home.PlayerHome, prop.Forward),
                    PlayerHomeBalconyGeometry.ToHomeLocalDirection(home.PlayerHome, prop.Rotation * Vector3.up));
            }
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.Playground, home);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.SlidePlayground, home);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.BridgePlayground, home);
            CityPlaygroundSwingBuilder.BuildCourtyard(root.transform, plan.SeesawPlayground, home);
            return root;
        }
    }
}
