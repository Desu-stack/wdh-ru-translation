using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace WDHRu
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "wdh.ru.localization";
        public const string PluginName = "With the Devilish Her - Russian";
        public const string PluginVersion = "1.0.1";

        internal static ManualLogSource Log;
        internal static Dictionary<string, string> UiText;
        internal static Dictionary<string, string[]> Assets;
        internal static Dictionary<string, string> BySource;
        internal static Dictionary<string, string> LineText;
        internal static Dictionary<string, string> NameText;
        internal static Dictionary<string, string> LineSource;
        internal static Dictionary<string, string> NameSource;
        internal static Dictionary<string, string> TutorialText;

        private static readonly Regex TmpOnlyTags = new Regex(@"<cspace=[^>]*>", RegexOptions.Compiled);

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("WDH RU: starting");
            LoadUi();
            LoadAssets();
            LoadTutorial();
            LoadScenarioLines();
            try
            {
                var harmony = new Harmony(PluginGuid);
                harmony.PatchAll(typeof(TextAssetPatch));
                harmony.PatchAll(typeof(TmpTextPatch));
                harmony.PatchAll(typeof(UguiTextPatch));
                PatchScenarioHelper(harmony);
                Log.LogInfo("WDH RU: patches applied");
            }
            catch (Exception exception)
            {
                Log.LogError("WDH RU: patch failed: " + exception);
            }
            StartCoroutine(RetranslateLabels());
        }

        private static string Decode(string base64)
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim()));
        }

        private static void LoadUi()
        {
            string path = Path.Combine(Paths.PluginPath, "WDHRu", "ui_ru.tsv");
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: ui_ru.tsv not found: " + path);
                return;
            }
            try
            {
                var map = new Dictionary<string, string>(1200, StringComparer.Ordinal);
                foreach (string line in File.ReadLines(path, Encoding.ASCII))
                {
                    int tab = line.IndexOf('\t');
                    if (tab <= 0 || tab + 1 >= line.Length)
                    {
                        continue;
                    }
                    map[Decode(line.Substring(0, tab))] = Decode(line.Substring(tab + 1));
                }
                UiText = map;
                Log.LogInfo("WDH RU: ui strings loaded: " + map.Count);
            }
            catch (Exception exception)
            {
                Log.LogError("WDH RU: ui load failed: " + exception);
            }
        }

        private static Dictionary<string, string> LoadLineMap(string path)
        {
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: line file not found: " + path);
                return new Dictionary<string, string>();
            }
            var map = new Dictionary<string, string>(40000, StringComparer.Ordinal);
            foreach (string line in File.ReadLines(path, Encoding.ASCII))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 3)
                {
                    continue;
                }
                map[Decode(parts[0]) + "\n" + parts[1]] = Decode(parts[2]);
            }
            return map;
        }

        private static Dictionary<string, string> LoadSourceMap(string path)
        {
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: source file not found: " + path);
                return new Dictionary<string, string>();
            }
            var map = new Dictionary<string, string>(8000, StringComparer.Ordinal);
            foreach (string line in File.ReadLines(path, Encoding.ASCII))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 2)
                {
                    continue;
                }
                map[Decode(parts[0])] = Decode(parts[1]);
            }
            return map;
        }

        private static void LoadScenarioLines()
        {
            try
            {
                string dir = Path.Combine(Paths.PluginPath, "WDHRu");
                LineText = LoadLineMap(Path.Combine(dir, "scenario_ru.tsv"));
                NameText = LoadLineMap(Path.Combine(dir, "scenario_names_ru.tsv"));
                LineSource = LoadSourceMap(Path.Combine(dir, "scenario_en_ru.tsv"));
                NameSource = LoadSourceMap(Path.Combine(dir, "scenario_names_en_ru.tsv"));
                Log.LogInfo("WDH RU: scenario lines: " + LineText.Count + " (source " + LineSource.Count +
                            "), names: " + NameText.Count + " (source " + NameSource.Count + ")");
            }
            catch (Exception exception)
            {
                Log.LogError("WDH RU: scenario lines load failed: " + exception);
            }
        }

        internal static bool TryLineMap(Dictionary<string, string> map, Dictionary<string, string> sourceMap,
                                        string file, int line, string source, string playerName, out string result)
        {
            result = null;
            bool found = false;
            if (map != null && !string.IsNullOrEmpty(file))
            {
                string key = file + "\n" + line;
                if (!map.TryGetValue(key, out result))
                {
                    int slash = file.LastIndexOf('/');
                    if (slash >= 0 && map.TryGetValue(file.Substring(slash + 1) + "\n" + line, out result))
                    {
                        found = true;
                    }
                    else if (map.TryGetValue("resources/" + file + "\n" + line, out result))
                    {
                        found = true;
                    }
                    else if (map.TryGetValue("dlc_scenario/" + file + "\n" + line, out result))
                    {
                        found = true;
                    }
                }
                else
                {
                    found = true;
                }
            }
            // If the game build changed line numbers, match the source line instead.
            if (!found && sourceMap != null && !string.IsNullOrEmpty(source))
            {
                found = sourceMap.TryGetValue(source, out result);
            }
            if (!found || string.IsNullOrEmpty(result))
            {
                result = null;
                return false;
            }
            if (!string.IsNullOrEmpty(playerName) && result.Contains("主人公"))
            {
                result = result.Replace("主人公", playerName);
            }
            return true;
        }

        private static void PatchScenarioHelper(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("AppProject.AppManager.ScenarioLocalizationHelper");
            if (type == null)
            {
                Log.LogWarning("WDH RU: ScenarioLocalizationHelper not found");
                return;
            }
            MethodInfo text = AccessTools.Method(type, "TranslateScenarioText");
            MethodInfo name = AccessTools.Method(type, "TranslateCharacterName");
            if (text != null)
            {
                harmony.Patch(text, prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(ScenarioHelperPatch), "TranslateScenarioPrefix")));
            }
            if (name != null)
            {
                harmony.Patch(name, prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(ScenarioHelperPatch), "TranslateNamePrefix")));
            }
            Log.LogInfo("WDH RU: scenario helper patched: text=" + (text != null) + " name=" + (name != null));
        }

        private static int LoadPairs(string path, Dictionary<string, string[]> map, Dictionary<string, string> bySource)
        {
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: pair file not found: " + path);
                return 0;
            }
            int count = 0;
            foreach (string line in File.ReadLines(path, Encoding.ASCII))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 3)
                {
                    continue;
                }
                string name = Decode(parts[0]);
                string original = Decode(parts[1]);
                string translated = Decode(parts[2]);
                if (!map.ContainsKey(name))
                {
                    map[name] = new[] { original, translated };
                }
                if (!bySource.ContainsKey(original))
                {
                    bySource[original] = translated;
                }
                count++;
            }
            return count;
        }

        private static void LoadAssets()
        {
            string path = Path.Combine(Paths.PluginPath, "WDHRu", "assets_ru.tsv");
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: assets_ru.tsv not found: " + path);
                return;
            }
            try
            {
                var map = new Dictionary<string, string[]>(7200, StringComparer.Ordinal);
                var bySource = new Dictionary<string, string>(7200, StringComparer.Ordinal);
                int main = LoadPairs(path, map, bySource);
                string dlcPath = Path.Combine(Paths.PluginPath, "WDHRu", "dlc_assets_ru.tsv");
                int dlc = LoadPairs(dlcPath, map, bySource);
                Assets = map;
                BySource = bySource;
                Log.LogInfo("WDH RU: scenario assets loaded: " + main + " main, " + dlc +
                            " DLC; names: " + map.Count + ", source strings: " + bySource.Count);
            }
            catch (Exception exception)
            {
                Log.LogError("WDH RU: assets load failed: " + exception);
            }
        }

        private static void AddTutorialAlias(Dictionary<string, string> map, string key, string value)
        {
            if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
            {
                map[key] = value;
            }
        }

        private static void LoadTutorial()
        {
            string path = Path.Combine(Paths.PluginPath, "WDHRu", "tutorial_en_ru.tsv");
            if (!File.Exists(path))
            {
                Log.LogWarning("WDH RU: tutorial_en_ru.tsv not found: " + path);
                return;
            }
            try
            {
                var map = new Dictionary<string, string>(128, StringComparer.Ordinal);
                foreach (string line in File.ReadLines(path, Encoding.ASCII))
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length < 2)
                    {
                        continue;
                    }
                    map[Decode(parts[0])] = Decode(parts[1]);
                }
                var keys = new List<string>(map.Keys);
                foreach (string key in keys)
                {
                    string value = map[key];
                    string escaped = key.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
                    AddTutorialAlias(map, escaped, value);
                    string decoded = key.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
                    AddTutorialAlias(map, decoded, value);
                    if (UiText != null && UiText.TryGetValue(key, out string old))
                    {
                        // The old UI table has a different translation for some tutorial
                        // lines. Override it whether the old value arrives with or without
                        // rich-text tags.
                        AddTutorialAlias(map, old, value);
                        AddTutorialAlias(map, TmpOnlyTags.Replace(old, string.Empty), value);
                        string oldDecoded = old.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
                        AddTutorialAlias(map, oldDecoded, value);
                        AddTutorialAlias(map, TmpOnlyTags.Replace(oldDecoded, string.Empty), value);
                    }
                }
                TutorialText = map;
                Log.LogInfo("WDH RU: tutorial strings loaded: " + map.Count);
            }
            catch (Exception exception)
            {
                Log.LogError("WDH RU: tutorial load failed: " + exception);
            }
        }

        internal static bool TryUi(string source, bool forTmp, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(source))
            {
                return false;
            }
            if (TutorialText != null && TutorialText.TryGetValue(source, out result))
            {
                // matched the corrected tutorial table
            }
            else if (UiText != null)
            {
                if (!UiText.TryGetValue(source, out result))
                {
                    string trimmed = source.Trim();
                    if (trimmed.Length == source.Length || !UiText.TryGetValue(trimmed, out result))
                    {
                        return false;
                    }
                }
            }
            else
            {
                return false;
            }
            if (result == null)
            {
                return false;
            }
            if (!forTmp)
            {
                result = TmpOnlyTags.Replace(result, string.Empty);
            }
            return true;
        }

        private static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text.Substring(1);
            }
            return text.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        internal static string TranslateAsset(TextAsset asset, string source)
        {
            if (asset == null || string.IsNullOrEmpty(source) || Assets == null)
            {
                return source;
            }
            if (Assets.TryGetValue(asset.name, out string[] pair) && pair != null && pair.Length >= 2)
            {
                if (string.Equals(source, pair[0], StringComparison.Ordinal))
                {
                    return pair[1];
                }
                // Line endings can differ between the built asset and the runtime decoder.
                if (source.Length == pair[0].Length &&
                    string.Equals(Normalize(source), Normalize(pair[0]), StringComparison.Ordinal))
                {
                    return pair[1];
                }
            }
            // Some loaders construct a TextAsset from a string and leave its name empty.
            // Match those by the original text itself.
            if (BySource != null && BySource.TryGetValue(source, out string translated))
            {
                return translated;
            }
            return source;
        }

        // Some labels are serialized in scenes/prefabs and never pass through a setter
        // after the plugin is loaded. Re-check visible TMP/UGUI labels for a while.
        private static IEnumerator RetranslateLabels()
        {
            for (int pass = 0; pass < 150; pass++)
            {
                yield return new WaitForSecondsRealtime(2f);
                try
                {
                    int count = 0;
                    foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
                    {
                        if (text == null || !text.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        string current = text.text;
                        if (TryUi(current, true, out string localized) && current != localized)
                        {
                            text.text = localized;
                            count++;
                        }
                    }
                    foreach (UnityEngine.UI.Text text in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Text>())
                    {
                        if (text == null || !text.gameObject.activeInHierarchy)
                        {
                            continue;
                        }
                        string current = text.text;
                        if (TryUi(current, false, out string localized) && current != localized)
                        {
                            text.text = localized;
                            count++;
                        }
                    }
                    if (count > 0)
                    {
                        Log.LogInfo("WDH RU: labels retranslated: " + count);
                    }
                }
                catch (Exception exception)
                {
                    Log.LogWarning("WDH RU: label scan failed: " + exception.Message);
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class TextAssetPatch
    {
        [HarmonyPatch(typeof(TextAsset), "get_text")]
        [HarmonyPostfix]
        private static void GetTextPostfix(TextAsset __instance, ref string __result)
        {
            if (__instance == null || string.IsNullOrEmpty(__result))
            {
                return;
            }
            __result = Plugin.TranslateAsset(__instance, __result);
        }

        // Some loaders read TextAsset.bytes and decode the XML themselves.
        // Returning translated UTF-8 bytes keeps both paths in sync.
        [HarmonyPatch(typeof(TextAsset), "get_bytes")]
        [HarmonyPostfix]
        private static void GetBytesPostfix(TextAsset __instance, ref byte[] __result)
        {
            if (__instance == null || __result == null || __result.Length == 0 || Plugin.Assets == null)
            {
                return;
            }
            if (!Plugin.Assets.ContainsKey(__instance.name))
            {
                return;
            }
            string source = Encoding.UTF8.GetString(__result);
            string translated = Plugin.TranslateAsset(__instance, source);
            if (!string.Equals(source, translated, StringComparison.Ordinal))
            {
                __result = Encoding.UTF8.GetBytes(translated);
            }
        }
    }

    [HarmonyPatch]
    internal static class TmpTextPatch
    {
        [HarmonyPatch(typeof(TMP_Text), "set_text")]
        [HarmonyPrefix]
        private static void SetTextPrefix(ref string value)
        {
            if (Plugin.TryUi(value, true, out string localized))
            {
                value = localized;
            }
        }

        [HarmonyPatch(typeof(TMP_Text), "SetText", new[] { typeof(string), typeof(bool) })]
        [HarmonyPrefix]
        private static void SetTextBoolPrefix(ref string sourceText)
        {
            if (Plugin.TryUi(sourceText, true, out string localized))
            {
                sourceText = localized;
            }
        }
    }

    [HarmonyPatch]
    internal static class UguiTextPatch
    {
        [HarmonyPatch(typeof(UnityEngine.UI.Text), "set_text")]
        [HarmonyPrefix]
        private static void SetTextPrefix(ref string value)
        {
            if (Plugin.TryUi(value, false, out string localized))
            {
                value = localized;
            }
        }
    }

    internal static class ScenarioHelperPatch
    {
        internal static bool TranslateScenarioPrefix(string scenarioText, string scenarioFileName,
                                                     int lineNumber, string playerName, ref string __result)
        {
            if (Plugin.TryLineMap(Plugin.LineText, Plugin.LineSource, scenarioFileName, lineNumber,
                                  scenarioText, playerName, out string localized))
            {
                __result = localized;
                return false;
            }
            return true;
        }

        internal static bool TranslateNamePrefix(string characterName, string scenarioFileName,
                                                 int lineNumber, string playerName, ref string __result)
        {
            if (Plugin.TryLineMap(Plugin.NameText, Plugin.NameSource, scenarioFileName, lineNumber,
                                  characterName, playerName, out string localized))
            {
                __result = localized;
                return false;
            }
            return true;
        }
    }
}
