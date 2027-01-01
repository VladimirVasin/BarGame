using System.Collections.Generic;
using UnityEngine;
using Part = BarPromenade.Player3DAnatomicalPart;

namespace BarPromenade
{
    // After the shower clip and before the mirror copies the completed pose.
    // Each run shares particles across its original material/occlusion patches.
    [DefaultExecutionOrder(380)]
    [DisallowMultipleComponent]
    internal sealed class HomeShowerCurtainCloth : MonoBehaviour
    {
        private Transform room, actor;
        private HomeShowerCurtainPose hand;
        private Panel front, side;
        private Capsule[] body;
        private Vector3 corner;
        private float inset;

        internal void Build(List<GameObject> folds, int frontCount, float railX, float railLength)
        {
            room = transform.parent;
            corner = new Vector3(railX, 0, transform.localPosition.z);
            inset = transform.localPosition.x - railX;
            front = new Panel(folds, 0, frontCount, room, corner, false, Width);
            side = new Panel(folds, frontCount, folds.Count - frontCount, room, corner, true, railLength + .012f);
        }

        private float Width => inset + transform.localScale.x * HomeShowerCurtainPose.LeadingEdgeLocalX;

        internal void Bind(HomeInteriorRoot home, HomeShowerCurtainPose pose)
        {
            hand = pose;
            actor = home.Player.GameObject.transform;
            if (!(home.Player.Visual is Player3DCharacterPresentation visual) || visual.Registry == null)
                return;
            var rig = visual.Registry;
            var anchors = rig.Anchors;
            Transform Bone(Part part) => rig.TryGetPart(part, out var binding) ? binding.Bone : null;
            body = new[]
            {
                new Capsule(anchors.Pelvis, anchors.Chest, .188f),
                new Capsule(Bone(Part.LeftUpperArm), Bone(Part.RightUpperArm), .107f),
                new Capsule(Bone(Part.Neck), anchors.Head, .137f),
                new Capsule(Bone(Part.LeftUpperArm), Bone(Part.LeftForearm), .082f),
                new Capsule(Bone(Part.RightUpperArm), Bone(Part.RightForearm), .082f),
                new Capsule(Bone(Part.LeftForearm), anchors.LeftGrip, .065f),
                new Capsule(Bone(Part.RightForearm), anchors.RightGrip, .065f),
                new Capsule(Bone(Part.LeftThigh), Bone(Part.LeftShin), .106f),
                new Capsule(Bone(Part.RightThigh), Bone(Part.RightShin), .106f),
                new Capsule(Bone(Part.LeftShin), anchors.LeftFoot, .077f),
                new Capsule(Bone(Part.RightShin), anchors.RightFoot, .077f)
            };
        }

        private struct Capsule
        {
            private readonly Transform a, b;
            public readonly float Radius;
            public Vector3 Start, Axis;
            public float InverseLengthSquared;

            public Capsule(Transform a, Transform b, float radius) : this()
            {
                this.a = a;
                this.b = b;
                Radius = radius;
            }

            public void Sample(in Matrix4x4 worldToRoom, Vector3 origin)
            {
                Start = worldToRoom.MultiplyPoint3x4(a.position) - origin;
                Axis = worldToRoom.MultiplyPoint3x4(b.position) - origin - Start;
                InverseLengthSquared = 1f / Mathf.Max(.000001f, Axis.sqrMagnitude);
            }
        }

        private void LateUpdate()
        {
            // A pause can start between Update and this frame's pose pass.
            if (!actor || GameTimeScaleRuntime.IsPaused || Time.deltaTime <= 0f) return;
            Matrix4x4 toRoom = room.worldToLocalMatrix;
            Vector3 root = toRoom.MultiplyPoint3x4(actor.position) - corner;
            bool near = root.x > -1f && root.z > -1f && root.x < 2.2f && root.z < 2.6f;
            if (near && body != null)
                for (int i = 0; i < body.Length; i++) body[i].Sample(toRoom, corner);
            float grip = hand && hand.IsInContact ? root.y + HomeShowerCurtainPose.GripHeightAboveRoot : -1f;
            front.Advance(Width, near ? body : null, root.z, grip, Time.deltaTime);
            side.Advance(side.Width, near ? body : null, root.x, -1f, Time.deltaTime);
        }

