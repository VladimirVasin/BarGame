using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityNpcDetail
    {
        private enum Request { None, PrefetchFar, PrefetchFull, Crowd, Far, Full }
        private static Preparation current;
        private Request requested, prefetched;
        private bool unsupported;
        private bool Stale => parts.Count != 0 && (shape && shape.SelectionVersion != selectionVersion ||
            appearance && (face != appearance.CurrentFaceId || hair != appearance.CurrentHairColorId));

        // A two-metre band before each switch gives a walking body time to
        // prepare without touching a live action or filling both LODs at spawn.
        private void Anticipate(bool inView)
        {
            if (unsupported || prefetched != Request.None || action ||
                ProjectedDistanceSquared < 8f * 8f || model != null && !complete) return;
            bool far;
            if (level == Level.Outside)
            {
                if (inView || parts.Count == 0 || !parts[0].Skin.enabled ||
                    visibilityWitness && visibilityWitness.forceRenderingOff) return;
                var margin = drawBounds;
                margin.Expand(4f);
                if (!GeometryUtility.TestPlanesAABB(Planes, margin)) return;
                far = ProjectedDistanceSquared > 23f * 23f;
            }
            else if (level == Level.Combined && ProjectedDistanceSquared >= 21f * 21f) far = true;
            else if (level == Level.Pose && ProjectedDistanceSquared <= 21f * 21f ||
                     level == Level.Original && ProjectedDistanceSquared < 10f * 10f) far = false;
            else return;
            if ((model == null || !model.HasMesh(far)) && walker.isActiveAndEnabled && !walker.RequiresLiveStreetPose)
                requested = far ? Request.PrefetchFar : Request.PrefetchFull;
        }

        private bool Capture(CityStreetWardrobe.Builder builder, bool far, bool cachedOnly = false)
        {
            if (Stale) Invalidate();
            if (unsupported) return false;
            if (parts.Count == 0) CaptureParts();
            if (parts.Count == 0) return false;
            if (cachedOnly)
                foreach (var part in parts)
                    if (!part.Trim && !CityNpcLod.Cached(part.Skin.sharedMesh, far)) return false;
            if (model == null)
            {
                complete = true;
                foreach (var part in parts)
                {
                    if (!part.Trim && CityStreetWardrobe.Eligible(part.Skin, sources.Count == 0 ? null : sources[0]))
                        sources.Add(part.Skin);
                    else
                    {
                        remainder.Add(part);
                        complete &= part.Trim;
                    }
                }
                model = new CityStreetWardrobe(registry ? registry.transform : wardrobe.transform, sources);
            }
            if (cachedOnly && !complete || model.HasMesh(complete && far)) return false;
            if (model.Ready && builder.Capture(model, complete && far)) return true;
            unsupported = true;
            builder.Clear();
            return false;
        }

        private void BuildImmediate(CityStreetWardrobe.Builder builder, bool far)
        {
            if (!Capture(builder, far)) return;
            builder.Assemble();
            builder.Publish(model);
            builder.Clear();
        }

        // The City owns one cache lease and a single staging area. Changing
        // direction never enqueues a backlog of obsolete camera requests.
        internal sealed class Preparation : IDisposable
        {
            private const int PrefetchLimit = 4;
            private readonly CityStreetWardrobe.Builder builder = new();
            private CityNpcDetail owner;
            private CityStreetWardrobe captured;
            private Request preview;
            private int nextPreviewFrame;
            private Task assembling;
            private bool disposed;
            internal bool Pending => assembling != null;

            internal Preparation()
            {
                CityNpcLod.Retain();
                current = this;
            }

            internal IEnumerable<CompositionStep> Warm(Vector3 arrival)
            {
                // Under the existing composition budget, reduce each eligible
                // catalogue piece once. No combinatorial list of outfits.
                var step = new CompositionStep("ambient_pedestrians", .99f);
                CityNpcCrowd.WarmMaterial();
                var renderers = new List<SkinnedMeshRenderer>();
                foreach (string id in DefaultNpcCatalog.ModelIds)
                {
                    var prefab = DefaultNpcCatalog.GetPrefab(id);
                    prefab.GetComponentsInChildren(true, renderers);
                    int vertices = 0;
                    foreach (var part in renderers)
                    {
                        if (!CityStreetWardrobe.Readable(part.sharedMesh) || new Part(part).Trim) continue;
                        CityNpcLod.Read(CityNpcLod.Geometry(part));
                        CityNpcLod.Read(part.sharedMesh);
                        vertices += part.sharedMesh.vertexCount;
                        if (vertices < 2048) continue;
                        vertices = 0;
                        yield return step;
                    }
                    if (vertices > 0) yield return step;
                }

                // The current population can change between composition steps.
                // Keep only the nearest actual wearers and one likely LOD each.
                var nearby = new List<(float distance, CityNpcDetail owner)>();
                foreach (var npc in Active)
                {
                    if (!npc.root || !npc.wardrobe) continue;
                    float distance = (npc.root.position - arrival).sqrMagnitude;
                    if (distance >= 8f * 8f && distance <= CityAmbientPedestrians.ReleaseRadius * CityAmbientPedestrians.ReleaseRadius)
                        nearby.Add((distance, npc));
                }
                nearby.Sort(static (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < Mathf.Min(CityAmbientPedestrians.MaximumActive, nearby.Count); i++)
                {
                    var (distance, npc) = nearby[i];
                    if (!npc.active || !npc.wardrobe) continue;
                    npc.BuildImmediate(builder, distance > 23f * 23f);
                    yield return step;
                }
            }

            internal void Advance()
            {
                if (disposed || current != this) return;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
                using var measured = new GraphicCosts.Scope(GraphicCosts.Work.StreetModels);
#endif
                if (assembling != null)
                {
                    if (!assembling.IsCompleted) return;
                    Finish(true);
                    return;
                }
                CityNpcDetail next = null;
                int unused = 0;
                foreach (var npc in Active)
                {
                    if (npc.prefetched != Request.None) unused++;
                    if (npc.requested == Request.None) continue;
                    if (next == null || npc.requested > next.requested ||
                        npc.requested == next.requested && npc.ProjectedDistanceSquared < next.ProjectedDistanceSquared)
                        next = npc;
                }
                if (next == null) return;
                var request = next.requested;
                bool early = request is Request.PrefetchFar or Request.PrefetchFull;
                if (early)
                {
                    if (unused >= PrefetchLimit || Time.frameCount < nextPreviewFrame) return;
                    nextPreviewFrame = Time.frameCount + 8;
                }
                else next.requested = Request.None;
                if (request == Request.Crowd)
                {
                    if (!next.Stale && next.model != null && next.model.HasMesh(true)) next.PrepareCrowd();
                    return;
                }
                if (!next.Capture(builder, request is Request.Far or Request.PrefetchFar, early)) return;
                owner = next;
                captured = owner.model;
                preview = early ? request : Request.None;
                assembling = Task.Run(builder.Assemble);
            }

            private void Finish(bool publish)
            {
                try
                {
                    assembling.GetAwaiter().GetResult();
                    // An outfit, body, activation or entire scene may have
                    // changed while the worker held a numeric snapshot.
                    if (!publish || !owner.active || !owner.wardrobe || owner.model != captured || owner.Stale) return;
                    if (preview != Request.None)
                    {
                        // Drop a speculative upload if the camera turned away.
                        var needed = preview == Request.PrefetchFar ? Request.Far : Request.Full;
                        if (owner.requested != preview && owner.requested != needed) return;
                        if (owner.requested == preview) owner.prefetched = preview;
                        owner.requested = Request.None;
                    }
                    builder.Publish(captured);
                }
                finally
                {
                    builder.Clear();
                    assembling = null;
                    owner = null;
                    captured = null;
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (current == this) current = null;
                try { if (assembling != null) Finish(false); }
                finally { CityNpcLod.Release(); }
            }
        }
    }
}
