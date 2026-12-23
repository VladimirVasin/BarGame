using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Owns a deformable mesh; imported geometry, materials and skin weights stay shared and immutable.</summary>
    internal sealed class PlayerJacketClothSurface : IDisposable
    {
        private static readonly ProfilerMarker MaterialMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.Material");
        private static readonly ProfilerMarker AreaMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.Area");
        private static readonly ProfilerMarker WriteMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.Write");
        private static readonly ProfilerMarker FreeSurfaceMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.FreeSurface");
        private static readonly ProfilerMarker NativeSolverMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.NativeSolver");
        private static readonly ProfilerMarker NativeAreaMarker = new ProfilerMarker("BarPromenade.SecondaryMotion.Jacket.NativeArea");
        internal static long TotalNativeSolves { get; private set; }
        internal static long TotalBurstNativeSolves { get; private set; }
        internal static long TotalNativeAreaSolves { get; private set; }
        internal static long TotalBurstNativeAreaSolves { get; private set; }
        internal static long TotalFreeSurfaceMemoHits { get; private set; }
        internal static long TotalFreeSurfaceQueries { get; private set; }
        private readonly Matrix4x4[] bindposes;
        private readonly Matrix4x4[] matrices;
        private readonly BonePoseSnapshot bonePoseSnapshot;
        private readonly Transform[] bones;
        private readonly int[] usedBones;
        private readonly BoneWeight[] skinWeights;
        private readonly int[] vertexSkins;
        private readonly Matrix4x4[] skins;
        private readonly Matrix4x4[] inverseSkins;
        private readonly bool[] deformSkins;
        private bool skinPoseInitialized;
        private readonly Vector3[] original;
        private readonly Vector3[] sourceNormals;
        private readonly Vector3[] output;
        private readonly Vector3[] writtenOutput;
        private Vector3[] transitionResidual;
        private readonly Vector3[] world;
        private readonly Vector3[] foldDelta;
        private readonly Vector3[] posedOriginal;
        private readonly float[] contactFreedom;
        private readonly float[] baseContactFreedom;
        private readonly int[] contactVertices;
        private readonly int[] contactTriangles;
        private readonly Vector3[] clearVertexPoints, clearAreaPoints;
        private readonly bool[] clearVertices, clearAreaSamples;
        private PlayerScarfBodyContacts.PointQueryCache pointQueryCache;
        private readonly Vector3[] freeSurfaceOriginal, freeSurfaceCandidate, freeSurfaceBest;
        private readonly Vector3[] falseFreeOriginal, falseFreeInput;
        private bool falseFreeValid;
        private PlayerScarfBodyContacts falseFreeOwner;
        private uint falseFreePoseVersion, falseFreeEquipmentVersion;
        private readonly int[] freeSurfaceLayers;
        private readonly float[] freeSurfaceDepths;
        private readonly PanelShape panelShape;
        private NativeWork nativeWork;
        private readonly NativeSnapshot nativeSnapshot;
        private readonly Transform shoulder, elbow, wrist;
        private readonly int foldShape;
        private static readonly float FoldLimit = Mathf.Cos(135f * Mathf.Deg2Rad * .5f);
        private readonly int upperIndex, lowerIndex;
        private readonly Vector3 upperFoldAxis, lowerFoldAxis, bindArm;
        private readonly Vector3[] foldRadii;
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector4> tangents = new List<Vector4>();
        private bool sharedNormalsDirty, sharedTangentsDirty;
        private readonly bool normalMapped;
        private readonly PlayerJacketCloth.SurfaceBinding binding;
        private readonly Vector3[] bindActorPoints;
        private readonly Transform actor;
        private readonly PocketPanel pocket;
        private int weaponAccessVertex = -1;
        private bool acceptedHemCandidate;
        private bool rigPoseActive;
        private HemFoldSet acceptedHemFold;
        private PlayerScarfBodyContacts acceptedHemOwner;
        private uint acceptedHemPoseVersion, acceptedHemEquipmentVersion;
        private Matrix4x4 acceptedHemActorMatrix;
        public Mesh Mesh { get; }
        public Mesh Source => binding.Source;
        public SkinnedMeshRenderer Renderer => binding.Renderer;
        internal uint GeometryVersion { get; private set; }
        internal int LastDeformGeometryWrites { get; private set; }
        internal bool LastHemCandidateReused { get; private set; }
        internal long SharedNormalUploadCount { get; private set; }
        internal long SharedTangentUploadCount { get; private set; }
        public int VertexCount => original.Length;
        internal bool IsHemPanel => panelShape != null && panelShape.HasPins;
        public Vector3 Original(int index) => original[index];
        public Vector3 World(int index) => world[index];
        public Vector3 WorldNormal(int index) => inverseSkins[vertexSkins[index]].transpose.MultiplyVector(normals[index]).normalized;
        public Vector3 BindWorldNormal(int index) => inverseSkins[vertexSkins[index]].transpose.MultiplyVector(sourceNormals[index]).normalized;

        public PlayerJacketClothSurface(PlayerJacketCloth.SurfaceBinding source,
            Transform shoulder = null, Transform elbow = null, Transform wrist = null, Transform actor = null,
            NativeSnapshot nativeSnapshot = null, BonePoseSnapshot bonePoseSnapshot = null)
        {
            binding = source;
            this.nativeSnapshot = nativeSnapshot;
            this.bonePoseSnapshot = bonePoseSnapshot;
            this.actor = actor;
            this.shoulder = shoulder; this.elbow = elbow; this.wrist = wrist;
            Material material = source.Renderer.sharedMaterial;
            normalMapped = material != null && material.IsKeywordEnabled("_NORMALMAP");
            original = source.Source.vertices;
            sourceNormals = source.Source.normals;
            posedOriginal = (Vector3[])original.Clone();
            foldShape = CharacterJointDeformation.FindShape(source.Source, source.Region == 1 ? "JacketElbowFold.L" :
                source.Region == 2 ? "JacketElbowFold.R" : "");
            if (foldShape >= 0)
            {
                if (shoulder == null || elbow == null || wrist == null)
                    throw new InvalidOperationException("An authored sleeve correction requires all three arm anchors.");
                foldDelta = new Vector3[original.Length];
                int lastFrame = source.Source.GetBlendShapeFrameCount(foldShape) - 1;
                source.Source.GetBlendShapeFrameVertices(foldShape, lastFrame, foldDelta, null, null);
            }
            output = (Vector3[])original.Clone();
            writtenOutput = (Vector3[])original.Clone();
            contactFreedom = (float[])source.Freedom.Clone();
            if (foldDelta != null)
                for (int i = 0; i < contactFreedom.Length; i++)
                    if (foldDelta[i].sqrMagnitude > 1e-14f) contactFreedom[i] = 1f;
            baseContactFreedom = (float[])contactFreedom.Clone();
            world = new Vector3[original.Length];
            clearVertexPoints = new Vector3[original.Length];
            clearVertices = new bool[original.Length];
            // Identical authored weights share exactly the same posed skin matrix.
            // Cache their inverse too: every free vertex used to rebuild and invert it.
            BoneWeight[] weights = source.Source.boneWeights;
            vertexSkins = new int[weights.Length];
            var weightIndices = new Dictionary<BoneWeight, int>(ExactWeights.Instance);
            var uniqueWeights = new List<BoneWeight>();
            for (int i = 0; i < weights.Length; i++)
            {
                if (!weightIndices.TryGetValue(weights[i], out int skin))
                {
                    skin = uniqueWeights.Count;
                    weightIndices.Add(weights[i], skin);
                    uniqueWeights.Add(weights[i]);
                }
                vertexSkins[i] = skin;
            }
            skinWeights = uniqueWeights.ToArray();
            var referencedBones = new SortedSet<int>();
            foreach (BoneWeight weight in skinWeights)
            {
                // BuildSkin always reads its first matrix, even at zero weight.
                // Keep that read and the weighted accumulation exactly intact.
                referencedBones.Add(weight.boneIndex0);
                if (weight.weight1 > 0f) referencedBones.Add(weight.boneIndex1);
                if (weight.weight2 > 0f) referencedBones.Add(weight.boneIndex2);
                if (weight.weight3 > 0f) referencedBones.Add(weight.boneIndex3);
            }
            usedBones = new int[referencedBones.Count];
            referencedBones.CopyTo(usedBones);
            if (source.Region == 0)
            {
                // Imported UV splits share one physical cloth point. Cache
                // that correspondence once, so finite-area contacts cannot
                // pull the corners of adjacent UV charts apart.
                contactVertices = new int[original.Length];
                var coincident = new Dictionary<(int, Vector3), int>();
                for (int i = 0; i < original.Length; i++)
                {
                    var key = (vertexSkins[i], original[i]);
                    if (!coincident.TryGetValue(key, out int vertex)) coincident.Add(key, vertex = i);
                    contactVertices[i] = vertex;
                }
                var triangles = new List<int>();
                int[] sourceTriangles = source.Source.triangles;
                for (int i = 0; i < sourceTriangles.Length; i += 3)
                {
                    int a = contactVertices[sourceTriangles[i]], b = contactVertices[sourceTriangles[i + 1]],
                        c = contactVertices[sourceTriangles[i + 2]];
                    if (a == b || b == c || c == a) continue;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                }
                contactTriangles = triangles.ToArray();
                clearAreaPoints = new Vector3[contactTriangles.Length / 3 * 4];
                clearAreaSamples = new bool[clearAreaPoints.Length];
                bool fullyFree = original.Length > 0;
                foreach (float freedom in contactFreedom) fullyFree &= freedom > 0f;
                if (fullyFree)
                {
                    freeSurfaceOriginal = new Vector3[original.Length];
                    freeSurfaceCandidate = new Vector3[original.Length];
                    freeSurfaceBest = new Vector3[original.Length];
                    falseFreeOriginal = new Vector3[original.Length];
                    falseFreeInput = new Vector3[original.Length];
                    freeSurfaceDepths = new float[original.Length];
                    freeSurfaceLayers = new int[original.Length];
                    // The thin constructed panels extrude along bind Z.
                    // Move their front/back pair together to keep thickness,
                    // including UV-split copies of either layer.
                    var layers = new Dictionary<(int, Vector2), int>();
                    for (int i = 0; i < original.Length; i++)
                    {
                        var key = (vertexSkins[i], new Vector2(original[i].x, original[i].y));
                        if (!layers.TryGetValue(key, out int vertex)) layers.Add(key, vertex = i);
                        freeSurfaceLayers[i] = vertex;
                    }
                }
            }
            skins = new Matrix4x4[skinWeights.Length];
            inverseSkins = new Matrix4x4[skinWeights.Length];
            deformSkins = new bool[skinWeights.Length];
            for (int i = 0; i < weights.Length; i++)
                deformSkins[vertexSkins[i]] = true;
            bindposes = source.Source.bindposes;
            bones = source.Renderer.bones;
            if (foldDelta != null)
            {
                // Both sleeve panels share the same half-weighted elbow ring.
                // Its strongest corrective delta gives the direction the shape expands.
                Vector3 axis = Vector3.zero;
                for (int i = 0; i < weights.Length; i++)
                    if (Mathf.Abs(weights[i].weight0 - .5f) < .001f && foldDelta[i].sqrMagnitude > axis.sqrMagnitude)
                        axis = foldDelta[i];
                axis.Normalize();
                upperIndex = Array.IndexOf(bones, shoulder);
                lowerIndex = Array.IndexOf(bones, elbow);
                upperFoldAxis = bindposes[upperIndex].MultiplyVector(axis);
                lowerFoldAxis = bindposes[lowerIndex].MultiplyVector(axis);

                // For composed meshes keep the authored weight falloff across the seam.
                Vector3 pivot = bindposes[lowerIndex].inverse.MultiplyPoint3x4(Vector3.zero);
                bindArm = (pivot - bindposes[upperIndex].inverse.MultiplyPoint3x4(Vector3.zero)).normalized;
                foldRadii = new Vector3[weights.Length];
                for (int i = 0; i < weights.Length; i++)
                {
                    if (foldDelta[i].sqrMagnitude < 1e-14f) continue;
                    float overlap = 4f * weights[i].weight0 * weights[i].weight1;
                    float compressed = Mathf.Sqrt(1f - overlap * (1f - FoldLimit * FoldLimit));
                    foldRadii[i] = (original[i] - pivot) * (1f / compressed - 1f);
                }
            }
            matrices = new Matrix4x4[bindposes.Length];
            Mesh = UnityEngine.Object.Instantiate(source.Source);
            Mesh.name = source.Source.name + " Jacket Motion";
            Mesh.hideFlags = HideFlags.HideAndDontSave;
            Mesh.MarkDynamic();
            source.Renderer.sharedMesh = Mesh;
            Mesh.GetNormals(normals);
            if (normalMapped) Mesh.GetTangents(tangents);
            UpdatePose();
            if (source.Region == 0 && actor != null)
            {
                bindActorPoints = new Vector3[world.Length];
                for (int i = 0; i < world.Length; i++) bindActorPoints[i] = actor.InverseTransformPoint(world[i]);
                pocket = PocketPanel.Bind(this);
            }
            if (source.Region == 0 && actor != null)
                panelShape = new PanelShape(world, original, source.Renderer.localToWorldMatrix, actor,
                    contactFreedom, contactVertices, contactTriangles, vertexSkins);
        }

        public void UpdatePose(bool useSharedSnapshot = false)
        {
            acceptedHemCandidate = false;
            foreach (int bone in usedBones)
                matrices[bone] = (useSharedSnapshot && bonePoseSnapshot != null ? bonePoseSnapshot.Matrix(bones[bone]) :
                    bones[bone].localToWorldMatrix) * bindposes[bone];
            for (int i = 0; i < skins.Length; i++)
            {
                Matrix4x4 skin = BuildSkin(skinWeights[i]);
                // Exact equality keeps the prior inverse only for the same
                // skin pose; moving bones still rebuild it immediately.
                if (deformSkins[i] && (!skinPoseInitialized || !skins[i].Equals(skin)))
                    inverseSkins[i] = skin.inverse;
                skins[i] = skin;
            }
            skinPoseInitialized = true;
            float fold = CurrentFold(out float reserve);
            Vector3 across = Vector3.zero;
            if (reserve > 0f)
            {
                // A simulated panel can put the remaining volume into the actual
                // compressed direction, perpendicular to the joint's rotation axis.
                Quaternion turn = (matrices[upperIndex].inverse * matrices[lowerIndex]).rotation;
                across = Vector3.Cross(new Vector3(turn.x, turn.y, turn.z), bindArm).normalized;
            }
            for (int i = 0; i < original.Length; i++)
            {
                posedOriginal[i] = original[i] + (foldDelta == null ? Vector3.zero : foldDelta[i] * fold);
                if (reserve > 0f)
                    posedOriginal[i] += across * (Vector3.Dot(foldRadii[i], across) * reserve);
                world[i] = Skin(i).MultiplyPoint3x4(posedOriginal[i]);
            }
            panelShape?.CapturePose(world);
        }

        private float CurrentFold(out float reserve)
        {
            // The composed vertices already contain this shape; renderer skinning must not add it twice.
            if (foldDelta != null && Renderer.GetBlendShapeWeight(foldShape) != 0f)
                Renderer.SetBlendShapeWeight(foldShape, 0f);
            return RigFold(out reserve);
        }

        private float RigFold(out float reserve)
        {
            reserve = 0f;
            if (foldDelta == null) return 0f;
            float angle = Vector3.Angle(elbow.position - shoulder.position, wrist.position - elbow.position);
            float cosine = Mathf.Max(FoldLimit, Mathf.Cos(angle * Mathf.Deg2Rad * .5f));
            // A turned forearm can bend across the authored crease. In that case
            // the usual inverse cosine would stretch an already full-width elbow.
            // Cap it by the actual compression of the 50/50 seam along that axis.
            Vector3 upper = shoulder.TransformVector(upperFoldAxis);
            Vector3 lower = elbow.TransformVector(lowerFoldAxis);
            float combinedLength = upper.magnitude + lower.magnitude;
            float retained = combinedLength > 1e-6f ? (upper + lower).magnitude / combinedLength : 1f;
            float safeCosine = Mathf.Max(cosine, Mathf.Min(1f, retained));
            float span = 1f / FoldLimit - 1f;
            reserve = (1f / cosine - 1f / safeCosine) / span;
            return (1f / safeCosine - 1f) / span;
        }

        public Matrix4x4 Skin(int vertex) => skins[vertexSkins[vertex]];

        internal Matrix4x4 CurrentNodeSkin(int vertex, BonePoseSnapshot snapshot)
        {
            BoneWeight weight = skinWeights[vertexSkins[vertex]];
            Capture(weight.boneIndex0);
            if (weight.weight1 > 0f) Capture(weight.boneIndex1);
            if (weight.weight2 > 0f) Capture(weight.boneIndex2);
            if (weight.weight3 > 0f) Capture(weight.boneIndex3);
            return BuildSkin(weight);

            void Capture(int bone) => matrices[bone] = snapshot.Matrix(bones[bone]) * bindposes[bone];
        }

        internal sealed class BonePoseSnapshot
        {
            private readonly Dictionary<Transform, Matrix4x4> matrices = new Dictionary<Transform, Matrix4x4>(32);

            // All panels sample one completed rig without mutating its bones.
            // A new manual ApplyAt or passive copy starts a fresh snapshot,
            // even when both calls happen within the same Unity frame.
            public void BeginPose() => matrices.Clear();

            public Matrix4x4 Matrix(Transform bone)
            {
                if (!matrices.TryGetValue(bone, out Matrix4x4 matrix))
                {
                    matrix = bone.localToWorldMatrix;
                    matrices.Add(bone, matrix);
                }
                return matrix;
            }
        }

        private Matrix4x4 BuildSkin(BoneWeight weight)
        {
            Matrix4x4 result = Scale(matrices[weight.boneIndex0], weight.weight0);
            Add(ref result, weight.boneIndex1, weight.weight1);
            Add(ref result, weight.boneIndex2, weight.weight2);
            Add(ref result, weight.boneIndex3, weight.weight3);
            return result;
        }

        private void Add(ref Matrix4x4 result, int bone, float weight)
        {
            if (weight <= 0f) return;
            Matrix4x4 value = matrices[bone];
            // Preserve the original multiply/add order while avoiding column
            // extraction and matrix index switches for every distinct skin.
            result.m00 += value.m00 * weight; result.m10 += value.m10 * weight;
            result.m20 += value.m20 * weight; result.m30 += value.m30 * weight;
            result.m01 += value.m01 * weight; result.m11 += value.m11 * weight;
            result.m21 += value.m21 * weight; result.m31 += value.m31 * weight;
            result.m02 += value.m02 * weight; result.m12 += value.m12 * weight;
            result.m22 += value.m22 * weight; result.m32 += value.m32 * weight;
            result.m03 += value.m03 * weight; result.m13 += value.m13 * weight;
            result.m23 += value.m23 * weight; result.m33 += value.m33 * weight;
        }

        private static Matrix4x4 Scale(Matrix4x4 value, float weight)
        {
            value.m00 *= weight; value.m10 *= weight; value.m20 *= weight; value.m30 *= weight;
            value.m01 *= weight; value.m11 *= weight; value.m21 *= weight; value.m31 *= weight;
            value.m02 *= weight; value.m12 *= weight; value.m22 *= weight; value.m32 *= weight;
            value.m03 *= weight; value.m13 *= weight; value.m23 *= weight; value.m33 *= weight;
            return value;
        }

        public int Deform(Vector3[] displacements, PlayerScarfBodyContacts contacts,
            Transform heldPanelGrip = null, float weaponAccessAmount = 0f, bool deferWrite = false)
        {
            BeginDeformation(contacts);
            UpdateWeaponAccessFreedom(heldPanelGrip, weaponAccessAmount);
            ApplyWeaponAccess(heldPanelGrip, weaponAccessAmount);
            for (int i = 0; i < world.Length; i++)
            {
                float freedom = binding.Freedom[i];
                if (freedom <= 0f) continue;
                world[i] += Vector3.Lerp(displacements[binding.FirstNode[i]], displacements[binding.SecondNode[i]],
                    binding.SecondWeight[i]) * freedom;
            }
            int contactCount = ResolveDeformation(contacts);
            if (!deferWrite) CommitDeformation();
            return contactCount;
        }

        private void BeginDeformation(PlayerScarfBodyContacts contacts)
        {
            acceptedHemCandidate = false;
            LastDeformGeometryWrites = 0;
            LastHemCandidateReused = false;
            falseFreeValid = false;
            if (pointQueryCache == null || !ReferenceEquals(pointQueryCache.Owner, contacts))
                pointQueryCache = contacts.CreatePointQueryCache(world.Length + (clearAreaPoints?.Length ?? 0));
            // The posed body/equipment stays fixed throughout this solve.
            // Reuse only an unchanged point that was already found clear.
            Array.Clear(clearVertices, 0, clearVertices.Length);
            if (clearAreaSamples != null) Array.Clear(clearAreaSamples, 0, clearAreaSamples.Length);
        }

        private int ResolveDeformation(PlayerScarfBodyContacts contacts)
        {
            if (freeSurfaceOriginal != null) Array.Copy(world, freeSurfaceOriginal, world.Length);
            panelShape?.CaptureRaw(world);
            int contactCount;
            // A whole free patch can already share one current support plane
            // outside every body hull/gear and across every sampled face. If
            // its material edges also need no shortening, repeating point
            // and area escapes adds work without changing a valid surface.
            if (!TryNativeSolve(contacts, world, out contactCount))
            {
                bool coherent = ResolveFreePanelSurface(contacts, world);
                if (coherent && (panelShape == null ||
                    panelShape.LimitMaterialDistances(world, contacts, passes: 1, queryCache: pointQueryCache)))
                {
                    Array.Copy(freeSurfaceOriginal, world, world.Length);
                    coherent = false;
                }
                if (coherent) contactCount = world.Length;
                else
                {
                    contactCount = ResolveSurfacePoints(contacts, world);
                    contactCount += ResolvePanelContacts(contacts, areaPasses: freeSurfaceOriginal == null ? 4 : 2);
                    if (ResolveFreePanelSurface(contacts, world)) contactCount += world.Length;
                    panelShape?.LimitMaterialDistances(world, contacts, queryCache: pointQueryCache);
                }
            }
            return contactCount;
        }

        internal void CaptureTransitionResidual()
        {
            transitionResidual ??= new Vector3[output.Length];
            for (int i = 0; i < output.Length; i++) transitionResidual[i] = output[i] - posedOriginal[i];
        }

        internal int DeformBakedTransition(float[] from, float[] to, float sampleAlpha, float transitionAlpha,
            ref int offset, PlayerScarfBodyContacts contacts)
        {
            BeginDeformation(contacts);
            UpdateWeaponAccessFreedom(null, 0f);
            // Both endpoints include the complete accepted hem/area response.
            // Interpolate before collision/material resolution, never after it.
            offset += 6;
            for (int i = 0; i < world.Length; i++)
            {
                Vector3 destination = original[i] + ReadVector(from, to, sampleAlpha, ref offset);
                offset += normalMapped ? 7 : 3;
                Vector3 local = contactFreedom[i] <= 0f ? posedOriginal[i] :
                    Vector3.Lerp(posedOriginal[i] + transitionResidual[i], destination, transitionAlpha);
                world[i] = Skin(i).MultiplyPoint3x4(local);
            }
            return ResolveDeformation(contacts);
        }

        internal int BlendLiveTransition(float alpha, PlayerScarfBodyContacts contacts)
        {
            BeginDeformation(contacts);
            for (int i = 0; i < world.Length; i++)
                if (contactFreedom[i] > 0f)
                    world[i] = Vector3.Lerp(Skin(i).MultiplyPoint3x4(posedOriginal[i] + transitionResidual[i]), world[i], alpha);
            // The live target was already solved, including authored hem folds;
            // resolve only the mixed candidate without applying that fold twice.
            return ResolveDeformation(contacts);
        }

        internal void CommitDeformation()
        {
            for (int i = 0; i < output.Length; i++)
                output[i] = contactFreedom[i] <= 0f ? posedOriginal[i] : inverseSkins[vertexSkins[i]].MultiplyPoint3x4(world[i]);
            Write();
        }

        private bool TryNativeSolve(PlayerScarfBodyContacts contacts, Vector3[] positions, out int contactCount)
        {
            contactCount = 0;
            if (panelShape == null || !panelShape.HasPins || nativeSnapshot == null || !PlayerScarfBodyContacts.NativeClothSupported) return false;
            nativeWork ??= panelShape.CreateNativeWork();
            using var profile = NativeSolverMarker.Auto();
            if (!nativeWork.Run(positions, contactFreedom, panelShape.MaterialLengths, contacts, nativeSnapshot, out contactCount)) return false;
            TotalNativeSolves++;
            if (nativeWork.ExecutedInBurst) TotalBurstNativeSolves++;
            return true;
        }

        private bool TryNativeArea(PlayerScarfBodyContacts contacts, Vector3[] positions,
            bool constrainMaterial, float maximumStretch, int areaPasses, out int contactCount)
        {
            contactCount = 0;
            if (panelShape == null || nativeSnapshot == null || !PlayerScarfBodyContacts.NativeClothSupported) return false;
            nativeWork ??= panelShape.CreateNativeWork();
            using var profile = NativeAreaMarker.Auto();
            if (!nativeWork.Run(positions, contactFreedom, panelShape.MaterialLengths, contacts, nativeSnapshot, out contactCount,
                initialResolve: false, finalMaterial: false, constrainMaterial: constrainMaterial,
                maximumStretch: maximumStretch, areaPasses: areaPasses,
                materialPasses: freeSurfaceOriginal == null ? 8 : 2)) return false;
            TotalNativeAreaSolves++;
            if (nativeWork.ExecutedInBurst) TotalBurstNativeAreaSolves++;
            return true;
        }

        internal bool TryCompareNativeSolver(PlayerScarfBodyContacts contacts, out Vector3[] managed,
            out Vector3[] native, out int managedContacts, out int nativeContacts, out bool executedInBurst)
        {
            managed = native = null; managedContacts = nativeContacts = 0; executedInBurst = false;
            if (panelShape == null || !panelShape.HasPins) return false;
            if (nativeSnapshot == null || !nativeSnapshot.Capture(contacts, force: true)) return false;
            managed = (Vector3[])panelShape.Raw.Clone(); native = (Vector3[])panelShape.Raw.Clone();
            Array.Clear(clearVertices, 0, clearVertices.Length);
            Array.Clear(clearAreaSamples, 0, clearAreaSamples.Length);
            managedContacts = ResolveSurfacePoints(contacts, managed);
            managedContacts += ResolvePanelContacts(contacts, managed, preferNative: false);
            panelShape.LimitMaterialDistances(managed, contacts, queryCache: pointQueryCache);
            if (!TryNativeSolve(contacts, native, out nativeContacts)) return false;
            executedInBurst = nativeWork.ExecutedInBurst;
            return true;
        }

        internal bool TryCompareNativeArea(PlayerScarfBodyContacts contacts, bool constrainMaterial, int areaPasses,
            out Vector3[] managed, out Vector3[] native, out int managedContacts, out int nativeContacts,
            out bool executedInBurst)
        {
            managed = native = null; managedContacts = nativeContacts = 0; executedInBurst = false;
            if (panelShape == null || contactTriangles == null || contactTriangles.Length == 0) return false;
            if (nativeSnapshot == null || !nativeSnapshot.Capture(contacts, force: true)) return false;
            managed = (Vector3[])panelShape.Raw.Clone();
            Array.Clear(clearVertices, 0, clearVertices.Length);
            Array.Clear(clearAreaSamples, 0, clearAreaSamples.Length);
            ResolveSurfacePoints(contacts, managed);
            native = (Vector3[])managed.Clone();
            managedContacts = ResolvePanelContacts(contacts, managed, constrainMaterial, areaPasses: areaPasses,
                preferNative: false);
            if (!TryNativeArea(contacts, native, constrainMaterial, 1.16f, areaPasses, out nativeContacts)) return false;
            executedInBurst = nativeWork.ExecutedInBurst;
            return true;
        }

        // One immutable snapshot of this jacket owner's contacts pose. Every
        // surface job reads it synchronously; each keeps its own mutable solve.
        internal sealed class NativeSnapshot : IDisposable
        {
            private NativeArray<PlayerJacketSurfaceJob.BodyProxy> bodies;
            private NativeArray<Plane> planes;
            private NativeArray<PlayerEquipmentContacts.BoxSnapshot> boxes;
            private PlayerScarfBodyContacts owner;
            private uint poseVersion, equipmentVersion;
            private bool ready;
            private int bodyCount, planeCount, boxCount;
            public int BodyCount => bodyCount;
            public NativeArray<PlayerJacketSurfaceJob.BodyProxy> Bodies => bodies.GetSubArray(0, bodyCount);
            public NativeArray<Plane> Planes => planes.GetSubArray(0, planeCount);
            public NativeArray<PlayerEquipmentContacts.BoxSnapshot> Boxes => boxes.GetSubArray(0, boxCount);
            public bool HasEquipmentBounds { get; private set; }
            public Vector3 EquipmentMinimum { get; private set; }
            public Vector3 EquipmentMaximum { get; private set; }
            public long CaptureCount { get; private set; }
            public long ReuseCount { get; private set; }

            public bool Capture(PlayerScarfBodyContacts contacts, bool force = false)
            {
                if (!force && ReferenceEquals(owner, contacts) && poseVersion == contacts.ClothPoseVersion &&
                    equipmentVersion == contacts.ClothEquipmentVersion)
                {
                    if (ready) ReuseCount++;
                    return ready;
                }
                ready = false;
                owner = contacts; poseVersion = contacts.ClothPoseVersion; equipmentVersion = contacts.ClothEquipmentVersion;
                if (!contacts.TryGetClothSnapshotSizes(out bodyCount, out planeCount, out boxCount)) return false;
                try
                {
                    Ensure(ref bodies, bodyCount); Ensure(ref planes, Math.Max(1, planeCount)); Ensure(ref boxes, Math.Max(32, boxCount));
                    contacts.CopyClothSnapshot(bodies, planes, boxes);
                    HasEquipmentBounds = contacts.TryGetClothEquipmentBounds(out Bounds equipmentBounds);
                    EquipmentMinimum = equipmentBounds.min; EquipmentMaximum = equipmentBounds.max;
                    ready = true;
                    CaptureCount++;
                    return true;
                }
                catch { Dispose(); throw; }
            }

            private static void Ensure<T>(ref NativeArray<T> buffer, int count) where T : struct
            {
                if (buffer.IsCreated && buffer.Length >= count) return;
                Dispose(ref buffer);
                buffer = new NativeArray<T>(Mathf.NextPowerOfTwo(Math.Max(1, count)), Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }
            private static void Dispose<T>(ref NativeArray<T> buffer) where T : struct
            { if (buffer.IsCreated) buffer.Dispose(); buffer = default; }
            public void Dispose()
            {
                Dispose(ref bodies); Dispose(ref planes); Dispose(ref boxes);
                owner = null; ready = false;
            }
        }

        private sealed class NativeWork : IDisposable
        {
            private NativeArray<Vector3> positions, clearVertexPoints, clearAreaPoints;
            private NativeArray<float> freedom, lengths;
            private NativeArray<int> canonical, layers, pinned, layerFirst, layerMembers, populated, duplicates, triangles,
                moved, clearVertices, clearArea, hints;
            private NativeArray<PlayerJacketSurfaceJob.Edge> edges;
            public bool ExecutedInBurst { get; private set; }

            public NativeWork(float[] freedom, int[] canonical, int[] layers, bool[] pinned,
                (int A, int B)[] edges, float[] lengths, int[][] members, int[] populated, int[] duplicates, int[] triangles)
            {
                try
                {
                    int count = freedom.Length, samples = triangles.Length / 3 * 4;
                    positions = Buffer<Vector3>(count); clearVertexPoints = Buffer<Vector3>(count); clearAreaPoints = Buffer<Vector3>(samples);
                    this.freedom = new NativeArray<float>(freedom, Allocator.Persistent);
                    this.lengths = new NativeArray<float>(lengths, Allocator.Persistent);
                    this.canonical = new NativeArray<int>(canonical, Allocator.Persistent);
                    this.layers = new NativeArray<int>(layers, Allocator.Persistent);
                    this.populated = new NativeArray<int>(populated, Allocator.Persistent);
                    this.duplicates = new NativeArray<int>(duplicates, Allocator.Persistent);
                    this.triangles = new NativeArray<int>(triangles, Allocator.Persistent);
                    this.pinned = Buffer<int>(count); this.edges = Buffer<PlayerJacketSurfaceJob.Edge>(edges.Length);
                    for (int i = 0; i < count; i++) this.pinned[i] = pinned[i] ? 1 : 0;
                    for (int i = 0; i < edges.Length; i++) this.edges[i] = new PlayerJacketSurfaceJob.Edge { A = edges[i].A, B = edges[i].B };
                    var first = new int[count + 1]; var flat = new List<int>();
                    for (int i = 0; i < count; i++) { first[i] = flat.Count; if (members[i] != null) flat.AddRange(members[i]); }
                    first[count] = flat.Count;
                    layerFirst = new NativeArray<int>(first, Allocator.Persistent);
                    layerMembers = new NativeArray<int>(flat.ToArray(), Allocator.Persistent);
                    moved = Buffer<int>(count); clearVertices = Buffer<int>(count); clearArea = Buffer<int>(samples);
                }
                catch { Dispose(); throw; }
            }

            public bool Run(Vector3[] solved, float[] currentFreedom, float[] currentLengths,
                PlayerScarfBodyContacts contacts, NativeSnapshot snapshot, out int contactCount, bool initialResolve = true,
                bool finalMaterial = true, bool constrainMaterial = true, float maximumStretch = 1.16f,
                int areaPasses = 4, int materialPasses = 8)
            {
                contactCount = 0;
                if (!snapshot.Capture(contacts)) return false;
                foreach (Vector3 p in solved)
                    if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z)) return false;
                int hintCount = (solved.Length + clearArea.Length) * snapshot.BodyCount;
                if (!hints.IsCreated || hints.Length != hintCount)
                { Dispose(ref hints); hints = new NativeArray<int>(hintCount, Allocator.Persistent); }
                NativeArray<Vector3>.Copy(solved, positions);
                NativeArray<float>.Copy(currentFreedom, freedom); NativeArray<float>.Copy(currentLengths, lengths);
                var job = new PlayerJacketSurfaceJob
                {
                    Positions = positions, Freedom = freedom, MaterialLengths = lengths, Canonical = canonical, Layers = layers,
                    Pinned = pinned, LayerFirst = layerFirst, LayerMembers = layerMembers, PopulatedLayers = populated,
                    DuplicateVertices = duplicates, Triangles = triangles, Edges = edges,
                    Bodies = snapshot.Bodies, Planes = snapshot.Planes, Boxes = snapshot.Boxes,
                    MovedLayers = moved, ClearVertices = clearVertices, ClearArea = clearArea, PlaneHints = hints,
                    ClearVertexPoints = clearVertexPoints, ClearAreaPoints = clearAreaPoints, MaximumStretch = maximumStretch,
                    InitialResolve = initialResolve ? 1 : 0, FinalMaterial = finalMaterial ? 1 : 0,
                    ConstrainMaterial = constrainMaterial ? 1 : 0, AreaPasses = areaPasses, MaterialPasses = materialPasses,
                    HasEquipmentBounds = snapshot.HasEquipmentBounds ? 1 : 0,
                    EquipmentMinimum = snapshot.EquipmentMinimum, EquipmentMaximum = snapshot.EquipmentMaximum
                };
                PlayerJacketSurfaceJob.RunSynchronous(ref job);
                NativeArray<Vector3>.Copy(positions, solved);
                ExecutedInBurst = job.ManagedExecution == 0; contactCount = job.ContactCount;
                return true;
            }

            private static NativeArray<T> Buffer<T>(int count) where T : struct =>
                new NativeArray<T>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            private static void Dispose<T>(ref NativeArray<T> buffer) where T : struct
            { if (buffer.IsCreated) buffer.Dispose(); buffer = default; }
            public void Dispose()
            {
                Dispose(ref positions); Dispose(ref clearVertexPoints); Dispose(ref clearAreaPoints); Dispose(ref freedom); Dispose(ref lengths);
                Dispose(ref canonical); Dispose(ref layers); Dispose(ref pinned); Dispose(ref layerFirst); Dispose(ref layerMembers);
                Dispose(ref populated); Dispose(ref duplicates); Dispose(ref triangles); Dispose(ref moved); Dispose(ref clearVertices);
                Dispose(ref clearArea); Dispose(ref hints); Dispose(ref edges);
            }
        }

        private int ResolveSurfacePoints(PlayerScarfBodyContacts contacts, Vector3[] positions)
        {
            int count = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                if (contactFreedom[i] <= 0f) continue;
                Vector3 point = positions[i];
                if (clearVertices[i] && point.Equals(clearVertexPoints[i])) continue;
                if (contacts.ResolvePointCached(ref point, pointQueryCache, i))
                {
                    positions[i] = point;
                    clearVertices[i] = false;
                    count++;
                }
                else { clearVertices[i] = true; clearVertexPoints[i] = point; }
            }
            return count;
        }

        private bool ResolveFreePanelSurface(PlayerScarfBodyContacts contacts, Vector3[] positions)
        {
            if (freeSurfaceOriginal == null) return false;
            using var profile = FreeSurfaceMarker.Auto();
            TotalFreeSurfaceQueries++;
            if (falseFreeValid && ReferenceEquals(falseFreeOwner, contacts) &&
                falseFreePoseVersion == contacts.ClothPoseVersion &&
                falseFreeEquipmentVersion == contacts.ClothEquipmentVersion &&
                SamePoints(freeSurfaceOriginal, falseFreeOriginal) && SamePoints(positions, falseFreeInput))
            {
                TotalFreeSurfaceMemoHits++;
                return false;
            }
            bool result = contacts.ResolveFreeSurface(freeSurfaceOriginal, positions, contactTriangles,
                freeSurfaceLayers, freeSurfaceDepths, freeSurfaceCandidate, freeSurfaceBest);
            falseFreeValid = !result;
            if (!result)
            {
                Array.Copy(freeSurfaceOriginal, falseFreeOriginal, freeSurfaceOriginal.Length);
                Array.Copy(positions, falseFreeInput, positions.Length);
                falseFreeOwner = contacts;
                falseFreePoseVersion = contacts.ClothPoseVersion;
                falseFreeEquipmentVersion = contacts.ClothEquipmentVersion;
            }
            return result;

            static bool SamePoints(Vector3[] a, Vector3[] b)
            {
                for (int i = 0; i < a.Length; i++)
                    if (a[i].x != b[i].x || a[i].y != b[i].y || a[i].z != b[i].z) return false;
                return true;
            }
        }

        internal bool TryCompareFreeSurfaceMemo(PlayerScarfBodyContacts contacts, Vector3 originalOffset,
            Vector3 inputOffset, Action invalidateContacts, out Vector3[] reference, out Vector3[] cached,
            out bool referenceResult, out bool cachedResult, out long reuseDelta)
        {
            reference = cached = null; referenceResult = cachedResult = false; reuseDelta = 0;
            if (freeSurfaceOriginal == null) return false;
            Vector3[] savedOriginal = (Vector3[])freeSurfaceOriginal.Clone();
            try
            {
                Array.Copy(world, freeSurfaceOriginal, world.Length);
                cached = (Vector3[])world.Clone();
                falseFreeValid = false;
                if (ResolveFreePanelSurface(contacts, cached)) return false;
                for (int i = 0; i < cached.Length; i++)
                { freeSurfaceOriginal[i] += originalOffset; cached[i] += inputOffset; }
                invalidateContacts?.Invoke();
                reference = (Vector3[])cached.Clone();
                referenceResult = contacts.ResolveFreeSurface(freeSurfaceOriginal, reference, contactTriangles,
                    freeSurfaceLayers, freeSurfaceDepths, freeSurfaceCandidate, freeSurfaceBest);
                long before = TotalFreeSurfaceMemoHits;
                cachedResult = ResolveFreePanelSurface(contacts, cached);
                reuseDelta = TotalFreeSurfaceMemoHits - before;
                return true;
            }
            finally
            {
                Array.Copy(savedOriginal, freeSurfaceOriginal, savedOriginal.Length);
                falseFreeValid = false;
            }
        }

        internal void ClearWeaponAccess()
        {
            acceptedHemCandidate = false;
            weaponAccessVertex = -1;
        }

        // The four lower panels already have private deformation buffers.
        // Cache their full, folded-out bellows in bind space once. The skin
        // then carries the fabric with the hips, also in a reflected pose.
        private sealed class PocketPanel
        {
            private readonly Player3DCharacterPresentation hero;
            private readonly bool left;
            private readonly Vector3[] travel;
            private float lastFill;
            private uint lastVersion;

            public static PocketPanel Bind(PlayerJacketClothSurface panel)
            {
                if (!panel.actor.TryGetComponent(out Player3DCharacterPresentation owner) || !owner.Registry)
                    return null;
                foreach (var part in owner.Registry.MeshBindings)
                {
                    if (part == null || part.Renderer != panel.Renderer) continue;
                    return part.MeshName switch
                    {
                        "CLO_JacketPocketHip.L" => new PocketPanel(panel, owner, true, false),
                        "CLO_JacketPocketHip.R" => new PocketPanel(panel, owner, false, false),
                        "CLO_JacketFlapHip.L" => new PocketPanel(panel, owner, true, true),
                        "CLO_JacketFlapHip.R" => new PocketPanel(panel, owner, false, true),
                        _ => null
                    };
                }
                return null;
            }

            private PocketPanel(PlayerJacketClothSurface panel, Player3DCharacterPresentation owner,
                bool isLeft, bool flap)
            {
                hero = owner;
                left = isLeft;
                var points = panel.bindActorPoints;
                travel = new Vector3[points.Length];
                Bounds box = new Bounds(points[0], Vector3.zero);
                foreach (Vector3 point in points) box.Encapsulate(point);
                float sign = left ? -1f : 1f;
                for (int i = 0; i < points.Length; ++i)
                {
                    Vector3 point = points[i];
                    float outer = Mathf.InverseLerp(-box.extents.x, box.extents.x, sign * (point.x - box.center.x));
                    float height = Mathf.InverseLerp(box.min.y, box.max.y, point.y);
                    // The back ring is sewn into the coat. Its next ring has
                    // the same XY in the source and projects toward the viewer.
                    if (!flap && IsBacking(points, i)) continue;
                    float load = flap ? 1f : Mathf.Lerp(.35f, 1f, height);
                    float width = outer * .023f * load;
                    float forward = (.017f + .045f * outer) * load;
                    float rise = -.012f * height * outer;
                    if (flap)
                    {
                        // Roll the lower edge and its stud over the knuckles.
                        // Keep the upper seam against the opening.
                        float lip = 1f - height;
                        forward += .010f * lip - .006f * height;
                        rise += .002f * lip;
                    }
                    Vector3 offset = new Vector3(sign * width, rise, forward);
                    travel[i] = panel.inverseSkins[panel.vertexSkins[i]].MultiplyVector(
                        panel.actor.TransformVector(offset));
                }
            }

            private static bool IsBacking(Vector3[] points, int vertex)
            {
                for (int j = 0; j < points.Length; ++j)
                {
                    Vector3 delta = points[j] - points[vertex];
                    if (delta.z > .010f && delta.x * delta.x + delta.y * delta.y < .004f * .004f)
                        return true;
                }
                return false;
            }

            public bool Apply(PlayerJacketClothSurface panel)
            {
                float fill = hero && hero.isActiveAndEnabled && panel.Renderer.enabled ? hero.PocketFill(left) : 0f;
                if (fill <= 0f) return false;
                if (lastFill == fill && lastVersion == panel.GeometryVersion &&
                    !panel.rigPoseActive && panel.Renderer.sharedMesh == panel.Mesh) return true;
                lastFill = fill;
                for (int i = 0; i < travel.Length; ++i)
                    panel.output[i] = panel.original[i] + travel[i] * fill;
                panel.Write();
                lastVersion = panel.GeometryVersion;
                return true;
            }
        }

        internal void ApplyRigAppearance(Transform grip, float amount, bool useSharedSnapshot)
        {
            LastDeformGeometryWrites = 0;
            LastHemCandidateReused = false;
            if (grip == null || amount <= 0f || bindActorPoints == null)
            {
                if (pocket != null && pocket.Apply(this)) return;
                RestoreRigPose();
                return;
            }
            UpdatePose(useSharedSnapshot);
            UpdateWeaponAccessFreedom(grip, amount);
            ApplyWeaponAccess(grip, amount);
            // This is the authored hand action only: no inertia, wind,
            // body/equipment contacts, material constraints or bake decoding.
            CommitDeformation();
            if (Renderer.sharedMesh != Mesh) Renderer.sharedMesh = Mesh;
            UpdateRendererBounds();
            rigPoseActive = false;
        }

        // Keep the prepared skin on our existing private mesh. The immutable
        // imported source remains the reference for contacts and Editor bakes.
        private bool fitted;

        internal void FitOpenJacket(Transform root)
        {
            if (fitted) return;
            fitted = true;
            PlayerJacketGaitRig.OpenFront(root, Renderer, original, false);
            rigPoseActive = false;
            RestoreRigPose();
        }

        internal void RestoreRigPose()
        {
            if (!rigPoseActive)
            {
                acceptedHemCandidate = false;
                acceptedHemOwner = null;
                acceptedHemFold = default;
                falseFreeValid = false;
                falseFreeOwner = null;
                weaponAccessVertex = -1;
                pointQueryCache = null;
                if (transitionResidual != null) Array.Clear(transitionResidual, 0, transitionResidual.Length);
                Array.Copy(baseContactFreedom, contactFreedom, contactFreedom.Length);
                Array.Copy(original, output, original.Length);
                Array.Copy(original, posedOriginal, original.Length);
                if (fitted) Write();
                else
                {
                    Renderer.sharedMesh = Source;
                    Renderer.localBounds = binding.AuthoredBounds;
                }
                rigPoseActive = true;
            }
            if (foldShape >= 0)
            {
                float weight = RigFold(out _) * 100f;
                if (Renderer.GetBlendShapeWeight(foldShape) != weight)
                    Renderer.SetBlendShapeWeight(foldShape, weight);
            }
        }

        private void UpdateWeaponAccessFreedom(Transform grip, float amount)
        {
            if (bindActorPoints == null) return;
            Matrix4x4 worldToActor = actor.worldToLocalMatrix;
            float handHeight = grip == null ? 0f : worldToActor.MultiplyPoint3x4(grip.position).y;
            for (int i = 0; i < world.Length; i++)
            {
                // The left hand can lift the chest-height inner edge above the
                // ordinary free hem. Release only its local access region.
                Vector3 bind = bindActorPoints[i];
                bool access = amount > 0f && grip != null && bind.x < -.01f && bind.z > .025f &&
                    Mathf.Abs(worldToActor.MultiplyPoint3x4(world[i]).y - handHeight) < .20f;
                contactFreedom[i] = access ? 1f : baseContactFreedom[i];
            }
        }

        private void ApplyWeaponAccess(Transform grip, float amount)
        {
            if (grip == null || amount <= 0f || bindActorPoints == null)
            { weaponAccessVertex = -1; return; }
            // Grasp the free inner edge of the left front panel. Picking the
            // closest outer panel only dents the pocket and leaves the jacket
            // opening across the holster. The actual hand supplies the target.
            Matrix4x4 worldToActor = actor.worldToLocalMatrix;
            Vector3 gripPosition = grip.position;
            Vector3 hand = worldToActor.MultiplyPoint3x4(gripPosition);
            if (weaponAccessVertex < 0 || amount < .95f)
            {
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < world.Length; i++)
                {
                    Vector3 bind = bindActorPoints[i];
                    if (contactFreedom[i] <= 0f || bind.x <= -.11f || bind.x >= -.01f || bind.z <= .025f) continue;
                    Vector3 posed = worldToActor.MultiplyPoint3x4(world[i]);
                    float distance = 4f * (bind.x + .025f) * (bind.x + .025f) +
                        (posed.y - hand.y) * (posed.y - hand.y) + .1f * (posed.z - hand.z) * (posed.z - hand.z);
                    if (distance >= nearest) continue;
                    nearest = distance; weaponAccessVertex = i;
                }
            }
            if (weaponAccessVertex < 0) return;
            Vector3 delta = Vector3.ClampMagnitude(gripPosition - world[weaponAccessVertex], .24f) * amount;
            Vector3 reference = bindActorPoints[weaponAccessVertex];
            for (int i = 0; i < world.Length; i++)
            {
                if (contactFreedom[i] <= 0f || bindActorPoints[i].x >= 0f || bindActorPoints[i].z <= .025f) continue;
                float influence = 1f - Mathf.SmoothStep(0f, 1f,
                    Vector3.Distance(bindActorPoints[i], reference) / .24f);
                world[i] += delta * influence;
            }
        }

        internal bool TryHemFold(PlayerScarfBodyContacts contacts, Transform actor,
            PlayerJacketClothSurface[] panels, out HemFoldSet folds)
        {
            folds = default;
            if (panelShape == null || !panelShape.HasPins ||
                !contacts.TryHemObstacle(panelShape.Raw, contactFreedom, actor, out Bounds obstacle, out float side)) return false;
            // Material limits can shorten an edge across a deeply raised
            // thigh. Retain the established coherent fold for residual area
            // contacts even when that edge no longer exceeds the stretch gate.
            if (!panelShape.Stretched(world) && panelShape.Clear(world, contacts)) return false;
            // The lifted row sits over the raised thigh; lower rows retain
            // the hanging hem. A little lateral room chooses one coherent
            // escape side instead of adjacent corners passing opposite ways.
            // A horizontal thigh can obstruct a lower row while the upper
            // row already clears it. Try a small extra outward reserve before
            // lifting clear upper fabric; both candidates obey the same gates.
            bool hasOther = contacts.TryHemObstacle(panelShape.Raw, contactFreedom, actor, out Bounds other,
                out float otherSide, -side);
            for (int motion = 0; motion < 2; motion++)
            {
                for (int candidate = 0; candidate < 2; candidate++)
                {
                    folds = new HemFoldSet(Create(obstacle, side, candidate, motion == 0 ? 1f : 0f));
                    if (Accept(folds)) return true;
                }
                // Both thighs can obstruct the hem in a crouch. Compose the
                // disjoint halves from the same raw fabric state before
                // testing; sequential application would restore one half.
                if (hasOther)
                    for (int candidate = 0; candidate < 2; candidate++)
                    {
                        float secondary = motion == 0 ? 1f : 0f;
                        folds = new HemFoldSet(Create(obstacle, side, candidate, secondary),
                            Create(other, otherSide, candidate, secondary));
                        if (Accept(folds)) return true;
                    }
                // Secondary hem motion can stretch an otherwise feasible
                // deep fold. Retry from the skinned fabric pose only after
                // the full-motion one- and two-thigh candidates fail.
            }
            // At extreme hip poses the authored lift gradient can stretch a
            // small pocket or placket. Keep free patches compact, then reuse
            // area contacts and the original deep-fold stretch bound.
            for (int candidate = 0; candidate < 2; candidate++)
            {
                folds = new HemFoldSet(Create(obstacle, side, candidate, 0f), refineContacts: true);
                if (Accept(folds)) return true;
                if (!hasOther) continue;
                folds = new HemFoldSet(Create(obstacle, side, candidate, 0f),
                    Create(other, otherSide, candidate, 0f), refineContacts: true);
                if (Accept(folds)) return true;
            }
            return false;

            bool Accept(HemFoldSet candidate)
            {
                foreach (PlayerJacketClothSurface panel in panels)
                    if (!panel.AcceptsHemFold(candidate, contacts, actor)) return false;
                return true;
            }

            HemFold Create(Bounds bounds, float half, int reserve, float secondary)
            {
                float rise = Mathf.Ceil(Mathf.Max(0f, bounds.max.y - panelShape.Peak) * .8f / .02f) * .02f;
                float outside = half < 0f ? bounds.min.x - panelShape.HalfWidth * .195f :
                    bounds.max.x + panelShape.HalfWidth * .195f;
                return new HemFold(half, outside + half * reserve * .02f, rise, panelShape.Start,
                    panelShape.Middle, panelShape.Peak, panelShape.Pin, secondary);
            }
        }

        private bool AcceptsHemFold(HemFoldSet folds, PlayerScarfBodyContacts contacts, Transform actor)
        {
            if (panelShape == null) return true;
            BuildHemCandidate(folds, contacts, actor);
            if (!panelShape.Clear(contacts) || panelShape.Stretched(panelShape.Candidate)) return false;
            // Candidate belongs only to this unchanged surface solve. Another
            // candidate, pose, or deformation invalidates it before any reuse.
            acceptedHemCandidate = true;
            acceptedHemFold = folds;
            acceptedHemOwner = contacts;
            acceptedHemPoseVersion = contacts.ClothPoseVersion;
            acceptedHemEquipmentVersion = contacts.ClothEquipmentVersion;
            acceptedHemActorMatrix = actor.localToWorldMatrix;
            return true;
        }

        internal bool ApplyHemFold(HemFoldSet folds, PlayerScarfBodyContacts contacts, Transform actor,
            bool deferWrite = false)
        {
            if (panelShape == null) return false;
            bool reuse = acceptedHemCandidate && acceptedHemFold.Matches(folds) &&
                ReferenceEquals(acceptedHemOwner, contacts) && acceptedHemPoseVersion == contacts.ClothPoseVersion &&
                acceptedHemEquipmentVersion == contacts.ClothEquipmentVersion &&
                acceptedHemActorMatrix.Equals(actor.localToWorldMatrix);
            if (!reuse)
            {
                BuildHemCandidate(folds, contacts, actor);
                if (!panelShape.Clear(contacts) || panelShape.Stretched(panelShape.Candidate)) return false;
            }
            acceptedHemCandidate = false;
            LastHemCandidateReused = reuse;
            Array.Copy(panelShape.Candidate, world, world.Length);
            if (!deferWrite) CommitDeformation();
            return true;
        }

        private void BuildHemCandidate(HemFoldSet folds, PlayerScarfBodyContacts contacts, Transform actor)
        {
            acceptedHemCandidate = false;
            panelShape.Apply(folds, world, actor);
            if (!folds.RefineContacts) return;
            if (freeSurfaceOriginal != null) Array.Copy(panelShape.Candidate, freeSurfaceOriginal, world.Length);
            // Extreme authored folds retain their established refinement;
            // the smaller ordinary-frame budget does not alter this fallback.
            ResolvePanelContacts(contacts, panelShape.Candidate, constrainMaterial: false, areaPasses: 4);
            ResolveFreePanelSurface(contacts, panelShape.Candidate);
            if (panelShape.Stretched(panelShape.Candidate))
                panelShape.LimitMaterialDistances(panelShape.Candidate, contacts, maximumStretch: 1.96f, passes: 1,
                    queryCache: pointQueryCache);
        }

        internal readonly struct HemFold
        {
            public readonly float Side, Lateral, Lift, Start, Middle, Peak, Pin, SecondaryMotion;
            public HemFold(float side, float lateral, float lift, float start, float middle, float peak, float pin,
                float secondaryMotion = 1f)
            { Side = side; Lateral = lateral; Lift = lift; Start = start; Middle = middle; Peak = peak; Pin = pin;
                SecondaryMotion = secondaryMotion; }
            internal bool Matches(HemFold other) => Side.Equals(other.Side) && Lateral.Equals(other.Lateral) &&
                Lift.Equals(other.Lift) && Start.Equals(other.Start) && Middle.Equals(other.Middle) &&
                Peak.Equals(other.Peak) && Pin.Equals(other.Pin) && SecondaryMotion.Equals(other.SecondaryMotion);
        }

        internal readonly struct HemFoldSet
        {
            public readonly HemFold First, Second;
            public readonly bool RefineContacts;
            public HemFoldSet(HemFold first, HemFold second = default, bool refineContacts = false)
            { First = first; Second = second; RefineContacts = refineContacts; }
            internal bool Matches(HemFoldSet other) => RefineContacts == other.RefineContacts &&
                First.Matches(other.First) && Second.Matches(other.Second);
        }

        // Cached cloth particles join UV splits and the two extrusion layers.
        // This is a contact fallback for overstretched panels, rather than a
        // second per-frame mesh/physics simulation.
        private sealed class PanelShape
        {
            public readonly Vector3[] Raw, Candidate;
            public readonly bool HasPins;
            public readonly float HalfWidth, Start, Middle, Peak, Pin;
            private readonly Vector3[] bind, pose;
            private readonly int[] canonical, triangles, layers;
            private readonly (int A, int B)[] edges;
            private readonly bool[] pinned;
            private readonly float[] freedom;
            private readonly float[] materialLengths;
            private readonly int[][] layerMembers;
            private readonly int[] populatedLayers, duplicateVertices;
            private readonly bool[] movedLayers;
            private readonly Vector3 centre;

            public PanelShape(Vector3[] source, Vector3[] authored, Matrix4x4 authoredToWorld, Transform actor,
                float[] freedom, int[] canonical, int[] triangles, int[] skins)
            {
                this.freedom = freedom; this.canonical = canonical; this.triangles = triangles;
                int count = source.Length;
                Raw = new Vector3[count]; Candidate = new Vector3[count]; pose = (Vector3[])source.Clone();
                bind = new Vector3[count]; layers = new int[count]; pinned = new bool[count];
                var rows = new List<float>();
                float peak = float.NegativeInfinity, pin = float.PositiveInfinity, width = 0f;
                for (int i = 0; i < count; i++)
                {
                    bind[i] = actor.InverseTransformPoint(authoredToWorld.MultiplyPoint3x4(authored[i]));
                    layers[i] = canonical[i];
                    pinned[i] = freedom[i] < 1e-7f;
                    HasPins |= pinned[i];
                    if (pinned[i]) continue;
                    width = Mathf.Max(width, Mathf.Abs(bind[i].x));
                    peak = Mathf.Max(peak, bind[i].y);
                    bool seen = false;
                    foreach (float row in rows) if (Mathf.Abs(row - bind[i].y) < .0001f) { seen = true; break; }
                    if (!seen) rows.Add(bind[i].y);
                }
                rows.Sort(); HalfWidth = width; Peak = peak;
                Start = rows.Count > 1 ? rows[1] : peak;
                Middle = rows.Count > 2 ? rows[rows.Count - 2] : peak;
                for (int i = 0; i < count; i++)
                    if (pinned[i] && bind[i].y > peak) pin = Mathf.Min(pin, bind[i].y);
                Pin = pin;
                // Mutual nearest matching rest-weight points are the authored
                // 4 mm inner/outer wall. Circumferential neighbors are much
                // farther away. Pair once; never search geometry at runtime.
                var nearest = new int[count];
                for (int i = 0; i < count; i++)
                {
                    nearest[i] = -1;
                    if (canonical[i] != i) continue;
                    float distance = .006f * .006f;
                    for (int j = 0; j < count; j++)
                    {
                        if (j == i || canonical[j] != j || skins[j] != skins[i]) continue;
                        float square = (bind[j] - bind[i]).sqrMagnitude;
                        if (square < distance) { distance = square; nearest[i] = j; }
                    }
                }
                for (int i = 0; i < count; i++)
                    if (canonical[i] == i && nearest[i] >= 0 && nearest[nearest[i]] == i)
                        layers[i] = Mathf.Min(i, nearest[i]);
                var sums = new Vector3[count]; var sizes = new int[count];
                for (int i = 0; i < count; i++)
                {
                    if (canonical[i] != i) continue;
                    int layer = layers[i]; sums[layer] += bind[i]; sizes[layer]++;
                    pinned[layer] |= pinned[i];
                }
                for (int i = 0; i < count; i++)
                {
                    layers[i] = layers[canonical[i]];
                    int layer = layers[i]; bind[i] = sums[layer] / sizes[layer]; pinned[i] = pinned[layer];
                    centre += bind[i] / count;
                }
                var members = new List<int>[count];
                for (int i = 0; i < count; i++)
                {
                    if (canonical[i] != i) continue;
                    int layer = layers[i];
                    if (members[layer] == null) members[layer] = new List<int>();
                    members[layer].Add(i);
                }
                layerMembers = new int[count][];
                movedLayers = new bool[count];
                var populated = new List<int>();
                var duplicates = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    if (members[i] != null)
                    {
                        layerMembers[i] = members[i].ToArray();
                        populated.Add(i);
                    }
                    if (canonical[i] != i) duplicates.Add(i);
                }
                populatedLayers = populated.ToArray();
                duplicateVertices = duplicates.ToArray();
                var unique = new HashSet<(int, int)>();
                for (int i = 0; i < triangles.Length; i += 3)
                { Add(triangles[i], triangles[i + 1]); Add(triangles[i + 1], triangles[i + 2]); Add(triangles[i + 2], triangles[i]); }
                edges = new (int, int)[unique.Count]; unique.CopyTo(edges);
                materialLengths = new float[edges.Length];
                CapturePose(source);

                void Add(int a, int b) { unique.Add(a < b ? (a, b) : (b, a)); }
            }

            public void CapturePose(Vector3[] source)
            {
                Array.Copy(source, pose, source.Length);
                for (int i = 0; i < edges.Length; i++)
                {
                    (int a, int b) = edges[i];
                    float length = Vector3.Distance(pose[a], pose[b]);
                    materialLengths[i] = length < .015f ? 0f : length;
                }
            }
            public void CaptureRaw(Vector3[] source) => Array.Copy(source, Raw, source.Length);
            internal float[] MaterialLengths => materialLengths;
            public NativeWork CreateNativeWork() => new NativeWork(freedom, canonical, layers, pinned, edges,
                materialLengths, layerMembers, populatedLayers, duplicateVertices, triangles);

            // Contact projections share material edges. Independent corner
            // escapes around a thigh, pelvis or hand must not pull one cloth
            // triangle into a long wing. This adds no integration/history;
            // it bounds the existing posed area-contact correction.
            public bool LimitMaterialDistances(Vector3[] solved, PlayerScarfBodyContacts contacts,
                float maximumStretch = 1.16f, int passes = 8, PlayerScarfBodyContacts.PointQueryCache queryCache = null)
            {
                using var profile = MaterialMarker.Auto();
                bool changed = false;
                for (int pass = 0; pass < passes; pass++)
                {
                    bool shortened = false;
                    Array.Clear(movedLayers, 0, movedLayers.Length);
                    for (int i = 0; i < edges.Length; i++)
                    {
                        float maximum = materialLengths[i] * maximumStretch;
                        if (maximum <= 0f) continue;
                        (int a, int b) = edges[i];
                        float wa = pinned[a] ? 0f : freedom[a], wb = pinned[b] ? 0f : freedom[b];
                        if (wa + wb <= 0f) continue;
                        Vector3 edge = solved[b] - solved[a];
                        float length = edge.magnitude;
                        if (length <= maximum + .000001f) continue;
                        Vector3 correction = edge * ((length - maximum) / (length * (wa + wb)));
                        if (wa > 0f)
                        {
                            MoveLayer(a, correction * wa);
                        }
                        if (wb > 0f)
                        {
                            MoveLayer(b, -correction * wb);
                        }
                        shortened = changed = true;
                    }
                    // Resolve a moved material point once per sweep, after
                    // its adjacent edge corrections agree. Re-querying both
                    // walls after every edge wastes the same body tests and
                    // can send them back through opposite support faces.
                    foreach (int layer in populatedLayers)
                    {
                        if (!movedLayers[layer]) continue;
                        int[] members = layerMembers[layer];
                        for (int contactPass = 0; contactPass < 2; contactPass++)
                        {
                            bool escaped = false;
                            foreach (int member in members)
                            {
                                Vector3 point = solved[member];
                                bool corrected = queryCache != null ? contacts.ResolvePointCached(ref point, queryCache, member) :
                                    contacts.ResolvePoint(ref point);
                                if (!corrected) continue;
                                Vector3 escape = point - solved[member];
                                foreach (int peer in members) solved[peer] += escape;
                                escaped = true;
                            }
                            if (!escaped) break;
                        }
                    }
                    foreach (int i in duplicateVertices) solved[i] = solved[canonical[i]];
                    if (!shortened) break;
                }
                return changed;

                void MoveLayer(int vertex, Vector3 correction)
                {
                    int[] members = layerMembers[layers[vertex]];
                    foreach (int member in members) solved[member] += correction;
                    movedLayers[layers[vertex]] = true;
                }
            }
            public bool Stretched(Vector3[] source)
            {
                foreach ((int a, int b) in edges)
                {
                    if (freedom[a] < 1e-7f && freedom[b] < 1e-7f) continue;
                    float rest = (pose[b] - pose[a]).sqrMagnitude;
                    if (rest >= .015f * .015f && (source[b] - source[a]).sqrMagnitude >= rest * 4f) return true;
                }
                return false;
            }

            public void Apply(HemFoldSet folds, Vector3[] solved, Transform actor)
            {
                Array.Copy(solved, Candidate, solved.Length);
                Matrix4x4 actorToWorld = actor.localToWorldMatrix;
                // A pocket or flap has no pinned upper seam in this surface.
                // Its small patch follows the fold at its centre without
                // stretching across the fold's steep vertical field.
                bool translate = folds.RefineContacts && !HasPins;
                Vector3 offset = translate ? Displacement(centre) : Vector3.zero;
                for (int i = 0; i < Candidate.Length; i++)
                {
                    Vector3 point = bind[i];
                    if (pinned[i]) continue;
                    HemFold fold = point.x * folds.First.Side > 0f ? folds.First : folds.Second;
                    if (point.x * fold.Side <= 0f) continue;
                    Candidate[i] = Vector3.LerpUnclamped(pose[i], Raw[i], fold.SecondaryMotion) +
                        actorToWorld.MultiplyVector(translate ? offset : Displacement(point));
                }

                Vector3 Displacement(Vector3 point)
                {
                    HemFold fold = point.x * folds.First.Side > 0f ? folds.First : folds.Second;
                    if (point.x * fold.Side <= 0f) return Vector3.zero;
                    float front = Mathf.Clamp01((point.z + .02f) / .20f);
                    if (front <= 0f) return Vector3.zero;
                    float rise = point.y < fold.Middle ? .63f * Mathf.InverseLerp(fold.Start, fold.Middle, point.y) :
                        point.y < fold.Peak ? Mathf.Lerp(.63f, 1f, Mathf.InverseLerp(fold.Middle, fold.Peak, point.y)) :
                        1f - Mathf.InverseLerp(fold.Peak, fold.Pin, point.y);
                    float lateral = fold.Side < 0f ? Mathf.Min(point.x, fold.Lateral) : Mathf.Max(point.x, fold.Lateral);
                    return new Vector3((lateral - point.x) * front, fold.Lift * rise * front, 0f);
                }
            }

            public bool Clear(PlayerScarfBodyContacts contacts) => Clear(Candidate, contacts);

            public bool Clear(Vector3[] source, PlayerScarfBodyContacts contacts)
            {
                for (int i = 0; i < source.Length; i++)
                    if (canonical[i] == i && freedom[i] >= 1e-7f && !contacts.OutsideSourceSupport(source[i])) return false;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (freedom[a] < 1e-7f && freedom[b] < 1e-7f && freedom[c] < 1e-7f) continue;
                    Vector3 x = source[a], y = source[b], z = source[c];
                    if (!contacts.OutsideSourceSupport((x + y + z) / 3f) || !contacts.OutsideSourceSupport((x + y) * .5f) ||
                        !contacts.OutsideSourceSupport((y + z) * .5f) || !contacts.OutsideSourceSupport((z + x) * .5f)) return false;
                }
                return true;
            }
        }

        private int ResolvePanelContacts(PlayerScarfBodyContacts contacts, Vector3[] candidate = null,
            bool constrainMaterial = true, float maximumStretch = 1.16f, int areaPasses = 4, bool preferNative = true)
        {
            using var profile = AreaMarker.Auto();
            if (contactTriangles == null || contactTriangles.Length == 0) return 0;
            Vector3[] positions = candidate ?? world;
            if (preferNative && TryNativeArea(contacts, positions, constrainMaterial, maximumStretch, areaPasses,
                out int nativeContacts)) return nativeContacts;
            int contactCount = 0;
            // A clear vertex does not imply a clear cloth triangle: a raised
            // thigh can pass through an edge or the middle of a broad panel.
            // Bounded area constraints reuse the posed support envelopes;
            // there is no live body baking or collision-mesh allocation.
            for (int pass = 0; pass < areaPasses; pass++)
            {
                bool shortened = constrainMaterial && panelShape != null &&
                    panelShape.LimitMaterialDistances(positions, contacts, maximumStretch,
                        passes: freeSurfaceOriginal == null ? 8 : 2,
                        queryCache: pointQueryCache);
                int corrected = 0;
                for (int triangle = 0; triangle < contactTriangles.Length; triangle += 3)
                {
                    int a = contactTriangles[triangle], b = contactTriangles[triangle + 1], c = contactTriangles[triangle + 2];
                    if (contactFreedom[a] <= 0f && contactFreedom[b] <= 0f && contactFreedom[c] <= 0f) continue;
                    int sample = triangle / 3 * 4;
                    corrected += Distribute(a, b, c, new Vector3(1f / 3f, 1f / 3f, 1f / 3f), sample);
                    corrected += Distribute(a, b, c, new Vector3(.5f, .5f, 0f), sample + 1);
                    corrected += Distribute(a, b, c, new Vector3(0f, .5f, .5f), sample + 2);
                    corrected += Distribute(a, b, c, new Vector3(.5f, 0f, .5f), sample + 3);
                }
                if (corrected == 0 && !shortened) break;
                contactCount += corrected;
                for (int i = 0; i < positions.Length; i++)
                    positions[i] = positions[contactVertices[i]];
                // Area corrections also keep every free corner outside.
                contactCount += ResolveSurfacePoints(contacts, positions);
            }
            return contactCount;

            int Distribute(int a, int b, int c, Vector3 weights, int sample)
            {
                Vector3 point = positions[a] * weights.x + positions[b] * weights.y + positions[c] * weights.z;
                if (clearAreaSamples[sample] && point.Equals(clearAreaPoints[sample])) return 0;
                Vector3 resolved = point;
                bool corrected = pointQueryCache != null ?
                    contacts.ResolvePointCached(ref resolved, pointQueryCache, world.Length + sample) :
                    contacts.ResolvePoint(ref resolved);
                if (!corrected)
                { clearAreaSamples[sample] = true; clearAreaPoints[sample] = point; return 0; }
                clearAreaSamples[sample] = false;
                float denominator = contactFreedom[a] * weights.x * weights.x +
                    contactFreedom[b] * weights.y * weights.y + contactFreedom[c] * weights.z * weights.z;
                if (denominator <= 1e-12f) return 0;
                Vector3 correction = (resolved - point) / denominator;
                Add(a, weights.x); Add(b, weights.y); Add(c, weights.z);
                return 1;

                void Add(int vertex, float amount)
                {
                    if (amount <= 0f || contactFreedom[vertex] <= 0f) return;
                    positions[vertex] += correction * (contactFreedom[vertex] * amount);
                }
            }
        }

        // Partition boundaries are one surface even though wardrobe keeps their renderers addressable.
        public void SetWorldNormal(int index, Vector3 normal)
        {
            Vector3 local = Skin(index).transpose.MultiplyVector(normal).normalized;
            if (!normals[index].Equals(local))
            { normals[index] = local; sharedNormalsDirty = true; }
            if (tangents.Count == original.Length)
            {
                Vector4 tangent = tangents[index];
                Vector3 direction = Vector3.ProjectOnPlane(new Vector3(tangent.x, tangent.y, tangent.z), local).normalized;
                Vector4 resolved = new Vector4(direction.x, direction.y, direction.z, tangent.w);
                if (!tangent.Equals(resolved))
                { tangents[index] = resolved; sharedTangentsDirty = true; }
            }
        }

        public void CommitSharedNormals()
        {
            // Only seam members can have changed these arrays. Untouched
            // panels and an identical reconciled basis need no mesh upload.
            if (sharedNormalsDirty)
            { Mesh.SetNormals(normals); SharedNormalUploadCount++; sharedNormalsDirty = false; }
            if (sharedTangentsDirty)
            { Mesh.SetTangents(tangents); SharedTangentUploadCount++; sharedTangentsDirty = false; }
        }

        private sealed class ExactWeights : IEqualityComparer<BoneWeight>
        {
            internal static readonly ExactWeights Instance = new ExactWeights();
            public bool Equals(BoneWeight a, BoneWeight b) =>
                a.boneIndex0 == b.boneIndex0 && a.boneIndex1 == b.boneIndex1 &&
                a.boneIndex2 == b.boneIndex2 && a.boneIndex3 == b.boneIndex3 &&
                a.weight0.Equals(b.weight0) && a.weight1.Equals(b.weight1) &&
                a.weight2.Equals(b.weight2) && a.weight3.Equals(b.weight3);

            public int GetHashCode(BoneWeight weight)
            {
                unchecked
                {
                    int hash = weight.boneIndex0;
                    hash = hash * 397 ^ weight.boneIndex1;
                    hash = hash * 397 ^ weight.boneIndex2;
                    hash = hash * 397 ^ weight.boneIndex3;
                    hash = hash * 397 ^ weight.weight0.GetHashCode();
                    hash = hash * 397 ^ weight.weight1.GetHashCode();
                    hash = hash * 397 ^ weight.weight2.GetHashCode();
                    return hash * 397 ^ weight.weight3.GetHashCode();
                }
            }
        }

        public void Restore()
        {
            acceptedHemCandidate = false;
            Array.Copy(original, output, original.Length);
            Array.Copy(original, posedOriginal, original.Length);
            if (foldShape >= 0) Renderer.SetBlendShapeWeight(foldShape, 0f);
            Write();
        }

        internal int BakedPoseValueCount => 6 + original.Length * (normalMapped ? 10 : 6);
        internal bool SupportsBakedPose => Renderer.sharedMesh == Mesh && Mesh.vertexCount == original.Length &&
            normals.Count == original.Length && (!normalMapped || tangents.Count == original.Length) &&
            (Renderer.sharedMaterial != null && Renderer.sharedMaterial.IsKeywordEnabled("_NORMALMAP")) == normalMapped;

        internal void AppendBakeSignature(ref ulong hash)
        {
            ulong computed = hash;
            Hash(binding.Region); Hash(normalMapped ? 1 : 0);
            foreach (Vector3 value in original) Vector(value);
            foreach (Vector3 value in sourceNormals) Vector(value);
            Hash(foldDelta == null ? 0 : 1);
            if (foldDelta != null) foreach (Vector3 value in foldDelta) Vector(value);
            foreach (int value in Source.triangles) Hash(value);
            foreach (Vector2 value in Source.uv) { Scalar(value.x); Scalar(value.y); }
            foreach (Matrix4x4 value in bindposes) for (int i = 0; i < 16; i++) Scalar(value[i]);
            foreach (int value in vertexSkins) Hash(value);
            foreach (BoneWeight value in skinWeights)
            {
                Hash(value.boneIndex0); Hash(value.boneIndex1); Hash(value.boneIndex2); Hash(value.boneIndex3);
                Scalar(value.weight0); Scalar(value.weight1); Scalar(value.weight2); Scalar(value.weight3);
            }
            foreach (float value in binding.Freedom) Scalar(value);
            foreach (int value in binding.FirstNode) Hash(value);
            foreach (int value in binding.SecondNode) Hash(value);
            foreach (float value in binding.SecondWeight) Scalar(value);
            hash = computed;

            void Hash(int value) { unchecked { computed = (computed ^ (uint)value) * 1099511628211UL; } }
            void Scalar(float value) => Hash(value.GetHashCode());
            void Vector(Vector3 value) { Scalar(value.x); Scalar(value.y); Scalar(value.z); }
        }

        internal void CaptureBakedPose(float[] destination, ref int offset)
        {
            WriteVector(destination, ref offset, Mesh.bounds.min);
            WriteVector(destination, ref offset, Mesh.bounds.max);
            for (int i = 0; i < original.Length; i++)
            {
                WriteVector(destination, ref offset, output[i] - original[i]);
                WriteVector(destination, ref offset, normals[i]);
                if (normalMapped)
                {
                    Vector4 tangent = tangents[i];
                    WriteVector(destination, ref offset, new Vector3(tangent.x, tangent.y, tangent.z));
                    destination[offset++] = tangent.w;
                }
            }
        }

        internal void ApplyBakedPose(float[] from, float[] to, float alpha, ref int offset)
        {
            LastDeformGeometryWrites = 0;
            LastHemCandidateReused = false;
            acceptedHemCandidate = false;
            falseFreeValid = false;
            int boundsOffset = offset;
            Vector3 minimum = Vector3.Min(ReadVector(from, to, 0f, ref offset),
                new Vector3(to[boundsOffset], to[boundsOffset + 1], to[boundsOffset + 2]));
            boundsOffset = offset;
            Vector3 maximum = Vector3.Max(ReadVector(from, to, 0f, ref offset),
                new Vector3(to[boundsOffset], to[boundsOffset + 1], to[boundsOffset + 2]));
            float fold = CurrentFold(out _);
            bool geometryChanged = false, normalsChanged = false, tangentsChanged = false;
            for (int i = 0; i < original.Length; i++)
            {
                output[i] = original[i] + ReadVector(from, to, alpha, ref offset);
                geometryChanged |= !output[i].Equals(writtenOutput[i]);
                if (foldDelta != null) posedOriginal[i] = original[i] + foldDelta[i] * fold;
                Vector3 normal = ReadVector(from, to, alpha, ref offset).normalized;
                normalsChanged |= !normal.Equals(normals[i]);
                normals[i] = normal;
                if (normalMapped)
                {
                    Vector3 direction = Vector3.ProjectOnPlane(ReadVector(from, to, alpha, ref offset), normal).normalized;
                    float sign = alpha < .5f ? from[offset] : to[offset];
                    offset++;
                    Vector4 tangent = new Vector4(direction.x, direction.y, direction.z, sign);
                    tangentsChanged |= !tangent.Equals(tangents[i]);
                    tangents[i] = tangent;
                }
            }
            if (geometryChanged)
            {
                Array.Copy(output, writtenOutput, output.Length);
                Mesh.vertices = output;
                unchecked { GeometryVersion++; }
                LastDeformGeometryWrites = 1;
            }
            if (normalsChanged) Mesh.SetNormals(normals);
            if (tangentsChanged) Mesh.SetTangents(tangents);
            sharedNormalsDirty = sharedTangentsDirty = false;
            Bounds bounds = new Bounds();
            bounds.SetMinMax(minimum, maximum);
            if (!Mesh.bounds.Equals(bounds)) Mesh.bounds = bounds;
            if (Renderer.sharedMesh != Mesh) Renderer.sharedMesh = Mesh;
            rigPoseActive = false;
            UpdateRendererBounds();
        }

        internal static void WriteVector(float[] destination, ref int offset, Vector3 value)
        { destination[offset++] = value.x; destination[offset++] = value.y; destination[offset++] = value.z; }

        internal static Vector3 ReadVector(float[] from, float[] to, float alpha, ref int offset)
        {
            Vector3 value = new Vector3(Mathf.LerpUnclamped(from[offset], to[offset], alpha),
                Mathf.LerpUnclamped(from[offset + 1], to[offset + 1], alpha),
                Mathf.LerpUnclamped(from[offset + 2], to[offset + 2], alpha));
            offset += 3;
            return value;
        }

        public void CopyTo(PlayerJacketClothSurface target, bool useSharedSnapshot = false)
        {
            if (target == null || target.output.Length != output.Length) return;
            if (rigPoseActive)
            {
                target.RestoreRigPose();
                return;
            }
            // A camera-local arm may have its own elbow pose. Copy only secondary motion;
            // derive its authored sleeve correction from that instance's actual bones.
            target.UpdatePose(useSharedSnapshot);
            for (int i = 0; i < output.Length; i++)
                target.output[i] = target.posedOriginal[i] + output[i] - posedOriginal[i];
            if (target.foldShape >= 0) target.Renderer.SetBlendShapeWeight(target.foldShape, 0f);
            target.Write();
            if (target.Renderer.sharedMesh != target.Mesh) target.Renderer.sharedMesh = target.Mesh;
            target.UpdateRendererBounds();
            target.rigPoseActive = false;
        }

        private void Write()
        {
            using var profile = WriteMarker.Auto();
            // Identical bind-space geometry needs no upload or lighting/bounds
            // rebuild, including passive copies and unchanged pinned panels.
            bool changed = false;
            for (int i = 0; i < output.Length; i++)
                if (!output[i].Equals(writtenOutput[i])) { changed = true; break; }
            if (!changed)
            {
                // Returning from rig-only rendering still restores the owned
                // mesh even when this bind-space appearance is unchanged.
                if (Renderer.sharedMesh != Mesh) Renderer.sharedMesh = Mesh;
                rigPoseActive = false;
                UpdateRendererBounds();
                return;
            }
            Array.Copy(output, writtenOutput, output.Length);
            Mesh.vertices = output;
            Mesh.RecalculateNormals();
            // Keep the lighting basis attached to the deformed cuff/hem, also
            // when these vertices are copied into the mirror or first person.
            if (normalMapped) Mesh.RecalculateTangents();
            Mesh.GetNormals(normals);
            if (normalMapped) Mesh.GetTangents(tangents);
            sharedNormalsDirty = sharedTangentsDirty = false;
            Mesh.RecalculateBounds();
            // Consumers can reuse this geometry between writes. A manual
            // ApplyAt or a passive copy can write several poses in one frame.
            unchecked { GeometryVersion++; }
            LastDeformGeometryWrites++;
            if (Renderer.sharedMesh != Mesh) Renderer.sharedMesh = Mesh;
            rigPoseActive = false;
            UpdateRendererBounds();
        }

        private void UpdateRendererBounds()
        {
            // Skinned bounds are renderer-local; retain the authored animated
            // bounds and add the maximum free-cloth excursion on every axis.
            Bounds bounds = binding.AuthoredBounds;
            Vector3 scale = Renderer.transform.lossyScale;
            bounds.Expand(new Vector3(.18f / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                .18f / Mathf.Max(.0001f, Mathf.Abs(scale.y)), .18f / Mathf.Max(.0001f, Mathf.Abs(scale.z))));
            if (!Renderer.localBounds.Equals(bounds)) Renderer.localBounds = bounds;
        }

        public void Dispose()
        {
            nativeWork?.Dispose();
            if (Renderer != null && Renderer.sharedMesh == Mesh)
            { Renderer.sharedMesh = Source; Renderer.localBounds = binding.AuthoredBounds; }
            PlayerScarfResources.DestroyOwned(Mesh);
        }
    }
}
