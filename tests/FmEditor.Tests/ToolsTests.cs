using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class ToolsTests
{
    private static GameLayout Layout => GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);

    private static (WriteJournal Journal, Player Player, Action<long> Wait) Journaled()
    {
        var (memory, original) = PlayerTests.Build();
        long time = 0;
        var journal = new WriteJournal(memory, () => time);
        return (journal, new Player(journal, Layout, original.Address), ms => time += ms);
    }

    [Fact]
    public void Undo_takes_back_one_step_at_a_time()
    {
        var (journal, player, wait) = Journaled();
        int finishing = player.Attributes.Get("Finishing"), passing = player.Attributes.Get("Passing");

        player.Attributes.Set("Finishing", finishing + 1);
        player.Attributes.Set("Finishing", finishing + 2);   // same step: a slider still moving
        wait(2000);
        player.Attributes.Set("Passing", passing + 1);

        Assert.Equal((1, 0), journal.Undo());
        Assert.Equal(passing, player.Attributes.Get("Passing"));
        Assert.Equal(finishing + 2, player.Attributes.Get("Finishing"));

        Assert.Equal((2, 0), journal.Undo());
        Assert.Equal(finishing, player.Attributes.Get("Finishing"));
        Assert.Equal((0, 0), journal.Undo());
    }

    [Fact]
    public void Undo_does_not_write_to_a_player_who_has_gone()
    {
        var (journal, player, _) = Journaled();
        player.Attributes.Set("Finishing", 20);
        var id = BitConverter.GetBytes(player.PersonId + 1);
        Assert.True(journal.TryWriteBytes(player.Address + Layout.Player["personId"], id));

        Assert.Equal((0, 1), journal.Undo());
        Assert.Equal(20, player.Attributes.Get("Finishing"));
    }

    [Fact]
    public void Attribute_filters_use_the_values_shown_in_game()
    {
        var (_, player) = PlayerTests.Build();
        var bytes = player.Attributes.ReadAll();
        var layout = player.Attributes.Layout;
        int finishing = player.Attributes.Get("Finishing");

        Assert.True(AttributeFilter.Passes([new("Finishing", finishing)], bytes, layout));
        Assert.False(AttributeFilter.Passes([new("Finishing", finishing + 1)], bytes, layout));
        Assert.Equal(new AttributeFilter("Pace", 15), AttributeFilter.Parse(new AttributeFilter("Pace", 15).ToString()));
        Assert.Null(AttributeFilter.Parse("nonsense"));
    }

    [Fact]
    public void Pasting_copies_only_the_chosen_parts()
    {
        var (_, player) = PlayerTests.Build();
        var copy = PlayerClipboard.Copy(player);
        int finishing = player.Attributes.Get("Finishing");
        int keeper = player.Positions.Get("GK");
        player.Attributes.Set("Finishing", finishing + 3);
        player.Positions.Set("GK", 20);

        copy.Paste(player, CopyParts.Attributes);

        Assert.Equal(finishing, player.Attributes.Get("Finishing"));
        Assert.Equal(20, player.Positions.Get("GK"));
        copy.Paste(player, CopyParts.All);
        Assert.Equal(keeper, player.Positions.Get("GK"));
    }

    [Fact]
    public void The_squad_report_totals_wages_and_finds_expiring_contracts_and_cover()
    {
        var today = new DateOnly(2026, 3, 1);
        SquadPlayer[] squad =
        [
            new("A", 20, 150, 100, new(2026, 6, 30), [20, 1]),
            new("B", 30, 170, 200, new(2029, 6, 30), [18, 16]),
        ];

        var report = SquadReport.Build(squad, today, ["GK", "ST"]);

        Assert.Equal(300, report.WeeklyWageBase);
        Assert.Equal(25, report.AverageAge);
        Assert.Equal("A", Assert.Single(report.Expiring).Name);
        Assert.Equal(("B", 2), (report.Positions[0].Best!.Name, report.Positions[0].Cover));
        Assert.Equal(("B", 1), (report.Positions[1].Best!.Name, report.Positions[1].Cover));
    }
}
