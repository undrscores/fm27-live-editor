using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The contract panel in both editors: weekly wage (in the club's currency) and expiry date.</summary>
public sealed partial class ContractViewModel : ObservableObject
{
    private static readonly string[] DateFormats = ["d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd"];
    private static readonly Dictionary<nint, (ushort Wage, ushort Day, ushort Year)> Originals = new();

    /// <summary>Remembers a contract's untouched values (used by mass edit so Revert still goes back to the true original).</summary>
    public static void CaptureOriginal(ContractView? contract)
    {
        if (contract is not null && !Originals.ContainsKey(contract.Address)) Originals[contract.Address] = contract.Snapshot();
    }

    private readonly ContractView _contract;
    private readonly Action<string> _status;
    private bool _refreshing;

    public string Symbol => _contract.CurrencySymbol;

    public string Note =>
        $"Wage is per week in {_contract.CurrencyName} ({_contract.CurrencySymbol}); the game stores £{_contract.BaseWage:N0} " +
        $"and FM rounds the wage it displays (233 shows as 230), " +
        $"converting at ×{_contract.Rate:0.###}. Dates are dd/mm/yyyy.";

    [ObservableProperty] private int _wage;
    [ObservableProperty] private string _expiry = "";

    private ContractViewModel(ContractView contract, Action<string> status)
    {
        _contract = contract;
        _status = status;
        // Remember the untouched values the first time this contract is opened, so Revert is exact.
        if (!Originals.ContainsKey(contract.Address)) Originals[contract.Address] = contract.Snapshot();
        Refresh();
    }

    /// <summary>Returns null (so the panel stays hidden) when the person has no standard contract.</summary>
    public static ContractViewModel? TryCreate(ContractView? contract, Action<string> status) =>
        contract is null ? null : new ContractViewModel(contract, status);

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            Wage = _contract.Wage;
            Expiry = _contract.Expiry?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
            OnPropertyChanged(nameof(Note));
        }
        catch (Exception ex)
        {
            _status($"Could not read the contract: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    partial void OnWageChanged(int value)
    {
        if (_refreshing) return;
        try
        {
            _contract.Wage = value;
            Refresh(); // show what was actually stored (clamped, rounded)
        }
        catch (Exception ex)
        {
            _status($"Could not write the wage: {ex.Message}");
        }
    }

    partial void OnExpiryChanged(string value)
    {
        if (_refreshing) return;
        if (DateOnly.TryParseExact(value.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.Year is >= 1950 and <= 2100)
        {
            try { _contract.SetExpiry(date); }
            catch (Exception ex) { _status($"Could not write the expiry date: {ex.Message}"); }
        }
        else
        {
            _status($"\"{value}\" isn't a date. Use dd/mm/yyyy, e.g. 30/06/2030.");
        }
        Refresh();
    }

    [RelayCommand]
    private void ExtendYear()
    {
        if (_contract.Expiry is not { } expiry) { _status("This contract has no expiry date to extend."); return; }
        _contract.SetExpiry(expiry.AddYears(1));
        Refresh();
        _status($"Contract extended by a year, now expires {_contract.Expiry:dd/MM/yyyy}.");
    }

    [RelayCommand]
    private void DoubleWage()
    {
        _contract.Wage = Math.Max(1, _contract.Wage) * 2;
        Refresh();
        _status($"Wage doubled to {Symbol}{Wage:N0} per week.");
    }

    public void Revert()
    {
        if (Originals.TryGetValue(_contract.Address, out var saved)) _contract.Restore(saved);
        Refresh();
    }
}
