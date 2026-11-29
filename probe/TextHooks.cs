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
                if (!m.Success) continue;
                var key = Unesc(m.Groups[1].Value); Pack[Norm(key)] = Unesc(m.Groups[2].Value);
                var bare = Norm(AnyTag.Replace(key, ""));   // the same line as the screen gets it: the story engine's own tags (<interval=0.3>) already taken out
                if (bare.Length > 0 && bare != Norm(key)) Bare.TryAdd(bare, AnyTag.Replace(Unesc(m.Groups[2].Value), ""));
                if (Slot.IsMatch(key)) AddTemplate(key, Unesc(m.Groups[2].Value));
            }
        }
        Templates.Sort((a, b) => b.Fixed.CompareTo(a.Fixed));   // the most specific wording first
        HoloMahjongENPlugin.L.LogInfo($"[text] {Pack.Count} lines, {Templates.Count} of them with slots ({{0}}) matched as patterns");
    }

    // Story dialogue is typed out letter by letter: the screen gets "shown<color=#00000000>not shown yet</color>", a different
    // text every few frames, none of which is a line of the pack, so stories stayed Japanese after their first lines (2026-11-29).
    // The two halves are put back together, the whole line is looked up, and the English is handed over revealed as far along
    // as the Japanese was.
    static readonly Regex Typing = new(@"^(.*?)<color=#00000000>(.*)</color>$", RegexOptions.Singleline);
    static readonly Regex AnyTag = new(@"<[^>]+>");
    static readonly Dictionary<string, string> Bare = new();   // a line without its tags and whitespace -> its English without tags
    static bool Whole(string value, out string english) =>
        Pack.TryGetValue(Norm(value), out english) || Bare.TryGetValue(Norm(AnyTag.Replace(value, "")), out english);
    static bool Typed(string value, out string english)
    {
        english = null;
        var m = Typing.Match(value); if (!m.Success) return false;
        string shown = AnyTag.Replace(m.Groups[1].Value, ""), rest = AnyTag.Replace(m.Groups[2].Value, "");
        if (!Whole(shown + rest, out var whole)) return false;
        whole = AnyTag.Replace(whole, "");
        var total = shown.Length + rest.Length; var cut = total == 0 ? 0 : (int)((long)whole.Length * shown.Length / total);
        if (cut > 0 && cut < whole.Length && char.IsLowSurrogate(whole[cut])) cut--;   // never between the halves of one character
        english = whole.Substring(0, cut) + "<color=#00000000>" + whole.Substring(cut) + "</color>";
        return true;
    }

    // A story page is often several script lines joined by the story engine (a line marked "Next" goes on in the same window), so
    // the page as a whole is no line of the pack: Kanade's story showed two lines in English and the rest in Japanese
    // (2026-11-29). The page is cut into the fewest pack lines that make it up exactly, and their English is joined.
    // The story engine's own tags never reach the screen in Japanese, so they are taken out of the English as well.
    static readonly Regex EngineTag = new(@"<(?!/?(color|b|i|size|sprite|br)\b)[^>]+>");
    static readonly HashSet<string> NoPieces = new();
    static bool Known(string bare, out string english)
    {
        if (Pack.TryGetValue(bare, out english) || Bare.TryGetValue(bare, out english)) { english = EngineTag.Replace(english, ""); return true; }
        return false;
    }
    static bool Pieces(string value, out string english)
    {
        english = null;
        var s = Norm(AnyTag.Replace(value, "")); var n = s.Length;
        if (n < 4 || n > 400 || NoPieces.Contains(s)) return false;
        var best = new string[n + 1]; var count = new int[n + 1]; best[0] = "";
        for (var i = 0; i < n; i++)
        {
            if (best[i] == null || count[i] >= 6) continue;
            for (var j = n; j > i + 1; j--)
            {
                if (!Known(s.Substring(i, j - i), out var part) || (best[j] != null && count[i] + 1 >= count[j])) continue;
                best[j] = (best[i].Length > 0 ? best[i] + " " : "") + part.Replace("\n", " "); count[j] = count[i] + 1;
            }
        }
        if (best[n] == null || count[n] < 2) { NoPieces.Add(s); return false; }
        english = best[n]; return true;
    }

    // A line with slots ("★{0}で解放") reaches the screen already filled in ("★1で解放"), so the exact lookup misses it: the locked
    // voice rows stayed Japanese (2026-11-29). Such lines are also kept as patterns: the filled text is matched, each slot's
    // content is translated on its own when it is Japanese (a story title), and put into the English line.
    static readonly Regex Slot = new(@"\{(\d+)\}");
    static readonly List<(Regex Shape, int[] Slots, string English, int Fixed)> Templates = new();
    static void AddTemplate(string key, string english)
    {
        var slots = new List<int>(); var shape = new System.Text.StringBuilder("^\\s*"); var at = 0; var literal = 0;
        foreach (Match s in Slot.Matches(key))
        {
            var text = key.Substring(at, s.Index - at); literal += Norm(text).Length;
            shape.Append(Regex.Replace(Regex.Escape(Ws.Replace(text, " ")), @"(\\ )+", @"\s*")).Append("(.+?)");
            slots.Add(int.Parse(s.Groups[1].Value)); at = s.Index + s.Length;
        }
        var tail = key.Substring(at); literal += Norm(tail).Length;
        if (literal < 3) return;   // "{0}" alone, or a character or two around it, would match almost anything
        shape.Append(Regex.Replace(Regex.Escape(Ws.Replace(tail, " ")), @"(\\ )+", @"\s*")).Append("\\s*$");
        Templates.Add((new Regex(shape.ToString(), RegexOptions.Singleline), slots.ToArray(), english, literal));
    }
    static bool Lookup(string value, int depth, out string english)
    {
        if (Pack.TryGetValue(Norm(value), out english)) return true;
        if (depth > 2) return false;
        foreach (var t in Templates)
        {
            var m = t.Shape.Match(value); if (!m.Success) continue;
            var made = t.English;
            for (var i = 0; i < t.Slots.Length; i++)
            {
                var part = m.Groups[i + 1].Value;
                if (Jp.IsMatch(part) && Lookup(part.Trim(), depth + 1, out var said)) part = said.Replace("\n", " ");
                made = made.Replace("{" + t.Slots[i] + "}", part);
            }
            english = made; return true;
        }
        // two conditions joined by the game with "&" ("<story>を閲覧&親密度レベル3で解放"): each half on its own
        var amp = value.IndexOf('&');
        if (amp > 0 && amp < value.Length - 1 && Lookup(value.Substring(0, amp).Trim(), depth + 1, out var first) && Lookup(value.Substring(amp + 1).Trim(), depth + 1, out var second))
        { english = first + "\n& " + second; return true; }
        return false;
    }

    static bool Translate(ref string value)
    {
        if (string.IsNullOrEmpty(value) || !Jp.IsMatch(value)) return false;
        if (Pack.TryGetValue(Norm(value), out var mine))
        {
            value = value.Contains("\n") ? mine : mine.Replace("\n", " "); // the game re-wraps: keep our breaks only if it kept its own
            value = EngineTag.Replace(value, "");
            return true;
        }
        if (Typed(value, out var typed)) { value = typed; return true; }
        if (Bare.TryGetValue(Norm(AnyTag.Replace(value, "")), out var plain)) { value = plain; return true; }
        if (Typing.IsMatch(value)) return false;   // a half-typed line with no English: nothing to keep for the translators either
        if (Pieces(value, out var joined)) { Pack[Norm(value)] = joined; value = joined; return true; }
        if (Templates.Count > 0 && value.Length <= 80 && Lookup(value, 0, out var made)) { Pack[Norm(value)] = made; value = made; return true; }   // kept: the next time is an exact hit
        if (AutoTranslator.Default != null && AutoTranslator.Default.TryTranslate(value, out var tr)) { value = tr; return true; }
        if (CaptureFile == null || !Captured.Add(value)) return false;
        var k = Esc(value);
        File.AppendAllText(CaptureFile, k + "=" + k + "\n");
        return false;
    }

    // English runs wider than Japanese: let translated text wrap and shrink to its box (down to 55%).
    static readonly System.Collections.Generic.Dictionary<int, int> _fullSize = new();   // label id -> the font size the game gave it
    static void Fit(UnityEngine.UI.Text t, string value)
    {
        // A single word cannot wrap: Unity then breaks it mid-word and the second line is cut off (the mode-select button read
        // "Repla" for "Replays", 2026-11-29). Such a label is sized to the width of its box instead, and may run over the edge
        // rather than lose letters.
        if (!string.IsNullOrEmpty(value) && value.IndexOf(' ') < 0 && value.IndexOf('\n') < 0)
        {
            var box = t.rectTransform.rect.width;
            if (box > 0)
            {
                if (!_fullSize.TryGetValue(t.GetInstanceID(), out var full)) _fullSize[t.GetInstanceID()] = full = t.resizeTextForBestFit ? t.resizeTextMaxSize : t.fontSize;
                t.resizeTextForBestFit = false; t.fontSize = full; t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
                var wide = t.cachedTextGeneratorForLayout.GetPreferredWidth(value, t.GetGenerationSettings(UnityEngine.Vector2.zero)) / t.pixelsPerUnit;
                if (wide > box) t.fontSize = System.Math.Max((int)(full * 0.45f), (int)(full * box / wide));
                return;
            }
        }
        if (t.resizeTextForBestFit)
        {
            // The game already shrinks this label to its box, but only by height: its lines may run past the edge, because the
            // Japanese breaks them by hand (the home speech bubble, measured 2026-11-29: best fit 0-32, overflow both ways,
            // and the English line ran out of the bubble to the left and right). It is let to wrap, so its own best fit
            // then shrinks the wrapped text into the box.
            if (t.horizontalOverflow == UnityEngine.HorizontalWrapMode.Overflow)
            {
                t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
                if (t.resizeTextMinSize < 1) t.resizeTextMinSize = (int)(t.resizeTextMaxSize * 0.5f);
            }
            return;
        }
        var size = _fullSize.TryGetValue(t.GetInstanceID(), out var given) ? given : t.fontSize;
        t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
        t.verticalOverflow = UnityEngine.VerticalWrapMode.Truncate;
        t.resizeTextMaxSize = size; t.resizeTextMinSize = (int)(size * 0.55f); t.resizeTextForBestFit = true;
    }
    // A name label holds one line: an English name is about twice as wide as the Japanese one, and wrapped onto a second line
    // that ran out of its box on the result screens (2026-11-29). A name never wraps: it is made smaller until it fits the
    // width (down to 45%). Names are not translated here (the game hands them over), so this runs for them on its own.
    // Measured on the result screen: the game's own name labels already shrink to their box (best fit 22-40) but may wrap, so
    // "Shirakami Fubuki" took two lines at full size instead of one smaller line. The space in a name is made a non-breaking
    // one: with nowhere to wrap, the label's own best fit shrinks the name onto one line. This does not depend on the label's
    // size being known yet (a first try that measured the box did nothing where the label was still being laid out).
    static void FitName(UnityEngine.UI.Text t, ref string value)
    {
        if (string.IsNullOrEmpty(value) || value.IndexOf('\n') >= 0 || !IsNameLabel(t)) return;
        if (value.IndexOf(' ') >= 0) value = value.Replace(' ', NoBreak);
        if (!t.resizeTextForBestFit) { var size = t.fontSize; t.resizeTextMaxSize = size; t.resizeTextMinSize = (int)(size * 0.45f); t.resizeTextForBestFit = true; }
        else if (t.resizeTextMinSize > t.resizeTextMaxSize * 0.55f) t.resizeTextMinSize = (int)(t.resizeTextMaxSize * 0.45f);
        t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
    }
    const char NoBreak = (char)0xA0;
    // of the player-made text only the names: a comment is a sentence and must go on wrapping
    static bool IsNameLabel(UnityEngine.Component c) { var t = c.transform; return t.name.Contains("Name") || (t.parent != null && t.parent.name.Contains("Name")); }
    static void FitName(TMPro.TMP_Text t)
    {
        if (!IsNameLabel(t) || (t.enableAutoSizing && !t.enableWordWrapping)) return;
        var size = t.fontSize;
        t.enableWordWrapping = false; t.fontSizeMax = size; t.fontSizeMin = size * 0.45f; t.enableAutoSizing = true;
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
        if (IsPlayerText(__instance)) { if (SkipFile != null && !string.IsNullOrEmpty(value) && Skipped.Add(value)) File.AppendAllText(SkipFile, Esc(value) + "\n"); FitName(__instance); return; }
        if (Translate(ref value)) Fit(__instance);
    }

    // The story window is a plain TextMeshPro text (/AdvEngine/UI/.../MessageText), not one of the game's own label types, so it
    // never came through the hooks here: only AutoTranslator saw it, and that needs the exact line. Before AutoTranslator's hook.
    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(TMPro.TMP_Text), nameof(TMPro.TMP_Text.text), MethodType.Setter)]
    static void BaseTmpSet(TMPro.TMP_Text __instance, ref string value)
    {
        var id = __instance.GetInstanceID(); Typed2.Remove(id);
        if (!string.IsNullOrEmpty(value) && IsPlayerText(__instance)) { FitName(__instance); return; }
        if (string.IsNullOrEmpty(value) || !Jp.IsMatch(value)) return;
        var japanese = Norm(AnyTag.Replace(value, "")).Length;
        if (!Translate(ref value)) return;
        Typed2[id] = (japanese, AnyTag.Replace(value, "").Length);
        Fit(__instance);
    }

    // The story engine types a page out by showing so many letters, counted on the Japanese line. English is longer, so the
    // page stopped partway ("I just saw it in the announcements. Isn't tha", 2026-11-29). The count it asks for is scaled to
    // the English, and "all of the Japanese" becomes "all of it". The Japanese is counted without spaces and line breaks, so
    // the engine's own count is never below it.
    static readonly Dictionary<int, (int Japanese, int English)> Typed2 = new();   // text box id -> letters of the line it was given, and of what it shows
    [HarmonyPrefix, HarmonyPatch(typeof(Utage.TextMeshProNovelText), nameof(Utage.TextMeshProNovelText.MaxVisibleCharacters), MethodType.Setter)]
    static void RevealScaled(Utage.TextMeshProNovelText __instance, ref int value)
    {
        var box = __instance.textMeshPro; if (box == null || value < 0) return;
        if (!Typed2.TryGetValue(box.GetInstanceID(), out var line) || line.Japanese <= 0) return;
        value = value >= line.Japanese ? 99999 : (int)System.Math.Ceiling(value * (double)line.English / line.Japanese);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LocalizeText), nameof(LocalizeText.text), MethodType.Setter)]
    static void TextSet(LocalizeText __instance, ref string value) { if (IsPlayerText(__instance)) FitName(__instance, ref value); else if (Translate(ref value)) Fit(__instance, value); }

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
