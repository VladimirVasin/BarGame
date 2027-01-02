using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // The default rigs have a wrist bone and grip shapes, no individual finger
    // bones. Form a fixed tripod grip once per source mesh for the seated writers.
    // Keep the original skin, materials and body variations on those same bones.
    internal sealed class CityHallWritingGrip
    {
        private readonly Dictionary<Mesh, Mesh> posed = new();

        internal void Clear()
        {
            foreach (var mesh in posed.Values) Object.Destroy(mesh);
            posed.Clear();
        }

        internal Pose Bind(NpcHandPose fingers, bool woman, out Quaternion rotation)
        {
            var hand = fingers.Hands[0].IsLeft ? fingers.Hands[1] : fingers.Hands[0];
            var wrist = hand.Hand;
            float sign = woman ? -1 : 1;
            Vector3 radial = sign * fingers.CylinderAxis(false);
            Vector3 normal = fingers.PalmNormal(false);
            Vector3 distal = Vector3.Cross(radial, normal);
            Vector3 centre = fingers.CylinderCentre(false) - wrist.position;
            // Neutral joint paths below are in rig millimetres, from the wrist
            // along the fingers, towards the palm side and towards the thumb.
            float unit = Vector3.Dot(centre, distal) / (woman ? 65.65f : 64.08f);
            Matrix4x4 frame = Matrix4x4.TRS(wrist.position, Quaternion.LookRotation(-radial, normal),
                new Vector3(unit, unit, -unit));
            foreach (var part in hand.Renderers)
            {
                Mesh source = part.sharedMesh;
                if (!posed.TryGetValue(source, out Mesh bent))
                {
                    var joints = Joints(woman, part.name);
                    if (joints == null) continue;
                    int bone = System.Array.IndexOf(part.bones, wrist);
                    Matrix4x4 toHand = frame.inverse * wrist.localToWorldMatrix * source.bindposes[bone];
                    bent = Bend(source, joints, toHand);
                    posed.Add(source, bent);
                }
                part.sharedMesh = bent;
            }

            // Keep the barrel between the three pads and the little finger
            // skimming the sheet. The animated origin of the pen is its nib.
            Vector3 along = new Vector3(.68f, -.28f, -.75f).normalized;
            Vector3 thumb = Vector3.Cross(new Vector3(.75f, -.70f, .68f), along).normalized;
            Vector3 palm = Vector3.Cross(along, thumb);
            Vector3 InPose(Vector3 p) => along * p.x + palm * p.y + thumb * p.z;
            Vector3 axis = InPose(woman ? new(-1, -.492f, .676f) : new(-1, -.637f, .83f)).normalized;
            Vector3 pinch = woman ? new(62.3f, 35.2f, 21.1f) : new(63.1f, 32.3f, 24.1f);
            Vector3 offset = frame.inverse.MultiplyVector(centre) - pinch;
            rotation = Quaternion.FromToRotation(Vector3.up, axis);
            return fingers.GetSocketPose(false, (axis * (woman ? 46.5f : 56f) + InPose(offset)) * unit,
                sign * thumb, palm);
        }

        private static Mesh Bend(Mesh source, Joint[] path, Matrix4x4 toHand)
        {
            var toMesh = toHand.inverse;
            var vertices = source.vertices;
            var normals = source.normals;
            var tangents = source.tangents;
            // FBX splits vertices at seams. Match each to its nearest neutral
            // cross-section and rotate the whole ring without thinning it.
            for (int j = 0; j < path.Length; j++)
            {
                var before = path[Mathf.Max(j - 1, 0)];
                var after = path[Mathf.Min(j + 1, path.Length - 1)];
                path[j].Turn = Quaternion.FromToRotation(toMesh.MultiplyVector(after.Rest - before.Rest),
                    toMesh.MultiplyVector(after.Bent - before.Bent));
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = toHand.MultiplyPoint3x4(vertices[i]);
                var joint = path[0];
                for (int j = 1; j < path.Length; j++)
                    if ((p - path[j].Rest).sqrMagnitude < (p - joint.Rest).sqrMagnitude) joint = path[j];
                vertices[i] = toMesh.MultiplyPoint3x4(joint.Bent) + joint.Turn * toMesh.MultiplyVector(p - joint.Rest);
                normals[i] = joint.Turn * normals[i];
                if (i >= tangents.Length) continue;
                Vector3 t = joint.Turn * (Vector3)tangents[i];
                tangents[i] = new(t.x, t.y, t.z, tangents[i].w);
            }
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " Writing";
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.RecalculateBounds();
            return mesh;
        }

        private struct Joint
        {
            public readonly Vector3 Rest, Bent;
            public Quaternion Turn;
            public Joint(Vector3 rest, Vector3 bent) { Rest = rest; Bent = bent; Turn = Quaternion.identity; }
        }

        // Centre pairs for the original cross-sections and their writing pose.
        // The first stays inside the palm. Preserve each phalanx length.
        private static Joint[] Joints(bool woman, string part) =>
            (woman, part) switch
            {
                (true, "GEO_HandThumb.R") => new Joint[]
                {
                    new(new(16.1f,1.9f,23.7f), new(16.1f,1.9f,23.7f)),
                    new(new(30.4f,7.6f,40.8f), new(27.3f,22,23.7f)),
                    new(new(49.4f,17.1f,41.8f), new(41.9f,37.1f,20.6f)),
                    new(new(61.7f,21.8f,33.2f), new(55.2f,45,17.6f)),
                },
                (true, "GEO_HandFinger0.R") => new Joint[]
                {
                    new(new(55,0,19.9f), new(55,0,19.9f)),
                    new(new(69.3f,1.9f,19.9f), new(68.4f,4.4f,23.1f)),
                    new(new(90,10.4f,19.9f), new(77.4f,24.3f,27.8f)),
                    new(new(99.7f,18,19.9f), new(66.7f,29.8f,30.6f)),
                },
                (true, "GEO_HandFinger1.R") => new Joint[]
                {
                    new(new(55,0,6.6f), new(55,0,6.6f)),
                    new(new(69.3f,1.9f,6.6f), new(67.9f,6.2f,8.2f)),
                    new(new(95.4f,10.4f,6.6f), new(78.8f,31.3f,6.6f)),
                    new(new(110.1f,18,6.6f), new(62.8f,35.4f,7.3f)),
                },
                (true, "GEO_HandFinger2.R") => new Joint[]
                {
                    new(new(55,0,-6.6f), new(55,0,-6.6f)),
                    new(new(69.3f,1.9f,-6.6f), new(67.5f,7.3f,-6.6f)),
                    new(new(93.5f,10.4f,-6.6f), new(75.6f,31.6f,-6.6f)),
                    new(new(106.3f,18,-6.6f), new(61,34.7f,-6.6f)),
                },
                (true, "GEO_HandFinger3.R") => new Joint[]
                {
                    new(new(55,0,-19.9f), new(55,0,-19.9f)),
                    new(new(69.3f,1.9f,-19.9f), new(66.7f,8.5f,-19.4f)),
                    new(new(87.5f,10.4f,-19.9f), new(72.4f,27.7f,-18.4f)),
                    new(new(94.9f,18,-19.9f), new(62,29.8f,-18.4f)),
                },
                (false, "GEO_HandThumb.R") => new Joint[]
                {
                    new(new(20.5f,0,26.2f), new(20.5f,0,26.2f)),
                    new(new(45.2f,2.1f,45.2f), new(33.8f,28.3f,26.2f)),
                    new(new(68.4f,4.1f,50), new(52.9f,41.2f,20.4f)),
                },
                (false, "GEO_HandFinger0.R") => new Joint[]
                {
                    new(new(67.1f,0,28.1f), new(67.1f,0,28.1f)),
                    new(new(94.3f,2.1f,28.1f), new(82.1f,22.4f,32.3f)),
                    new(new(109.9f,5.2f,28.1f), new(72.7f,35.2f,31.2f)),
                },
                (false, "GEO_HandFinger1.R") => new Joint[]
                {
                    new(new(67.1f,0,8.5f), new(67.1f,0,8.5f)),
                    new(new(98.1f,2.1f,8.5f), new(84.9f,25.4f,7.8f)),
                    new(new(120.8f,5.2f,8.5f), new(63.1f,32.3f,9)),
                },
                (false, "GEO_HandFinger2.R") => new Joint[]
                {
                    new(new(67.1f,0,-11), new(67.1f,0,-11)),
                    new(new(96.9f,2.1f,-11), new(81.3f,26.3f,-11)),
                    new(new(117.2f,5.2f,-11), new(61.3f,31.3f,-11)),
                },
                (false, "GEO_HandFinger3.R") => new Joint[]
                {
                    new(new(67.1f,0,-29.3f), new(67.1f,0,-29.3f)),
                    new(new(93,2.1f,-29.3f), new(78.3f,23.4f,-28.3f)),
                    new(new(106.2f,5.2f,-29.3f), new(65.1f,26.5f,-28.3f)),
                },
                _ => null
            };
    }
}
