using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one club: its overall balance (in the club's own currency).</summary>
public sealed partial class ClubEditorViewModel : ObservableObject
{
    private static readonly Dictionary<nint, int> Originals = new();

    /// <summary>Remembers a club's untouched balance (used by mass edit so Revert still goes back to the true original).</summary>
    public static void CaptureOriginal(ClubView club)
    {
        if (!Originals.ContainsKey(club.Address)) Originals[club.Address] = club.BaseBalance;
    }

    private readonly ClubView _club;
    private readonly Action<string> _status;
    private bool _refreshing;

    public string Name { get; }
    public string Details { get; }
    public string Symbol => _club.Currency.Symbol;

    public string Note =>
        $"Balance is in {_club.Currency.Name} ({_club.Currency.Symbol}). The game stores £{_club.BaseBalance:N0} and converts at " +
        $"×{_club.Currency.Rate:0.###}. A negative number is debt. FM keeps adding income and spending to it as days pass.";

    /// <summary>The balance as text so large numbers and a leading minus are easy to type.</summary>
    [ObservableProperty] private string _balance = "";

    public ClubEditorViewModel(ClubView club, Action<string> status)
    {
        _club = club;
        _status = status;
        Name = club.Name;
        Details = club.NationName;
        // Remember the balance the first time this club is opened, so Revert is exact.
        if (!Originals.ContainsKey(club.Address)) Originals[club.Address] = club.BaseBalance;
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            Balance = _club.Balance.ToString("N0", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(Note));
        }
        catch (Exception ex)
        {
            _status($"Could not read the balance: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    partial void OnBalanceChanged(string value)
    {
        if (_refreshing) return;
        // Accept "1,500,000", "-250000", "1.5m", "2k".
        if (TryParseMoney(value, out long amount))
        {
            try { _club.Balance = amount; }
            catch (Exception ex) { _status($"Could not write the balance: {ex.Message}"); }
        }
        else
        {
            _status($"\"{value}\" isn't an amount. Try 1500000, 1.5m or -250k.");
        }
        Refresh();
    }

    [RelayCommand] private void Add1M() => Add(1_000_000);
    [RelayCommand] private void Add10M() => Add(10_000_000);
    [RelayCommand] private void Add100M() => Add(100_000_000);

    private void Add(long amount)
    {
        _club.Balance += amount;
        Refresh();
        _status($"{Name}: added {Symbol}{amount:N0}, balance now {Symbol}{_club.Balance:N0}.");
    }

    [RelayCommand]
    private void ClearDebt()
    {
        if (_club.BaseBalance >= 0) { _status($"{Name} has no debt."); return; }
        _club.BaseBalance = 0;
        Refresh();
        _status($"{Name}: debt cleared, balance is {Symbol}0.");
    }

    [RelayCommand]
    private void Revert()
    {
        if (Originals.TryGetValue(_club.Address, out int saved)) _club.BaseBalance = saved;
        Refresh();
        _status($"{Name}: balance put back to what it was when first opened.");
    }

    /// <summary>Parses "1,500,000", "-250000", "1.5m", "2k", "£3m"; ignores the currency symbol.</summary>
    internal static bool TryParseMoney(string text, out long amount)
    {
        amount = 0;
        string t = new(text.Where(c => !char.IsWhiteSpace(c) && c != ',' && c != '£' && c != '€' && c != '$').ToArray());
        if (t.Length == 0) return false;
        long multiplier = 1;
        char last = char.ToLowerInvariant(t[^1]);
        if (last is 'k' or 'm' or 'b')
        {
            multiplier = last switch { 'k' => 1_000, 'm' => 1_000_000, _ => 1_000_000_000 };
            t = t[..^1];
        }
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
        double result = Math.Round(number * multiplier);
        if (Math.Abs(result) > 9e15) return false;
        amount = (long)result;
        return true;
    }
}
