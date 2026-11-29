using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace HoloMahjongEN;

// Every 2 s, look at textures the game has loaded. If textures/<name>.png exists, load it
// into that texture in place (sprites and atlases keep pointing at the same object).
// With Dump on, save matching textures so we can repaint them.
public class TextureSwap : MonoBehaviour
{
    public TextureSwap(IntPtr ptr) : base(ptr) { }

    internal static string Dir, DumpDir;
    internal static bool Dump;
    internal static Regex Filter;
    static readonly Dictionary<int, Texture2D> _overrides = new();   // game texture id -> our texture
    readonly Dictionary<int, Sprite> _spriteSwap = new();            // game sprite id -> sprite cut from ours
    float _nextSprites;
    readonly HashSet<int> _seen = new();
    readonly HashSet<int> _seenSprites = new();
    float _next;

    void Update()
    {
        if (_overrides.Count > 0 && Time.unscaledTime >= _nextSprites) { _nextSprites = Time.unscaledTime + 0.25f; SwapSprites(); }
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        // ponytail: full scan every 2 s; switch to a hook on asset loading if it ever shows in a profiler
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Texture2D>()))
        {
            if (!_seen.Add(o.GetInstanceID())) continue; // a reloaded texture gets a new id and is handled again
            var tex = o.Cast<Texture2D>();
            if (string.IsNullOrEmpty(tex.name) || tex.width < 32) continue;
            var file = Regex.Replace(tex.name, "[^A-Za-z0-9_.-]", "_") + ".png";
            try
            {
                var png = Path.Combine(Dir, file);
                if (File.Exists(png)) Replace(tex, png);
                else if (Dump && Filter.IsMatch(tex.name)) Save(tex, Path.Combine(DumpDir, file));
            }
            catch (Exception e) { HoloMahjongENPlugin.L.LogWarning($"[tex] {tex.name}: {e.Message}"); }
        }
        if (Dump) { DumpSpriteRects(); DumpOnScreen(); }
    }

    // Dev only: what is actually drawn right now -> onscreen.tsv (type, path, sprite/texture or text). Dedupe by line.
    readonly HashSet<string> _onscreen = new();
    void DumpOnScreen()
    {
        var file = Path.Combine(DumpDir, "onscreen.tsv");
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<UnityEngine.UI.Graphic>()))
        {
            var g = o.Cast<UnityEngine.UI.Graphic>();
            if (g == null || !g.isActiveAndEnabled) continue;
            string what;
            var img = g.TryCast<UnityEngine.UI.Image>();
            var raw = g.TryCast<UnityEngine.UI.RawImage>();
            var tmp = g.TryCast<TMPro.TMP_Text>();
            var txt = g.TryCast<UnityEngine.UI.Text>();
            if (img != null) what = img.sprite == null ? "-" : $"{img.sprite.name}\t{img.sprite.texture?.name}";
            else if (raw != null) what = $"-\t{raw.texture?.name}";
            else if (tmp != null) what = "text\t" + (tmp.text ?? "").Replace("\n", "\\n");
            else if (txt != null) what = "text\t" + (txt.text ?? "").Replace("\n", "\\n");
            else what = "?";
            var path = DevRemote.PathOf(g.transform);
            var line = $"{g.GetIl2CppType().Name}\t{path}\t{what}";
            if (_onscreen.Add(line)) File.AppendAllText(file, line + "\n");
        }
    }

    void SwapSprites()
    {
        foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<UnityEngine.UI.Image>()))
        {
            var img = o.Cast<UnityEngine.UI.Image>(); var s = img.sprite;
            if (s == null || s.texture == null || !_overrides.TryGetValue(s.texture.GetInstanceID(), out var tex)) continue;
            if (!_spriteSwap.TryGetValue(s.GetInstanceID(), out var ns))
            {
                var r = s.rect;
                ns = Sprite.Create(tex, s.textureRect, new Vector2(s.pivot.x / r.width, s.pivot.y / r.height), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, s.border);
                ns.name = s.name;
                ns.hideFlags = HideFlags.DontUnloadUnusedAsset;   // see Replace: ours must outlive the screen that shows it
                _spriteSwap[s.GetInstanceID()] = ns;
            }
            img.sprite = ns;
        }
    }

    // Dev only: <atlas>.sprites.tsv = sprite name + rect inside the atlas, so repaints hit exact regions.
    void DumpSpriteRects()
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Sprite>()))
        {
            if (!_seenSprites.Add(o.GetInstanceID())) continue;
            var s = o.Cast<Sprite>();
            var tex = s.texture;
            if (tex == null || !Filter.IsMatch(tex.name)) continue;
            var r = s.textureRect;
            File.AppendAllText(Path.Combine(DumpDir, Regex.Replace(tex.name, "[^A-Za-z0-9_.-]", "_") + ".sprites.tsv"),
                $"{s.name}\t{(int)r.x}\t{(int)r.y}\t{(int)r.width}\t{(int)r.height}\n");
        }
    }

    // Game atlases are GPU-only DXT5, so LoadImage into them fails. Build a matching texture and copy it on the GPU.
    static void Replace(Texture2D dst, string png)
    {
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, dst.mipmapCount > 1);
        if (!ImageConversion.LoadImage(src, File.ReadAllBytes(png), false) || src.width != dst.width || src.height != dst.height)
        {
            HoloMahjongENPlugin.L.LogWarning($"[tex] {dst.name}: png is {src.width}x{src.height}, game texture is {dst.width}x{dst.height}");
            Destroy(src); return;
        }
        if (dst.format == TextureFormat.DXT5 || dst.format == TextureFormat.DXT1) src.Compress(true);
        if (src.format == dst.format && src.mipmapCount == dst.mipmapCount) Graphics.CopyTexture(src, dst);
        else if (src.format == dst.format) Graphics.CopyTexture(src, 0, 0, dst, 0, 0);
        else
        {
            // BC7 etc. can't be produced at runtime: keep ours as its own texture and re-point the sprites (SwapSprites)
            src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(src, File.ReadAllBytes(png), true);
            src.name = "HoloMahjongEN:" + dst.name;
            // Nothing in the game points at our texture once its screen closes (a match unloads the home screen), so the game's
            // "unload unused assets" pass destroyed it while the atlas it stands in for stayed loaded: back on that screen the
            // buttons drew from a dead texture (white blocks, 2026-11-28). This flag keeps it.
            src.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _overrides[dst.GetInstanceID()] = src;
            HoloMahjongENPlugin.L.LogInfo($"[tex] {dst.name} is {dst.format}: sprite-swap mode");
            return;
        }
        HoloMahjongENPlugin.L.LogInfo($"[tex] replaced {dst.name} ({dst.format}, mips {dst.mipmapCount}, readable {dst.isReadable})");
        Destroy(src);
    }

    static void Save(Texture2D tex, string path)
    {
        if (File.Exists(path)) return;
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
        copy.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(path, ImageConversion.EncodeToPNG(copy));
        Destroy(copy);
        HoloMahjongENPlugin.L.LogInfo($"[tex] dumped {tex.name} {tex.width}x{tex.height}");
    }
}
