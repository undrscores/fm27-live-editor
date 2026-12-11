using FmEditor.Game;
using FmEditor.Memory;
using Xunit;

namespace FmEditor.Tests;

/// <summary>
/// PEC Zwolle (women's team) as captured from FM27 0.9.2562.0: the game stored -£5,452 and FM showed (€6,347):
/// the balance lives in the club's CLUB_FINANCE header and is converted with the Euro rate (about 1.1641).
/// </summary>
public class ClubTests
{
    private const long ClubAt = 0x1000, FinanceAt = 0x2000, NationAt = 0x3000, CurrencyAt = 0x4000, TextAt = 0x5000;

    private static ClubView Build(out FakeMemory mem, out GameLayout layout)
    {
        layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        mem = new FakeMemory();
        mem.Map((nint)ClubAt, 0x170);
        mem.Map((nint)FinanceAt, 0x900);
        mem.Map((nint)NationAt, 0x200);
        mem.Map((nint)CurrencyAt, 0x100);

        mem.Write((nint)(FinanceAt + layout.ClubFinance["balance"]), -5452);
        mem.WritePointer((nint)(ClubAt + layout.Club["finance"]), (nint)FinanceAt);
        mem.WritePointer((nint)(ClubAt + layout.Club["name"]), (nint)TextAt);
        mem.WriteLengthPrefixed((nint)TextAt, "PEC Zwolle");

        mem.WritePointer((nint)(ClubAt + layout.Club["nation"]), (nint)NationAt);
        mem.WritePointer((nint)(NationAt + layout.Nation["name"]), (nint)(TextAt + 0x100));
        mem.WriteLengthPrefixed((nint)(TextAt + 0x100), "The Netherlands");
        mem.WritePointer((nint)(NationAt + layout.Nation["currency"]), (nint)CurrencyAt);

        mem.WritePointer((nint)(CurrencyAt + layout.Currency["symbol"]), (nint)(TextAt + 0x200));
        mem.WritePointer((nint)(CurrencyAt + layout.Currency["name"]), (nint)(TextAt + 0x300));
        mem.WriteLengthPrefixed((nint)(TextAt + 0x200), "€");
        mem.WriteLengthPrefixed((nint)(TextAt + 0x300), "Euro");
        mem.Write((nint)(CurrencyAt + layout.Currency["rate"]), 1.1641f);

        return new ClubView(mem, layout, (nint)ClubAt, (nint)FinanceAt);
    }

    [Fact]
    public void Reads_what_fm_showed()
    {
        var club = Build(out _, out _);
        Assert.Equal("PEC Zwolle", club.Name);
        Assert.Equal("The Netherlands", club.NationName);
        Assert.Equal("€", club.Currency.Symbol);
        Assert.Equal(-5452, club.BaseBalance);
        Assert.Equal(-6347, club.Balance);
    }

    [Fact]
    public void Setting_the_balance_converts_back_to_the_base_currency()
    {
        var club = Build(out _, out _);
        club.Balance = 1_000_000;
        Assert.InRange(club.BaseBalance, 859_000, 859_100);
        Assert.InRange(club.Balance, 999_990, 1_000_010);
    }

    [Fact]
    public void Budgets_use_the_club_currency_and_never_go_negative()
    {
        var club = Build(out var mem, out var layout);
        // Jitex BK's stored figures: FM showed a €2,270 transfer budget and €70 a week of wage budget spare.
        mem.Write((nint)(FinanceAt + layout.ClubFinance["transferBudget"]), 1950);
        mem.Write((nint)(FinanceAt + layout.ClubFinance["wageBudget"]), 2249);
        mem.Write((nint)(FinanceAt + layout.ClubFinance["wageSpend"]), 2189);

        Assert.Equal(2270, club.TransferBudget);
        Assert.Equal(70, club.WageBudget - club.WageSpend);

        club.TransferBudget = 10_000;
        club.WageBudget = -1;
        Assert.Equal(8590, club.BaseTransferBudget);
        Assert.Equal(0, club.BaseWageBudget);
    }

    [Fact]
    public void Snapshot_restores_balance_and_budgets()
    {
        var club = Build(out _, out _);
        club.BaseTransferBudget = 100;
        club.BaseWageBudget = 200;
        var restore = MassFields.Snapshot(club);

        (club.BaseBalance, club.BaseTransferBudget, club.BaseWageBudget) = (1, 2, 3);
        restore();

        Assert.Equal((-5452, 100, 200), (club.BaseBalance, club.BaseTransferBudget, club.BaseWageBudget));
    }

    [Fact]
    public void Huge_amounts_are_clamped_instead_of_wrapping_around()
    {
        var club = Build(out _, out _);
        club.Balance = long.MaxValue / 4;
        Assert.Equal(int.MaxValue, club.BaseBalance);
        club.Balance = long.MinValue / 4;
        Assert.True(club.BaseBalance < 0);
    }

    [Fact]
    public void Club_index_lists_the_club_with_its_balance_and_currency()
    {
        Build(out var mem, out var layout);
        var rows = ClubIndex.Build(mem, layout, [(nint)ClubAt]);
        var row = Assert.Single(rows);
        Assert.Equal("PEC Zwolle", row.Name);
        Assert.Equal("The Netherlands", row.Nation);
        Assert.Equal(-5452, row.BaseBalance);
        Assert.Equal(-6347, row.Balance);
    }
}