        internal void Restore()
        {
            front.Reset(Width);
            side.Reset(side.Width);
        }

        private void OnDisable()
        {
            if (front != null && side != null && room) Restore();
        }

        // Coordinates are metres along the rail, height, and displacement
        // normal to it. A fold deepens as its rings pack closer together.
        private sealed class Panel
        {
            private const int Rows = 20, Segments = 8;
            private const float Top = 2.225f, Bottom = .39f, HeightStep = (Top - Bottom) / Rows;
            private const float Thread = .046f;
            private readonly int columns, stride;
            private readonly bool side;
            private readonly Vector3[] position, velocity, rest, previous;
            private readonly Patch[] patches;
            private float quiet;
            private bool touching;
            private float pushDirection = 1f;
            public float Width { get; private set; }

            public Panel(List<GameObject> folds, int start, int count, Transform room,
                Vector3 corner, bool side, float width)
            {
                this.side = side;
                columns = count * Segments;
                stride = columns + 1;
                position = new Vector3[stride * (Rows + 1)];
                velocity = new Vector3[position.Length];
                rest = new Vector3[position.Length];
                previous = new Vector3[position.Length];
                patches = new Patch[count];
                for (int i = 0; i < count; i++)
                    patches[i] = new Patch(folds[start + i], room, corner, side, i * Segments);
                Reset(width);
            }

            public void Reset(float width)
            {
                if (width != Width) Drape(width);
                System.Array.Copy(rest, position, rest.Length);
                System.Array.Clear(velocity, 0, velocity.Length);
                quiet = .5f;
                Publish();
            }

            private void Drape(float width)
            {
                Width = width;
                float pitch = width / columns;
                float depth = Mathf.Sqrt(Mathf.Max(0f, Thread * Thread - pitch * pitch));
                for (int x = 0; x <= columns; x++)
                {
                    float pleat = Mathf.Sin(x * Mathf.PI * .5f) * depth;
                    for (int y = 0; y <= Rows; y++)
                    {
                        float fall = y / (float)Rows;
                        float across = pleat * (.76f + .16f * fall);
                        // Taper the waviness into the corner and the stitched hem.
                        float edge = Mathf.Min(x, columns - x) * .25f;
                        across += .012f * fall * Mathf.Min(1f, edge) * Mathf.Sin(.43f * x + 3f * fall);
                        if (!side && columns - x < 3)
                            across = Mathf.Lerp(across, HomeShowerCurtainPose.LeadingEdgeLocalZ,
                                1f - (columns - x) / 3f);
                        rest[y * stride + x] = new Vector3(x * pitch, Top - y * HeightStep, across);
                    }
                }
            }

            public void Advance(float width, Capsule[] contacts, float rootDistance, float grip, float seconds)
            {
                // A knee or wrist can already be through a pleat at first contact.
                // Use the body's approach side for the whole panel so adjacent
                // particles cannot wrap opposite ways around the same limb.
                if (Mathf.Abs(rootDistance) > .045f) pushDirection = -Mathf.Sign(rootDistance);
                bool pulling = Mathf.Abs(width - Width) > .00001f;
                if (pulling) Drape(width);
                if (!pulling && quiet >= .5f && !NearCloth(contacts)) return;
                float dt = Mathf.Min(seconds, 1f / 15f);
                int steps = Mathf.CeilToInt(dt * 75f);
                touching = false;
                float motion = 0f;
                for (int i = 0; i < steps; i++)
                    motion = Mathf.Max(motion, Step(dt / steps, contacts, grip));
                if (!touching && !pulling && motion < .000025f)
                {
                    if (quiet >= .5f) return;
                    quiet += dt;
                    if (quiet >= .5f) { Reset(width); return; }
                }
                else quiet = 0f;
                Publish();
            }

