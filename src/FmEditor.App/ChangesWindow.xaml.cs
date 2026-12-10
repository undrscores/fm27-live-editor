using System.Windows;
using FmEditor.App.ViewModels;
using FmEditor.Game;

namespace FmEditor.App;

public partial class ChangesWindow : Window
{
    private readonly MainViewModel _model;

    public ChangesWindow(MainViewModel model)
    {
        InitializeComponent();
        _model = model;
    }

    public async void Reload()
    {
        try
        {
            Count.Text = "Reading…";
            var changes = await _model.ReadChangesAsync();
            List.ItemsSource = changes;
            Count.Text = changes.Count == 0 ? "Nothing has changed." : $"{changes.Count:N0} item(s) changed.";
        }
        catch (Exception ex)
        {
            Count.Text = $"Could not read the changes: {ex.Message}";
        }
    }

    private void RefreshList(object sender, RoutedEventArgs e) => Reload();

    private void RevertOne(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ItemChange change) return;
        _model.Revert([change]);
        Reload();
    }

    private void RevertAll(object sender, RoutedEventArgs e)
    {
        if (List.ItemsSource is not IReadOnlyList<ItemChange> { Count: > 0 } changes) return;
        if (MessageBox.Show(this, $"Put back all {changes.Count:N0} changed item(s)?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _model.Revert(changes);
        Reload();
    }
}
