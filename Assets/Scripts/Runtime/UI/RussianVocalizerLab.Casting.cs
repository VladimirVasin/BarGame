using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class RussianVocalizerLab
    {
        public const int CastMen = 20, CastWomen = 10, CastCount = CastMen + CastWomen;
        private const string FavoritesKey = "Vocalizer.QwenCast.v1.Favorites";

        private readonly string[] castLabels = new string[CastCount];
        private int favorites;
        private bool playSeries;
        public bool Casting { get; private set; }
        public int CastVoice { get; private set; }
        public int CastLine { get; private set; }

        public void ShowCasting()
        {
            if (!IsOpen || Casting) return;
            Stop();
            phraseField.Close();
            Characters = ComparingQwen = Tuning = false;
            Casting = true;
            LoadFavorites();
            status = "Нажмите на голос или фразу, чтобы начать прослушивание.";
        }

        private void LoadFavorites()
        {
            favorites = PlayerPrefs.GetInt(FavoritesKey, 0) & ((1 << CastCount) - 1);
            for (int i = 0; i < CastCount; i++) RefreshCastLabel(i);
        }

        private static string CastId(int i, bool russian) =>
            i < CastMen ? (russian ? "М" : "M") + (i + 1).ToString("00")
                        : (russian ? "Ж" : "F") + (i - CastMen + 1).ToString("00");

        private bool Favorite(int voice) => (favorites & (1 << voice)) != 0;

        private void RefreshCastLabel(int i) =>
            castLabels[i] = CastId(i, true) + (Favorite(i) ? "+" : string.Empty);

        private void ToggleFavorite()
        {
            favorites ^= 1 << CastVoice;
            RefreshCastLabel(CastVoice);
            PlayerPrefs.SetInt(FavoritesKey, favorites);
            PlayerPrefs.Save();
            status = CastId(CastVoice, true) + (Favorite(CastVoice)
                ? " добавлен в избранное." : " удалён из избранного.");
        }

        private void NextFavorite()
        {
            for (int offset = 1; offset <= CastCount; offset++)
            {
                int next = (CastVoice + offset) % CastCount;
                if (!Favorite(next)) continue;
                PlayCast(next, CastLine);
                return;
            }
        }

        // Single takes and sequences share the lab's source. Only natural completion
        // advances a sequence. Stop, a new selection or a tab change cancels it.
        public void PlayCast(int voice, int line, bool series = false)
        {
            if (!Casting && !Characters) return;
            if ((uint)voice >= CastCount) throw new ArgumentOutOfRangeException(nameof(voice));
            if ((uint)line >= CastTexts.Length) throw new ArgumentOutOfRangeException(nameof(line));
            Stop();
            CastVoice = voice;
            CastLine = line;
            playSeries = series;
            PlayTake("Casting/" + CastId(voice, false) + "_" + (line + 1),
                CastId(voice, true) + " · " + CastTexts[line]);
        }

        private bool DrawCasting()
        {
            if (GameInput.WasPressed(GameInputAction.Cancel)) return true;
            GUI.Label(new Rect(36f, 39f, 568f, 18f), "Qwen3-TTS Base  ·  Выберите фразу и сравните голоса", statusStyle);
            for (int i = 0; i < CastTexts.Length; i++)
                if (DrawButton(new Rect(36f + i * 192f, 62f, 184f, 26f), CastTexts[i], i == CastLine))
                    PlayCast(CastVoice, i);

            GUI.Label(new Rect(36f, 96f, 568f, 18f), "Мужские голоса", titleStyle);
            GUI.Label(new Rect(36f, 177f, 568f, 18f), "Женские голоса", titleStyle);
            for (int i = 0; i < CastCount; i++)
            {
                float y = i < CastMen ? 118f + i / 10 * 28f : 199f;
                if (DrawButton(new Rect(36f + i % 10 * 57f, y, 55f, 24f), castLabels[i], i == CastVoice))
                    PlayCast(i, CastLine);
            }
            GUI.Label(new Rect(36f, 231f, 568f, 18f),
                "Знак «+» отмечает избранные голоса. Список сохраняется на этом устройстве.", hintStyle);
            if (DrawButton(new Rect(36f, 257f, 184f, 26f), Favorite(CastVoice) ? "Убрать из избранного" : "В избранное"))
                ToggleFavorite();
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && favorites != 0;
            if (DrawButton(new Rect(228f, 257f, 184f, 26f), "Следующий избранный")) NextFavorite();
            GUI.enabled = enabled;
            if (DrawButton(new Rect(420f, 257f, 184f, 26f), "Все три подряд", playSeries))
                PlayCast(CastVoice, 0, true);
            return DrawTransport();
        }
    }
}