            private bool NearCloth(Capsule[] contacts)
            {
                if (contacts == null) return false;
                foreach (var c in contacts)
                {
                    Vector3 a = Swap(c.Start), b = a + Swap(c.Axis);
                    float reach = c.Radius + .08f;
                    if (Mathf.Min(a.z, b.z) <= reach && Mathf.Max(a.z, b.z) >= -reach &&
                        Mathf.Min(a.x, b.x) <= Width + reach && Mathf.Max(a.x, b.x) >= -reach)
                        return true;
                }
                return false;
            }

            private float Step(float dt, Capsule[] contacts, float grip)
            {
                float damping = Mathf.Exp(-6.8f * dt);
                float hemDamping = Mathf.Exp(-4.7f * dt);
                for (int i = 0; i < position.Length; i++)
                {
                    previous[i] = position[i];
                    Vector3 delta = rest[i] - position[i];
                    // The hanging rest shape includes gravity. A softer normal
                    // spring lets the lower fabric swing after the hand stops.
                    Vector3 force = new Vector3(delta.x * 128f, delta.y * 85f, delta.z * 41f);
                    // Let the lower folds finish their normal swing after
                    // the rings settle, without altering travel along the rail.
                    Vector3 carry = velocity[i] * damping;
                    float down = Mathf.Clamp01((Top - rest[i].y) / (Top - Bottom));
                    carry.z = velocity[i].z * Mathf.LerpUnclamped(damping, hemDamping, down * down);
                    position[i] += (carry + force * dt) * dt;
                }
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = stride; i < position.Length; i++)
                    {
                        Limit(i - stride, i, HeightStep);
                        if (i % stride != 0) Limit(i - 1, i, Thread);
                    }
                    if (contacts != null)
                        for (int j = 0; j < contacts.Length; j++) Collide(contacts[j]);
                    for (int i = 0; i < position.Length; i++)
                    {
                        int x = i % stride;
                        Vector3 target = rest[i];
                        if (i < stride || x == 0 || x == columns && (side || Mathf.Abs(target.y - grip) <= HeightStep))
                            position[i] = target;
                        else
                        {
                            // Preserve the ring order and a clear camera passage.
                            float slack = Mathf.Min(.048f, Width / columns * .42f * x);
                            float minX = Mathf.Max(target.x - slack, position[i - 1].x + Width / columns * .30f);
                            float maxX = Mathf.Min(target.x + slack, Width - (Width - target.x) * .30f);
                            position[i].x = Mathf.Clamp(position[i].x, minX, maxX);
                            position[i].y = Mathf.Clamp(position[i].y, target.y - .012f, target.y + .058f);
                            position[i].z = Mathf.Clamp(position[i].z, -.34f, .34f);
                        }
                    }
                }
                float motion = 0f;
                for (int i = stride; i < position.Length; i++)
                {
                    Vector3 speed = (position[i] - previous[i]) / dt;
                    velocity[i] = Vector3.ClampMagnitude(speed, 1.9f);
                    motion = Mathf.Max(motion, speed.sqrMagnitude);
                }
                return motion;
            }

            private void Limit(int a, int b, float length)
            {
                Vector3 d = position[b] - position[a];
                float sq = d.sqrMagnitude;
                if (sq <= length * length) return;
                Vector3 correction = d * (.48f * (1f - length / Mathf.Sqrt(sq)));
                position[a] += correction;
                position[b] -= correction;
            }

            private void Collide(in Capsule capsule)
            {
                Vector3 start = Swap(capsule.Start);
                Vector3 axis = Swap(capsule.Axis);
                Vector3 end = start + axis;
                float radius = capsule.Radius + .016f;
                if (Mathf.Min(start.z, end.z) > .34f + radius || Mathf.Max(start.z, end.z) < -.34f - radius ||
                    Mathf.Min(start.x, end.x) > Width + radius || Mathf.Max(start.x, end.x) < -radius) return;
                int first = Mathf.Max(1, Mathf.FloorToInt((Top - Mathf.Max(start.y, end.y) - radius - .012f) / HeightStep));
                int last = Mathf.Min(Rows, Mathf.CeilToInt((Top - Mathf.Min(start.y, end.y) + radius + .058f) / HeightStep));
                for (int y = first; y <= last; y++)
                for (int i = y * stride + 1; i < (y + 1) * stride; i++)
                {
                    Vector3 p = position[i];
                    Vector3 centre = start + axis * Mathf.Clamp01(Vector3.Dot(p - start, axis) * capsule.InverseLengthSquared);
                    Vector3 d = p - centre;
                    if (d.sqrMagnitude >= radius * radius) continue;
                    touching = true;
                    float clearance = Mathf.Sqrt(Mathf.Max(0f, radius * radius - d.x * d.x - d.y * d.y));
                    position[i].z = centre.z + pushDirection * clearance;
                }
            }

