using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FmEditor.App.ViewModels;
using FmEditor.Game;

namespace FmEditor.App;

/// <summary>Keyboard shortcuts, row menus, multiple selection, the divider and column choice.</summary>
public partial class MainWindow
{
    private const double EditorMinimum = 380;

    private void SetUpTools()
    {
        PreviewKeyDown += OnShortcut;

        PlayerList.SelectionChanged += (_, _) => _model.SetSelection(PlayerList.SelectedItems.OfType<PlayerRow>().ToList());
        StaffList.SelectionChanged += (_, _) => _model.SetSelection(StaffList.SelectedItems.OfType<StaffRow>().ToList());
        AddRowMenu(PlayerList);
        AddRowMenu(StaffList);

        RememberColumns(PlayerList, "Players");
        RememberColumns(StaffList, "Staff");
        RememberColumns(ClubList, "Clubs");
        RememberDivider();
    }

    // ---- Keyboard -------------------------------------------------------------------------------

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        if (control && e.Key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        // A text box that still has typing to take back keeps its own Ctrl+Z.
        else if (control && e.Key == Key.Z && e.OriginalSource is not TextBox { CanUndo: true })
            _model.UndoLastEdit();
        else if (e.Key == Key.F5)
            _model.RefreshEditor();
        else if (e.Key == Key.Escape && e.OriginalSource is not (ComboBox or ComboBoxItem))
            _model.ClearFiltersCommand.Execute(null);
        else
            return;
        e.Handled = true;
    }

    // ---- Right-click menu -----------------------------------------------------------------------

    private void AddRowMenu(DataGrid grid)
    {
        grid.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (Ancestor<DataGridRow>(e.OriginalSource) is not { } row) return;
            // Right-clicking outside the highlighted rows selects that row; inside them, keep them all.
            if (!row.IsSelected)
            {
                grid.SelectedItems.Clear();
                grid.SelectedItem = row.Item;
            }
        };
        // One menu per list, refilled each time: swapping in a new one while it opens is unreliable.
        var menu = new ContextMenu();
        grid.ContextMenuOpening += (_, e) =>
        {
            if (Ancestor<DataGridRow>(e.OriginalSource) is null) { e.Handled = true; return; }
            FillRowMenu(menu, grid);
        };
        grid.ContextMenu = menu;
    }

    private void FillRowMenu(ContextMenu menu, DataGrid grid)
    {
        menu.Items.Clear();
        void Add(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        int count = grid.SelectedItems.Count;
        string name = grid.SelectedItem switch { PlayerRow p => p.Name, StaffRow s => s.Name, _ => "" };
        bool players = grid == PlayerList;

        Add(count > 1 ? $"Shortlist / unshortlist {count:N0} rows" : "Shortlist / unshortlist", () => _model.ToggleShortlistCommand.Execute(null));
        Add("Set as my club", () => _model.SetAsMyClubCommand.Execute(null));
        Add("Copy name", () => TryCopyText(name));
        if (players)
        {
            menu.Items.Add(new Separator());
            Add("Pick for compare", () => _model.PickForCompareCommand.Execute(null));
            Add(_model.CompareLabel, () => ShowComparison(this, new RoutedEventArgs()), _model.CanCompare);
            menu.Items.Add(new Separator());
            Add("Copy attributes, positions and personality", _model.CopyPlayer, count == 1);
            if (_model.CopiedFrom is { } from)
            {
                string onto = count > 1 ? $" onto {count:N0} players" : "";
                Add($"Paste everything from {from}{onto}", () => _model.PasteOntoSelection(CopyParts.All));
                Add($"Paste only attributes{onto}", () => _model.PasteOntoSelection(CopyParts.Attributes));
                Add($"Paste only positions{onto}", () => _model.PasteOntoSelection(CopyParts.Positions));
                Add($"Paste only personality{onto}", () => _model.PasteOntoSelection(CopyParts.Personality));
            }
        }
        menu.Items.Add(new Separator());
        Add("Show changes…", () => ShowChanges(this, new RoutedEventArgs()));
    }

    private void TryCopyText(string text)
    {
        try { Clipboard.SetText(text); }
        catch (Exception ex) { _model.Status = $"Could not copy: {ex.Message}"; }
    }

    private static T? Ancestor<T>(object source) where T : DependencyObject
    {
        var node = source as DependencyObject;
        while (node is not null and not T)
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        return node as T;
    }

    // ---- Columns and divider --------------------------------------------------------------------

    private void RememberColumns(DataGrid grid, string list)
    {
        foreach (var column in grid.Columns)
            if (_model.Settings.HiddenColumns.Contains($"{list}:{column.Header}"))
                column.Visibility = Visibility.Collapsed;
    }

    private void ChooseColumns(object sender, RoutedEventArgs e)
    {
        var (grid, list) = _model.Mode switch
        {
            ViewMode.Staff => (StaffList, "Staff"),
            ViewMode.Clubs => (ClubList, "Clubs"),
            _ => (PlayerList, "Players"),
        };

        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        foreach (var column in grid.Columns.Where(c => c.Header is string h && h.Length > 0 && h is not ("Name" or "Club" or "★") || c.Header is "Club" && list != "Clubs"))
        {
            var item = new MenuItem
            {
                Header = column.Header, IsCheckable = true, StaysOpenOnClick = true,
                IsChecked = column.Visibility == Visibility.Visible,
            };
            item.Click += (_, _) =>
            {
                column.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
                string key = $"{list}:{column.Header}";
                if (item.IsChecked) _model.Settings.HiddenColumns.Remove(key);
                else _model.Settings.HiddenColumns.Add(key);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void RememberDivider()
    {
        double wanted = _model.Settings.ListWidth > 0 ? _model.Settings.ListWidth : ListColumn.Width.Value;

        // Keep room for the editor when the window is narrower than last time.
        void Fit()
        {
            double room = MainGrid.ActualWidth - 12 - EditorMinimum;
            if (room > ListColumn.MinWidth) ListColumn.Width = new GridLength(Math.Min(wanted, room));
        }

        MainGrid.SizeChanged += (_, _) => Fit();
        Divider.DragCompleted += (_, _) => _model.Settings.ListWidth = wanted = ListColumn.ActualWidth;
    }

    private void ShowSquad(object sender, RoutedEventArgs e)
    {
        if (_model.BuildSquad() is { } s) new SquadWindow(s.Title, s.Report, s.Symbol, s.Rate) { Owner = this }.Show();
    }
}
