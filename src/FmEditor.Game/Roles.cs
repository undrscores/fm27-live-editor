namespace FmEditor.Game;

/// <summary>
/// A tactical role: where it is played and which attributes matter for it. Key attributes count three times as much
/// as preferable ones. These lists follow the community's understanding of FM roles; they are not FM's internal numbers,
/// so ratings are an estimate for ranking and searching, not a copy of the game's own stars.
/// </summary>
public sealed record RoleDefinition(string Name, string[] Positions, string[] Key, string[] Preferable);

/// <summary>A role with its attribute and position names resolved to indexes for fast scoring.</summary>
public sealed class CompiledRole
{
    public const int KeyWeight = 3;

    private readonly int[] _key, _preferable, _positions;
    private readonly double _maximum;

    public string Name { get; }
    public IReadOnlyList<string> Positions { get; }

    public CompiledRole(RoleDefinition role, GameLayout layout)
    {
        Name = role.Name;
        Positions = role.Positions;
        _key = role.Key.Select(n => layout.Attributes.Fields[n]).ToArray();
        _preferable = role.Preferable.Select(n => layout.Attributes.Fields[n]).ToArray();
        _positions = role.Positions.Select(n => layout.Positions.Fields[n]).ToArray();
        _maximum = 20.0 * (KeyWeight * _key.Length + _preferable.Length);
    }

    /// <summary>0–100: the weighted average of the role's attributes as a share of the maximum (all 20s).</summary>
    public double Rate(ReadOnlySpan<byte> attributes)
    {
        double sum = 0;
        foreach (int i in _key) sum += KeyWeight * (attributes[i] / 5.0);
        foreach (int i in _preferable) sum += attributes[i] / 5.0;
        return 100.0 * sum / _maximum;
    }

    /// <summary>How well the player can play the role's position(s): the best position rating (1–20).</summary>
    public int Fit(ReadOnlySpan<byte> positions)
    {
        int best = 0;
        foreach (int i in _positions) best = Math.Max(best, positions[i]);
        return best;
    }
}

public static class RoleCatalog
{
    /// <summary>Position rating (1–20) from which a player counts as able to play a role.</summary>
    public const int MinimumFit = 12;

    private static RoleDefinition R(string name, string positions, string key, string preferable) =>
        new(name, positions.Split(' '), key.Split(' '), preferable.Split(' '));