            private Vector3 Swap(Vector3 p) => side ? new Vector3(p.z, p.y, p.x) : p;

            private void Publish()
            {
                foreach (var patch in patches) patch.Write(position, stride);
            }

            // Share the live meshes with the existing mirror clones. Each
            // face has its own winding and normals, using the same linen UVs.
            private sealed class Patch
            {
                private const int Row = Segments + 1, Count = Row * (Rows + 1);
                private readonly Mesh mesh;
                private readonly Transform node, room;
                private readonly Vector3 corner;
                private readonly int start;
                private readonly bool side;
                private readonly Vector3[] vertices = new Vector3[Count * 2];
                private readonly Vector3[] normals = new Vector3[Count * 2];

                public Patch(GameObject fold, Transform room, Vector3 corner, bool side, int start)
                {
                    node = fold.transform;
                    this.start = start;
                    this.side = side;
                    this.room = room;
                    this.corner = corner;
                    mesh = new Mesh { name = fold.name + " Fabric" };
                    mesh.MarkDynamic();
                    float tile = HomeSurfaceAppearance.GetRecipe(HomeSurfaceKind.BedLinen).MetersPerTile;
                    var uv = new Vector2[vertices.Length];
                    var indices = new int[Rows * Segments * 12];
                    int at = 0;
                    for (int y = 0; y <= Rows; y++)
                    for (int x = 0; x <= Segments; x++)
                    {
                        int i = y * Row + x;
                        uv[i] = uv[i + Count] = new Vector2((start + x) * Thread, -y * HeightStep) / tile;
                        if (x == Segments || y == Rows) continue;
                        Triangle(i, i + 1, i + Row);
                        Triangle(i + Row, i + 1, i + Row + 1);
                    }
                    mesh.vertices = vertices;
                    mesh.uv = uv;
                    mesh.triangles = indices;
                    fold.GetComponent<MeshFilter>().sharedMesh = mesh;
                    fold.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);

                    void Triangle(int a, int b, int c)
                    {
                        indices[at++] = a;
                        indices[at++] = b;
                        indices[at++] = c;
                        indices[at++] = c + Count;
                        indices[at++] = b + Count;
                        indices[at++] = a + Count;
                    }
                }

                public void Write(Vector3[] points, int stride)
                {
                    Matrix4x4 local = node.worldToLocalMatrix * room.localToWorldMatrix;
                    Matrix4x4 normalMatrix = local.inverse.transpose;
                    for (int y = 0; y <= Rows; y++)
                    for (int x = 0; x <= Segments; x++)
                    {
                        int i = y * Row + x;
                        int j = y * stride + start + x;
                        Vector3 p = points[j];
                        Vector3 across = points[start + x == stride - 1 ? j : j + 1] - points[start + x == 0 ? j : j - 1];
                        Vector3 down = points[y == Rows ? j : j + stride] - points[y == 0 ? j : j - stride];
                        Vector3 normal = Vector3.Cross(across, down).normalized;
                        if (side)
                        {
                            p = new Vector3(p.z, p.y, p.x);
                            normal = -new Vector3(normal.z, normal.y, normal.x);
                        }
                        vertices[i] = vertices[i + Count] = local.MultiplyPoint3x4(corner + p);
                        normals[i] = normalMatrix.MultiplyVector(normal).normalized;
                        normals[i + Count] = -normals[i];
                    }
                    mesh.vertices = vertices;
                    mesh.normals = normals;
                    mesh.RecalculateBounds();
                }
            }
        }
    }
}
