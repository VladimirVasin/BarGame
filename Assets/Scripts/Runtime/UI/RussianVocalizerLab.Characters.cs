using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Role = BarPromenade.RussianSpeechRegistry.Role;

namespace BarPromenade
{
    public sealed partial class RussianVocalizerLab
    {
        private const int Rows = 7;
        private readonly string[] roleLabels = new string[Rows];
        private readonly string[] assignLabels = new string[CastCount];
        private readonly Dictionary<string, int> defaults = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> overrides = new(StringComparer.Ordinal);
        private int groupIndex, roleIndex, lineIndex;
        private bool choosingGroup;
        private string pageLabel, lineLabel, assignedLabel, registryLabel, gameTakeLabel;
        internal string AssignmentKey { get; set; } = "Vocalizer.QwenCast.v1.Roles";
        internal RussianSpeechRegistry Registry { get; private set; }
        internal Role CurrentRole => Registry.Groups[groupIndex][roleIndex];
        internal string CurrentLine => Registry.Lines[CurrentRole.Keys[lineIndex]];
        public bool Characters { get; private set; }

        [Serializable] private class Assignment { public string id, voice; }
        [Serializable] private class Preferences { public List<Assignment> roles = new(); }
        [Serializable] private class LineEntry { public string key, text; }
        [Serializable] private class SpeakerEntry : Assignment
        {
            public string group, name;
            public bool automatic;
            public List<string> keys;
        }
        [Serializable] private class Sheet
        {
            public List<SpeakerEntry> speakers = new();
            public List<LineEntry> lines = new();
        }

        public void ShowCharacters()
        {
            if (!IsOpen || Characters) return;
            Stop();
            phraseField.Close();
            if (Registry == null)
            {
                Registry = new RussianSpeechRegistry();
                BuildDefaults();
            }
            ComparingQwen = Tuning = Casting = false;
            Characters = true;
            LoadFavorites();
            overrides.Clear();
            string stored = PlayerPrefs.GetString(AssignmentKey, "");
            if (stored.Length > 0)
            {
                try
                {
                    var prefs = JsonUtility.FromJson<Preferences>(stored);
                    if (prefs?.roles != null)
                        foreach (var item in prefs.roles)
                        {
                            if (string.IsNullOrEmpty(item?.id)) continue;
                            for (int i = 0; i < CastCount; i++)
                                if (item.voice == CastId(i, false)) { overrides[item.id] = i; break; }
                        }
                }
                catch (ArgumentException) { Debug.LogWarning("Invalid vocalizer assignments."); }
            }
            for (int i = 0; i < CastCount; i++) assignLabels[i] = "Назначить " + CastId(i, true);
            SelectRole(groupIndex, roleIndex);
        }

        private void BuildDefaults()
        {
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < CastCount; i++) indices.Add(CastId(i, false), i);
            foreach (var group in Registry.Groups)
            foreach (var role in group)
                defaults.Add(role.Id, indices[QwenSpeechBank.Current.VoiceFor(role.Id)]);
        }

        internal int AssignedVoice(Role role) =>
            overrides.TryGetValue(role.Id, out int voice) ? voice : defaults[role.Id];

        internal void AssignVoice(bool automatic)
        {
            if (!Characters) return;
            if (automatic) overrides.Remove(CurrentRole.Id);
            else overrides[CurrentRole.Id] = CastVoice;
            var prefs = new Preferences();
            foreach (var entry in overrides)
                prefs.roles.Add(new Assignment { id = entry.Key, voice = CastId(entry.Value, false) });
            PlayerPrefs.SetString(AssignmentKey, JsonUtility.ToJson(prefs));
            PlayerPrefs.Save();
            if (automatic) Stop();
            CastVoice = AssignedVoice(CurrentRole);
            RefreshRoles();
            status = "Сохранено на этом устройстве. Назначения пока действуют только в лаборатории.";
        }

        internal string ExportSheet()
        {
            var sheet = new Sheet();
            foreach (var group in Registry.Groups)
            foreach (var role in group)
                sheet.speakers.Add(new SpeakerEntry { id = role.Id, group = role.Group, name = role.Name,
                    voice = CastId(AssignedVoice(role), false), automatic = !overrides.ContainsKey(role.Id), keys = role.Keys });
            foreach (var line in Registry.Lines) sheet.lines.Add(new LineEntry { key = line.Key, text = line.Value });
            return JsonUtility.ToJson(sheet, true);
        }

        private void SaveSheet()
        {
            string path = Path.Combine(Application.persistentDataPath, "QwenCast.ru.json");
            try
            {
                File.WriteAllText(path, ExportSheet());
                status = "Реестр сохранён в папке данных игры · QwenCast.ru.json";
#if UNITY_EDITOR
                UnityEditor.EditorUtility.RevealInFinder(path);
#endif
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                status = "Не удалось записать реестр в папку данных игры.";
            }
        }

        internal void SelectRole(int group, int role)
        {
            Stop();
            choosingGroup = false;
            groupIndex = group;
            roleIndex = role;
            CastVoice = AssignedVoice(CurrentRole);
            RefreshRoles();
            SelectLine(0);
        }

