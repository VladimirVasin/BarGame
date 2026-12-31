using System;
using TMPro;
using UnityEngine;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // Time codes belong to this particular recording, including its instrumental lead-in.
    internal sealed class NewYearKaraoke
    {
        internal static bool Matches(AudioClip track) => track &&
            track.name.Normalize() == "Стекловата - Новый год" && Abs(track.length-234.032f)<.15f;

        private sealed class Line
        {
            internal readonly string Words;
            internal readonly int[] Letters;
            internal readonly int[] Times;
            internal int Start => Times[0];
            internal int End => Times[Times.Length-1];

            // Each row gives syllable onsets and the release in milliseconds,
            // followed by a tab and the corresponding spans of printable text.
            internal Line(string row)
            {
                int tab = row.IndexOf('\t');
                Times = Array.ConvertAll(row.Substring(0,tab).Split(' '), value => int.Parse(value));
                var spans = row.Substring(tab+1).Split('|');
                if (Times.Length != spans.Length+1) throw new FormatException("Missing karaoke cue");
                Words = string.Concat(spans);
                Letters = new int[Times.Length];
                for (int i=0; i<spans.Length; ++i)
                {
                    if (Times[i]>=Times[i+1] || spans[i].Length==0)
                        throw new FormatException("Empty karaoke span");
                    Letters[i+1] = Letters[i]+spans[i].Length;
                }
            }
        }

        private readonly Camera lens;
        private readonly TextMeshPro current;
        private readonly Transform star;
        private readonly Line[] lines;
        private int index = -1;

        internal NewYearKaraoke(Camera camera, TextMeshPro lyric, Transform pointer)
        {
            lens = camera;
            star = pointer;
            current = lyric;
            var data = Resources.Load<TextAsset>("NewYearSet/NewYearKaraoke");
            lines = Array.ConvertAll(data.text.Trim().Split(new[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries),
                row => new Line(row));
            current.enabled = false;
            current.richText = false;
            current.characterSpacing = 1;
            current.rectTransform.sizeDelta = new Vector2(48,4);
            current.outlineColor = new Color32(9,6,31,255);
            current.outlineWidth = .34f;
            current.color = Color.white;
        }

        internal void Frame(float song)
        {
            int ms = RoundToInt(song*1000);
            int i = 0;
            // A direct seek and continuous play use exactly the same cue.
            while (i<lines.Length && (ms>=lines[i].End+240 ||
                   (i+1<lines.Length && ms>=lines[i+1].Start))) ++i;
            if (i==lines.Length || ms<lines[i].Start-350) i=-1;
            if (i!=index)
            {
                index = i;
                current.enabled = i>=0;
                star.gameObject.SetActive(i>=0);
                if (i>=0)
                {
                    current.text = lines[i].Words;
                    current.ForceMeshUpdate();
                }
            }
            if (i<0) return;

            // Keep the sung line in the title-safe area of the camera render.
            float depth = lens.nearClipPlane+.022f;
            float pixel = 2*depth*Tan(lens.fieldOfView*Deg2Rad*.5f)/RetroUiTheme.LogicalHeight;
            float unit = pixel*Min(1,lens.aspect*.75f);
            float baseline = -180*pixel+36*unit;
            current.transform.localPosition = new Vector3(0,baseline,depth);
            current.transform.localScale = Vector3.one*(10*unit);

            var line = lines[i];
            int s = 0;
            while (s+2<line.Times.Length && ms>=line.Times[s+1]) ++s;
            float u = InverseLerp(line.Times[s],line.Times[s+1],ms);
            var info = current.textInfo;
            float a = info.characterInfo[line.Letters[s]].origin;
            float b = info.characterInfo[line.Letters[s+1]-1].xAdvance;
            float x = Lerp(a,b,u);
            float hop = Sin(PI*u);
            star.localPosition = new Vector3(10*x*unit,baseline+(15+6*hop)*unit,depth);
            star.localRotation = Quaternion.Euler(0,0,16*Sin(PI*(s+u)));
            star.localScale = Vector3.one*(unit*(54-6*hop));

            // Interpolate across the glyph corners so even a long held vowel
            // fills continuously. Only the colours change during the phrase.
            for (int k=0; k<info.characterCount; ++k)
            {
                ref var ch = ref info.characterInfo[k];
                if (!ch.isVisible) continue;
                var colors = info.meshInfo[ch.materialReferenceIndex].colors32;
                int v = ch.vertexIndex;
                colors[v] = colors[v+1] = Tint(x-ch.origin);
                colors[v+2] = colors[v+3] = Tint(x-ch.xAdvance);
            }
            current.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }

        private static Color32 Tint(float distance) => Color32.Lerp(
            new Color32(255,255,255,255), new Color32(255,188,31,255), .5f+distance*2);
    }
}