    public static readonly IReadOnlyList<RoleDefinition> Roles =
    [
        // Goalkeepers
        R("Goalkeeper", "GK", "Handling Reflexes AerialReach CommandOfArea Communication Agility Concentration Positioning Anticipation", "OneOnOnes Throwing Kicking Decisions Composure"),
        R("Sweeper Keeper", "GK", "Handling Reflexes RushingOut Kicking Throwing Passing Anticipation Decisions Agility Positioning CommandOfArea", "FirstTouch Composure Communication OneOnOnes Concentration Vision Eccentricity"),

        // Defenders
        R("Central Defender", "DC", "Heading Marking Tackling Anticipation Positioning JumpingReach Strength Concentration", "Bravery Decisions Pace Composure Aggression"),
        R("Ball-Playing Defender", "DC", "Heading Marking Tackling Passing Composure Decisions Anticipation Positioning JumpingReach Strength", "FirstTouch Technique Vision Concentration Pace"),
        R("No-Nonsense Centre-Back", "DC", "Heading Marking Tackling Positioning JumpingReach Strength Bravery Aggression", "Anticipation Concentration Decisions Pace"),
        R("Full-Back", "DL DR WBL WBR", "Marking Tackling Positioning Pace Acceleration Stamina WorkRate Teamwork", "Crossing Dribbling Passing Anticipation Concentration Decisions Agility Balance"),
        R("Wing-Back", "WBL WBR DL DR", "Crossing Dribbling Tackling Acceleration Pace Stamina WorkRate Teamwork OffTheBall", "Passing Technique FirstTouch Marking Anticipation Agility Balance"),
        R("Inverted Wing-Back", "WBL WBR DL DR", "Tackling Passing Technique Teamwork WorkRate Acceleration Pace Stamina Decisions", "FirstTouch Marking Positioning Composure Anticipation Balance"),

        // Midfielders
        R("Defensive Midfielder", "DM", "Tackling Marking Positioning Anticipation Teamwork WorkRate Concentration Decisions", "Strength Aggression Passing Composure FirstTouch Stamina"),
        R("Anchor", "DM", "Marking Tackling Anticipation Concentration Decisions Positioning Composure", "Strength Teamwork Bravery Passing JumpingReach"),
        R("Ball-Winning Midfielder", "DM MC", "Tackling Aggression WorkRate Teamwork Stamina Bravery Anticipation", "Marking Concentration Decisions Strength Acceleration Pace Determination"),
        R("Deep-Lying Playmaker", "DM MC", "Passing Vision Decisions Composure Teamwork FirstTouch Technique", "Anticipation Positioning Concentration Balance WorkRate"),
        R("Regista", "DM MC", "Passing Vision Decisions Composure FirstTouch Technique OffTheBall Flair Teamwork", "Anticipation Dribbling Balance Agility"),
        R("Box-to-Box Midfielder", "MC", "Stamina WorkRate Passing Tackling OffTheBall Teamwork Decisions Acceleration", "Dribbling LongShots Pace Strength Balance Anticipation Composure Finishing"),
        R("Central Midfielder", "MC", "Passing Tackling Teamwork Decisions WorkRate FirstTouch Stamina", "Vision Concentration Composure Technique Anticipation Positioning"),
        R("Mezzala", "MC", "Passing Dribbling Technique OffTheBall WorkRate Stamina Vision Teamwork Acceleration", "FirstTouch LongShots Decisions Agility Balance Flair"),
        R("Advanced Playmaker", "MC AMC", "Passing Vision Technique Decisions Composure FirstTouch OffTheBall Teamwork", "Dribbling Flair Anticipation Balance Agility"),

        // Wide players
        R("Winger", "ML MR AML AMR", "Acceleration Pace Dribbling Crossing Agility Balance", "Technique WorkRate Stamina Flair FirstTouch OffTheBall"),
        R("Inside Forward", "AML AMR", "Acceleration Pace Dribbling Finishing OffTheBall FirstTouch Agility", "Balance Technique Anticipation Composure Flair LongShots"),
        R("Wide Playmaker", "ML MR AML AMR", "Passing Vision Technique Dribbling FirstTouch Decisions Teamwork", "Acceleration Agility Balance Composure Flair OffTheBall WorkRate"),
        R("Wide Midfielder", "ML MR", "Stamina WorkRate Passing Crossing Teamwork Dribbling", "Acceleration Pace Tackling Decisions Positioning FirstTouch"),

        // Attacking midfielders
        R("Attacking Midfielder", "AMC", "Passing Technique FirstTouch OffTheBall Composure Decisions Vision Dribbling", "Finishing LongShots Flair Anticipation Agility Balance"),
        R("Trequartista", "AMC", "Dribbling FirstTouch Flair Vision Passing Technique Composure OffTheBall Decisions", "Finishing Agility Balance Acceleration Anticipation"),
        R("Shadow Striker", "AMC ST", "Finishing OffTheBall Anticipation Composure Acceleration Pace Dribbling Stamina", "FirstTouch Decisions Technique WorkRate Agility Balance"),

        // Forwards
        R("Advanced Forward", "ST", "Finishing OffTheBall Acceleration Pace Dribbling FirstTouch Composure Anticipation", "Agility Balance Technique Stamina WorkRate"),
        R("Poacher", "ST", "Finishing OffTheBall Anticipation Composure Concentration", "Acceleration Decisions Balance FirstTouch Heading"),
        R("Complete Forward", "ST", "Finishing Heading OffTheBall Acceleration Pace Dribbling FirstTouch Passing Technique Strength Composure Anticipation Decisions", "Agility Balance Stamina JumpingReach Vision WorkRate Teamwork"),
        R("Target Forward", "ST", "Heading JumpingReach Strength Bravery Finishing Balance Teamwork", "Aggression Anticipation OffTheBall FirstTouch Composure Determination"),
        R("Pressing Forward", "ST", "Aggression WorkRate Stamina Teamwork Acceleration Anticipation Bravery Determination", "Pace Finishing OffTheBall FirstTouch Concentration Tackling"),
        R("Deep-Lying Forward", "ST", "FirstTouch Passing Technique Teamwork Composure Decisions Finishing OffTheBall", "Vision Strength Balance Anticipation Dribbling"),
        R("False Nine", "ST AMC", "Dribbling FirstTouch Passing Technique Vision Composure Decisions OffTheBall Teamwork", "Acceleration Agility Balance Finishing Flair Anticipation"),
        R("Channel Forward", "ST", "Acceleration Pace Dribbling Finishing OffTheBall WorkRate Stamina Teamwork", "Agility Balance FirstTouch Technique Anticipation"),
    ];

    /// <summary>Resolves every role against the layout. Throws if a role names an attribute or position the layout lacks.</summary>
    public static IReadOnlyList<CompiledRole> Compile(GameLayout layout) =>
        Roles.Select(r => new CompiledRole(r, layout)).ToList();

    /// <summary>
    /// The role the player is best suited to: the highest rating among roles whose position they can play
    /// (<see cref="MinimumFit"/>+). A player who can play none of them gets the role closest to their best position.
    /// </summary>
    public static (CompiledRole Role, double Score) Best(IReadOnlyList<CompiledRole> roles, ReadOnlySpan<byte> attributes, ReadOnlySpan<byte> positions)
    {
        CompiledRole? best = null, closest = null;
        double bestScore = -1, closestScore = -1;
        int closestFit = -1;

        foreach (var role in roles)
        {
            double score = role.Rate(attributes);
            int fit = role.Fit(positions);
            if (fit >= MinimumFit && score > bestScore) { best = role; bestScore = score; }
            if (fit > closestFit || (fit == closestFit && score > closestScore)) { closest = role; closestScore = score; closestFit = fit; }
        }
        return best is not null ? (best, bestScore) : (closest!, closestScore);
    }
}