        private void RefreshRoles()
        {
            var roles = Registry.Groups[groupIndex];
            int start = roleIndex / Rows * Rows;
            pageLabel = $"{start + 1}–{Math.Min(roles.Count, start + Rows)} из {roles.Count}";
            for (int i = 0; i < Rows && start + i < roles.Count; i++)
            {
                Role role = roles[start + i];
                roleLabels[i] = role.Name + "  ·  " + CastId(AssignedVoice(role), true) +
                    (overrides.ContainsKey(role.Id) ? " *" : "");
            }
            gameTakeLabel = "Реплика в игре · " + CastId(defaults[CurrentRole.Id], true);
            assignedLabel = (overrides.ContainsKey(CurrentRole.Id) ? "Проба · " : "В игре · ") +
                CastId(AssignedVoice(CurrentRole), true);
            registryLabel = $"Ролей {Registry.RoleCount}  ·  Реплик {Registry.Lines.Count}";
        }

        internal void SelectLine(int index)
        {
            Stop();
            int count = CurrentRole.Keys.Count;
            lineIndex = (index + count) % count;
            lineLabel = $"Реплика {lineIndex + 1} / {count}";
            status = "«Реплика в игре» включает озвучку сцены. Номера ниже — пробы для нового кастинга.";
        }

        internal void ReadLine()
        {
            if (!QwenSpeechBank.Current.TryFind(CurrentRole.Id, CurrentLine, out var take))
            {
                Stop();
                status = "Игровая запись недоступна.";
                return;
            }
            RequestPlayback(CurrentRole.Female ? 3 : 0, gameTakeLabel, audition: true, line: CurrentLine, recording: take);
        }

        private bool DrawCharacters()
        {
            if (GameInput.WasPressed(GameInputAction.Cancel))
            {
                if (!choosingGroup) return true;
                choosingGroup = false;
            }
            var groups = Registry.Groups;
            if (choosingGroup)
            {
                GUI.Label(new Rect(36, 44, 568, 20), "Выберите группу персонажей", titleStyle);
                for (int i = 0; i < groups.Count; i++)
                    if (DrawButton(new Rect(36 + i % 3 * 192, 76 + i / 3 * 36, 184, 30),
                        groups[i][0].Group, i == groupIndex)) SelectRole(i, 0);
                if (DrawButton(new Rect(228, 272, 184, 24), "Вернуться к персонажу")) choosingGroup = false;
                return false;
            }
            if (DrawButton(new Rect(36, 40, 24, 22), "<")) SelectRole((groupIndex + groups.Count - 1) % groups.Count, 0);
            if (DrawButton(new Rect(63, 40, 136, 22), CurrentRole.Group)) { Stop(); choosingGroup = true; }
            if (DrawButton(new Rect(202, 40, 24, 22), ">")) SelectRole((groupIndex + 1) % groups.Count, 0);
            int start = roleIndex / Rows * Rows, count = groups[groupIndex].Count;
            for (int i = 0; i < Rows && start + i < count; i++)
                if (DrawButton(new Rect(36, 67 + i * 23, 190, 21), roleLabels[i], start + i == roleIndex))
                    SelectRole(groupIndex, start + i);
            if (count > Rows)
            {
                int last = (count - 1) / Rows * Rows;
                if (DrawButton(new Rect(36, 230, 36, 20), "<<")) SelectRole(groupIndex, start == 0 ? last : start - Rows);
                GUI.Label(new Rect(75, 230, 112, 20), pageLabel, statusStyle);
                if (DrawButton(new Rect(190, 230, 36, 20), ">>")) SelectRole(groupIndex, start == last ? 0 : start + Rows);
            }
            else GUI.Label(new Rect(36, 230, 190, 20), "Нажмите название для смены группы", hintStyle);
            GUI.Label(new Rect(36, 253, 190, 18), registryLabel, statusStyle);
            if (DrawButton(new Rect(36, 275, 190, 23), "Выгрузить реестр JSON")) SaveSheet();

            if (DrawButton(new Rect(236, 40, 26, 22), "<")) SelectLine(lineIndex - 1);
            GUI.Label(new Rect(263, 40, 126, 22), lineLabel, statusStyle);
            if (DrawButton(new Rect(390, 40, 26, 22), ">")) SelectLine(lineIndex + 1);
            if (DrawButton(new Rect(423, 40, 181, 22), gameTakeLabel)) ReadLine();
            RetroUiTheme.DrawPanel(new Rect(236, 66, 368, 68), RetroUiTheme.Ink, RetroUiTheme.BorderMuted, false, 0, 1);
            GUI.Label(new Rect(242, 68, 356, 48), CurrentLine, descriptionStyle);
            GUI.Label(new Rect(240, 116, 360, 15), CurrentRole.Keys[lineIndex], hintStyle);

            GUI.Label(new Rect(236, 136, 368, 18), "Пробы Qwen3-TTS  ·  «+» избранное  ·  «*» назначено вручную", hintStyle);
            for (int i = 0; i < CastCount; i++)
                if (DrawButton(new Rect(236 + i % 10 * 37, 155 + i / 10 * 23, 35, 21), castLabels[i], i == CastVoice))
                    PlayCast(i, CastLine);
            if (DrawButton(new Rect(236, 228, 178, 21), "Следующая проба")) PlayCast(CastVoice, (CastLine + 1) % CastTexts.Length);
            if (DrawButton(new Rect(420, 228, 184, 21), "Все три подряд", playSeries)) PlayCast(CastVoice, 0, true);
            GUI.Label(new Rect(236, 253, 368, 18), assignedLabel, statusStyle);
            if (DrawButton(new Rect(236, 275, 178, 23), assignLabels[CastVoice])) AssignVoice(false);
            if (DrawButton(new Rect(420, 275, 184, 23), "Вернуть игровой")) AssignVoice(true);
            return DrawTransport();
        }
    }
}
