using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class SafetyTests
{
    [Fact]
    public void A_write_goes_through_while_the_object_is_unchanged()
    {
        var (_, player) = PlayerTests.Build();
        player.Attributes.Set("Finishing", 18);
        Assert.Equal(18, player.Attributes.Get("Finishing"));
    }

    [Fact]
    public void A_write_is_refused_once_another_player_occupies_the_address()
    {
        var layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        var (memory, player) = PlayerTests.Build();
        int finishing = player.Attributes.Get("Finishing");

        // Another save is loaded: the same address now holds somebody with a different ID.
        var id = BitConverter.GetBytes(player.PersonId + 1);
        Assert.True(memory.TryWriteBytes(player.Address + layout.Player["personId"], id));

        Assert.Throws<StaleObjectException>(() => player.Attributes.Set("Finishing", 20));
        Assert.Throws<StaleObjectException>(() => player.PotentialAbility.Set(200));
        Assert.Throws<StaleObjectException>(() => player.Attributes.WriteAll(player.Attributes.ReadAll()));
        Assert.Equal(finishing, player.Attributes.Get("Finishing"));
    }

    [Fact]
    public void Revert_restores_the_first_snapshot_including_out_of_range_numbers()
    {
        var (_, player) = PlayerTests.Build();
        var store = new OriginalStore();
        int potential = player.PotentialAbility.Get();   // 0 in the fixture, below the field's minimum of 1

        store.Remember(player.Address, () => MassFields.Snapshot(player));
        player.PotentialAbility.Set(150);
        store.Remember(player.Address, () => MassFields.Snapshot(player));   // must not replace the original
        store.Revert(player.Address);

        Assert.Equal(potential, player.PotentialAbility.Get());
    }

    [Fact]
    public void A_cleared_store_reverts_nothing()
    {
        var (_, player) = PlayerTests.Build();
        var store = new OriginalStore();
        store.Remember(player.Address, () => MassFields.Snapshot(player));
        player.PotentialAbility.Set(150);

        store.Clear();
        store.Revert(player.Address);

        Assert.Equal(150, player.PotentialAbility.Get());
    }
}
