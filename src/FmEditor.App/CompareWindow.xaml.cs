using System.Windows;
using FmEditor.Game;

namespace FmEditor.App;

public partial class CompareWindow : Window
{
    private readonly IReadOnlyList<CompareRow> _rows;

    public CompareWindow(string left, string right, IReadOnlyList<CompareRow> rows)
    {
        InitializeComponent();
        _rows = rows;
        LeftColumn.Header = left;
        RightColumn.Header = right;
        Title = $"{left} vs {right}";
        List.ItemsSource = rows;
    }

    private void Filter(object sender, RoutedEventArgs e) =>
        List.ItemsSource = Differences.IsChecked == true ? _rows.Where(r => r.Differs).ToList() : _rows;
}
