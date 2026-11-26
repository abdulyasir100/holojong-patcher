using System;
using System.Linq;
using System.Windows;

namespace HoloMahjongEN.Patcher
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args.Contains("--selftest"))
            {
                Environment.Exit(Patch.SelfTest(() => typeof(App).Assembly.GetManifestResourceStream("payload.zip")));
                return;
            }
            var snap = Array.IndexOf(e.Args, "--snapshot");
            if (snap >= 0 && snap + 1 < e.Args.Length) // dev: render the window to a PNG and quit
            {
                var w = new MainWindow { Left = -20000, ShowActivated = false }; w.Show(); w.UpdateLayout();
                var root = (System.Windows.FrameworkElement)w.Content;
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(root);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var f = System.IO.File.Create(e.Args[snap + 1])) enc.Save(f);
                Environment.Exit(0);
            }
            base.OnStartup(e);
        }
    }
}
