using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CaravanWa.Shared.MasterTable;
using HarmonyLib;

namespace HoloMahjongEN;

// Dev only: save the master-data blob the game builds its MemoryDatabase from (profiles, home talk, strings ...),
// so every text table can be extracted and translated at once instead of screen by screen. Read-only.
// The byte[] constructor can't be patched on IL2CPP, so hook MemoryDatabase.Init, which every table load goes through.
[HarmonyPatch]
static class MasterDump
{
    internal static string DumpDir;
    internal static bool Dump;

    static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(MemoryDatabase)).First(m => m.Name == "Init" && m.GetParameters().Length == 4);

    static void Prefix(object[] __args)
    {
        if (!Dump) return;
        try
        {
            var header = (Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.ValueTuple<int, int>>)__args[0];
            var mem = (Il2CppSystem.ReadOnlyMemory<byte>)__args[1];
            byte[] bytes = mem.ToArray();
            File.WriteAllBytes(Path.Combine(DumpDir, "master.bin"), bytes);
            var sb = new StringBuilder();
            foreach (var kv in header) sb.Append(kv.Key).Append('\t').Append(kv.Value.Item1).Append('\t').Append(kv.Value.Item2).Append('\n');
            File.WriteAllText(Path.Combine(DumpDir, "master.header.tsv"), sb.ToString());
            HoloMahjongENPlugin.L.LogInfo($"[master] saved {bytes.Length} bytes, {header.Count} tables");
        }
        catch (System.Exception e) { HoloMahjongENPlugin.L.LogWarning("[master] " + e); }
    }
}
