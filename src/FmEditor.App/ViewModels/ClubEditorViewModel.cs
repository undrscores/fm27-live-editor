using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one club: its overall balance and transfer and wage budgets.</summary>
public sealed partial class ClubEditorViewModel : ObservableObject
{
    private readonly ClubView _club;
    private readonly Action<string> _status;
    private readonly OriginalStore _originals;
    private bool _refreshing;

    public string Name { get; }
    public string Details { get; }
    public string Symbol => _club.Currency.Symbol;

    public string Note =>
        $"Balance is in {_club.Currency.Name} ({_club.Currency.Symbol}). The game stores £{_club.BaseBalance:N0} and converts at " +
        $"×{_club.Currency.Rate:0.###}. A negative number is debt. FM keeps adding income and spending to it as days pass.";

    /// <summary>The balance as text so large numbers and a leading minus are easy to type.</summary>
    [ObservableProperty] private string _balance = "";

    public IReadOnlyList<NumberFieldViewModel> Numbers { get; }
    public IReadOnlyList<NumberFieldViewModel> Facilities { get; }

    [ObservableProperty] private string _transferBudget = "";
    [ObservableProperty] private string _wageBudget = "";

    public string WageNote =>
        $"Wages now: {Symbol}{_club.WageSpend:N0} a week, leaving {Symbol}{_club.WageBudget - _club.WageSpend:N0} spare. " +
        "FM's Finances overview shows the spare amount; Adjust Budgets shows the whole budget.";

    public ClubEditorViewModel(ClubView club, OriginalStore originals, Action<string> status)
    {
        _club = club;
        _status = status;
        Name = club.Name;
        Details = club.NationName;
        _originals = originals;
        Numbers = [new(club.Reputation, status, "0-10000. FM shows it as stars and a prestige word")];
        Facilities = club.Facilities.Select(f => new NumberFieldViewModel(f, status, "1-20. 1 shows as Poor, 20 as State of the art / Exceptional")).ToList();
        originals.Remember(club);
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            Balance = _club.Balance.ToString("N0", CultureInfo.InvariantCulture);
            TransferBudget = _club.TransferBudget.ToString("N0", CultureInfo.InvariantCulture);
            WageBudget = _club.WageBudget.ToString("N0", CultureInfo.InvariantCulture);
            foreach (var n in Numbers) n.Refresh();
            foreach (var f in Facilities) f.Refresh();
            OnPropertyChanged(nameof(Note));
            OnPropertyChanged(nameof(WageNote));
        }
        catch (Exception ex)
        {
            _status($"Could not read the finances: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    partial void OnBalanceChanged(string value) => Write(value, v => _club.Balance = v);
    partial void OnTransferBudgetChanged(string value) => Write(value, v => _club.TransferBudget = v);
    partial void OnWageBudgetChanged(string value) => Write(value, v => _club.WageBudget = v);

    private void Write(string value, Action<long> set)
    {
        if (_refreshing) return;
        // Accept "1,500,000", "-250000", "1.5m", "2k".
        if (TryParseMoney(value, out long amount))
        {
            try { set(amount); }
            catch (Exception ex) { _status($"Could not write the amount: {ex.Message}"); }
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

    private void Add(long amount) => Try(() => _club.Balance += amount,
        () => $"{Name}: added {Symbol}{amount:N0}, balance now {Symbol}{_club.Balance:N0}.");

    [RelayCommand]
    private void ClearDebt()
    {
        if (_club.BaseBalance >= 0) { _status($"{Name} has no debt."); return; }
        Try(() => _club.BaseBalance = 0, () => $"{Name}: debt cleared, balance is {Symbol}0.");
    }

    [RelayCommand]
    private void Revert() => Try(() => _originals.Revert(_club.Address),
        () => $"{Name}: finances put back to what they were when first opened.");

    private void Try(Action action, Func<string> done)
    {
        try
        {
            action();
            Refresh();
            _status(done());
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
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
