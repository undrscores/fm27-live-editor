using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>One current injury in the player editor, with its Heal button.</summary>
public sealed partial class InjuryViewModel : ObservableObject
{
    private readonly InjuryView _injury;
    private readonly string _player;
    private readonly Action<string> _status;

    public InjuryViewModel(InjuryView injury, string player, Action<string> status)
    {
        _injury = injury;
        _player = player;
        _status = status;
    }

    public string Text =>
        $"{_injury.Name}{(_injury.Since is { } since ? $", since {since:d MMM yyyy}" : "")}, about {_injury.Days} days";

    [RelayCommand]
    private void Heal()
    {
        try
        {
            _injury.Heal();
            OnPropertyChanged(nameof(Text));
            _status($"{_player}: {_injury.Name} cut to a few days. Press Continue in FM to clear it.");
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }
}
