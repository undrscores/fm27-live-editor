using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class QualityOfLifeTests
{
    [Theory]
    [InlineData("Aitana Bonmatí", "bonmati")]
    [InlineData("Martin Ødegaard", "odegaard")]
    [InlineData("Klara Bühl", "BUHL")]
    [InlineData("Łukasz", "lukasz")]
    public void Search_ignores_case_and_accents(string name, string typed) =>
        Assert.Contains(TextSearch.Fold(typed), TextSearch.Fold(name));

    [Fact]
    public void Settings_survive_a_save_and_load()
    {
        string folder = Path.Combine(Path.GetTempPath(), "fmeditor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new UserSettings { MyClub = "Hammarby", AutoAttach = false };
            settings.PlayerShortlist.Add(UserSettings.Key(7, "Sam Kerr"));
            settings.Sorting["Players"] = new SortChoice("CA", true);
            settings.Save(folder);

            var loaded = UserSettings.Load(folder);
            Assert.Equal("Hammarby", loaded.MyClub);
            Assert.False(loaded.AutoAttach);
            Assert.Contains("7|Sam Kerr", loaded.PlayerShortlist);
            Assert.Equal(new SortChoice("CA", true), loaded.Sorting["Players"]);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void A_damaged_settings_file_gives_defaults()
    {
        string folder = Directory.CreateTempSubdirectory("fmeditor-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "settings.json"), "{ not json");
            Assert.True(UserSettings.Load(folder).AutoAttach);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void The_change_list_shows_old_and_new_values_and_empties_after_revert()
    {
        var (_, player) = PlayerTests.Build();
        var store = new OriginalStore();
        store.Remember(player);
        int before = player.Attributes.Get("Finishing");
        Assert.Empty(store.Changes());

        player.Attributes.Set("Finishing", before + 3);

        var change = Assert.Single(store.Changes());
        Assert.Equal($"Finishing {before} → {before + 3}", Assert.Single(change.Lines));

        store.Revert(change.Address);
        Assert.Empty(store.Changes());
    }
}

public class ComparisonTests
{
    private static FieldValue Value(string name, int number) => new("Hidden", name, number.ToString(), number);

    [Fact]
    public void The_better_side_is_marked_and_low_is_better_for_bad_traits()
    {
        var rows = PlayerComparison.Build(
            [Value("Finishing", 15), Value("Dirtiness", 15), Value("Pace", 10)],
            [Value("Finishing", 10), Value("Dirtiness", 10), Value("Pace", 10)]);

        Assert.True(rows[0] is { LeftBetter: true, RightBetter: false });
        Assert.True(rows[1] is { LeftBetter: false, RightBetter: true });
        Assert.True(rows[2] is { LeftBetter: false, RightBetter: false, Differs: false });
    }

    [Fact]
    public void Wages_in_different_currencies_are_not_ranked()
    {
        var row = Assert.Single(PlayerComparison.Build(
            [new("Contract", "Weekly wage", "€900", 900)], [new("Contract", "Weekly wage", "kr5,000", 5000)]));
        Assert.False(row.LeftBetter || row.RightBetter);
    }
}
