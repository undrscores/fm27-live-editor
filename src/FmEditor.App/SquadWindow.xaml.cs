using System.Windows;
using FmEditor.Game;

namespace FmEditor.App;

public partial class SquadWindow : Window
{
    public SquadWindow(string club, SquadReport report, string symbol, double rate)
    {
        InitializeComponent();
        string Money(long pounds) => $"{symbol}{Math.Round(pounds * rate):N0}";

        Title = $"Squad overview: {club}";
        ClubName.Text = club;
        Totals.Text = $"{report.Players:N0} players  ·  wage bill {Money(report.WeeklyWageBase)} per week  ·  " +
                      $"average age {report.AverageAge:N1}  ·  average CA {report.AverageAbility:N0}";
        Positions.ItemsSource = report.Positions.Select(p => new
        {
            p.Position,
            Player = p.Best?.Name ?? "Nobody",
            Ability = p.Best?.CurrentAbility,
            p.Cover,
        }).ToList();
        ExpiringTitle.Text = report.Expiring.Count == 0
            ? "No contracts run out within a year."
            : $"Contracts running out within a year ({report.Expiring.Count:N0})";
        Expiring.ItemsSource = report.Expiring.Select(p => new
        {
            p.Name,
            p.Age,
            Ability = p.CurrentAbility,
            Wage = Money(p.WageBase),
            Expires = p.Expires?.ToString("dd/MM/yyyy"),
        }).ToList();
    }
}
