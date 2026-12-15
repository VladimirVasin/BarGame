using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal static class CityQuayArt
    {
        internal const string RootName = "Dressed river fronts";

        internal static IEnumerable<CompositionStep> Build(Transform parent, CityLayout layout, CityMountainBoundaryPlan mountains)
        {
            var plan = new CityQuayPlan(layout, mountains);
            var root = new GameObject(RootName).transform;
            root.SetParent(parent, false);
            var model = Resources.Load<GameObject>("City/RiverQuays");
            var stone = Resources.Load<Material>(CityMouthBridgeArt.FinishPath);
            var steel = Resources.Load<Material>(CityWorksBridgeArt.FinishPath);
            if (!model || !stone || !steel) throw new InvalidOperationException("Missing river masonry or bridge atlas.");
            var parts = new Dictionary<string,MeshFilter>(StringComparer.Ordinal);
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                parts.Add(filter.name, filter);
            yield return new CompositionStep("quay_survey", .38f);
            var instances = new List<RuntimeMeshPlacement>(128);
            foreach (var section in plan.Sections)
            {
                var (id, finish) = section.Key;
                int vertices = 0, batch = 0;
                foreach (var item in section.Value)
                {
                    var part = parts[item.Model];
                    // Keep the unreadable combined mesh within the rain contact reader limit.
                    if (vertices + part.sharedMesh.vertexCount > CityRainSurfaceIndex.ReadbackVertexLimit)
                    {
                        Flush(finish, id, batch++);
                        vertices = 0;
                        yield return new CompositionStep("quay_section", .38f);
                    }
                    instances.Add(CityRiverBridgeArt.Fit(part, item.Centre, item.Size, item.Orientation));
                    vertices += part.sharedMesh.vertexCount;
                }
                Flush(finish, id, batch);
                yield return new CompositionStep("quay_section", .38f);
            }

            void Flush(CityQuayPlan.Finish finish, int id, int index)
            {
                var host = RuntimePrimitiveFactory.CreateCombinedMeshes($"{finish} {id}-{index}",root,instances,Color.white);
                instances.Clear();
                var renderer = host.GetComponent<Renderer>();
                bool iron = finish == CityQuayPlan.Finish.Iron;
                renderer.sharedMaterial = iron || finish == CityQuayPlan.Finish.Concrete ? steel : stone;
                CityWetSurfaceRegistry.Register(renderer, iron ? CityWetSurfaceKind.PaintedSteel :
                    CityWetSurfaceKind.DressedGranite, finish == CityQuayPlan.Finish.Paving
                        ? new Color(.74f,.78f,.76f) : Color.white);
            }
        }
    }
}
