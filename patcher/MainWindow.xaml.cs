using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HoloMahjongEN.Patcher
{
    public partial class MainWindow : Window
    {
        static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x1F, 0xA8, 0x6A)), Bad = new SolidColorBrush(Color.FromRgb(0xE0, 0x3E, 0x6B));
        bool _busy;

        public MainWindow()
        {
            InitializeComponent();
            Footer.Text = "v" + Version + "  ·  unofficial fan translation  ·  not affiliated with COVER Corp. or Aiming Inc.";
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "--dir");
            Dir.Text = i >= 0 && i + 1 < args.Length ? args[i + 1] : (Patch.FindGame() ?? "");
            Refresh(null, null);
        }

        string GameDir => Dir.Text.Trim().Trim('"');

        void Refresh(object sender, RoutedEventArgs e)
        {
            if (DirStatus == null || Accept == null) return;
            var ok = Patch.IsGameFolder(GameDir);
            var patched = ok && Patch.IsPatched(GameDir);
            DirStatus.Text = GameDir.Length == 0 ? "Pick the folder that contains HoloMahjong.exe (or use Browse and select the .exe)."
                           : !ok ? "✗  HoloMahjong.exe was not found in this folder."
                           : patched ? "✓  HoloMahjong found. The English patch is installed (you can update or remove it)."
                           : "✓  HoloMahjong found.";
            DirStatus.Foreground = ok ? Good : (GameDir.Length == 0 ? (Brush)FindResource("Ink") : Bad);
            PatchBtn.Content = patched ? "UPDATE PATCH" : "PATCH IT!";
            PatchBtn.IsEnabled = ok && Accept.IsChecked == true && !_busy;
            RemoveBtn.IsEnabled = patched && !_busy;
        }

        void Browse(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select HoloMahjong.exe", Filter = "HoloMahjong|HoloMahjong.exe|Programs (*.exe)|*.exe", CheckFileExists = true };
            if (Patch.IsGameFolder(GameDir)) dlg.InitialDirectory = GameDir;
            if (dlg.ShowDialog(this) == true) Dir.Text = Path.GetDirectoryName(dlg.FileName);
        }

        async void DoPatch(object sender, RoutedEventArgs e)
        {
            if (Patch.GameRunning()) { Say("Please close HoloMahjong first, then press the button again.", true); return; }
            var dir = GameDir;
            await Run("Patching…", () =>
            {
                using (var s = typeof(App).Assembly.GetManifestResourceStream("payload.zip"))
                    Patch.Install(dir, s, p => Dispatcher.Invoke(() => Progress.Value = p));
            }, "Done! Start HoloMahjong the way you always do.\nFIRST start: a black text window shows the patch setting itself up (1–3 minutes, needs internet). Leave it open: the game appears when it's done. After that it starts normally.");
        }

        async void DoRemove(object sender, RoutedEventArgs e)
        {
            if (Patch.GameRunning()) { Say("Please close HoloMahjong first, then press the button again.", true); return; }
            if (MessageBox.Show(this, "Remove the English patch and put the game back to Japanese?", "Remove patch", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var dir = GameDir;
            await Run("Removing…", () => Patch.Uninstall(dir), "Patch removed. The game is back to the original Japanese.");
        }

        async Task Run(string working, Action work, string done)
        {
            _busy = true; Refresh(null, null); Progress.Value = 0; Say(working, false);
            try
            {
                await Task.Run(work);
                Progress.Value = 1; Say(done, false);
            }
            catch (UnauthorizedAccessException ex)
            {
                Say(Patch.IsElevated() ? ex.Message
                    : "Windows doesn't allow changes in this folder (for example under Program Files). Move or reinstall HoloMahjong to a normal folder such as C:\\Games\\HoloMahjong, then patch again.", true);
            }
            catch (Exception ex) { Say("Something went wrong: " + ex.Message, true); }
            finally { _busy = false; Refresh(null, null); }
        }

        void Say(string text, bool error) { Status.Text = text; Status.Foreground = error ? new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0xD4)) : Brushes.White; }
        void Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
        void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void CloseWindow(object sender, RoutedEventArgs e) => Close();
    }
}
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HoloMahjongEN.Patcher
{
    public partial class MainWindow : Window
    {
        static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x1F, 0xA8, 0x6A)), Bad = new SolidColorBrush(Color.FromRgb(0xE0, 0x3E, 0x6B));
        bool _busy;

        public MainWindow()
        {
            InitializeComponent();
            Footer.Text = "v" + Version + "  ·  unofficial fan translation  ·  not affiliated with COVER Corp. or Aiming Inc.";
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "--dir");
            Dir.Text = i >= 0 && i + 1 < args.Length ? args[i + 1] : (Patch.FindGame() ?? "");
            Refresh(null, null);
        }

        string GameDir => Dir.Text.Trim().Trim('"');

        void Refresh(object sender, RoutedEventArgs e)
        {
            if (DirStatus == null || Accept == null) return;
            var ok = Patch.IsGameFolder(GameDir);
            var patched = ok && Patch.IsPatched(GameDir);
            DirStatus.Text = GameDir.Length == 0 ? "Pick the folder that contains HoloMahjong.exe (or use Browse and select the .exe)."
                           : !ok ? "✗  HoloMahjong.exe was not found in this folder."
                           : patched ? "✓  HoloMahjong found. The English patch is installed (you can update or remove it)."
                           : "✓  HoloMahjong found.";
            DirStatus.Foreground = ok ? Good : (GameDir.Length == 0 ? (Brush)FindResource("Ink") : Bad);
            PatchBtn.Content = patched ? "UPDATE PATCH" : "PATCH IT!";
            PatchBtn.IsEnabled = ok && Accept.IsChecked == true && !_busy;
            RemoveBtn.IsEnabled = patched && !_busy;
        }

        void Browse(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select HoloMahjong.exe", Filter = "HoloMahjong|HoloMahjong.exe|Programs (*.exe)|*.exe", CheckFileExists = true };
            if (Patch.IsGameFolder(GameDir)) dlg.InitialDirectory = GameDir;
            if (dlg.ShowDialog(this) == true) Dir.Text = Path.GetDirectoryName(dlg.FileName);
        }

        async void DoPatch(object sender, RoutedEventArgs e)
        {
            if (Patch.GameRunning()) { Say("Please close HoloMahjong first, then press the button again.", true); return; }
            var dir = GameDir;
            await Run("Patching…", () =>
            {
                using (var s = typeof(App).Assembly.GetManifestResourceStream("payload.zip"))
                    Patch.Install(dir, s, p => Dispatcher.Invoke(() => Progress.Value = p));
            }, "Done! Start HoloMahjong the way you always do.\nThe FIRST start takes 1–2 minutes (the patch sets itself up and needs internet). After that it starts normally.");
        }

        async void DoRemove(object sender, RoutedEventArgs e)
        {
            if (Patch.GameRunning()) { Say("Please close HoloMahjong first, then press the button again.", true); return; }
            if (MessageBox.Show(this, "Remove the English patch and put the game back to Japanese?", "Remove patch", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var dir = GameDir;
            await Run("Removing…", () => Patch.Uninstall(dir), "Patch removed. The game is back to the original Japanese.");
        }

        async Task Run(string working, Action work, string done)
        {
            _busy = true; Refresh(null, null); Progress.Value = 0; Say(working, false);
            try
            {
                await Task.Run(work);
                Progress.Value = 1; Say(done, false);
            }
            catch (UnauthorizedAccessException) { AskElevate(); }
            catch (Exception ex) { Say("Something went wrong: " + ex.Message, true); }
            finally { _busy = false; Refresh(null, null); }
        }

        // Games installed under Program Files need admin rights to change.
        void AskElevate()
        {
            Say("Windows needs admin permission to change this folder.", true);
            if (MessageBox.Show(this, "This folder is protected by Windows.\nRestart the patcher as administrator?", "Admin permission needed", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--dir \"" + GameDir + "\"") { Verb = "runas", UseShellExecute = true });
                Close();
            }
            catch (Win32Exception) { Say("Admin permission was not given. Right-click the patcher and choose 'Run as administrator'.", true); }
        }

        void Say(string text, bool error) { Status.Text = text; Status.Foreground = error ? new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0xD4)) : Brushes.White; }
        void Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
        void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void CloseWindow(object sender, RoutedEventArgs e) => Close();
    }
}
