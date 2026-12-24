using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Replace registered surfaces while retaining the live worker skeleton and sockets.</summary>
    internal static class CounterWorkerFittings
    {
        internal static SkinnedMeshRenderer Fit(VillageResidentPresentation actor, GameObject source,
            string garment, params string[] covered)
        {
            var root = actor.ModelRoot;
            var shape = actor.GetComponent<DefaultNpcBodyShape>();
            Transform Require(string name) => CityPedestrianHandProps.FindSocket(root, name)
                ?? throw new InvalidOperationException("Missing worker binding " + name);
            SkinnedMeshRenderer Part(string name) => Require(name).GetComponent<SkinnedMeshRenderer>();
            // Each donor mesh has its own bind-pose order. Map it onto the one live skeleton.
            foreach (var donor in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var target = Part(donor.name);
                var bones = donor.bones;
                for (int i = 0; i < bones.Length; ++i) bones[i] = Require(bones[i].name);
                target.sharedMesh = donor.sharedMesh;
                target.bones = bones;
                target.localBounds = donor.localBounds;
                shape.RebindSurface(target);
                for (int i = 0; i < target.sharedMesh.blendShapeCount; ++i)
                    target.SetBlendShapeWeight(i, 0f);
            }

            foreach (string name in new[] { "GEO_Head", "HAIR_Crown", "HAIR_Sides", "HAIR_Chin" })
                Part(name).forceRenderingOff = true;
            foreach (string name in covered) Part(name).forceRenderingOff = true;
            var joints = actor.GetComponent<CharacterJointDeformation>();
            var shirt = Part(garment + "Body");
            foreach (string side in new[] { ".L", ".R" })
            {
                var sleeve = Part(garment + "Sleeve" + side);
                sleeve.forceRenderingOff = true;
                joints.RedirectSurface(sleeve, shirt);
            }
            shape.Apply(shape.HeightCm, shape.Build, shape.Breadth);
            return Part("GEO_FaceSurface");
        }
    }
}
