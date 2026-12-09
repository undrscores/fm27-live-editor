using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FmEditor.App.ViewModels;

namespace FmEditor.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => (DataContext as MainViewModel)?.Dispose();
        StartSnapshotHook();
    }

    /// <summary>
    /// Developer aid for automated UI checks. Only active when FMEDITOR_SNAPSHOT_DIR is set:
    /// creating "&lt;dir&gt;\snap.request" makes the window render itself to "&lt;dir&gt;\snap.png".
    /// (Normal screen capture can't see GPU-rendered WPF content reliably.)
    /// </summary>
    private void StartSnapshotHook()
    {
        var dir = Environment.GetEnvironmentVariable("FMEDITOR_SNAPSHOT_DIR");
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

        var request = Path.Combine(dir, "snap.request");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) =>
        {
            if (!File.Exists(request)) return;
            File.Delete(request);

            var content = (FrameworkElement)Content;
            var dpi = VisualTreeHelper.GetDpi(this);
            var bitmap = new RenderTargetBitmap(
                (int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bitmap.Render(content);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(dir, "snap.png"));
            encoder.Save(file);
        };
        timer.Start();
    }
}
