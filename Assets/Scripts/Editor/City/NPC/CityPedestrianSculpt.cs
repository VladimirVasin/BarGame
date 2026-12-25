using System;
using System.Linq;
using UnityEngine;

namespace BarPromenade.Editor
{
    internal static class CityPedestrianSculpt
    {
        internal static void Configure(CityPedestrianAssetRegistry registry, Source source)
        {
            if (!ValidateSculpt(registry, source)) return;
            Transform socket = CityPedestrianHandProps.FindSocket(registry.ModelRoot,
                CityPedestrianHandProps.MouthSocketName);
            if (socket == null) throw new InvalidOperationException("The fisherman needs his canonical mouth socket.");
            var attachment = new GameObject(SeacoastFishermanFactory.PipeMountAnchorName).transform;
            attachment.SetParent(registry.HeadAnchor, false);
            // Measured by the face authoring tool in the model's upright bind pose.
            // A child preserves the shared Avatar and every existing animation curve.
            attachment.SetPositionAndRotation(PipeMountPosition(registry, socket, source), socket.rotation);
            attachment.localScale = Vector3.one * source.pipe_scale;
        }

        internal static void Validate(CityPedestrianAssetRegistry registry, Source source)
        {
            if (registry.HasFaceAtlas)
                throw new InvalidOperationException("City pedestrian faces must use geometry.");
            if (!ValidateSculpt(registry, source)) return;
            Transform socket = CityPedestrianHandProps.FindSocket(registry.ModelRoot,
                CityPedestrianHandProps.MouthSocketName);
            Transform attachment = CityPedestrianHandProps.FindSocket(registry.ModelRoot,
                SeacoastFishermanFactory.PipeMountAnchorName);
            Transform exhale = CityPedestrianHandProps.FindSocket(registry.ModelRoot,
                SeacoastFishermanFactory.ExhaleAnchorName);
            if (socket == null || attachment == null || attachment.parent != registry.HeadAnchor ||
                Vector3.Distance(attachment.position, PipeMountPosition(registry, socket, source)) > .001f ||
                Quaternion.Angle(attachment.rotation, socket.rotation) > .01f ||
                Vector3.Distance(attachment.localScale, Vector3.one * source.pipe_scale) > .0001f ||
                exhale == null || !exhale.IsChildOf(registry.HeadAnchor) ||
                Vector3.Dot(exhale.up, registry.transform.forward) < .99f)
                throw new InvalidOperationException("The pipe and exhale anchor must follow the sculpted mouth.");
        }

        private static Vector3 PipeMountPosition(CityPedestrianAssetRegistry registry, Transform socket, Source source)
        {
            // The manifest uses Blender's bind frame. The imported Model's
            // 180-degree facing correction maps it to registry (-X, Z, -Y).
            float[] offset = source.pipe_mount_offset_m;
            return socket.position + registry.transform.TransformVector(new Vector3(-offset[0], offset[2], -offset[1]));
        }

        // Only the fisherman carries an attachment at his mouth.
        private static bool ValidateSculpt(CityPedestrianAssetRegistry registry, Source source)
        {
            bool watchman = registry.DesignId == CemeteryWatchmanProvider.DesignId;
            bool yard = registry.DesignId == CityPedestrianResources.BabushkaDesignId;
            bool board = registry.DesignId == CityPedestrianResources.WeighAttendantDesignId;
            bool mourner = registry.DesignId == CemeteryMournerProvider.DesignId;
            bool rider = registry.DesignId == YardWheelchairProvider.DesignId;
            bool hasPipe = registry.DesignId == SeacoastFishermanProvider.DesignId;
            if (source == null && !yard && !board && !mourner && !watchman && !rider && !hasPipe) return false;
            if (source?.renderer != "GEO_FaceSurface")
                throw new InvalidOperationException("Missing sculpted pedestrian face.");
            if (hasPipe && (!float.IsFinite(source.pipe_scale) || source.pipe_scale < .4f || source.pipe_scale > 1f ||
                source.pipe_mount_offset_m == null || source.pipe_mount_offset_m.Length != 3 ||
                source.pipe_mount_offset_m.Any(value => !float.IsFinite(value) || Mathf.Abs(value) > .15f) ||
                source.mouth_position_m == null || source.mouth_position_m.Length != 3 ||
                source.mouth_position_m.Any(value => !float.IsFinite(value))))
                throw new InvalidOperationException("Invalid fisherman mouth or pipe measurements.");

            CityPedestrianRendererBinding surface = registry.RendererBindings.SingleOrDefault(
                candidate => candidate.RendererName == source.renderer);
            if (surface == null || surface.UsesDetailAtlas || !(surface.Renderer is SkinnedMeshRenderer renderer))
                throw new InvalidOperationException("Pedestrian face must be its own skinned surface, outside the detail atlas.");
            Mesh mesh = renderer.sharedMesh;
            if (surface.PaletteName != (yard ? "yard_sculpt" : board ? "board_sculpt" : mourner ? "mourner_sculpt" : rider ? "roller_face" : watchman ? "watch_sculpt" : "fisher_sculpt") || mesh.uv.Length != mesh.vertexCount ||
                mesh.uv.Any(uv => Mathf.Abs(uv.y - .9375f) > .001f || Mathf.Abs(uv.x * 12f % 1f - .5f) > .01f))
                throw new InvalidOperationException("The face needs fixed solid colours on its polygons.");
            foreach (string shape in new[] { "Face.Blink", "Face.Raise", "Face.Frown", "Face.Open", "Face.Round", "Face.Wide", "Face.Teeth" })
                if (CharacterJointDeformation.FindShape(mesh, shape) < 0)
                    throw new InvalidOperationException($"Missing facial shape {shape}.");
            if (yard && (CharacterJointDeformation.FindShape(mesh, "Portrait.North") < 0 ||
                         CharacterJointDeformation.FindShape(mesh, "Portrait.Smoker") < 0) ||
                board && CharacterJointDeformation.FindShape(mesh, "Portrait.Board") < 0)
                throw new InvalidOperationException("Missing courtyard portraits.");
            if (registry.Renderers.Any(candidate => candidate.name == "ACC_Eye.L" ||
                candidate.name == "ACC_Eye.R" || candidate.name == "ACC_Nose"))
                throw new InvalidOperationException("The sculpt must not duplicate eyes or nose in separate meshes.");
            return hasPipe;
        }

        [Serializable]
        internal sealed class Source
        {
            public string renderer;
            public float pipe_scale;
            public float[] mouth_position_m, pipe_mount_offset_m;
        }
    }
}
