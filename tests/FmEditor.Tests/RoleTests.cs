using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class RoleTests
{
    private static GameLayout Layout => GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
    private static IReadOnlyList<CompiledRole> Roles => RoleCatalog.Compile(Layout);

    private static byte[] Attributes(byte value) => Enumerable.Repeat(value, 54).ToArray();
    private static byte[] Positions(string position, byte rating)
    {
        var bytes = Enumerable.Repeat((byte)1, 15).ToArray();
        bytes[Layout.Positions.Fields[position]] = rating;
        return bytes;
    }

    [Fact]
    public void Every_role_resolves_against_the_layout()
    {
        // Compile throws on a mistyped attribute or position name, so this guards the whole catalogue.
        var roles = Roles;
        Assert.Equal(RoleCatalog.Roles.Count, roles.Count);
        Assert.True(roles.Count >= 30);
        Assert.Equal(roles.Count, roles.Select(r => r.Name).Distinct().Count());
    }

    [Fact]
    public void Role_ratings_run_from_5_to_100_percent_on_the_1_to_20_scale()
    {
        foreach (var role in Roles)
        {
            Assert.Equal(100.0, role.Rate(Attributes(100)), 6);   // all 20s
            Assert.Equal(5.0, role.Rate(Attributes(5)), 6);       // all 1s
        }
    }

    [Fact]
    public void Raising_a_key_attribute_raises_the_rating_more_than_a_preferable_one()
    {
        var poacher = Roles.First(r => r.Name == "Poacher");
        var low = Attributes(50);
        double baseline = poacher.Rate(low);

        var key = (byte[])low.Clone();
        key[Layout.Attributes.Fields["Finishing"]] = 100;            // a key attribute of a Poacher
        var preferable = (byte[])low.Clone();
        preferable[Layout.Attributes.Fields["Heading"]] = 100;       // only preferable

        Assert.True(poacher.Rate(key) > poacher.Rate(preferable));
        Assert.True(poacher.Rate(preferable) > baseline);
    }

    [Fact]
    public void A_striker_profile_rates_forward_roles_above_goalkeeper_roles()
    {
        var attributes = Attributes(25);
        foreach (var n in new[] { "Finishing", "OffTheBall", "Anticipation", "Composure", "Concentration", "Acceleration", "Pace" })
            attributes[Layout.Attributes.Fields[n]] = 90;
        var roles = Roles;

        double poacher = roles.First(r => r.Name == "Poacher").Rate(attributes);
        double keeper = roles.First(r => r.Name == "Goalkeeper").Rate(attributes);
        Assert.True(poacher > keeper + 20, $"poacher {poacher:F1} vs goalkeeper {keeper:F1}");
    }

    [Fact]
    public void Fit_is_the_best_position_rating_among_the_roles_positions()
    {
        var poacher = Roles.First(r => r.Name == "Poacher");               // ST
        var wingBack = Roles.First(r => r.Name == "Wing-Back");            // WBL WBR DL DR
        Assert.Equal(20, poacher.Fit(Positions("ST", 20)));
        Assert.Equal(1, poacher.Fit(Positions("GK", 20)));
        Assert.Equal(15, wingBack.Fit(Positions("DR", 15)));
    }

    [Fact]
    public void Best_role_only_considers_positions_the_player_can_play()
    {
        var attributes = Attributes(60);
        var roles = Roles;

        // Identical attributes: a striker gets a forward role, a goalkeeper gets a goalkeeper role.
        var (strikerRole, _) = RoleCatalog.Best(roles, attributes, Positions("ST", 20));
        var (keeperRole, _) = RoleCatalog.Best(roles, attributes, Positions("GK", 20));
        Assert.Contains("ST", strikerRole.Positions);
        Assert.Contains("GK", keeperRole.Positions);
    }

    [Fact]
    public void A_player_who_can_play_nothing_still_gets_the_role_closest_to_their_best_position()
    {
        var (role, _) = RoleCatalog.Best(Roles, Attributes(60), Positions("DC", 8));
        Assert.Contains("DC", role.Positions);
    }
}
