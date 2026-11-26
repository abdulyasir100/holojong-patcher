using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Principal;

namespace HoloMahjongEN.Patcher
{
    /// Install = extract the embedded payload into the game folder and record every file.
    /// Uninstall = delete exactly those files, then the folders BepInEx generated, then empty folders.
    public static class Patch
    {
        public const string Manifest = @"BepInEx\HoloMahjongEN\installed-files.txt";
        static readonly string[] Generated = { @"BepInEx\cache", @"BepInEx\interop", @"BepInEx\unity-libs", @"BepInEx\Translation", @"BepInEx\HoloMahjongEN-dump",
                                               @"BepInEx\LogOutput.log", @"BepInEx\ErrorLog.log", @"BepInEx\config\BepInEx.cfg" };

        public static bool IsGameFolder(string dir) =>
            !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, "HoloMahjong.exe")) && File.Exists(Path.Combine(dir, "GameAssembly.dll"));
        public static bool IsPatched(string dir) => IsGameFolder(dir) && File.Exists(Path.Combine(dir, Manifest));
        public static bool GameRunning() => Process.GetProcessesByName("HoloMahjong").Length > 0;

        /// True when path is inside root and nothing on the way (root excluded) is a junction/symlink.
        /// The patcher may run elevated, so it must never write or delete through a link planted in the game folder.
        public static bool IsSafe(string root, string path)
        {
            path = Path.GetFullPath(path);
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            for (var cur = path; cur != null && cur.Length >= root.Length; cur = Path.GetDirectoryName(cur))
            {
                if ((File.Exists(cur) || Directory.Exists(cur)) && (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0) return false;
                if (cur.Length <= root.Length) break;
            }
            return true;
        }

        public static string FindGame()
        {
            var here = AppDomain.CurrentDomain.BaseDirectory;
            if (IsGameFolder(here)) return here.TrimEnd('\\');
            var rel = new[] { "HoloMahjong", "Hololive", "Games\\HoloMahjong", "Program Files\\HoloMahjong", "Program Files (x86)\\HoloMahjong",
                              "Program Files (x86)\\Steam\\steamapps\\common\\HoloMahjong", "SteamLibrary\\steamapps\\common\\HoloMahjong" };
            var roots = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return roots.SelectMany(r => rel.Select(p => Path.Combine(r, p)))
                        .Concat(new[] { Path.Combine(local, "Programs", "HoloMahjong") })
                        .FirstOrDefault(IsGameFolder);
        }

        public static bool IsElevated() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        // The patcher never works with admin rights: an elevated process touching a folder that ordinary users can write to
        // could be steered through planted links (check-then-act race). Protected folders are simply not supported.
        static void GuardElevated(string dir)
        {
            if (IsElevated())
                throw new UnauthorizedAccessException("Please close the patcher and start it normally, not \"as administrator\".");
        }

        public static void Install(string dir, Stream payload, Action<double> progress)
        {
            GuardElevated(dir);
            var root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            var written = new List<string>();
            using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                var entries = zip.Entries.Where(e => e.Name.Length > 0).ToList();
                for (var i = 0; i < entries.Count; i++)
                {
                    var target = Path.GetFullPath(Path.Combine(root, entries[i].FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("bad path in payload: " + entries[i].FullName);
                    if (!IsSafe(root, target)) throw new IOException("refusing to write through a link: " + entries[i].FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entries[i].ExtractToFile(target, true);
                    written.Add(entries[i].FullName.Replace('/', '\\'));
                    progress?.Invoke((i + 1.0) / entries.Count);
                }
            }
            var m = Path.Combine(root, Manifest);
            Directory.CreateDirectory(Path.GetDirectoryName(m));
            File.WriteAllLines(m, written);
        }

        public static void Uninstall(string dir)
        {
            GuardElevated(dir);
            var root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            var m = Path.Combine(root, Manifest);
            // only plain relative entries: nothing rooted, nothing with ".." (the manifest lives in a user-writable folder)
            var files = (File.Exists(m) ? File.ReadAllLines(m) : new string[0])
                .Where(f => f.Length > 0 && !Path.IsPathRooted(f) && !f.Split('\\', '/').Contains("..")).ToList();
            foreach (var f in files.Concat(new[] { Manifest }))
            {
                var p = Path.GetFullPath(Path.Combine(root, f));
                if (IsSafe(root, p) && File.Exists(p)) File.Delete(p);
            }
            foreach (var g in Generated)
            {
                var p = Path.Combine(root, g);
                if (!IsSafe(root, p)) continue;
                if (Directory.Exists(p)) DeleteTree(p); else if (File.Exists(p)) File.Delete(p);
            }
            // remove folders that are now empty, deepest first (never the game folder itself)
            foreach (var d in files.Select(f => Path.GetDirectoryName(Path.GetFullPath(Path.Combine(root, f)))).Distinct().OrderByDescending(d => d.Length))
                for (var cur = d; cur != null && cur.Length > root.Length && Directory.Exists(cur) && IsSafe(root, cur) && !Directory.EnumerateFileSystemEntries(cur).Any(); cur = Path.GetDirectoryName(cur))
                    Directory.Delete(cur);
        }

        // Recursive delete that removes links themselves but never descends into them.
        static void DeleteTree(string dir)
        {
            foreach (var e in Directory.EnumerateFileSystemEntries(dir))
            {
                var a = File.GetAttributes(e);
                if ((a & FileAttributes.ReparsePoint) != 0) { if ((a & FileAttributes.Directory) != 0) Directory.Delete(e); else File.Delete(e); }
                else if ((a & FileAttributes.Directory) != 0) DeleteTree(e);
                else File.Delete(e);
            }
            Directory.Delete(dir);
        }

        /// HoloMahjongEN-Patcher.exe --selftest : install + uninstall into a fake game folder. Exit code 0 = ok.
        public static int SelfTest(Func<Stream> payload)
        {
            var dir = Path.Combine(Path.GetTempPath(), "hmjen-selftest-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "HoloMahjong.exe"), "x"); File.WriteAllText(Path.Combine(dir, "GameAssembly.dll"), "x");
                if (!IsGameFolder(dir) || IsPatched(dir)) return 2;
                using (var s = payload()) Install(dir, s, null);
                if (!IsPatched(dir) || !File.Exists(Path.Combine(dir, "winhttp.dll")) || !File.Exists(Path.Combine(dir, @"BepInEx\plugins\HoloMahjongEN.dll"))) return 3;
                Directory.CreateDirectory(Path.Combine(dir, @"BepInEx\interop")); File.WriteAllText(Path.Combine(dir, @"BepInEx\LogOutput.log"), "x"); // what BepInEx makes on first start
                var outside = dir + "-outside"; Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "keep.txt"), "x");
                var link = Path.Combine(dir, @"BepInEx\cache");
                Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + outside + "\"") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit();
                File.AppendAllLines(Path.Combine(dir, Manifest), new[] { @"..\" + Path.GetFileName(outside) + @"\keep.txt", Path.Combine(outside, "keep.txt") }); // hostile manifest entries
                Uninstall(dir);
                var keptOutside = File.Exists(Path.Combine(outside, "keep.txt"));
                Directory.Delete(outside, true);
                if (!keptOutside) return 5;
                if (Directory.Exists(link)) Directory.Delete(link); // uninstall leaves the junction alone; clean it (and its now-empty parent) for the check below
                var bep = Path.Combine(dir, "BepInEx");
                if (Directory.Exists(bep) && !Directory.EnumerateFileSystemEntries(bep).Any()) Directory.Delete(bep);
                var left = Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).OrderBy(n => n).ToArray();
                return left.SequenceEqual(new[] { "GameAssembly.dll", "HoloMahjong.exe" }) ? 0 : 4;
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
