using System;
using UnityEngine;

namespace BarPromenade
{
    // Project once in the imported mesh's own space so wear follows the pivot.
    internal static class HandContactFinish
    {
        private static Material shared;
        private static Texture2D metal, rocker, button;
        private static readonly MaterialPropertyBlock PressBlock = new MaterialPropertyBlock();

        internal static void Grip(Renderer part, MaterialPropertyBlock block, Transform frame, Vector3 grip, string motion)
        {
            var toFrame = (frame ? frame.worldToLocalMatrix : Matrix4x4.identity) * part.transform.localToWorldMatrix;
            var span = motion switch
            {
                "pull" => new Vector2(.06f, .23f),
                "knob" => new Vector2(.09f, .09f),
                "ring" => new Vector2(.12f, .09f),
                _ => new Vector2(.165f, .055f)
            };
            if (!metal) metal = Resources.Load<Texture2D>("WorldFinishes/HandMetal");
            Set(part, block, metal, Row(toFrame.GetRow(0), grip.x, span.x), Row(toFrame.GetRow(1), grip.y, span.y));
        }

        private static Vector4 Row(Vector4 axis, float center, float span)
        {
            axis.w -= center;
            axis /= span;
            axis.w += .5f;
            return axis;
        }

        internal static void Press(Renderer part, Transform anchor, bool brass)
        {
            if (brass && !button) button = Resources.Load<Texture2D>("WorldFinishes/HandButton");
            if (!brass && !rocker) rocker = Resources.Load<Texture2D>("WorldFinishes/HandSwitch");
            var original = part.sharedMaterial;
            PressBlock.Clear();
            PressBlock.SetColor("_BaseColor", original.GetColor("_BaseColor"));
            var texture = original.GetTexture("_BaseMap");
            if (texture) PressBlock.SetTexture("_BaseMap", texture);
            PressBlock.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));

            // FBX axis conversion differs between the rocker and lamp pushbutton.
            var size = part.localBounds.size;
            int depth = size.x < size.y ? 0 : 1;
            if (size.z < size[depth]) depth = 2;
            var center = part.transform.InverseTransformPoint(anchor.position);
            Vector4 FaceRow(int axis)
            {
                var direction = Vector4.zero;
                direction[axis] = 1f;
                return Row(direction, center[axis], size[axis]);
            }
            Set(part, PressBlock, brass ? button : rocker, FaceRow((depth + 1) % 3), FaceRow((depth + 2) % 3));
            part.SetPropertyBlock(PressBlock);
            PressBlock.Clear();
        }

        private static void Set(Renderer part, MaterialPropertyBlock block, Texture2D chart, Vector4 u, Vector4 v)
        {
            if (!shared) shared = Resources.Load<Material>("WorldFinishes/RailContact");
            if (!shared || !chart) throw new InvalidOperationException("Missing hand finish on " + part.name);
            part.sharedMaterial = shared;
            block.SetTexture("_ContactFinishMap", chart);
            block.SetVector("_ContactFinishU", u);
            block.SetVector("_ContactFinishV", v);
        }
    }
}
