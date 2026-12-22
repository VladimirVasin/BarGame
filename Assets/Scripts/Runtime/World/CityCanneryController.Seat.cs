using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityCanneryController
    {
        private string driverSeatTrousers;
        private bool driverSeatFitReady;
        private Vector2 driverSeatFit, driverReverseSeatFit;
        private string driverBenchTrousers;
        private bool driverBenchFitReady;
        private Vector2 driverBenchFit;
        private DefaultNpcBodyShape driverBodyShape;
        private int driverSeatBodyVersion, driverBenchBodyVersion;
        private Vector3 driverSeatScale, driverBenchScale;
        private bool driverBenchStanceReady;
        private string driverBenchStanceTrousers;
        private int driverBenchStanceBodyVersion;
        private Vector3 driverBenchStanceScale;
        private DriverSeatSurface driverBenchSurface;
        public Vector2 DriverSeatFit => driverSeatFit;
        public Vector2 DriverReverseSeatFit => driverReverseSeatFit;
        public Vector2 DriverBenchFit => driverBenchFit;

        private DriverSeatSearch seatSearch;

        // The cushion, pedals and rig move together. Keep a single reference
        // frame while the truck moves between slices. Both postures must be
        // complete before publishing either offset.
        internal sealed class DriverSeatSearch
        {
            private readonly DriverSeatSurface surface;
            private readonly Vector3 truckOrigin, right, up, ahead, seat, pedals;
            private readonly Quaternion truckRotation;
            private readonly Transform actor;
            private readonly Transform[] joints;
            private readonly Vector3[] positions;
            private readonly Quaternion[] rotations;
            private int candidate, posture;
            private float bestScore = float.PositiveInfinity;
            private Vector2 best;
            internal Vector2 Forward { get; private set; }
            internal Vector2 Reverse { get; private set; }

            internal DriverSeatSearch(Transform actor, SkinnedMeshRenderer skin, Transform truck,
                Transform cushion, Transform foot, Transform pelvis, Transform[] thighs, Transform[] shins, Transform[] feet)
            {
                this.actor = actor;
                surface = new DriverSeatSurface(skin);
                truckOrigin = truck.position;
                truckRotation = truck.rotation;
                right = truck.right;
                up = truck.up;
                ahead = truck.forward;
                seat = cushion.position;
                pedals = foot.position;
                joints = new[] { pelvis, thighs[0], shins[0], feet[0], thighs[1], shins[1], feet[1] };
                positions = new Vector3[joints.Length];
                rotations = new Quaternion[joints.Length];
            }

            internal bool Advance(int remaining)
            {
                for (int i = 0; i < joints.Length; i++)
                    joints[i].GetLocalPositionAndRotation(out positions[i], out rotations[i]);
                actor.GetPositionAndRotation(out var rootPosition, out var rootRotation);
                try
                {
                    // Keep the original centimetre grid and tie order for all
                    // body shapes. Skip dominated offsets without spending IK.
                    while (posture < 2)
                    {
                        while (candidate < 21 * 17)
                        {
                            float forward = candidate / 17 * .01f, lift = candidate % 17 * .01f;
                            float score = forward * forward + lift * lift;
                            if (score < bestScore)
                            {
                                if (remaining-- <= 0) return false;
                                if (Fits(forward, lift))
                                {
                                    bestScore = score;
                                    best = new Vector2(forward, lift);
                                }
                            }
                            candidate++;
                        }
                        if (float.IsPositiveInfinity(bestScore))
                            throw new InvalidOperationException("The delivery driver's visible trousers cannot fit the truck seat and pedals.");
                        if (posture == 0) Forward = best;
                        else Reverse = best;
                        posture++;
                        candidate = 0;
                        bestScore = float.PositiveInfinity;
                    }
                    return true;
                }
                finally
                {
                    actor.SetPositionAndRotation(rootPosition, rootRotation);
                    Restore();
                }
            }

            private void Restore()
            {
                for (int i = 0; i < joints.Length; i++)
                    joints[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
            }

            private bool Fits(float forward, float lift)
            {
                actor.SetPositionAndRotation(truckOrigin, truckRotation);
                Restore();
                Transform pelvis = joints[0];
                Vector3 target = seat + up * lift + ahead * forward + (-right * .12f + ahead * .06f) * posture;
                actor.position += target - pelvis.position;
                pelvis.rotation = Quaternion.AngleAxis(12f * posture, ahead) * pelvis.rotation;
                for (int i = 0; i < 2; i++)
                {
                    int hip = 1 + i * 3;
                    Transform foot = joints[hip + 2];
                    Vector3 pedal = pedals + right * (i == 0 ? -.14f : .14f);
                    LimbTwoBoneIk.Solve(joints[hip], joints[hip + 1], foot, pedal, foot.rotation,
                        joints[hip].position + ahead * .65f, 1f, .995f, true);
                    if (Vector3.Distance(foot.position, pedal) > .015f) return false;
                }
                return surface.Fits(seat, right, up, ahead, .28f);
            }
        }

        private void EnsureDriverSeatFit(bool preparing = false)
        {
            VillageResidentPresentation actor = workers[4];
            string trousers = actor.GetComponent<NpcWardrobe>().GetEquippedItem("trousers") ?? "body";
            if (driverBodyShape == null) driverBodyShape = actor.GetComponent<DefaultNpcBodyShape>();
            int bodyVersion = driverBodyShape != null ? driverBodyShape.SelectionVersion : 0;
            Vector3 bodyScale = actor.transform.lossyScale;
            bool sameBody = driverSeatTrousers == trousers && driverSeatBodyVersion == bodyVersion && driverSeatScale == bodyScale;
            if (driverSeatFitReady && sameBody) return;
#if BP_GRAPHICS_BENCH
            using var fitCost = SeatFitMarker.Auto();
#endif
            if (!sameBody || seatSearch == null)
            {
                string part = trousers == "body" ? "GEO_LegsUpper" :
                    "CLO_Trousers_" + trousers.Substring("trousers.".Length) + "Upper";
                var skin = Require(actor.ModelRoot, part).GetComponent<SkinnedMeshRenderer>();
                seatSearch = new DriverSeatSearch(actor.transform, skin, Truck, driverSeat, driverFoot,
                    driverPelvis, driverThighs, driverShins, driverFeet);
                driverSeatFitReady = false;
                driverSeatTrousers = trousers;
                driverSeatBodyVersion = bodyVersion;
                driverSeatScale = bodyScale;
            }

            // Only a hidden driver may defer work. A teleport, force or
            // wardrobe change must resolve every remaining test immediately.
            if (!seatSearch.Advance(preparing ? 12 : int.MaxValue)) return;
            driverSeatFit = seatSearch.Forward;
            driverReverseSeatFit = seatSearch.Reverse;
            driverSeatFitReady = true;
            seatSearch = null;
        }

        private Vector3 DriverSeatTarget(float lean)
        {
            Vector2 fit = Vector2.Lerp(driverSeatFit, driverReverseSeatFit, lean);
            return driverSeat.position + Truck.forward * fit.x + Truck.up * fit.y +
                (-Truck.right * .12f + Truck.forward * .06f) * lean;
        }

        private void EnsureDriverBenchFit()
        {
            VillageResidentPresentation actor = workers[4];
            string trousers = actor.GetComponent<NpcWardrobe>().GetEquippedItem("trousers") ?? "body";
            if (driverBodyShape == null) driverBodyShape = actor.GetComponent<DefaultNpcBodyShape>();
            int bodyVersion = driverBodyShape != null ? driverBodyShape.SelectionVersion : 0;
            Vector3 bodyScale = actor.transform.lossyScale;
            if (driverBenchFitReady && driverBenchTrousers == trousers && driverBenchBodyVersion == bodyVersion && driverBenchScale == bodyScale) return;
#if BP_GRAPHICS_BENCH
            using var fitCost = BenchFitMarker.Auto();
#endif
            string part = trousers == "body" ? "GEO_LegsUpper" :
                "CLO_Trousers_" + trousers.Substring("trousers.".Length) + "Upper";
            var surface = driverBenchSurface ?? new DriverSeatSurface(Require(actor.ModelRoot, part).GetComponent<SkinnedMeshRenderer>());
            actor.Apply(VillageResidentAction.SewingEnter, DriverSitSeconds);
            var joints = new[] { driverPelvis, driverThighs[0], driverShins[0], driverFeet[0],
                driverThighs[1], driverShins[1], driverFeet[1] };
            var positions = new Vector3[joints.Length];
            var rotations = new Quaternion[joints.Length];
            for (int i = 0; i < joints.Length; i++)
            { positions[i] = joints[i].localPosition; rotations[i] = joints[i].localRotation; }
            float bestScore = float.PositiveInfinity;
            for (int forwardStep = -8; forwardStep <= 12; forwardStep++)
            for (int liftStep = 4; liftStep <= 24; liftStep++)
            {
                float forward = forwardStep * .01f, lift = liftStep * .01f;
                float score = forward * forward + (lift - .08f) * (lift - .08f);
                if (score >= bestScore) continue;
                for (int i = 0; i < joints.Length; i++)
                { joints[i].localPosition = positions[i]; joints[i].localRotation = rotations[i]; }
                driverPelvis.position = DriverBenchSeatContact + actor.transform.up * lift + actor.transform.forward * forward;
                bool feetMatch = true;
                for (int i = 0; i < 2; i++)
                {
                    LimbTwoBoneIk.Solve(driverThighs[i], driverShins[i], driverFeet[i], driverPlantedFeet[i],
                        driverPlantedFootRotations[i], driverThighs[i].position + Plan.Right * .65f, 1f, 1f, true);
                    feetMatch &= Vector3.Distance(driverFeet[i].position, driverPlantedFeet[i]) <= .015f;
                }
                if (!feetMatch) continue;
                if (!surface.Fits(DriverBenchSeatContact, actor.transform.right,
                    actor.transform.up, actor.transform.forward, .20f)) continue;
                bestScore = score; driverBenchFit = new Vector2(forward, lift);
            }
            if (float.IsPositiveInfinity(bestScore))
                throw new InvalidOperationException("The delivery driver's visible trousers cannot fit the bench and planted feet.");
            driverBenchTrousers = trousers;
            driverBenchBodyVersion = bodyVersion; driverBenchScale = bodyScale;
            driverBenchFitReady = true;
            // The caller resamples the requested enter/exit frame after the
            // endpoint measurement, before applying the cached displacement.
        }

        private void PrepareDriverBenchStance()
        {
            VillageResidentPresentation actor = workers[4];
            string trousers = actor.GetComponent<NpcWardrobe>().GetEquippedItem("trousers") ?? "body";
            if (driverBodyShape == null) driverBodyShape = actor.GetComponent<DefaultNpcBodyShape>();
            int bodyVersion = driverBodyShape != null ? driverBodyShape.SelectionVersion : 0;
            Vector3 bodyScale = actor.transform.lossyScale;
            if (driverBenchStanceReady && driverBenchStanceTrousers == trousers &&
                driverBenchStanceBodyVersion == bodyVersion && driverBenchStanceScale == bodyScale) return;
            string part = trousers == "body" ? "GEO_LegsUpper" :
                "CLO_Trousers_" + trousers.Substring("trousers.".Length) + "Upper";
            driverBenchSurface = new DriverSeatSurface(Require(actor.ModelRoot, part).GetComponent<SkinnedMeshRenderer>());
            Vector3 rootPosition = actor.transform.position;
            Quaternion rootRotation = actor.transform.rotation;
            Vector3 benchGround = Plan.World(CityCanneryPlan.WaitingBenchLocalPosition);
            try
            {
                actor.transform.SetPositionAndRotation(benchGround, Quaternion.LookRotation(Plan.Right));
                actor.Apply(VillageResidentAction.SewingEnter, DriverSitSeconds);
                driverSeatedPelvisLocal = Quaternion.Inverse(actor.transform.rotation) *
                    (driverPelvis.position - actor.transform.position);
                // Measure the chosen trousers in the actual sitting pose. Reserve
                // a little knee-solve clearance before deriving a reachable stance.
                float lowerSurface = driverBenchSurface.Measure(driverPelvis.position,
                    actor.transform.right, actor.transform.up, actor.transform.forward, .20f);
                if (!float.IsFinite(lowerSurface))
                    throw new InvalidOperationException("The driver's sitting trousers have no measurable bench surface.");
                float clearance = Mathf.Max(0f, -lowerSurface) + .02f;
                actor.Apply(VillageResidentAction.Idle, 0f);
                float rootAdvance = .55f;
                for (int i = 0; i < 2; i++)
                {
                    float ankleHeight = Vector3.Dot(driverFeet[i].position - benchGround, actor.transform.up);
                    float hipOffset = Vector3.Dot(driverThighs[i].position - driverPelvis.position, actor.transform.up);
                    float vertical = Vector3.Dot(DriverBenchSeatContact - benchGround, actor.transform.up) + clearance + hipOffset - ankleHeight;
                    float reach = LimbTwoBoneIk.ChainLength(driverThighs[i], driverShins[i], driverFeet[i]) * .96f;
                    if (vertical >= reach)
                        throw new InvalidOperationException("The driver's legs cannot reach the floor below this bench.");
                    float horizontal = Mathf.Sqrt(Mathf.Max(0f, reach * reach - vertical * vertical));
                    float footAhead = Vector3.Dot(driverFeet[i].position - benchGround, Plan.Right);
                    float seatAhead = Vector3.Dot(DriverBenchSeatContact - benchGround, Plan.Right);
                    rootAdvance = Mathf.Min(rootAdvance, seatAhead + horizontal - footAhead);
                }
                DriverBenchStandingPosition = benchGround + Plan.Right * rootAdvance;
                driverBenchStanceTrousers = trousers; driverBenchStanceBodyVersion = bodyVersion;
                driverBenchStanceScale = bodyScale; driverBenchStanceReady = true;
                driverBenchFitReady = false;
            }
            finally { actor.transform.SetPositionAndRotation(rootPosition, rootRotation); }
        }

        // Same cached bind-pose skinning as the character contact surfaces:
        // no GPU readback, temporary rendered mesh, or frame-by-frame bake.
        private sealed class DriverSeatSurface
        {
            private readonly Vector3[] vertices, posed;
            private readonly BoneWeight[] weights;
            private readonly Matrix4x4[] bindPoses, matrices;
            private readonly Transform[] bones;
            private readonly int[] triangles;
            private readonly int[] usedVertices;
            private int lastPenetration = -1;
            private readonly Vector3[] clipA = new Vector3[8], clipB = new Vector3[8];

            public DriverSeatSurface(SkinnedMeshRenderer skin)
            {
                Mesh mesh = skin.sharedMesh;
                vertices = mesh.vertices; weights = mesh.boneWeights; bindPoses = mesh.bindposes;
                DefaultNpcBodyShape.ApplyShapeDeltas(skin, vertices);
                bones = skin.bones; triangles = mesh.triangles;
                posed = new Vector3[vertices.Length]; matrices = new Matrix4x4[bones.Length];
                var used = new bool[vertices.Length];
                var indices = new int[vertices.Length];
                int count = 0;
                foreach (int index in triangles)
                {
                    if (used[index]) continue;
                    used[index] = true;
                    indices[count++] = index;
                }
                Array.Resize(ref indices, count);
                usedVertices = indices;
            }

            internal bool Fits(Vector3 origin, Vector3 right, Vector3 up, Vector3 forward, float halfDepth)
            {
                float contact = Measure(origin, right, up, forward, halfDepth, checkOnly: true);
                return contact >= -.010f && contact <= .015f;
            }

            public float Measure(Vector3 origin, Vector3 right, Vector3 up, Vector3 forward,
                float halfDepth = .28f, bool checkOnly = false)
            {
                for (int i = 0; i < bones.Length; i++) matrices[i] = bones[i].localToWorldMatrix * bindPoses[i];
                // Consecutive trials are a centimetre apart. A single referenced
                // vertex inside the footprint proves penetration. Re-skin that
                // vertex first, never reuse the previous trial's coordinates.
                if (checkOnly && lastPenetration >= 0 && Penetrates(Pose(lastPenetration)))
                    return float.NegativeInfinity;
                foreach (int i in usedVertices)
                {
                    posed[i] = Pose(i);
                    if (!checkOnly || !Penetrates(posed[i])) continue;
                    lastPenetration = i;
                    return float.NegativeInfinity;
                }

                bool Penetrates(Vector3 point) => point.y < -.010f && Mathf.Abs(point.x) <= .23f &&
                    Mathf.Abs(point.z) <= halfDepth;

                Vector3 Pose(int i)
                {
                    BoneWeight w = weights[i]; Vector3 v = vertices[i];
                    Vector3 world = matrices[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 +
                        matrices[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1 +
                        matrices[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 +
                        matrices[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3 - origin;
                    return new Vector3(Vector3.Dot(world, right), Vector3.Dot(world, up), Vector3.Dot(world, forward));
                }
                float minimum = float.PositiveInfinity;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    clipA[0] = posed[triangles[i]]; clipA[1] = posed[triangles[i + 1]]; clipA[2] = posed[triangles[i + 2]];
                    // Clipping cannot create a lower point than all three corners.
                    if (clipA[0].y >= minimum && clipA[1].y >= minimum && clipA[2].y >= minimum) continue;
                    if (checkOnly && clipA[0].y > .015f && clipA[1].y > .015f && clipA[2].y > .015f) continue;
                    int count = Clip(clipA, 3, clipB, 0, 1f, .23f);
                    count = Clip(clipB, count, clipA, 0, -1f, .23f);
                    count = Clip(clipA, count, clipB, 2, 1f, halfDepth);
                    count = Clip(clipB, count, clipA, 2, -1f, halfDepth);
                    for (int p = 0; p < count; p++) minimum = Mathf.Min(minimum, clipA[p].y);
                    if (checkOnly && minimum < -.010f) return minimum;
                }
                return minimum;
            }

            private static int Clip(Vector3[] input, int count, Vector3[] output, int axis, float sign, float edge)
            {
                if (count == 0) return 0;
                int written = 0; Vector3 previous = input[count - 1];
                float before = edge - previous[axis] * sign;
                for (int i = 0; i < count; i++)
                {
                    Vector3 current = input[i]; float after = edge - current[axis] * sign;
                    if ((before >= 0f) != (after >= 0f))
                        output[written++] = Vector3.LerpUnclamped(previous, current, before / (before - after));
                    if (after >= 0f) output[written++] = current;
                    previous = current; before = after;
                }
                return written;
            }
        }
    }
}
