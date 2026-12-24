using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Authored body volume and garment folds on the existing rig. Bindings are measured during authoring.</summary>
    [DefaultExecutionOrder(407)]
    [DisallowMultipleComponent]
    public sealed class CharacterJointDeformation : MonoBehaviour
    {
        [Serializable]
        private sealed class Binding
        {
            public SkinnedMeshRenderer Renderer;
            public Transform Bone;
            public Quaternion RestRotation;
            public Vector3 LongitudinalAxis;
            public int Shape;
            public string ShapeName;
            [NonSerialized] public Mesh BoundMesh;
            [NonSerialized] public int BoundShapeCount, ResolvedShape;
            [NonSerialized] public bool MeshCaptured, PoseCaptured;
            [NonSerialized] public Quaternion LastRotation;
            [NonSerialized] public float Weight;
        }

        [SerializeField] private Binding[] bindings = Array.Empty<Binding>();
        public bool HasBindings => bindings.Length > 0;

        /// <summary>Authoring entry point; gameplay uses serialized references, never hierarchy searches.</summary>
        public static void Configure(GameObject root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform bone in root.GetComponentsInChildren<Transform>(true))
                if (!bones.ContainsKey(bone.name)) bones.Add(bone.name, bone);
            var authored = new List<Binding>();
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                for (int shape = 0; shape < mesh.blendShapeCount; shape++)
                {
                    string authoredName = mesh.GetBlendShapeName(shape);
                    string name = authoredName;
                    int marker = name.IndexOf("JointVolume.", StringComparison.Ordinal);
                    bool trouserFold = false;
                    if (marker < 0 || marker > 0 && name[marker - 1] != '.')
                    {
                        marker = name.IndexOf("TrouserKneeFold.", StringComparison.Ordinal);
                        trouserFold = true;
                    }
                    if (marker < 0 || marker > 0 && name[marker - 1] != '.') continue;
                    name = name.Substring(marker);
                    string[] pieces = name.Split('.');
                    string kind, side;
                    if (trouserFold)
                    {
                        if (pieces.Length != 2 || (pieces[1] != "L" && pieces[1] != "R"))
                            throw new InvalidOperationException("Unsupported authored trouser fold: " + name);
                        kind = "Knee"; side = pieces[1];
                    }
                    else
                    {
                        if (pieces.Length != 3 || (pieces[2] != "L" && pieces[2] != "R") ||
                            (pieces[1] != "Elbow" && pieces[1] != "Knee" && pieces[1] != "Wrist" && pieces[1] != "Hip"))
                            throw new InvalidOperationException("Unsupported authored joint correction: " + name);
                        kind = pieces[1]; side = pieces[2];
                    }
                    string boneName = (kind == "Elbow" ? "forearm." :
                        kind == "Wrist" ? "hand." : kind == "Hip" ? "thigh." : "shin.") + side;
                    if (!bones.TryGetValue(boneName, out Transform bone))
                        throw new InvalidOperationException("Joint correction has no deforming bone: " + boneName);
                    Vector3 axis;
                    if (kind == "Wrist") axis = bone.InverseTransformDirection(bone.position - bone.parent.position);
                    else
                    {
                        string distalName = (kind == "Elbow" ? "hand." : kind == "Hip" ? "shin." : "foot.") + side;
                        if (!bones.TryGetValue(distalName, out Transform distal))
                            throw new InvalidOperationException("Joint correction has no distal anchor: " + distalName);
                        axis = bone.InverseTransformDirection(distal.position - bone.position);
                    }
                    authored.Add(new Binding { Renderer = renderer, Bone = bone,
                        RestRotation = bone.localRotation,
                        LongitudinalAxis = axis.normalized,
                        Shape = shape, ShapeName = authoredName });
                }
            }
            if (authored.Count == 0) return;
            CharacterJointDeformation controller = root.GetComponent<CharacterJointDeformation>();
            if (controller == null) controller = root.AddComponent<CharacterJointDeformation>();
            controller.bindings = authored.ToArray();
            controller.ApplyPose();
        }

        private static readonly float MinimumCosine = Mathf.Cos(135f * Mathf.Deg2Rad * .5f);
        private static readonly float MaximumExpansion = 1f / MinimumCosine - 1f;

        // A continuous garment can inherit several separately authored sleeve bindings.
        internal void RedirectSurface(SkinnedMeshRenderer from, SkinnedMeshRenderer to)
        {
            foreach (Binding binding in bindings)
            {
                if (binding.Renderer != from) continue;
                binding.ShapeName = from.sharedMesh.GetBlendShapeName(binding.Shape);
                if (FindShape(to.sharedMesh, binding.ShapeName) < 0)
                    throw new InvalidOperationException("Missing garment correction " + binding.ShapeName);
                binding.Renderer = to;
                binding.MeshCaptured = false;
            }
        }

        public void ApplyPose()
        {
            SkinnedMeshRenderer current = null;
            Mesh mesh = null;
            int count = 0;
            foreach (Binding binding in bindings)
            {
                if (binding.Renderer == null || binding.Bone == null) continue;
                // Configure emits a run of bindings per renderer. Refresh the
                // mesh on every pass so a palette swap or reimport is visible.
                if (!ReferenceEquals(current, binding.Renderer))
                {
                    current = binding.Renderer;
                    mesh = current.sharedMesh;
                    count = mesh != null ? mesh.blendShapeCount : 0;
                }
                if (!ResolveCurrentShape(binding, mesh, count)) continue;
                Quaternion rotation = binding.Bone.localRotation;
                if (!binding.PoseCaptured || !rotation.Equals(binding.LastRotation))
                {
                    Quaternion bend = Quaternion.Inverse(binding.RestRotation) * rotation;
                    float angle = Vector3.Angle(binding.LongitudinalAxis, bend * binding.LongitudinalAxis);
                    float cosine = Mathf.Max(MinimumCosine, Mathf.Cos(angle * Mathf.Deg2Rad * .5f));
                    binding.Weight = Mathf.Clamp01((1f / cosine - 1f) / MaximumExpansion) * 100f;
                    binding.LastRotation = rotation;
                    binding.PoseCaptured = true;
                }
                // An animation can write the shape even when the bone is still.
                if (current.GetBlendShapeWeight(binding.ResolvedShape) != binding.Weight)
                    current.SetBlendShapeWeight(binding.ResolvedShape, binding.Weight);
            }
        }

        private static bool ResolveCurrentShape(Binding binding, Mesh mesh, int count)
        {
            if (binding.MeshCaptured && binding.BoundMesh == mesh && binding.BoundShapeCount == count)
                return binding.ResolvedShape >= 0;

            binding.MeshCaptured = true;
            binding.BoundMesh = mesh;
            binding.BoundShapeCount = count;
            binding.ResolvedShape = -1;
            if (mesh == null || count == 0) return false;

            // Older prefabs have only the authored index. Capture its name on
            // their first valid mesh, then retain it through clear/reimport or
            // replacement. A temporary absent shape never loses its binding.
            if (string.IsNullOrEmpty(binding.ShapeName))
            {
                if ((uint)binding.Shape >= (uint)count) return false;
                binding.ShapeName = mesh.GetBlendShapeName(binding.Shape);
            }
            binding.ResolvedShape = FindShape(mesh, binding.ShapeName);
            return binding.ResolvedShape >= 0;
        }

        public static int FindShape(Mesh mesh, string name)
        {
            if (mesh == null || string.IsNullOrEmpty(name)) return -1;
            int exact = mesh.GetBlendShapeIndex(name);
            if (exact >= 0) return exact;
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
                if (mesh.GetBlendShapeName(shape).EndsWith("." + name, StringComparison.Ordinal)) return shape;
            return -1;
        }

        private void LateUpdate() => ApplyPose();
    }
}
