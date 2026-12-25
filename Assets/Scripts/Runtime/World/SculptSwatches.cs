using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// One immutable strip of twelve solid colours per design. Every polygon
    /// has one colour index, including through all eyelid and lip movements.
    /// The indices follow default_male_face.palette in the Blender tools.
    /// </summary>
    internal static class SculptSwatches
    {
        internal enum Design { Senior, Junior, Receiver, Fisherman, Watchman, Rider, Mourner, Seamer, South, North, Smoker, Board }

        private static readonly Texture2D[] strips = new Texture2D[(int)Design.Board + 1];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear()
        {
            for (int i = 0; i < strips.Length; i++)
            {
                if (strips[i] != null) Object.Destroy(strips[i]);
                strips[i] = null;
            }
        }

        internal static void Apply(Renderer target, Design design, MaterialPropertyBlock block = null)
        {
            int index = (int)design;
            Texture2D strip = strips[index];
            if (!strip) strips[index] = strip = Create(design);
            if (block == null)
            {
                block = new MaterialPropertyBlock();
                target.GetPropertyBlock(block);
            }
            block.SetTexture("_BaseMap", strip);
            block.SetTexture("_MainTex", strip);
            block.SetColor("_BaseColor", Color.white);
            block.SetColor("_Color", Color.white);
            target.SetPropertyBlock(block);
        }

        private static Texture2D Create(Design design)
        {
            static Color32 Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
            var (iris, brow, skin, beard) = design switch
            {
                Design.Senior => (0x58675B, 0x5B5344, 0xB49A84, 0x917F6C),
                Design.Junior => (0x695038, 0x615340, 0xBDA48C, 0x615340),
                Design.Receiver => (0x4F6064, 0x4C453A, 0xBA9C85, 0x5E4F3E),
                // Gate stance uses palette 1. Encode its linear skin and temple
                // colours in sRGB so the facial patch matches the head.
                Design.Seamer => (0x86522A, 0x684434, 0xB79A87, 0x6A4432),
                Design.South => (0x654B34, 0x756655, 0xB59684, 0xA69D91),
                Design.North => (0x526765, 0x59524B, 0xB59684, 0xA69D91),
                Design.Smoker => (0x616044, 0x5D4638, 0xB59684, 0xA69D91),
                Design.Board => (0x495D58, 0x503A2C, 0xB59684, 0x574A3E),
                Design.Mourner => (0x62796E, 0x4C3832, 0xBCa091, 0xE3D7C7),
                Design.Rider => (0x564E3C, 0x514A3D, 0xAB9180, 0x514A3D),
                Design.Watchman => (0x425248, 0x534E41, 0x948073, 0x959BA0),
                _ => (0x666C5A, 0x69665B, 0xA98D79, 0x69665B)
            };
            var strip = new Texture2D(12, 1, TextureFormat.RGBA32, false)
            {
                name = design + " Solid Colours", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
            };
            strip.SetPixels32(new[]
            {
                Rgb(design == Design.Mourner ? 0xD8BCAC : 0xCFC2A8), Rgb(iris), Rgb(0x242520), Rgb(design == Design.Mourner ? 0x984F46 : design == Design.Seamer ? 0x8E5147 : 0x583F35), Rgb(brow), Rgb(0x865647),
                Rgb(0xA16A58), Rgb(0x442824), Rgb(0xCCB694), Rgb(0x663F2F), Rgb(skin), Rgb(beard)
            });
            strip.Apply(false, true);
            return strip;
        }
    }
}
