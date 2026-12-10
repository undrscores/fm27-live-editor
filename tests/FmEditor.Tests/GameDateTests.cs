using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class GameDateTests
{
    [Fact]
    public void Uses_the_newest_signing_date_but_ignores_a_couple_of_outliers()
    {
        DateOnly?[] dates = [new(2026, 7, 1), null, new(2090, 1, 1), new(2027, 3, 4), new(2027, 3, 5), new(2080, 1, 1)];
        Assert.Equal(new DateOnly(2027, 3, 5), GameDate.Estimate(dates));
    }

    [Fact]
    public void Has_no_estimate_without_any_dates() => Assert.Null(GameDate.Estimate([null, null]));
}

public class GameBuildTests
{
    [Fact]
    public void Reads_the_version_from_the_store_package_name() => Assert.Equal("0.9.2667.0",
        GameSession.BuildFromPackage("SportsInteractive.FootballManager27_0.9.2667.0_x64__5w3tn6tb6stnm"));

    [Fact]
    public void An_unpackaged_game_has_no_version() => Assert.Null(GameSession.BuildFromPackage(null));
}
