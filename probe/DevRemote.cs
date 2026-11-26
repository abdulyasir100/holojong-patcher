using System;
using System.Collections;
using System.IO;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HoloMahjongEN;

// Dev only (dump mode): a tiny "playwright" for the game. Write one command into HoloMahjongEN-dump/cmd.txt,
// read the answer from result.txt. Commands:
//   ui                 list active clickable controls: path, interactable, label
//   click <path part>  press the first active control whose path contains <path part> (case-insensitive)
//   shot <name>        save a screenshot as shot_<name>.png
public class DevRemote : MonoBehaviour
{
    public DevRemote(IntPtr ptr) : base(ptr) { }
    internal static string Dir;
    float _next;

    // ScreenCapture.CaptureScreenshot(path) is broken through the IL2CPP interop (missing ReadOnlySpan marshalling),
    // so grab the finished frame as a texture at end of frame and encode it ourselves.
    internal static void Capture(MonoBehaviour host, string path) => host.StartCoroutine(CaptureAtEndOfFrame(path).WrapToIl2Cpp());

    static IEnumerator CaptureAtEndOfFrame(string path)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
        UnityEngine.Object.Destroy(tex);
    }

    internal static string PathOf(Transform t)
    {
        var path = t.name;
        for (var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    static string Label(Component c)
    {
        var tmp = c.GetComponentInChildren<TMPro.TMP_Text>();
        if (tmp != null && !string.IsNullOrEmpty(tmp.text)) return tmp.text;
        var txt = c.GetComponentInChildren<Text>();
        return txt != null ? txt.text : "";
    }

    void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.3f;
        var cmdFile = Path.Combine(Dir, "cmd.txt");
        if (!File.Exists(cmdFile)) return;
        var cmd = File.ReadAllText(cmdFile).Trim(); File.Delete(cmdFile);
        string result;
        try { result = Run(cmd, this); } catch (Exception e) { result = "error: " + e.Message; }
        File.WriteAllText(Path.Combine(Dir, "result.txt"), $"> {cmd}\n{result}\n");
    }

    static string Run(string cmd, MonoBehaviour host)
    {
        var sp = cmd.IndexOf(' ');
        var verb = sp < 0 ? cmd : cmd.Substring(0, sp);
        var arg = sp < 0 ? "" : cmd.Substring(sp + 1).Trim();
        switch (verb)
        {
            case "shot":
                Capture(host, Path.Combine(Dir, "shot_" + (arg.Length > 0 ? arg : DateTime.Now.ToString("HHmmss")) + ".png"));
                return "ok";
            case "ui":
            {
                var sb = new StringBuilder();
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Selectable>()))
                {
                    var s = o.Cast<Selectable>();
                    if (!s.isActiveAndEnabled) continue;
                    sb.Append(s.interactable ? "on " : "off").Append('\t').Append(PathOf(s.transform)).Append('\t').Append(Label(s).Replace("\n", " ")).Append('\n');
                }
                return sb.ToString();
            }
            case "click":
            {
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Selectable>()))
                {
                    var s = o.Cast<Selectable>();
                    if (!s.isActiveAndEnabled || !s.interactable) continue;
                    var p = PathOf(s.transform);
                    if (p.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var ev = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                    ExecuteEvents.Execute(s.gameObject, ev, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(s.gameObject, ev, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(s.gameObject, ev, ExecuteEvents.pointerClickHandler);
                    return "clicked " + p;
                }
                return "no active control matches: " + arg;
            }
            default: return "unknown command (ui | click <path part> | shot <name>)";
        }
    }
}
