using System;
using System.Collections.Generic;
using System.IO;
using CriWare;
using CriWare.Assets;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace HoloMahjongEN;

// Story movies have their dialogue drawn into the video (the intro story). Chapters come from the game's own
// Resources/MovieChapters/movie_chapter_master (movie_name, chapter_index, start_sec, label_key).
// - English captions: Translation/en/Movie/<movie_name>.tsv (chapter<TAB>speaker<TAB>text) shown in a bar under the video.
// - Dump mode: screenshot each chapter just before it ends (line fully typed) so the burned-in text can be read.
public class MovieSubs : MonoBehaviour
{
    public MovieSubs(IntPtr ptr) : base(ptr) { }

    internal static string DumpDir, SubsDir;
    internal static bool Dump;
    Dictionary<string, List<double>> _chapters;
    readonly Dictionary<string, Dictionary<int, string>> _subs = new();
    readonly HashSet<string> _shot = new();
    CriManaMovieMaterialBase[] _controllers = Array.Empty<CriManaMovieMaterialBase>();
    int _lastCount = -1;
    float _nextScan;
    GameObject _bar; Text _text;

    void LoadChapters()
    {
        _chapters = new();
        var ta = Resources.Load("MovieChapters/movie_chapter_master")?.TryCast<TextAsset>();
        if (ta == null) { HoloMahjongENPlugin.L.LogWarning("[movie] chapter master not found"); return; }
        foreach (var line in ta.text.Split('\n'))
        {
            var c = line.Trim().Split('\t');
            if (c.Length < 3 || !double.TryParse(c[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) continue;
            if (!_chapters.TryGetValue(c[0], out var list)) _chapters[c[0]] = list = new List<double>();
            list.Add(s);
        }
        HoloMahjongENPlugin.L.LogInfo($"[movie] {_chapters.Count} movies with chapters");
    }

    Dictionary<int, string> SubsFor(string movie)
    {
        if (_subs.TryGetValue(movie, out var d)) return d;
        _subs[movie] = d = new Dictionary<int, string>();
        var f = Path.Combine(SubsDir, movie + ".tsv");
        if (!File.Exists(f)) return d;
        foreach (var line in File.ReadAllLines(f))
        {
            var c = line.Split('\t');
            if (c.Length < 3 || !int.TryParse(c[0], out var k) || c[2].Length == 0) continue;
            var text = c[2].Replace("\\n", "\n");
            d[k] = c[1].Length > 0 ? $"<color=#86F2F4><b>{c[1]}</b></color>  {text}" : text;
        }
        HoloMahjongENPlugin.L.LogInfo($"[movie] {d.Count} English captions for {movie}");
        return d;
    }

    // ForAsset players know their asset; the story player (ForUI under CommonMoviePlayer) doesn't, so it maps to
    // the movie that has a chapter table. ponytail: only one such movie exists today; read the file name if a second appears.
    string Name(CriManaMovieMaterialBase c)
    {
        var n = c.TryCast<CriManaMovieControllerForAsset>()?.usmAsset?.name;
        if (!string.IsNullOrEmpty(n)) return n;
        if (_chapters == null) LoadChapters();
        if (_chapters.Count == 1 && DevRemote.PathOf(c.transform).Contains("CommonMoviePlayer"))
            foreach (var k in _chapters.Keys) return k;
        return null;
    }

    List<double> ChaptersFor(string asset)
    {
        foreach (var kv in _chapters)
            if (kv.Key.Equals(asset, StringComparison.OrdinalIgnoreCase) || kv.Key.EndsWith("_" + asset, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return null;
    }

    void EnsureBar()
    {
        if (_bar != null) return;
        var root = new GameObject("HoloMahjongEN-Subs"); DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 5000;
        var scaler = root.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
        _bar = new GameObject("Bar"); _bar.transform.SetParent(root.transform, false);
        var rt = _bar.AddComponent<RectTransform>(); rt.anchorMin = new Vector2(0.1f, 0); rt.anchorMax = new Vector2(0.9f, 0);
        rt.pivot = new Vector2(0.5f, 0); rt.anchoredPosition = new Vector2(0, 24); rt.sizeDelta = new Vector2(0, 132);
        var bg = _bar.AddComponent<Image>(); bg.color = new Color(0.07f, 0.06f, 0.16f, 0.72f); bg.raycastTarget = false;
        var go = new GameObject("Text"); go.transform.SetParent(_bar.transform, false);
        var trt = go.AddComponent<RectTransform>(); trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(28, 10); trt.offsetMax = new Vector2(-28, -10);
        _text = go.AddComponent<Text>(); _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _text.fontSize = 38; _text.alignment = TextAnchor.MiddleCenter; _text.color = Color.white; _text.supportRichText = true; _text.raycastTarget = false;
        _text.resizeTextForBestFit = true; _text.resizeTextMinSize = 22; _text.resizeTextMaxSize = 38;
        var ol = go.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, 0.8f); ol.effectDistance = new Vector2(2, -2);
        _bar.SetActive(false);
    }

    void Update()
    {
        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + 0.5f;
            var found = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CriManaMovieMaterialBase>());
            _controllers = new CriManaMovieMaterialBase[found.Length];
            for (var i = 0; i < found.Length; i++) _controllers[i] = found[i].Cast<CriManaMovieMaterialBase>();
            if (Dump && found.Length != _lastCount)
            {
                _lastCount = found.Length;
                foreach (var c in _controllers)
                    HoloMahjongENPlugin.L.LogInfo($"[movie] {c.GetIl2CppType().Name} on '{DevRemote.PathOf(c.transform)}' asset='{Name(c)}'");
            }
        }
        string caption = null;
        // story movies run with the tap-to-advance control panel; the title screen's background movie doesn't
        var storyView = GameObject.Find("MovieControlPanel") != null;
        foreach (var c in _controllers)
        {
            if (!storyView || c == null || c.player == null) continue;
            var movie = Name(c); if (movie == null) continue;
            var starts = ChaptersFor(movie); if (starts == null) continue;
            var sec = c.player.GetDisplayedFrameNo() / 30.0; // ponytail: 30 fps like every movie seen so far; read movieInfo if one differs
            var k = starts.Count - 1; while (k > 0 && sec < starts[k]) k--;
            if (SubsFor(movie).TryGetValue(k, out var line)) caption = line;
            if (Dump)
            {
                var end = k + 1 < starts.Count ? starts[k + 1] : starts[k] + 3.0;
                var key = $"{movie}_ch{k:00}";
                if (sec >= end - 0.35 && _shot.Add(key))
                {
                    DevRemote.Capture(this, Path.Combine(DumpDir, "movie_" + key + ".png"));
                    HoloMahjongENPlugin.L.LogInfo($"[movie] captured {key} at {sec:0.0}s");
                }
            }
        }
        if (caption == null) { if (_bar != null && _bar.activeSelf) _bar.SetActive(false); return; }
        EnsureBar();
        if (_text.text != caption) _text.text = caption;
        if (!_bar.activeSelf) _bar.SetActive(true);
    }
}
