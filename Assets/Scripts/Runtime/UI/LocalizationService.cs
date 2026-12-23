using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static class LocalizationService
    {
        [Serializable]
        private sealed class Catalog
        {
            public Entry[] entries = Array.Empty<Entry>();
        }

        [Serializable]
        private sealed class Entry
        {
            public string key = string.Empty;
            public string value = string.Empty;
        }

        private static readonly Dictionary<string, string> Values =
            new Dictionary<string, string>();
        private static readonly Dictionary<string, string> GamepadHints = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> PlayStationHints = new Dictionary<string, string>();
        private static readonly System.Text.RegularExpressions.Regex PadButton =
            new System.Text.RegularExpressions.Regex(@"\b(A|B|X|Y|LB|RB|LT|RT|Start)\b");
        private static bool loaded;

        public static string Get(string key)
        {
            EnsureLoaded();
            if (GameInputDevice.UsingGamepad)
            {
                var hints = GameInputDevice.UsingPlayStation ? PlayStationHints : GamepadHints;
                if (hints.TryGetValue(key, out string hint)) return hint;
            }
            return Values.TryGetValue(key, out string value) ? value : key;
        }

        private static void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;
            Values.Clear();
            GamepadHints.Clear();
            PlayStationHints.Clear();
            // New text is Russian. Existing English overlays it where present.
            LoadCatalog("ru");
            string language = Application.systemLanguage == SystemLanguage.Russian
                ? "ru"
                : "en";
            if (language != "ru") LoadCatalog(language);
            foreach (var hint in GamepadHints)
                PlayStationHints[hint.Key] = PadButton.Replace(hint.Value, match => match.Value switch
                {
                    "A" => "×", "B" => "○", "X" => "□", "Y" => "△",
                    "LB" => "L1", "RB" => "R1", "LT" => "L2", "RT" => "R2", _ => "Options"
                });
        }

        // The casting sheet always uses the original Russian keys, independent of UI language and device.
        internal static Dictionary<string, string> ReadRussianCatalog()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var catalog = JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("Localization/ru").text);
            foreach (var entry in catalog.entries) result.Add(entry.key, entry.value);
            return result;
        }

        private static void LoadCatalog(string language)
        {
            TextAsset asset = Resources.Load<TextAsset>(
                $"Localization/{language}");
            if (asset == null)
            {
                Debug.LogError(
                    $"Localization catalog '{language}' is missing.");
                return;
            }

            Catalog catalog = JsonUtility.FromJson<Catalog>(asset.text);
            if (catalog?.entries == null)
            {
                return;
            }

            for (int i = 0; i < catalog.entries.Length; i++)
            {
                Entry entry = catalog.entries[i];
                if (entry != null && !string.IsNullOrWhiteSpace(entry.key))
                {
                    if (string.IsNullOrEmpty(entry.value)) continue;
                    if (entry.key.EndsWith(".gamepad", StringComparison.Ordinal))
                        GamepadHints[entry.key.Substring(0, entry.key.Length - ".gamepad".Length)] = entry.value;
                    else
                    {
                        Values[entry.key] = entry.value;
                        if (entry.value.StartsWith("E — ", StringComparison.Ordinal) ||
                            entry.value.StartsWith("E - ", StringComparison.Ordinal))
                            GamepadHints[entry.key] = "A" + entry.value.Substring(1);
                    }
                }
            }
        }
            //  Domain reload is disabled on entering play mode, so a static
        //  field survives from one run to the next. A cached
        //  UnityEngine.Object survives as a DESTROYED one, which reads
        //  as null-ish but throws on use. This hook runs before the
        //  first scene of every run, reload or not.

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedResources()
        {
            loaded = false;
        }
}
}
