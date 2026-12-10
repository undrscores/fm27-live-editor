using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FmEditor.App.ViewModels;
using FmEditor.Game;

namespace FmEditor.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private ChangesWindow? _changes;

    public MainWindow()
    {
        InitializeComponent();
        _model = (MainViewModel)DataContext;

        RestoreWindow();
        KeepSorting(PlayerList, "Players");
        KeepSorting(StaffList, "Staff");
        KeepSorting(ClubList, "Clubs");
        Closing += (_, _) => RememberWindow();
        Closed += (_, _) => _model.Dispose();
        WatchGame();
        SetUpTools();
        StartSnapshotHook();
    }

    private void WatchGame()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += async (_, _) => await _model.WatchGameAsync();
        Loaded += async (_, _) => { timer.Start(); await _model.WatchGameAsync(); };
        Closed += (_, _) => timer.Stop();
    }

    private void RestoreWindow()
    {
        var s = _model.Settings;
        if (s.WindowWidth >= MinWidth && s.WindowHeight >= MinHeight)
        {
            Width = Math.Min(s.WindowWidth, SystemParameters.VirtualScreenWidth);
            Height = Math.Min(s.WindowHeight, SystemParameters.VirtualScreenHeight);
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void RememberWindow()
    {
        var s = _model.Settings;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) (s.WindowWidth, s.WindowHeight) = (ActualWidth, ActualHeight);
        _model.SaveSettings();
    }

    /// <summary>A DataGrid forgets its sort whenever the list is replaced (every filter change), so re-apply it.</summary>
    private void KeepSorting(DataGrid grid, string list)
    {
        grid.Sorting += (_, e) =>
        {
            bool descending = e.Column.SortDirection == ListSortDirection.Ascending;
            _model.Settings.Sorting[list] = new SortChoice(e.Column.SortMemberPath, descending);
        };

        void Apply()
        {
            var column = _model.Settings.Sorting.TryGetValue(list, out var sort)
                ? grid.Columns.FirstOrDefault(c => c.SortMemberPath == sort.Column)
                : null;

            grid.Items.SortDescriptions.Clear();
            foreach (var c in grid.Columns) c.SortDirection = null;
            if (column is null) return;

            var direction = sort!.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            grid.Items.SortDescriptions.Add(new SortDescription(sort.Column, direction));
            column.SortDirection = direction;
        }

        DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))
            .AddValueChanged(grid, (_, _) => Apply());
        Loaded += (_, _) => Apply();
    }

    private void ShowChanges(object sender, RoutedEventArgs e)
    {
        if (_changes is null)
        {
            _changes = new ChangesWindow(_model) { Owner = this };
            _changes.Closed += (_, _) => _changes = null;
            _changes.Show();
        }
        _changes.Activate();
        _changes.Reload();
    }

    private void ShowComparison(object sender, RoutedEventArgs e)
    {
        if (_model.BuildComparison() is { } c) new CompareWindow(c.Left, c.Right, c.Rows) { Owner = this }.Show();
    }

    /// <summary>
    /// Developer aid for automated UI checks. Only active when FMEDITOR_SNAPSHOT_DIR is set:
    /// creating "&lt;dir&gt;\snap.request" makes the newest window render itself to "&lt;dir&gt;\snap.png".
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

            var window = Application.Current.Windows.OfType<Window>().Last(w => w.IsVisible);
            var content = (FrameworkElement)window.Content;
            var dpi = VisualTreeHelper.GetDpi(window);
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
