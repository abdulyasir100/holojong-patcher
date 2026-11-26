using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using HarmonyLib;
using Suzume.Presentation.UIText;
using XUnity.AutoTranslator.Plugin.Core;

namespace HoloMahjongEN;

// The game's own text classes override set_text, so AutoTranslator's TMP/UGUI hooks never see them.
// Translate through AutoTranslator's dictionary (one source of truth) and capture what is missing.
[HarmonyPatch]
static class TextHooks
{
    static readonly Regex Jp = new("[ぁ-ゟァ-ヺ㐀-鿿]");
    static readonly HashSet<string> Captured = new();
    internal static string CaptureFile, SkipFile;
    static readonly HashSet<string> Skipped = new();
    static string Esc(string v) => v.Replace("\\", "\\\\").Replace("=", "\\=").Replace("\r", "\\r").Replace("\n", "\\n");
    internal static Regex Skip; // GameObject names that hold player-made text (nicknames, comments): never translate or capture
    static UnityEngine.GameObject _xua;

    static bool IsPlayerText(UnityEngine.Component c)
    {
        if (Skip == null) return false;
        var t = c.transform;
        return Skip.IsMatch(t.name) || (t.parent != null && Skip.IsMatch(t.parent.name));
    }

    // AutoTranslator also hooks UI.Text; its documented switch keeps it off player text for this one assignment.
    static void Xua(string msg) { if (_xua == null) _xua = UnityEngine.GameObject.Find("___XUnityAutoTranslator"); if (_xua != null) _xua.SendMessage(msg); }

    // Own lookup over the pack, ignoring all whitespace: the game's LocalizeText re-wraps long text itself,
    // so it arrives without the \n breaks our keys have (AutoTranslator's exact lookup then misses).
    static readonly Dictionary<string, string> Pack = new();
    static readonly Regex Ws = new(@"\s+");
    static string Norm(string s) => Ws.Replace(s, "");
    static string Unesc(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 == s.Length) { sb.Append(s[i]); continue; }
            var c = s[++i];
            sb.Append(c == 'n' ? '\n' : c == 'r' ? '\r' : c == 't' ? '\t' : c);
        }
        return sb.ToString();
    }

    internal static void LoadPack(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "*.txt"))
        {
            if (f.EndsWith("resizer.txt", System.StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var line in File.ReadAllLines(f))
            {
                if (line.Length == 0 || line.StartsWith("//")) continue;
                var m = Regex.Match(line, @"^((?:\\.|[^\\=])*)=(.*)$");
                if (m.Success) Pack[Norm(Unesc(m.Groups[1].Value))] = Unesc(m.Groups[2].Value);
            }
        }
    }

    static bool Translate(ref string value)
    {
        if (string.IsNullOrEmpty(value) || !Jp.IsMatch(value)) return false;
        if (Pack.TryGetValue(Norm(value), out var mine))
        {
            value = value.Contains("\n") ? mine : mine.Replace("\n", " "); // the game re-wraps: keep our breaks only if it kept its own
            return true;
        }
        if (AutoTranslator.Default != null && AutoTranslator.Default.TryTranslate(value, out var tr)) { value = tr; return true; }
        if (CaptureFile == null || !Captured.Add(value)) return false;
        var k = Esc(value);
        File.AppendAllText(CaptureFile, k + "=" + k + "\n");
        return false;
    }

    // English runs wider than Japanese: let translated text wrap and shrink to its box (down to 55%).
    static void Fit(UnityEngine.UI.Text t)
    {
        if (t.resizeTextForBestFit) return;
        var size = t.fontSize;
        t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
        t.verticalOverflow = UnityEngine.VerticalWrapMode.Truncate;
        t.resizeTextMaxSize = size; t.resizeTextMinSize = (int)(size * 0.55f); t.resizeTextForBestFit = true;
    }
    static void Fit(TMPro.TMP_Text t)
    {
        if (t.enableAutoSizing) return;
        var size = t.fontSize;
        t.enableWordWrapping = true; t.fontSizeMax = size; t.fontSizeMin = size * 0.55f; t.enableAutoSizing = true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LocalizeTextMeshProUGUI), nameof(LocalizeTextMeshProUGUI.text), MethodType.Setter)]
    static void TmpSet(LocalizeTextMeshProUGUI __instance, ref string value)
    {
        if (IsPlayerText(__instance)) { if (SkipFile != null && !string.IsNullOrEmpty(value) && Skipped.Add(value)) File.AppendAllText(SkipFile, Esc(value) + "\n"); return; }
        if (Translate(ref value)) Fit(__instance);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LocalizeText), nameof(LocalizeText.text), MethodType.Setter)]
    static void TextSet(LocalizeText __instance, ref string value) { if (!IsPlayerText(__instance) && Translate(ref value)) Fit(__instance); }

    // Every UI.Text (plain or LocalizeText) ends up here; run before AutoTranslator's own hook on the same setter.
    // Player text: pause AutoTranslator for this assignment and remember the value so the translator never sends it.
    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(UnityEngine.UI.Text), nameof(UnityEngine.UI.Text.text), MethodType.Setter)]
    static void BaseTextSet(UnityEngine.UI.Text __instance, string value, out bool __state)
    {
        __state = IsPlayerText(__instance);
        if (!__state) return;
        Xua("DisableAutoTranslator");
        if (SkipFile != null && !string.IsNullOrEmpty(value) && Skipped.Add(value)) File.AppendAllText(SkipFile, Esc(value) + "\n");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnityEngine.UI.Text), nameof(UnityEngine.UI.Text.text), MethodType.Setter)]
    static void BaseTextSetDone(bool __state) { if (__state) Xua("EnableAutoTranslator"); }

    // Text baked into prefabs never goes through the setter: re-assign it on Awake/OnEnable.
    // The game's getter returns its own cache, so read TMP's serialized m_text as well.
    static void Rebake(LocalizeTextMeshProUGUI t)
    {
        if (IsPlayerText(t)) return;
        var s = t.text; if (s == null || !Jp.IsMatch(s)) s = t.m_text;
        if (s != null && Jp.IsMatch(s)) t.text = s;
    }
    [HarmonyPostfix, HarmonyPatch(typeof(LocalizeTextMeshProUGUI), "Awake")]
    static void TmpAwake(LocalizeTextMeshProUGUI __instance) => Rebake(__instance);
    [HarmonyPostfix, HarmonyPatch(typeof(TMPro.TextMeshProUGUI), "OnEnable")]
    static void TmpEnable(TMPro.TextMeshProUGUI __instance) { var l = __instance.TryCast<LocalizeTextMeshProUGUI>(); if (l != null) Rebake(l); }

    [HarmonyPostfix, HarmonyPatch(typeof(LocalizeText), "Awake")]
    static void TextAwake(LocalizeText __instance) { if (IsPlayerText(__instance)) return; var t = __instance.text; if (t != null && Jp.IsMatch(t)) __instance.text = t; }
}
