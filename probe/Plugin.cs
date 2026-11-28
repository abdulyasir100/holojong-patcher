// HoloMahjong EN: logs the server's language catalogs (read-only) and swaps
// UI textures that have Japanese text baked in. Game files are never changed.
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Suzume.Domain.Common;
using Il2CppGeneric = Il2CppSystem.Collections.Generic;

namespace HoloMahjongEN;

[BepInPlugin("dev.venomaru.holomahjong-en", "HoloMahjong EN", "0.5.0")]
public class HoloMahjongENPlugin : BasePlugin
{
    internal static ManualLogSource L;

    public override void Load()
    {
        L = Log;
        TextureSwap.Dir = Path.Combine(Paths.PluginPath, "HoloMahjongEN", "textures");
        TextureSwap.DumpDir = Path.Combine(Paths.BepInExRootPath, "HoloMahjongEN-dump");
        TextureSwap.Dump = Config.Bind("Textures", "Dump", false, "Dev only: save matching UI textures as PNG to BepInEx/HoloMahjongEN-dump").Value;
        TextureSwap.Filter = new Regex(Config.Bind("Textures", "DumpFilter", "UIA_|sactx|Tips|Banner|Title|Logo|ET_|EBA_|Footer",
            "Regex on texture names to dump").Value);
        Directory.CreateDirectory(TextureSwap.Dir);
        if (TextureSwap.Dump) Directory.CreateDirectory(TextureSwap.DumpDir);
        TextHooks.CaptureFile = Path.Combine(Paths.BepInExRootPath, "Translation", "capture", "tmp.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(TextHooks.CaptureFile));
        TextHooks.SkipFile = Path.Combine(Path.GetDirectoryName(TextHooks.CaptureFile), "skip.txt");
        TextHooks.LoadPack(Path.Combine(Paths.BepInExRootPath, "Translation", "en", "Text"));
        TextHooks.Skip = new Regex(Config.Bind("Text", "SkipObjects", "PlayerName|UserName|NickName|Nickname|CommentText|FriendName|OpponentName|TournamentName|RoomName|ClubName",
            "Regex on GameObject names whose text is player-made (nicknames, comments): left untranslated").Value);
        if (TextureSwap.Dump) Harmony.CreateAndPatchAll(typeof(HoloMahjongENPlugin)); // [probe] logging of CDN url + catalog hashes: dev only
        // The first start shows BepInEx's console so players see progress while interop is generated (1-3 min, no game window yet).
        // We only get here after that finished, so hide the console from the next start on.
        var console = BepInEx.Configuration.ConfigFile.CoreConfig.Bind("Logging.Console", "Enabled", true);
        if (!TextureSwap.Dump && console.Value) console.Value = false;
        Harmony.CreateAndPatchAll(typeof(TextHooks));
        MasterDump.Dump = TextureSwap.Dump; MasterDump.DumpDir = TextureSwap.DumpDir;
        if (MasterDump.Dump) Harmony.CreateAndPatchAll(typeof(MasterDump));
        AddComponent<TextureSwap>();
        MovieSubs.Dump = TextureSwap.Dump; MovieSubs.DumpDir = TextureSwap.DumpDir;
        MovieSubs.SubsDir = Path.Combine(Paths.BepInExRootPath, "Translation", "en", "Movie");
        AddComponent<MovieSubs>();
        if (TextureSwap.Dump) { DevRemote.Dir = TextureSwap.DumpDir; AddComponent<DevRemote>(); }
        L.LogInfo($"loaded (texture dump {(TextureSwap.Dump ? "ON" : "off")})");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AasResource), nameof(AasResource.SetCatalogHash))]
    static void OnSetCatalogHash(Il2CppGeneric.Dictionary<string, string> hashSet, LanguageModel languageModel)
    {
        L.LogInfo($"[probe] SetCatalogHash current={languageModel?.CurrentLanguage} entries={hashSet?.Count}");
        if (hashSet == null) return;
        foreach (var kv in hashSet) L.LogInfo($"[probe]   hash {kv.Key} = {kv.Value}");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AasResource), nameof(AasResource.SetResourceUrl))]
    static void OnSetResourceUrl(string newResourceUrl) => L.LogInfo($"[probe] ResourceUrl = {newResourceUrl}");

    // ponytail: no hooks on tiny auto-property accessors. IL2CPP folds identical
    // method bodies (ICF), so e.g. set_ValidLanguages shares native code with every
    // "store a field at 0x38" setter in the game, and a hook there fires for unrelated objects.
}
